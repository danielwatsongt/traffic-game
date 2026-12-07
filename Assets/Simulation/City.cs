
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class City
    {
        public sealed class Street
        {
            public int From, To, Lanes;
            public float Width, Speed, Bend;
            public bool Freeway, OneWay;
            public Vector3[] Center;
        }

        public readonly List<Vector3> Nodes = new();
        public readonly List<Control> Controls = new();
        public readonly List<Street> Streets = new();
        public int Home, Work;
        public const float HalfSize = 2000;

        public int Junction(float x, float z, Control control, float elevation = 0)
        {
            Nodes.Add(new Vector3(x, Ground(x, z) + elevation, z));
            Controls.Add(control);
            return Nodes.Count - 1;
        }

        public void Road(int from, int to, float speed, int lanes = 1, float bend = 0,
            bool freeway = false, bool oneWay = false)
        {
            Streets.Add(new Street { From = from, To = to, Lanes = lanes,
                Speed = speed, Width = freeway ? 3.7f : 3.5f, Bend = bend,
                Freeway = freeway, OneWay = oneWay });
        }

        public static float Ground(float x, float z) =>
            12 * MathF.Sin(x / 330) * MathF.Sin(z / 420) +
            7 * MathF.Cos((x - z) / 280) + 15 * MathF.Sin(z / 650);

        public RoadNetwork Bake()
        {
            var lanes = new List<Lane>();
            float[] trims = Enumerable.Repeat(6f, Nodes.Count).ToArray();
            foreach (var road in Streets)
            {
                float radius = road.Width * road.Lanes + (road.Freeway ? 3 : 2);
                trims[road.From] = Math.Max(trims[road.From], radius);
                trims[road.To] = Math.Max(trims[road.To], radius);
            }
            for (int roadId = 0; roadId < Streets.Count; roadId++)
            {
                var road = Streets[roadId];
                Vector3 a = Nodes[road.From], b = Nodes[road.To], difference = b - a;
                var normal = Vector3.Normalize(new Vector3(difference.Z, 0, -difference.X));
                int segments = Math.Clamp((int)(difference.Length() / 12), 8, 350);
                var center = new Vector3[segments + 1];
                for (int i = 0; i <= segments; i++)
                {
                    float t = (float)i / segments;
                    var point = Vector3.Lerp(a, b, t) + normal * (road.Bend * MathF.Sin(MathF.PI * t));
                    point.Y = Ground(point.X, point.Z) + (a.Y - Ground(a.X, a.Z)) * (1 - t)
                        + (b.Y - Ground(b.X, b.Z)) * t;
                    center[i] = point;
                }
                road.Center = center;

                for (int direction = 1; direction >= (road.OneWay ? 1 : -1); direction -= 2)
                {
                    int startId = lanes.Count;
                    for (int lane = 0; lane < road.Lanes; lane++)
                    {
                        var points = new Vector3[center.Length];
                        for (int i = 0; i < points.Length; i++)
                        {
                            int source = direction > 0 ? i : points.Length - 1 - i;
                            var tangent = center[Math.Min(source + 1, segments)] - center[Math.Max(source - 1, 0)];
                            var lateral = Vector3.Normalize(new Vector3(tangent.Z, 0, -tangent.X));
                            float offset = road.OneWay ? lane - (road.Lanes - 1) * .5f : lane + .5f;
                            points[i] = center[source] + lateral * (direction * road.Width * offset);
                        }
                        int from = direction > 0 ? road.From : road.To;
                        int to = direction > 0 ? road.To : road.From;
                        points[0] = Trim(points, trims[from], false, out int first);
                        points[points.Length - 1] = Trim(points, trims[to], true, out int last);
                        var interior = new List<Vector3> { points[0] };
                        for (int i = first; i <= last; i++) interior.Add(points[i]);
                        interior.Add(points[points.Length - 1]);
                        lanes.Add(new Lane(lanes.Count, from, to, roadId,
                            lane > 0 ? startId + lane - 1 : -1, lane,
                            interior.ToArray(), road.Width, road.Speed, road.Freeway));
                    }
                }
            }
            return new RoadNetwork(Nodes.ToArray(), lanes.ToArray(), Controls.ToArray(), Home, Work);
        }

        private static Vector3 Trim(Vector3[] points, float distance, bool reverse, out int boundary)
        {
            int step = reverse ? -1 : 1;
            int index = reverse ? points.Length - 1 : 0;
            for (int i = 1; i < points.Length; i++)
            {
                int next = index + step;
                float length = Vector3.Distance(points[index], points[next]);
                if (distance < length)
                {
                    boundary = next;
                    return Vector3.Lerp(points[index], points[next], distance / length);
                }
                distance -= length;
                index = next;
            }
            throw new InvalidOperationException("Road shorter than junction setback.");
        }

        public static City FirstCommute()
        {
            var city = new City();
            float[] xs = { -1760, -1170, -580, 80, 700, 1250, 1770 };
            float[] zs = { -1570, -900, -270, 530, 1290 };
            var nodes = new int[xs.Length, zs.Length];
            for (int x = 0; x < xs.Length; x++)
            for (int z = 0; z < zs.Length; z++)
            {
                float jitter = MathF.Sin(x * 6 + z * 9) * 76;
                nodes[x, z] = city.Junction(xs[x] + jitter, zs[z] + jitter,
                    z == 2 ? Control.Signal : (x + z) % 3 == 0 ? Control.Stop : Control.Yield);
            }
            for (int x = 0; x < xs.Length; x++)
            for (int z = 0; z < zs.Length; z++)
            {
                if (x + 1 < xs.Length)
                    city.Road(nodes[x, z], nodes[x + 1, z], z == 2 ? 18 : z == 1 ? 13 : 15,
                        z == 2 ? 2 : 1, MathF.Sin(x + z * 2) * (z == 0 ? 95 : 45),
                        oneWay: z == 4 && x == 4);
                if (z + 1 < zs.Length && (x == 0 || x == 6 || (x + z) % 3 == 0) &&
                    (z != 3 || x is 0 or 3 or 6))
                    city.Road(nodes[x, z], nodes[x, z + 1], 14, bend: MathF.Sin(x * 2 + z) * 42);
            }
            int[] highway =
            {
                city.Junction(-1870, 460, Control.Merge, 10),
                city.Junction(-1260, 1150, Control.Merge, 12),
                city.Junction(-500, 1650, Control.Merge, 18),
                city.Junction(400, 1650, Control.Merge, 18),
                city.Junction(1260, 1080, Control.Merge, 12),
                city.Junction(1870, 310, Control.Merge, 10)
            };
            for (int i = 1; i < highway.Length; i++)
                city.Road(highway[i - 1], highway[i], 32, 3, MathF.Sin(i * .7f) * 140, true);
            city.Road(nodes[0, 3], highway[0], 21, bend: 50);
            city.Road(nodes[1, 3], highway[1], 21, bend: 45);
            city.Road(nodes[4, 4], highway[3], 21, bend: 45);
            city.Road(nodes[5, 3], highway[4], 21, bend: -60);
            city.Road(nodes[6, 3], highway[5], 21, bend: -60);
            city.Home = nodes[0, 2];
            city.Work = nodes[6, 2];
            return city;
        }
    }
}

