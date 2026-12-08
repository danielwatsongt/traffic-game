using System.Linq;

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
        private readonly List<Vector3> pavementVertices = new();
        private readonly List<int> pavementTriangles = new();
        private readonly List<Texture2D> textures = new();
        private readonly List<Vector3> sidewalkVertices = new();
        private readonly List<int> sidewalkTriangles = new();
        private City city;
        private RoadNetwork roads;
        private readonly HashSet<int> railCandidates = new();
        private bool generatedCity;
        private bool buildingCity;
        private readonly List<GameObject> sceneryBoxes = new();
        private readonly Dictionary<(int x, int z, Material material), (List<Vector3> vertices, List<int> indices)>
            surfaceBatches = new();
        public int ObjectCount => root.childCount;
        public float GroundAt(float x, float z) => city.GroundAt(x, z);
        public readonly Material Road, Stripe, Grass, Paint, Dark, Concrete;
        private readonly Material[] buildings;
        private readonly Material green, red, signBlue, white, roof;
        private Material creek;
        private readonly List<(Lane lane, Renderer light)> signs = new();
        private bool[] currentSignals;
        public CityGeometry(Transform parent, Material template)
        {
            root = new GameObject("First Commute city").transform;
            root.SetParent(parent, false);
            Road = Tint(template, new Color(.20f, .23f, .25f));
            Stripe = Tint(template, new Color(.95f, .86f, .49f));
            Grass = Tint(template, new Color(.20f, .35f, .20f));
            Paint = Tint(template, new Color(.15f, .65f, .78f));
            Dark = Tint(template, new Color(.10f, .16f, .19f));
            Concrete = Tint(template, new Color(.55f, .57f, .54f));
            green = Tint(template, new Color(.15f, .91f, .25f));
            red = Tint(template, new Color(.93f, .13f, .08f));
            signBlue = Tint(template, new Color(.07f, .32f, .45f));
            white = Tint(template, new Color(.92f, .94f, .91f));
            roof = Tint(template, new Color(.36f, .24f, .23f));
            Pattern(Road, 25, .10f);
            Pattern(Grass, 41, .20f);
            Pattern(Concrete, 37, .08f);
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
            this.city = city;
            roads = network;
            generatedCity = city.WorldSeed.HasValue;
            buildingCity = generatedCity;
            junctionOutlines = city.JunctionEdges;
            Ground();
            if (city.IsFreewayRevolution)
            {
                creek = Tint(Grass, new Color(.20f, .43f, .52f));
                var channel = RegionalTerrain.CreekCenterline.ToArray()
                    .Select(point => new N3(point.X, RegionalTerrain.ValleyFloor, point.Y)).ToArray();
                Strip(channel, -12.5f, 12.5f, .04f, creek, false);
            }
            if (generatedCity)
                terminalDecks.UnionWith(city.Streets.Where(street => street.Freeway)
                    .SelectMany(street => new[] { street.From, street.To })
                    .GroupBy(node => node).Where(group => group.Count() == 1).Select(group => group.Key));
            foreach (var street in city.Streets)
            {
                var deck = street.Pavement;
                float half = street.HalfPavement;
                foreach (int i in new[] { 0, deck.Length - 1 })
                {
                    mouths.Add((City.DeckPoint(street, i, -half), City.DeckPoint(street, i, half)));
                }
                Strip(deck, -half, half, City.RoadHeight, Road, true,
                    grade: street.CrossGrade, bridge: street.Elevated);
                if (!street.OneWay && !street.HasParkingChicane && !street.Shared)
                {
                    Strip(deck, -.21f, -.08f, City.RoadHeight + .018f, Stripe, false, grade: street.CrossGrade);
                    Strip(deck, .08f, .21f, City.RoadHeight + .018f, Stripe, false, grade: street.CrossGrade);
                    if (street.Class == RoadClass.Freeway) Guardrail(street, 0);
                }
                for (int direction = -1; direction <= 1; direction += 2)
                {
                    float edge = direction * (half - (street.HasParking ? 2.5f : .35f));
                    if (!street.Shared)
                        Strip(deck, edge - .075f, edge + .075f, City.RoadHeight + .019f, white, false, grade: street.CrossGrade);
                    if (street.Elevated || city.IsFreewayRevolution &&
                        (street.Freeway || street.Class == RoadClass.Ramp))
                        Guardrail(street, direction * (half - .10f));
                    else if (street.Class != RoadClass.Circulating && !street.Shared)
                        Sidewalk(street, direction, half);
                    for (int line = 1; line < street.Lanes; line++)
                    {
                        float offset = street.OneWay ? street.Width * (line - street.Lanes * .5f) :
                            direction * line * street.Width;
                        if (street.OneWay && direction < 0) continue;
                        Strip(deck, offset - .07f, offset + .07f, City.RoadHeight + .019f, white, false, true, street.CrossGrade);
                    }
                }
                AddFrontage(street, city, network);
                if (street.Class == RoadClass.Freeway && street.Lanes == 3 && !city.IsFreewayRevolution)
                {
                    for (int direction = -1; direction <= 1; direction += 2)
                    {
                        int station = direction > 0 ? deck.Length - 7 : 6;
                        var forward = Unity(deck[station + 1] - deck[station]).normalized * direction;
                        var side = Vector3.Cross(Vector3.up, forward).normalized;
                        var position = Unity(deck[station]) + side * (half - .2f) + Vector3.up * 3.4f;
                        int destination = direction > 0 ? street.To : street.From;
                        bool exits = network.Outgoing[destination].Any(id => network.Lanes[id].Class == RoadClass.Ramp);
                        Sign(exits ? "FREEWAY ENDS" : "MERGE LEFT", position, forward,
                            exits ? signBlue : Stripe, 3.4f, network);
                    }
                }
                if (street.HasParkingChicane)
                {
                    int center = deck.Length / 2;
                    ParkedCar(street, center, 2.25f, Unity(deck[center + 1] - deck[center]), 0);
                }
            }
            for (int node = 0; node < network.Nodes.Length; node++)
                Junction(Unity(network.Nodes[node]), city.JunctionEdges[node], network.Controls[node] == Control.Merge, network);
            if (city.IsFreewayRevolution)
            {
                JoinRegionalBarriers(network);
                RegionalSigns(network);
            }
            else if (generatedCity) JoinFreewayBarriers(city, network);
            MakeSurfaceCollider("Welded asphalt collision", pavementVertices, pavementTriangles, 9);
            if (generatedCity)
                MakeSurfaceCollider("Welded sidewalk collision", sidewalkVertices, sidewalkTriangles, PlayerCar.SidewalkLayer);
            foreach (var lane in network.Lanes)
            {
                var control = network.Controls[lane.To];
                bool stop = control == Control.Stop || control == Control.Priority &&
                    lane.Class != RoadClass.Arterial && lane.Class != RoadClass.Collector;
                bool yield = control == Control.Roundabout && lane.Class != RoadClass.Circulating;
                if (!stop && !yield && control != Control.Signal) continue;
                Vector3 end = Unity(lane.At(lane.Length - (city.IsFreewayRevolution ? Traffic.RegionalStopSetback : 1.9f), out var tangent));
                var forward = Unity(tangent);
                var lateral = Vector3.Cross(Vector3.up, forward).normalized;
                var line = new[] { Numeric(end - forward * .23f), Numeric(end + forward * .23f) };
                Strip(line, -lane.Width * .49f, lane.Width * .49f, City.RoadHeight + .023f, white, false);
                if (lane.LeftPocket)
                {
                    var arrow = end - forward * 9 + Vector3.up * City.RoadHeight;
                    var stem = new[] { Numeric(arrow - forward * 2.4f), Numeric(arrow), Numeric(arrow - lateral * .72f) };
                    Strip(stem, -.10f, .10f, .025f, white, false);
                    var tip = arrow - lateral * .98f + Vector3.up * .025f;
                    Surface("Left turn marking", new[] { tip, tip + lateral * .62f + forward * .33f,
                        tip + lateral * .62f - forward * .33f }, new List<int> { 0, 1, 2 }, white, false);
                }
                var parallel = network.Incoming[lane.To].Count(id => network.Lanes[id].Road == lane.Road);
                if (lane.Side != parallel - 1) continue;
                Vector3 side = end + lateral * (lane.Width * .5f + 2) - forward * 3;
                float height = control == Control.Signal ? 4.7f : 2.3f;
                Box("Control post", side + Vector3.up * height * .5f,
                    new Vector3(.14f, height, .14f), Dark);
                if (stop || yield)
                {
                    Sign(stop ? "STOP" : "YIELD", side + Vector3.up * height, forward, red, .85f, network);
                    continue;
                }
                var head = Box("Signal housing", side + Vector3.up * height,
                    new Vector3(.40f, 1.05f, .37f), Dark);
                head.transform.rotation = Quaternion.LookRotation(forward);
                var lamp = Box("Signal aspect", side + Vector3.up * height - forward * .22f,
                    new Vector3(.29f, .29f, .095f), red);
                lamp.transform.rotation = head.transform.rotation;
                signs.Add((lane, lamp.GetComponent<Renderer>()));
            }
            if (generatedCity) PopulateBlockInteriors(city, network);
            buildingCity = false;
            BatchScenery();
            foreach (var (key, batch) in surfaceBatches)
                MakeMesh("Street surfaces", batch.vertices.ToArray(), batch.indices, key.material, false);
            surfaceBatches.Clear();
            currentSignals = new bool[signs.Count];
            if (!generatedCity) Populate(city, network);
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

        private void BatchScenery()
        {
            var signalAspects = new HashSet<Renderer>(signs.Select(sign => sign.light));
            foreach (var item in sceneryBoxes)
            {
                var renderer = item.GetComponent<MeshRenderer>();
                if (signalAspects.Contains(renderer)) continue;
                var filter = item.GetComponent<MeshFilter>();
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++) vertices[i] = item.transform.TransformPoint(vertices[i]);
                Surface(item.name, vertices, new List<int>(mesh.triangles), renderer.sharedMaterial, false);
                renderer.enabled = false;
                Object.Destroy(renderer);
                Object.Destroy(filter);
            }
            sceneryBoxes.Clear();
        }

        private void Ground()
        {
            const int cells = 48;
            const float spacing = 12;
            int radius = city.Terrain == null ? 4 : 6;
            for (int tileX = -radius; tileX < radius; tileX++)
            for (int tileZ = -radius; tileZ < radius; tileZ++)
            {
                int stride = city.IsFreewayRevolution &&
                    (tileX == -radius || tileX == radius - 1 || tileZ == -radius || tileZ == radius - 1) ? 2 : 1;
                int resolution = cells / stride;
                var vertices = new Vector3[(resolution + 1) * (resolution + 1)];
                var indices = new List<int>(resolution * resolution * 6);
                for (int z = 0; z <= resolution; z++)
                for (int x = 0; x <= resolution; x++)
                {
                    float px = (tileX * cells + x * stride) * spacing, pz = (tileZ * cells + z * stride) * spacing;
                    int i = z * (resolution + 1) + x;
                    float height = city.GroundAt(px, pz);
                    if (stride == 1 && city.IsFreewayRevolution)
                    {
                        if (x % 2 != 0 && ((tileZ == -radius + 1 && z == 0) || (tileZ == radius - 2 && z == resolution)))
                            height = (city.GroundAt(px - spacing, pz) + city.GroundAt(px + spacing, pz)) * .5f;
                        if (z % 2 != 0 && ((tileX == -radius + 1 && x == 0) || (tileX == radius - 2 && x == resolution)))
                            height = (city.GroundAt(px, pz - spacing) + city.GroundAt(px, pz + spacing)) * .5f;
                    }
                    vertices[i] = new Vector3(px, height - .035f, pz);
                    if (z < resolution && x < resolution) Quad(indices, i, i + resolution + 1, i + 1, i + resolution + 2);
                }
                MakeMesh("Terrain", vertices, indices, Grass, true).layer = 8;
            }
        }

        private void Strip(N3[] points, float left, float right, float height,
            Material material, bool collision, bool dashed = false, float[] grade = null, bool bridge = false)
        {
            var vertices = new Vector3[points.Length * 2];
            var indices = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 point = Unity(points[i]) + Vector3.up * height;
                Vector3 lateral = Unity(City.Right(points, i));
                float tilt = grade == null ? 0 : grade[i];
                vertices[i * 2] = point + lateral * left + Vector3.up * (tilt * left);
                vertices[i * 2 + 1] = point + lateral * right + Vector3.up * (tilt * right);
                if (i + 1 < points.Length && (!dashed || (i > 1 && i < points.Length - 3 && i % 3 != 2)))
                    Quad(indices, i * 2 + 1, i * 2, i * 2 + 3, i * 2 + 2);
            }
            Surface("Road strip", vertices, indices, material, collision);
            if (bridge)
                DeckShell(vertices, indices, Enumerable.Range(0, points.Length).Select(i => 2 * i)
                    .Concat(Enumerable.Range(0, points.Length).Reverse().Select(i => 2 * i + 1)).ToArray());
        }

        private void Junction(Vector3 center, N3[] edges, bool elevated, RoadNetwork network)
        {
            if (edges.Length < 3) return;
            var vertices = new Vector3[edges.Length + 1];
            var triangles = new List<int>();
            vertices[0] = center + Vector3.up * City.RoadHeight;
            for (int i = 0; i < edges.Length; i++)
            {
                vertices[i + 1] = Unity(edges[i]) + Vector3.up * City.RoadHeight;
                triangles.Add(0);
                triangles.Add(i + 1);
                triangles.Add((i + 1) % edges.Length + 1);
            }
            Surface("Shared junction", vertices, triangles, Road, true);
            if (elevated)
            {
                DeckShell(vertices, triangles, Enumerable.Range(1, edges.Length).ToArray());
                Support(center, 3.5f, network);
                return;
            }
            for (int i = 0; i < edges.Length; i++)
            {
                Vector3 a = vertices[i + 1], b = vertices[(i + 1) % edges.Length + 1];
                // Same-mouth endpoints have equal radius and a chord centered on their approach.
                // The exact mouth edges are excluded by matching their original two endpoints.
                if (mouths.Contains((edges[i], edges[(i + 1) % edges.Length])) ||
                    mouths.Contains((edges[(i + 1) % edges.Length], edges[i]))) continue;
                var outward = Vector3.Cross(Vector3.up, (a - b).normalized);
                if (Vector3.Dot(outward, (a + b) * .5f - center) < 0) outward = -outward;
                var sidewalk = new[] { a, b, a + outward * 1.65f, b + outward * 1.65f };
                var corner = new List<int>();
                Quad(corner, 1, 0, 3, 2);
                Surface("Flush corner sidewalk", sidewalk, corner, Concrete, true, sidewalk: true);
            }
        }

        private void DeckShell(Vector3[] top, List<int> triangles, int[] perimeter)
        {
            const float thickness = .85f;
            var vertices = top.Concat(top.Select(p => p - Vector3.up * thickness)).ToArray();
            var faces = new List<int>(triangles.Count + perimeter.Length * 6);
            for (int i = 0; i < triangles.Count; i += 3)
            {
                faces.Add(triangles[i] + top.Length);
                faces.Add(triangles[i + 2] + top.Length);
                faces.Add(triangles[i + 1] + top.Length);
            }
            for (int i = 0; i < perimeter.Length; i++)
            {
                int a = perimeter[i], b = perimeter[(i + 1) % perimeter.Length];
                Quad(faces, b, a, b + top.Length, a + top.Length);
            }
            Surface("Concrete bridge deck", vertices, faces, Concrete, false);
        }

        private readonly HashSet<(N3, N3)> mouths = new();
        private readonly HashSet<int> frontageCandidates = new();
        private N3[][] junctionOutlines;

        private void Surface(string label, Vector3[] vertices, List<int> indices, Material material, bool collision, bool sidewalk = false)
        {
            if (vertices.Length == 0 || indices.Count == 0) return;
            if (generatedCity)
            {
                var point = vertices[vertices.Length / 2];
                var key = (Mathf.FloorToInt(point.x / 300), Mathf.FloorToInt(point.z / 300), material);
                if (!surfaceBatches.TryGetValue(key, out var batch))
                    surfaceBatches[key] = batch = (new List<Vector3>(), new List<int>());
                int baseVertex = batch.vertices.Count;
                batch.vertices.AddRange(vertices);
                foreach (int index in indices) batch.indices.Add(index + baseVertex);
            }
            else MakeMesh(label, vertices, indices, material, false);
            if (!collision) return;
            var collisionVertices = sidewalk && generatedCity ? sidewalkVertices : pavementVertices;
            var collisionTriangles = sidewalk && generatedCity ? sidewalkTriangles : pavementTriangles;
            int offset = collisionVertices.Count;
            collisionVertices.AddRange(vertices);
            foreach (int i in indices) collisionTriangles.Add(i + offset);
        }

        private void MakeSurfaceCollider(string label, List<Vector3> vertices, List<int> triangles, int layer)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(root, false);
            obj.layer = layer;
            var mesh = new Mesh { name = obj.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            meshes.Add(mesh);
            obj.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private void Sidewalk(City.Street street, int direction, float half)
        {
            var points = street.Pavement;
            var offset = new[] { half, half + .38f, half + 1.9f, half + 2.45f };
            var vertices = new Vector3[points.Length * offset.Length];
            var indices = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                float taper = Mathf.Clamp01(Mathf.Min(i, points.Length - 1 - i) / 2f);
                var verge = City.DeckPoint(street, i, direction * offset[^1]);
                float ground = city.GroundAt(verge.X, verge.Z);
                if (city.IsFreewayRevolution) ground = Mathf.Clamp(ground, verge.Y - .4f, verge.Y + .2f);
                for (int j = 0; j < offset.Length; j++)
                {
                    var q = Unity(City.DeckPoint(street, i, direction * offset[j]));
                    q.y = j == 0 ? q.y + City.RoadHeight :
                        j == offset.Length - 1 ? ground - .045f :
                        q.y + City.RoadHeight + taper * .075f;
                    vertices[i * offset.Length + j] = q;
                    if (i + 1 == points.Length || j + 1 == offset.Length) continue;
                    int a = i * offset.Length + j, b = a + 1, c = a + offset.Length, d = c + 1;
                    if (direction > 0) Quad(indices, b, a, d, c);
                    else Quad(indices, a, b, c, d);
                }
            }
            Surface("Beveled curb and sidewalk", vertices, indices, Concrete, true, sidewalk: true);
        }

        private readonly HashSet<int> terminalDecks = new();

        private void Guardrail(City.Street street, float side)
        {
            var deck = street.Pavement;
            bool mainline = generatedCity && street.Freeway && !city.IsFreewayRevolution;
            int trim = mainline || city.IsFreewayRevolution ? 0 : 3;
            int first = generatedCity && terminalDecks.Contains(street.From) ? 0 : trim;
            int last = generatedCity && terminalDecks.Contains(street.To) ? 0 : trim;
            for (int i = first; i < deck.Length - 1 - last; i++)
            {
                if (city.IsFreewayRevolution && street.Class == RoadClass.Ramp &&
                    deck[i].Y - city.GroundAt(deck[i].X, deck[i].Z) < 2.6f &&
                    deck[i + 1].Y - city.GroundAt(deck[i + 1].X, deck[i + 1].Z) < 2.6f) continue;
                GuardrailSegment(Unity(City.DeckPoint(street, i, side)),
                    Unity(City.DeckPoint(street, i + 1, side)));
            }
        }

        private void RegionalSigns(RoadNetwork network)
        {
            foreach (var group in network.Trips.Movements.Where(movement => !movement.Through && movement.Via == null)
                .GroupBy(movement => movement.From))
            {
                var lanes = network.Incoming[group.Key].Select(id => network.Lanes[id]);
                var approach = lanes.Where(lane => lane.Freeway || lane.Distributor)
                    .OrderByDescending(lane => lane.Side).FirstOrDefault();
                if (approach == null) continue;
                var label = group.First().Name;
                int separator = label.IndexOf(" to ", System.StringComparison.Ordinal);
                if (separator >= 0) label = label.Substring(separator + 4);
                else if (label.EndsWith("off-ramp", System.StringComparison.Ordinal))
                    label = "EXIT " + label.Split(' ')[0];
                else continue;
                Mark(approach, label.ToUpperInvariant());
            }
            foreach (var lane in network.Lanes)
                if (lane.Freeway && lane.Id == network.OutsideLane[lane.Id] &&
                    network.Outgoing[lane.To].Any(id => network.Lanes[id].Distributor))
                    Mark(lane, "CLOVERLEAF TRANSFERS");

            void Mark(Lane approach, string label)
            {
                float station = Mathf.Max(15, approach.Length - 105);
                Vector3 position = Unity(approach.At(station, out var direction));
                Vector3 forward = Unity(direction);
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                Sign(label, position + right * 5.2f + Vector3.up * 4.2f, forward,
                    signBlue, 4.6f, network);
            }
        }

        private void JoinRegionalBarriers(RoadNetwork network)
        {
            for (int node = 0; node < network.Nodes.Length; node++)
            {
                if (network.Controls[node] != Control.Merge) continue;
                var outline = junctionOutlines[node];
                var openings = network.Incoming[node].Select(id => network.Lanes[id].Points[^1])
                    .Concat(network.Outgoing[node].Select(id => network.Lanes[id].Points[0])).ToArray();
                var connectorPoints = network.Incoming[node]
                    .SelectMany(incoming => network.Outgoing[node]
                        .SelectMany(outgoing => network.Movement(incoming, outgoing).Points)).ToArray();
                for (int i = 0; i < outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i + 1) % outline.Length];
                    if (mouths.Contains((a, b)) || mouths.Contains((b, a))) continue;
                    var run = b - a;
                    if (run.LengthSquared() < .01f) continue;
                    if (openings.Concat(connectorPoints).Any(point =>
                    {
                        float along = Mathf.Clamp01(N3.Dot(point - a, run) / run.LengthSquared());
                        return N3.DistanceSquared(point, a + run * along) < 2.3f * 2.3f;
                    })) continue;
                    GuardrailSegment(Unity(a), Unity(b));
                }
            }
        }

        private void JoinFreewayBarriers(City city, RoadNetwork network)
        {
            foreach (var group in city.Streets.Where(street => street.Freeway)
                .SelectMany(street => new[] { (node: street.From, street), (node: street.To, street) })
                .GroupBy(end => end.node))
            {
                var roads = group.Select(end => end.street).ToArray();
                if (roads.Length == 1)
                {
                    var outline = city.JunctionEdges[group.Key];
                    var laneMouths = network.Incoming[group.Key].Select(id => network.Lanes[id].Points[^1])
                        .Concat(network.Outgoing[group.Key].Select(id => network.Lanes[id].Points[0])).ToArray();
                    for (int i = 0; i < outline.Length; i++)
                    {
                        var start = outline[i];
                        var finish = outline[(i + 1) % outline.Length];
                        if (mouths.Contains((start, finish)) || mouths.Contains((finish, start))) continue;
                        // A convex deck edge can bridge two nearby ramp mouths.
                        // Leave the traveled opening clear even when it has no exact mouth edge.
                        var span = finish - start;
                        if (laneMouths.Any(point =>
                        {
                            float t = Mathf.Clamp01(N3.Dot(point - start, span) / span.LengthSquared());
                            return N3.DistanceSquared(point, start + t * span) < 1.5f * 1.5f;
                        })) continue;
                        GuardrailSegment(Unity(start), Unity(finish));
                    }
                    continue;
                }
                if (roads.Length != 2) continue;
                var first = roads[0];
                var second = roads[1];
                bool firstEnds = first.To == group.Key, secondEnds = second.To == group.Key;
                int a = firstEnds ? first.Pavement.Length - 1 : 0;
                int b = secondEnds ? second.Pavement.Length - 1 : 0;
                var middle = Unity(network.Nodes[group.Key]);
                GuardrailSegment(Unity(first.Pavement[a]), middle);
                GuardrailSegment(middle, Unity(second.Pavement[b]));
                foreach (int side in new[] { -1, 1 })
                    GuardrailSegment(Unity(City.DeckPoint(first, a, side * (first.HalfPavement - .10f))),
                        Unity(City.DeckPoint(second, b, (firstEnds == secondEnds ? -side : side) *
                            (second.HalfPavement - .10f))));
            }
        }

        private void GuardrailSegment(Vector3 a, Vector3 b)
        {
            if (city.IsFreewayRevolution)
            {
                var center = Numeric((a + b) * .5f);
                roads.Nearby(center, Vector3.Distance(a, b) * .5f + 5, railCandidates);
                foreach (int id in railCandidates)
                {
                    var lane = roads.Lanes[id];
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 2));
                    for (int i = 0; i <= steps; i++)
                    {
                        var p = Numeric(Vector3.Lerp(a, b, (float)i / steps));
                        lane.Project(p, out var closest);
                        var delta = closest - p;
                        if (Mathf.Abs(delta.Y) < 2.5f && delta.X * delta.X + delta.Z * delta.Z < 2.55f * 2.55f)
                            return;
                    }
                }
            }
            var barrier = Box("Deck guardrail", (a + b) * .5f + Vector3.up * .48f,
                new Vector3(.32f, .73f, Vector3.Distance(a, b) + .12f), Concrete);
            barrier.transform.rotation = Quaternion.LookRotation(b - a);
        }

        private void Support(Vector3 deck, float width, RoadNetwork network)
        {
            float ground = city.GroundAt(deck.x, deck.z);
            float height = deck.y - ground;
            if (height < 2.6f) return;
            if (city.IsFreewayRevolution)
            {
                const float deckDepth = .85f;
                float columnHeight = height - deckDepth;
                var footing = new Vector3(deck.x, ground, deck.z);
                if (!ClearOfRoads(network, footing, width * .73f, columnHeight - .12f)) return;
                Box("Viaduct pier", footing + Vector3.up * (columnHeight * .5f),
                    new Vector3(width, columnHeight + .12f, width), Concrete);
                return;
            }
            if (!ClearOfRoads(network, new Vector3(deck.x, ground, deck.z), width * .73f, height - 3.25f))
                return;
            Box("Viaduct pier", new Vector3(deck.x, ground + height * .49f, deck.z),
                new Vector3(width, height + .2f, width), Concrete);
            Box("Pier cap", deck - Vector3.up * .65f, new Vector3(width * 2.3f, 1.25f, width * 1.6f), Concrete);
        }

        private void Pattern(Material material, int seed, float variation)
        {
            var texture = new Texture2D(16, 16, TextureFormat.RGBA32, true);
            var pixels = new Color[256];
            var random = new System.Random(seed);
            for (int i = 0; i < pixels.Length; i++)
            {
                float value = 1 - (float)random.NextDouble() * variation;
                pixels[i] = new Color(value, value, value, 1);
            }
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            textures.Add(texture);
            material.mainTexture = texture;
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
            var mesh = new Mesh { name = label };
            if (vertices.Length > ushort.MaxValue)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices;
            meshes.Add(mesh);
            mesh.uv = vertices.Select(p => new Vector2(p.x, p.z) * .4f).ToArray();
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
            foreach (var texture in textures) Object.Destroy(texture);
            Object.Destroy(signBlue);
            Object.Destroy(white);
            Object.Destroy(roof);
            if (creek != null) Object.Destroy(creek);
            foreach (var material in buildings) Object.Destroy(material);
            Object.Destroy(Road);
            Object.Destroy(Stripe);
            Object.Destroy(Grass);
            Object.Destroy(Paint);
            Object.Destroy(Dark);
            Object.Destroy(green);
            Object.Destroy(red);
        }

        private void AddFrontage(City.Street street, City city, RoadNetwork network)
        {
            var points = street.Pavement;
            if (street.Class == RoadClass.Circulating) return;
            bool arterial = generatedCity ? street.Class == RoadClass.Arterial : street.Speed >= 17;
            var random = new System.Random(unchecked((city.WorldSeed ?? 0) * 31 + street.From * 17 + street.To));
            int spacing = generatedCity ? Mathf.RoundToInt(8 / city.FrontageDensity) : 7;
            for (int i = 6; i < points.Length - 5; i += street.Elevated ? 15 : spacing)
            {
                var loc = Unity(points[i]);
                if (street.Elevated)
                {
                    Support(loc, street.Freeway ? 3.1f : 2.1f, network);
                    continue;
                }
                var side = Unity(City.Right(points, i));
                var forward = Unity(points[i + 1] - points[i]).normalized;
                float offset = street.HalfPavement + 3.5f;
                bool homeVerge = street.From == city.Home && i < 44;
                var verge = loc + side * offset * (homeVerge ? -1 : 1);
                verge.y = city.GroundAt(verge.x, verge.z);
                if ((arterial || i % 2 == 0) && ClearOfRoads(network, verge, 1, 6.3f))
                {
                    Box("Streetlight", verge + Vector3.up * 3, new Vector3(.13f, 6, .13f), Dark);
                    Vector3 inward = side * (homeVerge ? 1 : -1);
                    var light = Box("Streetlight head", verge + Vector3.up * 6 + inward * .68f,
                        new Vector3(.28f, .18f, 1.5f), white);
                    light.transform.rotation = Quaternion.LookRotation(inward);
                }
                var districtType = city.LandUse(loc.x, loc.z);
                if (city.IsFreewayRevolution && (districtType == City.District.Rural || districtType == City.District.Recreation))
                {
                    if (i % (spacing * 2) == 0)
                    {
                        var grove = loc + side * (street.HalfPavement + 14);
                        grove.y = city.GroundAt(grove.x, grove.z);
                        if (ClearOfRoads(network, grove, 4, 8) && ReserveFrontage(grove, 4)) Tree(grove, 6.5f);
                    }
                    continue;
                }
                bool employment = generatedCity ? districtType == City.District.Downtown
                    : loc.x > 1080 && loc.z > -650 && loc.z < 430;
                bool commercial = generatedCity ? districtType == City.District.Commercial ||
                    districtType == City.District.Industrial : arterial && Mathf.Abs(loc.x) < 650;
                if (generatedCity) AddStreetDetails(street, i, loc, side, forward, random, network);
                for (int direction = -1; direction <= 1; direction += 2)
                {
                    float setback = homeVerge && direction > 0 ? 7 : 0;
                    if (generatedCity) setback += random.Next(0, 6);
                    var place = loc + side * direction * (offset + (employment ? 14 : 9) + setback);
                    place.y = city.GroundAt(place.x, place.z);
                    if (!arterial && i % 3 == 0)
                    {
                        if (ClearOfRoads(network, place, 2.1f, 6) &&
                            (!generatedCity || ReserveFrontage(place, 2.1f))) Tree(place, 5.8f);
                        continue;
                    }
                    float height = employment ? 15 + i % 18 :
                        commercial ? 5 + (i + street.From) % 4 : 3.7f + (i + street.From) % 4 * .33f;
                    if (generatedCity) height *= .86f + (float)random.NextDouble() * .3f;
                    bool district = employment || commercial;
                    float radius = commercial ? 13 : district ? 10.5f : 9;
                    if (ClearOfRoads(network, place, radius, height + 2.2f) &&
                        (!generatedCity || ReserveFrontage(place, radius)))
                        Building(place, -side * direction, height, district,
                            buildings[(i + street.From) % buildings.Length], generatedCity && commercial);
                }
            }
            if (street.Elevated && !street.Freeway)
            {
                int setback = Mathf.Min(6, points.Length / 3);
                bool fromHighway = city.Controls[street.From] == Control.Merge;
                int entryIndex = fromHighway ? points.Length - 1 - setback : setback;
                int exitIndex = fromHighway ? setback : points.Length - 1 - setback;
                Vector3 entry = Unity(points[entryIndex]);
                Vector3 exit = Unity(points[exitIndex]);
                Vector3 forward = Unity(points[entryIndex + (fromHighway ? -1 : 1)] - points[entryIndex]).normalized;
                Vector3 exitForward = Unity(points[exitIndex + (fromHighway ? 1 : -1)] - points[exitIndex]).normalized;
                var side = Vector3.Cross(Vector3.up, forward);
                var exitSide = Vector3.Cross(Vector3.up, exitForward);
                if (!generatedCity || !fromHighway)
                    Sign(city.IsFreewayRevolution ? "FREEWAY ENTRANCE" : "I-5  ENTRANCE", entry + side * (street.HalfPavement + 3) + Vector3.up * 3.5f,
                    forward, signBlue, 3.7f, network);
                if (!generatedCity || fromHighway)
                    Sign("EXIT  /  CITY", exit + exitSide * (street.HalfPavement + 3) + Vector3.up * 3.5f,
                    exitForward, signBlue, 3.5f, network);
            }
        }

        private readonly Dictionary<(int x, int z), List<(Vector3 center, float radius)>> parcels = new();
        private bool ReserveFrontage(Vector3 center, float radius)
        {
            foreach (var site in city.DevelopmentReserves)
            {
                float dx = center.x - site.X, dz = center.z - site.Z;
                if (dx * dx + dz * dz < (radius + site.Radius) * (radius + site.Radius)) return false;
            }
            const float cell = 32;
            var key = (x: Mathf.FloorToInt(center.x / cell), z: Mathf.FloorToInt(center.z / cell));
            for (int x = key.x - 2; x <= key.x + 2; x++)
            for (int z = key.z - 2; z <= key.z + 2; z++)
            {
                if (!parcels.TryGetValue((x, z), out var nearby)) continue;
                foreach (var other in nearby)
                {
                    var difference = center - other.center;
                    difference.y = 0;
                    if (difference.sqrMagnitude < (radius + other.radius) * (radius + other.radius))
                        return false;
                }
            }
            if (!parcels.TryGetValue(key, out var bucket))
                parcels[key] = bucket = new List<(Vector3, float)>();
            bucket.Add((center, radius));
            return true;
        }

        private void AddStreetDetails(City.Street street, int station, Vector3 loc, Vector3 side,
            Vector3 heading, System.Random random, RoadNetwork network)
        {
            // Alternate curb features and leave open sidewalk space around each.
            int direction = (station + street.From) % 2 == 0 ? 1 : -1;
            var verge = loc + side * direction * (street.HalfPavement + 2.65f);
            verge.y = city.GroundAt(verge.x, verge.z);
            if (ClearOfRoads(network, verge, 1.3f, 7) && ReserveFrontage(verge, 1.3f))
            {
                switch (random.Next(6))
                {
                    case 0: Tree(verge, 4.6f); break;
                    case 1: Box("Utility pole", verge + Vector3.up * 3.5f, new Vector3(.21f, 7, .21f), Dark); break;
                    case 2: Box("Hydrant", verge + Vector3.up * .36f, new Vector3(.37f, .72f, .37f), red); break;
                    case 3: Box("Waste bin", verge + Vector3.up * .44f, new Vector3(.56f, .88f, .56f), Dark); break;
                    case 4: Box("Bollard", verge + Vector3.up * .43f, new Vector3(.28f, .86f, .28f), Concrete); break;
                    default:
                        var bench = Box("Bench", verge + Vector3.up * .35f, new Vector3(.55f, .64f, 1.8f), roof);
                        bench.transform.rotation = Quaternion.LookRotation(heading);
                        break;
                }
            }
            if (!street.HasParking || street.HasParkingChicane || station < 7 || station >= street.Pavement.Length - 8 ||
                random.Next(3) == 0) return;
            ParkedCar(street, station, direction * (street.HalfPavement - 1.12f),
                heading * direction, random.Next(buildings.Length));
        }

        private void ParkedCar(City.Street street, int station, float lateral, Vector3 heading, int paint)
        {
            var at = Unity(City.DeckPoint(street, station, lateral));
            at.y += City.RoadHeight;
            var rotation = Quaternion.LookRotation(heading);
            var car = Box("Parked car", at + Vector3.up * .58f, new Vector3(1.82f, .93f, 4.25f),
                buildings[paint]);
            car.transform.rotation = rotation;
            var top = Box("Parked car cabin", at + Vector3.up * 1.22f, new Vector3(1.52f, .41f, 2.25f), Dark);
            top.transform.rotation = rotation;
        }

        private void Building(Vector3 at, Vector3 heading, float height, bool block, Material paint,
            bool commercial)
        {
            var rotation = Quaternion.LookRotation(new Vector3(heading.x, 0, heading.z));
            var size = new Vector3(commercial ? 18 : block ? 11 : 8, height, commercial ? 17 : block ? 15 : 10);
            float foundation = generatedCity ? .75f : .02f * height;
            var building = Box(block ? "Commercial frontage" : "House",
                at + Vector3.up * (height - foundation) * .5f,
                size + Vector3.up * foundation, paint);
            building.transform.rotation = rotation;
            Vector3 front = rotation * Vector3.forward;
            Vector3 side = rotation * Vector3.right;
            for (float y = 2; y < height - .2f; y += block ? 3.15f : height)
            {
                var facade = Box("Window band", at + Vector3.up * y + front * (size.z * .5f + .06f),
                    new Vector3(size.x * .76f, block ? 1.1f : .88f, .10f), Dark);
                facade.transform.rotation = rotation;
                Object.Destroy(facade.GetComponent<Collider>());
            }
            if (generatedCity)
            {
                var frontEdge = at + front * (size.z * .5f);
                var driveway = frontEdge + front * (commercial ? 3.4f : 2) + side * (commercial ? 0 : 2.8f);
                float width = commercial ? 17 : 3.15f;
                float length = commercial ? 6.5f : 4;
                var apron = TerrainRectangle(driveway, front, side, width, length, .035f);
                Surface(commercial ? "Store parking apron" : "Driveway", apron,
                    new List<int> { 0, 2, 1, 1, 2, 3 }, commercial ? Road : Concrete, false);
                if (commercial)
                {
                    for (int stall = -2; stall <= 2; stall++)
                    {
                        var stripe = TerrainRectangle(driveway + side * stall * 2.65f, front, side,
                            .10f, 5.1f, .055f);
                        Surface("Parking stripe", stripe, new List<int> { 0, 2, 1, 1, 2, 3 }, white, false);
                    }
                }
                else if (!block)
                {
                    var garage = Box("Garage door", frontEdge + side * 2.65f + Vector3.up * 1.1f,
                        new Vector3(2.6f, 2.2f, .14f), Concrete);
                    garage.transform.rotation = rotation;
                    Object.Destroy(garage.GetComponent<Collider>());
                }
            }
            if (block)
            {
                var top = Box("Parapet", at + Vector3.up * (height + .20f),
                    new Vector3(size.x + .7f, .45f, size.z + .85f), Concrete);
                top.transform.rotation = rotation;
            }
            else
            {
                var porch = Box("Front porch", at + front * 5.4f + side * .9f + Vector3.up * .14f,
                    new Vector3(2.2f, .25f, 1.4f), Concrete);
                porch.transform.rotation = rotation;
                var door = Box("Front door", at + front * 5.03f + side * .9f + Vector3.up * 1.1f,
                    new Vector3(.96f, 2, .12f), roof);
                door.transform.rotation = rotation;
                Object.Destroy(door.GetComponent<Collider>());
                var origin = at + Vector3.up * (height - .10f);
                var vertices = new[] {
                    origin + rotation * new Vector3(-4.35f, 0, -5.45f),
                    origin + rotation * new Vector3(4.35f, 0, -5.45f),
                    origin + rotation * new Vector3(0, 1.8f, -5.45f),
                    origin + rotation * new Vector3(-4.35f, 0, 5.45f),
                    origin + rotation * new Vector3(4.35f, 0, 5.45f),
                    origin + rotation * new Vector3(0, 1.8f, 5.45f)
                };
                MakeMesh("Gable roof", vertices, new List<int> { 2, 1, 0, 3, 4, 5,
                    0, 3, 2, 3, 5, 2, 2, 5, 1, 5, 4, 1 }, roof, false);
            }
        }

        private Vector3[] TerrainRectangle(Vector3 center, Vector3 front, Vector3 side,
            float width, float length, float lift)
        {
            var corners = new Vector3[4];
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 corner = center + front * (i < 2 ? -length * .5f : length * .5f)
                    + side * (i % 2 == 0 ? -width * .5f : width * .5f);
                corner.y = city.GroundAt(corner.x, corner.z) + lift;
                corners[i] = corner;
            }
            return corners;
        }

        private void Sign(string label, Vector3 position, Vector3 forward, Material material, float width, RoadNetwork network)
        {
            var plate = Box(label, position, new Vector3(width, width < 1 ? .75f : 1.05f, .12f), material);
            plate.transform.rotation = Quaternion.LookRotation(forward);
            Object.Destroy(plate.GetComponent<Collider>());
            var lettering = new GameObject(label + " lettering");
            lettering.transform.SetParent(root, false);
            lettering.transform.SetPositionAndRotation(position - forward * .08f, plate.transform.rotation);
            var text = lettering.AddComponent<TextMesh>();
            text.text = label;
            text.alignment = TextAlignment.Center;
            text.anchor = TextAnchor.MiddleCenter;
            text.characterSize = Mathf.Min(.11f, width / Mathf.Max(5, label.Length) * .42f);
            text.fontSize = 32;
            text.color = Color.white;
            if (width > 1)
            {
                var across = Vector3.Cross(Vector3.up, forward) * width * .34f;
                bool supported = false;
                foreach (var support in new[] { position - across, position + across })
                    supported |= PlaceSignPost(network, support, position);
                if (!supported)
                {
                    for (int i = 0; i < 24 && !supported; i++)
                    {
                        var shift = Quaternion.Euler(0, 45 * i, 0) * Vector3.forward * (6 + 4 * (i / 8));
                        supported = PlaceSignPost(network, position + shift, position);
                    }
                }

            }
        }

        private bool PlaceSignPost(RoadNetwork network, Vector3 support, Vector3 sign)
        {
            float ground = city.GroundAt(support.x, support.z);
            float height = support.y - ground;
            var basePoint = new Vector3(support.x, ground, support.z);
            if (height < .4f || !ClearOfRoads(network, basePoint, .2f, height)) return false;
            var post = Box("Wayfinding sign post", basePoint + Vector3.up * height * .49f,
                new Vector3(.11f, height, .11f), Dark);
            Object.Destroy(post.GetComponent<Collider>());
            var span = sign - support;
            if (span.sqrMagnitude > 2.5f)
            {
                var arm = Box("Wayfinding cantilever", support + span * .5f,
                    new Vector3(.12f, .12f, span.magnitude), Dark);
                arm.transform.rotation = Quaternion.LookRotation(span);
                Object.Destroy(arm.GetComponent<Collider>());
            }
            return true;
        }

        private void PopulateBlockInteriors(City city, RoadNetwork network)
        {
            var random = new System.Random(unchecked(city.WorldSeed.Value * 43 + 1729));
            int count = 0;
            int budget = Mathf.RoundToInt(740 * city.FrontageDensity);
            // A shuffled lattice spreads infill across the map even when the object
            // budget is reached. Existing frontage and reserved sites own their space.
            var sites = new List<Vector2>();
            int extent = city.IsFreewayRevolution ? 2780 : 1660;
            for (int z = -extent; z <= extent; z += 77)
            for (int x = -extent; x <= extent; x += 77)
                sites.Add(new Vector2(x + random.Next(-20, 21), z + random.Next(-20, 21)));
            for (int i = sites.Count - 1; i > 0; i--)
            {
                int other = random.Next(i + 1);
                (sites[i], sites[other]) = (sites[other], sites[i]);
            }
            foreach (var site in sites)
            {
                if (count >= budget) break;
                float ground = city.GroundAt(site.x, site.y);
                var at = new Vector3(site.x, ground, site.y);
                var district = city.LandUse(site.x, site.y);
                if (district == City.District.Rural || district == City.District.Recreation)
                {
                    if (district == City.District.Recreation && random.Next(4) == 0 &&
                        ClearOfRoads(network, at, 5, 12) && ReserveFrontage(at, 5)) Tree(at, random.Next(6, 12));
                    continue;
                }
                if (city.IsFreewayRevolution &&
                    (Mathf.Abs(city.GroundAt(site.x + 8, site.y) - city.GroundAt(site.x - 8, site.y)) > 1.6f ||
                     Mathf.Abs(city.GroundAt(site.x, site.y + 8) - city.GroundAt(site.x, site.y - 8)) > 1.6f)) continue;
                bool residential = district == City.District.Residential;
                bool downtown = district == City.District.Downtown;
                if (district == City.District.Industrial && random.Next(4) == 0 ||
                    residential && random.Next(7) == 0)
                {
                    if (!ClearOfRoads(network, at, 4, 8) || !ReserveFrontage(at, 4)) continue;
                    Tree(at, random.Next(5, 8));
                    count++;
                    continue;
                }
                float width = residential ? random.Next(9, 15) : random.Next(19, 35);
                float length = residential ? random.Next(11, 17) : random.Next(22, 42);
                float height = downtown ? random.Next(14, 32) : residential ? random.Next(4, 7) : random.Next(6, 11);
                float radius = .5f * Mathf.Sqrt(width * width + length * length) + 4;
                if (!ClearOfRoads(network, at, radius + 2, height + 2) || !ReserveFrontage(at, radius)) continue;

                var paint = buildings[random.Next(buildings.Length)];
                float baseDepth = residential ? .9f : 1.5f;
                var mass = Box(residential ? "Neighborhood infill" : "Block infill",
                    at + Vector3.up * ((height - baseDepth) * .5f),
                    new Vector3(width, height + baseDepth, length), paint);
                if (residential)
                {
                    var vertices = new[] {
                        at + new Vector3(-width / 2, height, -length / 2),
                        at + new Vector3(width / 2, height, -length / 2),
                        at + new Vector3(0, height + 1.65f, -length / 2),
                        at + new Vector3(-width / 2, height, length / 2),
                        at + new Vector3(width / 2, height, length / 2),
                        at + new Vector3(0, height + 1.65f, length / 2)
                    };
                    Surface("Neighborhood roofs", vertices,
                        new List<int> { 2, 1, 0, 3, 4, 5, 0, 3, 2, 3, 5, 2, 2, 5, 1, 5, 4, 1 }, roof, false);
                }
                else
                {
                    Box("Block roof", at + Vector3.up * (height + .17f),
                        new Vector3(width + .35f, .34f, length + .35f), Concrete);
                    if (downtown)
                    {
                        var facade = Box("Office glazing",
                            at + new Vector3(0, height * .54f, -length * .5f - .05f),
                            new Vector3(width * .71f, height * .72f, .12f), Dark);
                        Object.Destroy(facade.GetComponent<Collider>());
                    }
                }
                mass.isStatic = true;
                count++;
            }
        }

        private void Populate(City city, RoadNetwork network)
        {
            var random = new System.Random(197);
            var nearby = new HashSet<int>();
            for (int i = 0; i < 780; i++)
            {
                float x = random.Next(-1850, 1850), z = random.Next(-1650, 1530);
                var location = new N3(x, city.GroundAt(x, z), z);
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
                    if (i % 2 == 0 && ClearOfRoads(network, Unity(location), 2.6f, 8))
                        Tree(Unity(location), random.Next(4, 8));
                    continue;
                }
                bool office = x > 950 && z > -570 && z < 500;
                float height = office ? random.Next(12, 32) : random.Next(4, 9);
                if (!ClearOfRoads(network, Unity(location), 11, height + 1)) continue;
                var house = Box(office ? "Office module" : "Low rise", Unity(location) +
                    Vector3.up * (height * .5f), new Vector3(random.Next(8, 16), height, random.Next(8, 14)),
                    buildings[random.Next(buildings.Length)]);
                house.isStatic = true;
            }
        }

        private bool ClearOfRoads(RoadNetwork graph, Vector3 ground, float radius, float height)
        {
            var center = Numeric(ground);
            graph.Nearby(center, radius + 22, frontageCandidates);
            foreach (int id in frontageCandidates)
            {
                var lane = graph.Lanes[id];
                lane.Project(center, out var closest);
                // Include deck depth and a vehicle envelope above a road.
                if (closest.Y - .8f > center.Y + height || closest.Y + 2.1f < center.Y) continue;
                float dx = closest.X - center.X, dz = closest.Z - center.Z;
                float clearance = radius + lane.Width * .5f + 1.4f;
                if (dx * dx + dz * dz < clearance * clearance) return false;
            }
            for (int i = 0; i < graph.Nodes.Length; i++)
            {
                var junction = graph.Nodes[i];
                float dx = junction.X - center.X, dz = junction.Z - center.Z;
                if (dx * dx + dz * dz > (radius + 100) * (radius + 100)) continue;
                var outline = junctionOutlines[i];
                if (outline.Length < 3) continue;
                float bottom = junction.Y, top = junction.Y;
                foreach (var edge in outline)
                {
                    bottom = Mathf.Min(bottom, edge.Y);
                    top = Mathf.Max(top, edge.Y);
                }
                if (bottom - .7f > center.Y + height || top + 2.1f < center.Y) continue;
                bool inside = true;
                for (int j = 0; j < outline.Length; j++)
                {
                    var a = outline[j]; var b = outline[(j + 1) % outline.Length];
                    var pa = new Vector2(center.X - a.X, center.Z - a.Z);
                    var span = new Vector2(b.X - a.X, b.Z - a.Z);
                    if (span.sqrMagnitude < .001f) continue;
                    if (span.x * pa.y - span.y * pa.x > 0) inside = false;
                    float t = Mathf.Clamp01(Vector2.Dot(pa, span) / span.sqrMagnitude);
                    if ((pa - span * t).sqrMagnitude < (radius + .9f) * (radius + .9f)) return false;
                }
                if (inside) return false;
            }
            return true;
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
            if (buildingCity) sceneryBoxes.Add(box);
            return box;
        }

        public Vector3 ProvingGround()
        {
            var position = new Vector3(-1690, city.GroundAt(-1690, -1940) + 1, -1940);
            Box("Handling pad", position, new Vector3(130, 1.2f, 100), Road);
            for (int i = 0; i < 8; i++)
                Box("Slalom block", position + new Vector3(-45 + i * 11, 1, (i % 2) * 3), new Vector3(1, 1, 1), Stripe);
            Box("Low curb", position + new Vector3(48, .64f, 15), new Vector3(9, .14f, 35), Concrete);
            return position + new Vector3(-50, 1.25f, -25);
        }
    }
}


