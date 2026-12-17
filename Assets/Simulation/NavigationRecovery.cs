using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class Navigation
    {
        // Unity supplies a static obstacle and ground-support query. The simulation
        // can also run independently using a conservative elevation check.
        public Func<Vector3, Vector3, bool> CanReach { get; set; }
        public int DirectorLane => projected || Recovering ? -1 : MatchedLane;
        public bool Recovering { get; private set; }
        public Vector3? RecoveryTarget { get; private set; }
        public float RecoveryMeters { get; private set; }
        public RailCrossing RecoveryCrossing { get; private set; }
        public string RecoveryLabel => !RecoveryTarget.HasValue ? "Looking for an opening" :
            RecoveryCrossing != null ? $"Road access at {RecoveryCrossing.Id}" :
            $"Rejoin {RouteGuidance.Label(graph.Lanes[ActiveRoute.Legs[0].EntryLane])}";

        private Vector3? lastPosition;
        private Vector3 travel, recoveryOrigin;
        private float reverseDistance;
        private bool projected;
        private int probeTick;
        private readonly List<(float score, int lane, float along, Vector3 point, RailCrossing crossing)> exits = new();

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            var d = a - b;
            return MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        }

        private Vector3 TravelDirection(Vector3 position, Vector3 forward, Vector3 velocity)
        {
            velocity.Y = 0;
            forward.Y = 0;
            bool slow = velocity.LengthSquared() <= 1.44f;
            var direction = !slow ? velocity :
                travel.LengthSquared() > .5f ? travel : forward;
            if (direction.LengthSquared() < .001f) direction = Vector3.UnitZ;
            direction = Vector3.Normalize(direction);
            if (lastPosition is { } last && (slow || Vector3.Dot(direction, travel) < -.5f) &&
                MatchedLane >= 0 && Vector3.DistanceSquared(last, position) < 400)
            {
                // Count net travel even at a crawl. Pauses retain progress, while
                // rocking back and forth or pivoting in place cannot accumulate it.
                reverseDistance = Math.Max(0, reverseDistance - Vector3.Dot(position - last, travel));
                if (reverseDistance < 5) direction = travel;
                else
                {
                    if (slow) direction = -travel;
                    reverseDistance = 0;
                }
            }
            else reverseDistance = 0;
            lastPosition = position;
            travel = direction;
            return direction;
        }

        private float CorridorReach(Lane lane)
        {
            if (lane.Freeway || lane.Distributor || lane.Class == RoadClass.Ramp)
                return lane.Width / 2 + 2.5f;
            // Reach across all opposing lanes on this road plus its verge.
            int count = graph.Lanes[graph.OutsideLane[lane.Id]].Side + 1;
            return (count + .5f) * lane.Width + 4;
        }

        // A two-way street shares one paved surface. Probe from the player
        // to its nearest lane, even when the routing anchor is across the road.
        // Divided highways have distinct road IDs and cannot use this shortcut.
        private bool CorridorAccessible(Vector3 position, Lane anchor, Vector3 point)
        {
            if (CanReach == null || HorizontalDistance(position, point) <= anchor.Width * .5f) return true;
            if (anchor.Freeway || anchor.Distributor || anchor.Class == RoadClass.Ramp)
                return CanReach(position, point);
            float best = HorizontalDistance(position, point);
            foreach (int id in nearby)
            {
                var candidate = graph.Lanes[id];
                if (candidate.Road != anchor.Road || id == anchor.Id) continue;
                candidate.Project(position, out var parallel);
                if (Math.Abs(parallel.Y - position.Y) > 2.4f) continue;
                float distance = HorizontalDistance(position, parallel);
                if (distance >= best) continue;
                if (distance <= candidate.Width * .5f) return true;
                best = distance;
                point = parallel;
            }
            return CanReach(position, point);
        }

        private bool Accessible(Vector3 from, Vector3 to, float width) =>
            HorizontalDistance(from, to) <= width * .5f || CanReach == null || CanReach(from, to);

        private void ClearRecovery()
        {
            Recovering = false;
            RecoveryTarget = null;
            RecoveryCrossing = null;
            RecoveryMeters = 0;
        }

        private bool UpdateRecovery(Vector3 position, bool switched)
        {
            // Detached poses never become physical observations on the recovery road.
            currentLane = MatchedLane = connectorTarget = -1;
            connectorRemaining = -1;
            Remaining = 0;
            laneChange = null;
            bool retry = !Recovering || switched || updateTick - probeTick >= SampleIntervalTicks ||
                Vector3.DistanceSquared(position, recoveryOrigin) > 18 * 18;
            if (retry)
            {
                probeTick = updateTick;
                recoveryOrigin = position;
                exits.Clear();
                if (!RailExits(position)) FieldExits(position);
                exits.Sort((a, b) =>
                {
                    int byCost = a.score.CompareTo(b.score);
                    if (byCost != 0) return byCost;
                    int byLane = a.lane.CompareTo(b.lane);
                    return byLane != 0 ? byLane : a.along.CompareTo(b.along);
                });

                PlayerRoute best = null;
                float bestCost = float.PositiveInfinity;
                int checks = 0, searches = 0;
                RecoveryTarget = null;
                RecoveryCrossing = null;
                foreach (var exit in exits)
                {
                    if (++checks > 18 || searches >= 4) break;
                    if (exit.crossing == null && CanReach != null && !CanReach(position, exit.point)) continue;
                    searches++;
                    var path = routing.Search(ReportedTraffic, exit.lane, exit.along, -1, -1, Preference, null);
                    if (path == null) continue;
                    float cost = exit.score / 7f + routing.Estimate(ReportedTraffic, path);
                    if (cost >= bestCost) continue;
                    bestCost = cost;
                    best = path;
                    RecoveryTarget = exit.point;
                    RecoveryCrossing = exit.crossing;
                }

                if (best == null && CanReach == null) return false;
                if (best != null || switched)
                {
                    if (!Recovering || switched || ActiveRoute?.Legs[0].EntryLane != best?.Legs[0].EntryLane)
                        RouteRevision++;
                    ClearPlans();
                    SetPlan((int)Preference, best);
                    suspendedRoute = null;
                }
                // With no supported exit, keep the last known legal plan on the map.
                // Never draw a line through an obstacle or present its turns as current.
                Recovering = true;
            }
            RecoveryMeters = RecoveryTarget is not { } target ? 0 :
                RecoveryCrossing is { } crossing
                    ? Math.Abs(graph.Rail.Project(graph.Rail.Breakwater ? crossing.Line : crossing.Light ? 1 : 0, position) - crossing.Along)
                    : Vector3.Distance(position, target);
            return true;
        }

        private bool RailExits(Vector3 position)
        {
            var rail = graph.Rail;
            if (rail == null) return false;
            int line = rail.ClosestLine(position);
            bool light = line != 0;
            float s = rail.Project(line, position);
            if (light && (s < 0 || s > rail.LineLength(line))) return false;
            var p = rail.LinePoint(line, s, 0);
            if (Math.Abs(position.Y - p.Y) > 2.4f ||
                HorizontalDistance(p, position) > 3.4f + (light || rail.Breakwater ? rail.LoopOffset(s) : 0)) return false;

            // A platform or parapet can separate a nearby pose from the track.
            // Probe the short access leg to either berth before tracing the line.
            bool OnTrack(Vector3 center) =>
                HorizontalDistance(position, center) <= 1 && Math.Abs(position.Y - center.Y) < 1.25f ||
                CanReach != null && CanReach(position, center);
            if (!OnTrack(rail.LinePoint(line, s)) &&
                (!light && !rail.Breakwater || rail.LoopOffset(s) == 0 || !OnTrack(rail.LinePoint(line, s, -1)))) return false;

            // Traced rail is only a distance estimate to known vehicle openings.
            // The route search starts on the crossing's road, never on a track.
            foreach (var crossing in rail.Crossings)
            {
                if (crossing.Light != light || rail.Breakwater && crossing.Line != line && crossing.Id != "L1") continue;
                float delta = crossing.Along - s;
                float distance = Math.Abs(delta);
                if (delta * (rail.Breakwater ? Vector3.Dot(travel, rail.LinePoint(line, s+1, 0) - p) : travel.Z) < 0) distance += 90;
                foreach (var binding in crossing.Lanes)
                {
                    var lane = graph.Lanes[binding.Lane];
                    float along = (binding.Start + binding.End) * .5f;
                    exits.Add((distance, lane.Id, along, lane.At(along, out _), crossing));
                }
            }
            return true;
        }

        private void FieldExits(Vector3 position)
        {
            graph.Nearby(position, 420, nearby);
            foreach (int id in nearby)
            {
                var lane = graph.Lanes[id];
                if (lane.Freeway || lane.Distributor || lane.Class == RoadClass.Ramp) continue;
                float station = lane.Project(position, out _);
                // Probe on each side of a blocked nearest point (e.g. a fence or house).
                for (int i = -2; i <= 2; i++)
                {
                    float along = station + i * 15;
                    if (along < 0 || along > lane.Length) continue;
                    var point = lane.At(along, out var heading);
                    float distance = HorizontalDistance(point, position);
                    float rise = Math.Abs(point.Y - position.Y);
                    if (distance > 420 || rise > 2.4f + (CanReach == null ? 0 : distance * .2f)) continue;
                    float score = distance + 5 * rise + 12 * (1 - Vector3.Dot(travel, heading));
                    exits.Add((score, lane.Id, along, point, null));
                }
            }
        }
    }
}
