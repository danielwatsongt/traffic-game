using System.Linq;

using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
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
        private readonly List<Vector3> vergeVertices = new();
        private readonly List<int> vergeTriangles = new();
        private readonly Dictionary<(City.Street street, int side), List<(Vector3 position, float width)>> driveways = new();
        private City city;
        private RoadNetwork roads;
        private readonly HashSet<int> railCandidates = new();
        private readonly Dictionary<(int X, int Z), List<N3>> connectorRailClearance = new();
        private const float RailClearance = 2.55f;
        private const int RailCellSize = 12;
        private readonly HashSet<int> elevatedSurfaceJunctions = new();
        private bool generatedCity;
        private bool buildingCity;
        private readonly List<GameObject> sceneryBoxes = new();
        private readonly Dictionary<(int x, int z, Material material), (List<Vector3> vertices, List<int> indices)>
            surfaceBatches = new();
        public int ObjectCount => root.childCount;
        public float GroundAt(float x, float z) => EarthHeight(x, z);
        public readonly Material Road, Stripe, Grass, Paint, Dark, Concrete;
        private readonly Material[] buildings;
        private readonly Material green, amber, red, signBlue, white, roof;
        private Material creek;
        private readonly Dictionary<char, CharacterInfo> signGlyphs = new();
        private Material signInk;
        private Transform provingGround;
        private Vector3 provingSpawn;
        private const int SignFontSize = 48;
        private readonly List<(Lane lane, Renderer light, Renderer arrow)> signs = new();
        private SignalAspect[] currentSignals;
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
            amber = Tint(template, new Color(1f, .68f, .025f));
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

        public IEnumerable<string> Build(City city, RoadNetwork network)
        {
            this.city = city;
            roads = network;
            generatedCity = city.WorldSeed.HasValue;
            buildingCity = generatedCity;
            junctionOutlines = (N3[][])city.JunctionEdges.Clone();
            if (city.IsFreewayRevolution)
            {
                foreach (var street in city.Streets.Where(street => street.Structure))
                {
                    AddElevatedJunction(street.From);
                    AddElevatedJunction(street.To);
                }
                IndexConnectorRailClearance(network);
            }

            void AddElevatedJunction(int node)
            {
                var point = network.Nodes[node];
                if (network.Controls[node] != Control.Merge && point.Y - city.GroundAt(point.X, point.Z) >= City.GuardrailDrop)
                    elevatedSurfaceJunctions.Add(node);
            }
            if (city.IsBreakwater)
            {
                juniperSlip = city.Streets.Single(s => s.Name == "Juniper south slip");
                ranchSlip = city.Streets.Single(s => s.Name == "Ranch slip");
                IndexLaneSegments();
                IndexParkingGrades();
            }
            foreach (string stage in Ground()) yield return stage;
            CrossingFrontage();
            BuildWorkplace();
            var stageTimer = System.Diagnostics.Stopwatch.StartNew();
            if (city.IsBreakwater)
            {
                BuildBreakwaterWater();
                BuildBreakwaterParking();
                BuildBreakwaterLandmarks();
                BuildBeach();
                CivicSites();
            }
            else if (city.IsFreewayRevolution)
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
            int built = 0;
            var batchTimer = System.Diagnostics.Stopwatch.StartNew();
            foreach (var street in city.Streets)
            {
                if (++built == 1 || batchTimer.ElapsedMilliseconds >= 45)
                {
                    yield return $"Building roads and frontage ({built}/{city.Streets.Count})";
                    batchTimer.Restart();
                }
                var deck = street.Pavement;
                float half = street.HalfPavement;
                foreach (int i in new[] { 0, deck.Length - 1 })
                {
                    mouths.Add((City.DeckPoint(street, i, -half), City.DeckPoint(street, i, half)));
                }
                if (street == network.Drawbridge?.Street)
                {
                    BuildDrawbridge(network.Drawbridge);
                    continue;
                }
                Strip(deck, -half, half, City.RoadHeight, Road, true,
                    grade: street.CrossGrade, bridge: street.Elevated && street != juniperSlip, leftInset: StackShoulder(street),
                    solidShell: city.StreetWorks?[street] is StreetTreatment.CreekBridge or
                        StreetTreatment.Narrows or StreetTreatment.CreeksideCut or StreetTreatment.RidgeLedge or
                        StreetTreatment.RidgeCut || RailOverpass(street));
                if (!street.OneWay && !street.HasParkingChicane && !street.Shared)
                {
                    Strip(deck, -.21f, -.08f, City.RoadHeight + .018f, Stripe, false, grade: street.CrossGrade);
                    Strip(deck, .08f, .21f, City.RoadHeight + .018f, Stripe, false, grade: street.CrossGrade);
                    if (street.Class == RoadClass.Freeway) Guardrail(street, 0);
                }
                if (city.TunnelRange(street, out int first, out int last)) Tunnel(street, first, last);
                else AddFrontage(street, city, network);
                BuildStreetWorks(street);
                for (int direction = -1; direction <= 1; direction += 2)
                {
                    float edge = direction * (half - (street.HasParking ? 2.5f : .35f));
                    if (!street.Shared)
                    {
                        if (city.IsFreewayRevolution && IsFreeFlow(street))
                            RegionalEdgeLine(street, edge, network);
                        else
                            Strip(deck, edge - .075f, edge + .075f, City.RoadHeight + .019f, white, false, grade: street.CrossGrade);
                    }
                    if (street == juniperSlip) SurfaceVerge(street, direction, half);
                    else if (street.Elevated || city.IsFreewayRevolution &&
                        (street.Freeway || street.Class == RoadClass.Ramp))
                        Guardrail(street, direction * (half - .10f));
                    else if (city.IsBreakwater && street.Class == RoadClass.Circulating)
                    {
                        if (direction > 0) SurfaceVerge(street, direction, half);
                    }
                    else if (street.Class != RoadClass.Circulating)
                    {
                        // Split Crown has a 60 cm median, shared by two one-way decks.
                        // A full left sidewalk and sloping verge would cover the
                        // opposite carriageway, especially at the two lane additions.
                        if (city.IsBreakwater && street.OneWay && street.Name == "Crown" && direction < 0)
                        {
                            Strip(deck, -half - .30f, -half, City.RoadHeight + .015f, Concrete, true,
                                grade: street.CrossGrade);
                            foreach (int i in new[] { 0, deck.Length - 1 })
                            {
                                var mouth = Unity(City.DeckPoint(street, i, -half)) + Vector3.up * City.RoadHeight;
                                vergeEnds[mouth] = (mouth, mouth, mouth);
                            }
                        }
                        else if (!street.Shared) Sidewalk(street, direction, half);
                        else if (city.IsFreewayRevolution) SurfaceVerge(street, direction, half);
                    }
                    for (int line = 1; line < street.Lanes; line++)
                    {
                        float offset = street.OneWay ? street.Width * (line - street.Lanes * .5f) :
                            direction * line * street.Width;
                        if (street.OneWay && direction < 0) continue;
                        Strip(deck, offset - .07f, offset + .07f, City.RoadHeight + .019f, white, false, true, street.CrossGrade);
                    }
                }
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
            Debug.Log($"COMMUTE road and frontage build {stageTimer.ElapsedMilliseconds} ms");
            yield return "Joining roads and baking collision";
            stageTimer.Restart();
            if (city.IsFreewayRevolution)
            {
                if (city.IsBreakwater) SquareStreetCorners(network);
                ExtendJunctionRailEdges(network);
                ExtendSidewalkBends(network);
            }
            for (int node = 0; node < network.Nodes.Length; node++)
                if (node == juniperSlip?.To) RampMerge(juniperSlip, false);
                else if (node == ranchSlip?.To) RampMerge(ranchSlip, true);
                else Junction(Unity(network.Nodes[node]), junctionOutlines[node],
                    network.Controls[node] == Control.Merge || elevatedSurfaceJunctions.Contains(node),
                    network, city.IsFreewayRevolution && node == city.Home);
            if (city.IsFreewayRevolution)
            {
                JoinRegionalBarriers(network);
                RegionalConnectorMarkings(network);
                if (city.IsBreakwater) BreakwaterSigns();
                else RegionalSigns(network);
            }
            else if (generatedCity) JoinFreewayBarriers(city, network);
            if (city.IsBreakwater) FinishBarrierMeshes();
            MakeSurfaceCollider("Welded asphalt collision", pavementVertices, pavementTriangles, 9);
            if (generatedCity)
                MakeSurfaceCollider("Welded sidewalk collision", sidewalkVertices, sidewalkTriangles, PlayerCar.SidewalkLayer);
            if (vergeTriangles.Count > 0)
                MakeSurfaceCollider("Graded roadside collision", vergeVertices, vergeTriangles, 8);
            if (city.IsFreewayRevolution)
            {
                Physics.SyncTransforms();
                BuildFarms();
            }
            Debug.Log($"COMMUTE junction and collider build {stageTimer.ElapsedMilliseconds} ms");
            yield return "Placing traffic signs and scenery";
            stageTimer.Restart();
            foreach (var lane in network.Lanes)
            {
                var control = network.Controls[lane.To];
                bool stop = network.RequiresStop(lane);
                bool yield = control == Control.Roundabout && !network.ApproachHasPriority(lane);
                if (city.IsBreakwater) BreakwaterApproach(lane, stop, yield);
                if (!stop && !yield && control != Control.Signal) continue;
                Vector3 end = Unity(lane.At(lane.Length - (city.IsFreewayRevolution ? Traffic.RegionalStopSetback : 1.9f), out var tangent));
                var forward = Unity(tangent);
                var lateral = Vector3.Cross(Vector3.up, forward).normalized;
                var line = new[] { Numeric(end - forward * .23f), Numeric(end + forward * .23f) };
                Strip(line, -lane.Width * .49f, lane.Width * .49f, City.RoadHeight + .023f, white, false);
                if (city.IsBreakwater && control == Control.Signal)
                {
                    BreakwaterSignal(lane, end, forward, lateral);
                    continue;
                }
                bool rampTurnLane = network.IsRampTurnLane(lane);
                if (lane.LeftPocket || rampTurnLane)
                {
                    bool right = rampTurnLane && lane.Side != 0;
                    var turnSide = right ? lateral : -lateral;
                    var arrow = end - forward * 9 + Vector3.up * City.RoadHeight;
                    var stem = new[] { Numeric(arrow - forward * 2.4f), Numeric(arrow), Numeric(arrow + turnSide * .72f) };
                    Strip(stem, -.10f, .10f, .025f, white, false);
                    var tip = arrow + turnSide * .98f + Vector3.up * .025f;
                    Surface("Turn marking", new[] { tip, tip - turnSide * .62f + forward * .33f,
                        tip - turnSide * .62f - forward * .33f }, right ? new List<int> { 0, 2, 1 } :
                            new List<int> { 0, 1, 2 }, white, false);
                    if (right)
                    {
                        var straight = new[] { Numeric(arrow), Numeric(arrow + forward * .72f) };
                        Strip(straight, -.10f, .10f, .025f, white, false);
                        var front = arrow + forward * .98f + Vector3.up * .025f;
                        Surface("Straight marking", new[] { front, front - forward * .62f - lateral * .33f,
                            front - forward * .62f + lateral * .33f }, new List<int> { 0, 2, 1 }, white, false);
                    }
                }
                var parallel = network.Incoming[lane.To].Count(id => network.Lanes[id].Road == lane.Road);
                if (lane.Side != parallel - 1) continue;
                Vector3 side = end + lateral * (lane.Width * .5f + 2) - forward * 3;
                float height = control == Control.Signal ? 4.7f : 2.3f;
                if (city.IsBreakwater)
                {
                    for (int probe = 0; probe < 10 &&
                        (!ClearOfRoads(network, side, .24f, height) || BreakwaterParkingReserved(side, .5f)); probe++)
                        side += lateral * .65f;
                }
                Box("Control post", side + Vector3.up * height * .5f,
                    new Vector3(.14f, height, .14f), Dark);
                if (stop || yield)
                {
                    Sign(stop ? "STOP" : "YIELD", side + Vector3.up * height, forward, red, .85f, network);
                    continue;
                }
                var head = Box("Signal housing", side + Vector3.up * height,
                    new Vector3(city.IsFreewayRevolution ? .72f : .40f, 1.05f, .37f), Dark);
                head.transform.rotation = Quaternion.LookRotation(forward);
                var face = side + Vector3.up * height - forward * .22f;
                var lamp = Box("Signal aspect", face + Vector3.up * (city.IsFreewayRevolution ? .22f : 0),
                    new Vector3(.29f, .29f, .095f), red);
                lamp.transform.rotation = head.transform.rotation;
                Renderer arrowLamp = null;
                if (city.IsFreewayRevolution)
                {
                    var center = face - Vector3.up * .22f;
                    Vector3 Point(float x, float y) => center + lateral * x + Vector3.up * y;
                    var shape = new[] { Point(-.29f, 0), Point(-.04f, .22f), Point(-.04f, .075f),
                        Point(.29f, .075f), Point(.29f, -.075f), Point(-.04f, -.075f), Point(-.04f, -.22f) };
                    arrowLamp = MakeMesh("Protected left arrow", shape,
                        new List<int> { 0, 1, 6, 2, 3, 4, 2, 4, 5 }, green, false).GetComponent<Renderer>();
                    arrowLamp.enabled = false;
                }
                signs.Add((lane, lamp.GetComponent<Renderer>(), arrowLamp));
            }
            if (generatedCity) PopulateBlockInteriors(city, network);
            buildingCity = false;
            yield return "Preparing city rendering";
            BatchScenery();
            foreach (var (key, batch) in surfaceBatches)
                MakeMesh("Street surfaces", batch.vertices.ToArray(), batch.indices, key.material, false);
            surfaceBatches.Clear();
            laneSegments.Clear();
            pavementVertices.Clear();
            pavementTriangles.Clear();
            sidewalkVertices.Clear();
            sidewalkTriangles.Clear();
            vergeVertices.Clear();
            vergeTriangles.Clear();
            driveways.Clear();
            currentSignals = new SignalAspect[signs.Count];
            if (!generatedCity) Populate(city, network);
            if (System.Environment.GetCommandLineArgs().Contains("-commute-street-audit"))
            {
                if (city.IsBreakwater) AuditBreakwater();
                else if (city.StreetWorks != null) AuditStreetWorks();
            }
            Debug.Log($"COMMUTE scenery and rendering build {stageTimer.ElapsedMilliseconds} ms");
        }

        public void UpdateSignals(Traffic model)
        {
            if (city.IsBreakwater) UpdateBreakwaterSignals(model);
            UpdateDrawbridge(model);
            if (fountainJets != null) fountainJets.mainTextureOffset = Vector2.down * (model.Tick * Traffic.Dt % 1);
            for (int i = 0; i < signs.Count; i++)
            {
                var (lane, light, arrow) = signs[i];
                var aspect = model.SignalFor(lane);
                if (currentSignals[i] == aspect) continue;
                currentSignals[i] = aspect;
                light.sharedMaterial = aspect == SignalAspect.Green ? green :
                    aspect == SignalAspect.Amber ? amber : red;
                if (arrow != null) arrow.enabled = aspect == SignalAspect.LeftArrow;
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

        private IEnumerable<string> Ground()
        {
            const int cells = 48;
            const float spacing = TerrainStep;
            int radius = city.IsBreakwater ? 11 : city.Terrain == null ? 4 : 6;
            int radiusZ = city.IsBreakwater ? 9 : radius;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            int tiles = 0;
            for (int tileX = -radius; tileX < radius; tileX++)
            for (int tileZ = -radiusZ; tileZ < radiusZ; tileZ++)
            {
                if (tiles++ % 4 == 0) yield return $"Building terrain ({tiles}/{4 * radius * radiusZ})";
                int stride = !city.IsBreakwater && city.IsFreewayRevolution &&
                    (tileX == -radius || tileX == radius - 1 || tileZ == -radius || tileZ == radius - 1) ? 2 : 1;
                int resolution = cells / stride;
                var vertices = new Vector3[(resolution + 1) * (resolution + 1)];
                var indices = new List<int>(resolution * resolution * 6);
                for (int z = 0; z <= resolution; z++)
                for (int x = 0; x <= resolution; x++)
                {
                    float px = (tileX * cells + x * stride) * spacing, pz = (tileZ * cells + z * stride) * spacing;
                    int i = z * (resolution + 1) + x;
                    float height = EarthHeight(px, pz);
                    if (city.IsBreakwater && parkingGrades.TryGetValue((tileX * cells + x, tileZ * cells + z), out var pad))
                        height = Mathf.Lerp(height, pad.height, pad.weight);
                    if (city.IsBreakwater && cutCeilings.TryGetValue((tileX * cells + x, tileZ * cells + z), out float ceiling))
                        height = Mathf.Min(height, ceiling);
                    if (stride == 1 && !city.IsBreakwater && city.IsFreewayRevolution)
                    {
                        if (x % 2 != 0 && ((tileZ == -radius + 1 && z == 0) || (tileZ == radius - 2 && z == resolution)))
                            height = (EarthHeight(px - spacing, pz) + EarthHeight(px + spacing, pz)) * .5f;
                        if (z % 2 != 0 && ((tileX == -radius + 1 && x == 0) || (tileX == radius - 2 && x == resolution)))
                            height = (EarthHeight(px, pz - spacing) + EarthHeight(px, pz + spacing)) * .5f;
                    }
                    vertices[i] = new Vector3(px, height - .035f, pz);
                }
                vertices = TerrainCells(vertices, indices, resolution, spacing * stride);
                if (city.IsBreakwater && tileX <= -8 && tileZ is >= -8 and <= -3)
                    BeachTile(vertices, indices);
                else MakeMesh("Terrain", vertices, indices, Grass, true).layer = 8;
            }
            Physics.SyncTransforms();
            cutCeilings.Clear();
            parkingGrades.Clear();
            Debug.Log($"COMMUTE terrain build {timer.ElapsedMilliseconds} ms");
        }

        // Existing interchange decks overlap at ramp noses. Fit new solid
        // undersides only to the treated spans and the two overpasses above freight.
        private bool RailOverpass(City.Street street)
        {
            if (city.IsBreakwater || city.Rail == null || !street.Elevated) return false;
            foreach (var point in street.Pavement)
            {
                if (point.Z < -310 || point.Z > 80 || Mathf.Abs(point.X) > 100) continue;
                var track = city.Rail.Point(false, city.Rail.DistanceAtZ(false, point.Z));
                if (Mathf.Abs(point.X - track.X) < 5 && point.Y > track.Y + 6) return true;
            }
            return false;
        }

        private const string SouthwestArrival = "Stack B south to A southwest";

        // The descending ramp runs alongside A's outer lane before their grades
        // match. Taper just its spare inside shoulder, then restore it on the
        // common landing. Distances are measured back from the baked ramp mouth.
        private static float[] StackShoulder(City.Street street)
        {
            if (street.Name != SouthwestArrival) return null;
            var deck = street.Pavement;
            var inset = new float[deck.Length];
            float remaining = 0;
            for (int i = deck.Length - 2; i >= 0; i--)
            {
                remaining += N3.Distance(deck[i], deck[i + 1]);
                if (remaining >= 205) break;
                float blend = Mathf.Min((remaining - 45) / 52, (205 - remaining) / 60);
                inset[i] = Mathf.SmoothStep(0, street.Shoulder - .18f, blend);
            }
            return inset;
        }

        private void Strip(N3[] points, float left, float right, float height,
            Material material, bool collision, bool dashed = false, float[] grade = null, bool bridge = false,
            bool solidShell = false, float[] leftInset = null)
        {
            var vertices = new Vector3[points.Length * 2];
            var indices = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 point = Unity(points[i]) + Vector3.up * height;
                Vector3 lateral = Unity(City.Right(points, i));
                float tilt = grade == null ? 0 : grade[i];
                float inner = left + (leftInset == null ? 0 : leftInset[i]);
                vertices[i * 2] = point + lateral * inner + Vector3.up * (tilt * inner);
                vertices[i * 2 + 1] = point + lateral * right + Vector3.up * (tilt * right);
                if (i + 1 < points.Length && (!dashed || (i > 1 && i < points.Length - 3 && i % 3 != 2)))
                    Quad(indices, i * 2 + 1, i * 2, i * 2 + 3, i * 2 + 2);
            }
            Surface("Road strip", vertices, indices, material, collision);
            if (bridge)
                DeckShell(vertices, indices, Enumerable.Range(0, points.Length).Select(i => 2 * i)
                    .Concat(Enumerable.Range(0, points.Length).Reverse().Select(i => 2 * i + 1)).ToArray(), solidShell);
        }

        private void Junction(Vector3 center, N3[] edges, bool elevated, RoadNetwork network, bool turningHead = false)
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
                var next = edges[(i + 1) % edges.Length];
                if (IsRoadMouth(edges[i], next) || islandChords.Contains((edges[i], next)) ||
                    islandChords.Contains((next, edges[i]))) continue;
                var outward = Vector3.Cross(Vector3.up, (a - b).normalized);
                if (Vector3.Dot(outward, (a + b) * .5f - center) < 0) outward = -outward;
                if (city.IsFreewayRevolution && (turningHead || vergeEnds.ContainsKey(a) || vergeEnds.ContainsKey(b)))
                {
                    JoinCorner(center, a, b, outward, turningHead);
                    continue;
                }
                var sidewalk = new[] { a, b, a + outward * 1.65f, b + outward * 1.65f };
                var corner = new List<int>();
                Quad(corner, 1, 0, 3, 2);
                Surface("Flush corner sidewalk", sidewalk, corner, Concrete, true, sidewalk: true);
                if (city.IsFreewayRevolution && (turningHead || Mathf.Abs(center.y - TerrainSurface(center)) < 2))
                    VergeSegment(sidewalk[2], sidewalk[3], outward);
            }
            if (turningHead) HomeFrontage(center, edges);
        }

        private void DeckShell(Vector3[] top, List<int> triangles, int[] perimeter, bool solid = false)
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
            if (solid)
                MakeSurfaceCollider("Bridge fascia and soffit", new List<Vector3>(vertices), faces, 0);
        }

        private readonly HashSet<(N3, N3)> mouths = new();
        private readonly HashSet<int> frontageCandidates = new();
        private N3[][] junctionOutlines;

        private void Surface(string label, Vector3[] vertices, List<int> indices, Material material, bool collision, bool sidewalk = false, bool verge = false)
        {
            if (vertices.Length == 0 || indices.Count == 0) return;
            if (verge && city.IsBreakwater)
            {
                // A corner shared by two different grades can fold the grass
                // surface over a neighboring lane. Seat the turf under asphalt.
                // An embankment suspended over a freeway would form a curtain
                // across the deck. Keep such approach spans open below instead.
                for (int j = indices.Count - 3; j >= 0; j -= 3)
                {
                    var a = vertices[indices[j]];
                    var b = vertices[indices[j + 1]];
                    var c = vertices[indices[j + 2]];
                    if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < 1.5f) continue;
                    if (AboveFreeway(a) || AboveFreeway(b) || AboveFreeway(c) || AboveFreeway((a + b + c) / 3))
                        indices.RemoveRange(j, 3);
                }
                if (indices.Count == 0) return;
                for (int i = 0; i < vertices.Length; i++)
                    if (TouchesSegment(Numeric(vertices[i]), Check.Rail))
                        vertices[i].y -= .25f;
            }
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
            var collisionVertices = verge ? vergeVertices : sidewalk && generatedCity ? sidewalkVertices : pavementVertices;
            var collisionTriangles = verge ? vergeTriangles : sidewalk && generatedCity ? sidewalkTriangles : pavementTriangles;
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
            bool urban = city.StreetWorks?[street] == StreetTreatment.Downtown;
            var offset = urban ? new[] { half, half + .32f, half + 1.35f, half + 1.75f } :
                new[] { half, half + .40f, half + 1.9f, half + 2.45f };
            bool bays = HasBay(street);
            var inset = bays ? new Vector3[points.Length * 2] : null;
            var bayFaces = bays ? new List<int>() : null;
            driveways.TryGetValue((street, direction), out var entrances);
            var vertices = new Vector3[points.Length * offset.Length];
            var indices = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                float taper = Mathf.Clamp01(Mathf.Min(i, points.Length - 1 - i) / 2f);
                if (city.Rail != null && city.Rail.Intersects(points[i], 4)) taper = 0;
                if (city.IsFreewayRevolution && entrances != null)
                {
                    var center = Unity(points[i]);
                    foreach (var entry in entrances)
                    {
                        float distance = Vector3.Distance(center, entry.position);
                        taper = Mathf.Min(taper, Mathf.Clamp01((distance - entry.width * .5f) / 2.2f));
                    }
                }
                var verge = City.DeckPoint(street, i, direction * offset[^1]);
                float apron = bays ? BayWidth(street, i) : 0;
                if (bays)
                {
                    inset[2 * i] = Unity(City.DeckPoint(street, i, direction * half)) + Vector3.up * City.RoadHeight;
                    inset[2 * i + 1] = Unity(City.DeckPoint(street, i, direction * (half + apron))) + Vector3.up * City.RoadHeight;
                    if (i + 1 < points.Length)
                    {
                        int n = i * 2;
                        if (direction > 0) Quad(bayFaces, n + 1, n, n + 3, n + 2);
                        else Quad(bayFaces, n, n + 1, n + 2, n + 3);
                    }
                }
                float ground = city.GroundAt(verge.X, verge.Z);
                if (city.IsFreewayRevolution) ground = Mathf.Clamp(ground, verge.Y - .4f, verge.Y + .2f);
                for (int j = 0; j < offset.Length; j++)
                {
                    var q = Unity(City.DeckPoint(street, i, direction * (offset[j] + apron)));
                    q.y += City.RoadHeight;
                    if (city.IsFreewayRevolution)
                        q.y += j > 0 ? taper * .12f : 0;
                    else if (j == offset.Length - 1) q.y = ground - .045f;
                    else if (j > 0) q.y += taper * .075f;
                    vertices[i * offset.Length + j] = q;
                    if (i + 1 == points.Length || j + 1 == offset.Length) continue;
                    int a = i * offset.Length + j, b = a + 1, c = a + offset.Length, d = c + 1;
                    if (direction > 0) Quad(indices, b, a, d, c);
                    else Quad(indices, a, b, c, d);
                }
            }
            if (parkingFronts.TryGetValue((street, direction), out var sites))
                ParkingFrontage(sites, vertices, direction, false);
            else Surface("Beveled curb and sidewalk", vertices, indices, Concrete, true, sidewalk: true);
            if (bays) Surface("Parking bay", inset, bayFaces, Road, true);
            if (city.IsFreewayRevolution)
                SurfaceVerge(street, direction, offset[^1], vertices);
        }

        private float TerrainSurface(Vector3 point)
        {
            return Physics.Raycast(new Vector3(point.x, 320, point.z), Vector3.down,
                out var ground, 480, city.IsBreakwater ? (1 << 8) | (1 << 10) : 1 << 8) ? ground.point.y : city.GroundAt(point.x, point.z) - .035f;
        }

        private void SurfaceVerge(City.Street street, int side, float rim, Vector3[] sidewalk = null)
        {
            var points = street.Pavement;
            const int sectionWidth = 3;
            var vertices = new Vector3[points.Length * sectionWidth];
            var indices = new List<int>();
            bool Underlapping(int node, int i)
            {
                if (sidewalk == null) return false;
                var mouth = City.DeckPoint(street, i, street.HalfPavement * side);
                var back = Numeric(sidewalk[i * 4 + 3]) - N3.UnitY * City.RoadHeight;
                // Only where the footway itself reaches the neighbouring road
                // mouth. Bury the turf seam beneath the overlapping concrete.
                return city.JunctionEdges[node].Any(p => p != mouth &&
                    N3.DistanceSquared(p, mouth) < 2.45f * 2.45f && N3.DistanceSquared(p, back) < 4);
            }
            bool underStart = Underlapping(street.From, 0);
            bool underEnd = Underlapping(street.To, points.Length - 1);
            for (int i = 0; i < points.Length; i++)
            {
                var edge = sidewalk == null ? Unity(City.DeckPoint(street, i, rim * side)) +
                    Vector3.up * City.RoadHeight : sidewalk[i * 4 + 3];
                if (underStart || underEnd)
                {
                    float distance = Mathf.Min(underStart ? N3.Distance(points[i], points[0]) : float.MaxValue,
                        underEnd ? N3.Distance(points[i], points[^1]) : float.MaxValue);
                    edge.y -= .18f * Mathf.Clamp01(1 - distance / 4);
                }
                var outward = Unity(City.Right(points, i)) * side;
                int station = i * sectionWidth;
                vertices[station] = edge;
                vertices[station + 1] = ManageableShoulder(edge, outward, street.Shared ? 5f : 3.6f);
                vertices[station + 2] = VergeEnd(vertices[station + 1], outward);
                if (i == 0 || i == points.Length - 1)
                {
                    var mouth = sidewalk == null ? edge : sidewalk[i * 4];
                    vergeEnds[mouth] = (sidewalk == null ? edge : sidewalk[i * 4 + 3],
                        vertices[station + 1], vertices[station + 2]);
                }
                if (i + 1 == points.Length) continue;
                for (int band = 0; band < sectionWidth - 1; band++)
                {
                    int inner = station + band, outer = inner + 1;
                    if (side > 0) Quad(indices, outer, inner, outer + sectionWidth, inner + sectionWidth);
                    else Quad(indices, inner, outer, inner + sectionWidth, outer + sectionWidth);
                }
            }
            if (parkingFronts.TryGetValue((street, side), out var sites))
                ParkingFrontage(sites, vertices, side, true);
            else Surface("Graded roadside", vertices, indices, Grass, true, verge: true);
        }

        // Index the actual road end sections, including the shared street's flush edge.
        // An independent rectangle along each corner leaves a wedge of open air at bends.
        private readonly Dictionary<Vector3, (Vector3 rim, Vector3 shoulder, Vector3 end)> vergeEnds = new();

        // Intersect the actual street edges instead of drawing a diagonal
        // between the corners of adjacent mouths. Keep the original edge
        // when a skewed turn needs the extra room for a legal movement.
        private void SquareStreetCorners(RoadNetwork network)
        {
            int changed = 0, corners = 0;
            for (int node = 0; node < junctionOutlines.Length; node++)
            {
                var outline = junctionOutlines[node];
                if (network.Controls[node] is Control.Merge or Control.Roundabout ||
                    !network.IsJunction(node) || outline.Length < 5) continue;
                bool raised = elevatedSurfaceJunctions.Contains(node);
                var paths = network.Incoming[node].SelectMany(id => network.LegalMovements[id]
                    .Select(next => network.Movement(id, next))).ToArray();
                var result = new List<N3>();
                for (int i = 0; i < outline.Length; i++)
                {
                    N3 At(int n) => outline[(i + n + outline.Length) % outline.Length];
                    var a = At(0);
                    var b = At(1);
                    result.Add(a);
                    if (IsRoadMouth(a,b) || !IsRoadMouth(At(-1),a) || !IsRoadMouth(b,At(2))) continue;
                    var u = N3.Normalize(N3.Cross(N3.UnitY, a - At(-1)));
                    var v = N3.Normalize(N3.Cross(N3.UnitY, At(2) - b));
                    float cross = N3.Cross(u, v).Y;
                    if (cross < .35f) continue;
                    float first = N3.Cross(b - a, v).Y / cross;
                    float second = N3.Cross(b - a, u).Y / cross;
                    if (first < .15f || second < .15f) continue;
                    var point = a + first * u;
                    var center = network.Nodes[node];
                    var plane = N3.Cross(a - center, b - center);
                    if (plane.Y < .01f || N3.Cross(a - center, point - center).Y <= 0 ||
                        N3.Cross(point - center, b - center).Y <= 0) continue;
                    point.Y -= N3.Dot(point - center, plane) / plane.Y;
                    if (raised && (!RailSpanClear(a, point) || !RailSpanClear(point, b))) continue;
                    bool Clear(N3 p, N3 q)
                    {
                        var edge = q - p;
                        float length = edge.LengthSquared();
                        foreach (var path in paths)
                        foreach (var sample in path.Points)
                        {
                            float t = Mathf.Clamp01(N3.Dot(sample - p, edge) / length);
                            if (N3.DistanceSquared(p + t * edge, sample) < 1.15f * 1.15f) return false;
                        }
                        return true;
                    }
                    if (!Clear(a,point) || !Clear(point,b)) continue;
                    result.Add(point);
                    corners++;
                    if (raised) continue;
                    var lip = Unity(point) + Vector3.up * City.RoadHeight;
                    var outward = -Unity(u + v).normalized;
                    var rim = lip + outward * (2.45f / Mathf.Max(.5f, Vector3.Dot(outward, -Unity(u))));
                    var shoulder = ManageableShoulder(rim, outward, 3.6f);
                    vergeEnds[lip] = (rim, shoulder, VergeEnd(shoulder, outward));
                }
                if (result.Count == outline.Length) continue;
                junctionOutlines[node] = result.ToArray();
                changed++;
            }
            Debug.Log($"BREAKWATER square corners={corners} junctions={changed}");
        }

        private void ExtendSidewalkBends(RoadNetwork network)
        {
            // A tight two-road bend can leave the fan centre beyond the outside
            // chord. Carry asphalt around it so the curb faces up and clears turns.
            for (int node = 0; node < junctionOutlines.Length; node++)
            {
                var outline = junctionOutlines[node];
                if (outline.Length != 4 || elevatedSurfaceJunctions.Contains(node) ||
                    network.Controls[node] == Control.Merge) continue;
                for (int i = 0; i < outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i + 1) % outline.Length];
                    if (IsRoadMouth(a, b) || !vergeEnds.ContainsKey(Unity(a) + Vector3.up * City.RoadHeight) ||
                        !vergeEnds.ContainsKey(Unity(b) + Vector3.up * City.RoadHeight)) continue;
                    var normal = N3.Normalize(new N3(a.Z - b.Z, 0, b.X - a.X));
                    var clearance = N3.Dot(normal, network.Nodes[node] - a);
                    if (clearance <= 0) continue;
                    var expanded = new List<N3>(outline);
                    foreach (float fraction in new[] { .78f, .22f })
                    {
                        var point = N3.Lerp(a, b, fraction) + normal * (clearance + .85f);
                        expanded.Insert(i + 1, point);
                        var pavement = Unity(point) + Vector3.up * City.RoadHeight;
                        var rim = pavement + Unity(normal) * 2.45f;
                        var shoulder = ManageableShoulder(rim, Unity(normal), 3.6f);
                        vergeEnds[pavement] = (rim, shoulder, VergeEnd(shoulder, Unity(normal)));
                    }
                    junctionOutlines[node] = expanded.ToArray();
                    break;
                }
            }
        }

        private void JoinCorner(Vector3 center, Vector3 a, Vector3 b, Vector3 outward, bool turningHead)
        {
            (Vector3 rim, Vector3 shoulder, Vector3 end) Section(Vector3 point)
            {
                if (vergeEnds.TryGetValue(point, out var section)) return section;
                // Adjacent segments of the home turning circle share one radial joint.
                var side = turningHead ? Vector3.ProjectOnPlane(point - center, Vector3.up).normalized : outward;
                var rim = point + side * 1.65f;
                var shoulder = ManageableShoulder(rim, side, 3);
                return (rim, shoulder, VergeEnd(shoulder, side));
            }

            var left = Section(a);
            var right = Section(b);
            if (!Band(a, b, left.rim, right.rim, true)) return;
            if (!turningHead && Mathf.Abs(center.y - TerrainSurface(center)) >= 2) return;
            if (Band(left.rim, right.rim, left.shoulder, right.shoulder, false))
                Band(left.shoulder, right.shoulder, left.end, right.end, false);

            bool Band(Vector3 p, Vector3 q, Vector3 u, Vector3 v, bool sidewalk)
            {
                // At sharp inside corners the two approaching strips already
                // overlap. Fill only up to their intersection, never a folded quad.
                var first = u - p;
                var second = v - q;
                float cross = Vector3.Cross(first, second).y;
                if (Mathf.Abs(cross) > .0001f)
                {
                    float s = Vector3.Cross(q - p, second).y / cross;
                    float t = Vector3.Cross(q - p, first).y / cross;
                    if (s >= 0 && s <= 1 && t >= 0 && t <= 1)
                    {
                        var tip = (p + s * first + q + t * second) * .5f;
                        Surface("Inside corner", new[] { q, p, tip }, new List<int> { 0, 1, 2 },
                            sidewalk ? Concrete : Grass, true, sidewalk, !sidewalk);
                        return false;
                    }
                }
                // Unequal street widths can make a concave return before the
                // strips meet. Keep both triangles on the interior diagonal.
                var triangles = new List<int>();
                if (Vector3.Cross(first, v - p).y < 0 && Vector3.Cross(u - q, second).y > 0)
                    Quad(triangles, 0, 2, 1, 3);
                else
                {
                    if (v != q) triangles.AddRange(new[] { 1, 0, 3 });
                    if (u != p) triangles.AddRange(new[] { 0, 2, 3 });
                }
                Surface("Joined corner", new[] { p, q, u, v }, triangles,
                    sidewalk ? Concrete : Grass, true, sidewalk, !sidewalk);
                return true;
            }
        }

        private Vector3 ManageableShoulder(Vector3 edge, Vector3 outward, float width)
        {
            var shoulder = edge + outward * width;
            // Keep the immediate return path climbable with the existing grass torque.
            float rise = width * .105f;
            shoulder.y = Mathf.Clamp(TerrainSurface(shoulder) + .012f, edge.y - rise, edge.y + rise);
            return shoulder;
        }

        private Vector3 VergeEnd(Vector3 shoulder, Vector3 outward)
        {
            float drop = shoulder.y - TerrainSurface(shoulder);
            var end = shoulder + outward * Mathf.Clamp(2 + Mathf.Abs(drop) * 4, 2, 9);
            end.y = TerrainSurface(end) + .012f;
            return end;
        }

        private void VergeSegment(Vector3 a, Vector3 b, Vector3 outward)
        {
            var shoulderA = ManageableShoulder(a, outward, 3);
            var shoulderB = ManageableShoulder(b, outward, 3);
            var vertices = new[] { a, b, shoulderA, shoulderB, VergeEnd(shoulderA, outward), VergeEnd(shoulderB, outward) };
            var triangles = new List<int>();
            Quad(triangles, 1, 0, 3, 2);
            Quad(triangles, 3, 2, 5, 4);
            Surface("Junction roadside", vertices, triangles, Grass, true, verge: true);
        }

        private void HomeFrontage(Vector3 center, N3[] corners)
        {
            var street = city.Streets.First(road => road.From == city.Home);
            var approach = (Unity(street.Pavement[0]) - center);
            approach.y = 0;
            approach.Normalize();
            for (int i = -1; i <= 1; i++)
            {
                var outward = Quaternion.AngleAxis(70 * i, Vector3.up) * -approach;
                float width = i == 0 ? 3.5f : 3.0f;
                var rim = corners.Select(Unity).OrderByDescending(point => Vector3.Dot(point - center, outward)).First();
                var house = rim + outward * 16;
                house.y = TerrainSurface(house);
                if (!ReserveFrontage(house, 8)) continue;
                Building(house, -outward, 4, false, buildings[i + 2], false, i == 0);
                if (i == 0) Sign("HOME", house - outward * 5.8f + Vector3.up * 2.2f,
                    outward, signBlue, .85f, roads);
                var far = house - outward * 5;
                var side = Vector3.Cross(Vector3.up, outward).normalized * (width * .5f);
                var driveway = new[] { rim - side, rim + side, far - side, far + side };
                driveway[0].y += City.RoadHeight + .015f;
                driveway[1].y = driveway[0].y;
                driveway[2].y = driveway[3].y = house.y + .035f;
                var indices = new List<int>();
                Quad(indices, 1, 0, 3, 2);
                Surface("Residential driveway", driveway, indices, Concrete, true, sidewalk: true);
            }
        }

        private readonly HashSet<int> terminalDecks = new();

        private void Guardrail(City.Street street, float side)
        {
            if (city.IsBreakwater && IsExpress(street))
            {
                ExpressBarrier(street, side);
                return;
            }
            var deck = street.Pavement;
            var inset = side < 0 ? StackShoulder(street) : null;
            bool mainline = generatedCity && street.Freeway && !city.IsFreewayRevolution;
            int trim = mainline || city.IsFreewayRevolution ? 0 : 3;
            int first = generatedCity && terminalDecks.Contains(street.From) ? 0 : trim;
            int last = generatedCity && terminalDecks.Contains(street.To) ? 0 : trim;
            for (int i = first; i < deck.Length - 1 - last; i++)
            {
                if (side != 0 && !city.SideBarrier(street, i)) continue;
                if (side == 0 && CrossingOpening(street, i)) continue;
                bool parapet = city.StreetWorks != null &&
                    StreetWorks.Parapet(city.StreetWorks[street], deck[i]);
                GuardrailSegment(Unity(City.DeckPoint(street, i, side + (inset?[i] ?? 0))),
                    Unity(City.DeckPoint(street, i + 1, side + (inset?[i + 1] ?? 0))), parapet);
            }
        }

        private static bool IsFreeFlow(City.Street road) =>
            road.Freeway || road.Class == RoadClass.Ramp;

        private void RegionalEdgeLine(City.Street street, float edge, RoadNetwork network)
        {
            var neighbors = new HashSet<int>();
            var deck = street.Pavement;
            var inset = edge < 0 ? StackShoulder(street) : null;
            var vertices = new Vector3[deck.Length * 2];
            var indices = new List<int>();
            for (int i = 0; i < deck.Length; i++)
            {
                float offset = edge + (inset?[i] ?? 0);
                vertices[i * 2] = Unity(City.DeckPoint(street, i, offset - .075f)) +
                    Vector3.up * (City.RoadHeight + .019f);
                vertices[i * 2 + 1] = Unity(City.DeckPoint(street, i, offset + .075f)) +
                    Vector3.up * (City.RoadHeight + .019f);
                if (i == 0) continue;
                var sample = City.DeckPoint(street, i, offset) * .5f +
                    City.DeckPoint(street, i - 1, edge + (inset?[i - 1] ?? 0)) * .5f;
                if (city.IsBreakwater)
                {
                    if (!TouchesSegment(sample, Check.Stripe, street))
                        Quad(indices, i * 2 - 1, i * 2 - 2, i * 2 + 1, i * 2);
                    continue;
                }
                network.Nearby(sample, 12, neighbors);
                bool covered = false;
                foreach (int id in neighbors)
                {
                    var lane = network.Lanes[id];
                    var neighbor = city.Streets[lane.Road];
                    if (neighbor == street || !IsFreeFlow(neighbor)) continue;
                    float station = lane.Project(sample, out var nearest);
                    if (station < .1f || station > lane.Length - .1f ||
                        Mathf.Abs(sample.Y - nearest.Y) > .14f) continue;
                    float width = lane.Width * .49f + (lane.Id == network.OutsideLane[id] ? neighbor.Shoulder : 0);
                    if (N3.DistanceSquared(sample, nearest) >= width * width) continue;
                    covered = true;
                    break;
                }
                if (!covered) Quad(indices, i * 2 - 1, i * 2 - 2, i * 2 + 1, i * 2);
            }
            Surface("Freeway edge line", vertices, indices, white, false);
        }

        private void RegionalConnectorMarkings(RoadNetwork network)
        {
            foreach (var approach in network.Lanes)
            {
                if (approach.Adjacent < 0) continue;
                var control = network.Controls[approach.To];
                // Keep parallel through lanes legible at busy signals and
                // where a stop-controlled side street joins a priority road.
                bool priority = city.IsBreakwater && control == Control.Priority &&
                    network.ApproachHasPriority(approach) &&
                    network.Incoming[approach.To].Count(id => !network.ApproachHasPriority(network.Lanes[id])) == 1;
                bool boulevard = priority || city.IsBreakwater && control == Control.Signal &&
                    approach.Class == RoadClass.Arterial && network.Incoming[approach.To].Length >= 6;
                if (!boulevard && (!(approach.Freeway || approach.Distributor) || control != Control.Merge))
                    continue;
                var inner = network.Lanes[approach.Adjacent];
                foreach (int exitId in network.Outgoing[approach.To])
                {
                    var exit = network.Lanes[exitId];
                    if (boulevard && exit.Name != approach.Name) continue;
                    if (exit.Freeway != approach.Freeway || exit.Distributor != approach.Distributor ||
                        exit.Side != approach.Side || exit.Adjacent < 0 || exit.To == approach.From ||
                        !network.AllowsMovement(approach.Id, exit.Id) || !network.AllowsMovement(inner.Id, exit.Adjacent))
                        continue;
                    var outsidePath = network.Movement(approach.Id, exit.Id);
                    var insidePath = network.Movement(inner.Id, exit.Adjacent);
                    int count = Mathf.Max(2, Mathf.CeilToInt(outsidePath.Length / 2.5f));
                    var line = new N3[count + 1];
                    for (int i = 0; i <= count; i++)
                    {
                        float t = (float)i / count;
                        line[i] = (outsidePath.At(outsidePath.Length * t, out _) +
                            insidePath.At(insidePath.Length * t, out _)) * .5f;
                    }
                    Strip(line, -.07f, .07f, City.RoadHeight + .024f, white, false, true);
                    if (!priority || inner.Side != 0) continue;
                    // Trace one yellow stripe from each innermost through lane.
                    // Leave the middle open for left turns across the junction.
                    float offset = -inner.Width * .5f;
                    int arm = Mathf.Max(1, count / 3);
                    var ends = new N3[arm + 1];
                    foreach (int start in new[] { 0, count - arm })
                    {
                        for (int i = 0; i <= arm; i++)
                            ends[i] = insidePath.At(insidePath.Length * (start + i) / count, out _);
                        Strip(ends, offset + .08f, offset + .21f, City.RoadHeight + .024f, Stripe, false);
                    }
                }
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
                Mark(approach, label.ToUpperInvariant() + " →");
            }
            foreach (var entry in network.Trips.Movements.Where(movement =>
                movement.Name.EndsWith("on-ramp", System.StringComparison.Ordinal)))
            {
                int ramp = network.Outgoing[entry.From].Where(id => network.Lanes[id].To == entry.To &&
                    network.Lanes[id].Class == RoadClass.Ramp).DefaultIfEmpty(-1).First();
                if (ramp < 0) continue;
                string label = entry.Name[3..^8].Trim().ToUpperInvariant();
                foreach (int incoming in network.Incoming[entry.From])
                {
                    var lane = network.Lanes[incoming];
                    if (lane.Class != RoadClass.Arterial || lane.Id != network.OutsideLane[incoming]) continue;
                    lane.At(lane.Length, out var approach);
                    var rampLane = network.Lanes[ramp];
                    var departure = rampLane.At(Mathf.Min(30, rampLane.Length), out _) - network.Nodes[entry.From];
                    departure = N3.Normalize(departure);
                    float turn = approach.Z * departure.X - approach.X * departure.Z;
                    Mark(lane, $"FWY {label} {(turn > .2f ? "→" : turn < -.2f ? "←" : "↑")}");
                }
            }
            foreach (var lane in network.Lanes)
                if (lane.Freeway && lane.Id == network.OutsideLane[lane.Id] &&
                    network.Outgoing[lane.To].Any(id => network.Lanes[id].Distributor))
                    Mark(lane, "CLOVERLEAF TRANSFERS →");

            foreach (var lane in network.Lanes.Where(lane => lane.Freeway && lane.Auxiliary &&
                network.LegalMovements[lane.Id].Any(id => network.PlayerOnly(network.Lanes[id]))))
                Mark(lane, "PLAYER RETURN →");

            void Mark(Lane approach, string label)
            {
                float station = Mathf.Clamp(approach.Length - 92, approach.Length * .32f, approach.Length * .78f);
                Vector3 position = Unity(approach.At(station, out var direction));
                Vector3 forward = Unity(direction);
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                var road = city.Streets[approach.Road];
                float lateral = approach.Width * (road.OneWay ? approach.Side - (road.Lanes - 1) * .5f :
                    approach.Side + .5f);
                var edge = position + right * (road.HalfPavement - lateral - .18f);
                Sign(label, edge + right * .8f + Vector3.up * 4.2f, forward, signBlue, 4.6f, network,
                    edge + Vector3.up * City.RoadHeight);
            }
        }

        private bool IsRoadMouth(N3 a, N3 b) => mouths.Contains((a, b)) || mouths.Contains((b, a));

        private void ExtendJunctionRailEdges(RoadNetwork network)
        {
            for (int node = 0; node < network.Nodes.Length; node++)
            {
                var outline = junctionOutlines[node];
                if (node == juniperSlip?.To || node == ranchSlip?.To) continue;
                if (city.IsBreakwater && network.Controls[node] == Control.Merge)
                {
                    // A convex hull can skip the inner corner of a slip road,
                    // leaving a single chord across both a lane and a drop.
                    // Recover the actual mouths before testing rail clearances.
                    var center = network.Nodes[node];
                    var corners = network.Incoming[node].Concat(network.Outgoing[node])
                        .Select(id => city.Streets[network.Lanes[id].Road]).Distinct()
                        .SelectMany(street =>
                        {
                            int i = street.From == node ? 0 : street.Pavement.Length - 1;
                            return new[] { City.DeckPoint(street, i, -street.HalfPavement),
                                City.DeckPoint(street, i, street.HalfPavement) };
                        }).Distinct().OrderBy(p => Mathf.Atan2(p.X - center.X, p.Z - center.Z)).ToArray();
                    if (corners.Length > outline.Length && Enumerable.Range(0, corners.Length)
                        .Count(i => IsRoadMouth(corners[i], corners[(i + 1) % corners.Length])) * 2 == corners.Length)
                        outline = corners;
                }
                else if (!elevatedSurfaceJunctions.Contains(node) &&
                    (network.Controls[node] != Control.Merge || outline.Length != 4 ||
                        Enumerable.Range(0, 4).Count(i => IsRoadMouth(outline[i], outline[(i + 1) % 4])) != 2))
                    continue;
                var extended = new List<N3>(outline.Length);
                // At a skewed T (D1) the graph node lies beyond the chord joining
                // the two outside shoulders. Orient from the mouths themselves
                // and carry the deck past the fan centre before fitting rails.
                var interior = elevatedSurfaceJunctions.Contains(node)
                    ? outline.Aggregate(N3.Zero, (sum, point) => sum + point) / outline.Length
                    : network.Nodes[node];
                for (int i = 0; i < outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i + 1) % outline.Length];
                    extended.Add(a);
                    if (IsRoadMouth(a, b) || RailSpanClear(a, b)) continue;
                    var delta = b - a;
                    var normal = new N3(delta.Z, 0, -delta.X);
                    if (normal.LengthSquared() < .01f) continue;
                    normal = N3.Normalize(normal);
                    if (N3.Dot(normal, (a + b) * .5f - interior) < 0) normal = -normal;
                    float beyond = Mathf.Max(0, N3.Dot(normal, network.Nodes[node] - a));
                    for (float width = beyond + 1; width <= beyond + 4; width++)
                    {
                        var first = N3.Lerp(a, b, .20f) + normal * width;
                        var last = N3.Lerp(a, b, .80f) + normal * width;
                        if (!RailSpanClear(a, first) || !RailSpanClear(first, last) || !RailSpanClear(last, b)) continue;
                        extended.Add(first);
                        extended.Add(last);
                        break;
                    }
                }
                junctionOutlines[node] = extended.ToArray();
            }
        }

        private void JoinRegionalBarriers(RoadNetwork network)
        {
            for (int node = 0; node < network.Nodes.Length; node++)
            {
                if (node == juniperSlip?.To || node == ranchSlip?.To) continue;
                bool surface = elevatedSurfaceJunctions.Contains(node);
                if (!surface && network.Controls[node] != Control.Merge) continue;
                var outline = junctionOutlines[node];
                var openings = network.Incoming[node].Select(id => network.Lanes[id].Points[^1])
                    .Concat(network.Outgoing[node].Select(id => network.Lanes[id].Points[0])).ToArray();
                var connectorPoints = network.Incoming[node]
                    .SelectMany(incoming => network.LegalMovements[incoming]
                        .SelectMany(outgoing => network.Movement(incoming, outgoing).Points)).ToArray();
                for (int i = 0; i < outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i + 1) % outline.Length];
                    if (IsRoadMouth(a, b)) continue;
                    var run = b - a;
                    if (run.LengthSquared() < .01f) continue;
                    var midpoint = (a + b) * .5f;
                    if (surface && midpoint.Y - city.GroundAt(midpoint.X, midpoint.Z) < City.GuardrailDrop) continue;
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

        private static int RailCell(float coordinate) => Mathf.FloorToInt(coordinate / RailCellSize);

        private void IndexConnectorRailClearance(RoadNetwork network)
        {
            foreach (var lane in network.Lanes)
            {
                if (network.Controls[lane.To] != Control.Merge && !elevatedSurfaceJunctions.Contains(lane.To)) continue;
                foreach (int next in network.LegalMovements[lane.Id])
                foreach (var point in network.Movement(lane.Id, next).Points)
                {
                    var cell = (RailCell(point.X), RailCell(point.Z));
                    if (!connectorRailClearance.TryGetValue(cell, out var samples))
                        connectorRailClearance[cell] = samples = new List<N3>();
                    samples.Add(point);
                }
            }
        }

        private bool RailCrossesConnector(N3 start, N3 end)
        {
            var span = end - start;
            float square = span.LengthSquared();
            if (square < .001f) return false;
            for (int x = RailCell(Mathf.Min(start.X, end.X) - RailClearance);
                x <= RailCell(Mathf.Max(start.X, end.X) + RailClearance); x++)
            for (int z = RailCell(Mathf.Min(start.Z, end.Z) - RailClearance);
                z <= RailCell(Mathf.Max(start.Z, end.Z) + RailClearance); z++)
            {
                if (!connectorRailClearance.TryGetValue((x, z), out var samples)) continue;
                foreach (var point in samples)
                {
                    float t = Mathf.Clamp01(N3.Dot(point - start, span) / square);
                    if (N3.DistanceSquared(point, start + span * t) < RailClearance * RailClearance) return true;
                }
            }
            return false;
        }

        private bool RailSpanClear(N3 a, N3 b)
        {
            if (RailCrossesConnector(a, b)) return false;
            float length = N3.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 2));
            if (city.IsBreakwater)
            {
                for (int i = 0; i <= steps; ++i)
                    if (TouchesSegment(N3.Lerp(a, b, (float)i / steps), Check.Rail)) return false;
                return true;
            }
            roads.Nearby((a + b) * .5f, length * .5f + 5, railCandidates);
            foreach (int id in railCandidates)
            {
                var lane = roads.Lanes[id];
                for (int i = 0; i <= steps; i++)
                {
                    var p = N3.Lerp(a, b, (float)i / steps);
                    lane.Project(p, out var closest);
                    var delta = closest - p;
                    if (Mathf.Abs(delta.Y) < 2.5f && delta.X * delta.X + delta.Z * delta.Z < RailClearance * RailClearance)
                        return false;
                }
            }
            return true;
        }

        private void GuardrailSegment(Vector3 a, Vector3 b, bool parapet = false)
        {
            if (city.IsFreewayRevolution && !RailSpanClear(Numeric(a), Numeric(b))) return;
            if (city.IsBreakwater)
            {
                BarrierBox(a, b, parapet);
                return;
            }
            var barrier = Box(parapet ? "Bridge parapet" : "Deck guardrail",
                (a + b) * .5f + Vector3.up * (parapet ? .6f : .48f),
                new Vector3(parapet ? .43f : .32f, parapet ? 1.14f : .73f, Vector3.Distance(a, b) + .12f), Concrete);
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
            DisposeFarmModels();
            foreach (var material in fountainMaterials) Object.Destroy(material);
            foreach (var material in farmSurfaces) Object.Destroy(material);
            foreach (var mesh in meshes) Object.Destroy(mesh);
            foreach (var texture in textures) Object.Destroy(texture);
            Object.Destroy(signBlue);
            if (signInk != null) Object.Destroy(signInk);
            Object.Destroy(white);
            Object.Destroy(roof);
            if (creek != null) Object.Destroy(creek);
            if (beach != null) Object.Destroy(beach);
            if (cutStone != null) Object.Destroy(cutStone);
            foreach (var material in buildings) Object.Destroy(material);
            Object.Destroy(Road);
            Object.Destroy(Stripe);
            Object.Destroy(Grass);
            Object.Destroy(Paint);
            Object.Destroy(Dark);
            Object.Destroy(Concrete);
            Object.Destroy(green);
            Object.Destroy(amber);
            Object.Destroy(red);
        }

        private void AddFrontage(City.Street street, City city, RoadNetwork network)
        {
            var points = street.Pavement;
            if (street.Class == RoadClass.Circulating) return;
            if (city.StreetWorks?[street] == StreetTreatment.Downtown ||
                city.StreetWorks?[street] == StreetTreatment.Ditch) return;
            bool parking = city.StreetWorks?[street] == StreetTreatment.Parking;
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
                float bay = HasBay(street) ? BayWidth(street, i) : 0;
                float offset = street.HalfPavement + 3.5f + bay;
                bool homeVerge = street.From == city.Home && i < 44;
                var verge = loc + side * offset * (homeVerge ? -1 : 1);
                verge.y = city.GroundAt(verge.x, verge.z);
                if (!parking && (arterial || i % 2 == 0) && ClearOfRoads(network, verge, 1, 6.3f) &&
                    !BreakwaterParkingReserved(verge, 1))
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
                if (generatedCity && !parking) AddStreetDetails(street, i, loc, side, forward, random, network);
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
                    {
                        var front = -side * direction;
                        Building(place, front, height, district,
                            buildings[(i + street.From) % buildings.Length], generatedCity && commercial);
                        if (city.IsFreewayRevolution && !street.Shared)
                        {
                            var key = (street, direction);
                            if (!driveways.TryGetValue(key, out var entries)) driveways[key] = entries = new();
                            var apronShift = Vector3.Cross(Vector3.up, front) * (commercial ? 0 : 2.8f);
                            entries.Add((loc + apronShift, commercial ? 17 : 3.15f));
                            var curb = Unity(City.DeckPoint(street, i, direction * (street.HalfPavement + bay + 2.3f)));
                            curb += apronShift + Vector3.up * (City.RoadHeight + .02f);
                            var end = place + front * (commercial ? 8.5f : district ? 7.5f : 5) + apronShift;
                            end.y = TerrainSurface(end) + .055f;
                            var halfWidth = forward * (commercial ? 8.5f : 1.55f);
                            var driveway = new[] { curb - halfWidth, curb + halfWidth, end - halfWidth, end + halfWidth };
                            var indices = new List<int>();
                            if (direction > 0) Quad(indices, 0, 1, 2, 3);
                            else Quad(indices, 1, 0, 3, 2);
                            Surface("Driveway approach", driveway, indices, Concrete, true, sidewalk: true);
                            if (parking && !district)
                                DrivewayVehicle(street, i, direction, curb, end);
                        }
                    }
                }
            }
            if (!city.IsFreewayRevolution && street.Elevated && !street.Freeway)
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
                    Sign("I-5  ENTRANCE", entry + side * (street.HalfPavement + 3) + Vector3.up * 3.5f,
                    forward, signBlue, 3.7f, network);
                if (!generatedCity || fromHighway)
                    Sign("EXIT  /  CITY", exit + exitSide * (street.HalfPavement + 3) + Vector3.up * 3.5f,
                    exitForward, signBlue, 3.5f, network);
            }
        }

        private readonly Dictionary<(int x, int z), List<(Vector3 center, float radius)>> parcels = new();
        private bool ReserveFrontage(Vector3 center, float radius)
        {
            if (city.IsBreakwater && (center.y < 1 || LandmarkParcel(center, radius) || RoadNetwork.CivicParcel(Numeric(center), radius) || BreakwaterParkingReserved(center, radius))) return false;
            if (roads.Workplace?.Reserved(Numeric(center), radius) == true) return false;
            if (city.Rail != null && city.Rail.Intersects(Numeric(center), radius)) return false;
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
            if (city.IsFreewayRevolution || !street.HasParking || street.HasParkingChicane || station < 7 || station >= street.Pavement.Length - 8 ||
                random.Next(3) == 0) return;
            ParkedCar(street, station, direction * (street.HalfPavement - 1.12f),
                heading * direction, random.Next(buildings.Length));
        }

        private void ParkedCar(City.Street street, int station, float lateral, Vector3 heading, int paint)
        {
            var at = Unity(City.DeckPoint(street, station, lateral));
            at.y += City.RoadHeight;
            var rotation = Quaternion.LookRotation(heading);
            if (city.IsFreewayRevolution)
            {
                AddParkedCar("Parked car", at, rotation, buildings[paint], 4.25f);
                return;
            }
            var car = Box("Parked car", at + Vector3.up * .58f, new Vector3(1.82f, .93f, 4.25f),
                buildings[paint]);
            car.transform.rotation = rotation;
            var top = Box("Parked car cabin", at + Vector3.up * 1.22f, new Vector3(1.52f, .41f, 2.25f), Dark);
            top.transform.rotation = rotation;
        }

        private void Building(Vector3 at, Vector3 heading, float height, bool block, Material paint,
            bool commercial, bool playerHome = false, bool hasDriveway = false)
        {
            var rotation = Quaternion.LookRotation(new Vector3(heading.x, 0, heading.z));
            var size = new Vector3(commercial ? 18 : block ? 11 : 8, height, commercial ? 17 : block ? 15 : 10);
            float foundation = generatedCity ? .75f : .02f * height;
            var building = Box(playerHome ? "Player home" : block ? "Commercial frontage" : "House",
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
                if (!hasDriveway)
                {
                    var apron = TerrainRectangle(driveway, front, side, commercial ? 17 : 3.15f,
                        commercial ? 6.5f : 4, .035f);
                    Surface(commercial ? "Store parking apron" : "Driveway", apron,
                        new List<int> { 0, 2, 1, 1, 2, 3 }, commercial ? Road : Concrete, false);
                }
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

        private void Sign(string label, Vector3 position, Vector3 forward, Material material, float width,
            RoadNetwork network, Vector3? deckSupport = null)
        {
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            var rotation = Quaternion.LookRotation(forward);
            if (label == "STOP")
            {
                var vertices = new Vector3[9];
                vertices[0] = position - forward * .06f;
                var triangles = new List<int>();
                for (int i = 0; i < 8; i++)
                {
                    float angle = Mathf.PI * (i + .5f) / 4;
                    var rim = rotation * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * .46f;
                    vertices[i + 1] = vertices[0] + rim;
                    triangles.AddRange(new[] { 0, (i + 1) % 8 + 1, i + 1 });
                }
                MakeMesh(label, vertices, triangles, red, false);
                triangles.Reverse();
                MakeMesh("Stop sign back", vertices, triangles, Dark, false);
            }
            else
            {
                var plate = Box(label, position, new Vector3(width, width < 1 ? .75f : 1.05f, .12f), material);
                plate.transform.rotation = rotation;
                Object.Destroy(plate.GetComponent<Collider>());
            }
            SignLettering(label, position - forward * .083f, rotation, width);
            if (width > 1)
            {
                if (deckSupport is Vector3 basePoint)
                {
                    float height = position.y - basePoint.y;
                    var top = basePoint + Vector3.up * height;
                    var post = Box("Wayfinding sign post", (basePoint + top) * .5f,
                        new Vector3(.11f, height, .11f), Dark);
                    Object.Destroy(post.GetComponent<Collider>());
                    if ((position - top).sqrMagnitude < .0001f) return;
                    var arm = Box("Wayfinding sign arm", (top + position) * .5f,
                        new Vector3(.11f, .11f, Vector3.Distance(top, position)), Dark);
                    arm.transform.rotation = Quaternion.LookRotation(position - top);
                    Object.Destroy(arm.GetComponent<Collider>());
                    return;
                }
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

        private void SignLettering(string label, Vector3 position, Quaternion rotation, float width)
        {
            if (signInk == null)
            {
                // Runtime text (including plates) can repack the shared dynamic
                // font. Snapshot the pixels and their UVs together for static signs.
                const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 /-<>^←↑→";
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                font.RequestCharactersInTexture(alphabet, SignFontSize, FontStyle.Bold);
                foreach (char ch in alphabet)
                    if (font.GetCharacterInfo(ch, out var info, SignFontSize, FontStyle.Bold))
                        signGlyphs.Add(ch, info);
                signInk = new Material(Resources.Load<Shader>("SignLettering"));
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                    font.material.mainTexture is Texture2D atlas)
                {
                    var copy = new Texture2D(atlas.width, atlas.height, atlas.format, false)
                        { name = "Road sign glyphs", filterMode = atlas.filterMode };
                    textures.Add(copy);
                    Graphics.CopyTexture(atlas, 0, 0, copy, 0, 0);
                    signInk.mainTexture = copy;
                }
            }
            var glyphs = new List<CharacterInfo>();
            foreach (char character in label)
            {
                if (signGlyphs.TryGetValue(character, out var glyph))
                    glyphs.Add(glyph);
            }
            if (glyphs.Count == 0) return;

            int advance = glyphs.Sum(glyph => glyph.advance);
            float baseline = -(glyphs.Max(glyph => glyph.maxY) + glyphs.Min(glyph => glyph.minY)) * .5f;
            float scale = Mathf.Min(width * .81f / Mathf.Max(1, advance), (width < 1 ? .40f : .64f) / SignFontSize);
            float x = advance * -.5f;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            foreach (var glyph in glyphs)
            {
                int index = vertices.Count;
                vertices.Add(new Vector3(x + glyph.minX, baseline + glyph.minY, 0) * scale);
                vertices.Add(new Vector3(x + glyph.minX, baseline + glyph.maxY, 0) * scale);
                vertices.Add(new Vector3(x + glyph.maxX, baseline + glyph.minY, 0) * scale);
                vertices.Add(new Vector3(x + glyph.maxX, baseline + glyph.maxY, 0) * scale);
                uv.Add(glyph.uvBottomLeft);
                uv.Add(glyph.uvTopLeft);
                uv.Add(glyph.uvBottomRight);
                uv.Add(glyph.uvTopRight);
                Quad(indices, index, index + 1, index + 2, index + 3);
                x += glyph.advance;
            }
            var mesh = new Mesh { name = label + " lettering" };
            meshes.Add(mesh);
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            var lettering = new GameObject(mesh.name);
            lettering.transform.SetParent(root, false);
            lettering.transform.SetPositionAndRotation(position, rotation);
            lettering.AddComponent<MeshFilter>().sharedMesh = mesh;
            lettering.AddComponent<MeshRenderer>().sharedMaterial = signInk;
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
            int budget = Mathf.RoundToInt((city.IsBreakwater ? 1450 : 740) * city.FrontageDensity);
            // A shuffled lattice spreads infill across the map even when the object
            // budget is reached. Existing frontage and reserved sites own their space.
            var sites = new List<Vector2>();
            int extent = city.IsBreakwater ? 5600 : city.IsFreewayRevolution ? 2780 : 1660;
            int extentZ = city.IsBreakwater ? 4810 : extent;
            for (int z = -extentZ; z <= extentZ; z += 77)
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

        internal bool RailSupportClear(Vector3 mid, float ground)
        {
            // Do not count the span being supported as an obstacle.
            return ClearOfRoads(roads, new Vector3(mid.x, ground, mid.z), 2.5f, mid.y - ground, true);
        }

        private bool ClearOfRoads(RoadNetwork graph, Vector3 ground, float radius, float height, bool railSupport = false)
        {
            var center = Numeric(ground);
            if (!railSupport && city.Rail != null && city.Rail.Intersects(center, radius)) return false;
            if (city.IsBreakwater && laneSegments.Count > 0)
            {
                if (TouchesSegment(center, Check.Lot, radius: radius, height: height)) return false;
            }
            else
            {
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

        public Vector3 SetProvingGround(bool active)
        {
            if (active && provingGround == null)
            {
                provingGround = new GameObject("Handling test area").transform;
                provingGround.SetParent(root, false);
                var position = new Vector3(-1690, city.GroundAt(-1690, -1940) + 1, -1940);
                PadPart("Handling pad", Vector3.zero, new Vector3(130, 1.2f, 100), Road);
                for (int i = 0; i < 8; i++)
                    PadPart("Slalom block", new Vector3(-45 + i * 11, 1, (i % 2) * 3), Vector3.one, Stripe);
                PadPart("Low curb", new Vector3(48, .64f, 15), new Vector3(9, .14f, 35), Concrete);
                provingSpawn = position + new Vector3(-50, 1.25f, -25);

                void PadPart(string label, Vector3 offset, Vector3 size, Material material)
                {
                    var part = Box(label, position + offset, size, material);
                    part.transform.SetParent(provingGround, true);
                    if (label == "Handling pad") part.layer = 9;
                }
            }
            if (provingGround != null) provingGround.gameObject.SetActive(active);
            return provingSpawn;
        }
    }
}


