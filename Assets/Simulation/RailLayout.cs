using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public readonly struct RailBinding
    {
        public readonly int Lane;
        public readonly float Stop, Start, End;
        public RailBinding(int lane, float start, float end, float stop)
        {
            Lane = lane;
            Start = start;
            End = end;
            Stop = stop;
        }
    }

    public sealed class RailCrossing
    {
        public int Line { get; internal set; }
        public string Id { get; internal set; }
        public int Road { get; internal set; }
        public bool Light { get; internal set; }
        public Vector3 Position { get; internal set; }
        public float Along { get; internal set; }
        public float HalfWidth { get; internal set; }
        public RailBinding[] Lanes { get; internal set; }
    }

    // Plan distance is measured north from the south end of each alignment.
    // Both routes are monotone in Z, so only adjacent samples need inspection.
    public sealed partial class RailLayout
    {
        private sealed class Line
        {
            public readonly Vector3[] Points;
            public readonly float[] Distance;
            public float Length => Distance[^1];

            public Line(params Vector3[] controls)
            {
                int n = (int)(controls[^1].Z - controls[0].Z) / 2 + 1;
                Points = new Vector3[n];
                Distance = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float z = controls[0].Z + i * 2;
                    var p = controls[0];
                    for (int j = 1; j < controls.Length; j++)
                    {
                        var a = controls[j - 1];
                        var b = controls[j];
                        float ramp = j == 1 ? z - a.Z : Ramp(z - a.Z, 65);
                        if (j < controls.Length - 1) ramp -= Ramp(z - b.Z, 65);
                        p += (b - a) * (ramp / (b.Z - a.Z));
                    }
                    p.Z = z;
                    Points[i] = p;
                    if (i != 0) Distance[i] = Distance[i - 1] + Vector3.Distance(Points[i - 1], p);
                }
            }

            // Integrate a linear change of grade across each vertical/horizontal curve.
            private static float Ramp(float t, float radius) => t < -radius ? 0 :
                t > radius ? t : (t + radius) * (t + radius) / (4 * radius);

            public float AtZ(float z)
            {
                float index = (z - Points[0].Z) * .5f;
                int i = Math.Clamp((int)index, 0, Points.Length - 2);
                return Distance[i] + (index - i) * (Distance[i + 1] - Distance[i]);
            }

            public Vector3 At(float along)
            {
                int i = Array.BinarySearch(Distance, along);
                if (i < 0) i = ~i - 1;
                i = Math.Clamp(i, 0, Points.Length - 2);
                return Vector3.Lerp(Points[i], Points[i + 1],
                    (along - Distance[i]) / (Distance[i + 1] - Distance[i]));
            }

            public bool Intersect(Vector3[] path, out float along, out Vector3 at, out Vector3 tangent)
            {
                for (int i = 1; i < path.Length; i++)
                {
                    var a = path[i - 1];
                    var b = path[i];
                    if (Math.Max(a.Z, b.Z) < Points[0].Z || Math.Min(a.Z, b.Z) > Points[^1].Z) continue;
                    float da = a.X - At(AtZ(a.Z)).X, db = b.X - At(AtZ(b.Z)).X;
                    if (da * db > 0 || Math.Abs(da - db) < .0001f) continue;
                    at = Vector3.Lerp(a, b, da / (da - db));
                    along = AtZ(at.Z);
                    if (along < 0 || along > Length) continue;
                    tangent = Vector3.Normalize(b - a);
                    return true;
                }
                along = 0;
                at = tangent = default;
                return false;
            }
        }

        private readonly Line freight = new(new(-600, 29, -3000), new(-600, 29, -2040),
            new(-600, 30, -1750), new(-480, 30, -1150), new(-65, 24, -420), new(0, 23, -100),
            new(-40, 24, 200), new(-460, 34, 1050), new(-600, 30, 1600), new(-600, 29, 3000));
        private readonly Line light = new(new(820, 27, -1962), new(820, 28, -1550), new(885, 30, -1260),
            new(910, 31, -950), new(1235, 32, -555), new(1520, 37, -300), new(1600, 43, 190),
            new(1750, 51, 730), new(1750, 52, 1112));

        public float FreightLength => Breakwater ? routes[0].Length : freight.Length;
        public float LightLength => Breakwater ? routes[1].Length : light.Length;
        public float[] Stations { get; }
        public RailCrossing[] Crossings { get; }
        public float DistanceAtZ(bool isLight, float z) => (isLight ? light : freight).AtZ(z);
        public float LoopOffset(float along)
        {
            if (Breakwater) return 2.6f;
            float u = Math.Clamp((120 - Math.Abs(along - Stations[1])) / 65, 0, 1);
            return 2.6f * u * u * (3 - 2 * u);
        }

        internal RailLayout(City city, RoadNetwork network)
        {
            if(city.IsBreakwater)
            {
                Crossings = BuildBreakwaterRail(city,network);
                Stations = routes[1].Stops;
                return;
            }
            Stations = new[] { -1930f, -1050, -65, 1080 }.Select(light.AtZ).ToArray();
            var crossings = new List<RailCrossing>();
            foreach (bool electric in new[] { false, true })
            {
                var line = electric ? light : freight;
                var section = new List<RailCrossing>();
                for (int road = 0; road < city.Streets.Count; road++)
                {
                    var street = city.Streets[road];
                    if (!line.Intersect(street.Pavement, out float along, out var center, out var tangent)) continue;
                    float separation = Math.Abs(center.Y - line.At(along).Y);
                    if (separation > 6) continue;
                    if (street.Freeway || street.Class == RoadClass.Ramp || separation > 2)
                        throw new InvalidOperationException($"Rail clearance failed on street {road} at {center}");
                    var across = Vector3.Normalize(line.At(along + 1) - line.At(along - 1));
                    float sine = Math.Abs(Vector3.Cross(across, tangent).Y);
                    if (sine < .45f) throw new InvalidOperationException($"Oblique crossing on {road}");
                    var bindings = new List<RailBinding>();
                    foreach (var lane in network.Lanes)
                    {
                        if (lane.Road != road) continue;
                        if (!line.Intersect(lane.Points, out _, out var at, out _))
                            throw new InvalidOperationException($"Missing crossing on lane {lane.Id}");
                        float station = lane.Project(at, out _);
                        float clearance = 3.3f / sine;
                        bindings.Add(new RailBinding(lane.Id, station - clearance, station + clearance,
                            station - clearance - 5.5f));
                    }
                    // A skew crossing has different conflict stations in each lane.
                    // Stop incoming cars on one transverse plane behind the straight arm.
                    foreach (var approach in bindings.GroupBy(b => network.Lanes[b.Lane].From).ToArray())
                    {
                        var first = approach.First();
                        network.Lanes[first.Lane].At(first.Stop, out var normal);
                        float Offset(RailBinding b) => Vector3.Dot(
                            network.Lanes[b.Lane].At(b.Stop, out _) - center, normal);
                        float earliest = approach.Min(Offset);
                        foreach (var binding in approach)
                        {
                            int bindingIndex = bindings.IndexOf(binding);
                            bindings[bindingIndex] = new RailBinding(binding.Lane, binding.Start, binding.End,
                                binding.Stop + earliest - Offset(binding));
                        }
                    }
                    section.Add(new RailCrossing { Road = road, Light = electric, Along = along, Position = center,
                        HalfWidth = (street.HalfPavement + 2) / sine, Lanes = bindings.ToArray() });
                }
                int index = 0;
                foreach (var crossing in section.OrderBy(c => c.Along))
                {
                    crossing.Id = (electric ? "L" : "H") + ++index;
                    crossings.Add(crossing);
                }
            }
            Crossings = crossings.ToArray();
            if (Crossings.Count(c => c.Light) != 5 || Crossings.Length != 8)
                throw new InvalidOperationException("Regional rail alignment no longer fits the road network");
            // Fit the crossing bed to the actual road plane, including graded approaches.
            foreach (var crossing in Crossings)
            {
                var line = crossing.Light ? light : freight;

                var lane = network.Lanes[crossing.Lanes[0].Lane];
                float station = lane.Project(crossing.Position, out _);
                lane.At(station, out var heading);
                float range = crossing.HalfWidth + 42;
                for (int i = 0; i < line.Points.Length; i++)
                {
                    float distance = Math.Abs(line.Distance[i] - crossing.Along);
                    if (distance > range) continue;
                    var p = line.Points[i];

                    float y = crossing.Position.Y + Vector3.Dot(p - crossing.Position, heading) * heading.Y;
                    float f = Math.Clamp((range - distance) / 42, 0, 1);
                    line.Points[i].Y += (y - p.Y) * f * f * (3 - 2 * f);
                }
            }
        }

        public Vector3 Point(bool light, float along, int direction = 1)
        {
            if (Breakwater) return LinePoint(light ? 1 : 0, along, direction);
            var line = light ? this.light : freight;
            var p = line.At(along);
            if (!light || direction == 0) return p;
            float offset = LoopOffset(along);
            if (offset == 0) return p;
            var v = line.At(along + 1) - line.At(along - 1);
            return p + Vector3.Normalize(new Vector3(v.Z, 0, -v.X)) * (offset * direction);
        }

        public bool Intersects(Vector3 center, float radius) =>
            Breakwater ? NearTracks(center,radius) :
            Near(freight, center, radius + 6) || Near(light, center, radius + 10);

        private static bool Near(Line line, Vector3 p, float radius)
        {
            if (p.Z < line.Points[0].Z - radius || p.Z > line.Points[^1].Z + radius) return false;
            return Math.Abs(line.At(line.AtZ(p.Z)).X - p.X) < radius * 1.55f;
        }

        public bool TryGround(float x, float z, out float ceiling)
        {
            ceiling = float.MaxValue;
            if (Breakwater) return false;
            bool electric = x > 400;
            var line = electric ? light : freight;
            if (z < line.Points[0].Z - 3 || z > line.Points[^1].Z + 3) return false;
            float along = line.AtZ(z);
            var p = line.At(along);
            if (Math.Abs(p.X - x) > (electric ? 6 + LoopOffset(along) : 6) * 1.5f) return false;
            ceiling = p.Y - .22f;
            return true;
        }
    }
}
