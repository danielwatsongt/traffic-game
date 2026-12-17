using System;

namespace Commute.Simulation
{
    public static class RailPowers
    {
        public static void Register(GodDirector director)
        {
            director.Register(new Power("timing", "Perfect Timing", RailAction.Timing, 18, .58f));
            director.Register(new Power("long", "The Neverending Train", RailAction.Long, 25, .39f));
            director.Register(new Power("double", "Double Trouble", RailAction.Double, 22, .43f));
            director.Register(new Power("stall", "Technical Difficulties", RailAction.Stall, 20, .45f));
            director.Register(new Power("slow", "Slow Freight", RailAction.Slow, 14, .55f));
            director.Register(new Power("dwell", "Extended Dwell", RailAction.Dwell, 12, .51f));
            director.Register(new Power("express", "Express Service", RailAction.Express, 12, .49f));
        }

        private sealed class Power : DirectorPower
        {
            private readonly RailAction kind;
            public Power(string id, string name, RailAction kind, int cost, float chance)
                : base("rail-" + id, name, "rail-" + id, cost, cost * 100, chance) => this.kind = kind;

            public override Intervention Propose(DirectorContext context, out string blocker)
            {
                blocker = "No railway or confirmed approach";
                var rail = context.Traffic.Rail;
                if (rail == null || !context.Corridor.Confirmed) return null;
                return rail.Propose(context, kind, out blocker);
            }
        }
    }

    public sealed partial class RailService
    {
        private bool LineAvailable(bool light) => light
            ? lightOrder == null && Tick >= lightRecovery
            : freightOrder == null && Tick >= freightRecovery && manualFreight == 0;

        internal Intervention Propose(DirectorContext c, RailAction kind, out string blocker)
        {
            blocker = "No matching crossing ahead";
            Order best = null;
            RailBinding site = default;
            float score = float.MaxValue;
            for (int gate = 0; gate < layout.Crossings.Length; gate++)
            {
                var x = layout.Crossings[gate];
                if (x.Light && kind is RailAction.Long or RailAction.Double or RailAction.Slow ||
                    !x.Light && kind == RailAction.Dwell) continue;
                foreach (var b in x.Lanes)
                {
                    if (!c.Corridor.TryArrival(b.Lane, b.Stop, out var band)) continue;
                    if (!LineAvailable(x.Light)) { blocker = "Line reserved or recovering"; break; }
                    if (Gates[gate].WaitingForRoad || c.Traffic.RailOldestSeconds(gate) > 45)
                    { blocker = "Occupied road or queue recovery"; break; }
                    var offer = Plan(kind, gate, band);
                    if (offer == null)
                    {
                        blocker = kind switch
                        {
                            RailAction.Dwell => "Need a dwelling trolley with an available departure",
                            RailAction.Timing or RailAction.Long or RailAction.Double =>
                                "Need dispatch lead, portal capacity and valid spacing",
                            _ => "Need an approaching service with braking room in the arrival window"
                        };
                        break;
                    }
                    float error = Math.Abs(offer.Wait * Dt + offer.Travel - band.Likely) -
                        6 * c.Traffic.Network.Constraints(b.Lane, b.Stop).Constraint;
                    if (error < score) { best = offer; score = error; site = b; }
                    break;
                }
            }
            if (best == null) return null;
            blocker = null;
            return InterventionFor(best, site);
        }

