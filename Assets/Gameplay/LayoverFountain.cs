using System.Collections.Generic;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private readonly List<Material> fountainMaterials = new();
        private Material fountainJets;

        private void LayoverFountain(Vector3 center)
        {
            Material Finish(string name, Color color)
            {
                var material = Tint(Paint, color);
                material.name = name;
                fountainMaterials.Add(material);
                return material;
            }

            var stone = Finish("Travertine", new Color(.93f, .83f, .68f));
            var tile = Finish("Blue mosaic", new Color(.035f, .30f, .40f));
            var gold = Finish("Municipal gold", new Color(1.3f, .62f, .055f));
            var water = Finish("Fountain pool", new Color(.08f, .72f, .88f));
            var foam = Finish("White water", new Color(.82f, 1, 1));
            Pattern(water, 236, .18f);

            // Revolve a profile from the outside foot up and over the rim.
            const int sides = 64;
            void Bowl(Material finish, params (float radius, float height)[] profile)
            {
                var v = new Vector3[sides * profile.Length];
                var faces = new List<int>();
                for (int i = 0; i < sides; i++)
                {
                    var radial = Quaternion.Euler(0, i * 360f / sides, 0) * Vector3.forward;
                    for (int j = 0; j < profile.Length; j++)
                    {
                        int k = j * sides + i;
                        v[k] = center + radial * profile[j].radius + Vector3.up * profile[j].height;
                        if (j == 0) continue;
                        int next = j * sides + (i + 1) % sides;
                        Quad(faces, k - sides, next - sides, k, next);
                    }
                }
                Surface("Layover fountain", v, faces, finish, false);
            }

            // One solid obstacle for the basin. Water and spray are visual only.
            var basin = new GameObject("Layover fountain basin");
            basin.transform.SetParent(root, false);
            basin.transform.position = center;
            var solid = basin.AddComponent<MeshCollider>();
            var hull = new Mesh { name = "Fountain basin" };
            var rim = new Vector3[sides * 2];
            var wall = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                rim[i] = Quaternion.Euler(0, i * 360f / sides, 0) * Vector3.forward * 25;
                rim[i + sides] = rim[i] + Vector3.up * 2.1f;
                int next = (i + 1) % sides;
                Quad(wall, i, next, i + sides, next + sides);
            }
            hull.vertices = rim;
            hull.SetTriangles(wall, 0);
            meshes.Add(hull);
            solid.convex = true;
            solid.sharedMesh = hull;

            Bowl(stone, (25,0), (25,1), (24.6f,1.2f), (24.6f,2), (25,2), (25,2.35f), (23.6f,2.35f), (23.6f,1.7f));
            Bowl(tile, (24.65f,1.2f), (24.65f,2));
            Bowl(water, (23.65f,2.02f), (0,2.02f));
            Bowl(stone, (6,2), (6,2.7f), (4,3.1f), (3,5), (10,6.3f), (10,7), (9.4f,7), (9.4f,6.5f));
            Bowl(tile, (5,5.25f), (9.8f,6.1f), (10.1f,6.45f));
            Bowl(gold, (10.1f,6.45f), (10.1f,6.75f));
            Bowl(water, (9.45f,6.85f), (0,6.85f));
            Bowl(stone, (3.2f,6.8f), (2,7.8f), (2,9.7f), (5,10.7f), (5,11.5f), (0,11.5f));
            Bowl(gold, (5.05f,10.8f), (5.05f,11.15f));
            Bowl(water, (4.85f,11.55f), (0,11.55f));

            // A monument to the traffic cone, complete with reflective bands.
            Box("Golden cone base", center + Vector3.up * 12, new Vector3(5.5f, .85f, 5.5f), gold);
            Bowl(gold, (2.45f,12.4f), (1.85f,14.4f));
            Bowl(white, (1.85f,14.4f), (1.49f,15.6f));
            Bowl(gold, (1.49f,15.6f), (1.19f,16.6f));
            Bowl(white, (1.19f,16.6f), (.89f,17.6f));
            Bowl(gold, (.89f,17.6f), (.44f,19.1f), (0,19.1f));

            // Each tube follows a ballistic arc. Flow highlights move in
            // flight-time coordinates, with one material for all nozzles.
            fountainJets = Finish("Fountain spray", Color.white);
            var flow = new Texture2D(1, 32, TextureFormat.RGBA32, true);
            var random = new System.Random(236);
            for (int i = 0; i < flow.height; i++)
                flow.SetPixel(0, i, Color.Lerp(new Color(.19f,.68f,.98f), Color.white, (float)random.NextDouble()));
            flow.Apply(true, true);
            textures.Add(flow);
            fountainJets.mainTexture = flow;
            var jets = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            void Spray(int count, float offset, float from, float y, float to, float landing, float rise, float width)
            {
                const int steps = 32, facets = 8;
                float flight = Mathf.Sqrt(8 * rise / 9.81f);
                for (int i = 0; i < count; i++)
                {
                    var radial = Quaternion.Euler(0, offset + i * 360f / count, 0) * Vector3.forward;
                    var across = Vector3.Cross(Vector3.up, radial);
                    for (int j = 0; j <= steps; j++)
                    {
                        float t = (float)j / steps;
                        var p = center + radial * Mathf.Lerp(from, to, t) +
                            Vector3.up * (Mathf.Lerp(y, landing, t) + 4 * rise * t * (1 - t));
                        var tangent = radial * (to - from) + Vector3.up * (landing - y + 4 * rise * (1 - 2*t));
                        var normal = Vector3.Cross(tangent, across).normalized;
                        int first = jets.Count;
                        for (int k = 0; k < facets; k++)
                        {
                            float angle = k * 2 * Mathf.PI / facets;
                            jets.Add(p + width * (across * Mathf.Cos(angle) + normal * Mathf.Sin(angle)));
                            uv.Add(new Vector2(0, t * flight + i * .37f + k * .016f));
                            if (j == 0) continue;
                            int a = first + k, b = first + (k + 1) % facets;
                            Quad(triangles, a - facets, b - facets, a, b);
                        }
                    }
                }
                Bowl(foam, (to + width * 2,landing), (to,landing + width), (to - width * 2,landing));
            }
            Spray(16, 0, 9.6f, 6.9f, 19.5f, 2.02f, 7, .24f);
            Spray(8, 11.25f, 4.1f, 11.5f, 8, 6.85f, 5, .22f);
            Spray(24, 7.5f, 22.8f, 2, 21, 2.02f, 2, .13f);
            var streams = MakeMesh("Layover jets", jets.ToArray(), triangles, fountainJets, false);
            streams.GetComponent<MeshFilter>().sharedMesh.SetUVs(0, uv);
        }
    }
}
