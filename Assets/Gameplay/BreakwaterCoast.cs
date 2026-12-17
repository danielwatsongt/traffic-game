using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private Material beach;
        private readonly List<Transform> waveBands = new();
        private readonly Vector3[] promenade = new Vector3[31];

        // Distance inland from the three southern beach sections of Coastline.
        private static float Inland(float x, float z)
        {
            var line = BreakwaterLand.Coastline;
            int i = z < -3800 ? 1 : z < -2350 ? 2 : 3;
            var a = line[i]; var b = line[i + 1];
            return (x + 6000) - Mathf.Lerp(a.X, b.X, Mathf.InverseLerp(a.Y, b.Y, z + 5000));
        }

        private static float BeachLevel(float x, float z, float natural)
        {
            if (x > -4690 || z < -4350 || z > -1540) return natural;
            float d = Inland(x, z);
            float influence = Mathf.Min(Mathf.Clamp01((z + 4350) / 100),
                Mathf.Clamp01((-1540 - z) / 300)) * Mathf.Clamp01((165 - Mathf.Abs(d)) / 48);
            return Mathf.Lerp(natural, Mathf.Clamp(d * .017f, -3, 2.1f), influence);
        }

        private void BeachTile(Vector3[] vertices, List<int> triangles)
        {
            beach ??= Tint(Grass, new Color(.86f, .75f, .51f));
            var sand = new List<int>();
            var inland = new List<int>();
            for (int i = 0; i < triangles.Count; i += 3)
            {
                var p = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3;
                var batch = p.z is > -4300 and < -1720 && Mathf.Abs(Inland(p.x, p.z)) < 130 ? sand : inland;
                batch.Add(triangles[i]);
                batch.Add(triangles[i + 1]);
                batch.Add(triangles[i + 2]);
            }
            if (inland.Count > 0) MakeMesh("Terrain", vertices, inland, Grass, true).layer = 8;
            if (sand.Count > 0)
            {
                var obj = MakeMesh("Beach sand", vertices, sand, beach, true);
                obj.layer = 10;
                obj.AddComponent<BeachSand>();
            }
        }

        private Vector3 AtGrade(float e, float n)
        {
            var p = new Vector3(e - 6000, 0, n - 5000);
            p.y = TerrainSurface(p);
            return p;
        }

        private void Path(string label, float e, float n, float toE, float toN, float width, Material mat)
        {
            int count = Mathf.CeilToInt(Vector2.Distance(new Vector2(e, n), new Vector2(toE, toN)) / 5);
            var path = new System.Numerics.Vector3[count + 1];
            for (int i = 0; i <= count; i++)
            {
                float t = (float)i / count;
                path[i] = Numeric(AtGrade(Mathf.Lerp(e, toE, t), Mathf.Lerp(n, toN, t)));
            }
            var mesh = new Vector3[(count + 1) * 2];
            var indices = new List<int>();
            for (int i = 0; i <= count; i++)
            {
                var side = Unity(City.Right(path, i)) * (width * .5f);
                var center = Unity(path[i]) + Vector3.up * .035f;
                mesh[2 * i] = center - side;
                mesh[2 * i + 1] = center + side;
                if (i > 0) Quad(indices, 2 * i - 2, 2 * i, 2 * i - 1, 2 * i + 1);
            }
            bool loose = mat == beach || mat == cutStone;
            var segment = MakeMesh(label, mesh, indices, mat, width > .5f);
            segment.layer = loose ? 10 : mat == Road ? 9 : PlayerCar.SidewalkLayer;
            if (mat == beach) segment.AddComponent<BeachSand>();
        }

        private void BuildBeach()
        {
            // A narrow visual-only crest washes up to the collision shoreline.
            var foam = new Vector3[162];
            var faces = new List<int>();
            for (int i = 0; i <= 80; i++)
            {
                float z = -4160 + i * 26;
                float x = -Inland(0, z) + Mathf.Sin(i * .73f) * 3;
                foam[2 * i] = new Vector3(x - 2, .05f, z);
                foam[2 * i + 1] = new Vector3(x + 1, .10f, z);
                if (i > 0) Quad(faces, 2 * i - 2, 2 * i, 2 * i - 1, 2 * i + 1);
            }
            for (int i = 0; i < 3; i++)
                waveBands.Add(MakeMesh("Surf", foam, faces, white, false).transform);

            Vector3 Board(float z, float d)
            {
                float x = -Inland(0, z) + d;
                return new Vector3(x, TerrainSurface(new Vector3(x, 0, z)), z);
            }
            for (int i = 0; i < 30; i++)
            {
                float z = -3800 + i * 34;
                var p = Board(z, 118);
                var next = Board(z + 34, 118);
                promenade[i] = p + Vector3.up * .09f;
                promenade[i + 1] = next + Vector3.up * .09f;
                var span = next - p;
                var deck = Box("Strand boardwalk", (p + next) * .5f - Vector3.up * .2f,
                    new Vector3(7, .58f, span.magnitude + .5f), Concrete);
                deck.transform.rotation = Quaternion.LookRotation(span);
                deck.layer = PlayerCar.SidewalkLayer;
                if (i % 3 == 0)
                {
                    var bollard = p - Vector3.right * 3;
                    Box("Bollard", bollard + Vector3.up * .49f, new Vector3(.24f, 1.15f, .24f), Dark);
                }
                if (i % 5 != 0)
                {
                    var shop = Board(z, 135);
                    Box("Boardwalk shop", shop + Vector3.up * 2, new Vector3(16, 6, 22), buildings[i % 4]);
                    Box("Shop awning", shop + new Vector3(-8, 3, 0), new Vector3(4, .3f, 21), i % 2 == 0 ? Paint : white);
                }
                Tree(Board(z, 102), 6.7f);
            }
            // Two separate walk links from the promenade to the Strand lots.
            Path("Beach walk", 1080, 1560, 1420, 1560, 4, Concrete);
            Path("Beach walk", 1128, 1900, 1468, 1900, 4, Concrete);
            var tower = AtGrade(1040, 5150);
            Box("Lighthouse", tower + Vector3.up * 12, new Vector3(7, 28, 7), white);
            Box("Lantern gallery", tower + Vector3.up * 26, new Vector3(11, 2, 11), red);
            Box("Lantern", tower + Vector3.up * 29, new Vector3(5, 5, 5), Stripe);
            Box("Lantern cap", tower + Vector3.up * 32, new Vector3(8, 1, 8), red);
            for (int j = 0; j < 4; ++j)
            {
                var pier = new Vector3(-3760 + 105 * j, .27f, 805);
                Box("Marina finger", pier, new Vector3(7, .62f, 174), Concrete);
                for (int k = -3; k < 3; k++)
                    Box("Boat slip", pier + new Vector3(13, 0, k * 22), new Vector3(22, .58f, 2.3f), Concrete);
            }
            Box("Harbor walk", new Vector3(-3600, .35f, 890), new Vector3(330, .62f, 6), Concrete);
            Campus(AtGrade(2060, 4485), 86, 64, 15, "KITE RESORT", false);
            Path("Kite walk", 1910, 4600, 2060, 4517, 6, Concrete);
        }

        public void UpdateSurf(float time)
        {
            for (int i = 0; i < waveBands.Count; i++)
            {
                float cycle = Mathf.Repeat(time * .14f + i / 3f, 1);
                waveBands[i].localPosition = new Vector3(Mathf.Lerp(-52, 4, cycle),
                    Mathf.Sin(cycle * Mathf.PI) * .28f - .11f, 0);
            }
        }
    }
}
