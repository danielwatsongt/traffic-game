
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
        public readonly float Width, Speed;
        public readonly bool Freeway;
        public float Length => Distances[Distances.Length - 1];

        public Lane(int id, int from, int to, int road, int adjacent, int side,
            Vector3[] points, float width, float speed, bool freeway)
        {
            Id = id; From = from; To = to; Road = road; Adjacent = adjacent; Side = side;
            Points = points; Width = width; Speed = speed; Freeway = freeway;
            Distances = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
                Distances[i] = Distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        }

        public Vector3 At(float distance, out Vector3 forward)
        {
            distance = Math.Clamp(distance, 0, Length);
            int i = Array.BinarySearch(Distances, distance);
            i = Math.Clamp(i < 0 ? ~i : i, 1, Points.Length - 1);
            forward = Vector3.Normalize(Points[i] - Points[i - 1]);
            return Points[i - 1] + forward * (distance - Distances[i - 1]);
        }

        public float Project(Vector3 position, out Vector3 closest)
        {
            float best = float.PositiveInfinity, along = 0;
            closest = Points[0];
            for (int i = 1; i < Points.Length; i++)
            {
                var a = Points[i - 1];
                var delta = Points[i] - a;
                float t = Math.Clamp(Vector3.Dot(position - a, delta) / delta.LengthSquared(), 0, 1);
                var p = a + delta * t;
                float square = Vector3.DistanceSquared(position, p);
                if (square >= best) continue;
                best = square; closest = p;
                along = Distances[i - 1] + t * (Distances[i] - Distances[i - 1]);
            }
            return along;
        }
    }

    public enum Control { Yield, Stop, Signal, Merge }

    public sealed class RoadNetwork
    {
        private const int TileSize = 100;
        private readonly Dictionary<(int, int), List<int>> tiles = new();
        public readonly Vector3[] Nodes;
        public readonly Lane[] Lanes;
        public readonly Control[] Controls;
        public readonly int[][] Outgoing, Incoming;
        public readonly int Home, Work;
        private readonly float secondsPerMeter;
        private readonly Dictionary<(int, int), Lane> movements = new();
        private readonly Dictionary<(int, int, int, int), bool> conflicts = new();

        // Sampled, arc-length parameterized movement between two actual lane mouths.
        public Lane Movement(int incoming, int outgoing) => movements[(incoming, outgoing)];

        public RoadNetwork(Vector3[] nodes, Lane[] lanes, Control[] controls, int home, int work, Vector3[][] edges = null)
        {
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
            var incoming = Enumerable.Range(0, nodes.Length).Select(_ => new List<int>()).ToArray();
            foreach (var lane in lanes) incoming[lane.To].Add(lane.Id);
            Incoming = incoming.Select(group => group.ToArray()).ToArray();
            foreach (var lane in lanes)
            foreach (int next in Outgoing[lane.To])
            {
                var target = lanes[next];
                var start = lane.At(lane.Length, out var startHeading);
                var end = target.At(0, out var endHeading);
                float span = Vector3.Distance(start, end);
                float handle = Math.Clamp(span * .43f, 2, 45);
                var outline = edges?[lane.To];
                var a = start + startHeading * handle;
                var b = end - endHeading * handle;
                while (outline != null && handle > .15f &&
                    (!SurfaceHeight(a, nodes[lane.To], outline, out _) || !SurfaceHeight(b, nodes[lane.To], outline, out _)))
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
                        float blend = Math.Clamp(Math.Min(t, 1 - t) * 9, 0, 1);
                        blend = blend * blend * (3 - 2 * blend);
                        points[i].Y += (y - points[i].Y) * blend;
                    }
                }
                movements[(lane.Id, next)] = new Lane(-1, lane.To, lane.To, lane.Road, -1, 0,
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
            var key = incoming < otherIncoming ? (incoming, outgoing, otherIncoming, otherOutgoing) :
                (otherIncoming, otherOutgoing, incoming, outgoing);
            if (conflicts.TryGetValue(key, out bool cached)) return cached;
            var one = Movement(incoming, outgoing);
            var two = Movement(otherIncoming, otherOutgoing);
            foreach (var a in one.Points)
            foreach (var b in two.Points)
            {
                float x = a.X - b.X, z = a.Z - b.Z;
                if (x * x + z * z >= 3.05f * 3.05f) continue;
                conflicts[key] = true;
                return true;
            }
            conflicts[key] = false;
            return false;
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

        public int[] Route(int start, int destination, Func<Lane, float> cost)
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

