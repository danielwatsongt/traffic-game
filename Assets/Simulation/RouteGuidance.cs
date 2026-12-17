using System;
using System.Numerics;

namespace Commute.Simulation
{
    public enum NavigationStatus { NoRoadMatch, FindingRoute, EnRoute, Arrived }

    public enum ManeuverKind { Continue, Turn, UTurn, EnterRamp, Exit, Merge, Fork, Arrival }

    public enum ManeuverArrow { Straight, Left, Right, SlightLeft, SlightRight, UTurn, Destination }

    public readonly struct RouteManeuver
    {
        public ManeuverKind Kind { get; }
        public ManeuverArrow Arrow { get; }
        public string RoadName { get; }
        public float DistanceMeters { get; }
        public int FromLane { get; }
        public int ToLane { get; }
        public bool InProgress { get; }

        internal RouteManeuver(ManeuverKind kind, ManeuverArrow arrow, string name, float distance,
            int from, int to, bool inProgress = false)
        {
            Kind = kind;
            Arrow = arrow;
            RoadName = name;
            DistanceMeters = distance;
            FromLane = from;
            ToLane = to;
            InProgress = inProgress;
        }
    }

    internal static class RouteGuidance
    {
        public static (float meters, RouteManeuver? upcoming, RouteManeuver? following) Describe(PlayerRoute route)
        {
            var graph = route.Network;
            float distance = 0;
            RouteManeuver? upcoming = null, following = null;
            for (int i = 0; i < route.Legs.Count; i++)
            {
                var leg = route.Legs[i];
                var from = graph.Lanes[leg.DepartureLane];
                bool crossing = i == 0 && route.FirstConnectorRemaining >= 0;
                if (!crossing)
                {
                    float along = i == 0 ? route.StartAlong : 0;
                    foreach (var change in leg.LaneChanges)
                    {
                        distance += Math.Max(0, change.StartAlong - along);
                        distance += change.MetersFrom(graph, along);
                        along = change.TargetAlong;
                    }
                    distance += from.Length - along;
                }

                if (i + 1 == route.Legs.Count)
                {
                    if (route.Destination?.Facility is { } facility)
                        distance = Math.Max(0,distance - (from.Length - facility.EntryAlong));
                    Add(new RouteManeuver(ManeuverKind.Arrival, ManeuverArrow.Destination,
                        route.Destination?.Name ?? "Work", distance, from.Id, -1));
                    break;
                }

                int next = route.Legs[i + 1].EntryLane;
                if (!following.HasValue && Movement(graph, from, graph.Lanes[next], distance, crossing) is { } maneuver)
                    Add(maneuver);
                distance += crossing ? route.FirstConnectorRemaining : graph.Movement(from.Id, next).Length;
            }
            return (distance, upcoming, following);

            void Add(RouteManeuver maneuver)
            {
                if (!upcoming.HasValue) upcoming = maneuver;
                else if (!following.HasValue) following = maneuver;
            }
        }

        internal static bool IsUTurn(RoadNetwork graph, Lane from, Lane to)
        {
            if (to.To == from.From) return true;
            if (graph.Controls[from.To] == Control.Merge) return false;
            from.At(from.Length, out var entry);
            to.At(0, out var exit);
            // Sharp turns at skewed crossings and ramp terminals are still
            // ordinary turns. Reserve the arrow for near-antiparallel exits.
            return Vector2.Dot(Horizontal(entry), Horizontal(exit)) < -.94f;
        }

