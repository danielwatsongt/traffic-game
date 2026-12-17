using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    // Driven by the physical player footprint, including when the navigator
    // has no matched lane. Do not roll unrelated powers on these observations.
    public sealed class WrongWayPower : DirectorPower
    {
        private sealed class WrongWaySensor : IDirectorSensor
        {
            private int lane = -1, next;
            private bool turning;
            public bool Observe(DirectorContext c)
            {
                var t = c.Traffic;
                bool changed = lane != t.WrongWayLane || turning != t.TurningIntoRamp;
                lane = t.WrongWayLane;
                turning = t.TurningIntoRamp;
                if (lane < 0 || !changed && c.Tick < next) return false;
                next = c.Tick + 20;
                c.Reason = (turning ? "Turning across ramp mouth " : "Against traffic on lane ") + lane;
                return true;
            }
        }

        public WrongWayPower() : base("wrong-way", "Wrong Way Traffic", "oncoming", 9, 500, .9f, new WrongWaySensor()) { }
        public override float Fit(DirectorContext c) => 1.8f;
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ProposeOncoming(c, out blocker);
    }

    public sealed partial class Traffic
    {
        private sealed class IncomingTrip
        {
            public Driver Car;
            public Lane Source;
            public int[] Path;
            public float Along, Speed, Lead;
            public bool Existing;
        }

        private float FeederSeconds(Lane from, Lane target, float distance, float speed, int ahead)
        {
            float cruise = Math.Max(4, Math.Min(from.Speed, speed + 5));
            float travel = distance / cruise + ahead * 2;
            if (Network.Controls[from.To] == Control.Signal)
            {
                int phase = SignalPhase(from.To);
                var window = SignalWindow(from, signalShift[from.To]);
                int green = window.start;
                if (protectedLeftPhase[from.To, MajorSignalApproach(from) ? 0 : 1] &&
                    !protectedLeftApproach[from.Id]) green += 50;
                if (phase < green || phase + travel / Dt >= window.end - amberTicks[from.To])
                {
                    int wait = green - phase;
                    if (wait < 0) wait += SignalCycle(from.To);
                    travel = Math.Max(travel, wait * Dt + ahead * 2);
                }
            }
            return travel + Network.Movement(from.Id, target.Id).Length /
                Math.Min(8, Math.Min(from.Speed, target.Speed)) + 1;
        }

        internal Intervention ProposeOncoming(DirectorContext c, out string blocker)
        {
            blocker = "No physical wrong-way approach";
            if (WrongWayLane < 0) return null;
            var current = Network.Lanes[WrongWayLane];
            blocker = "No room for oncoming traffic";
            if (InitialFill || Target <= 0 || BlockedJunctions.Contains(current.From) ||
                BlockedJunctions.Contains(current.To) || BreakLane(current.Id)) return null;
            int onward = Array.FindIndex(Network.LegalMovements[current.Id], id =>
                Network.Lanes[id].To != current.From && !Network.PlayerOnly(Network.Lanes[id]));
            if (onward < 0) { blocker = "No legal onward route"; return null; }
            int exit = Network.LegalMovements[current.Id][onward];

            // Short links often have no safe launch point. Look through the
            // junction along a legal, nearly straight continuation of the lane.
            var corridor = new List<int> { current.Id };
            var lane = current;
            float distance = WrongWayAlong;
            int capacity = 1 + (int)(2 * c.Severity);
            while (true)
            {
                foreach (var car in occupancy[lane.Id])
                    if (!car.Displaced && car.Lane == lane.Id && (lane != current || car.Along < WrongWayAlong))
                        capacity--;
                if (capacity <= 0) { blocker = "Enough oncoming traffic already present"; return null; }
                if (distance >= 170 || corridor.Count >= 4) break;
                lane.At(0, out var forward);
                Lane best = null;
                float alignment = .91f;
                foreach (int id in Network.Incoming[lane.From])
                {
                    var feeder = Network.Lanes[id];
                    if (feeder.From == lane.To || corridor.Contains(id) || Network.PlayerOnly(feeder) ||
                        BlockedJunctions.Contains(feeder.From) || BreakLane(id) ||
                        !Network.AllowsMovement(id, lane.Id) || Network.LaneForPocket(feeder, lane).Id != id) continue;
                    feeder.At(feeder.Length, out var heading);
                    float score = Vector3.Dot(heading, forward) - Math.Abs(lane.Side - feeder.Side) * .025f;
                    if (score <= alignment) continue;
                    alignment = score;
                    best = feeder;
                }
                if (best == null) break;
                distance += best.Length + Network.Movement(best.Id, lane.Id).Length;
                lane = best;
                corridor.Insert(0, lane.Id);
            }
            if (distance < 36) return null;
            var route = new List<int>(corridor) { exit };
            var path = route.ToArray();
            route.RemoveAt(0);
            var continuation = route.ToArray();
            // Aim to join before the player reaches the junction. Include the
            // signal, vehicles in front, connector travel and a braking margin.
            float window = distance / Math.Max(22, closingSpeed) - 2;
            var feeders = new List<IncomingTrip>();
            var hidden = new List<IncomingTrip>();
            bool room = DownstreamClear(lane.Id);
            bool canPlace = VisibilityCenter != null && ReserveSlot(false);
            foreach (int id in Network.Incoming[lane.From])
            {
                if (!room) break;
                var from = Network.Lanes[id];
                if (from.From == lane.To || Network.PlayerOnly(from) || !Network.AllowsMovement(id, lane.Id) ||
                    Network.LaneForPocket(from, lane).Id != id || BreakLane(id)) continue;

                int ahead = 0;
                var cars = occupancy[id];
                for (int i = cars.Count - 1; i >= 0; i--)
                {
                    var car = cars[i];
                    if (car.Lane != id || car.Displaced || car.InJunction) continue;
                    float remaining = from.Length - car.Along;
                    float lead = FeederSeconds(from, lane, remaining, car.Speed, ahead++);
                    if (lead > window || car.Kind != VehicleKind.Car || car.Character != null ||
                        car.SurfaceCommitted || car.PreviousLane >= 0 || car.Decision == "Arrived" ||
                        IncidentHold(car) || car.PairSpeed > 0 || car.Pace != 1 || car.ExtraHeadway != 0 || car.IncentiveLane >= 0 ||
                        car.Next == lane.Id || car.RouteIndex < car.Route.Length && car.Route[car.RouteIndex] == lane.Id ||
                        remaining < 4 + car.Speed * .6f + car.Speed * car.Speed / 7 ||
                        car.AmberLane == id && car.AmberUntil >= Tick) continue;
                    feeders.Add(new IncomingTrip { Existing = true, Car = car, Source = from, Path = path, Lead = lead });
                    break;
                }

                if (!canPlace) continue;
                float launch = Math.Min(10, from.Speed * .7f);
                for (float back = 52; back < from.Length - 7; back += 20)
                {
                    float at = from.Length - back;
                    float lead = FeederSeconds(from, lane, back, launch, cars.Count - Ahead(id, at));
                    if (lead > window) break;
                    if (Candidate(from, at, launch, allowOcclusion: true) == null) continue;
                    hidden.Add(new IncomingTrip { Source = from, Path = path, Along = at, Speed = launch, Lead = lead });
                    break;
                }
            }

            // Favor drivers already en route, then hidden feeders, then an
            // upstream part of the same road. Never create an imminent collision.
            feeders.Sort((a, b) => a.Lead.CompareTo(b.Lead));
            hidden.Sort((a, b) => a.Lead.CompareTo(b.Lead));
            feeders.AddRange(hidden);
            float speed = Math.Min(12, lane.Speed * .8f);
            float clearance = Math.Max(85, (speed + Math.Max(24, closingSpeed)) * 4);
            if (canPlace)
                for (float at = 16; at < distance - clearance && at < lane.Length * .55f; at += 52)
                {
                    if (Candidate(lane, at, speed, allowOcclusion: true) == null) continue;
                    feeders.Add(new IncomingTrip { Source = lane, Path = continuation, Along = at, Speed = speed });
                }
            if (feeders.Count == 0)
            {
                blocker = !canPlace ? "No timely driver or hidden population slot" :
                    "No timely legal feeder or hidden entry with braking room";
                return null;
            }

            // Dispatch is a single decision. Cars continue their ordinary trips
            // after cancellation or a miss. Only a physical approach counts.
            var trips = new List<IncomingTrip>();
            bool near = false, dispatched = false;
            int lost = 0, routed = 0, spawned = 0, joined = 0;
            string sources = "";
            var effect = new Intervention($"Oncoming road {lane.Road}", $"Lane {lane.Id}", 550, null, () => { })
            {
                Effective = () => near, Exposed = () => near
            };
            effect.Advance = frame =>
            {
                if (!dispatched)
                {
                    dispatched = true;
                    foreach (var trip in feeders)
                    {
                        if (trips.Count >= capacity) break;
                        int destination = Network.Lanes[exit].To;
                        if (trip.Existing)
                        {
                            var driver = trip.Car;
                            // Keep the original destination when a legal continuation
                            // from the requested corridor can still reach it.
                            var tail = TrafficRoute(current.To, driver.Destination, Cost, current.From);
                            if (tail.Length > 0 && Network.AllowsMovement(current.Id, tail[0]))
                            {
                                var diverted = new int[corridor.Count + tail.Length];
                                corridor.CopyTo(diverted);
                                tail.CopyTo(diverted, corridor.Count);
                                trip.Path = diverted;
                                destination = driver.Destination;
                            }
                            driver.Route = trip.Path;
                            driver.RouteIndex = 0;
                            driver.Next = lane.Id;
                            driver.Destination = destination;
                            routed++;
                        }
                        else
                        {
                            if (Candidate(trip.Source, trip.Along, trip.Speed, allowOcclusion: true) == null ||
                                !ReserveSlot()) continue;
                            var driver = NewVehicle(trip.Source, trip.Along, destination, trip.Path, VehicleKind.Car);
                            driver.Speed = driver.ObservedSpeed = trip.Speed;
                            driver.Courtesy = (driver.Id * 37 % 97) / 96f;
                            driver.Headway = 1.03f + .75f * driver.Courtesy;
                            trip.Car = driver;
                            spawned++;
                        }
                        trips.Add(trip);
                        sources += $" #{trip.Car.Id} from {trip.Source.Id} lead={trip.Lead:F1}s";
                    }
                    if (trips.Count == 0) return EffectState.Failed;
                }

                bool same = false;
                if (WrongWayLane >= 0)
                {
                    var road = Network.Lanes[WrongWayLane];
                    foreach (int id in corridor)
                        if (Network.Lanes[id].Road == road.Road && Network.Lanes[id].From == road.From)
                        { same = true; break; }
                }
                lost = same ? 0 : lost + 1;
                near = false;
                int present = 0;
                bool inbound = false;
                foreach (var trip in trips)
                {
                    var car = trip.Car;
                    if (car.Displaced || car.Decision == "Arrived") continue;
                    if (car.Lane == trip.Source.Id && car.Lane != lane.Id)
                    {
                        if (car.Next == lane.Id || car.RouteIndex < car.Route.Length &&
                            car.Route[car.RouteIndex] == lane.Id) inbound = true;
                        continue;
                    }
                    if (!corridor.Contains(car.Lane)) continue;
                    if (car.InJunction) { inbound = true; continue; }
                    present++;
                    if (!same || TurningIntoRamp || WrongWayLane != car.Lane) continue;
                    float gap = WrongWayAlong - car.Along;
                    if (gap >= -3 && gap <= Math.Clamp((closingSpeed + car.Speed) * 2, 15, 75)) near = true;
                }
                if (effect.Phase == null || present != joined)
                {
                    joined = present;
                    effect.Detail = $"Lane {lane.Id} rerouted={routed} spawned={spawned} present={present}" + sources;
                }
                effect.Phase = near ? "Encounter" : "Approaching";
                return lost > 25 || !inbound && present == 0 ? EffectState.Finished : EffectState.Active;
            };
            blocker = null;
            return effect;
        }
    }
}
