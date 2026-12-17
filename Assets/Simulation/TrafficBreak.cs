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
            public bool Cancelled, Nearby;
        }

        private Break rollingBreak;
        private Intervention dispatch;
        private int nextBreak, nextAmbientBreak;
        private Driver missedOfficer;
        private int retryOfficerAt;
        private bool RecentlyMissed(Driver officer) => officer == missedOfficer && Tick < retryOfficerAt;
        public int Breaks { get; private set; }
        public int PeakBreakQueue { get; private set; }
        public string PoliceSummary => rollingBreak == null && dispatch != null ? $"{dispatch.Phase} {dispatch.Detail}" :
            rollingBreak == null ? $"Patrol ready in {Math.Max(0, nextBreak - Tick) * Dt:F0}s" :
            $"{(rollingBreak.Releasing > 0 || rollingBreak.Cancelled ? "Releasing" : "Active")} {rollingBreak.Officer.Maneuver} lanes {string.Join(",", rollingBreak.Lanes)} " +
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
            float braking = BreakBraking;
            float advance = AdvanceDistance(officer.Speed);
            if (road.Length - officer.Along < advance + 135) return null;
            var lanes = new List<int>();
            foreach (int id in Network.Outgoing[road.From])
            {
                var lane = Network.Lanes[id];
                // Exit-only pavement is a legal escape, never part of the sweep.
                if (lane.Road != road.Road || lane.To != road.To || lane.Auxiliary) continue;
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
            plan.Nearby = dispatch != null || VisibilityCenter == null;
            plan.Officer.Maneuver = "Patrol setup";
            plan.Officer.FleetLimit = plan.End;
            Breaks++;
        }

        private void FinishBreak()
        {
            var officer = rollingBreak.Officer;
            officer.FleetLimit = float.PositiveInfinity;
            officer.Maneuver = "";
            // An ambient sweep across the map keeps its ordinary fleet
            // cooldown. Only nearby or dispatched breaks consume a player turn.
            nextAmbientBreak = Tick + Math.Clamp(Fleet.PoliceCooldown, 200, 12000);
            if (rollingBreak.Nearby) nextBreak = nextAmbientBreak;
            rollingBreak = null;
        }

        private void StepBreak()
        {
            if (rollingBreak == null)
            {
                if (dispatch == null && Fleet.Police && Tick >= nextAmbientBreak && Tick % 400 == 0 && fleetRandom.NextDouble() < Fleet.PoliceChance)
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
            if (VisibilityCenter is Vector3 eye && Vector3.DistanceSquared(position, eye) < 450 * 450)
                run.Nearby = true;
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
                if (Tick > run.Releasing && (bike.Along >= run.End - .5f || Tick - run.Releasing >= 56)) FinishBreak();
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
            // Repeat the traverse on longer braking runs. Distance-based phase
            // keeps the bike stationary at rest and tangent to its actual path.
            int cycles = Math.Clamp((int)(span / 48), 1, 3);
            float angle = Math.Clamp((bike.Along - run.Start) / span, 0, 1) * 2 * cycles * MathF.PI;
            float remaining = run.Releasing == 0 ? 1 : Math.Clamp(1 - (Tick - run.Releasing) / 56f, 0, 1);
            var offset = (target - position) * (remaining * remaining * (3 - 2 * remaining));
            position += offset * (.5f - .5f * MathF.Cos(angle));
            forward = Vector3.Normalize(forward + offset * (cycles * MathF.PI / span * MathF.Sin(angle)));
        }

        private float BreakBraking => 1.55f + Math.Clamp(Fleet.PoliceIntensity, 0, 1) * .85f;

        // Count actual followers on the confirmed approach, once per vehicle
        // even during a lane change. Prefer a screen in both through lanes.
        private int PatrolRank(DirectorContext c, Lane target, float station)
        {
            int count = 0;
            bool sameLane = false, adjacent = false;
            foreach (var leg in c.Corridor.Legs)
            {
                var link = Network.Lanes[leg.EntryLane];
                bool last = link.Road == target.Road && link.From == target.From;
                foreach (int id in Network.Outgoing[link.From])
                {
                    var lane = Network.Lanes[id];
                    if (lane.Road != link.Road || lane.To != link.To || lane.Auxiliary) continue;
                    foreach (var car in occupancy[id])
                    {
                        if (car.Lane != id || car.InJunction || car.Displaced || car.Motorcycle) continue;
                        if (link.Id == c.Lane && car.Along <= c.Along * lane.Length / link.Length) continue;
                        if (last && car.Along >= station * lane.Length / target.Length) continue;
                        if (last && lane.Id == target.Id) sameLane = true;
                        if (last && lane.Id != target.Id) adjacent = true;
                        count++;
                    }
                }
                if (last) break;
            }
            return count == 0 ? 0 : 10 - Math.Min(9, Math.Abs(count - 4)) + (sameLane && adjacent ? 2 : 0);
        }

        internal Intervention ProposeTrafficBreak(DirectorContext c, out string blocker)
        {
            blocker = "Traffic breaks disabled";
            if (!Fleet.Enabled || !Fleet.Police) return null;
            blocker = dispatch != null ? "Patrol already dispatched" :
                rollingBreak != null ? "Traffic break in progress" : "Fleet cooldown";
            if (dispatch != null || rollingBreak != null || Tick < nextBreak) return null;
            blocker = "Confirming route";
            if (!c.Corridor.Confirmed) return null;
            Intervention preferred = null;
            int rank = -1;
            void Consider(Lane lane, float setup, float end, Driver officer, Approach approach, float pace)
            {
                int score = PatrolRank(c, lane, setup);
                if (score <= rank) return;
                rank = score;
                preferred = StagePatrol(lane, end, officer, approach, pace);
            }
            foreach (var officer in Drivers)
            {
                if (officer.Kind != VehicleKind.Police || RecentlyMissed(officer) || !c.Corridor.Contains(officer.Lane)) continue;
                var plan = PrepareBreak(officer);
                if (!TimedBreak(c, plan)) continue;
                Consider(Network.Lanes[officer.Lane], plan.Start, plan.End, officer, null, officer.Desired);
            }

            blocker = "Need two through lanes and braking room";
            Intervention fallback = c.Severity >= .88f || c.ManualRequest ? PatrolPass(c) : null;
            Intervention narrowWindow = null;
            foreach (var leg in c.Corridor.Legs)
            {
                var road = Network.Lanes[leg.EntryLane];
                if (!road.Freeway || road.Distributor || road.Length < 282 ||
                    Fleet.PoliceRoad >= 0 && road.Road != Fleet.PoliceRoad) continue;
                if (!SweepRoad(road)) continue;
                blocker = "No hidden approach in the arrival window";
                // Search both receiving lanes. The GPS lane need not be the
                // lane fed by an on-ramp. Prefer a patrol already en route.
                foreach (int id in Network.Outgoing[road.From])
                {
                    var lane = Network.Lanes[id];
                    if (lane.Road != road.Road || lane.To != road.To || lane.Auxiliary) continue;
                    foreach (var officer in occupancy[id])
                    {
                        if (officer.Kind != VehicleKind.Police || RecentlyMissed(officer) || officer.Lane != id || officer.Displaced ||
                            officer.InJunction || officer.Decision == "Arrived" ||
                            !c.Corridor.TryArrival(id, officer.Along, out _)) continue;
                        float speed = Math.Max(13, Math.Min(lane.Speed * officer.Desired, officer.Speed + 8));
                        float setup = Math.Max(100, officer.Along + speed * 4);
                        float end = setup + AdvanceDistance(speed);
                        if (end + 135 > lane.Length || !c.Corridor.TryArrival(id, end, out var eta)) continue;
                        float travel = (setup - officer.Along) / speed;
                        if (eta.Late < travel + speed / BreakBraking * .5f ||
                            eta.Likely > travel + speed / BreakBraking + Fleet.PoliceHoldTicks * Dt + 3) continue;
                        Consider(lane, setup, end, officer, null, officer.Desired);
                    }
                    // Keep a few metres of tolerance for tick granularity,
                    // traffic and the ready check when a longer link exists.
                    bool narrow = lane.Length < 95 + AdvanceDistance(13.4f) + 135 + 20;
                    if (rank >= 11 || narrow && narrowWindow != null) continue;
                    for (float setup = 96; setup < lane.Length - 180; setup += 125)
                    {
                        if (PatrolRank(c, lane, setup) <= Math.Max(rank, fallback != null ? 0 : -1)) continue;
                        foreach (float pace in PatrolPaces)
                        {
                            float speed = Math.Max(13.4f, lane.Speed * pace);
                            float end = setup + AdvanceDistance(speed);
                            if (end + 135 > lane.Length || !c.Corridor.TryArrival(id, end, out var eta)) continue;
                            float lead = speed / BreakBraking + Math.Clamp(Fleet.PoliceHoldTicks, 40, 480) * Dt * .5f;
                            // A long feeder has more opportunities for queues and
                            // red lights. Bias the launch toward the fast bound,
                            // then adjust the patrol's pace as the gap closes.
                            float travel = eta.Fast * .6f + eta.Likely * .4f - lead;
                            var staging = Intercept(lane, travel, speed / lane.Speed, setup);
                            if (staging == null || BehindPlayer(c, staging))
                                staging = ThroughPatrol(lane, setup, speed, eta);
                            if (staging != null && BehindPlayer(c, staging))
                            { blocker = "Patrol would need to overtake player"; continue; }
                            // On long feeders prefer an earlier position with more
                            // reserve to absorb a delayed player arrival.
                            if (staging == null || staging.Seconds > eta.Late ||
                                c.Severity >= .88f && !c.ManualRequest && staging.Seconds > 45 && OutsideCamera != null &&
                                Network.Lanes[c.Lane].Freeway ||
                                staging.Route.Length > 0 && staging.Seconds > 36 &&
                                !Network.Lanes[c.Lane].Freeway &&
                                (setup > lane.Length * .4f || staging.Seconds > 80)) continue;
                            if (!ReserveSlot(false)) { blocker = "No hidden population slot"; break; }
                            if (narrow) narrowWindow = StagePatrol(lane, end, null, staging, speed / lane.Speed);
                            else Consider(lane, setup, end, null, staging, speed / lane.Speed);
                            break;
                        }
                        if (rank >= 11 || narrow && narrowWindow != null) break;
                    }
                }
            }
            fallback = preferred ?? fallback ?? narrowWindow;
            if (fallback != null) blocker = null;
            return fallback;
        }

        // A route from a hidden road behind the player can look timely
        // when the ETA includes a queue. The patrol faces that same queue.
        private bool BehindPlayer(DirectorContext c, Approach approach)
        {
            var player = Network.Lanes[c.Lane];
            bool SameLink(Lane lane) => lane.Road == player.Road && lane.From == player.From;
            if (SameLink(approach.Source))
                return approach.Station < c.Along * approach.Source.Length / player.Length &&
                    (approach.Speed < c.Speed + 5 || approach.Source.Id == c.Lane &&
                     Network.LaneChanges[c.Lane].Length == 0);
            foreach (int id in approach.Route)
                if (SameLink(Network.Lanes[id])) return true;
            return false;
        }

        // When the on-ramp feeds an exit-only lane, try a patrol already at
        // traffic speed on a continuous, hidden upstream through lane instead.
        private Approach ThroughPatrol(Lane target, float setup, float speed, ArrivalBand eta)
        {
            if (VisibilityCenter == null || eta.Late > 90) return null;
            float distance = setup;
            var path = new List<int>();
            var next = target;
            for (int i = 0; i < 10; i++)
            {
                Lane source = null;
                foreach (int id in Network.Incoming[next.From])
                {
                    var lane = Network.Lanes[id];
                    if (!lane.Freeway || lane.Auxiliary || lane.Distributor || lane.From == next.To ||
                        lane.Side != next.Side || Network.PlayerOnly(lane) || !Network.AllowsMovement(id, next.Id)) continue;
                    source = lane;
                    break;
                }
                if (source == null) break;
                path.Insert(0, next.Id);
                distance += Network.Movement(source.Id, next.Id).Length;
                float cruise = source.Speed * 1.18f;
                // Include coast-down at 2 m/s^2 before setup.
                float loss = MathF.Pow(Math.Max(0, cruise - speed), 2) / (4 * cruise)
                    + setup * Math.Max(0, 1 / speed - 1 / cruise);
                for (float left = 25 + cruise + cruise * cruise / 7; left < source.Length - 10; left += 22)
                {
                    float seconds = (distance + left) / cruise + loss;
                    if (seconds > eta.Late) return null;
                    if (seconds + speed / BreakBraking + Fleet.PoliceHoldTicks * Dt < eta.Fast) continue;
                    float station = source.Length - left;
                    if (Candidate(source, station, cruise, VehicleKind.Police, allowOcclusion: true) == null) continue;
                    return new Approach { Source = source, Route = path.ToArray(), Station = station,
                        Speed = cruise, Seconds = seconds };
                }
                distance += source.Length;
                next = source;
            }
            return null;
        }

        private static readonly float[] PatrolPaces = { .9f, .56f, .5f };
        private float AdvanceDistance(float speed) => speed * speed / (2 * BreakBraking) + speed * 1.2f;

        private static bool TimedBreak(DirectorContext c, Break plan)
        {
            if (plan == null || !c.Corridor.TryArrival(plan.Officer.Lane, plan.Start, out _) ||
                !c.Corridor.TryArrival(plan.Officer.Lane, plan.End, out var eta)) return false;
            var road = c.Traffic.Network.Lanes[plan.Officer.Lane];
            var player = c.Traffic.Network.Lanes[c.Lane];
            if (player.From == road.From && player.Road == road.Road)
            {
                float closing = Math.Max(0, c.Speed - plan.Officer.Speed);
                if (plan.Start - c.Along * road.Length / player.Length < 12 + closing * 2 + closing * closing / 3)
                    return false;
            }
            float brakeTime = plan.Officer.Speed / plan.Braking;
            // Keep a reserve for the final merge instead of starting while
            // the player is still several links away and missing the hold.
            float grace = player.Road == road.Road || road.Length - plan.End < 155 ? 3 : 1;
            // A driver already running at freeway speed can pass queued lanes.
            // Do not spend the last safe braking window waiting on their delay.
            float arrival = player.Freeway && c.Speed >= .9f * player.Speed
                ? .55f * eta.Fast + .45f * eta.Likely : eta.Likely;
            return arrival <= brakeTime + plan.HoldTicks * Dt + grace && eta.Late >= brakeTime * .5f;
        }

        // Reprice the remaining legal path, including turns and observed waits.
        // Prefer a gradual pace change over spending the entire sweep runway
        // waiting for a driver still stopped on the other side of a signal.
        private void PacePatrol(DirectorContext frame, Driver bike, Approach approach, Lane target,
            float end, float plannedPace)
        {
            if (approach.Speed > 0 || approach.Route.Length == 0 || Tick % 10 != 0 ||
                !frame.Corridor.TryArrival(target.Id, end, out var eta)) return;
            var road = Network.Lanes[bike.Lane];
            float setupSpeed = target.Speed * plannedPace;
            float setup = end - AdvanceDistance(setupSpeed);
            float runway = Math.Max(0, target.Length - 135 - setup);
            float maximum = MathF.Sqrt(1.44f * BreakBraking * BreakBraking +
                2 * BreakBraking * runway) - 1.2f * BreakBraking;
            float maxPace = Math.Clamp(maximum / target.Speed, plannedPace, 1.18f);
            float minPace = Math.Min(maxPace, Math.Max(.52f, 13.25f / target.Speed));
            float desired = plannedPace;
            if (road.Road == target.Road)
            {
                // Recompute safe setup speed from the remaining runway,
                // with two seconds to ease off before another clearance check.
                float room = target.Length - 135 - bike.Along - bike.Speed * 2;
                float ceiling = MathF.Sqrt(1.44f * BreakBraking * BreakBraking +
                    2 * BreakBraking * Math.Max(0, room)) - 1.2f * BreakBraking;
                desired = Math.Min(desired, Math.Max(minPace, ceiling / target.Speed));
                float reserve = room > 2 * AdvanceDistance(setupSpeed)
                    ? Fleet.PoliceHoldTicks * Dt * .5f : Fleet.PoliceHoldTicks * Dt + 2;
                if (eta.Likely > bike.Speed / BreakBraking + reserve)
                    desired = minPace;
            }
            else
            {
                float wait = 0, travel = 0;
                var lane = road;
                for (int i = bike.RouteIndex; i < approach.Route.Length; ++i)
                {
                    var next = Network.Lanes[approach.Route[i]];
                    if (!Network.AllowsMovement(lane.Id, next.Id)) return;
                    bool here = i == bike.RouteIndex;
                    float remaining = here ? lane.Length - bike.Along : lane.Length;
                    travel += Math.Max(0, remaining) / lane.Speed;
                    if (!here || !bike.InJunction) wait += ObservedSignalDelay(lane);
                    float turn = Network.Movement(lane.Id, next.Id).Length;
                    if (here && bike.InJunction) turn -= bike.ConnectorT;
                    travel += Math.Max(0, turn) / Math.Min(lane.Speed, lane.Freeway ? 23 : 8);
                    lane = next;
                }
                travel += setup / target.Speed;
                float lead = setupSpeed / BreakBraking + Fleet.PoliceHoldTicks * Dt * .5f;
                float available = .45f * eta.Likely + .55f * eta.Fast - lead - wait;
                desired = Math.Clamp(travel / Math.Max(1, available), minPace, maxPace);
            }
            bike.Desired += Math.Clamp(desired - bike.Desired, -.04f, .05f);
        }

        private bool ContinuePatrol(DirectorContext c, Driver officer, Lane lane, out Lane target, out int[] path)
        {
            target = null;
            path = null;
            var route = new List<int>();
            float travel = (lane.Length - officer.Along) / Math.Max(13, (officer.Speed + lane.Speed) * .5f);
            while (route.Count < 4 && travel < 25)
            {
                var next = ThroughLane(c, lane);
                if (next == null) return false;
                route.Add(next.Id);
                travel += Network.Movement(lane.Id, next.Id).Length / Math.Min(lane.Speed, next.Speed);
                float end = 100 + AdvanceDistance(next.Speed * .86f);
                if (next.Length >= end + 135 && c.Corridor.TryArrival(next.Id, 100, out var arrival) &&
                    arrival.Likely > travel + 100 / next.Speed + 1 && arrival.Fast < 30)
                {
                    if (!SweepRoad(next)) return false;
                    target = next;
                    path = route.ToArray();
                    return true;
                }
                travel += next.Length / next.Speed;
                lane = next;
            }
            return false;
        }

        private Intervention StagePatrol(Lane target, float end, Driver officer, Approach staging, float pace)
        {
            Break plan = null;
            int lost = 0, late = 0;
            bool entered = false, continued = false;
            int responseStart = 0;
            Intervention effect = null;
            EffectState Run(DirectorContext frame)
            {
                if (plan != null)
                {
                    if (rollingBreak != plan) return EffectState.Finished;
                    if (plan.Releasing != 0) effect.Phase = "Releasing";
                    return EffectState.Active;
                }
                if (!Fleet.Enabled || !Fleet.Police || rollingBreak != null || Tick < nextBreak ||
                    Fleet.PoliceRoad >= 0 && target.Road != Fleet.PoliceRoad) return EffectState.Failed;
                if (officer == null)
                {
                    if (VisibilityCenter == null || !SpawnClear(staging.Source, staging.Station, allowOcclusion: true) || !ReserveSlot())
                        return EffectState.Failed;
                    officer = NewVehicle(staging.Source, staging.Station, target.To, staging.Route, VehicleKind.Police);
                    officer.Speed = officer.ObservedSpeed = staging.Speed;
                    officer.Desired = staging.Speed > 0 ? 1.18f : pace;
                    if (staging.Overtake)
                    {
                        respondingOfficer = officer;
                        responseStart = Tick;
                        officer.Desired = ResponseSpeed / staging.Source.Speed;
                    }
                    effect.Detail = $"Patrol #{officer.Id} via lane {staging.Source.Id} to road {target.Road} ({staging.Seconds:F1}s)";
                    if (staging.Overtake) effect.Detail += $", rear approach at {staging.Station:F0}m";
                    dispatch = effect;
                    return EffectState.Pending;
                }
                dispatch = effect;
                EffectState Abort(string why)
                {
                    missedOfficer = officer;
                    retryOfficerAt = Tick + 160;
                    effect.Detail = $"Patrol #{officer.Id} lane {officer.Lane} at {officer.Along:F0}m, {why}";
                    return EffectState.Failed;
                }
                if (officer.Displaced || officer.Decision == "Arrived") return Abort("officer unavailable");
                if (staging != null) PacePatrol(frame, officer, staging, target, end, pace);
                if (staging != null && staging.Speed > 0 && !staging.Overtake)
                {
                    // Ease down on the last approach. The traffic solver still
                    // owns all acceleration, gap checks and connector motion.
                    int links = staging.Route.Length - officer.RouteIndex;
                    if (links <= 1)
                        officer.Desired = Math.Max(pace, officer.Speed * .87f / Network.Lanes[officer.Lane].Speed);
                }
                var lane = Network.Lanes[officer.Lane];
                if (officer == respondingOfficer)
                {
                    if (!lane.Freeway || lane.Auxiliary || lane.Distributor || lane.Speed < 22 ||
                        WrongWayLane >= 0 || Tick - responseStart > 400) return Abort("no safe pass");
                    officer.Desired = ResponseSpeed / lane.Speed;
                    if (frame.Corridor.Confirmed && frame.Corridor.TryArrival(lane.Id, officer.Along, out var position))
                    {
                        var player = Network.Lanes[frame.Lane];
                        float lead = lane.Road == player.Road && lane.From == player.From
                            ? officer.Along - frame.Along * lane.Length / player.Length
                            : position.Fast * Math.Max(10, frame.Speed);
                        if (lead >= 58)
                        {
                            respondingOfficer = null;
                            officer.Desired = Math.Max(pace, .84f * officer.Speed / lane.Speed);
                            effect.Phase = "Approaching";
                            effect.Detail = $"Patrol #{officer.Id} passed, lead={lead:F1}m, speed={officer.Speed:F1}m/s";
                        }
                    }
                }
                else if (staging?.Overtake == true)
                {
                    // Ease back toward cruising speed. Normal following and
                    // the sweep stop line still take precedence over this cap.
                    // Maintain the lead through short interchanges. Slowing
                    // to sweep pace several links early lets the player drive
                    // past the bike before it reaches the first safe section.
                    float targetPace = lane.Road == target.Road ? pace :
                        Math.Clamp((frame.Speed + 1) / lane.Speed, pace, 1.19f);
                    officer.Desired = Math.Max(targetPace, .84f * officer.Speed / lane.Speed);
                }
                if (!frame.Corridor.Confirmed || !frame.Corridor.Contains(target.Id))
                {
                    if (frame.Corridor.TrackingGap && frame.Corridor.Contains(target.Id)) return EffectState.Pending;
                    // A last-second dip into an exit lane is ambiguous until the
                    // fork. Never start a sweep on the basis of that prediction.
                    int grace = frame.Lane >= 0 && Network.Lanes[frame.Lane].Auxiliary ? 100 : 60;
                    return ++lost > grace ? Abort("route lost") : EffectState.Pending;
                }
                lost = 0;
                if (officer == respondingOfficer)
                {
                    effect.Phase = "Overtaking";
                    if (lane.Road == target.Road && lane.Length - officer.Along < 135 + AdvanceDistance(22))
                        return Abort("no safe overtake runway");
                    return EffectState.Pending;
                }
                if (lane.Road != target.Road || lane.From != target.From || officer.InJunction)
                {
                    if (entered) return Abort("left setup link");
                    if (Tick % 10 == 0)
                    {
                        if (!frame.Corridor.TryArrival(target.Id, end, out var eta)) return Abort("player passed setup");
                        float at = Math.Max(95, end - AdvanceDistance(target.Speed * pace));
                        float earliest = EarliestArrival(officer, target, at);
                        if (float.IsInfinity(earliest)) return Abort("officer route diverged");
                        float available = Math.Min(eta.Late, eta.Likely + 6);
                        var player = Network.Lanes[frame.Lane];
                        if (player.Freeway && frame.Speed >= .85f * player.Speed)
                            available = Math.Min(available, .6f * eta.Fast + .4f * eta.Likely);
                        late = earliest > available + 2 ? late + 1 : 0;
                        if (late >= 5) return Abort($"late setup {earliest:F1}s vs {available:F1}s");
                    }
                    effect.Phase = "Approaching";
                    return EffectState.Pending;
                }
                entered = true;
                if (!frame.Corridor.TryArrival(lane.Id, officer.Along, out _)) return Abort("player passed");
                if (officer.Along > lane.Length - 135 - AdvanceDistance(13))
                {
                    // A follower may have occupied the braking envelope for
                    // the whole setup window. Give a dispatched bike one
                    // chance to continue straight to another safe stretch.
                    if (continued || staging == null || Fleet.PoliceRoad >= 0 || officer.PreviousLane >= 0 ||
                        !ContinuePatrol(frame, officer, lane, out var onward, out var path))
                        return Abort($"insufficient runway at {officer.Speed:F1}m/s");
                    continued = true;
                    entered = false;
                    target = onward;
                    pace = .86f;
                    end = 100 + AdvanceDistance(target.Speed * pace);
                    officer.Route = path;
                    officer.RouteIndex = 0;
                    officer.Next = -1;
                    officer.Destination = target.To;
                    officer.Desired = 1.18f;
                    staging = new Approach { Route = path, Speed = lane.Speed };
                    effect.TargetLane = target.Id;
                    effect.TargetAlong = end;
                    effect.Target = $"Patrol on {target.Road}";
                    effect.Detail = $"Patrol #{officer.Id} continuing from road {lane.Road} to {target.Road}";
                    effect.Phase = "Continuing";
                    return EffectState.Pending;
                }
                if (Tick % 10 == 0 && officer.Speed >= 13 &&
                    frame.Corridor.TryArrival(lane.Id, lane.Length - 135, out var last))
                {
                    // Latest viable launch at the minimum sweep speed. If even
                    // a fast player misses this, free the slot for another road.
                    float remaining = lane.Length - 135 - AdvanceDistance(13) - officer.Along;
                    float latest = remaining / 13 + 13 / BreakBraking +
                        Math.Clamp(Fleet.PoliceHoldTicks, 40, 480) * Dt + 2;
                    if (last.Fast > latest) return Abort("player cannot reach sweep before release");
                }
                if (staging?.Overtake == true && officer.Speed > 30)
                {
                    effect.Phase = "Approaching";
                    return EffectState.Pending;
                }
                // A staged officer may arrive on the selected link well before
                // the chosen group. Keep rolling to the planned launch station
                // when traffic is still between that station and the officer.
                float launch = end - AdvanceDistance(target.Speed * pace);
                if (staging != null && !staging.Overtake && officer.Along + 10 < launch &&
                    launch + AdvanceDistance(officer.Speed) + 135 <= lane.Length &&
                    PatrolRank(frame, lane, launch) > PatrolRank(frame, lane, officer.Along))
                {
                    effect.Phase = "Approaching";
                    return EffectState.Pending;
                }
                var ready = PrepareBreak(officer);
                bool wasReady = effect.Phase == "Ready";
                effect.Phase = ready == null ? "Approaching" : "Ready";
                if (!effect.CanActivate || !wasReady || !TimedBreak(frame, ready)) return EffectState.Pending;
                plan = ready;
                effect.TargetLane = officer.Lane;
                effect.TargetAlong = plan.End;
                effect.Detail = $"Patrol #{officer.Id} on road {lane.Road}";
                effect.Phase = "Active";
                StartBreak(plan);
                return EffectState.Active;
            }
            void Release()
            {
                if (dispatch == effect) dispatch = null;
                if (respondingOfficer == officer) respondingOfficer = null;
                if (plan != null) plan.Cancelled = true;
                if (staging != null && officer != null) officer.Desired = 1;
            }
            effect = new Intervention(officer == null ? $"Patrol on {target.Road}" : $"NPC #{officer.Id}",
                $"Road {target.Road}", 1100, Run, Release)
            {
                Preparation = true,
                Phase = staging == null ? "Approaching" : "Staging",
                TargetLane = target.Id, TargetAlong = end,
                Timeout = staging == null ? 500 : Math.Min(2800, (int)((staging.Seconds + 48) / Dt)),
                Effective = () => plan != null && rollingBreak == plan && officer.Speed < 10,
                Drained = () => plan == null || rollingBreak != plan
            };
            return effect;
        }
    }
}
