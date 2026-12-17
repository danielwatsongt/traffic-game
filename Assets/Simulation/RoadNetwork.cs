
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class Lane
    {
        public readonly int Id, From, To, Road, Adjacent, Side;
        public readonly Vector3[] Points;
        public readonly float[] Distances;
        private readonly Vector3[] headings;
        private const int BlockSize = 12;
        private readonly (Vector3 min, Vector3 max)[] bounds;
        public readonly float Width, Speed;
        public readonly bool Freeway;
        public readonly RoadClass Class;
        public readonly string Name;
        public readonly float ChicaneCenter;
        public readonly bool LeftPocket, Distributor, Auxiliary;
        public const float ChicaneClearance = 35;
        public float Length => Distances[Distances.Length - 1];

        public Lane(int id, int from, int to, int road, int adjacent, int side,
            Vector3[] points, float width, float speed, bool freeway, RoadClass roadClass = RoadClass.Unclassified, int chicanePoint = -1, bool leftPocket = false, bool distributor = false, bool auxiliary = false, string name = null)
        {
            Id = id; From = from; To = to; Road = road; Adjacent = adjacent; Side = side;
            Points = points; Width = width; Speed = speed; Freeway = freeway; Class = roadClass;
            Distances = new float[points.Length];
            // Signals, yielding drivers and views repeatedly sample the same
            // baked tangent. Use the original segment vector, not a rounded
            // difference in cumulative distances, for exact heading parity.
            // Dense connector samples (id -1) are traversed briefly. Caching
            // all of them would allocate several MiB for seldom-read entries.
            if (id >= 0) headings = new Vector3[points.Length];
            for (int i = 1; i < points.Length; i++)
            {
                Distances[i] = Distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
                if (headings != null) headings[i] = Vector3.Normalize(points[i] - points[i - 1]);
            }
            if (points.Length > BlockSize + 1)
            {
                bounds = new (Vector3, Vector3)[(points.Length - 2) / BlockSize + 1];
                for (int block = 0; block < bounds.Length; block++)
                {
                    int start = block * BlockSize;
                    var min = points[start];
                    var max = min;
                    for (int i = start + 1; i <= start + BlockSize && i < points.Length; i++)
                    {
                        min = Vector3.Min(min, points[i]);
                        max = Vector3.Max(max, points[i]);
                    }
                    // Expand for rounding in a + (b - a) * t.
                    bounds[block] = (min - new Vector3(.01f), max + new Vector3(.01f));
                }
            }
            ChicaneCenter = chicanePoint < 0 ? -1 : Distances[chicanePoint];
            LeftPocket = leftPocket;
            Distributor = distributor;
            Auxiliary = auxiliary;
            Name = name;
        }

        public Vector3 At(float distance, out Vector3 forward)
        {
            distance = Math.Clamp(distance, 0, Length);
            int i = distance <= 0 ? 1 : distance >= Length ? Points.Length - 1 : Array.BinarySearch(Distances, distance);
            i = Math.Clamp(i < 0 ? ~i : i, 1, Points.Length - 1);
            forward = headings != null ? headings[i] : Vector3.Normalize(Points[i] - Points[i - 1]);
            return Points[i - 1] + forward * (distance - Distances[i - 1]);
        }

        public float Project(Vector3 position, out Vector3 closest)
        {
            float best = float.PositiveInfinity, along = 0;
            closest = Points[0];
            // Any sampled vertex gives an upper bound. Find it before the exact
            // search so a query near the far end can skip preceding segments.
            float limit = best;
            if (bounds != null)
                for (int i = 0; i < Points.Length - 1; i += BlockSize)
                {
                    float d = Vector3.DistanceSquared(position, Points[i]);
                    if (d < limit) limit = d;
                }
            for (int i = 1, block = 0; i < Points.Length; block++)
            {
                int end = Math.Min(Points.Length, i + BlockSize);
                if (bounds != null)
                {
                    var box = bounds[block];
                    float x = position.X, y = position.Y, z = position.Z;
                    float dx = x < box.min.X ? box.min.X - x : x > box.max.X ? x - box.max.X : 0;
                    float dz = z < box.min.Z ? box.min.Z - z : z > box.max.Z ? z - box.max.Z : 0;
                    float dy = y < box.min.Y ? box.min.Y - y : y > box.max.Y ? y - box.max.Y : 0;
                    if (dx * dx + dy * dy + dz * dz > limit)
                    {
                        i = end;
                        continue;
                    }
                }
                // Retain original segment order, including equal-distance ties.
                for (; i < end; i++)
                {
                    var a = Points[i - 1];
                    var delta = Points[i] - a;
                    float t = Math.Clamp(Vector3.Dot(position - a, delta) / delta.LengthSquared(), 0, 1);
                    var p = a + delta * t;
                    float square = Vector3.DistanceSquared(position, p);
                    if (square >= best) continue;
                    best = square; closest = p;
                    along = Distances[i - 1] + t * (Distances[i] - Distances[i - 1]);
                    limit = square;
                }
            }
            return along;
        }
    }

    public enum RoadClass { Unclassified, Local, Collector, Arterial, Freeway, Ramp, Circulating }
    public enum Control { Yield, Stop, Signal, Merge, Priority, Roundabout }

    public sealed partial class RoadNetwork
    {
        private const int TileSize = 100;
        private readonly Dictionary<(int, int), List<int>> tiles = new();
        public readonly Vector3[] Nodes;
        public readonly Lane[] Lanes;
        public readonly Control[] Controls;
        public readonly bool[] FreewayDiverge;
        public readonly int[][] Outgoing, Incoming, LaneChanges;
        public readonly int[] OutsideLane, ChicaneOpposingLane;
        public readonly int Home, Work;
        public readonly RegionalTrips Trips;
        public float VisibilityDistance => Trips == null ? 700 : 1150;
        private readonly float secondsPerMeter;
        private readonly Lane[] movements;
        private readonly int[] movementStart, departureIndex;
        private readonly Dictionary<(int, int, int, int), float> conflicts = new();
        private readonly Dictionary<(int, int), (Vector3 point, Vector2 heading)[]> sweptPaths = new();

        private readonly bool[] freewayPorts;
        public bool IsFreewayPort(int node) => (uint)node < freewayPorts.Length && freewayPorts[node];

        private static bool Carriageway(Lane lane) => lane.Freeway || lane.Distributor;

        public bool AllowsMovement(int from, int to) => Array.IndexOf(LegalMovements[from], to) >= 0;

        public readonly int[][] LegalMovements, FeederLanes;

        // A seam has two physical arms and an onward movement in each entering direction.
        public readonly bool[] Continuous;

        private bool SurfaceMovement(Lane from, Lane to)
        {
            int node = from.To;
            bool terminal = Outgoing[node].All(id => Lanes[id].To == from.From);
            if (to.To == from.From)
                return (terminal || Incoming[node].All(id => Lanes[id].From == from.From)) &&
                    from.Side == 0 && to.Side == 0;

            // An equal-width arterial that bends through a junction carries
            // parallel turn lanes. The signal still treats these as turns.
            bool pairedTurn = from.Class == RoadClass.Arterial && to.Class == RoadClass.Arterial &&
                from.Name == to.Name && Lanes[OutsideLane[from.Id]].Side == Lanes[OutsideLane[to.Id]].Side;
            bool through = Continuous[node] || pairedTurn || ForwardContinuation(from, to);
            if (through)
                return to.Side == Math.Min(from.Side, Lanes[OutsideLane[to.Id]].Side);

            // A single legal turn uses its near receiving lane. Where an approach
            // has only one way out, preserve parallel lanes through the turn.
            if (Outgoing[node].All(id => Lanes[id].To == from.From || Lanes[id].Road == to.Road))
                return to.Side == Math.Min(from.Side, Lanes[OutsideLane[to.Id]].Side);
            bool left = SignalLeftTurn(from, to);
            int outer = Lanes[OutsideLane[from.Id]].Side;
            // A three-lane road ending at a fork needs a use for its middle lane.
            // Pair the two right-turn lanes in order, merging if the ramp narrows.
            if (outer == 2 && !left && Outgoing[node].All(id => !ForwardContinuation(from, Lanes[id])))
                return from.Side > 0 && to.Side == Math.Max(0, Lanes[OutsideLane[to.Id]].Side + from.Side - outer);
            return left ? from.Side == 0 && to.Side == 0 :
                from.Id == OutsideLane[from.Id] && to.Id == OutsideLane[to.Id];
        }

        private bool LegalMovement(Lane from, Lane to)
        {
            if (IsBreakwater && Controls[from.To] == Control.Roundabout)
                return CircleMovement(from, to);
            if (IsBreakwater && !IsFreewayPort(from.To) && !IsRampTurnLane(from))
                return SurfaceMovement(from, to);
            if (Trips?.FreewayTurns != null && IsFreewayPort(from.To))
                return Trips.FreewayTurns.TryGetValue((from.Road, to.Road), out ulong mask) &&
                    (mask & (1UL << (8 * from.Side + to.Side))) != 0;
            if (IsRampTurnLane(from))
            {
                if (IsBreakwater && from.From == to.To) return false;
                if (IsDualRampRightTurn(from, to))
                    return to.Side == (from.Side == 0 ? 0 : Lanes[OutsideLane[to.Id]].Side);
                return from.Side == (SignalLeftTurn(from, to) ? 0 : 1);
            }
            if (!IsFreewayPort(from.To))
            {
                var through = SignalThroughLane(from, to);
                if (through != null) return through.Id == to.Id;
                return !HasArterialTurnLanes(from) || from.Side == 0 ||
                    (to.To != from.From && !SignalLeftTurn(from, to));
            }
            int outside = OutsideLane[to.Id];
            if (Carriageway(from) && from.Freeway == to.Freeway && from.Distributor == to.Distributor)
            {
                if (IsExitOnlyLane(from))
                    return false;
                // The auxiliary continues beside the original merge and diverge.
                // Keep each diagonal on its own side of the short linking road.
                if (from.Auxiliary && Trips.WeavingRoads.Contains(to.Road) && to.Side == from.Side - 1 ||
                    to.Auxiliary && Trips.WeavingRoads.Contains(from.Road) && to.Side == from.Side + 1)
                    return true;
                int continuous = Math.Min(from.Side, Lanes[outside].Side);
                return to.Side == continuous || Trips.ExitPocketStarts.Contains(from.To) &&
                    from.Id == OutsideLane[from.Id] && to.Id == outside && to.Side == from.Side + 1;
            }
            if (Carriageway(from) && !(from.Distributor && to.Freeway))
            {
                if (from.To == Trips.TwoLaneExitPort && IsRampTurnLane(to))
                    return IsExitOnlyLane(from) && to.Side == from.Side - (Lanes[OutsideLane[from.Id]].Side - 1);
                return from.Auxiliary && from.Id == OutsideLane[from.Id] &&
                    (!Carriageway(to) || to.Side == 0);
            }
            return !Carriageway(to) || to.Id == outside;
        }

        // Sampled, arc-length parameterized movement between two actual lane mouths.
        public Lane Movement(int incoming, int outgoing)
        {
            if ((uint)incoming >= Lanes.Length || (uint)outgoing >= Lanes.Length ||
                Lanes[incoming].To != Lanes[outgoing].From)
                throw new KeyNotFoundException($"No lane movement from {incoming} to {outgoing}.");
            return movements[movementStart[incoming] + departureIndex[outgoing]];
        }

        public Workplace Workplace { get; set; }
        public CrossingLayout Crosswalks { get; internal set; }
        public RailLayout Rail { get; internal set; }

        public RoadNetwork(Vector3[] nodes, Lane[] lanes, Control[] controls, int home, int work, Vector3[][] edges = null, RegionalTrips trips = null)
        {
            Trips = trips;
            freewayPorts = new bool[nodes.Length];
            if (trips?.FreewayPorts != null)
                foreach (int node in trips.FreewayPorts) freewayPorts[node] = true;
            Nodes = nodes; Lanes = lanes; Controls = controls; Home = home; Work = work;
            var outgoing = Enumerable.Range(0, nodes.Length).Select(_ => new List<int>()).ToArray();
            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                if (lane.Id != i || lane.Length <= 0 || lane.Speed <= 0 || lane.From == lane.To ||
                    lane.Distances.Zip(lane.Distances.Skip(1), (a, b) => b <= a).Any(x => x))
                    throw new ArgumentException("Invalid lane " + i);
                outgoing[lane.From].Add(i);
                for (int p = 1; p < lane.Points.Length; p++)
                {
                    var a = lane.Points[p - 1]; var b = lane.Points[p];
                    for (int x = Cell(Math.Min(a.X, b.X) - lane.Width); x <= Cell(Math.Max(a.X, b.X) + lane.Width); x++)
                    for (int z = Cell(Math.Min(a.Z, b.Z) - lane.Width); z <= Cell(Math.Max(a.Z, b.Z) + lane.Width); z++)
                    {
                        if (!tiles.TryGetValue((x, z), out var ids))
                            tiles[(x, z)] = ids = new List<int>();
                        if (ids.Count == 0 || ids[ids.Count - 1] != i) ids.Add(i);
                    }
                }
            }
            Outgoing = outgoing.Select(group => group.ToArray()).ToArray();
            // One compact row per approach, in its junction's outgoing order.
            // Preserve every geometric connector, even those restricted for a
            // particular road user. LegalMovements remains the admission rule.
            departureIndex = new int[lanes.Length];
            foreach (var exits in Outgoing)
                for (int j = 0; j < exits.Length; j++) departureIndex[exits[j]] = j;
            movementStart = new int[lanes.Length];
            int count = 0;
            foreach (var lane in lanes)
            {
                movementStart[lane.Id] = count;
                count += Outgoing[lane.To].Length;
            }
            movements = new Lane[count];
            var incoming = Enumerable.Range(0, nodes.Length).Select(_ => new List<int>()).ToArray();
            foreach (var lane in lanes) incoming[lane.To].Add(lane.Id);
            OutsideLane = lanes.Select(lane => Outgoing[lane.From]
                .Where(id => lanes[id].Road == lane.Road && lanes[id].To == lane.To)
                .OrderByDescending(id => lanes[id].Side).First()).ToArray();
            Incoming = incoming.Select(group => group.ToArray()).ToArray();
            Continuous = new bool[nodes.Length];
            if (IsBreakwater)
                for (int node = 0; node < nodes.Length; node++)
                    Continuous[node] = Controls[node] == Control.Yield && !IsFreewayPort(node) &&
                        !IsJunction(node) && Incoming[node].Length > 0 &&
                        Incoming[node].Select(id => lanes[id].From).Distinct().Count() == 2 &&
                        Incoming[node].All(id =>
                            Outgoing[node].Any(next => lanes[next].To != lanes[id].From));
            LegalMovements = lanes.Select(lane => Outgoing[lane.To]
                .Where(next => LegalMovement(lane, lanes[next])).ToArray()).ToArray();
            ChicaneOpposingLane = lanes.Select(lane => lane.ChicaneCenter < 0 ? -1 : Outgoing[lane.To]
                .First(id => lanes[id].Road == lane.Road && lanes[id].To == lane.From)).ToArray();
            var feeders = lanes.Select(_ => new List<int>()).ToArray();
            foreach (var lane in lanes)
                if (IsFreewayPort(lane.To))
                    foreach (int next in LegalMovements[lane.Id]) feeders[next].Add(lane.Id);
            FeederLanes = feeders.Select(list => list.ToArray()).ToArray();
            LaneChanges = lanes.Select(lane => Outgoing[lane.From].Where(id =>
            {
                var other = lanes[id];
                return other.To == lane.To && other.Road == lane.Road &&
                    Math.Abs(other.Side - lane.Side) == 1 &&
                    (lane.Adjacent == id || other.Adjacent == lane.Id);
            }).ToArray()).ToArray();
            FreewayDiverge = new bool[nodes.Length];
            if (Trips != null)
                for (int node = 0; node < nodes.Length; node++)
                    FreewayDiverge[node] = Controls[node] == Control.Merge &&
                        Incoming[node].Select(id => lanes[id].Road).Distinct().Count() == 1 &&
                        Outgoing[node].Select(id => lanes[id].Road).Distinct().Count() > 1;
            foreach (var lane in lanes)
            foreach (int next in Outgoing[lane.To])
            {
                var target = lanes[next];
                var start = lane.At(lane.Length, out var startHeading);
                var end = target.At(0, out var endHeading);
                float span = Vector3.Distance(start, end);
                float handle = Math.Clamp(span * .43f, 2, 45);
                // Use circular-arc handles for paired bends. Clipping a control
                // point (which is off the path) pinches the outer arc inward.
                if (Continuous[lane.To] && target.To != lane.From)
                {
                    float cosine = Math.Clamp(Vector3.Dot(startHeading, endHeading), -.99f, 1);
                    float half = MathF.Sqrt((1 + cosine) * .5f);
                    handle = span * (2f / 3) / (1 + half);
                }
                var outline = edges?[lane.To];
                var a = start + startHeading * handle;
                var b = end - endHeading * handle;
                bool OnDeck()
                {
                    if (!Continuous[lane.To])
                        return SurfaceHeight(a, nodes[lane.To], outline, out _) &&
                            SurfaceHeight(b, nodes[lane.To], outline, out _);
                    // Test the curve itself. Tight outer bends can leave the deck
                    // even when the two lane mouths are correctly supported.
                    for (int j = 1; j < 32; j++)
                    {
                        float t = j / 32f, u = 1 - t;
                        var sample = start * (u * u * u) + a * (3 * u * u * t) +
                            b * (3 * u * t * t) + end * (t * t * t);
                        if (!SurfaceHeight(sample, nodes[lane.To], outline, out _)) return false;
                    }
                    return true;
                }
                while (outline != null && handle > .15f && !OnDeck())
                {
                    handle *= .68f;
                    a = start + startHeading * handle;
                    b = end - endHeading * handle;
                }
                var points = new Vector3[Math.Clamp((int)(span * 2), 16, 140)];
                for (int i = 0; i < points.Length; i++)
                {
                    float t = (1 - MathF.Cos(MathF.PI * i / (points.Length - 1))) * .5f, u = 1 - t;
                    points[i] = start * (u * u * u) + a * (3 * u * u * t)
                        + b * (3 * u * t * t) + end * (t * t * t);
                    if (outline != null && i > 0 && i < points.Length - 1 &&
                        SurfaceHeight(points[i], nodes[lane.To], outline, out float y))
                    {
                        // Blend into the deck just inside the mouth. The first and last samples
                        // retain the approach slope, so pitch does not kink at the seam.
                        // At long Breakwater merge tapers the original normalized
                        // blend can leave a vehicle hovering for over 20 metres.
                        float easing = IsBreakwater ? Math.Max(9, span / 2) : 9;
                        float blend = Math.Clamp(Math.Min(t, 1 - t) * easing, 0, 1);
                        blend = blend * blend * (3 - 2 * blend);
                        points[i].Y += (y - points[i].Y) * blend;
                    }
                }
                movements[movementStart[lane.Id] + departureIndex[next]] = new Lane(-1, lane.To, lane.To, lane.Road, -1, 0,
                    points, lane.Width, lane.Speed, lane.Freeway && target.Freeway);
            }
            secondsPerMeter = lanes.Min(lane => lane.Length / lane.Speed /
                Vector3.Distance(Nodes[lane.From], Nodes[lane.To]));
        }

        private static bool SurfaceHeight(Vector3 position, Vector3 center, Vector3[] outline, out float y)
        {
            var p = position - center;
            for (int i = 0; i < outline.Length; i++)
            {
                var a = outline[i] - center;
                var b = outline[(i + 1) % outline.Length] - center;
                float det = a.X * b.Z - a.Z * b.X;
                if (Math.Abs(det) < .00001f) continue;
                float u = (p.X * b.Z - p.Z * b.X) / det;
                float v = (a.X * p.Z - a.Z * p.X) / det;
                if (u < -.0001f || v < -.0001f || u + v > 1.0001f) continue;
                y = center.Y + u * a.Y + v * b.Y;
                return true;
            }
            y = position.Y;
            return false;
        }

        public bool MovementsConflict(int incoming, int outgoing, int otherIncoming, int otherOutgoing)
        {
            if (incoming == otherIncoming || outgoing == otherOutgoing) return true;
            return !float.IsNegativeInfinity(LastConflict(incoming, outgoing, otherIncoming, otherOutgoing));
        }

        // Station of the last overlapping footprint on the first movement.
        // Include the approach and departure extensions, just as for admission.
        internal float LastConflict(int incoming, int outgoing, int otherIncoming, int otherOutgoing)
        {
            var key = (incoming, outgoing, otherIncoming, otherOutgoing);
            if (conflicts.TryGetValue(key, out float cached)) return cached;
            var one = SweptPath(incoming, outgoing);
            var two = SweptPath(otherIncoming, otherOutgoing);
            for (int i = one.Length - 1; i >= 0; i--)
            foreach (var b in two)
            {
                var a = one[i];
                var delta = a.point - b.point;
                if (Math.Abs(delta.Y) > 1.25f || delta.LengthSquared() > 5.5f * 5.5f) continue;
                var separation = new Vector2(delta.X, delta.Z);
                var sideA = new Vector2(a.heading.Y, -a.heading.X);
                var sideB = new Vector2(b.heading.Y, -b.heading.X);
                float longitudinal = Math.Abs(Vector2.Dot(a.heading, b.heading));
                float lateral = Math.Abs(Vector2.Dot(a.heading, sideB));
                const float halfLength = 2.5f, halfWidth = 1.15f;
                float length = halfLength * (1 + longitudinal) + halfWidth * lateral;
                float width = halfWidth * (1 + longitudinal) + halfLength * lateral;
                if (Math.Abs(Vector2.Dot(separation, a.heading)) > length ||
                    Math.Abs(Vector2.Dot(separation, b.heading)) > length ||
                    Math.Abs(Vector2.Dot(separation, sideA)) > width ||
                    Math.Abs(Vector2.Dot(separation, sideB)) > width) continue;
                float extension = SweepExtension(incoming);
                float lengthWithEnds = Movement(incoming, outgoing).Length + 2 * extension;
                return conflicts[key] = i * lengthWithEnds / (one.Length - 1) - extension;
            }
            conflicts[(otherIncoming, otherOutgoing, incoming, outgoing)] = float.NegativeInfinity;
            return conflicts[key] = float.NegativeInfinity;
        }

        private float SweepExtension(int incoming) =>
            Trips == null ? 5 : Controls[Lanes[incoming].To] == Control.Merge ? 14 : 11;

        private (Vector3 point, Vector2 heading)[] SweptPath(int incoming, int outgoing)
        {
            if (sweptPaths.TryGetValue((incoming, outgoing), out var cached)) return cached;
            var entry = Lanes[incoming];
            var movement = Movement(incoming, outgoing);
            var exit = Lanes[outgoing];
            float extension = SweepExtension(incoming);
            int samples = (int)MathF.Ceiling(movement.Length + 2 * extension);
            var path = new (Vector3 point, Vector2 heading)[samples + 1];
            for (int i = 0; i <= samples; i++)
            {
                float at = i * ((movement.Length + 2 * extension) / samples) - extension;
                Vector3 point, forward;
                if (at < 0) point = entry.At(entry.Length + at, out forward);
                else if (at > movement.Length) point = exit.At(at - movement.Length, out forward);
                else point = movement.At(at, out forward);
                path[i] = (point, Vector2.Normalize(new Vector2(forward.X, forward.Z)));
            }
            return sweptPaths[(incoming, outgoing)] = path;
        }

        public int FreewayLaneByRamp(Lane freeway, Lane ramp)
        {
            if (Trips != null) return OutsideLane[freeway.Id];
            if (freeway.Class == RoadClass.Freeway && Lanes[OutsideLane[freeway.Id]].Side == 2)
                return OutsideLane[freeway.Id];
            bool exiting = freeway.To == ramp.From;
            freeway.At(exiting ? freeway.Length : 0, out var heading);
            var rampSide = exiting ? Nodes[ramp.To] - Nodes[ramp.From] : Nodes[ramp.From] - Nodes[ramp.To];
            if (heading.Z * rampSide.X - heading.X * rampSide.Z >= 0) return OutsideLane[freeway.Id];
            return Outgoing[freeway.From].First(id => Lanes[id].Road == freeway.Road &&
                Lanes[id].To == freeway.To && Lanes[id].Side == 0);
        }

        private static int Cell(float value) => (int)Math.Floor(value / TileSize);

        public void Nearby(Vector3 position, float radius, HashSet<int> results)
        {
            results.Clear();
            for (int x = Cell(position.X - radius); x <= Cell(position.X + radius); x++)
            for (int z = Cell(position.Z - radius); z <= Cell(position.Z + radius); z++)
                if (tiles.TryGetValue((x, z), out var bucket))
                    results.UnionWith(bucket);
        }

        public int[] MovementRoute(RegionalMovement test)
        {
            int[] RampLeg(int from, int to) => Route(from, to,
                lane => lane.Class == RoadClass.Ramp ? lane.Length / lane.Speed : float.PositiveInfinity);
            int[] core;
            if (test.Via is { Length: 2 } surface)
            {
                var local = Route(surface[0], surface[1], lane => lane.Freeway || lane.Class == RoadClass.Ramp
                    ? float.PositiveInfinity : lane.Length / lane.Speed);
                var offRamp = RampLeg(test.From, surface[0]);
                var onRamp = RampLeg(surface[1], test.To);
                if (offRamp.Length == 0 || local.Length == 0 || onRamp.Length == 0) return Array.Empty<int>();
                core = offRamp.Concat(local).Concat(onRamp).ToArray();
            }
            else
                core = test.Through
                    ? Route(test.From, test.To, lane => lane.Freeway ? lane.Length / lane.Speed : float.PositiveInfinity)
                    : RampLeg(test.From, test.To);
            if (core.Length == 0) return core;

            int ApproachRank(Lane lane, bool local) => local
                ? lane.Class == RoadClass.Arterial ? 0 : 1
                : lane.Freeway ? 0 : lane.Class == RoadClass.Ramp ? 1 : 2;
            int before = Incoming[test.From].OrderBy(id => ApproachRank(Lanes[id], test.Name.EndsWith("on-ramp", StringComparison.Ordinal)))
                .ThenByDescending(id => Lanes[id].Side).First();
            int after = Outgoing[test.To].OrderBy(id => ApproachRank(Lanes[id], test.Name.EndsWith("off-ramp", StringComparison.Ordinal)))
                .ThenByDescending(id => Lanes[id].Side).First();
            var route = new[] { before }.Concat(core).Append(after).ToArray();
            if (Trips.FreewayPorts == null)
                return route.Select(id => Lanes[id].Freeway ? OutsideLane[id] : id).ToArray();
            // The validation path needs a usable lane at each seam. A long
            // auxiliary can be left between seams as a driver would change lanes.
            for (int i = route.Length - 2; i >= 0; i--)
            {
                Lane current = Lanes[route[i]];
                int next = route[i + 1];
                if (IsRampTurnLane(current))
                {
                    route[i] = LaneForPocket(current, Lanes[next]).Id;
                    if (IsDualRampRightTurn(current, Lanes[next]))
                        route[i + 1] = DualRampReceivingLane(current, Lanes[next]);
                    continue;
                }
                if (!Carriageway(current)) continue;
                int best = Outgoing[current.From].Where(id =>
                    Lanes[id].Road == current.Road && AllowsMovement(id, next)).DefaultIfEmpty(-1).First();
                if (best >= 0) route[i] = best;
            }
            for (int i = 1; i < route.Length; i++)
            {
                Lane current = Lanes[route[i]];
                if (AllowsMovement(route[i - 1], current.Id)) continue;
                int best = LegalMovements[route[i - 1]].Where(id => Lanes[id].Road == current.Road)
                    .DefaultIfEmpty(-1).First();
                if (best >= 0) route[i] = best;
            }
            return route;
        }

        public bool PlayerOnly(Lane lane) => Trips?.PlayerReturnRoads?.Contains(lane.Road) == true;

        public bool IsExternalDestination(int node) => Trips != null && Trips.Gateways.Any(gate => gate.Outbound == node);

        public int JunctionCount => Enumerable.Range(0, Nodes.Length).Count(IsJunction);

        public bool IsJunction(int node) =>
            Outgoing[node].Select(id => Lanes[id].To).Concat(Incoming[node].Select(id => Lanes[id].From))
                .Distinct().Count() >= 3;

        public (int reachable, int returning) CommuteConnectivity()
        {
            int Reach(int[][] edges, bool reverse)
            {
                var seen = new HashSet<int> { Home };
                if (Trips?.PlayerReturnRoads != null)
                    foreach (var gate in Trips.Gateways) seen.Add(reverse ? gate.Outbound : gate.Inbound);
                var pending = new Queue<int>(seen);
                while (pending.Count > 0)
                {
                    foreach (int id in edges[pending.Dequeue()])
                    {
                        if (PlayerOnly(Lanes[id])) continue;
                        int next = reverse ? Lanes[id].From : Lanes[id].To;
                        if (seen.Add(next)) pending.Enqueue(next);
                    }
                }
                if (Trips?.PlayerReturnRoads != null)
                {
                    // External sources/sinks and the player return bend are
                    // deliberately one-way or outside NPC reachability.
                    foreach (var lane in Lanes.Where(PlayerOnly))
                        if (Incoming[lane.To].All(i => PlayerOnly(Lanes[i])) &&
                            Outgoing[lane.To].All(i => PlayerOnly(Lanes[i]))) seen.Add(lane.To);
                }
                return seen.Count;
            }

            return (Reach(Outgoing, false), Reach(Incoming, true));
        }

        public bool LeftTurn(Lane approach, Lane exit)
        {
            var heading = Nodes[approach.To] - Nodes[approach.From];
            var departure = Nodes[exit.To] - Nodes[exit.From];
            return heading.Z * departure.X - heading.X * departure.Z < -.2f * heading.Length() * departure.Length();
        }

        public bool IsRampTurnLane(Lane lane) =>
            lane.Class == RoadClass.Ramp && Trips?.RampTurnTerminals?.Contains(lane.To) == true &&
            Lanes[OutsideLane[lane.Id]].Side == 1;

        public bool IsDualRampRightTurn(Lane ramp, Lane exit) =>
            ramp.From == Trips?.TwoLaneExitPort && IsRampTurnLane(ramp) && exit.Class == RoadClass.Arterial &&
            Lanes[OutsideLane[exit.Id]].Side > 0 && !SignalLeftTurn(ramp, exit);

        public int DualRampReceivingLane(Lane ramp, Lane exit) =>
            LegalMovements[ramp.Id].First(id => Lanes[id].Road == exit.Road && Lanes[id].To == exit.To);

        public bool IsExitOnlyLane(Lane lane) =>
            lane.Auxiliary && Trips?.ExitOnlyPorts.Contains(lane.To) == true &&
            Lanes[OutsideLane[lane.Id]].Side - lane.Side < (lane.To == Trips.TwoLaneExitPort ? 2 : 1);

        public bool HasArterialTurnLanes(Lane lane) =>
            Trips != null && lane.Class == RoadClass.Arterial &&
            (Controls[lane.To] == Control.Signal || IsBreakwater && Controls[lane.To] == Control.Priority) &&
            Lanes[OutsideLane[lane.Id]].Side > 0;

        public Lane SignalThroughLane(Lane approach, Lane exit)
        {
            if (!HasArterialTurnLanes(approach) || exit.Class != RoadClass.Arterial) return null;
            approach.At(approach.Length, out var heading);
            exit.At(0, out var departure);
            if (Vector3.Dot(heading, departure) < .90f && !FollowsRavineBend(approach, exit)) return null;

            int side = Math.Min(approach.Side, Lanes[OutsideLane[exit.Id]].Side);
            if (exit.Side == side) return exit;
            foreach (int id in Outgoing[exit.From])
            {
                var parallel = Lanes[id];
                if (parallel.Road == exit.Road && parallel.To == exit.To && parallel.Side == side)
                    return parallel;
            }
            return null;
        }

        // FreightEast–SouthValley bends through the junction. Treat it as one
        // continuous three-lane arterial, even at its 29 degree change in heading.
        public bool FollowsRavineBend(Lane approach, Lane exit) =>
            Trips?.RavineEast == approach.To && approach.Class == RoadClass.Arterial &&
            exit.Class == RoadClass.Arterial && exit.To != approach.From;

        internal static bool ForwardContinuation(Lane from, Lane to)
        {
            if (from.From == to.To) return false;
            from.At(from.Length, out var a);
            to.At(0, out var b);
            float alignment = Vector3.Dot(a, b);
            return alignment >= .85f || from.Name == to.Name && alignment > .45f;
        }

        public bool SignalLeftTurn(Lane approach, Lane exit)
        {
            if (exit.To == approach.From || FollowsRavineBend(approach, exit) ||
                IsBreakwater && (Continuous[approach.To] || ForwardContinuation(approach, exit))) return false;
            approach.At(approach.Length, out var heading);
            exit.At(0, out var departure);
            return (Trips == null || Vector3.Dot(heading, departure) < .90f) &&
                heading.Z * departure.X - heading.X * departure.Z < -.2f;
        }

        // Route entries identify a directed road. Only the local handoff requires
        // a particular legal lane pair, including signed fans and turn pockets.
        internal bool Feeds(Lane lane, Lane exit)
        {
            foreach (int id in LegalMovements[lane.Id])
                if (Lanes[id].Road == exit.Road && Lanes[id].To == exit.To) return true;
            return false;
        }

        public Lane LaneForPocket(Lane lane, Lane exit)
        {
            if (IsBreakwater && !IsFreewayPort(lane.To) && Controls[lane.To] != Control.Roundabout)
            {
                if (Feeds(lane, exit)) return lane;
                Lane best = null;
                foreach (int id in Incoming[lane.To])
                {
                    var candidate = Lanes[id];
                    if (candidate.Road != lane.Road || !Feeds(candidate, exit)) continue;
                    if (best == null || Math.Abs(candidate.Side - lane.Side) < Math.Abs(best.Side - lane.Side))
                        best = candidate;
                }
                return best ?? lane;
            }
            if (IsRampTurnLane(lane))
            {
                if (IsDualRampRightTurn(lane, exit)) return lane;
                var right = Lanes[OutsideLane[lane.Id]];
                return SignalLeftTurn(lane, exit) ? Lanes[right.Adjacent] : right;
            }
            if (Trips != null && lane.Class == RoadClass.Arterial &&
                (Controls[lane.To] == Control.Signal || IsBreakwater && Controls[lane.To] == Control.Priority))
            {
                lane.At(lane.Length, out var heading);
                exit.At(0, out var departure);
                float side = heading.Z * departure.X - heading.X * departure.Z;
                // On the bent trunk the west collector forks just to the right
                // of through traffic. Line up outside before reaching the split.
                if (side > .55f || lane.To == Trips.RavineEast &&
                    exit.Class == RoadClass.Collector && !SignalLeftTurn(lane, exit))
                    return Lanes[OutsideLane[lane.Id]];
                if (SignalLeftTurn(lane, exit) || HasArterialTurnLanes(lane) && exit.To == lane.From)
                    return Lanes[Outgoing[lane.From].First(id => Lanes[id].Road == lane.Road &&
                        Lanes[id].To == lane.To && Lanes[id].Side == 0)];
            }
            foreach (int id in Outgoing[lane.From])
            {
                var inner = Lanes[id];
                if (inner.Road != lane.Road || !inner.LeftPocket) continue;
                if (LeftTurn(inner, exit)) return inner;
                return lane.LeftPocket ? Lanes[inner.Id + 1] : lane;
            }
            return lane;
        }

        public int[] Route(int start, int destination, Func<Lane, float> cost, int avoidFirstReturn = -1,
            bool includePlayerReturns = true)
        {
            var distance = Enumerable.Repeat(float.PositiveInfinity, Nodes.Length).ToArray();
            var previous = Enumerable.Repeat(-1, Nodes.Length).ToArray();
            var open = new SortedSet<(float score, int node, float cost)>();
            distance[start] = 0;
            open.Add((0, start, 0));
            while (open.Count > 0)
            {
                var next = open.Min;
                open.Remove(next);
                if (next.cost != distance[next.node]) continue;
                if (next.node == destination) break;
                foreach (int id in Outgoing[next.node])
                {
                    var lane = Lanes[id];
                    if (!includePlayerReturns && PlayerOnly(lane) ||
                        next.node == start && lane.To == avoidFirstReturn) continue;
                    float candidate = next.cost + Math.Max(lane.Length / lane.Speed, cost(lane));
                    if (candidate >= distance[lane.To]) continue;
                    distance[lane.To] = candidate;
                    previous[lane.To] = id;
                    open.Add((candidate + Vector3.Distance(Nodes[lane.To], Nodes[destination]) *
                        secondsPerMeter, lane.To, candidate));
                }
            }
            var path = new List<int>();
            for (int node = destination; node != start;)
            {
                int id = previous[node];
                if (id < 0) return Array.Empty<int>();
                path.Add(id);
                node = Lanes[id].From;
            }
            path.Reverse();
            return path.ToArray();
        }
    }
}
