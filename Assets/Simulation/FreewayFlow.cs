using System;
using System.Linq;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private int FreewayNext(Driver car, Lane approach, Lane planned)
        {
            // A household with a reserved bay can be forced past the last exit.
            // Only the recovery below inserts the boundary return in its route.
            if (car.ScheduledTrip && Network.PlayerOnly(planned) && drivingVisits.ContainsKey(car))
                return Network.AllowsMovement(approach.Id, planned.Id) ? planned.Id : -1;
            if (Network.IsRampTurnLane(planned) && car.RouteIndex + 1 < car.Route.Length)
            {
                int turnLane = RampLaneForTrip(car, planned, Network.Lanes[car.Route[car.RouteIndex + 1]]).Id;
                if (Network.AllowsMovement(approach.Id, turnLane)) return turnLane;
            }

            int sameRoad = -1;
            foreach (int id in Network.LegalMovements[approach.Id])
            {
                var departure = Network.Lanes[id];
                if (Network.PlayerOnly(departure)) continue;
                if (departure.Road != planned.Road || departure.To != planned.To) continue;
                if (departure.Auxiliary && Network.Trips.WeavingRoads.Contains(departure.Road))
                {
                    // Only traffic taking the upcoming exit stays in the outside lane.
                    // Through drivers keep the regular zipper merge into the mainline.
                    if (car.RouteIndex + 2 < car.Route.Length &&
                        LeavesCarriageway(departure, Network.Lanes[car.Route[car.RouteIndex + 2]]))
                        return id;
                    continue;
                }
                if (!departure.Auxiliary || !Network.Trips.ExitPocketStarts.Contains(approach.To))
                {
                    sameRoad = id;
                    continue;
                }
                if (car.RouteIndex + 1 < car.Route.Length &&
                    LeavesCarriageway(departure, Network.Lanes[car.Route[car.RouteIndex + 1]]))
                {
                    var exit = Network.Lanes[car.Route[car.RouteIndex + 1]];
                    if (departure.To == Network.Trips.TwoLaneExitPort &&
                        car.RouteIndex + 2 < car.Route.Length &&
                        !Network.AllowsMovement(id, RampLaneForTrip(car, exit,
                            Network.Lanes[car.Route[car.RouteIndex + 2]]).Id))
                    {
                        sameRoad = id;
                        continue;
                    }
                    return id;
                }
            }
            if (sameRoad >= 0 || approach.Length - car.Along > 43) return sameRoad;

            // Missed the pocket or remained on an exit-only lane. Follow the legal
            // pavement and recover the trip downstream instead of crossing the gore.
            var legal = Network.LegalMovements[approach.Id];
            foreach (int id in legal)
            {
                var departure = Network.Lanes[id];
                if (Network.PlayerOnly(departure)) continue;
                var continuation = TrafficRoute(departure.To, car.Destination, car.Rig != null ? FreightCost : Cost, approach.To);
                if (continuation.Length == 0 && departure.To != car.Destination) continue;
                return ReplanMissedExit(car, id, continuation, car.Destination);
            }

            // No ordinary route survived the missed turn. A household cannot
            // retire beyond the boundary while holding a real reservation.
            // Route over the physical turnaround, giving the long approach
            // time to make the required lane changes before its final diverge.
            if (car.ScheduledTrip && drivingVisits.TryGetValue(car, out var visit) && visit.Goal != null)
            {
                var door = visit.Goal.Approach;
                foreach (int id in legal)
                {
                    var departure = Network.Lanes[id];
                    if (Network.PlayerOnly(departure)) continue;
                    RouteQueries++;
                    var path = routing.Find(departure.To, door.From, lane =>
                        lane.To == door.From && !Network.AllowsMovement(lane.Id, door.Id)
                            ? float.PositiveInfinity : Cost(lane), approach.To, includePlayerReturns: true);
                    if (path.Length == 0) continue;
                    Array.Resize(ref path, path.Length + 1);
                    path[^1] = door.Id;
                    return ReplanMissedExit(car, id, path, door.To);
                }
                return -1;
            }

            // Ordinary outbound traffic still retires beyond the boundary.
            foreach (int id in legal)
            {
                var departure = Network.Lanes[id];
                if (!departure.Freeway || Network.PlayerOnly(departure)) continue;
                foreach (var gate in Network.Trips.Gateways)
                {
                    var continuation = TrafficRoute(departure.To, gate.Outbound,
                        lane => lane.Freeway ? Cost(lane) : float.PositiveInfinity, approach.To);
                    if (continuation.Length != 0 || departure.To == gate.Outbound)
                        return ReplanMissedExit(car, id, continuation, gate.Outbound);
                }
            }

            // A collector ramp can also commit a driver to a different corridor.
            foreach (int id in legal)
            {
                var departure = Network.Lanes[id];
                if (departure.Freeway || Network.PlayerOnly(departure)) continue;
                foreach (var gate in Network.Trips.Gateways)
                {
                    var continuation = TrafficRoute(departure.To, gate.Outbound, car.Rig != null ? FreightCost : Cost, approach.To);
                    if (continuation.Length != 0 || departure.To == gate.Outbound)
                        return ReplanMissedExit(car, id, continuation, gate.Outbound);
                }
            }
            return -1;
        }

        private int ReplanMissedExit(Driver car, int departure, int[] continuation, int destination)
        {
            car.Route = new[] { departure }.Concat(continuation).ToArray();
            car.RouteIndex = 0;
            car.Destination = destination;
            car.Decision = "Missed exit, rerouting";
            RouteRepairs++;
            return departure;
        }

        private static bool LeavesCarriageway(Lane current, Lane next) =>
            current.Freeway != next.Freeway || current.Distributor != next.Distributor;

        private Lane RampLaneForTrip(Driver car, Lane ramp, Lane exit)
        {
            if (!Network.IsDualRampRightTurn(ramp, exit)) return Network.LaneForPocket(ramp, exit);
            // Keep each through-trip's choice stable while it approaches the pocket.
            var right = Network.Lanes[Network.OutsideLane[ramp.Id]];
            return (car.Id & 1) == 0 ? Network.Lanes[right.Adjacent] : right;
        }

        private int FreewayPreparation(Driver car, Lane lane)
        {
            float distance = lane.Length - car.Along;
            var road = lane;
            if (Network.Trips.FreewayTurns != null)
            {
                // Preserve the requested destination through signed lane fans.
                // The express approach needs the median lane, not the outside.
                float horizon = car.Rig != null ? 720 : 500 + 220 * car.Courtesy;
                for (int i = car.RouteIndex; i < car.Route.Length && distance < horizon; i++)
                {
                    var next = Network.Lanes[car.Route[i]];
                    if (next.From != road.To || !Network.IsFreewayPort(road.To)) break;
                    // The off-map turnaround is hidden from ordinary routing and
                    // therefore is not always tagged as a signed diverge.
                    if (Network.FreewayDiverge[road.To] || car.ScheduledTrip && Network.PlayerOnly(next))
                    {
                        int bestSide = -1, bestDelta = int.MaxValue;
                        foreach (int id in Network.Incoming[road.To])
                        {
                            var feeder = Network.Lanes[id];
                            if (feeder.Road != road.Road) continue;
                            foreach (int legal in Network.LegalMovements[id])
                            {
                                if (Network.Lanes[legal].Road != next.Road) continue;
                                int delta = Math.Abs(feeder.Side - lane.Side);
                                if (delta < bestDelta) { bestDelta = delta; bestSide = feeder.Side; }
                            }
                        }
                        if (bestSide >= 0)
                        {
                            int outside = Network.OutsideLane[lane.Id];
                            return outside - Math.Max(0, Network.Lanes[outside].Side - bestSide);
                        }
                    }
                    distance += next.Length;
                    road = next;
                }
                return -1;
            }
            for (int i = car.RouteIndex; i < car.Route.Length && distance < 430; i++)
            {
                var next = Network.Lanes[car.Route[i]];
                if (road.To != next.From) break;
                if (Network.Trips.ExitOnlyPorts.Contains(road.To))
                {
                    int outside = Network.OutsideLane[lane.Id];
                    bool exiting = LeavesCarriageway(road, next);
                    if (exiting)
                    {
                        if (road.To == Network.Trips.TwoLaneExitPort && road.Id == lane.Id &&
                            i + 1 < car.Route.Length)
                        {
                            var ramp = RampLaneForTrip(car, next, Network.Lanes[car.Route[i + 1]]);
                            return ramp.Side == 0 ? Network.Lanes[outside].Adjacent : outside;
                        }
                        if (road.Id == lane.Id || !Network.Lanes[outside].Auxiliary) return outside;
                        if (lane.Auxiliary && Network.Trips.WeavingRoads.Contains(Network.Lanes[car.Route[car.RouteIndex]].Road))
                            return outside;
                        if (road.To == Network.Trips.TwoLaneExitPort && lane.To != road.To) return outside;
                        return Network.Lanes[outside].Adjacent;
                    }
                    if (Network.IsExitOnlyLane(lane))
                    {
                        var through = Network.Lanes[lane.Adjacent];
                        return Network.IsExitOnlyLane(through) ? through.Adjacent : through.Id;
                    }
                    if (lane.Auxiliary && road.Id != lane.Id && lane.Freeway &&
                        !Network.Trips.ExitPocketStarts.Contains(lane.To))
                        return lane.Adjacent;
                    return -1;
                }
                if (LeavesCarriageway(road, next)) break;
                distance += next.Length;
                road = next;
            }
            return -1;
        }

        private float FreewayApproachSpeed(Lane lane, float remaining)
        {
            if (lane.Freeway || lane.Distributor || !Network.IsFreewayPort(lane.To) || remaining > 125)
                return lane.Speed;
            foreach (int id in Network.LegalMovements[lane.Id])
            {
                var next = Network.Lanes[id];
                if (!next.Freeway || !next.Auxiliary) continue;
                // Increase speed only as the ramp straightens into its own lane.
                lane.At(lane.Length - remaining, out var heading);
                next.At(0, out var receiver);
                if (System.Numerics.Vector3.Dot(heading, receiver) < .985f) return lane.Speed;
                return lane.Speed + (next.Speed - lane.Speed) * (.38f * (1 - remaining / 125));
            }
            return lane.Speed;
        }

        private float FreewayExitApproach(Driver car, Lane lane, float acceleration, float remaining)
        {
            // A returning household must keep its booked destination. Preserve
            // room for a legal gap before the final lane change is out of reach.
            if (remaining < 300 && car.ScheduledTrip && car.RouteIndex < car.Route.Length &&
                Network.PlayerOnly(Network.Lanes[car.Route[car.RouteIndex]]) &&
                !Network.AllowsMovement(lane.Id, car.Route[car.RouteIndex]) && drivingVisits.ContainsKey(car))
            {
                float targetSpeed = MathF.Sqrt(5 * Math.Max(0, remaining - 110));
                if (targetSpeed < car.Speed)
                {
                    car.BrakeReason = "Waiting for boundary return lane";
                    return Math.Min(acceleration, Math.Max(-5, (targetSpeed - car.Speed) / Dt));
                }
            }
            if (!Network.IsExitOnlyLane(lane)) return acceleration;
            if (Network.LegalMovements[lane.Id].Length == 0) return acceleration;
            int next = Network.LegalMovements[lane.Id][0];
            float target = Network.Lanes[next].Speed * car.Desired;
            float approachSpeed = MathF.Sqrt(target * target + 3.6f * remaining);
            float braking = (approachSpeed - car.Speed) / Dt;
            if (braking >= acceleration) return acceleration;
            car.BrakeReason = "Decelerating in exit lane";
            return Math.Max(-4, braking);
        }

        private bool IsZipperMerge(int node, int receivingLane) =>
            receivingLane >= 0 && Network.Trips != null && Network.Trips.MergeNames.ContainsKey(node) &&
            Network.FeederLanes[receivingLane].Length > 1;

        private float MergeFollowingBlend(Driver car, Lane lane)
        {
            float approach = IsZipperMerge(lane.To, car.Next)
                ? Math.Clamp(1 - (lane.Length - car.Along) / 65, 0, 1) : 0;
            float departure = car.LastZipperExitTick >= 0
                ? Math.Clamp(1 - (Tick - car.LastZipperExitTick) * Dt / 6, 0, 1) : 0;
            return Math.Max(approach, departure);
        }

        private bool FeederBlocked(int lane, Driver head)
        {
            foreach (var obstacle in obstructions[lane])
                if (obstacle.End >= head.ObservedAlong && obstacle.Start <= Network.Lanes[lane].Length &&
                    !(obstacle.AlignedCenter < head.ObservedAlong)) return true;
            return false;
        }

        private Driver CompetingFeeder(Driver car, Lane approach, float distance)
        {
            if (!IsZipperMerge(approach.To, car.Next)) return null;
            var feeders = Network.FeederLanes[car.Next];
            if (Network.IsBreakwater && (feeders.Length > 2 || Network.Lanes[car.Next].Name == "Meadowbrook on"))
            {
                // A continuous queue from the circle can also deny a truck-sized
                // gap on the Ranch slip. Rotate from the last admission and keep
                // the next ready feeder's turn while the shared taper drains.
                int last = Array.IndexOf(feeders, lastMergeFeeder[car.Next]);
                for (int offset = 1; offset <= feeders.Length; offset++)
                {
                    int id = feeders[(last + offset) % feeders.Length];
                    var queue = occupancy[id];
                    if (queue.Count == 0) continue;
                    var head = queue[queue.Count - 1];
                    if (head.Lane != id || head.Next != car.Next || head.InJunction ||
                        head.Displaced || head.PreviousLane >= 0) continue;
                    float remaining = Network.Lanes[id].Length - Station(head, id);
                    if (remaining > Math.Max(18, head.ObservedSpeed * 1.5f)) continue;
                    // A stopped approach behind a barrier cannot use a turn.
                    // Let the others rotate until that obstruction is gone.
                    if (IncidentHold(head) || FeederBlocked(id, head) ||
                        PhysicalClearance(Network.Movement(id, head.Next), 0) < 6) continue;
                    if (head == car) return null;
                    return head;
                }
                return null;
            }
            float entryEta = distance / Math.Max(5, car.Speed);
            if (entryEta > 3.5f && (!Network.IsBreakwater || car.ObservedSpeed >= 5)) return null;
            foreach (int id in Network.FeederLanes[car.Next])
            {
                if (id == approach.Id || occupancy[id].Count == 0) continue;
                var other = occupancy[id][occupancy[id].Count - 1];
                if (other.Lane != id || other.Next != car.Next || other.InJunction) continue;
                float remaining = Network.Lanes[id].Length - Station(other, id);
                float eta = entryEta;
                float otherEta = remaining / Math.Max(5, other.ObservedSpeed);
                if (Network.IsBreakwater && car.ObservedSpeed < 5 && other.ObservedSpeed < 5 &&
                    Network.FeederLanes[car.Next].Length == 2)
                {
                    // A queue on a longer taper can hold a short-side truck
                    // well behind its entrance. Compare the two fronts relative
                    // to their shared receiving lane so both get a zipper turn.
                    float offset = Network.Movement(approach.Id, car.Next).Length -
                        Network.Movement(id, car.Next).Length;
                    if (Math.Abs(offset) > CarLength)
                    {
                        eta = Math.Max(0, distance + Math.Min(0, offset)) / 5;
                        otherEta = Math.Max(0, remaining - Math.Max(0, offset)) / 5;
                    }
                }
                if (eta > 3.5f) continue;
                if (otherEta > 3.5f || otherEta > eta + 1.65f) continue;
                if (eta > otherEta + 1.65f || lastMergeFeeder[car.Next] == approach.Id ||
                    lastMergeFeeder[car.Next] < 0 &&
                    (otherEta < eta || otherEta == eta && other.Id < car.Id))
                    return other;
            }
            return null;
        }

        private (float Gap, float Speed, string Reason, bool Vehicle) FreewayLead(Driver car, Lane approach,
            Lane movement, float station, bool includePlayer = true)
        {
            float tail = movement.Length - station;
            float gap = PhysicalClearance(movement, Math.Max(0, station), includePlayer) + Math.Max(0, -station);
            float speed = 0;
            bool vehicle = false;
            string reason = "Physical obstacle";
            if (BlockedJunctions.Contains(approach.To)) gap = Math.Max(0, -station);
            foreach (var other in crossings[approach.To])
            {
                if (other == car) continue;
                float room;
                if (other.Next == car.Next)
                {
                    var otherMovement = Network.Movement(other.Lane, other.Next);
                    float otherTail = otherMovement.Length - other.ConnectorT;
                    // Only a car already on the taper can have a follower.
                    // At the mouth another feeder may have entered this tick.
                    if (car.InJunction && otherTail >= tail) continue;
                    room = tail - otherTail - PairLength(car, other) - .65f;
                }
                else
                {
                    // Leader() protects the entry lane up to the seam. Once on
                    // the taper, two exits still share pavement near its start.
                    if (station < 0 || other.Lane != car.Lane || other.ConnectorT <= station) continue;
                    var branch = Network.Movement(other.Lane, other.Next);
                    var ahead = branch.At(other.ConnectorT, out _);
                    var parallel = movement.At(Math.Min(other.ConnectorT, movement.Length), out _);
                    if (System.Numerics.Vector3.DistanceSquared(ahead, parallel) >= 3 * 3) continue;
                    room = other.ConnectorT - station - PairLength(car, other) - .65f;
                }
                if (room >= gap) continue;
                gap = room;
                speed = other.Speed;
                vehicle = true;
                reason = "Following through taper";
            }
            var target = occupancy[car.Next];
            if (target.Count > 0)
            {
                var leader = target[0];
                float room = tail + Station(leader, car.Next) - PairLength(car, leader) - .65f;
                if (room < gap)
                {
                    gap = room;
                    speed = leader.ObservedSpeed;
                    vehicle = true;
                    reason = "Receiving lane traffic";
                }
            }
            foreach (var obstacle in obstructions[car.Next])
            {
                if (!includePlayer && obstacle.IsPlayer) continue;
                if (obstacle.AlignedCenter is float center && center < -tail) continue;
                float room = tail + obstacle.Start - car.Length * .5f;
                if (room >= gap) continue;
                gap = room;
                speed = obstacle.Speed;
                vehicle = false;
                reason = "Downstream obstruction";
            }
            return (gap, speed, reason, vehicle);
        }

        private float FollowFreewayPort(Driver car, Lane lane, float desired, float acceleration, float distance)
        {
            var movement = Network.Movement(lane.Id, car.Next);
            var lead = FreewayLead(car, lane, movement, -distance);
            bool tightMerge = lead.Vehicle && IsZipperMerge(lane.To, car.Next);
            float following = Follow(car, desired, lead.Gap, lead.Speed, MergeFollowingBlend(car, lane), tightMerge);
            if (following < acceleration - .05f && following < -.3f) car.BrakeReason = lead.Reason;
            acceleration = Math.Min(acceleration, following);

            if (CompetingFeeder(car, lane, distance) != null)
            {
                // Roll toward the entry while the other feeder takes its turn.
                // The admission check still holds the car if the slot is occupied.
                const float crawlSpeed = 2.5f;
                float yieldSpeed = MathF.Sqrt(crawlSpeed * crawlSpeed + 3.4f * distance);
                float yield = Math.Max(-1.7f, (yieldSpeed - car.Speed) / Dt);
                if (yield < acceleration)
                {
                    acceleration = yield;
                    car.BrakeReason = "Making room for zipper merge";
                }
            }
            return acceleration;
        }

        private bool FreewayCanAdvance(Driver car, Lane lane)
        {
            if (BlockedJunctions.Contains(lane.To)) return false;
            var movement = Network.Movement(lane.Id, car.Next);
            var lead = FreewayLead(car, lane, movement, 0);
            float closing = Math.Max(0, car.Speed - lead.Speed);
            float standstillGap = lead.Vehicle && IsZipperMerge(lane.To, car.Next) ? .375f : 1.5f;
            float minimumGap = standstillGap + closing * closing / 7f;
            return lead.Gap > minimumGap && CompetingFeeder(car, lane, 0) == null;
        }

        private string FreewayStopReason(Driver car, Lane lane)
        {
            if (CompetingFeeder(car, lane, 0) != null) return "Yielding at congested merge";
            var lead = FreewayLead(car, lane, Network.Movement(lane.Id, car.Next), 0);
            return float.IsPositiveInfinity(lead.Gap) ? "Accelerating" : lead.Reason;
        }

        private void AdvanceFreewayConnector(Driver car, Lane lane, Lane movement)
        {
            var next = Network.Lanes[car.Next];
            var lead = FreewayLead(car, lane, movement, car.ConnectorT);
            float rampSpeed = FreewayApproachSpeed(lane, 0);
            float fraction = Math.Clamp(car.ConnectorT / movement.Length, 0, 1);
            float limit = next.Auxiliary && next.Freeway && !lane.Freeway
                ? rampSpeed + (next.Speed - rampSpeed) * fraction : Math.Min(lane.Speed, next.Speed);
            float desired = limit * car.Desired;
            if (car.Id == SlowDriver) desired *= .65f;
            if (car.Id == FastDriver) desired *= 1.12f;
            car.TargetSpeed = desired;
            bool tightMerge = lead.Vehicle && IsZipperMerge(lane.To, car.Next);
            float acceleration = Follow(car, desired, lead.Gap, lead.Speed, MergeFollowingBlend(car, lane), tightMerge);
            if (car.Rig != null)
            {
                movement.At(car.ConnectorT,out var heading);
                acceleration = car.Rig.Limit(car.Speed,acceleration,heading.Y);
            }
            car.BrakeReason = acceleration < -.3f ? (float.IsPositiveInfinity(lead.Gap) ? "Ramp curve speed" : lead.Reason) : "";
            car.Speed = Math.Max(0, car.Speed + acceleration * Dt);
            if (car == respondingOfficer) car.Speed = Math.Min(car.Speed, ResponseSpeed);
            float progress = car.Speed * Dt;
            if (progress > lead.Gap)
                progress = Math.Min(progress, Math.Max(0, FreewayLead(car, lane, movement, car.ConnectorT,
                    includePlayer: false).Gap));
            if (progress < car.Speed * Dt) car.Speed = progress / Dt;
            car.ConnectorT += progress;
            car.StoppedTicks = progress < .25f * Dt ? car.StoppedTicks + 1 : 0;
            car.StopReason = car.StoppedTicks == 0 ? "" : lead.Reason;
            if (car.ConnectorT < movement.Length) return;
            CompleteConnector(car, lane, car.ConnectorT - movement.Length);
        }
    }
}
