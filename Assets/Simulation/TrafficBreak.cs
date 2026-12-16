using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class TrafficBreakPower : DirectorPower
    {
        public TrafficBreakPower() : base("police", "Freeway traffic break", "vehicle", 18, 1000, .92f) { }
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ProposeTrafficBreak(c, out blocker);
    }

    public sealed partial class Traffic
    {
        private sealed class Break
        {
            public Driver Officer;
            public int Started, Held, HoldTicks, Queue, Releasing;
            public int[] Lanes;
            public float Start, End, Braking;
            public bool Cancelled;
        }

        private Break rollingBreak;
        private int nextBreak;
        public int Breaks { get; private set; }
        public int PeakBreakQueue { get; private set; }
        public string PoliceSummary => rollingBreak == null ? $"Patrol ready in {Math.Max(0, nextBreak - Tick) * Dt:F0}s" :
            $"{rollingBreak.Officer.Maneuver} lanes {string.Join(",", rollingBreak.Lanes)} " +
            $"{(Tick - rollingBreak.Started) * Dt:F1}s queue {rollingBreak.Queue}";

        private bool BreakLane(int id) => rollingBreak != null && Array.IndexOf(rollingBreak.Lanes, id) >= 0;

        // Both edges must be connected, paved through lanes. Select the middle
        // of a link, away from ramp noses. New arrivals see the same moving
        // stop line whether they entered from a ramp or another freeway lane.
        private Break PrepareBreak(Driver officer)
        {
            if (!Fleet.Police || rollingBreak != null || Tick < nextBreak || officer.Kind != VehicleKind.Police ||
                officer.InJunction || officer.Displaced || officer.PreviousLane >= 0 || officer.Speed < 13 ||
                officer.Along < 95 || officer.Decision == "Arrived") return null;
            var road = Network.Lanes[officer.Lane];
            if (!road.Freeway || road.Distributor || road.Auxiliary ||
                Fleet.PoliceRoad >= 0 && road.Road != Fleet.PoliceRoad) return null;
            float braking = 1.55f + Math.Clamp(Fleet.PoliceIntensity, 0, 1) * .85f;
            float advance = officer.Speed * officer.Speed / (2 * braking) + officer.Speed * 1.2f;
            if (road.Length - officer.Along < advance + 135) return null;
            var lanes = new List<int>();
            foreach (int id in Network.Outgoing[road.From])
            {
                var lane = Network.Lanes[id];
                if (lane.Road != road.Road || lane.To != road.To) continue;
                if (roadHold?.Lane == id || !SplitStreet(lane) || lane.Class == RoadClass.Ramp || !lane.Freeway ||
                    Math.Abs(lane.Side - road.Side) > 1) return null;
                if (id != road.Id && !RoomBetween(road, lane, officer.Along, officer.Along + advance)) return null;
                float at = lane.Project(road.At(officer.Along, out _), out _);
                foreach (var car in occupancy[id])
                {
                    if (car == officer) continue;
                    float delta = Station(car, id) - at;
                    float closing = Math.Max(0, car.Speed - officer.Speed);
                    // A moving leader need not clear the entire stopping distance
                    // now. Allow for perception and a hard stop in front.
                    float brakingRoom = Math.Max(18, 8 + officer.Speed * .8f +
                        officer.Speed * officer.Speed / 10 - car.Speed * car.Speed / 16);
                    if (delta > -(12 + closing * 2 + closing * closing / 3) && delta < brakingRoom) return null;
                }
                foreach (var body in obstructions[id])
                    if (body.Start < at + advance + 12 && body.End > at - 20) return null;
                lanes.Add(id);
            }
            if (lanes.Count != 2) return null;
            return new Break
            {
                Officer = officer, Lanes = lanes.ToArray(), Start = officer.Along, End = officer.Along + advance,
                Braking = braking, HoldTicks = Math.Clamp(Fleet.PoliceHoldTicks, 40, 480)
            };
        }

        // A leader may brake after setup. Follow the nearest bumper on
        // either lane throughout the sweep, including the hard movement cap.
        private void SweepLeader(Break run, ref float gap, ref float speed, ref int blocker)
        {
            var bike = run.Officer;
            int id = run.Lanes[0] == bike.Lane ? run.Lanes[1] : run.Lanes[0];
            var point = Network.Lanes[bike.Lane].At(bike.ObservedAlong, out _);
            float station = Network.Lanes[id].Project(point, out _);
            int ahead = Ahead(id, station);
            if (ahead >= occupancy[id].Count) return;
            var leader = occupancy[id][ahead];
            float clearance = Station(leader, id) - station - PairLength(bike, leader) - 1.2f;
            if (clearance >= gap) return;
            gap = clearance;
            speed = leader.ObservedSpeed;
            blocker = leader.Id;
        }

        private void StartBreak(Break plan)
        {
            rollingBreak = plan;
            plan.Started = Tick;
            plan.Officer.Maneuver = "Patrol setup";
            plan.Officer.FleetLimit = plan.End;
            Breaks++;
        }

        private void FinishBreak()
        {
            var officer = rollingBreak.Officer;
            officer.FleetLimit = float.PositiveInfinity;
            officer.Maneuver = "";
            rollingBreak = null;
            nextBreak = Tick + Math.Clamp(Fleet.PoliceCooldown, 200, 12000);
        }

        private void StepBreak()
        {
            if (rollingBreak == null)
            {
                if (Fleet.Police && Tick >= nextBreak && Tick % 400 == 0 && fleetRandom.NextDouble() < Fleet.PoliceChance)
                    foreach (var officer in Drivers)
                    {
                        if (officer.Kind != VehicleKind.Police || PrepareBreak(officer) is not { } plan) continue;
                        StartBreak(plan);
                        break;
                    }
                return;
            }
            var run = rollingBreak;
            var bike = run.Officer;
            if (bike.Displaced || bike.InJunction || bike.Decision == "Arrived")
            {
                FinishBreak();
                return;
            }
            var lane = Network.Lanes[bike.Lane];
            var position = lane.At(bike.Along, out _);
            if (!Fleet.Police || Tick - run.Started > 600 + run.HoldTicks) run.Cancelled = true;
            run.Queue = 0;
            foreach (int id in run.Lanes)
            {
                var road = Network.Lanes[id];
                float at = road.Project(position, out _);
                foreach (var car in occupancy[id])
                {
                    if (car == bike || car.Speed > 2 || car.Along >= at) continue;
                    run.Queue++;
                    if (car.Along < 26) run.Cancelled = true;
                }
                // Every occupied lane has one real or projected moving leader.
                // The control only participates in NPC following, never player physics.
                if (id != bike.Lane)
                    obstructions[id].Add(new Obstacle(id, at - 3, at + 1, bike.Speed, at));
            }
            PeakBreakQueue = Math.Max(PeakBreakQueue, run.Queue);
            if (run.Held == 0 && bike.Along >= run.End - .12f && bike.Speed < .2f)
                run.Held = Tick;
            if (run.Held != 0 && Tick - run.Held >= run.HoldTicks) run.Cancelled = true;
            if (run.Cancelled)
            {
                bike.Maneuver = "Patrol release";
                bike.FleetLimit = float.PositiveInfinity;
                // Continue the current sweep under the restriction before
                // returning the officer to ordinary lane following.
                if (run.Releasing == 0) run.Releasing = Tick;
                if (bike.Along >= run.End - .5f || Tick - run.Releasing >= 56) FinishBreak();
            }
            else bike.Maneuver = run.Held != 0 ? "Patrol hold" : Tick - run.Started < 20 ?
                "Patrol setup" : "Rolling slowdown";
        }

        private void Sweep(Break run, ref Vector3 position, ref Vector3 forward)
        {
            var bike = run.Officer;
            int id = run.Lanes[0] == bike.Lane ? run.Lanes[1] : run.Lanes[0];
            var other = Network.Lanes[id];
            other.Project(position, out var target);
            float span = Math.Max(1, (run.End - run.Start) * .88f);
            float angle = Math.Clamp((bike.Along - run.Start) / span, 0, 1) * 2 * MathF.PI;
            float remaining = run.Releasing == 0 ? 1 : Math.Clamp(1 - (Tick - run.Releasing) / 56f, 0, 1);
            var offset = (target - position) * (remaining * remaining * (3 - 2 * remaining));
            position += offset * (.5f - .5f * MathF.Cos(angle));
            forward = Vector3.Normalize(forward + offset * (MathF.PI / span * MathF.Sin(angle)));
        }

        internal Intervention ProposeTrafficBreak(DirectorContext c, out string blocker)
        {
            blocker = "No patrol with clear freeway and braking room";
            if (!Fleet.Enabled || !Fleet.Police || rollingBreak != null || Tick < nextBreak) return null;
            foreach (var officer in Drivers)
            {
                if (officer.Kind != VehicleKind.Police || !c.Corridor.Contains(officer.Lane)) continue;
                var plan = PrepareBreak(officer);
                if (!TimedBreak(c, plan)) continue;
                blocker = null;
                var started = false;
                EffectState Run(DirectorContext frame)
                {
                    if (!started)
                    {
                        started = true;
                        StartBreak(plan);
                    }
                    return rollingBreak == plan ? EffectState.Active : EffectState.Finished;
                }
                return new Intervention($"NPC #{officer.Id}", $"Freeway {Network.Lanes[officer.Lane].Road}",
                    plan.HoldTicks + 620, Run, () => plan.Cancelled = true)
                {
                    TargetLane = officer.Lane, TargetAlong = plan.End,
                    Effective = () => rollingBreak == plan && officer.Speed < 10,
                    Drained = () => rollingBreak != plan
                };
            }
            if (Network.Trips == null || !c.Corridor.Confirmed) return null;
            foreach (var leg in c.Corridor.Legs)
            {
                var lane = Network.Lanes[leg.EntryLane];
                if (!lane.Freeway || lane.Length < 380 || lane.Auxiliary || lane.Distributor ||
                    Fleet.PoliceRoad >= 0 && lane.Road != Fleet.PoliceRoad) continue;
                int width = 0;
                foreach (int id in Network.Outgoing[lane.From])
                    if (Network.Lanes[id].Road == lane.Road && Network.Lanes[id].To == lane.To) ++width;
                if (width != 2 || !c.Corridor.TryArrival(lane.Id, 260, out var eta) ||
                    eta.Likely < 24 || eta.Likely > 146) continue;
                // Bringing an officer to the road is not a break. Reserve the
                // cost only, then recheck the physical sweep before charging.
                var staging = Intercept(lane, eta.Fast * .41f + eta.Likely * .59f - 17, .94f);
                if (staging == null) continue;
                blocker = null;
                return StagePatrol(lane, staging);
            }
            return null;
        }

        private static bool TimedBreak(DirectorContext c, Break plan)
        {
            if (plan == null || !c.Corridor.TryArrival(plan.Officer.Lane, plan.End, out var eta)) return false;
            float brakeTime = plan.Officer.Speed / plan.Braking;
            return eta.Likely <= brakeTime + plan.HoldTicks * Dt + 3 && eta.Late >= brakeTime * .5f;
        }

        private Intervention StagePatrol(Lane target, Approach staging)
        {
            Driver officer = null;
            Break plan = null;
            int lost = 0;
            Intervention effect = null;
            EffectState Run(DirectorContext frame)
            {
                if (plan != null) return rollingBreak == plan ? EffectState.Active : EffectState.Finished;
                if (!Fleet.Police || rollingBreak != null || Tick < nextBreak) return EffectState.Failed;
                if (officer == null)
                {
                    if (!SpawnClear(staging.Source, staging.Station) || !ReserveSlot()) return EffectState.Failed;
                    officer = NewVehicle(staging.Source, staging.Station, target.To, staging.Route, VehicleKind.Police);
                    officer.Desired = 1.12f;
                    effect.Detail = $"Patrol #{officer.Id} approaching road {target.Road}";
                }
                if (officer.Displaced || officer.Decision == "Arrived") return EffectState.Failed;
                if (frame.Corridor.Confirmed && !frame.Corridor.Contains(target.Id))
                {
                    if (++lost > 60) return EffectState.Failed;
                }
                else lost = 0;
                var lane = Network.Lanes[officer.Lane];
                if (lane.Road != target.Road || officer.InJunction) return EffectState.Pending;
                if (officer.Along > lane.Length - 160) return EffectState.Failed;
                var ready = PrepareBreak(officer);
                if (!TimedBreak(frame, ready)) return EffectState.Pending;
                plan = ready;
                effect.TargetLane = officer.Lane;
                effect.TargetAlong = plan.End;
                effect.Detail = $"Patrol #{officer.Id} on road {lane.Road}";
                StartBreak(plan);
                return EffectState.Active;
            }
            effect = new Intervention($"Patrol on {target.Road}", "Awaiting patrol", 1100, Run,
                () => { if (plan != null) plan.Cancelled = true; })
            {
                TargetLane = target.Id, TargetAlong = 260, Timeout = 2400,
                Effective = () => plan != null && rollingBreak == plan && officer.Speed < 10,
                Drained = () => plan == null || rollingBreak != plan
            };
            return effect;
        }
    }
}
