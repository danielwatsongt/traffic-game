using System.Collections.Generic;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private readonly List<Material> farmSurfaces = new();
        private Material dirt, soil, wheat, leaves, wheelRuts;
        private int cropPlots, accessDrives;
        private Material FarmDirt => dirt ??= FieldMaterial("Farm dirt", new Color(.56f, .39f, .24f));

        private Material FieldMaterial(string label, Color tint)
        {
            var material = Tint(Grass, tint);
            material.name = label;
            material.SetFloat("_Smoothness", 0);
            farmSurfaces.Add(material);
            return material;
        }

        // A row is a pair of low sloping faces over a continuous cultivated
        // strip. The underlying terrain remains driveable between and over rows.
        private void CropPlot(Vector3 ground, Quaternion facing, float width, float length, int variant)
        {
            soil ??= FieldMaterial("Tilled earth", new Color(.35f, .235f, .15f));
            wheat ??= FieldMaterial("Ripe grain", new Color(.85f, .64f, .23f));
            leaves ??= FieldMaterial("Young crops", new Color(.43f, .58f, .135f));
            bool ripe = (variant & 1) == 0;
            int rows = Mathf.Max(1, Mathf.RoundToInt(width / 1.65f));
            int samples = Mathf.Max(2, Mathf.CeilToInt(length / 2.5f));
            var bed = new Vector3[(rows + 1) * (samples + 1)];
            var faces = new List<int>();
            var right = facing * Vector3.right;
            var forward = facing * Vector3.forward;
            for (int j = 0; j <= samples; j++)
            for (int i = 0; i <= rows; i++)
            {
                var p = ground + right * (width * (i / (float)rows - .5f))
                    + forward * (length * (j / (float)samples - .5f));
                p.y = TerrainSurface(p) + .045f;
                int k = j * (rows + 1) + i;
                bed[k] = p;
                if (i < rows && j < samples) Quad(faces, k + 1, k, k + rows + 2, k + rows + 1);
            }
            Surface("Ploughed field", bed, faces, soil, false);
            var plants = new Vector3[rows * (samples + 1) * 3];
            faces.Clear();
            var random = new System.Random(unchecked(city.WorldSeed.Value + 7919 * ++cropPlots));
            for (int i = 0; i < rows; i++)
            for (int j = 0; j <= samples; j++)
            {
                int k = j * (rows + 1) + i;
                int v = (i * (samples + 1) + j) * 3;
                float rise = (ripe ? .69f : .36f) + .13f * (float)random.NextDouble();
                if (j == 0 || j == samples) rise = .025f;
                plants[v] = Vector3.Lerp(bed[k], bed[k + 1], .18f);
                plants[v + 1] = (bed[k] + bed[k + 1]) * .5f + Vector3.up * rise;
                plants[v + 2] = Vector3.Lerp(bed[k], bed[k + 1], .82f);
                if (j == samples) continue;
                Quad(faces, v + 1, v, v + 4, v + 3);
                Quad(faces, v + 2, v + 1, v + 5, v + 4);
            }
            Surface("Crop rows", plants, faces, ripe ? wheat : leaves, false);
        }

        // Grade a single loose-surface track to the ground. Only the two
        // wheel paths use the lighter dirt, with no collider seams between them.
        private static List<Vector3> DriveCenterline(Vector3[] points)
        {
            var center = new List<Vector3> { points[0] };
            void Straight(Vector3 end)
            {
                var start = center[^1];
                int count = Mathf.CeilToInt(Vector3.Distance(start, end) / 1.5f);
                for (int j = 1; j <= count; j++)
                    center.Add(Vector3.Lerp(start, end, j / (float)count));
            }
            // Round the turn before offsetting both verges. An abrupt 90 degree
            // join folds the inside edge back across the previous section.
            for (int i = 1; i < points.Length - 1; i++)
            {
                var corner = points[i];
                var incoming = points[i - 1] - corner;
                var outgoing = points[i + 1] - corner;
                float trim = Mathf.Min(6, incoming.magnitude * .45f, outgoing.magnitude * .45f);
                var a = corner + incoming.normalized * trim;
                var b = corner + outgoing.normalized * trim;
                Straight(a);
                for (int n = 1; n <= 8; n++)
                {
                    float t = n / 8f;
                    center.Add(Vector3.Lerp(Vector3.Lerp(a, corner, t), Vector3.Lerp(corner, b, t), t));
                }
            }
            Straight(points[^1]);
            return center;
        }

        private void DirtLane(params Vector3[] points)
        {
            wheelRuts ??= FieldMaterial("Wheel tracks", new Color(.69f, .52f, .34f));
            var center = DriveCenterline(points);
            if (center.Count < 2) return;
            var offsets = new[] { -2.25f, -1.2f, -.58f, .58f, 1.2f, 2.25f };
            var strip = new Vector3[center.Count * offsets.Length];
            var earth = new List<int>();
            var tracks = new List<int>();
            for (int i = 0; i < center.Count; i++)
            {
                var forward = center[Mathf.Min(i + 1, center.Count - 1)] - center[Mathf.Max(0, i - 1)];
                var right = Vector3.Cross(Vector3.up, forward).normalized;
                for (int j = 0; j < offsets.Length; j++)
                {
                    var p = center[i] + right * offsets[j];
                    p.y = TerrainSurface(p) + .035f;
                    int k = i * offsets.Length + j;
                    strip[k] = p;
                    if (i == center.Count - 1 || j == offsets.Length - 1) continue;
                    Quad(j == 1 || j == 3 ? tracks : earth, k + 1, k, k + 1 + offsets.Length, k + offsets.Length);
                }
            }
            Surface("Dirt lane", strip, earth, FarmDirt, false);
            Surface("Wheel tracks", strip, tracks, wheelRuts, false);
            earth.AddRange(tracks);
            MakeSurfaceCollider("Farm drive", new List<Vector3>(strip), earth, 10);
            accessDrives++;
        }
    }
}
