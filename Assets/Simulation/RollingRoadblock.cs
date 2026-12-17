using System;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class RollingRoadblock : DirectorPower
    {
        public RollingRoadblock() : base("roadblock", "The Rolling Roadblock", "vehicle", 14, 800, .7f) { }
        public override float Fit(DirectorContext c) => c.Speed >= 22 ? 1.8f : 1;
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ProposePair(c, out blocker);
    }

    public sealed partial class Traffic
    {
        // Target a narrow but ordinary seam. At 3.7 m lane spacing this
        // biases each 1.85 m car only 12.5 cm toward the center line.
        private const float PairGap = 1.60f, MaxInset = .16f;
        private const float PairCatch = 18, PairBuffer = 65;

        private bool PairDriver(Driver car, int lane) =>
            car.Lane == lane && car.Character == null &&
            (car.Kind == VehicleKind.Car ||
                car.Kind == VehicleKind.Semi && car.Rig != null && !TrailerStillAcross(car)) &&
            car.Decision != "Arrived" && !car.InJunction && !car.Displaced && !car.SurfaceCommitted &&
            car.PreviousLane < 0 && car.HeadOnResponse == null && car.Evasion == 0 && car.Speed >= 8;

        // The original catch and braking distances use car centers. A rig's
        // tail extends another 6.3 m behind the same center station.
        private static float ExtraReach(Driver driver) => Math.Max(0, (driver.Length - CarLength) * .5f);

        private bool PairRoad(Lane road) => road.Length > 200 && !road.Auxiliary && !road.LeftPocket &&
            !road.Distributor && road.Class != RoadClass.Ramp && road.Class != RoadClass.Circulating &&
            !Network.PlayerOnly(road) && road.ChicaneCenter < 0 && !BlockedJunctions.Contains(road.To) &&
            !splitLanes.ContainsKey(road.Id) && !BreakLane(road.Id);

        // No traffic between the player and the pair. Look beyond the pair
        // as well so it cannot simply run into the back of an existing queue.
        private bool OpenRun(Lane lane, float start, Driver member, float cruise, float seconds)
        {
            if (RailExclusion(lane.Id, member.Along, cruise * seconds)) return false;
            foreach (var other in occupancy[lane.Id])
            {
                if (other == member || other.InJunction || other.Displaced) continue;
                float at = Station(other, lane.Id);
                if (at <= start) continue;
                float gap = at - member.Along - ExtraReach(member) - ExtraReach(other);
                if (gap < 10 + cruise * 1.3f + Math.Max(0, cruise - other.Speed) * seconds) return false;
                break;
            }
            foreach (var obstacle in obstructions[lane.Id])
                if (!obstacle.IsPlayer && obstacle.End >= start &&
                    obstacle.Start < member.Along + ExtraReach(member) + cruise * seconds + 15) return false;
            return true;
        }

        internal Intervention ProposePair(DirectorContext c, out string blocker)
        {
            blocker = "Need a fast approach on a matched road";
            if (!c.Corridor.Confirmed || c.Lane < 0 || c.Speed < 16 || WrongWayLane >= 0) return null;
            blocker = "Need two parallel through lanes and open road";
            Intervention best = null;
            float bestScore = float.NegativeInfinity;
            int links = 0;
            foreach (var leg in c.Corridor.Legs)
            {
                if (++links > 5) break;
                var path = Network.Lanes[leg.EntryLane];
                // Count pavement even when an adjacent lane has no eligible partner.
                int through = 0;
                foreach (int laneId in Network.Outgoing[path.From])
                {
                    var lane = Network.Lanes[laneId];
                    if (lane.Road == path.Road && lane.To == path.To && !lane.Auxiliary &&
                        !lane.LeftPocket && !Network.PlayerOnly(lane)) through++;
                }
                if (through != 2 || !PairRoad(path) || path.Speed < 14 || c.Speed < path.Speed * .78f) continue;
                bool here = Network.Lanes[c.Lane].Road == path.Road && Network.Lanes[c.Lane].From == path.From;
                if (!here && (!c.Corridor.TryArrival(path.Id, 0, out var arrival) || arrival.Likely > 8)) break;
                foreach (int id in Network.LaneChanges[path.Id])
                {
                    var other = Network.Lanes[id];
                    if (!PairRoad(other)) continue;
                    var left = path.Side < other.Side ? path : other;
                    var right = left == path ? other : path;
                    float a = here ? c.Along * left.Length / Network.Lanes[c.Lane].Length : 0;
                    float b = here ? c.Along * right.Length / Network.Lanes[c.Lane].Length : 0;
                    var first = Lead(left, a);
                    var second = Lead(right, b);
                    if (first != null && !PairDriver(first, left.Id) || second != null && !PairDriver(second, right.Id))
                    { blocker = "Slow or committed traffic in the way"; continue; }

                    float cruise = Math.Min(c.Speed * .79f, Math.Min(left.Speed, right.Speed) * (.9f - .16f * c.Severity));
                    float closing = c.Speed - cruise;
                    float minimumLead = 18 + 1.5f * closing + closing * closing / 8;
                    bool addLeft = first == null, addRight = second == null;
                    int missing = (addLeft ? 1 : 0) + (addRight ? 1 : 0);
                    if (missing > 0 && (InitialFill || VisibilityCenter == null ||
                        !ReserveSlot(false, missing, first ?? second)))
                    { blocker = "No hidden population slot"; continue; }

                    if (missing == 2)
                    {
                        // Try several stations on an unseen bend or upcoming
                        // link. Both placements must pass before either commits.
                        for (float at = a + Math.Max(64, minimumLead + 4); at < Math.Min(left.Length - PairBuffer, a + 205); at += 24)
                        {
                            float adjacent = right.Project(left.At(at, out _), out _);
                            var x = Candidate(left, at, cruise, allowOcclusion: true);
                            if (x == null) continue;
                            var y = Candidate(right, adjacent + 2, cruise, allowOcclusion: true);
                            if (y == null) continue;
                            first = x;
                            second = y;
                            break;
                        }
                    }
                    else if (first == null)
                        first = Candidate(left, left.Project(right.At(second.Along, out _), out _), cruise, allowOcclusion: true);
                    else if (second == null)
                        second = Candidate(right, right.Project(left.At(first.Along, out _), out _), cruise, allowOcclusion: true);
                    if (first == null || second == null)
                    { blocker = "No unobserved parallel positions with clearance"; continue; }

                    float separation = Longitudinal(left, first, right, second, out float spacing);
                    if (Math.Abs(separation) > 15 || spacing < 3.25f || spacing > 3.8f ||
                        Math.Abs(first.Speed - second.Speed) > 5 || Math.Min(first.Speed, second.Speed) < cruise * .75f)
                    { blocker = "Cars too far apart or speeds incompatible"; continue; }

                    float distance = first.Along - a;
                    if (!here && c.Corridor.TryArrival(left.Id, first.Along, out var eta))
                    {
                        // At a connector the reported station can remain at
                        // the mouth while the player crosses. A queued ETA
                        // cannot be counted as usable braking distance.
                        float approach = Math.Max(0, eta.Fast * c.Speed - first.Along);
                        if (links == 2 && Network.Lanes[c.Lane].Length - c.Along < 8) approach = 0;
                        distance = first.Along + approach;
                    }
                    distance -= Math.Max(ExtraReach(first), ExtraReach(second));
                    // Include the distance covered while easing down to cruise.
                    float excess = Math.Max(0, Math.Max(first.Speed, second.Speed) - cruise);
                    float catchTime = (distance - PairCatch + excess * excess / 3.6f) / closing;
                    float required = catchTime + 6 + c.Severity * 2;
                    if (distance < minimumLead + Math.Abs(separation) ||
                        catchTime > 14 || catchTime < 1 + Math.Abs(separation) / 3 ||
                        Math.Min(left.Length - first.Along, right.Length - second.Along) < required * cruise + PairBuffer)
                    { blocker = "Insufficient lead, braking distance or runway for five seconds"; continue; }
                    if (!OpenRun(left, a, first, cruise, required) || !OpenRun(right, b, second, cruise, required))
                    { blocker = "Traffic or a crossing would interrupt the pair"; continue; }

                    var edge = Network.Constraints(left.Id, first.Along);
                    float score = (edge.Lanes == 2 ? 2 : 0) + (edge.Guarded ? 1 : 0) - edge.Shoulder * .4f
                        - 4 * missing - Math.Abs(catchTime - 6) * .1f;
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = PairAction(c, left, right, first, second, addLeft, addRight, cruise);
                }
            }
            if (best != null) blocker = null;
            return best;

            Driver Lead(Lane lane, float along)
            {
                var cars = occupancy[lane.Id];
                int index = Ahead(lane.Id, along);
                if (index >= cars.Count || Station(cars[index], lane.Id) - along > 215) return null;
                return cars[index];
            }
        }

        // Project along the road, not relative to the world axes. Positive
        // separation means the right car is leading, even on a curved link.
        private static float Longitudinal(Lane left, Driver first, Lane right, Driver second, out float width)
        {
            var point = left.At(first.Along, out var heading);
            float along = right.Project(point, out var parallel);
            right.At(along, out var tangent);
            width = Vector3.Dot(heading, tangent) > .99f ? Vector3.Distance(point, parallel) : 0;
            return second.Along - along;
        }

        private Intervention PairAction(DirectorContext c, Lane left, Lane right, Driver first,
            Driver second, bool addLeft, bool addRight, float cruise)
        {
            int missing = (addLeft ? 1 : 0) + (addRight ? 1 : 0);
            int generationA = first.TripGeneration, generationB = second.TripGeneration;
            float extra = Math.Max(ExtraReach(first), ExtraReach(second));
            bool deployed = false, holding = false, matched = false;
            int stable = 0, lost = 0, interrupted = 0;
            int holdTicks = 100 + (int)(40 * c.Severity);
            Intervention effect = null;

            void Release()
            {
                if (!deployed) return;
                first.PairSpeed = second.PairSpeed = 0;
                first.PairGoal = second.PairGoal = 0;
            }

            bool Placeable(Driver car, Lane road) =>
                Candidate(road, car.Along, car.Speed, allowOcclusion: true) != null;

            void Place(Driver car)
            {
                car.Id = ++nextId;
                Drivers.Add(car);
                occupancy[car.Lane].Insert(Ahead(car.Lane, car.Along), car);
            }

            EffectState Advance(DirectorContext frame)
            {
                if (!deployed)
                {
                    if (addLeft && !Placeable(first, left) || addRight && !Placeable(second, right) ||
                        missing > 0 && !ReserveSlot(true, missing, addLeft ? second : first)) return EffectState.Failed;
                    if (addLeft) Place(first);
                    if (addRight) Place(second);
                    deployed = true;
                    effect.Detail = $"NPCs #{first.Id} + #{second.Id}, lanes {left.Id}/{right.Id}, staged={missing}";
                }
                if (!PairDriver(first, left.Id) || !PairDriver(second, right.Id) ||
                    generationA != first.TripGeneration || generationB != second.TripGeneration ||
                    !PairRoad(left) || !PairRoad(right) || WrongWayLane >= 0 ||
                    Math.Min(left.Length - first.Along, right.Length - second.Along) < PairBuffer ||
                    RailExclusion(left.Id, first.Along, 45) || RailExclusion(right.Id, second.Along, 45))
                    return EffectState.Finished;

                bool here = frame.Lane >= 0 && Network.Lanes[frame.Lane].Road == left.Road &&
                    Network.Lanes[frame.Lane].From == left.From;
                if (here || frame.Corridor.Confirmed && frame.Corridor.Contains(left.Id)) lost = 0;
                else if (++lost > 20) return EffectState.Finished;
                float approach = here ? frame.Along * left.Length / Network.Lanes[frame.Lane].Length : 0;
                float gap = first.Along - approach;
                float delta = Longitudinal(left, first, right, second, out float width);
                if (width < 3.25f || width > 3.8f || Math.Abs(delta) > 16 || here && gap < -9 - extra)
                {
                    effect.Detail += here && gap < -9 ? ", player passed" : ", lanes or cars diverged";
                    return EffectState.Finished;
                }

                // Approach distances refer to the longer tail. No inward
                // steering is necessary when a full-width rig is involved.
                gap -= extra;
                float inset = extra > 0 ? 0 :
                    Math.Clamp((width - (first.Width + second.Width) * .5f - PairGap) * .5f, 0, MaxInset);
                if (here && !holding && stable < 6 && gap + Math.Min(delta, 0) <= 10)
                {
                    effect.Detail += ", caught before alignment";
                    return EffectState.Finished;
                }
                if (!here || gap + Math.Min(delta, 0) > 10)
                {
                    first.PairGoal = inset - first.LaneOffset;
                    second.PairGoal = -inset - second.LaneOffset;
                }
                float correction = Math.Clamp(.62f * delta + .25f * (second.Speed - first.Speed), -3, 3);
                first.PairSpeed = Math.Min(left.Speed * first.Desired, cruise + correction);
                second.PairSpeed = Math.Min(right.Speed * second.Desired, cruise - correction);
                float seam = width - (first.Width + second.Width) * .5f +
                    second.LaneOffset + second.PairTrim - first.LaneOffset - first.PairTrim;
                matched = Math.Abs(delta) < 1.1f && Math.Abs(first.Speed - second.Speed) < .35f &&
                    Math.Abs(first.Speed - cruise) < 1 && seam < 1.72f &&
                    Math.Abs(first.LaneOffset + first.PairTrim - inset) < .03f &&
                    Math.Abs(second.LaneOffset + second.PairTrim + inset) < .03f;
                stable = matched ? stable + 1 : 0;
                effect.TargetAlong = first.Along;
                if (!holding)
                {
                    effect.Phase = stable >= 6 ? "Paired" : "Matching";
                    if (!here || stable < 6 || gap + Math.Min(delta, 0) < CarLength || gap + Math.Max(0, delta) > PairCatch ||
                        frame.Lane != left.Id && frame.Lane != right.Id) return EffectState.Pending;
                    if (Math.Min(left.Length - first.Along, right.Length - second.Along) < PairBuffer + cruise * holdTicks * Dt)
                        return EffectState.Failed;
                    holding = true;
                    effect.Phase = "Holding";
                    effect.Detail += $", speed={first.Speed:F1} m/s gap={seam:F2}m player={gap:F1}m";
                }
                interrupted = matched ? 0 : interrupted + 1;
                return interrupted > 10 ? EffectState.Finished : EffectState.Active;
            }

            effect = new Intervention($"Pair on road {left.Road}", "Matching traffic", holdTicks, Advance, Release)
            {
                TargetLane = left.Id, TargetAlong = first.Along, Timeout = 360,
                ObjectiveNode = left.To, Phase = "Matching", Priority = 1.5f - .35f * missing,
                Effective = () => holding && matched
            };
            return effect;
        }
    }
}
