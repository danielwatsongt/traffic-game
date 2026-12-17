using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class TrafficBridge
    {
        private readonly struct VisibilityBounds
        {
            private readonly float minX, minZ, maxX, maxZ;
            public VisibilityBounds(Lane lane, float halo)
            {
                minX = minZ = float.PositiveInfinity;
                maxX = maxZ = float.NegativeInfinity;
                foreach (var p in lane.Points)
                {
                    minX = Mathf.Min(minX, p.X - halo);
                    maxX = Mathf.Max(maxX, p.X + halo);
                    minZ = Mathf.Min(minZ, p.Z - halo);
                    maxZ = Mathf.Max(maxZ, p.Z + halo);
                }
            }
            public bool Outside(Vector3 p) => p.x < minX || p.x > maxX || p.z < minZ || p.z > maxZ;
        }
        private VisibilityBounds[] visibility;

        // The traffic model retains every driver. Beyond the collision activation
        // radius only the visual representation changes, at the same world pose.
        private sealed class Silhouettes
        {
            private readonly GameObject root;
            private readonly Mesh mesh;
            private readonly List<Vector3> vertices = new();
            private readonly List<int> faces = new();
            private static readonly int[] BoxFaces = {
                0,1,2, 1,3,2, 4,6,5, 5,6,7, 0,2,4, 2,6,4,
                1,5,3, 5,7,3, 0,4,1, 4,5,1, 2,3,6, 3,7,6
            };

            public Silhouettes(Material paint)
            {
                root = new GameObject("Distant traffic");
                mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.MarkDynamic();
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                root.AddComponent<MeshRenderer>().sharedMaterial = paint;
            }

            public void Add(Vector3 center, Vector3 width, Vector3 length, Vector3 height)
            {
                int start = vertices.Count;
                vertices.Add(center - width - length);
                vertices.Add(center + width - length);
                vertices.Add(center - width + length);
                vertices.Add(center + width + length);
                for (int i = 0; i < 4; ++i) vertices.Add(vertices[start + i] + height);
                if (vertices.Count / 8 * BoxFaces.Length > faces.Count)
                    foreach (int corner in BoxFaces) faces.Add(corner + start);
            }

            public void Draw()
            {
                mesh.Clear();
                if (vertices.Count == 0) return;
                mesh.SetVertices(vertices);
                mesh.SetTriangles(faces, 0, vertices.Count / 8 * BoxFaces.Length, 0);
                mesh.RecalculateNormals();
                vertices.Clear();
            }

            public void Dispose()
            {
                Object.Destroy(root);
                Object.Destroy(mesh);
            }
        }

        private Silhouettes concreteCars, darkCars, blueCars;
        private Dictionary<int, Vector3> distant = new(), previousDistant = new();
        public int DetailedViews => views.Count;

        private void AddDistant(Driver car, Vector3 position, Vector3 direction)
        {
            if (concreteCars == null)
            {
                concreteCars = new Silhouettes(geometry.Concrete);
                darkCars = new Silhouettes(geometry.Dark);
                blueCars = new Silhouettes(geometry.Paint);
            }
            distant[car.Id] = position;
            var batch = car.Id % 3 == 0 ? concreteCars : car.Id % 2 == 0 ? darkCars : blueCars;
            var across = Vector3.Cross(Vector3.up, direction).normalized;
            var rise = Vector3.Cross(direction, across);
            var w = across * (car.Width * .5f);
            var l = direction * (car.Length * .5f);
            batch.Add(position - rise * .54f, w, l, rise * 1.08f);
            darkCars.Add(position + rise * .54f, w * .87f, l * .52f, rise * .46f);
        }

        private void CommitDistant(Vector3 center)
        {
            if (concreteCars == null) return;
            concreteCars.Draw();
            darkCars.Draw();
            blueCars.Draw();
            foreach (var old in previousDistant)
                if (!distant.ContainsKey(old.Key) && !seen.Contains(old.Key) &&
                    Vector3.Distance(center, old.Value) < traffic.Network.VisibilityDistance)
                    VisibleRemovals++;
            (previousDistant, distant) = (distant, previousDistant);
            distant.Clear();
        }
    }
}
