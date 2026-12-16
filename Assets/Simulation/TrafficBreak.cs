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
                if (!SplitStreet(lane) || lane.Class == RoadClass.Ramp || !lane.Freeway ||
                    Math.Abs(lane.Side - road.Side) > 1) return null;
                if (id != road.Id && !RoomBetween(road, lane, officer.Along, officer.Along + advance)) return null;
                float at = lane.Project(road.At(officer.Along, out _), out _);
                foreach (var car in occupancy[id])
                {
                    if (car == officer) continue;
                    float delta = Station(car, id) - at;
                    float closing = Math.Max(0, car.Speed - officer.Speed);
                    if (delta > -(12 + closing * 2 + closing * closing / 3) && delta < advance + 15) return null;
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
                if (plan == null || !c.Corridor.TryArrival(officer.Lane, plan.End, out var eta)) continue;
                float brakeTime = officer.Speed / plan.Braking;
                if (eta.Likely > brakeTime + plan.HoldTicks * Dt + 3 || eta.Late < brakeTime * .5f) continue;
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
            return null;
        }
    }
}
