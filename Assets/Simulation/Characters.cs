using System;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class CharacterPower : DirectorPower
    {
        private readonly NamedDriver profile;
        public CharacterPower(NamedDriver driver) :
            base(driver.Id, $"{driver.Name} / {driver.Plate}", "character",
                driver.Cost, driver.Cooldown, driver.Chance) => profile = driver;
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ProposeCharacter(profile, c, out blocker);
    }

    public sealed partial class Traffic
    {
        public int CharacterEncounters { get; private set; }
        public string LastEncounter { get; private set; } = "";
        public Action<string> FleetEvent;

        private bool kevinCommute;

        // Keep the seeded parking challenge while sharing it with other employees.
        // On alternate automatic double-parking days Kevin is out in the city.
        public bool AssignKevin(bool explicitDoublePark)
        {
            kevinCommute = Network.IsBreakwater && !explicitDoublePark && (responseSeed & 4) != 0 &&
                Fleet.Enabled && Fleet.Characters && Available(Roster.Kevin);
            return !kevinCommute && TryParkKevin();
        }

        private bool NaturalDriver(Driver driver)
        {
            if (!Fleet.Characters) return false;
            double choice = fleetRandom.NextDouble();
            // Cast an ordinary accepted trip during initial fill. Never move
            // an existing car into view or add a vehicle to the target count.
            bool local = kevinCommute && InitialFill && Tick < 600 && Available(Roster.Kevin);
            if (local)
            {
                var lane = Network.Lanes[driver.Lane];
                var point = lane.At(driver.Along, out _);
                if (!lane.Freeway && lane.Class != RoadClass.Ramp &&
                    Vector3.DistanceSquared(point, Network.Nodes[Network.Home]) < 250 * 250)
                {
                    Identify(driver, Roster.Kevin);
                    kevinCommute = false;
                    return true;
                }
            }
            foreach (var profile in Roster.Ordinary)
            {
                choice -= profile.NaturalChance;
                if (choice >= 0) continue;
                if ((local && profile == Roster.Kevin) || !Available(profile)) return false;
                Identify(driver, profile);
                return true;
            }
            return false;
        }

        private bool Challenged(Driver car, Lane lane)
        {
            foreach (int id in Network.LaneChanges[lane.Id])
            {
                foreach (var competitor in occupancy[id])
                {
                    if (competitor == car || competitor.ObservedSpeed < car.Speed - 1) continue;
                    if (Math.Abs(competitor.ObservedAlong - car.Along) < 13) return true;
                }
                foreach (var body in obstructions[id])
                    if (body.IsPlayer && body.End > car.Along - 17 && body.Start < car.Along + 10) return true;
            }
            return false;
        }

        private float Personality(Driver car, Lane lane, float desired)
        {
            var profile = car.Character;
            if (VisibilityCenter is Vector3 eye)
            {
                float distance = Vector3.DistanceSquared(lane.At(car.Along, out _), eye);
                if (distance < 100 * 100 && !car.Encountered)
                {
                    car.Encountered = true;
                    CharacterEncounters++;
                    LastEncounter = $"{profile.Name} / {profile.Plate} on lane {lane.Id}";
                    FleetEvent?.Invoke($"Encounter t={Tick} {LastEncounter}");
                }
                if (distance > 180 * 180) car.Encountered = false;
            }

            float left = lane.Length - car.Along;
            int phase = Tick + 37 * car.Id;
            car.Indicator = 0;
            car.Revving = false;
            if (!car.Splitting) car.Maneuver = "";
            bool signal = Network.Controls[lane.To] == Control.Signal;
            bool stopped = signal && left < StopSetback(lane) + 3 && car.Speed < .3f && !car.SurfaceCommitted;
            switch (profile.Style)
            {
                case DrivingStyle.Competitive:
                    if (Challenged(car, lane)) car.ChallengeUntil = Tick + 55;
                    if (Tick < car.ChallengeUntil)
                    {
                        car.Maneuver = "Contesting overtake";
                        desired *= 1.24f;
                    }
                    break;
                case DrivingStyle.Cautious:
                    if (stopped && !Green(lane)) car.ReactionUntil = Tick + 28;
                    if (Tick < car.ReactionUntil)
                    {
                        car.Maneuver = "Checking both ways";
                        return 0;
                    }
                    if (left < 55 && car.Next >= 0)
                    {
                        lane.At(lane.Length, out var a);
                        Network.Lanes[car.Next].At(0, out var b);
                        if (Vector3.Dot(a, b) < .8f)
                        {
                            car.Maneuver = "Braking early";
                            desired *= .54f;
                        }
                    }
                    break;
                case DrivingStyle.Aggressive:
                    car.Revving = stopped && phase % 55 < 22;
                    car.Maneuver = car.Revving ? "Revving" : "Closing gap";
                    break;
                case DrivingStyle.Indecisive:
                    car.Indicator = phase % 150 < 75 ? 1 : -1;
                    if (car.PreviousLane >= 0)
                        car.Indicator = Math.Sign(Network.Lanes[car.PreviousLane].Side - lane.Side);
                    if (left < 70) desired *= .65f;
                    car.Maneuver = "Second thoughts";
                    break;
                case DrivingStyle.Distracted:
                    if (stopped && SignalFor(lane) == SignalAspect.Red)
                        car.ReactionUntil = Tick + 85;
                    if (stopped && Tick < car.ReactionUntil && Green(lane))
                    {
                        // The late start is deliberate. The ordinary amber
                        // stopping-distance decision still owns admission.
                        if (GreenRemaining(lane) > 1.25f)
                        {
                            car.ReactionUntil = Tick + 20;
                            car.Maneuver = "Missed the green";
                            return 0;
                        }
                        car.ReactionUntil = 0;
                    }
                    desired *= .94f + .19f * MathF.Sin(phase * .026f);
                    break;
                case DrivingStyle.Rider:
                    car.Revving = car.Speed < .4f && phase % 43 < 17;
                    if (!car.Splitting && car.Revving) car.Maneuver = "Revving";
                    break;
            }
            return desired;
        }

        private float PersonalIncentive(Driver car, Lane lane, Lane target)
        {
            switch (car.Character.Style)
            {
                case DrivingStyle.Competitive: return Tick < car.ChallengeUntil ? .7f : .21f;
                case DrivingStyle.Aggressive: return .26f;
                case DrivingStyle.Rider: return .33f;
                case DrivingStyle.Cautious: return -1.8f;
                case DrivingStyle.Indecisive:
                    return Math.Sign(target.Side - lane.Side) == -car.Indicator ? .66f : -.6f;
                default: return 0;
            }
        }

        private bool OutOfSight(Driver actor)
        {
            if (actor == null) return true;
            if (actor.Displaced || actor.Splitting || actor.InJunction || actor.PreviousLane >= 0 ||
                actor.SurfaceCommitted || actor.Decision == "Arrived" || VisibilityCenter is not Vector3 center ||
                RailExclusion(actor.Lane, actor.Along, 25)) return false;
            var lane = Network.Lanes[actor.Lane];
            return lane.Length - actor.Along > 70 &&
                Vector3.DistanceSquared(lane.At(actor.Along, out _), center) > RetirementRange * RetirementRange;
        }

        internal Intervention ProposeCharacter(NamedDriver profile, DirectorContext c, out string blocker)
        {
            blocker = "No unobserved, connected approach";
            if (!Fleet.Enabled || !Fleet.Characters || !profile.Deployable ||
                profile.Kind == VehicleKind.Bike && !Fleet.Motorcycles ||
                profile.Id == "kevin" && Fleet.KevinParked || !c.Corridor.Confirmed) return null;
            var actor = Character(profile.Id);
            if (!OutOfSight(actor)) return Reroute(actor, c, out blocker);
            if (actor == null && !ReserveSlot(false)) { blocker = "No hidden population slot"; return null; }

            // A bend or an approaching fast rider behind the player may offer
            // a much shorter, unseen entry than a remote surface feeder.
            var here = Network.Lanes[c.Lane];
            foreach (int id in Network.Outgoing[here.From])
            {
                var road = Network.Lanes[id];
                if (road.Road != here.Road || road.To != here.To) continue;
                float at = c.Along * road.Length / here.Length;
                float cruise = road.Speed * profile.Pace;
                bool chase = profile.Pace > 1 && cruise > c.Corridor.ApproachSpeed + 2;
                if (chase && (road.Length - at) / Math.Max(3, c.Speed) <
                    32 / (cruise - c.Corridor.ApproachSpeed)) continue;
                float station = at + (chase ? -72 : 104);
                var candidate = Candidate(road, station, Math.Min(cruise, chase ? 26 : 10), profile.Kind);
                if (candidate == null) continue;
                blocker = null;
                return CharacterAction(profile, actor, road, station, Network.Lanes[candidate.Route[0]],
                    candidate.Route, candidate.Speed, 18);
            }

            foreach (var leg in c.Corridor.Legs)
            {
                var lane = Network.Lanes[leg.EntryLane];
                if (lane.Length < 85 || Network.LegalMovements[lane.Id].Length == 0) continue;
                if (!c.Corridor.TryArrival(lane.Id, 30, out var band) || band.Likely > 105) continue;
                float intercept = .45f * band.Fast + .55f * band.Likely - 4;
                // Budget long speculative approaches only when no shorter
                // window can cross the camera envelope (e.g. an open plain).
                if (intercept > 50 && OutsideCamera != null) continue;
                var plan = Intercept(lane, intercept, profile.Pace);
                if (plan == null) continue;
                blocker = null;
                return CharacterAction(profile, actor, plan.Source, plan.Station, lane, plan.Route, 0, plan.Seconds);
            }
            return null;
        }

        private Intervention Reroute(Driver actor, DirectorContext c, out string blocker)
        {
            blocker = "Character already active without a legal intercept";
            if (actor.Displaced || actor.Splitting || actor.InJunction || actor.SurfaceCommitted ||
                actor.PreviousLane >= 0 || actor.Decision == "Arrived") return null;
            var lane = Network.Lanes[actor.Lane];
            float left = lane.Length - actor.Along;
            if (left < 75) return null;
            foreach (var leg in c.Corridor.Legs)
            {
                var target = Network.Lanes[leg.EntryLane];
                if (target.From != lane.To || target.To == lane.From || !Network.AllowsMovement(lane.Id, target.Id) ||
                    !c.Corridor.TryArrival(target.Id, 30, out var arrival) ||
                    arrival.Late < left / lane.Speed || arrival.Likely > left / Math.Max(3, actor.Speed) + 30)
                    continue;
                float seconds = FeederSeconds(lane, target, left, actor.Speed,
                    Math.Max(0, Count(lane.Id) - Ahead(lane.Id, actor.Along)));
                if (seconds > arrival.Likely + 4 || seconds + 18 < arrival.Fast) continue;
                blocker = null;
                return CharacterAction(actor.Character, actor, lane, actor.Along, target, null, 0, seconds);
            }
            return null;
        }

        private Intervention CharacterAction(NamedDriver profile, Driver actor, Lane lane, float along,
            Lane target, int[] path, float speed, float seconds)
        {
            bool relocate = path != null;
            var route = path ?? new[] { target.Id };
            bool started = false, delivered = false;
            int lost = 0, late = 0;
            float closest = float.PositiveInfinity;
            int progressAt = Tick;
            Intervention effect = null;
            EffectState Send(DirectorContext c)
            {
                if (started)
                {
                    if (actor.Displaced || actor.Decision == "Arrived" || !Fleet.Characters)
                        return EffectState.Finished;
                    var current = Network.Lanes[actor.Lane];
                    bool sameRoad = !actor.InJunction && c.Lane >= 0 &&
                        Network.Lanes[c.Lane].Road == current.Road && Network.Lanes[c.Lane].From == current.From;
                    float distance = sameRoad ? Math.Abs(actor.Along -
                        c.Along * current.Length / Network.Lanes[c.Lane].Length) : float.PositiveInfinity;
                    bool alongside = actor.Encountered && distance < 40 && c.Corridor.Confirmed;
                    if (alongside)
                    {
                        if (!effect.CanActivate) { effect.Phase = "Ready"; return EffectState.Pending; }
                        delivered = true;
                        effect.Phase = "Active";
                        effect.TargetLane = actor.Lane;
                        effect.TargetAlong = actor.Along;
                        lost = 0;
                    }
                    else if (delivered) return EffectState.Finished;
                    else if (c.Corridor.TrackingGap) return EffectState.Pending;
                    else if (!c.Corridor.Confirmed || !c.Corridor.Contains(target.Id) && !c.Corridor.Contains(actor.Lane))
                    {
                        if (++lost > 40)
                        {
                            effect.Detail = $"#{actor.Id} route lost before contact";
                            return EffectState.Failed;
                        }
                    }
                    else
                    {
                        lost = 0;
                        if (sameRoad)
                        {
                            if (distance < closest - 2) { closest = distance; progressAt = Tick; }
                            if (Tick - progressAt > 100)
                            {
                                effect.Detail = $"#{actor.Id} no closing progress, gap={distance:F0}m";
                                return EffectState.Failed;
                            }
                        }
                        else if (Tick % 10 == 0 && c.Corridor.TryArrival(target.Id, 30, out var eta))
                        {
                            float earliest = EarliestArrival(actor, target, 30);
                            float available = Math.Min(eta.Late + 2, eta.Likely + 6);
                            late = earliest > available ? late + 1 : 0;
                            if (late >= 3)
                            {
                                effect.Detail = float.IsInfinity(earliest) ? $"#{actor.Id} route diverged" :
                                    $"#{actor.Id} late intercept {earliest:F1}s vs {available:F1}s";
                                return EffectState.Failed;
                            }
                        }
                    }
                    return delivered ? EffectState.Active : EffectState.Pending;
                }
                if (relocate && (!OutOfSight(actor) || !SpawnClear(lane, along))) return EffectState.Failed;
                if (actor == null)
                {
                    if (!Available(profile) || !ReserveSlot()) return EffectState.Failed;
                    actor = NewVehicle(lane, along, target.To, route, profile.Kind);
                    Identify(actor, profile);
                }
                else
                {
                    if (relocate)
                    {
                        actor.Relocations++;
                        actor.Encountered = false;
                        occupancy[actor.Lane].Remove(actor);
                        actor.Lane = lane.Id;
                        actor.Along = actor.ObservedAlong = along;
                        actor.Speed = actor.ObservedSpeed = 0;
                        actor.WaitTicks = actor.StoppedTicks = actor.SurfaceStopTicks = 0;
                        actor.AmberUntil = actor.ReactionUntil = actor.ChallengeUntil = 0;
                        actor.BlockingId = -1;
                        occupancy[lane.Id].Insert(Ahead(lane.Id, along), actor);
                    }
                    actor.Destination = target.To;
                    actor.Route = route;
                    actor.RouteIndex = 0;
                    actor.Next = -1;
                    actor.TripGeneration++;
                }
                if (relocate) actor.Speed = actor.ObservedSpeed = speed;
                effect.Phase = "Approaching";
                FleetEvent?.Invoke($"Deployment t={Tick} {profile.Id} #{actor.Id} to lane {target.Id}");
                started = true;
                return EffectState.Pending;
            }
            effect = new Intervention(profile.Id, $"{(relocate ? "Deploy" : "Reroute")} via lane {lane.Id}",
                400, Send, () => { })
            {
                Preparation = true, Phase = "Staging", Timeout = Math.Min(2200, (int)((seconds + 12) / Dt)),
                TargetLane = target.Id, TargetAlong = 30,
                Effective = () => delivered, Exposed = () => delivered
            };
            return effect;
        }
    }
}
