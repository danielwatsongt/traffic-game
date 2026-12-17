using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;
using static Commute.Gameplay.CityGeometry;

namespace Commute.Gameplay
{
    public sealed partial class Railway
    {
        private readonly CityGeometry world;
        private readonly RailLayout layout;
        private readonly Transform root;
        private readonly List<Mesh> meshes = new();
        private readonly Material ballast, steel, red, orange, glass;
        private readonly List<Barrier> barriers = new();

        public Railway(Transform parent, CityGeometry city, RoadNetwork graph)
        {
            root = new GameObject("Regional railway").transform;
            root.SetParent(parent, false);
            world = city;
            layout = graph.Rail;
            ballast = Tint(world.Concrete, new Color(.42f, .35f, .31f));
            steel = Tint(world.Concrete, new Color(.72f, .74f, .76f));
            red = Tint(world.Paint, new Color(1, .035f, .015f));
            orange = Tint(world.Paint, new Color(.97f, .36f, .075f));
            glass = Tint(world.Dark, new Color(.055f, .13f, .17f));
            if (layout.Breakwater)
            {
                for (int line = 0; line < layout.Lines; line++)
                {
                    BuildLine(line != 0, line);
                    var stops = layout.LineStations(line);
                    for (int i = line == 2 ? 4 : 0; i < stops.Length; i++)
                    {
                        Platform(i, 1, line);
                        Platform(i, -1, line);
                    }
                }
            }
            else
            {
                BuildLine(false);
                BuildLine(true);
                for (int i = 0; i < layout.Stations.Length; i++)
                {
                    Platform(i, 1);
                    if (i == 1) Platform(i, -1);
                }
            }
            for (int i = 0; i < layout.Crossings.Length; i++) BuildCrossing(graph, i);
        }

        private Vector3 At(bool electric, float along, int track = 0) =>
            CityGeometry.Unity(layout.Point(electric, along, track)) + Vector3.up * City.RoadHeight;

        private sealed class Batch
        {
            public readonly List<Vector3> Points = new();
            public readonly List<int> Indices = new();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = Points.Count;
                Points.Add(a); Points.Add(b); Points.Add(c); Points.Add(d);
                Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
                Indices.Add(i); Indices.Add(i + 2); Indices.Add(i + 3);
            }
        }