        // Only issue orders that can affect a crossing before the next
        // station. A station beyond the passing loop cannot be pre-booked.
        private Order Plan(RailAction kind, int gate, ArrivalBand band)
        {
            var x = layout.Crossings[gate];
            if (!x.Light && kind is RailAction.Timing or RailAction.Long or RailAction.Double)
                return FreightPlan(kind, gate, band);
            foreach (var train in Trains)
            {
                if (!Serves(train, x) || !train.Active) continue;
                int dir = train.Station == 0 ? 1 : train.Station == Terminal(train) ? -1 : train.Direction;
                int destination = train.Station < 0 ? train.Destination : train.Station + dir;
                if (train.Light && (Stops(train)[destination] - x.Along) * dir < 0) continue;
                float enter = (x.Along - train.Center) * dir - train.Length / 2 - x.HalfWidth;
                float clear = enter + train.Length + 2 * x.HalfWidth;
                if (clear < 0) continue;
                var order = new Order { Kind = kind, Gate = gate, Train = train, Direction = dir };
                float open;
                if (kind is RailAction.Dwell or RailAction.Timing)
                {
                    if (train.Station < 0) continue;
                    bool terminal = train.Station == 0 || train.Station == Terminal(train);
                    int due = Math.Max(train.ReadyTick, terminal ? dir > 0 ? northDue : southDue : Tick);
                    if (kind == RailAction.Timing)
                    {
                        if (!terminal || train.ReadyTick > Tick || due <= Tick + 10) continue;
                    }
                    else
                    {
                        if (due - Tick > Ticks(15)) continue;
                        if (!layout.Breakwater && train.Station == PassingStation && (dir > 0 ? NorthBlock : SouthBlock) != -1)
                            continue;
                        order.Resume = due + MaxAddedHold;
                    }
                    float delay = Seconds(order.Resume);
                    order.Travel = delay + RunningTime(train, enter, 0, train.Cruise);
                    open = delay + RunningTime(train, clear, 0, train.Cruise);
                }
                else
                {
                    if (train.Station >= 0 || train.Speed < 1) continue;
                    // Freight uses a separate high-speed approach off map.
                    if (!train.Light && (train.Nose < 0 || train.Nose > layout.FreightLength)) continue;
                    if (kind == RailAction.Stall)
                    {
                        // Stop with four metres of the consist still covering
                        // the road. Allow service braking from the current pose.
                        order.StopNose = x.Along + dir * (train.Length - 4);
                        if (order.ToStop < train.Speed * train.Speed / (2 * Brake(train)) + 3) continue;
                        order.Travel = enter <= 0 ? 0 : ViaStop(train, enter, order);
                        open = ViaStop(train, clear, order);
                    }
                    else
                    {
                        if (kind == RailAction.Express && enter < 150) continue;
                        float target = kind == RailAction.Slow ? 12 : train.Light ? 20 : 23;
                        if (kind == RailAction.Slow &&
                            clear < (train.Speed * train.Speed - target * target) / (2 * Brake(train)) + 10)
                            continue;
                        order.Limit = target;
                        order.Travel = enter <= 0 ? 0 : RunningTime(train, enter, train.Speed, target);
                        open = RunningTime(train, clear, train.Speed, target);
                    }
                }
                // A moving train or extra dwell must affect likely arrival.
                // An early departure can catch fast vehicles in the brief
                // opening before the natural timetable takes over.
                bool departure = kind == RailAction.Timing;
                if (order.Travel > 105 || order.Travel > band.Late + (x.Light ? 9 : 13) ||
                    (departure ? open + 2 < band.Fast : open + 4 < band.Likely)) continue;
                return order;
            }
            return null;
        }

        private Order FreightPlan(RailAction kind, int gate, ArrivalBand band, bool reserved = false)
        {
            var x = layout.Crossings[gate];
            for (int dir = 1; dir >= -1; dir -= 2)
            {
                var free = FreightSlot(dir);
                if (free == null) continue;
                var lead = Trains[free.Id == 2 ? 3 : 2];
                if (kind == RailAction.Double && !lead.Active) continue;
                // 30 m/s portal running, decelerate at .8 m/s² to line speed.
                float ramp = (30 - DispatchSpeed) / .8f;
                float portal = (OffMap - ramp * (30 + DispatchSpeed) * .5f) / 30 + ramp;
                float distance = (dir > 0 ? x.Along : layout.FreightLength - x.Along) - x.HalfWidth;
                float arrival = portal + distance / DispatchSpeed;
                float latest = 75;
                if (lead.Active)
                {
                    float remaining = (x.Along - lead.Tail) * lead.Direction + x.HalfWidth;
                    if (kind == RailAction.Double && remaining <= 0) continue;
                    float clears = ArrivalTime(lead, remaining);
                    if (dir == lead.Direction)
                        arrival = Math.Max(arrival, clears + FollowingGap / lead.Cruise);
                    else if (kind == RailAction.Double)
                    {
                        float nose = (x.Along - lead.Nose) * lead.Direction - x.HalfWidth;
                        float enters = ArrivalTime(lead, Math.Max(0, nose));
                        if (arrival > clears + 10 || arrival + 75 < enters) continue;
                        latest = Math.Min(latest, clears + 10 - arrival);
                    }
                    if (kind == RailAction.Double)
                    {
                        latest = Math.Min(latest, 75 + clears - arrival);
                        if (latest < 0) continue;
                    }
                }
                float min = Math.Clamp(Settings.FreightMinLength, 100, 900);
                float max = Math.Clamp(Settings.FreightMaxLength, min, 900);
                float length = kind == RailAction.Long ? 900 : (min + max) * .5f;
                if (arrival > 330 || arrival > band.Late + 13) continue;
                // Leave some of the closure behind the predicted encounter.
                // Hold the proposal, never a visible train, while there is slack.
                float desired = band.Likely - arrival - length / (DispatchSpeed * 3);
                // Clamping long lead times to the maximum reservation caused
                // H3 to reopen before arrival. Wait for a later observation.
                if (!reserved && desired > latest) continue;
                return new Order { Kind = kind, Train = free, Gate = gate, Direction = dir,
                    Travel = arrival, Length = length, Wait = Ticks(Math.Max(0, desired)) };
            }
            return null;
        }

