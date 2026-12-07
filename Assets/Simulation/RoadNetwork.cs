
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

        public RoadNetwork(Vector3[] nodes, Lane[] lanes, Control[] controls, int home, int work)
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
            secondsPerMeter = lanes.Min(lane => lane.Length / lane.Speed /
                Vector3.Distance(Nodes[lane.From], Nodes[lane.To]));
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