        private void Surface(Batch batch, string name, Material material, int layer = -1)
        {
            if (batch.Points.Count == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(batch.Points);
            mesh.SetTriangles(batch.Indices, 0);
            mesh.RecalculateNormals();
            meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (layer < 0) return;
            go.layer = layer;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private Vector3 OnLine(int line, float s, int track = 0) =>
            CityGeometry.Unity(layout.LinePoint(line, s, track)) + Vector3.up * City.RoadHeight;

        private void BuildLine(bool electric, int line = -1)
        {
            bool cityLine = line >= 0;
            Vector3 Sample(float s) => cityLine ? OnLine(line, s) : At(electric, s);
            var slab = new Batch();
            var panels = new Batch();
            var rails = new Batch();
            var ties = new Batch();
            var shoulders = new Batch();
            var soffit = new Batch();
            var crossings = layout.Crossings.Where(g => cityLine ? g.Line == line : g.Light == electric).ToArray();
            float start = electric ? 0 : -1700;
            // The two urban routes share the same infrastructure up to Crown.
            // Their fillets start 105 m before the downtown divergence control.
            if (line == 2) start = Mathf.Max(0, layout.LineStations(2)[3] - 105);
            float end = cityLine ? layout.LineLength(line) + (electric ? 0 : 1700) : electric ? layout.LightLength : layout.FreightLength + 1700;
            float nextPier = 0;
            var up = Vector3.up;

            (Vector3 p, Vector3 right, float width, float loop, float panel) Section(float s)
            {
                var p = Sample(s);
                var right = Vector3.Cross(up, Sample(s + 1) - Sample(s - 1)).normalized;
                float loop = cityLine ? Vector3.Distance(OnLine(line, s, 1), p) : electric ? layout.LoopOffset(s) : 0;
                float gap = float.MaxValue;
                foreach (var crossing in crossings)
                    gap = Mathf.Min(gap, Mathf.Abs(s - crossing.Along) - crossing.HalfWidth);
                if (!electric && gap > 2)
                    p.y += .022f * Mathf.Sin(s * 1.41f) * Mathf.Clamp01((gap - 2) / 6);
                return (p, right, (electric ? 2.1f : 2.45f) + loop, loop, gap);
            }

            float spanStart = cityLine ? 0 : 2 * Mathf.Round(layout.DistanceAtZ(electric, electric ? 12 : 610) / 2);
            float spanEnd = cityLine ? end : 2 * Mathf.Round(layout.DistanceAtZ(electric, electric ? 760 : 1410) / 2);
            var a = Section(start);
            for (float s = start; s < end; s += 2)
            {
                float to = Mathf.Min(end, s + 2);
                var b = Section(to);
                var mid = (a.p + b.p) * .5f;
                var dir = b.p - a.p;
                bool panel = Mathf.Min(a.panel, b.panel) < 1;
                float surface = cityLine ? world.GroundAt(mid.x, mid.z) : 0;
                bool bridge = cityLine ? !panel && mid.y - surface > 3 : s >= spanStart && s < spanEnd;
                bool buried = cityLine && surface - mid.y > 5;
                var left = a.p - a.right * a.width;
                var right = a.p + a.right * a.width;
                var nextLeft = b.p - b.right * b.width;
                var nextRight = b.p + b.right * b.width;
                (panel ? panels : slab).Quad(left, nextLeft, nextRight, right);
                if (bridge)
                {
                    var depth = up * .88f;
                    soffit.Quad(left - depth, right - depth, nextRight - depth, nextLeft - depth);
                    soffit.Quad(left, left - depth, nextLeft - depth, nextLeft);
                    soffit.Quad(right, nextRight, nextRight - depth, right - depth);
                    if (s >= nextPier)
                    {
                        // Leave the freeway and creek openings clear, including both carriageways.
                        bool clear = electric ? mid.z < 240 || mid.z > 329 :
                            (mid.z < 944 || mid.z > 1030) && (mid.z < 1115 || mid.z > 1220);
                        if (cityLine)
                        {
                            clear = world.RailSupportClear(mid, surface);
                            nextPier = s + 10;
                        }
                        float ground = cityLine ? surface : world.GroundAt(mid.x, mid.z);
                        float height = mid.y - ground;
                        if (clear && height > 1)
                        {
                            Box("Rail pier", mid - up * (height * .5f + .4f),
                                new Vector3(2.5f, height, 2.3f), world.Concrete);
                            nextPier = s + 42;
                        }
                    }
                    // Overlap adjacent parapets at each joint. The clear width is less
                    // than the combined train and player widths, on both single tracks.
                    if (!cityLine && (s - spanStart) % 8 == 0)
                    {
                        var finish = At(electric, Mathf.Min(s + 8, spanEnd));
                        var q = Quaternion.LookRotation(finish - a.p);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var center = (finish + a.p) * .5f + q * Vector3.right * (side * (a.width - .12f));
                            var wall = Box("Rail bridge parapet", center + up * .58f,
                                new Vector3(.30f, 1.27f, Vector3.Distance(a.p, finish) + .10f), world.Concrete);
                            wall.rotation = q;
                        }
                    }
                }
                else if (!buried && !(cityLine && panel))
                {
                    // Taper the formation down to the excavated ground. Keep the road
                    // approaches unobstructed where they run across this embankment.
                    Vector3 Foot(Vector3 p, Vector3 normal)
                    {
                        float drop = p.y - world.GroundAt(p.x, p.z);
                        p += normal * Mathf.Clamp(drop * 2 + 2, 2, 8);
                        p.y = Mathf.Min(p.y - .14f, world.GroundAt(p.x, p.z) - .35f);
                        return p;
                    }
                    shoulders.Quad(Foot(left, -a.right), Foot(nextLeft, -b.right), nextLeft, left);
                    shoulders.Quad(right, nextRight, Foot(nextRight, b.right), Foot(right, a.right));
                }
                for (int track = 1; track >= -1; track -= 2)
                {
                    if (track == -1 && a.loop == 0 && b.loop == 0) break;
                    var pa = a.p + a.right * (track * a.loop);
                    var pb = b.p + b.right * (track * b.loop);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = side * .75f;
                        // The embedded running surface and track bed share a collision plane.
                        var raised = up * (panel ? .026f : .018f);
                        rails.Quad(pa + a.right * (x - .065f) + raised, pb + b.right * (x - .065f) + raised,
                            pb + b.right * (x + .065f) + raised, pa + a.right * (x + .065f) + raised);
                    }
                    if (electric || panel) continue;
                    for (int j = 0; j < 2; j++)
                    {
                        var p = pa + dir * (.2f + j * .5f) + up * .015f;
                        var w = a.right * 1.24f;
                        ties.Quad(p - w, p - w + dir * .12f, p + w + dir * .12f, p + w);
                    }
                }
                a = b;
            }
            Surface(slab, electric ? "Tram slab" : "Freight ballast", electric ? world.Concrete : ballast, electric ? 9 : 10);
            Surface(panels, "Flush level crossings", world.Road, 9);
            Surface(soffit, "Rail viaduct", world.Dark, 0);
            Surface(shoulders, "Formation slopes", ballast, 10);
            Surface(rails, "Running rails", steel);
            Surface(ties, "Timber sleepers", world.Dark);
        }