        private Intervention InterventionFor(Order order, RailBinding site)
        {
            var x = layout.Crossings[order.Gate];
            var gate = Gates[order.Gate];
            var train = order.Train;
            string label = $"{x.Id} road {x.Road}";
            string description = $"{(x.Light ? "Light" : "Freight")} #{train.Id} " +
                $"{(order.Direction > 0 ? "north" : "south")}, arrival in {order.Travel:F1}s";
            int duration = Ticks(order.Travel + (x.Light ? 50 : 100));
            var effect = new Intervention(label, $"{description}, dispatch wait {order.Wait * Dt:F1}s",
                duration, null, () => ReleaseOrder(order))
            {
                Timeout = order.Wait + Ticks(12),
                TargetLane = site.Lane, TargetAlong = site.Stop,
                Effective = () => gate.Closed && (layout.Breakwater ? gate.Protects(train.Id) : gate.TrainId == train.Id)
            };

            bool encountered = false, stopped = false;
            int missing = 0, due = Tick + order.Wait;
            effect.Advance = c =>
            {
                if (!order.Committed)
                {
                    if ((x.Light ? lightOrder : freightOrder) != order && !LineAvailable(x.Light))
                        return EffectState.Failed;
                    if (order.Length > 0)
                    {
                        if (manualFreight != 0 || FreightSlot(order.Direction) != train)
                        {
                            effect.Detail = "Freight slot no longer available";
                            return EffectState.Failed;
                        }
                        if (!c.Corridor.TryArrival(site.Lane, site.Stop, out var band))
                        {
                            if (++missing < 40) return EffectState.Pending;
                            effect.Detail = "Left crossing approach";
                            return EffectState.Failed;
                        }
                        missing = 0;
                        if (Tick < due && band.Likely > order.Travel + order.Length / (DispatchSpeed * 3))
                        {
                            freightOrder = order;
                            return EffectState.Pending;
                        }
                        // A route cost refresh near the boundary can change
                        // the central estimate. Revalidate physical feasibility
                        // across the fast-to-late band without delaying again.
                        var current = FreightPlan(order.Kind, order.Gate, band, reserved: true);
                        if (current == null || current.Direction != order.Direction ||
                            current.Travel + current.Length / DispatchSpeed + 3 < band.Fast)
                        {
                            effect.Detail = "Missed dispatch window";
                            return EffectState.Failed;
                        }
                        order.Travel = current.Travel;
                        order.Length = current.Length;
                        description = $"Freight #{train.Id}, arrival in {order.Travel:F1}s";
                        Dispatch(train, order.Direction, false, order.Length);
                    }
                    else if (order.Kind == RailAction.Timing)
                    {
                        TryDepart(train, true);
                        if (train.Station >= 0) return EffectState.Failed;
                    }
                    order.Committed = true;
                    order.Until = Tick + duration;
                    if (x.Light) lightOrder = order;
                    else freightOrder = order;
                    effect.Detail = $"{description}, length {train.Length:F0}m, {order.Kind} committed";
                }
                if (!stopped && order.Kind == RailAction.Stall && order.Resume > 0)
                {
                    stopped = true;
                    effect.Detail = $"{description}, stalled across {x.Id}, restart in {Seconds(order.Resume):F1}s";
                }
                if (!encountered && gate.Closed && (layout.Breakwater ? gate.Protects(train.Id) : gate.TrainId == train.Id))
                {
                    encountered = true;
                    effect.Detail = $"{description}, {x.Id} warning, expected open in {gate.RemainingSeconds:F1}s";
                }
                if (encountered && !gate.Closed)
                {
                    effect.Detail = $"{x.Id} clear after {(Tick - gate.WarningTick) * Dt:F1}s, " +
                        $"discharging {c.Traffic.RailQueue(order.Gate)} vehicles";
                    return EffectState.Finished;
                }
                if (!train.Active || train.Direction != order.Direction) return EffectState.Finished;
                return EffectState.Active;
            };
            return effect;
        }
    }
}
