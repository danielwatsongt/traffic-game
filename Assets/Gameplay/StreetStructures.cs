using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private Material cutStone;

        private Material CutStone()
        {
            if (cutStone != null) return cutStone;
            cutStone = Tint(Concrete, new Color(.53f, .45f, .37f));
            cutStone.name = "Weathered stone";
            cutStone.SetFloat("_Smoothness", 0);
            cutStone.SetFloat("_Metallic", 0);

            // Tile thin mineral seams and grit over the face. Integer harmonics
            // wrap across texture edges and the mip chain filters distant speckle.
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var pixels = new Color32[size * size];
            var grit = new System.Random(70);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x * (2 * Mathf.PI / size), v = y * (2 * Mathf.PI / size);
                float bed = v + .065f * Mathf.Sin(2 * u + v) + .035f * Mathf.Sin(5 * u - 2 * v);
                float seam = Mathf.Abs(Mathf.Sin(4 * bed + .35f * Mathf.Sin(3 * bed)));
                float tone = .78f + .08f * Mathf.Sin(5 * bed) + .06f * Mathf.Sin(3 * u - 2 * v)
                    + .15f * (float)grit.NextDouble() - .15f * Mathf.Clamp01(1 - seam * 5);
                pixels[y * size + x] = new Color(tone, tone, tone, 1);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            textures.Add(texture);
            cutStone.mainTexture = texture;
            return cutStone;
        }

        // Roughly triangular cross-section, tied to the deck on the cut side and
        // buried in the actual ground mesh on the back. The ends taper underground.
        private void RockCut(City.Street street, float start, float end, float rise)
        {
            int first = Mathf.RoundToInt(start * street.Pavement.Length);
            int last = Mathf.RoundToInt(end * street.Pavement.Length);
            var rock = new Vector3[(last - first + 1) * 5];
            var coordinates = new Vector2[rock.Length];
            float station = 0;
            var faces = new List<int>();
            var noise = new System.Random(unchecked(city.WorldSeed.Value * 29 + street.From));
            for (int i = first; i <= last; i++)
            {
                float taper = Mathf.SmoothStep(0, 1, Mathf.Min(i - first, last - i) / 5f);
                var outward = -Unity(City.Right(street.Pavement, i));
                var rim = Unity(City.DeckPoint(street, i, -street.HalfPavement));
                float height = rise * (.72f + (float)noise.NextDouble() * .28f);
                if (i > first) station += Vector3.Distance(rim, Unity(City.DeckPoint(street, i - 1, -street.HalfPavement)));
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
                    // Unroll the cut over its crest rather than projecting the nearly
                    // vertical faces onto the ground plane.
                    float elevation = k < 3 ? at.y : rock[row + 2].y + width - 2.1f;
                    coordinates[row + k] = new Vector2(station / 18, elevation / 7);
                    if (i == first || k == 0) continue;
                    int outer = row + k;
                    Quad(faces, outer - 6, outer - 5, outer - 1, outer);
                }
            }
            // Separate corner normals at every fracture without moving any
            // vertices. Keep the welded original triangles for wheel/body contact.
            var cut = MakeMesh("Rock cut", rock, faces, CutStone(), true);
            var facets = new Vector3[faces.Count];
            var uv = new Vector2[faces.Count];
            for (int i = 0; i < faces.Count; i++)
            {
                facets[i] = rock[faces[i]];
                uv[i] = coordinates[faces[i]];
                faces[i] = i;
            }
            var surface = new Mesh { name = "Rock facets", vertices = facets, uv = uv };
            surface.SetTriangles(faces, 0);
            surface.RecalculateNormals();
            meshes.Add(surface);
            cut.GetComponent<MeshFilter>().sharedMesh = surface;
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
            if (!farm)
            {
                // East Valley has a sidewalk. Follow the residential driveway
                // profile across it where the track meets the public road.
                driveways[(street, -1)] = new() { (Unity(points[points.Length / 2]), 5f) };
            }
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
                    // The public road sits above the fields. Fit both aprons to
                    // the deck so the facing gates are physically reachable.
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float edge = side * street.HalfPavement;
                        var a = Unity(City.DeckPoint(street, i, edge)) + Vector3.up * City.RoadHeight;
                        var b = Unity(City.DeckPoint(street, i + 1, edge)) + Vector3.up * City.RoadHeight;
                        var c = FieldPoint(i, 17 * side);
                        var e = FieldPoint(i + 1, 17 * side);
                        var triangles = new List<int>();
                        if (side > 0) Quad(triangles, 1, 0, 3, 2);
                        else Quad(triangles, 0, 1, 2, 3);
                        Surface("Farm access", new[] { a, c, b, e }, triangles, FarmDirt, true, verge: true);
                    }
                    continue;
                }
            }
        }
    }
}