        private static RouteManeuver? Movement(RoadNetwork graph, Lane from, Lane to, float distance, bool crossing)
        {
            from.At(from.Length, out var entry);
            to.At(0, out var exit);
            var heading = Horizontal(entry);
            var departure = Horizontal(exit);
            float alignment = Vector2.Dot(heading, departure);
            float side = Side(heading, departure);
            var control = graph.Controls[from.To];
            bool fromHighway = from.Freeway || from.Distributor;
            bool toHighway = to.Freeway || to.Distributor;
            ManeuverKind kind;
            ManeuverArrow arrow;
            if (graph.IsBreakwater && graph.Trips.ExpressRoad >= 0)
            {
                if (to.Road == graph.Trips.ExpressRoad)
                    return new RouteManeuver(ManeuverKind.Fork,ManeuverArrow.SlightLeft,
                        "Express • skips B / 11 / S",distance,from.Id,to.Id,crossing);
                if (from.Road == graph.Trips.ExpressRoad)
                    return new RouteManeuver(ManeuverKind.Merge,ManeuverArrow.SlightRight,
                        "Spine • next 9 Crown",distance,from.Id,to.Id,crossing);
                if (from.Freeway && graph.FreewayDiverge[from.To])
                    foreach (int candidate in graph.Outgoing[from.To])
                        if (graph.Lanes[candidate].Road == graph.Trips.ExpressRoad)
                            return new RouteManeuver(ManeuverKind.Fork,ManeuverArrow.Straight,
                                "Spine • local exits",distance,from.Id,to.Id,crossing);
            }
            if (graph.IsBreakwater)
            {
                if (fromHighway && to.Class == RoadClass.Ramp && (!from.Distributor || !to.Distributor))
                    return new RouteManeuver(ManeuverKind.Exit, BreakwaterGuides.ForkSide(graph, from, to),
                        BreakwaterGuides.Destination(graph, from, to), distance, from.Id, to.Id, crossing);
                if (from.Name == "Narrows" && to.Name != from.Name ||
                    to.Name?.StartsWith("Exit 9 Crown", StringComparison.Ordinal) == true)
                    return new RouteManeuver(ManeuverKind.Fork, BreakwaterGuides.ForkSide(graph, from, to),
                        BreakwaterGuides.Destination(graph, from, to), distance, from.Id, to.Id, crossing);
                if (control == Control.Signal || control == Control.Priority)
                {
                    var signed = BreakwaterGuides.Turn(graph, from, to);
                    if (signed == ManeuverArrow.Straight && Label(from) == Label(to)) return null;
                    var instruction = signed == ManeuverArrow.UTurn ? ManeuverKind.UTurn :
                        to.Class == RoadClass.Ramp ? ManeuverKind.EnterRamp :
                        signed == ManeuverArrow.Straight ? ManeuverKind.Continue : ManeuverKind.Turn;
                    string name = to.Class == RoadClass.Ramp ? BreakwaterGuides.Destination(graph, from, to) : Label(to);
                    return new RouteManeuver(instruction, signed, name, distance, from.Id, to.Id, crossing);
                }
            }
            if (IsUTurn(graph, from, to))
            {
                kind = ManeuverKind.UTurn;
                arrow = ManeuverArrow.UTurn;
            }
            else if (fromHighway && !toHighway || from.Freeway && to.Distributor)
            {
                kind = ManeuverKind.Exit;
                arrow = ExitArrow();
            }
            else if (toHighway && (!fromHighway || from.Distributor && to.Freeway) ||
                control == Control.Merge && fromHighway && from.Auxiliary && from.Side > to.Side)
            {
                kind = ManeuverKind.Merge;
                arrow = fromHighway && from.Side > to.Side ? ManeuverArrow.SlightLeft : MergeArrow();
            }
            else if (!IsRamp(graph, from) && IsRamp(graph, to))
            {
                kind = ManeuverKind.EnterRamp;
                arrow = alignment < .82f ? TurnArrow(side) : BranchArrow();
            }
            else if (FindBranch(graph, from, to, heading) is { } other)
            {
                kind = ManeuverKind.Fork;
                arrow = fromHighway && toHighway && alignment >= .95f &&
                    Label(from) == Label(to) && Label(to) != Label(other)
                    ? ManeuverArrow.Straight
                    : SlightArrow(Side(heading, HorizontalOffset(LookAhead(to) - LookAhead(other))));
            }
            else if (alignment < .82f && control != Control.Merge)
            {
                kind = ManeuverKind.Turn;
                arrow = TurnArrow(side);
            }
            else if (Label(from) != Label(to))
            {
                kind = ManeuverKind.Continue;
                arrow = ManeuverArrow.Straight;
            }
            else return null;

            return new RouteManeuver(kind, arrow, Label(to), distance, from.Id, to.Id, crossing);

            ManeuverArrow BranchArrow()
            {
                if (FindBranch(graph, from, to, heading) is { } branch)
                    return SlightArrow(Side(heading, HorizontalOffset(LookAhead(to) - LookAhead(branch))));
                if (Math.Abs(side) > .1f) return SlightArrow(side);
                var offset = LookAhead(to) - from.Points[^1];
                float lateral = Side(heading, HorizontalOffset(offset));
                return SlightArrow(Math.Abs(lateral) > .75f ? lateral : 0);
            }

            ManeuverArrow ExitArrow()
            {
                // The driver's lane can be exit-only. Use the through carriageway as a
                // directional reference even when that lane cannot legally continue onto it.
                foreach (int id in graph.Outgoing[from.To])
                {
                    var through = graph.Lanes[id];
                    if (through.Freeway != from.Freeway || through.Distributor != from.Distributor ||
                        through.To == from.From || through.Road == to.Road) continue;
                    float lateral = Side(heading, HorizontalOffset(LookAhead(to) - LookAhead(through)));
                    if (Math.Abs(lateral) > .75f) return SlightArrow(lateral);
                }
                return BranchArrow();
            }

            ManeuverArrow MergeArrow()
            {
                foreach (int id in graph.Incoming[to.From])
                {
                    var through = graph.Lanes[id];
                    if (through.Id == from.Id || through.Freeway != to.Freeway || through.Distributor != to.Distributor)
                        continue;
                    var offset = through.At(through.Length - 20, out var throughHeading) - from.At(from.Length - 20, out _);
                    if (Vector2.Dot(heading, Horizontal(throughHeading)) < .82f) continue;
                    float lateral = Side(heading, HorizontalOffset(offset));
                    if (Math.Abs(lateral) > .75f) return SlightArrow(lateral);
                }
                return BranchArrow();
            }
        }

