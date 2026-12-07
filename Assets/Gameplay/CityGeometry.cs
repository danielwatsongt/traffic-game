
using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Gameplay
{
    public sealed class CityGeometry
    {
        public static Vector3 Unity(N3 point) => new(point.X, point.Y, point.Z);
        public static N3 Numeric(Vector3 point) => new(point.x, point.y, point.z);

        private readonly Transform root;
        private readonly List<Mesh> meshes = new();
        public readonly Material Road, Stripe, Grass, Paint, Dark, Concrete;
        private readonly Material[] buildings;
        private readonly Material green, red;
        private readonly List<(Lane lane, Renderer light)> signs = new();
        private bool[] currentSignals;
        public CityGeometry(Transform parent, Material template)
        {
            root = new GameObject("First Commute city").transform;
            root.SetParent(parent, false);
            Road = Tint(template, new Color(.20f, .23f, .25f));
            Stripe = Tint(template, new Color(.95f, .86f, .49f));
            Grass = Tint(template, new Color(.28f, .43f, .33f));
            Paint = Tint(template, new Color(.15f, .65f, .78f));
            Dark = Tint(template, new Color(.10f, .16f, .19f));
            Concrete = Tint(template, new Color(.55f, .57f, .54f));
            green = Tint(template, new Color(.15f, .91f, .25f));
            red = Tint(template, new Color(.93f, .13f, .08f));
            buildings = new[] { Concrete, Tint(template, new Color(.65f, .40f, .31f)),
                Tint(template, new Color(.40f, .50f, .57f)), Tint(template, new Color(.60f, .58f, .44f)) };
        }

        public static Material Tint(Material template, Color color)
        {
            var material = new Material(template);
            material.color = color;
            return material;
        }

        public void Build(City city, RoadNetwork network)
        {
            Ground();
            foreach (var street in city.Streets)
            {
                float half = street.Width * street.Lanes * (street.OneWay ? .5f : 1);
                Strip(street.Center, -half - 1.15f, half + 1.15f, .24f, Road, true);
                if (!street.OneWay) Strip(street.Center, -.09f, .09f, .26f, Stripe, false);
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    float side = edge * (half + 1.05f);
                    Strip(street.Center, side - .06f, side + .06f, .26f, Stripe, false);
                    if (!street.Freeway)
                    {
                        float outer = side + edge * 1.8f;
                        Strip(street.Center, Mathf.Min(side, outer), Mathf.Max(side, outer), .35f, Concrete, true);
                    }
                    else
                    {
                        for (int i = 2; i < street.Center.Length - 2; i++)
                        {
                            Vector3 a = Unity(street.Center[i]), b = Unity(street.Center[i + 1]);
                            Vector3 tangent = b - a;
                            Vector3 normal = Vector3.Cross(Vector3.up, tangent.normalized);
                            var barrier = Box("Freeway barrier", (a + b) * .5f + normal * (side + edge * .5f)
                                + Vector3.up * .68f, new Vector3(.38f, .85f, tangent.magnitude + .12f), Concrete);
                            barrier.transform.rotation = Quaternion.LookRotation(tangent);
                        }
                    }
                }
                for (int line = 1; line < street.Lanes; line++)
                for (int side = -1; side <= 1; side += 2)
                    Strip(street.Center, side * line * street.Width - .05f,
                        side * line * street.Width + .05f, .265f, Stripe, false, true);
            }
            for (int node = 0; node < network.Nodes.Length; node++)
            {
                float radius = 7;
                foreach (int exit in network.Outgoing[node])
                {
                    var lane = network.Lanes[exit];
                    radius = Mathf.Max(radius, lane.Width * (lane.Side + 1) + 2.8f);
                }
                Pad(Unity(network.Nodes[node]), radius);
            }
            foreach (var lane in network.Lanes)
            {
                var control = network.Controls[lane.To];
                if (lane.Side != 0 || control == Control.Yield || control == Control.Merge) continue;
                Vector3 end = Unity(lane.At(lane.Length, out var tangent));
                Vector3 forward = Unity(tangent);
                Vector3 lateral = Vector3.Cross(Vector3.up, forward).normalized;
                Vector3 side = end + lateral * (control == Control.Signal ? 7 : 4) - forward * 1.4f;
                float height = control == Control.Signal ? 4 : 2.4f;
                Box("Control post", side + Vector3.up * height * .5f,
                    new Vector3(.12f, height, .12f), Dark);
                var head = Box(control.ToString(), side + Vector3.up * height,
                    new Vector3(.65f, .65f, .45f), red);
                if (control == Control.Signal) signs.Add((lane, head.GetComponent<Renderer>()));
            }
            currentSignals = new bool[signs.Count];
            Populate(city, network);
        }

        public void UpdateSignals(Traffic model)
        {
            for (int i = 0; i < signs.Count; i++)
            {
                var (lane, light) = signs[i];
                bool open = model.Green(lane);
                if (currentSignals[i] == open) continue;
                currentSignals[i] = open;
                light.sharedMaterial = open ? green : red;
            }
        }

        private void Ground()
        {
            const int cells = 48;
            const float spacing = 12;
            for (int tileX = -4; tileX < 4; tileX++)
            for (int tileZ = -4; tileZ < 4; tileZ++)
            {
                var vertices = new Vector3[(cells + 1) * (cells + 1)];
                var indices = new List<int>(cells * cells * 6);
                for (int z = 0; z <= cells; z++)
                for (int x = 0; x <= cells; x++)
                {
                    float px = (tileX * cells + x) * spacing, pz = (tileZ * cells + z) * spacing;
                    int i = z * (cells + 1) + x;
                    vertices[i] = new Vector3(px, City.Ground(px, pz) - .19f, pz);
                    if (z < cells && x < cells) Quad(indices, i, i + cells + 1, i + 1, i + cells + 2);
                }
                MakeMesh("Terrain", vertices, indices, Grass, true).layer = 8;
            }
        }

        private void Strip(N3[] points, float left, float right, float height,
            Material material, bool collision, bool dashed = false)
        {
            var vertices = new Vector3[points.Length * 2];
            var indices = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 point = Unity(points[i]) + Vector3.up * height;
                Vector3 tangent = Unity(points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(i - 1, 0)]);
                Vector3 lateral = Vector3.Cross(Vector3.up, tangent.normalized);
                vertices[i * 2] = point + lateral * left;
                vertices[i * 2 + 1] = point + lateral * right;
                if (i + 1 < points.Length && (!dashed || i % 2 == 0))
                    Quad(indices, i * 2 + 1, i * 2, i * 2 + 3, i * 2 + 2);
            }
            MakeMesh("Road strip", vertices, indices, material, collision);
        }

        private void Pad(Vector3 position, float radius)
        {
            var vertices = new Vector3[33];
            var triangles = new List<int>();
            vertices[0] = position + Vector3.up * .22f;
            for (int i = 0; i < 32; i++)
            {
                float angle = 2 * Mathf.PI * i / 32;
                vertices[i + 1] = vertices[0] + new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * radius;
                triangles.Add(0); triangles.Add(i + 1); triangles.Add((i + 1) % 32 + 1);
            }
            MakeMesh("Junction apron", vertices, triangles, Road, true);
        }

        private static void Quad(List<int> triangles, int a, int b, int c, int d)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(b); triangles.Add(d); triangles.Add(c);
        }

        private GameObject MakeMesh(string label, Vector3[] vertices, List<int> indices,
            Material material, bool collision)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(root, false);
            var mesh = new Mesh { name = label, vertices = vertices };
            meshes.Add(mesh);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collision) obj.AddComponent<MeshCollider>().sharedMesh = mesh;
            return obj;
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) Object.Destroy(mesh);
            foreach (var material in buildings) Object.Destroy(material);
            Object.Destroy(Road);
            Object.Destroy(Stripe);
            Object.Destroy(Grass);
            Object.Destroy(Paint);
            Object.Destroy(Dark);
            Object.Destroy(green);
            Object.Destroy(red);
        }

        private void Populate(City city, RoadNetwork network)
        {
            var random = new System.Random(197);
            var nearby = new HashSet<int>();
            for (int i = 0; i < 780; i++)
            {
                float x = random.Next(-1850, 1850), z = random.Next(-1650, 1530);
                var location = new N3(x, City.Ground(x, z), z);
                network.Nearby(location, 55, nearby);
                float nearest = float.PositiveInfinity;
                foreach (int id in nearby)
                {
                    var lane = network.Lanes[id];
                    lane.Project(location, out var closest);
                    nearest = Mathf.Min(nearest, N3.Distance(location, closest));
                }
                if (nearest > 150 || nearest < 19) continue;
                if (i % 3 == 0 || nearest > 76)
                {
                    if (i % 2 == 0) Tree(Unity(location), random.Next(4, 8));
                    continue;
                }
                bool office = x > 950 && z > -570 && z < 500;
                float height = office ? random.Next(12, 32) : random.Next(4, 9);
                var house = Box(office ? "Office module" : "Low rise", Unity(location) +
                    Vector3.up * (height * .5f), new Vector3(random.Next(8, 16), height, random.Next(8, 14)),
                    buildings[random.Next(buildings.Length)]);
                house.isStatic = true;
            }
        }

        private void Tree(Vector3 position, float size)
        {
            Box("Tree trunk", position + Vector3.up * size * .23f,
                new Vector3(.32f, size * .48f, .32f), Dark);
            var crown = Box("Tree crown", position + Vector3.up * size * .69f,
                new Vector3(size * .58f, size * .56f, size * .58f), Grass);
            Object.Destroy(crown.GetComponent<Collider>());
            crown.transform.rotation = Quaternion.Euler(0, 34, 0);
        }

        public GameObject Box(string label, Vector3 position, Vector3 size, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = label;
            box.transform.SetParent(root, false);
            box.transform.SetPositionAndRotation(position, Quaternion.identity);
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            return box;
        }

        public Vector3 ProvingGround()
        {
            var position = new Vector3(-1690, City.Ground(-1690, -1940) + 1, -1940);
            Box("Handling pad", position, new Vector3(130, 1.2f, 100), Road);
            for (int i = 0; i < 8; i++)
                Box("Slalom block", position + new Vector3(-45 + i * 11, 1, (i % 2) * 3), new Vector3(1, 1, 1), Stripe);
            Box("Low curb", position + new Vector3(48, .64f, 15), new Vector3(9, .14f, 35), Concrete);
            return position + new Vector3(-50, 1.25f, -25);
        }
    }
}


