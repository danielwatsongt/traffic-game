using System;
using System.Numerics;
using System.Collections.Generic;

namespace Commute.Simulation
{
    public sealed class RegionalTerrain
    {
        public const float HalfSize = 3000;
        public const float ValleyFloor = 18;
        public const float RidgeSummit = 138;

        // Coordinates are in metres, with north in the positive Z direction.
        private static readonly Vector2[] Creek =
        {
            new(-3200, 410), new(-2280, 675), new(-1440, 780),
            new(-570, 1150), new(570, 1390), new(1750, 1790), new(3200, 2250)
        };

        private static readonly Vector2[] Ravine =
        {
            new(-185, -1220), new(-160, -640), new(-50, 200),
            new(45, 720), new(-45, 1270)
        };

        public static ReadOnlySpan<Vector2> CreekCenterline => Creek;

        private readonly float phase;
        private const int GradeCell = 64;
        private readonly Dictionary<(int, int), List<(Vector3 a, Vector3 b, float halfWidth, bool structure, float bedDepth)>> grading = new();
        private readonly Dictionary<(int, int), List<(Vector3 a, Vector3 b, float halfWidth, bool structure, float bedDepth)>> seamCuts = new();

        internal void ClearSeamCuts() => seamCuts.Clear();

        internal bool Breakwater;

        public RegionalTerrain(int seed)
        {
            phase = (seed % 997) * .071f;
        }

        public float Height(float x, float z)
        {
            float natural = NaturalHeight(x, z);
            var cell = (Cell(x), Cell(z));
            grading.TryGetValue(cell, out var profile);
            seamCuts.TryGetValue(cell, out var seams);
            if (profile == null && seams == null) return natural;

            float cut = natural, fill = natural, bestFill = 0;
            var position = new Vector2(x, z);
            float surface = natural, pavementCeiling = natural;
            Apply(profile, paved: false);
            surface = pavementCeiling = cut < natural ? cut : fill;
            Apply(seams, paved: true);
            return pavementCeiling;

            void Apply(List<(Vector3 a, Vector3 b, float halfWidth, bool structure, float bedDepth)> segments, bool paved)
            {
                if (segments == null) return;
                foreach (var (a, b, halfWidth, structure, bedDepth) in segments)
                {
                    var origin = new Vector2(a.X, a.Z);
                    var delta = new Vector2(b.X - a.X, b.Z - a.Z);
                    float t = Math.Clamp(Vector2.Dot(position - origin, delta) / delta.LengthSquared(), 0, 1);
                    float distance = Vector2.Distance(position, origin + delta * t);
                    // Keep the pavement bed below the deck and bring the grade
                    // closer at its outer edge where the verge meets the terrain.
                    float edgeBlend = Ease((distance - halfWidth + 1) / 4);
                    float elevation = a.Y + (b.Y - a.Y) * t - (.70f + (bedDepth - .70f) * edgeBlend);
                    float influence = 1 - Ease((distance - halfWidth - 11) / 29);
                    // The finished deck can be lower than fill from the original alignment.
                    if (paved)
                        pavementCeiling = Math.Min(pavementCeiling, surface + influence * (elevation - surface));
                    else if (elevation < natural)
                        cut = Math.Min(cut, natural + influence * (elevation - natural));
                    else if (!structure && influence > bestFill)
                    {
                        bestFill = influence;
                        fill = natural + influence * (elevation - natural);
                    }
                }
            }
        }

        internal void FitRoad(City.Street road, bool pavement = false)
        {
            var points = pavement ? road.Pavement : road.Alignment;
            var index = pavement ? seamCuts : grading;
            for (int i = 1; i < points.Length; i++)
            {
                var a = points[i - 1];
                var b = points[i];
                if (MathF.Abs(a.X - b.X) + MathF.Abs(a.Z - b.Z) < .001f) continue;
                float width = road.HalfPavement + 40;
                for (int x = Cell(Math.Min(a.X, b.X) - width); x <= Cell(Math.Max(a.X, b.X) + width); x++)
                for (int z = Cell(Math.Min(a.Z, b.Z) - width); z <= Cell(Math.Max(a.Z, b.Z) + width); z++)
                {
                    if (!index.TryGetValue((x, z), out var segments)) index[(x, z)] = segments = new();
                    segments.Add((a, b, road.HalfPavement, pavement || road.Structure,
                        road.Freeway || road.Structure || road.Class == RoadClass.Ramp ? .70f : .22f));
                }
            }
        }

        private static int Cell(float coordinate) => (int)MathF.Floor(coordinate / GradeCell);

        public float NaturalHeight(float x, float z)
        {
            if (Breakwater) return BreakwaterLand.Height(x, z);
            var point = new Vector2(x, z);
            float height = 29 + 4 * MathF.Sin(x / 650) * MathF.Cos(z / 850);
            height = Landform(point, height, -2020, 2070, 1320, 1120, RidgeSummit, .13f);
            height = Landform(point, height, -2410, -1390, 1010, 1060, 82, .34f);
            height = Landform(point, height, -1170, -695, 720, 620, 66, .31f);
            height = Landform(point, height, 1900, 1030, 1220, 880, 52, .48f);
            height = Landform(point, height, 2600, -2160, 840, 1040, 59, .19f);
            height = Landform(point, height, -625, -2180, 770, 520, 29, .58f);
            height = Landform(point, height, 2420, -590, 680, 560, 23, .64f);
            float detail = MathF.Sin(x / 151 + phase) * MathF.Cos(z / 188 - phase) * 1.3f;
            height += detail;
            float creek = Ease((DistanceTo(Creek, point) - 32) / 260);
            height = ValleyFloor + (height - ValleyFloor) * creek;
            float ravine = Ease((DistanceTo(Ravine, point) - 12) / 145);
            return MathF.Min(height, 22 + (height - 22) * ravine);
        }

        private static float Landform(Vector2 point, float height, float x, float z,
            float width, float depth, float top, float flatCore)
        {
            float distance = new Vector2((point.X - x) / width, (point.Y - z) / depth).Length();
            float cover = 1 - Ease((distance - flatCore) / (1 - flatCore));
            return height + (top - height) * cover;
        }

        private static float DistanceTo(Vector2[] line, Vector2 point)
        {
            float best = float.PositiveInfinity;
            for (int i = 1; i < line.Length; i++)
            {
                Vector2 start = line[i - 1], delta = line[i] - start;
                float along = Math.Clamp(Vector2.Dot(point - start, delta) / delta.LengthSquared(), 0, 1);
                best = Math.Min(best, Vector2.DistanceSquared(point, start + along * delta));
            }
            return MathF.Sqrt(best);
        }

        private static float Ease(float value)
        {
            value = Math.Clamp(value, 0, 1);
            return value * value * (3 - 2 * value);
        }
    }
}
