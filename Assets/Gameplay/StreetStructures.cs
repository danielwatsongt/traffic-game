using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // Roughly triangular cross-section, tied to the deck on the cut side and
        // buried in the actual ground mesh on the back. The ends taper underground.
        private void RockCut(City.Street street, float start, float end, float rise)
        {
            int first = Mathf.RoundToInt(start * street.Pavement.Length);
            int last = Mathf.RoundToInt(end * street.Pavement.Length);
            var rock = new Vector3[(last - first + 1) * 5];
            var faces = new List<int>();
            var noise = new System.Random(unchecked(city.WorldSeed.Value * 29 + street.From));
            for (int i = first; i <= last; i++)
            {
                float taper = Mathf.SmoothStep(0, 1, Mathf.Min(i - first, last - i) / 5f);
                var outward = -Unity(City.Right(street.Pavement, i));
                var rim = Unity(City.DeckPoint(street, i, -street.HalfPavement));
                float height = rise * (.72f + (float)noise.NextDouble() * .28f);
                int row = (i - first) * 5;
                for (int k = 0; k < 5; k++)
                {
                    float width = k switch { 0 => .3f, 1 => 1.1f, 2 => 2.1f, 3 => 6, _ => 19 };
                    float lift = k switch { 0 => -3, 1 => height * .55f, 2 => height, 3 => height * .93f, _ => -3 };
                    var at = rim + outward * width;
                    float ground = TerrainSurface(at);
                    at.y = k == 0 || k == 4 ? Mathf.Min(ground, rim.y) - 2 :
                        Mathf.Lerp(ground - 2, rim.y + lift, taper);
                    rock[row + k] = at;
                    if (i == first || k == 0) continue;
                    int outer = row + k;
                    Quad(faces, outer - 6, outer - 5, outer - 1, outer);
                }
            }
            MakeMesh("Rock cut", rock, faces, buildings[2], true);
        }

        private void Underpass(City.Street street)
        {
            // Footings straddle both carriageways, within the existing cut beside
            // Freeway A. Check the full column height against the lower level.
            var points = street.Pavement;
            int mid = 0;
            var crossing = new Vector3(-983, 56, -885);
            for (int i = 1; i < points.Length; i++)
                if ((Unity(points[i]) - crossing).sqrMagnitude < (Unity(points[mid]) - crossing).sqrMagnitude) mid = i;
            for (int side = -1; side <= 1; side += 2)
            {
                int i = mid + side * 5;
                var center = Unity(points[i]);
                var across = Unity(City.Right(points, i));
                float floor = TerrainSurface(center);
                float height = center.y - .77f - floor;
                if (height < 4 || !ClearOfRoads(roads, new Vector3(center.x, floor, center.z), 4.5f, height - .2f))
                    continue;
                center.y = floor + height * .5f - .25f;
                var wall = Box("Underpass abutment", center, new Vector3(2.15f, height + .5f, 8.45f), Concrete);
                wall.transform.rotation = Quaternion.LookRotation(across);
            }
        }

        private static bool FarmAccess(City.Street street, int i)
        {
            float fraction = (float)i / (street.Pavement.Length - 1);
            return fraction > .76f && fraction < .81f;
        }

        private void FieldEdge(City.Street street, bool farm)
        {
            var points = street.Pavement;
            var random = new System.Random(unchecked(city.WorldSeed.Value * 71 + street.From));
            Vector3 FieldPoint(int i, float width)
            {
                var result = Unity(City.DeckPoint(street, i, width));
                result.y = TerrainSurface(result);
                return result;
            }

            for (int i = 12; i < points.Length - 10; i++)
            {
                if (!farm)
                {
                    // The drainage swale is on the opposite side. Keep the farm
                    // entrance open on both sides for a cross-country bypass.
                    if (Mathf.Abs(i - points.Length * .5f) < 7 || i % 4 != 0) continue;
                    var tree = FieldPoint(i, -random.Next(10, 17));
                    if (ClearOfRoads(roads, tree, 3, 10) && ReserveFrontage(tree, 3)) Tree(tree, random.Next(6, 10));
                    continue;
                }

                if (FarmAccess(street, i))
                {
                    var a = Unity(City.DeckPoint(street, i, street.HalfPavement)) + Vector3.up * City.RoadHeight;
                    var b = Unity(City.DeckPoint(street, i + 1, street.HalfPavement)) + Vector3.up * City.RoadHeight;
                    var c = FieldPoint(i, 17);
                    var e = FieldPoint(i + 1, 17);
                    var triangles = new List<int>();
                    Quad(triangles, 1, 0, 3, 2);
                    Surface("Farm access", new[] { a, c, b, e }, triangles, Grass, true, verge: true);
                    continue;
                }
                if (i < 26 || i % 30 < 3) continue;
                var post = FieldPoint(i, 13);
                var next = FieldPoint(i + 1, 13);
                if (!ClearOfRoads(roads, post, 3, 2)) continue;
                Box("Field fence post", post + Vector3.up * .6f, new Vector3(.22f, 1.5f, .22f), roof);
                for (int j = 0; j < 2; j++)
                {
                    var bar = Box("Field fence", (post + next) * .5f + Vector3.up * (.5f + j * .55f),
                        new Vector3(.14f, .21f, Vector3.Distance(next, post) + .08f), roof);
                    bar.transform.rotation = Quaternion.LookRotation(next - post);
                }
            }
        }
    }
}
