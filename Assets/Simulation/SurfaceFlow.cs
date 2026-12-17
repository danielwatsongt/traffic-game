using System;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private const int StopDwellTicks = 16;
        private const int DrainWaitTicks = 150;

        private bool IsSurfaceJunction(Lane lane) =>
            !lane.Freeway && !lane.Distributor &&
            Network.Controls[lane.To] != Control.Merge && !Network.IsFreewayPort(lane.To);

        private float SurfaceConnectorSpeed(Lane approach, Lane exit)
        {
            approach.At(approach.Length, out var heading);
            exit.At(0, out var departure);
            if (approach.To == Network.Trips?.RavineEast && exit.To != approach.From)
            {
                float cap = Network.FollowsRavineBend(approach, exit) ? 13 :
                    Vector3.Dot(heading, departure) > .5f ? 12 : 10;
                return Math.Min(cap, Math.Min(approach.Speed, exit.Speed));
            }
            if (Vector3.Dot(heading, departure) > .95f) return Math.Min(approach.Speed, exit.Speed);
            const float limit = 8;
            return Math.Min(limit, Math.Min(approach.Speed, exit.Speed));
        }

        private bool SurfaceConflict(Driver car, Driver other)
        {
            // The selected claimant rechecks admission against the same list.
            // A turning rig excludes other drivers, never its own reservation.
            if (car == other) return false;
            if (RigTurning(car) || RigTurning(other)) return true;
            if (car.Lane == other.Lane)
            {
                if (car.Next == other.Next) return false;
                var entry = Network.Lanes[car.Lane];
                // The two cars share an approach and then fan out. Preserve
                // longitudinal separation until the leader has left the box.
                if (entry.To == Network.Trips?.RavineEast &&
                    Network.Lanes[car.Next].To != entry.From && Network.Lanes[other.Next].To != entry.From)
                    return false;
            }
            // An already crossing car cannot block the whole phase after
            // clearing the shared pavement. Require two extra metres beyond
            // the sampled swept bodies. Keep shared exits and rigs exclusive.
            if (Network.IsBreakwater && other.InJunction && car.Next != other.Next &&
                car.Rig == null && other.Rig == null)
                return other.ConnectorT <= Network.LastConflict(other.Lane, other.Next, car.Lane, car.Next) + 2;
            return Network.MovementsConflict(car.Lane, car.Next, other.Lane, other.Next);
        }

        private float SurfaceRank(Driver car)
        {
            var lane = Network.Lanes[car.Lane];
            if (CanTurnRightOnRed(car, lane)) return float.NegativeInfinity;
            int age = RequiresStop(lane) ? car.SurfaceStopTicks : car.WaitTicks;
            float rank = age - (lane.Length - car.Along - StopSetback(lane)) * 2;
            if (Network.IsBreakwater && HasRightOfWay(lane)) return 1_000_000 + rank;
            if (HasRightOfWay(lane)) rank += 65;
            if (Network.Controls[lane.To] != Control.Signal || car.WaitTicks >= DrainWaitTicks)
                return rank;

            var exit = Network.Lanes[car.Next];
            // On a circular green, permissive left turns yield to through traffic.
            bool preferLeft = Network.Trips == null &&
                SignalPhase(lane.To) - (MajorSignalApproach(lane) ? 0 : 491 + signalShift[lane.To]) < 50;
            return rank + (Network.SignalLeftTurn(lane, exit) == preferLeft ? 150 : 0);
        }

        private void SelectSurfaceClaims()
        {
            // Eligibility does not change until ranking is complete. Compute
            // movement costs once per candidate, not once per comparison.
            foreach (var candidate in surfaceCandidates) candidate.ClaimRank = SurfaceRank(candidate);
            surfaceCandidates.Sort((a, b) =>
            {
                int rank = b.ClaimRank.CompareTo(a.ClaimRank);
                return rank != 0 ? rank : a.Id.CompareTo(b.Id);
            });
            foreach (var car in surfaceCandidates)
            {
                var lane = Network.Lanes[car.Lane];
                if (SurfaceEligibility(car, lane) != "" || ConflictingClaim(car, lane)) continue;
                // A long-waiting movement may drain conflicting streams. Its claim
                // is rebuilt each tick and depends on an open receiving lane.
                if ((car.WaitTicks < DrainWaitTicks || CanTurnRightOnRed(car, lane)) && CrossingConflict(car, lane)) continue;
                surfaceClaims[lane.To].Add(car);
            }
        }

        private bool ConflictingClaim(Driver car, Lane lane)
        {
            foreach (var other in surfaceClaims[lane.To])
                if (SurfaceConflict(car, other)) return true;
            return false;
        }

        private bool CrossingConflict(Driver car, Lane lane)
        {
            foreach (var other in crossings[lane.To])
                if (SurfaceConflict(car, other)) return true;
            return false;
        }

        private string SurfaceBlock(Driver car, Lane lane)
        {
            string block = SurfaceEligibility(car, lane);
            if (block != "") return block;
            if (ConflictingClaim(car, lane)) return "Approach priority";
            if (CrossingConflict(car, lane)) return "Connector reserved";
            return "";
        }

        private string SurfaceEligibility(Driver car, Lane lane)
        {
            if (Network.IsBreakwater && FreightTailInBox(lane.To)) return "Trailer clearing";
            if (!Network.AllowsMovement(lane.Id, car.Next)) return "Turn prohibited from this lane";
            if (BlockedJunctions.Contains(lane.To)) return "Junction blocked";
            if (CrossingBlocked(car, lane)) return "Occupied crossing";
            bool rightOnRed = CanTurnRightOnRed(car, lane);
            if (Network.Controls[lane.To] == Control.Signal && !SignalAllows(lane, Network.Lanes[car.Next]) &&
                !CanClearAmber(car, lane) && !RiskyRed(car, lane))
            {
                if (SignalFor(lane) == SignalAspect.Amber) return "Amber signal";
                if (!rightOnRed) return SignalFor(lane) == SignalAspect.LeftArrow ? "Left arrow only" : "Red signal";
                if (car.SurfaceStopTicks < StopDwellTicks) return "Stopping before right on red";
                if (YieldsToSignalTraffic(car, lane)) return "Yielding before right on red";
            }
            if (RequiresStop(lane) && car.SurfaceStopTicks < StopDwellTicks) return "Stop sign";
            if (!SurfaceStorageAvailable(car, lane.To)) return "Downstream occupied";
            if (PhysicalClearance(Network.Movement(lane.Id, car.Next), 0) < 6)
                return "Physical obstacle in connector";
            if (YieldsToPriorityTraffic(car, lane)) return "Approach priority";
            return "";
        }

        private bool CanTurnRightOnRed(Driver car, Lane lane)
        {
            if (car.Next < 0 || car.Character?.Id == "barbara" || Network.Controls[lane.To] != Control.Signal ||
                SignalFor(lane) != SignalAspect.Red) return false;
            var exit = Network.Lanes[car.Next];
            if (exit.To == lane.From || Network.FollowsRavineBend(lane, exit)) return false;
            lane.At(lane.Length, out var entryHeading);
            exit.At(0, out var exitHeading);
            return entryHeading.Z * exitHeading.X - entryHeading.X * exitHeading.Z > .2f;
        }

        private bool YieldsToSignalTraffic(Driver car, Lane lane)
        {
            foreach (int id in Network.Incoming[lane.To])
            {
                if (id == lane.Id) continue;
                var approach = Network.Lanes[id];
                if (SignalFor(approach) == SignalAspect.Red) continue;
                var queue = occupancy[id];
                if (queue.Count > 0)
                {
                    var lead = queue[queue.Count - 1];
                    if (lead.Lane == id && lead.Next >= 0 && !lead.InJunction &&
                        (SignalAllows(approach, Network.Lanes[lead.Next]) || CanClearAmber(lead, approach)) &&
                        approach.Length - lead.ObservedAlong <= StopSetback(approach) + Math.Max(2, lead.ObservedSpeed * 2) &&
                        SurfaceConflict(car, lead)) return true;
                }
                foreach (var body in obstructions[id])
                {
                    if (approach.Length - body.End > StopSetback(approach) + Math.Max(2, body.Speed * 2)) continue;
                    foreach (int exit in Network.LegalMovements[id])
                        if ((SignalAllows(approach, Network.Lanes[exit]) || SignalFor(approach) == SignalAspect.Amber) &&
                            Network.MovementsConflict(lane.Id, car.Next, id, exit)) return true;
                }
            }
            return false;
        }

        private bool YieldsToPriorityTraffic(Driver car, Lane lane)
        {
            var control = Network.Controls[lane.To];
            if (Network.IsBreakwater && (control == Control.Priority || control == Control.Roundabout))
                return WaitingForGap(car, lane);
            if ((control != Control.Priority && control != Control.Roundabout) ||
                HasRightOfWay(lane) || car.WaitTicks >= DrainWaitTicks) return false;
            foreach (int id in Network.Incoming[lane.To])
            {
                var approach = Network.Lanes[id];
                var queue = occupancy[id];
                if (!HasRightOfWay(approach) || queue.Count == 0) continue;
                var lead = queue[queue.Count - 1];
                if (lead.Lane != id || lead.Next < 0 || lead.InJunction || lead.SurfaceCommitted ||
                    approach.Length - lead.ObservedAlong > StopSetback(approach) + Math.Max(2, lead.ObservedSpeed * 1.5f))
                    continue;
                if (SurfaceConflict(car, lead) && SurfaceStorageAvailable(lead, lane.To) &&
                    PhysicalClearance(Network.Movement(id, lead.Next), 0) >= 6) return true;
            }
            return false;
        }

        private bool SurfaceStorageAvailable(Driver car, int node)
        {
            int receiving = car.Next;
            var exit = Network.Lanes[receiving];
            float room = exit.Length - (Network.IsFreewayPort(exit.To) ? 0 : StopSetback(exit));
            // Include those turning on red and already committed across the upstream junction.
            if (Rail != null && railApproach[receiving] is { } approach && approach.Hold)
                room = Math.Min(room, approach.Binding.Stop);
            foreach (var obstacle in obstructions[receiving])
                if (obstacle.End > -3) room = Math.Min(room, obstacle.Start);

            // Allocate storage for moving traffic and vehicles already on their
            // way across. A moving leader at the lane mouth still follows traffic
            // ahead, and need not clear a fixed distance before the next admission.
            // The first airport roundabout arc is shorter than a tractor and
            // trailer. It is a through movement, never a place to store a rig.
            // Require an empty arc and enough space beyond each legal spiral.
            // Ordinary conflict, gap and tail checks still protect both ends.
            if (car.Rig != null && exit.Class == RoadClass.Circulating && exit.Length < car.Length)
            {
                if (occupancy[receiving].Count != 0 || obstructions[receiving].Count != 0 ||
                    Network.LegalMovements[receiving].Length == 0) return false;
                foreach (var other in crossings[node])
                    if (other.Next == receiving) return false;
                foreach (var other in surfaceClaims[node])
                    if (other != car && other.Next == receiving) return false;
                foreach (int next in Network.LegalMovements[receiving])
                {
                    float space = TailClearance + car.Length * .5f + 2.8f;
                    if (Network.Lanes[next].Length - StopSetback(Network.Lanes[next]) < space) return false;
                    foreach (var obstacle in obstructions[next])
                        if (obstacle.End > -3 && obstacle.Start < space) return false;
                    var ahead = occupancy[next];
                    if (ahead.Count != 0 && Station(ahead[0], next) - ahead[0].Length * .5f < space) return false;
                    foreach (var other in crossings[exit.To])
                        if (other.Next == next) return false;
                    foreach (var other in surfaceClaims[exit.To])
                        if (other != car && other.Next == next) return false;
                }
                return true;
            }

            // On short industrial links, a stopped tractor can leave its
            // trailer in the previous box even though the cab fits. Two such
            // opposing entries then prevent either junction from clearing.
            // Reserve the rear clearance plus the standstill following gap.
            bool shortRig = car.Rig != null && exit.Length < 2 * (FreightRig.Length + TailClearance);
            float required = car.Length + 1.6f;
            if (shortRig)
                required = Math.Max(required, TailClearance + car.Length * .5f + 2.8f);
            foreach (var other in occupancy[receiving])
            {
                float station = Station(other, receiving);
                if (shortRig)
                {
                    // The moving queue can settle at the next stop line.
                    // Count full bodies, including a leader just past that line.
                    room = Math.Min(room, station - other.Length * .5f);
                    break;
                }
                if (station >= room) break;
                if (other.ObservedSpeed < 1)
                {
                    room = station;
                    break;
                }
                required += other.Length + 1.6f;
            }
            foreach (var other in crossings[node])
                if (other.Next == receiving) required += other.Length + 1.6f;
            foreach (var other in surfaceClaims[node])
                if (other != car && other.SurfaceCommitted && other.Next == receiving) required += other.Length + 1.6f;
            return room >= required;
        }

        private void AdvanceSurfaceConnector(Driver car, Lane lane, Lane movement)
        {
            float remaining = movement.Length - car.ConnectorT;
            Leader(car, car.Next, out float gap, out float speed, out int blocker, -remaining);
            float crossingGap = float.PositiveInfinity;
            foreach (var other in crossings[lane.To])
            {
                if (other.Lane != car.Lane || other.ConnectorT <= car.ConnectorT) continue;
                bool diverging = other.Next != car.Next;
                if (diverging && lane.To != Network.Trips?.RavineEast) continue;
                float distance = other.ConnectorT - car.ConnectorT - (diverging ? 6.2f : PairLength(car, other) + .65f);
                crossingGap = Math.Min(crossingGap, distance);
                if (distance >= gap) continue;
                gap = distance;
                speed = other.Speed;
                blocker = other.Id;
            }
            float physical = PhysicalClearance(movement, car.ConnectorT);
            if (physical < gap)
            {
                gap = physical;
                speed = 0;
                blocker = -1;
            }
            if (BlockedJunctions.Contains(lane.To)) gap = crossingGap = 0;
            float desired = SurfaceConnectorSpeed(lane, Network.Lanes[car.Next]) * car.Desired;
            car.TargetSpeed = desired;
            float acceleration = Follow(car, desired, gap, speed);
            if (car.Rig != null)
            {
                movement.At(car.ConnectorT,out var heading);
                acceleration = car.Rig.Limit(car.Speed,acceleration,heading.Y);
            }
            car.BrakeReason = acceleration < -.3f ?
                (float.IsPositiveInfinity(gap) ? "Surface connector speed" : "Connector clearance") : "";
            float progress = Math.Max(0, car.Speed + acceleration * Dt) * Dt;
            if (progress > gap)
            {
                Leader(car, car.Next, out float receivingGap, out _, out _, -remaining, includePlayer: false);
                float hardGap = Math.Min(crossingGap, Math.Min(receivingGap,
                    PhysicalClearance(movement, car.ConnectorT, includePlayer: false)));
                progress = Math.Min(progress, Math.Max(0, hardGap));
            }
            car.Speed = progress / Dt;
            car.ConnectorT += progress;
            car.StoppedTicks = progress < .25f * Dt ? car.StoppedTicks + 1 : 0;
            car.StopReason = car.StoppedTicks == 0 ? "" : "Connector clearance";
            car.BlockingId = blocker;
            if (car.ConnectorT >= movement.Length)
            {
                car.ObservedSpeed = car.Speed;
                CompleteConnector(car, lane, car.ConnectorT - movement.Length);
            }
        }
    }
}