        private Transform Box(string name, Vector3 position, Vector3 size, Material material,
            Transform parent = null, bool solid = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent ? parent : root, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) go.GetComponent<Collider>().enabled = false;
            return go.transform;
        }

        private void Platform(int station, int side, int line = -1)
        {
            Vector3 Sample(float d) => line < 0 ? At(true, d, side) : OnLine(line, d, side);
            float s = line < 0 ? layout.Stations[station] : layout.LineStations(line)[station];
            string name = line < 0 ? new[] { "South Gardens", "Midtown Market", "Bench Rise", "Work Square" }[station] :
                station < 4 ? new[] { "Airport", "Hotels", "Arena", "Crown" }[station] :
                line == 1 ? new[] { "Oaks", "Bowl" }[station - 4] :
                new[] { "East", "Milk median", "Summit" }[station - 4];
            var platform = new GameObject(name).transform;
            platform.SetParent(root, false);
            if (line >= 0)
            {
                // Follow the track through curves. A single long rectangle
                // crosses the swept train envelope on the inside of a bend.
                for (int i = -5; i <= 5; i++)
                {
                    var a = Sample(s + 4 * i - 2);
                    var b = Sample(s + 4 * i + 2);
                    var section = new GameObject("Platform section").transform;
                    section.SetParent(platform, false);
                    section.SetPositionAndRotation((a + b) * .5f, Quaternion.LookRotation(b - a));
                    float length = Vector3.Distance(a, b) + .16f;
                    Box("Station platform", new Vector3(3.66f * side, -.2f, 0),
                        new Vector3(3.25f, 1.24f, length), world.Concrete, section);
                    Box("Safety stripe", new Vector3(2.38f * side, .431f, 0),
                        new Vector3(.16f, .02f, length), world.Stripe, section, false);
                    if (Mathf.Abs(i) > 2) continue;
                    if (i % 2 == 0)
                        Box("Shelter post", new Vector3(4.55f * side, 1.94f, 0),
                            new Vector3(.17f, 3.1f, .17f), world.Dark, section);
                    Box("Shelter canopy", new Vector3(4.01f * side, 3.5f, 0),
                        new Vector3(3.1f, .24f, length), line == 1 ? world.Paint : glass, section);
                }
                return;
            }
            platform.SetPositionAndRotation(Sample(s), Quaternion.LookRotation(Sample(s + 18) - Sample(s - 18)));
            Box("Station platform", new Vector3(3.42f * side, -.2f, 0), new Vector3(3.25f, 1.24f, 44), world.Concrete, platform);
            Box("Safety stripe", new Vector3(2.1f * side, .431f, 0), new Vector3(.16f, .02f, 44), world.Stripe, platform, false);
            for (int i = -1; i <= 1; i++)
                Box("Shelter post", new Vector3(4.25f * side, 1.94f, i * 8), new Vector3(.17f, 3.1f, .17f), world.Dark, platform);
            Box("Shelter canopy", new Vector3(3.65f * side, 3.5f, 0), new Vector3(3.1f, .24f, 18), world.Paint, platform);
        }

        public void Dispose()
        {
            if (chime) Object.Destroy(chime);
            foreach (var mesh in meshes) Object.Destroy(mesh);
            foreach (var material in new[] { ballast, steel, red, orange, glass }) Object.Destroy(material);
            Object.Destroy(root.gameObject);
        }
    }
}