        private static Lane FindBranch(RoadNetwork graph, Lane from, Lane planned, Vector2 heading)
        {
            planned.At(0, out var plannedHeading);
            if (Vector2.Dot(heading, Horizontal(plannedHeading)) < .82f) return null;
            foreach (int id in graph.LegalMovements[from.Id])
            {
                var other = graph.Lanes[id];
                if (other.Road == planned.Road || other.To == from.From) continue;
                other.At(0, out var branchHeading);
                if (Vector2.Dot(heading, Horizontal(branchHeading)) >= .82f &&
                    Vector2.DistanceSquared(HorizontalOffset(LookAhead(planned) - LookAhead(other)), Vector2.Zero) > 9)
                    return other;
            }
            return null;
        }

        private static Vector3 LookAhead(Lane lane) => lane.At(25, out _);
        private static bool IsRamp(RoadNetwork graph, Lane lane) => lane.Class == RoadClass.Ramp ||
            lane.Class == RoadClass.Unclassified && !lane.Freeway && lane.Speed >= 20 &&
            (graph.Controls[lane.From] == Control.Merge || graph.Controls[lane.To] == Control.Merge);

        private static Vector2 HorizontalOffset(Vector3 offset) => new(offset.X, offset.Z);
        private static Vector2 Horizontal(Vector3 direction) => Vector2.Normalize(HorizontalOffset(direction));
        private static float Side(Vector2 heading, Vector2 direction) => heading.Y * direction.X - heading.X * direction.Y;
        private static ManeuverArrow TurnArrow(float side) => side > 0 ? ManeuverArrow.Right : ManeuverArrow.Left;
        private static ManeuverArrow SlightArrow(float side) => side > .01f ? ManeuverArrow.SlightRight :
            side < -.01f ? ManeuverArrow.SlightLeft : ManeuverArrow.Straight;

        internal static string Label(Lane lane)
        {
            if (!string.IsNullOrWhiteSpace(lane.Name)) return lane.Name;
            if (lane.Distributor) return "distributor road";
            return lane.Class switch
            {
                RoadClass.Freeway => "freeway",
                RoadClass.Ramp => "ramp",
                RoadClass.Arterial => "arterial",
                RoadClass.Collector => "collector road",
                RoadClass.Circulating => "roundabout",
                _ => lane.Freeway ? "freeway" : lane.Class == RoadClass.Unclassified && lane.Speed >= 17
                    ? "arterial" : "local road"
            };
        }
    }
}
