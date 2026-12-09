using System;
using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Presentation
{
    // A display-only copy of the city centerlines, with bridges identified by crossing height.
    internal sealed class NavigationMapGeometry
    {
        internal readonly struct Road
        {
            public readonly N3[] Points;
            public readonly Rect Bounds;
            public readonly int Class;

            public Road(N3[] points, Rect bounds, int category) => (Points, Bounds, Class) = (points, bounds, category);
        }

        internal readonly struct Bridge
        {
            public readonly int Road, Segment;
            public readonly N3 Point;
            public readonly float LowerHeight, Angle;

            public Bridge(int road, int segment, N3 point, float lowerHeight, float angle) =>
                (Road, Segment, Point, LowerHeight, Angle) = (road, segment, point, lowerHeight, angle);
        }
        private const float CellSize = 64, SimplifyMeters = 2, BridgeClearance = 4;
        public readonly Road[] Roads;
        public readonly Bridge[] Bridges;

        public NavigationMapGeometry(City city)
        {
            Roads = new Road[city.Streets.Count];
            for (int i = 0; i < Roads.Length; i++)
            {
                var street = city.Streets[i];
                var points = Simplify(street.Center);
                var min = Horizontal(points[0]);
                var max = min;
                foreach (var point in points)
                {
                    min = Vector2.Min(min, Horizontal(point));
                    max = Vector2.Max(max, Horizontal(point));
                }
                int category = street.Freeway || street.Class == RoadClass.Freeway ? 3 :
                    street.Class == RoadClass.Ramp ? 2 : street.Class == RoadClass.Arterial ||
                    street.Class == RoadClass.Unclassified && street.Speed >= 17 ? 1 : 0;
                Roads[i] = new Road(points, Rect.MinMaxRect(min.x, min.y, max.x, max.y), category);
            }
            Bridges = FindBridges();
        }

        private static N3[] Simplify(N3[] points)
        {
            var result = new List<N3> { points[0] };
            Keep(0, points.Length - 1);
            return result.ToArray();

            void Keep(int start, int end)
            {
                var a = points[start];
                var delta = points[end] - a;
                float length = delta.LengthSquared();
                float farthest = SimplifyMeters * SimplifyMeters;
                int split = -1;
                for (int i = start + 1; i < end; i++)
                {
                    float t = length > 0 ? Mathf.Clamp01(N3.Dot(points[i] - a, delta) / length) : 0;
                    float error = N3.DistanceSquared(points[i], a + delta * t);
                    if (error <= farthest) continue;
                    farthest = error;
                    split = i;
                }
                if (split < 0) result.Add(points[end]);
                else
                {
                    Keep(start, split);
                    Keep(split, end);
                }
            }
        }

        private Bridge[] FindBridges()
        {
            var cells = new Dictionary<Vector2Int, List<(int Road, int Index)>>();
            var checkedSegments = new HashSet<(int Road, int Index)>();
            var bridges = new List<Bridge>();
            for (int road = 0; road < Roads.Length; road++)
            {
                var points = Roads[road].Points;
                for (int i = 1; i < points.Length; i++)
                {
                    var a = points[i - 1];
                    var b = points[i];
                    var low = Vector2Int.FloorToInt(Vector2.Min(Horizontal(a), Horizontal(b)) / CellSize);
                    var high = Vector2Int.FloorToInt(Vector2.Max(Horizontal(a), Horizontal(b)) / CellSize);
                    checkedSegments.Clear();
                    for (int x = low.x; x <= high.x; x++)
                    for (int z = low.y; z <= high.y; z++)
                    {
                        var key = new Vector2Int(x, z);
                        if (!cells.TryGetValue(key, out var near)) cells[key] = near = new();
                        foreach (var other in near)
                        {
                            if (road == other.Road || !checkedSegments.Add(other)) continue;
                            var path = Roads[other.Road].Points;
                            if (!Crossing(a, b, path[other.Index - 1], path[other.Index],
                                    out var here, out var there, out float angle)) continue;
                            if (Mathf.Abs(here.Y - there.Y) < BridgeClearance) continue;
                            var bridge = here.Y > there.Y ? new Bridge(road, i, here, there.Y, angle) :
                                new Bridge(other.Road, other.Index, there, here.Y, angle);
                            bridges.Add(bridge);
                        }
                        near.Add((road, i));
                    }
                }
            }
            bridges.Sort((a, b) => a.Point.Y.CompareTo(b.Point.Y));
            return bridges.ToArray();
        }

        private static bool Crossing(N3 a, N3 b, N3 c, N3 d, out N3 here, out N3 there, out float angle)
        {
            var u = Horizontal(b - a);
            var v = Horizontal(d - c);
            var offset = Horizontal(c - a);
            float determinant = Cross(u, v);
            here = there = default;
            angle = 0;
            if (Mathf.Abs(determinant) < .001f) return false;
            float s = Cross(offset, v) / determinant;
            float t = Cross(offset, u) / determinant;
            if (s < 0 || s > 1 || t < 0 || t > 1) return false;
            here = N3.Lerp(a, b, s);
            there = N3.Lerp(c, d, t);
            angle = Mathf.Abs(determinant) / (u.magnitude * v.magnitude);
            return true;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        internal static Vector2 Horizontal(N3 point) => new(point.X, point.Z);
    }
}
