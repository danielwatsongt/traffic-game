
using System;
using System.Linq;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame : MonoBehaviour
    {
        public Material MaterialTemplate;
        private RoadNetwork graph;
        private Vector3 testStart;
        private Vector3 commuteStart;
        private Quaternion commuteRotation;
        private bool ready;
        private string loadingStage = "Preparing the city";
        public bool Ready => ready && (!configuring || Setup.Matches(seed, demand));
        private Traffic traffic;
        private TrafficBridge bridge;
        private PlayerCar player;
        private CityGeometry world;
        private Camera view;
        private Navigation gps;
        private RouteOffers routeOffers;
        private NavigationMap navigationMap;
        private NavigationHud navigationHud;
        private RecalculationNotice recalculation;
        private bool Recalculating => !testing && gps.Status != NavigationStatus.Arrived &&
            recalculation.Visible(GuidanceTime);
        private Vector2 tuningScroll, trafficDebugScroll;
        [SerializeField] private float recoveryPenalty = 15;
        [SerializeField, Min(0)] private float offerMinimumSavings = 15;
        [SerializeField, Min(0)] private float offerCooldown = 30;
        [SerializeField, Min(0)] private float offerExpiry = 12;
        [SerializeField, Min(0)] private float offerLeadTime = 5;
        private int nextWaterCheck;
        private string recentRecovery;
        private float recoveryNotice;
        private static readonly string[] RouteLabels = { "Arterial", "Freeway", "Backroads" };
        private static float corridorDemand;
        private static int lightDemand, normalDemand, heavyDemand;
        private GodDirector director;
        private GodPanel godPanel;
        private bool showGod;
        private int[] auditRoute;
        private int auditIndex;
        private float auditAlong;
        private CommuteRun run;
        private const float RegionalCommuteDeadline = 15 * 60;
        private float deadline;
        private float tickTime, timeScale = 1;
        private bool debug, paused, step, mapLarge, gamePaused;
        private double pauseStarted, pausedSeconds;
        private double GuidanceTime => (gamePaused ? pauseStarted : Time.unscaledTimeAsDouble) - pausedSeconds;
        private int routeChoice;
        private string tuningStatus = "";
        private string seedEntry;
        private static int nextSeed;
        private static int nextDemand;
        private static bool breakwater;

        // Old automation retains its original fixture. Fresh Windows launches use the
        // greenfield world. -breakwater is explicit for both editor and player probes.
        internal static bool UseBreakwater(string[] args, bool standalone)
        {
            if (args.Any(a => a is "-commute-sprint-0" or "-commute-sprint-1" or "-commute-sprint-2" or "-commute-legacy"))
                return false;
            if (args.Contains("-breakwater")) return true;
            return standalone && !args.Any(a => a is "-commute-audit" or "-commute-drive" or
                "-commute-repro-at" or "-commute-movement" or "-commute-smoke" or "-commute-reverse" or
                "-commute-lot-drive" or "-commute-lot-check" or "-commute-rail-check" or
                "-commute-parking-audit" or "-commute-incident-audit" or "-commute-street-audit");
        }
        private static bool provingGround;
        private static Vector3 destination;
        private int seed, demand;
        private bool testing;
        private static int smokePhase;
        private CommuteDriveValidation driveValidation;
        private bool manualDrive;
        private int auditTicks, auditNode, nextAuditReport, auditFrames;
        private int lastAuditEvent;
        private Vector3 auditCameraPosition, auditCameraTarget;
        private string auditCaptures;
        private double auditStart, auditReady;
        private int auditMinActive=int.MaxValue, auditBelowTarget;
        private readonly float[] auditFrameTimes = new float[2048];
        private int requestedRate;
        private double pumpClock, stepDebt;
        private const float PhysicsTick = .02f;
        private RenderTexture qaTarget;
        private readonly Queue<(string path, bool expanded)> captures = new();

        private string worldSummary;
        private string connectivitySummary;
        private static float WorldDensity(string value)
        {
            return float.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float density) && float.IsFinite(density)
                ? Mathf.Clamp(density, .25f, 1.5f) : 1;
        }

        private static string Argument(string key, string fallback = null) =>
            Argument(Environment.GetCommandLineArgs(), key, fallback);

        private static string Argument(string[] args, string key, string fallback = null)
        {
            int index = Array.IndexOf(args, key);
            return index >= 0 && index < args.Length - 1 ? args[index + 1] : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBoot()
        {
            nextSeed = 197;
            bool fixture = Environment.GetCommandLineArgs().Any(arg => arg == "-commute-sprint-0" || arg == "-commute-sprint-1");
            breakwater = UseBreakwater(Environment.GetCommandLineArgs(), !Application.isEditor);
            lightDemand = fixture ? 100 : breakwater ? 3000 : 1000;
            nextDemand = normalDemand = fixture ? 300 : breakwater ? 5000 : 3000;
            heavyDemand = fixture ? 700 : breakwater ? 10000 : 5000;
            corridorDemand = .78f;
            smokePhase = 0;
            provingGround = Environment.GetCommandLineArgs().Contains("-commute-smoke");
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyStartupWindow()
        {
            if (Application.isBatchMode || Environment.GetCommandLineArgs().Any(arg =>
                arg.ToLowerInvariant() is "-screen-width" or "-screen-height" or "-screen-fullscreen"
                    or "-window-mode" or "-popupwindow" or "-parenthwnd")) return;

            // Unity remembers the last window size, including sizes supplied by the capture runner.
            // Keep this in sync with the Windows player defaults in ProjectSettings.
            Screen.SetResolution(2564, 990, FullScreenMode.Windowed);
        }
#endif

        private IEnumerator Start()
        {
            navigationHud = new NavigationHud();
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("-commute-parking-audit"))
            {
                enabled = false;
                ParkingAudit.Run(MaterialTemplate);
                yield break;
            }
            if (args.Contains("-commute-incident-audit"))
            {
                enabled = false;
                IncidentAudit.Run(MaterialTemplate);
                yield break;
            }
            bool reproduction = args.Contains("-commute-repro-at");
            seed = int.TryParse(Argument("-commute-traffic-seed"), out int trafficSeed)
                ? trafficSeed : nextSeed;
            string driveRoute = Argument("-commute-drive");
            bool pathRequested = int.TryParse(Argument("-commute-movement"), out int movementIndex);
            bool lotDrive = args.Contains("-commute-lot-drive");
            bool validateDrive = int.TryParse(driveRoute, out int selected) || pathRequested || lotDrive;
            if (int.TryParse(Argument("-commute-audit"), out int seconds))
                auditTicks = Mathf.Clamp(seconds, 5, 3600) * 20 + 600;
            bool audit = auditTicks > 0;
            demand = int.TryParse(Argument("-commute-density"), out int requested)
                ? Mathf.Clamp(requested, 0, 10000) : nextDemand;
            bool coastCheck = breakwater && args.Contains("-commute-coast-check");
            if (coastCheck || args.Contains("-commute-rail-check") || args.Contains("-commute-lot-check")) demand = 0;
            testing = provingGround;
            seedEntry = seed.ToString();
            bool legacy = args.Contains("-commute-sprint-0");
            bool interactive = !coastCheck && !validateDrive && !audit && !reproduction && !testing &&
                !args.Contains("-commute-smoke") && !args.Contains("-commute-rail-check") &&
                !args.Contains("-commute-lot-check");
            // Clear every frame from the first yield. Until Start, never render
            // partially constructed meshes, an unpositioned camera or a moving world.
            var camera = new GameObject("Driver camera");
            camera.transform.SetParent(transform, false);
            view = camera.AddComponent<Camera>();
            camera.AddComponent<AudioListener>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.farClipPlane = 1700;
            if (interactive)
            {
                Setup = new CommuteSetup { Breakwater = breakwater };
                if (int.TryParse(Argument("-commute-intensity"), out int initial))
                    Setup.Preview.Command("Intensity", value: initial);
                OpenSetup();
            }
            var definition = legacy ? Resources.Load<TextAsset>("FirstCommuteWorld") : null;
            bool sprintOne = Environment.GetCommandLineArgs().Contains("-commute-sprint-1");
            int worldSeed = int.TryParse(Argument("-commute-world-seed"), out int configuredSeed)
                ? configuredSeed : City.DefaultWorldSeed;
            int blocks = int.TryParse(Argument("-commute-city-blocks"), out int configuredBlocks)
                ? Mathf.Clamp(configuredBlocks, 10, 15) : 13;
            float frontage = WorldDensity(Argument("-commute-frontage-density"));
            yield return null;
            var generation = System.Diagnostics.Stopwatch.StartNew();
            City city;
            if (interactive && !legacy)
            {
                // The generated road graph is pure simulation data. Keep input and
                // presentation on the Unity thread while this CPU work runs.
                var layout = System.Threading.Tasks.Task.Run(() =>
                {
                    var generated = Generate();
                    return (generated, generated.Bake());
                });
                while (!layout.IsCompleted) yield return null;
                (city, graph) = layout.GetAwaiter().GetResult();
            }
            else
            {
                city = legacy ? (definition == null ? City.FirstCommute() :
                    JsonUtility.FromJson<WorldDefinition>(definition.text).Materialize()) : Generate();
                if (validateDrive && args.Contains("-commute-reverse"))
                    (city.Home, city.Work) = (city.Work, city.Home);
                graph = city.Bake();
            }
            City Generate() => breakwater ? City.Breakwater(worldSeed, frontage) :
                sprintOne ? City.BuildingTheCity(worldSeed, blocks, frontage) :
                City.FreewayRevolution(worldSeed, frontage);
            if (!pathRequested && !args.Contains("-commute-reverse"))
            {
                int capacity = int.TryParse(Argument("-commute-bays"), out int bays) ? bays : 10;
                graph.Workplace = Workplace.Find(city, graph, capacity);
                if (int.TryParse(Argument("-commute-occupied"), out int occupied)) parkingOccupancy = occupied;
                doublePark = args.Contains("-commute-double-park");
            }
            if (city.IsBreakwater)
            {
                visitPlaces = graph.Trips.Places.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => (pair.Key, pair.Value)).ToArray();
                var express = graph.Lanes.FirstOrDefault(l => l.Name?.StartsWith("Spine Express", StringComparison.Ordinal) == true);
                if (express != null)
                    visitPlaces = visitPlaces.Append(("Spine Express entry", express.From))
                        .Append(("Spine Express end", express.To)).ToArray();
                var narrows = graph.Lanes.FirstOrDefault(l => l.Name == "Narrows");
                if (narrows != null) visitPlaces = visitPlaces.Append(("Narrows", narrows.From)).ToArray();
            }
            debugWorldSeed = legacy ? "fixed Sprint 0" : worldSeed.ToString();
            debugJunctions = Enumerable.Range(0, graph.Nodes.Length).Where(graph.IsJunction).ToArray();
            int[] movement = pathRequested && graph.Trips != null && movementIndex >= 0 &&
                movementIndex < graph.Trips.Movements.Length
                ? graph.MovementRoute(graph.Trips.Movements[movementIndex]) : null;
            if (pathRequested && (movement == null || movement.Length < 2))
            {
                Debug.LogError($"Invalid regional movement index {movementIndex}");
                Application.Quit(2);
                enabled = false;
                yield break;
            }
            var (reachable, returning) = graph.CommuteConnectivity();
            float surfaceKm = Centerline(false), freewayKm = Centerline(true);
            int districts = legacy ? 0 : city.Nodes.Select(node => city.LandUse(node.X, node.Z)).Distinct().Count();
            worldSummary = city.IsBreakwater ? $"Breakwater | {graph.Manifest.Fingerprint} | seed {worldSeed} | 12 x 10 km | {districts} land uses" :
                legacy ? "Sprint 0 world" : city.IsFreewayRevolution ? $"Sprint 2 world | seed {worldSeed} | 6 \u00d7 6 km | {districts} land uses" : $"World seed {worldSeed} | {blocks} blocks per axis | {districts} districts";
            connectivitySummary = $"From home {reachable}/{graph.Nodes.Length} | Return {returning}/{graph.Nodes.Length}";
            worldSummary += $"\n{surfaceKm:F1} km surface | {freewayKm:F1} km freeway | {graph.JunctionCount} junctions";

            float Centerline(bool freeway) => city.Streets.Where(road => road.Freeway == freeway)
                .Sum(road => road.Center.Zip(road.Center.Skip(1), System.Numerics.Vector3.Distance).Sum()) *
                (city.IsFreewayRevolution && freeway ? .0005f : .001f);
            if (MaterialTemplate == null) MaterialTemplate = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            world = new CityGeometry(transform, MaterialTemplate);
            long layoutMs = generation.ElapsedMilliseconds;
            foreach (string stage in world.Build(city, graph))
            {
                loadingStage = stage;
                yield return null;
            }
            Debug.Log($"{worldSummary} | {connectivitySummary} | layout {layoutMs} ms | " +
                $"static world {generation.ElapsedMilliseconds - layoutMs} ms | {world.ObjectCount} world objects");
            loadingStage = "Preparing the commute";
            if (graph.Rail != null) railway = new Railway(transform, world, graph);
            navigationMap = new NavigationMap(city, graph);
            deadline = city.IsFreewayRevolution ? RegionalCommuteDeadline : CommuteRun.Deadline;
            if (city.IsBreakwater && int.TryParse(Argument("-commute-deadline"), out int budgetSeconds))
                deadline = Mathf.Clamp(budgetSeconds, 1, 86400);

            var first = graph.Lanes[movement?[0] ?? graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0]];
            if (lotDrive && graph.Workplace is { } site)
                first = graph.Incoming[graph.Work].Select(id => graph.Lanes[id])
                    .First(lane => lane.Road != site.Approach.Road && graph.AllowsMovement(lane.Id, site.Approach.Id)
                        && lane.Class == RoadClass.Collector);
            var start = first.At(lotDrive ? Mathf.Max(3, first.Length - 70) :
                movement == null ? 13 : Mathf.Max(3, first.Length - 220), out var heading);
            commuteStart = CityGeometry.Unity(start) + Vector3.up * .92f;
            commuteRotation = Quaternion.LookRotation(CityGeometry.Unity(heading));
            var last = movement == null ? null : graph.Lanes[movement[^1]];
            destination = CityGeometry.Unity(last == null ? graph.Nodes[graph.Work] :
                last.At(Mathf.Min(last.Length - 4, 125), out _));

            if (graph.Workplace != null) destination = CityGeometry.Unity(graph.Workplace.World(0, 8));
            else
            {
                var marker = world.Box("Work destination", destination + Vector3.up * 4 +
                    new Vector3(9, 0, 10), new Vector3(1.3f, 8, 1.3f), world.Paint);
                marker.name = "WORK";
                Destroy(marker.GetComponent<Collider>());
            }
            var sun = new GameObject("Daylight");
            sun.transform.SetParent(transform, false);
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(48, -28, 0);
            RenderSettings.ambientLight = new Color(.58f, .62f, .67f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(.60f, .75f, .82f);
            RenderSettings.fogStartDistance = city.IsFreewayRevolution ? 720 : 500;
            RenderSettings.fogEndDistance = graph.VisibilityDistance;
            if (interactive)
            {
                yield return PrepareTraffic();
                Debug.Log($"COMMUTE startup ready in {generation.ElapsedMilliseconds} ms");
                yield break;
            }
            view.backgroundColor = RenderSettings.fogColor;
            yield return null;
            BeginCommute();
            if (audit)
            {
                int.TryParse(Argument("-commute-node", "36"), out auditNode);
                auditNode = Mathf.Clamp(auditNode, 0, graph.Nodes.Length - 1);
                auditCameraTarget = CityGeometry.Unity(graph.Nodes[auditNode]);
                bool underside = Environment.GetCommandLineArgs().Contains("-commute-underdeck");
                auditCameraPosition = auditCameraTarget + (underside
                    ? new Vector3(-40, -4, -30) : new Vector3(-95, 55, -70));
                bridge.ObservationCenter = auditCameraTarget;
                player.Scripted = true;
                player.DriveForSmokeTest(0, 1, 0);
                player.gameObject.SetActive(false);
                nextAuditReport = 600 + Math.Min(12000, auditTicks - 600);
                auditStart = RealSeconds();
            }
            FinishCommuteSetup(validateDrive || audit);
            if (audit)
            {
                auditReady = RealSeconds();
                Debug.Log($"AUDIT warmupTicks={traffic.Tick} preparationSeconds={auditReady-auditStart:F3} target={traffic.Target}");
            }
            if (args.Contains("-commute-lot-check"))
            {
                WorkplaceAudit();
                yield break;
            }
            if (!validateDrive && !audit && !reproduction) RefreshNavigation();
            if (validateDrive || audit)
            {
                routeChoice = Mathf.Clamp(selected, 0, RouteLabels.Length - 1);
                director.Command("Enable", value: args.Contains("-commute-director") ? 1 : 0);
                int.TryParse(Argument("-commute-time", "1"), out int multiplier);
                requestedRate = Mathf.Clamp(multiplier, 1, 100);
                manualDrive = requestedRate > 1 || Argument("-commute-method") == "manual";
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = manualDrive && Application.isBatchMode ? -1 : 120;
                Time.timeScale = 1;
                if (manualDrive)
                {
                    Physics.simulationMode = SimulationMode.Script;
                    Physics.SyncTransforms();
                    pumpClock = RealSeconds();
                }
                string captureDirectory = Argument("-commute-captures");
                if (!string.IsNullOrEmpty(captureDirectory))
                {
                    qaTarget = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                    view.aspect = 1280f / 720;
                }
                if (audit) auditCaptures = captureDirectory;
                else
                {
                    float.TryParse(Argument("-commute-limit", "1100"), out float timeLimit);
                    float.TryParse(Argument("-commute-stall", "180"), out float stallLimit);
                    driveValidation = new CommuteDriveValidation(graph, traffic, player, run, routeChoice,
                        captureDirectory, Environment.GetCommandLineArgs().Contains("-commute-curb"),
                        path => captures.Enqueue((path, mapLarge)), requestedRate, manualDrive,
                        Mathf.Clamp(timeLimit, 60, 3600), Mathf.Clamp(stallLimit, 20, 1800), world, movement);
                }
                Debug.Log($"DRIVE stepping type={(manualDrive ? "manual" : "unity")} requested={requestedRate}x " +
                    $"physics={PhysicsTick:F3}s traffic={Traffic.Dt:F3}s");
            }
            if (reproduction && !validateDrive && !audit && !ReproduceStartup(args)) yield break;
            ready = true;
            if (reproduction && !audit && !validateDrive &&
                Argument("-commute-repro-capture") is string screenshot)
            {
                qaTarget = new RenderTexture(2564, 990, 24, RenderTextureFormat.ARGB32);
                view.aspect = (float)qaTarget.width / qaTarget.height;
                yield return null;
                yield return CaptureFrame((screenshot, false));
                Application.Quit(0);
                yield break;
            }
            if (coastCheck) StartCoroutine(CoastAudit());
            else if (args.Contains("-commute-rail-check")) StartCoroutine(RailAudit());
            Debug.Log($"COMMUTE startup ready in {generation.ElapsedMilliseconds} ms");
            if (Environment.GetCommandLineArgs().Contains("-commute-smoke"))
                StartCoroutine(StandaloneSmoke());
        }

        private void BeginCommute()
        {
            traffic = new Traffic(graph, seed, testing ? 0 : demand) { CorridorDemand = corridorDemand };
            if (!testing && graph.Trips != null)
            {
                traffic.ConfigureFleet(seed);
                if (graph.IsBreakwater && demand > 0)
                {
                    bool surge=System.Array.IndexOf(Environment.GetCommandLineArgs(),"-commute-garage-wave")>=0;
                    traffic.ScheduleParking(seed,surge,
                        int.TryParse(Argument("-commute-window"),out int window) ? window : surge ? 300 : 1800,
                        int.TryParse(Argument("-commute-dwell"),out int dwell) ? dwell : 900,
                        int.TryParse(Argument("-commute-households"),out int households) ? households : 100,
                        Argument("-commute-parking-focus"),
                        int.TryParse(Argument("-commute-parking-share"),out int share) ? share : 100);
                }
                ApplyFleetSchedule(traffic.Fleet);
            }
            if (auditTicks == 0)
            {
                traffic.OutsideCamera = OutsideCamera;
                traffic.CarOccluded = CarOccluded;
            }
            traffic.SpawnExclusion = auditTicks > 0 ? null : CityGeometry.Numeric(commuteStart);
            var suite = new DirectorSuite(seed);
            director = suite.Director;
            director.Diagnostics = new DirectorDiagnostics();
            godPanel = new GodPanel();
            showRail = false;
            RailClock(false);
            railClosed = null;
            railEvents.Clear();
            railMessage = "";
            showGod = false;
            gps = new Navigation(graph, suite.Reporting) { CanReach = RoadAccess.Clear };
            recalculation = new RecalculationNotice(graph);
            routeOffers = new RouteOffers(gps, offerMinimumSavings, offerCooldown, offerExpiry, offerLeadTime);
            if (!configuring && int.TryParse(Argument("-commute-intensity"), out int intensity))
                director.Command("Intensity", value: intensity);
            run = new CommuteRun();
            nextWaterCheck = 0;
            inspectedNpc = -1;
            junctionCursor = -1;
            junctionJumpBlocked = false;
            simulationStartTick = 0;
            testStart = world.SetProvingGround(testing);
            player = PlayerCar.Create(testing ? testStart : commuteStart,
                testing ? Quaternion.LookRotation(Vector3.right) : commuteRotation, world.Paint, world.Dark);
            player.transform.SetParent(transform, true);
            player.ImpactRecorded = (speed, npc) =>
                director.Diagnostics?.RecordImpact(traffic.Tick - simulationStartTick, speed, npc);
            bridge = new TrafficBridge(traffic, player, world, auditTicks > 0);
            ResetLot();
        }

        private void FinishCommuteSetup(bool validation = false)
        {
            if (!testing && !configuring) bridge.WarmUp(600, finishWhenFilled: graph.Trips != null && !validation);
            simulationStartTick = traffic.Tick;
            lastAuditEvent = 0;
            world.ResetWalkers(traffic);
            railway?.PhysicsStep(traffic, player, 0, auditTicks > 0 || testing);
            if (!configuring) director.Begin(simulationStartTick);
            if (auditTicks > 0)
                auditRoute = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed);
            traffic.InitialFill = false;
            traffic.ProfileSteps = auditTicks > 0;
            if (auditTicks == 0 && !player.PlacementClear(player.Body.position, player.Body.rotation) && !PlaceOnRoad())
                throw new InvalidOperationException("No clear supported position for the commuter");
            PositionCamera(true);
            world.UpdateSignals(traffic);
        }

        private IEnumerator StandaloneSmoke()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 120;
            player.Scripted = true;
            var start = player.Body.position;
            var frames = new List<float>();
            for (int i = 0; i < 165; i++)
            {
                if (smokePhase == 0)
                    player.DriveForSmokeTest(i < 130 ? .62f : 0, i < 130 ? 0 : .8f,
                        i is > 30 and < 75 ? .14f : 0);
                yield return new WaitForFixedUpdate();
                if (i > 30) frames.Add(Time.unscaledDeltaTime * 1000);
            }
            bool ok = smokePhase == 0
                ? Vector3.Distance(start, player.Body.position) > 5 && Mathf.Abs(player.Body.position.y - start.y) < 5
                : traffic.Active >= demand * .93f && bridge.PlayerLane >= 0 && gps.Routes.Length == 3 && run.Elapsed > 2;
            frames.Sort();
            Debug.Log($"COMMUTE SMOKE phase {smokePhase}: {ok}; distance " +
                $"{Vector3.Distance(start, player.Body.position):F1} m; NPCs {traffic.Active}; " +
                $"lane {bridge.PlayerLane}; sampled frame p95 {frames[(int)(frames.Count * .95f)]:F2} ms");
            if (!ok || smokePhase > 0)
            {
                Application.Quit(ok ? 0 : 3);
                yield break;
            }
            smokePhase++;
            int smokeDemand = int.TryParse(Argument("-commute-smoke-density"), out int requested)
                ? Mathf.Clamp(requested, 0, 10000) : 300;
            Restart(false, smokeDemand);
        }

        private void FixedUpdate()
        {
            if (ready && !configuring && !manualDrive) StepSimulation(Time.fixedDeltaTime);
        }

        private void StepSimulation(float dt)
        {
            driveValidation?.Step(gps, value => mapLarge = value, Recover, dt);
            player.PhysicsStep();
            bridge.PhysicsStep();
            if (breakwater && !testing && auditTicks == 0 && !paused && traffic.Tick >= nextWaterCheck)
            {
                if (Submerged(player.Body.position))
                {
                    nextWaterCheck = traffic.Tick + 20;
                    Recover();
                }
            }
            if (paused && !step && tickTime < Traffic.Dt) RefreshNavigation(sampleTraffic: false);
            if (!paused) tickTime += dt * timeScale;
            while (step || tickTime >= Traffic.Dt)
            {
                if (step) step = false; else tickTime -= Traffic.Dt;
                bridge.Tick();
                RecordRailEvents();
                if (auditTicks > 0) AuditTraffic();
                else if (debug) bridge.AuditTrajectories();
                world.UpdateSignals(traffic);
                bool probe = auditTicks > 0 && director.Enabled && auditRoute.Length > 0;
                float observedSpeed = player.Speed;
                if (probe)
                {
                    var segment = graph.Lanes[auditRoute[auditIndex]];
                    observedSpeed = segment.Speed * .8f;
                    auditAlong += observedSpeed * Traffic.Dt;
                    if (auditAlong >= segment.Length)
                    {
                        auditAlong -= segment.Length;
                        auditIndex = (auditIndex + 1) % auditRoute.Length;
                        segment = graph.Lanes[auditRoute[auditIndex]];
                    }
                    gps.Update(traffic, segment.Id, segment.Length - auditAlong, routeChoice);
                }
                else RefreshNavigation();
                if (!testing)
                {
                    if (run.Arrival < 0)
                    {
                        run.Step(Traffic.Dt, StepLot(), player.Speed);
                        if (run.Arrival >= 0)
                        {
                            gps.MarkArrived();
                            bridge.StopPursuit();
                            routeOffers.ClearInvalidOffer(GuidanceTime);
                        }
                    }
                    int lane = traffic.Lot?.Exposed == true ? -1 : gps.DirectorLane;
                    float along = lane < 0 ? 0 : graph.Lanes[lane].Length - gps.Remaining;
                    director.Step(traffic, lane, along, observedSpeed, deadline - run.Elapsed, gps, routeOffers, run.Arrival >= 0);
                    if (driveValidation != null && lastAuditEvent < director.Sequence)
                    {
                        foreach (var e in director.Events)
                            if (e.Sequence > lastAuditEvent && e.Kind != "Opportunity")
                                Debug.Log("DRIVE director " + e);
                        lastAuditEvent = director.Sequence;
                    }
                    if ((driveValidation != null || probe) && director.Enabled)
                        routeOffers.Update((traffic.Tick - simulationStartTick) * (double)Traffic.Dt, observedSpeed);
                }
            }
            float pedestrianTick = traffic.Tick - 1 + Mathf.Clamp01(tickTime / Traffic.Dt);
            world.MoveWalkers(pedestrianTick);
            if (breakwater) world.MovePromenade(player.Body.position, pedestrianTick);
            railway?.PhysicsStep(traffic, player, tickTime, auditTicks > 0 || testing);
        }

        private void AuditTraffic()
        {
            bridge.AuditTrajectories();
            int tick = traffic.Tick;
            int roadActive = traffic.CountedRoadActive;
            auditMinActive=Math.Min(auditMinActive,roadActive);
            if(roadActive<traffic.Target)auditBelowTarget++;
            if (!string.IsNullOrEmpty(auditCaptures) && tick is 700 or 710 or 720 or 730 or 740)
            {
                Directory.CreateDirectory(auditCaptures);
                captures.Enqueue((Path.Combine(auditCaptures, $"node-{auditNode}-{tick}.png"), false));
            }
            if (tick < nextAuditReport && tick < auditTicks) return;
            nextAuditReport += 12000;
            var frameTimes = auditFrameTimes.Take(Math.Min(auditFrames, auditFrameTimes.Length)).ToArray();
            Array.Sort(frameTimes);
            float Percentile(float fraction) => frameTimes.Length == 0 ? 0 :
                frameTimes[(int)(frameTimes.Length * fraction)];
            float p95 = Percentile(.95f);
            if (graph.IsBreakwater)
            {
                const float mib = 1048576f;
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                Debug.Log($"BREAKWATER profile samples={frameTimes.Length} frames={auditFrames} " +
                    $"p50ms={Percentile(.50f):F2} p95ms={p95:F2} p99ms={Percentile(.99f):F2} " +
                    $"workingMiB={process.WorkingSet64/mib:F1} peakWorkingMiB={process.PeakWorkingSet64/mib:F1} " +
                    $"unityMiB={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()/mib:F1} " +
                    $"graphicsAllocatedMiB={UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver()/mib:F1}");
            }
            int freeway = traffic.Drivers.Count(car => graph.Lanes[car.Lane].Freeway);
            int stopped = traffic.Drivers.Count(car => car.StoppedTicks > 20);
            var queues = traffic.Drivers.Where(car => car.StoppedTicks > 20).GroupBy(car => car.StopReason)
                .Select(group => $"{group.Key}={group.Count()}");
            long managed = GC.GetTotalMemory(false) / 1048576;
            Debug.Log($"AUDIT directorStarts={director.Starts} seconds={(tick - 600) * Traffic.Dt:F1} active={traffic.Active} visible={bridge.Visible} detailed={bridge.DetailedViews} roadActive={traffic.CountedRoadActive} parked={traffic.ParkedCount} pending={traffic.PendingDepartures} " +
                $"freeway={freeway} surface={traffic.Active - freeway} stopped={stopped} " +
                $"maxStop={traffic.Drivers.Select(car => car.StoppedTicks).DefaultIfEmpty().Max() * Traffic.Dt:F1} " +
                $"parkingExits={traffic.FacilityExits} parkedAgain={traffic.FacilityArrivals} home={traffic.ReturnedHome} retries={traffic.RetryParks} journeys={traffic.CompletedJourneys} unsupported={bridge.Unsupported} " +
                $"elevationErrors={bridge.ElevatedErrors} maxElevation={bridge.MaximumElevationError:F3} " +
                $"proxyErrors={bridge.ProxyErrors} visibleRemovals={bridge.VisibleRemovals} maxProxyError={bridge.MaximumProxyError:F3} " +
                $"incidents={traffic.Incidents} airborne={bridge.AirborneIncidents} offRoad={bridge.OffRoadIncidents} " +
                $"meanStepMs={bridge.StepMilliseconds / Math.Max(1, bridge.TimedTicks):F3} " +
                $"stepStagesMs=[{traffic.StepProfile}] " +
                $"ambientActive={traffic.CountedAmbientActive} scheduledActive={traffic.CountedScheduledActive} " +
                $"meanViewsMs={bridge.ViewMilliseconds / Math.Max(1, bridge.TimedTicks):F3} " +
                $"frameP95ms={p95:F2} managedMiB={managed} wallSeconds={RealSeconds() - auditStart:F1} runSeconds={RealSeconds() - auditReady:F3} minActive={auditMinActive} belowTargetTicks={auditBelowTarget} " +
                $"queues=[{string.Join(", ", queues)}] extended={traffic.ExtendedTrips} repairs={traffic.RouteRepairs} {bridge.LifecycleSummary}");
            if (tick >= auditTicks)
                Application.Quit((!graph.IsBreakwater || auditBelowTarget==0) && bridge.Unsupported == 0 && bridge.ElevatedErrors == 0 && bridge.ProxyErrors == 0 &&
                    bridge.VisibleRemovals == 0 && (!director.Enabled || director.Intensity == 0 ||
                        director.Starts > 0 || tick < 1800) ? 0 : 4);
        }

        private static double RealSeconds() => (double)System.Diagnostics.Stopwatch.GetTimestamp() /
            System.Diagnostics.Stopwatch.Frequency;

        private void PumpPhysics()
        {
            double now = RealSeconds();
            stepDebt = Math.Min(4, stepDebt + (now - pumpClock) * requestedRate);
            pumpClock = now;
            if (driveValidation?.Finished == true || auditTicks > 0 && traffic.Tick >= auditTicks)
            {
                driveValidation?.TryQuit(captures.Count == 0);
                return;
            }
            double budget = now + (Application.isBatchMode ? .027 : .014);
            int steps = 0;
            while (stepDebt >= PhysicsTick && steps++ < 150 && RealSeconds() < budget &&
                driveValidation?.Finished != true && (auditTicks == 0 || traffic.Tick < auditTicks) && captures.Count == 0)
            {
                StepSimulation(PhysicsTick);
                Physics.Simulate(PhysicsTick);
                stepDebt -= PhysicsTick;
            }
        }

        private void Update()
        {
            if (configuring)
            {
                if (ready && !Setup.Matches(seed, demand)) StartCoroutine(PrepareTraffic());
                if (startRequested) StartCommute();
                startRequested = false;
                return;
            }
            if (!ready) return;
            navigationMap.UpdateSpeed(player.Speed, Time.unscaledDeltaTime);
            if (driveValidation != null || auditTicks > 0)
            {
                if (auditTicks > 0 && !Application.isBatchMode)
                    auditFrameTimes[auditFrames++ % auditFrameTimes.Length] = Time.unscaledDeltaTime * 1000;
                if (manualDrive) PumpPhysics();
                else driveValidation?.TryQuit(captures.Count == 0);
                return;
            }
            var key = Keyboard.current;
            if (key?.escapeKey.wasPressedThisFrame == true)
            {
                if (mapLarge) mapLarge = false;
                else if (diagnosticsHeld) ToggleDiagnosticsHold();
                else TogglePause();
                return;
            }
            if (gamePaused) return;
            if (key?.f10Key.wasPressedThisFrame == true && !testing && railway != null)
            {
                showRail = !showRail;
                if (showRail) debug = diagnostics = showGod = false;
            }
            if (key?.f9Key.wasPressedThisFrame == true || key?.f3Key.wasPressedThisFrame == true ||
                key?.f4Key.wasPressedThisFrame == true) showRail = false;
            if (key?.f9Key.wasPressedThisFrame == true && !testing)
            {
                showGod = !showGod;
                if (showGod)
                {
                    debug = diagnostics = false;
                    godPanel.Open(director);
                }
            }
            if (key?.f3Key.wasPressedThisFrame == true)
            {
                showGod = false;
                debug = !debug;
                if (debug) diagnostics = false;
            }
            if (key?.f4Key.wasPressedThisFrame == true)
            {
                showGod = false;
                diagnostics = !diagnostics;
                if (diagnostics) debug = false;
            }
            if ((diagnostics || diagnosticsHeld) && key?.f5Key.wasPressedThisFrame == true) ToggleDiagnosticsHold();
            if (diagnostics && key?.f6Key.wasPressedThisFrame == true)
            {
                int picked = Mouse.current == null ? -1 : bridge.DebugPick(view.ScreenPointToRay(
                    Mouse.current.position.ReadValue()));
                inspectedNpc = picked == inspectedNpc ? -1 : picked;
            }
            if (debug && !testing && run.Arrival < 0 && key?.pKey.wasPressedThisFrame == true)
                bridge.StartPursuit(view);
            RailClock(key?.f11Key.isPressed == true);
            if (key?.mKey.wasPressedThisFrame == true) mapLarge = !mapLarge;
            if (key?.digit1Key.wasPressedThisFrame == true) SelectRoute(0);
            if (key?.digit2Key.wasPressedThisFrame == true) SelectRoute(1);
            if (key?.digit3Key.wasPressedThisFrame == true) SelectRoute(2);
            if (key?.backspaceKey.wasPressedThisFrame == true) Recover();
            if (key?.rKey.wasPressedThisFrame == true && !debug && !player.Tuning) Restart(testing, demand);
            if (!testing)
            {
                if (!Recalculating && LocalGuidance() == null && routeOffers.Pending is { } offer)
                {
                    if (key?.f8Key.wasPressedThisFrame == true) RespondToOffer(offer, false);
                    else if (key?.f7Key.wasPressedThisFrame == true) RespondToOffer(offer, true);
                }
                routeOffers.Update(GuidanceTime, player.Speed);
            }
        }

        private void TogglePause()
        {
            RailClock(false);
            gamePaused = !gamePaused;
            if (gamePaused) pauseStarted = Time.unscaledTimeAsDouble;
            else pausedSeconds += Time.unscaledTimeAsDouble - pauseStarted;
            Time.timeScale = gamePaused ? 0 : 1;
        }

        private void LateUpdate()
        {
            if (!ready || configuring || gamePaused) return;
            if (breakwater) world.UpdateSurf(Time.time);
            if (auditTicks > 0) view.transform.SetPositionAndRotation(auditCameraPosition,
                Quaternion.LookRotation(auditCameraTarget - auditCameraPosition));
            else PositionCamera(false);
            if (qaTarget != null && captures.Count != 0) StartCoroutine(CaptureFrame(captures.Dequeue()));
        }

        private IEnumerator CaptureFrame((string path, bool expanded) capture)
        {
            yield return new WaitForEndOfFrame();
            if (manualDrive && auditTicks == 0) PositionCamera(true);
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(view,
                new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = qaTarget });
            var previous = RenderTexture.active;
            RenderTexture.active = qaTarget;
            var frame = new Texture2D(qaTarget.width, qaTarget.height, TextureFormat.RGB24, false);
            frame.ReadPixels(new Rect(0, 0, qaTarget.width, qaTarget.height), 0, 0);
            RenderTexture.active = previous;
            var pixels = frame.GetPixels32();
            var layout = new NavigationHudLayout(frame.width, frame.height, navigationHud.Size, capture.expanded);
            navigationMap.Composite(pixels, frame.width, frame.height, layout.MapPixels(), gps,
                capture.expanded, player.Body.position, player.transform.forward, destination, Recalculating);
            frame.SetPixels32(pixels);
            File.WriteAllBytes(capture.path, frame.EncodeToPNG());
            Destroy(frame);
        }

        private void OnDestroy()
        {
            if (configuring) Time.timeScale = 1;
            if (gamePaused) TogglePause();
            if (diagnosticsHeld) ToggleDiagnosticsHold();
            if (manualDrive) Physics.simulationMode = SimulationMode.FixedUpdate;
            if (qaTarget != null) { qaTarget.Release(); Destroy(qaTarget); }
            navigationMap?.Dispose();
            navigationHud?.Dispose();
            RailClock(false);
            railway?.Dispose();
            world?.Dispose();
        }

        private bool PlaceOnRoad()
        {
            var origin = player.Body.position;
            if (testing) return player.TryRecover(testStart - Vector3.up * .65f, Vector3.right);
            // The nearest dry road can be a cliff above the tide or several
            // hundred metres beyond the sand. Keep manual recovery local.
            bool water = breakwater && Submerged(origin);
            return TryArea(origin, water ? 1200 : 85, player.transform.forward, water) ||
                TryArea(commuteStart, 60, commuteRotation * Vector3.forward);

            bool TryArea(Vector3 center, float radius, Vector3 preferred, bool bank = false)
            {
                var local = new HashSet<int>();
                graph.Nearby(CityGeometry.Numeric(center), radius, local);
                var candidates = new List<(Vector3 point, Vector3 heading, float score)>();
                foreach (int id in local)
                {
                    var lane = graph.Lanes[id];
                    if (bank && (lane.Freeway || lane.Class is RoadClass.Ramp or RoadClass.Circulating)) continue;
                    float nearest = lane.Project(CityGeometry.Numeric(center), out _);
                    foreach (float shift in new[] { 0f, 5f, -5f, 11f, -11f, 20f, -20f, 34f, -34f })
                    {
                        float station = Mathf.Clamp(nearest + shift, 3.8f, Mathf.Max(3.8f, lane.Length - 5));
                        Vector3 point = CityGeometry.Unity(lane.At(station, out var bearing)) + Vector3.up * City.RoadHeight;
                        var delta = point - center;
                        if (delta.sqrMagnitude > radius * radius || Mathf.Abs(delta.y) > (bank ? 175 : 5)) continue;
                        if (bank && (point.y < 1 || BreakwaterLand.IsSea(point.x, point.z) ||
                            point.x >= -3150 && Mathf.Abs(point.z - BreakwaterLand.RiverZ(point.x)) < 60)) continue;
                        Vector3 heading = CityGeometry.Unity(bearing);
                        float score = delta.magnitude + Mathf.Abs(delta.y) * (bank ? 1 : 9) +
                            (1 - Vector3.Dot(heading, preferred)) * 4;
                        candidates.Add((point, heading, score));
                    }
                }
                foreach (var candidate in candidates.OrderBy(item => item.score))
                {
                    if (!bridge.RecoverySpaceClear(candidate.point)) continue;
                    if (graph.Rail != null && graph.Rail.Crossings.Any(c =>
                        (CityGeometry.Unity(c.Position) - candidate.point).sqrMagnitude < 22 * 22)) continue;
                    if (player.TryRecover(candidate.point, candidate.heading)) return true;
                }
                return false;
            }
        }

        private bool Recover()
        {
            bool success = PlaceOnRoad();
            if (success)
            {
                if (run.Arrival < 0)
                {
                    run.ApplyPenalty(recoveryPenalty);
                    director.Diagnostics?.RecordRecovery(traffic.Tick - simulationStartTick, recoveryPenalty);
                }
                RefreshNavigationAfterPlacement();
                PositionCamera(true);
            }
            recentRecovery = success ? $"Recovered  +{recoveryPenalty:0} s" : "Recovery unavailable - no clear road";
            recoveryNotice = Time.unscaledTime + 4;
            return success;
        }

        private bool OutsideCamera(System.Numerics.Vector3 point)
        {
            if (!view || !view.isActiveAndEnabled ||
                (view.transform.position - player.Body.position).sqrMagnitude > 25 * 25) return false;
            // Pad for the full truck, one tick of motion and chase camera lag.
            Vector3 local = view.transform.InverseTransformPoint(CityGeometry.Unity(point));
            const float pad = 12;
            float height = (local.z + pad) * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
            return local.z < -pad || Mathf.Abs(local.x) > height * view.aspect * 1.2f + pad ||
                Mathf.Abs(local.y) > height * 1.2f + pad;
        }

        // The road above a ramp can be inside the frustum but hidden by
        // the deck. Require static ground between the camera and a padded car
        // silhouette. Traffic and moving props never qualify as cover.
        private bool CarOccluded(System.Numerics.Vector3 point, System.Numerics.Vector3 heading)
        {
            if (!view || !view.isActiveAndEnabled ||
                (view.transform.position - player.Body.position).sqrMagnitude > 25 * 25) return false;
            var camera = view.transform.position;
            var center = CityGeometry.Unity(point) + Vector3.up * .65f;
            var forward = CityGeometry.Unity(heading);
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            for (int k = -1; k <= 1; k++)
            {
                var ray = center + right * (i * 1.5f) + forward * (j * 3.5f) + Vector3.up * k - camera;
                if (!Physics.Raycast(camera, ray, ray.magnitude - 5, (1 << 8) | (1 << 9),
                    QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        private void PositionCamera(bool immediate)
        {
            var car = player.transform;
            var settings = player.Settings;
            view.fieldOfView = settings.FieldOfView;
            if (player.Cockpit)
            {
                view.transform.SetPositionAndRotation(car.TransformPoint(new Vector3(-.39f, 1.27f, .23f)), car.rotation);
                return;
            }
            Vector3 pivot = car.position + Vector3.up * 1.15f;
            Vector3 target = pivot + Vector3.up * settings.ChaseHeight - car.forward * settings.ChaseDistance;
            var trail = target - pivot;
            if (Physics.SphereCast(pivot, .20f, trail.normalized, out var hit, trail.magnitude) &&
                hit.rigidbody != player.Body)
                target = pivot + trail.normalized * Mathf.Max(.6f, hit.distance - .24f);
            float blend = immediate ? 1 : 1 - Mathf.Exp(-Time.deltaTime * settings.CameraResponse);
            view.transform.position = Vector3.Lerp(view.transform.position, target, blend);
            view.transform.rotation = Quaternion.LookRotation(pivot + car.forward * 5 - view.transform.position, Vector3.up);
        }

        private void Restart(bool testArea, int newDemand)
        {
            if (!int.TryParse(seedEntry, out nextSeed)) nextSeed = seed;
            if (diagnosticsHeld) ToggleDiagnosticsHold();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            ReleaseTrip();
            seed = nextSeed;
            seedEntry = seed.ToString();
            demand = nextDemand = newDemand;
            testing = provingGround = testArea;
            tickTime = 0;
            timeScale = 1;
            paused = step = mapLarge = debug = false;
            recoveryNotice = 0;
            tuningStatus = "";
            if (Setup != null && !testing)
            {
                OpenSetup();
                StartCoroutine(PrepareTraffic());
                return;
            }
            BeginCommute();
            FinishCommuteSetup();
            navigationMap.InvalidateRoute();
            RefreshNavigation();
            Debug.Log($"COMMUTE same-world restart {timer.ElapsedMilliseconds} ms at demand {demand}");
            if (Environment.GetCommandLineArgs().Contains("-commute-smoke"))
                StartCoroutine(StandaloneSmoke());
        }

        private void OnGUI()
        {
            if (configuring)
            {
                if (Setup.Draw(Ready, loadingStage, RouteLabels, Screen.width, Screen.height)) startRequested = true;
                return;
            }
            if (!ready)
            {
                GUI.Box(new Rect(Screen.width * .5f - 180, Screen.height * .5f - 24, 360, 48), loadingStage);
                return;
            }
            if (gamePaused)
            {
                float x = Screen.width * .5f - 125, y = Screen.height * .5f - 64;
                GUI.Box(new Rect(x, y, 250, 128), "PAUSED");
                if (GUI.Button(new Rect(x + 20, y + 34, 210, 34), "Resume   [Esc]")) TogglePause();
                if (GUI.Button(new Rect(x + 20, y + 78, 210, 30), "Quit game")) Application.Quit();
                return;
            }
            var layout = new NavigationHudLayout(Screen.width, Screen.height, navigationHud.Size, mapLarge,
                player.Tuning && !showGod && !showRail, debug || diagnostics || showGod || showRail);
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(layout.UiScale, layout.UiScale, 1));
            string local = LocalGuidance();
            bool recalculating = local == null && Recalculating;
            if (!testing && local == null && !recalculating && routeOffers.Pending is { } offer)
            {
                var response = navigationHud.DrawOffer(layout.Offer, offer);
                if (response.HasValue) RespondToOffer(offer, response.Value);
            }
            navigationHud.Draw(layout, gps, testing, RouteLabels, routeChoice, SelectRoute, recalculating, local);
            if (navigationMap.Draw(layout.Map, gps, mapLarge, player.Body.position, player.transform.forward,
                destination, recalculating))
                mapLarge = !mapLarge;
            DrawStatus(layout.Status);
            if (showRail) DrawRailPanel(layout.Diagnostics);
            else if (showGod) godPanel.Draw(director, () => Restart(false, demand));
            else if (player.Tuning) Tuning(layout.Tuning);
            if (debug) DebugPanel(new Rect(layout.Diagnostics.x, layout.Diagnostics.y,
                layout.Diagnostics.width, Mathf.Min(layout.Diagnostics.height, 730)));
            if (diagnostics) DrawDiagnostics(new Rect(layout.Diagnostics.x, layout.Diagnostics.y,
                layout.Diagnostics.width, Mathf.Min(layout.Diagnostics.height, 328)));
            GUI.matrix = matrix;
        }

        private void DrawStatus(Rect bounds)
        {
            GUI.Box(bounds, "");
            GUILayout.BeginArea(new Rect(bounds.x + 10, bounds.y + 6, bounds.width - 20, bounds.height - 12));
            GUILayout.Label(testing ? "HANDLING PROVING GROUND" : "BE THERE IN FIVE");
            GUILayout.Label(Mathf.RoundToInt(player.Speed * 3.6f) + " km/h   " + Clock(run.Elapsed) +
                " elapsed   " + (run.Elapsed < deadline ? Clock(deadline - run.Elapsed) + " left" : "LATE"));
            GUILayout.Label(diagnosticsHeld ? "F5 resume simulation" : "Esc pause   M map   C camera   Backspace recover   F4 debug   F9 God   F10 rail");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(testing ? "Commute" : "Test track")) Restart(!testing, demand);
            if (GUILayout.Button("Restart")) Restart(testing, demand);
            GUILayout.EndHorizontal();
            if (Time.unscaledTime < recoveryNotice) GUILayout.Label(recentRecovery);
            if (!testing && run.Arrival >= 0)
                GUILayout.Label((traffic.Lot == null ? "Arrived at work   " : "Parked at work   ") + Clock(run.Arrival) + "   " +
                    (run.Arrival <= deadline ? "On time" : Clock(run.Arrival - deadline) + " late") + "   R restart");
            GUILayout.EndArea();
        }

        private void SelectRoute(int choice)
        {
            if (routeChoice == choice) return;
            routeChoice = choice;
            RefreshNavigation(sampleTraffic: false);
        }

        private void RefreshNavigation(bool sampleTraffic = true)
        {
            if (!testing)
                gps.Match(CityGeometry.Numeric(player.Body.position), CityGeometry.Numeric(player.Body.rotation * Vector3.forward),
                    CityGeometry.Numeric(player.Body.linearVelocity));
            int previousRevision = gps.RouteRevision;
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, routeChoice, sampleTraffic);
            bool notice = recalculation.Observe(gps, GuidanceTime);
            if (!testing && (notice || previousRevision != gps.RouteRevision))
                director.Diagnostics?.RecordNavigation(traffic.Tick - simulationStartTick, gps, notice);
            routeOffers.ClearInvalidOffer(GuidanceTime);
        }

        private void RespondToOffer(RouteOffer offer, bool accept)
        {
            double now = GuidanceTime;
            if (accept)
            {
                RefreshNavigation();
                if (routeOffers.TryAccept(offer, now, player.Speed))
                    recalculation.Observe(gps, now, manual: true);
            }
            else routeOffers.Decline(offer, now);
        }

        private void RefreshNavigationAfterPlacement()
        {
            gps.InvalidateMatch();
            recalculation.Observe(gps, GuidanceTime, manual: true);
            navigationMap.InvalidateRoute();
            RefreshNavigation(sampleTraffic: gps.ReportedTraffic == null);
        }

        private static string Clock(float seconds) =>
            TimeSpan.FromSeconds(Mathf.Max(0, seconds)).ToString(@"mm\:ss");

        private void Tuning(Rect bounds)
        {
            GUI.Box(bounds, "");
            GUILayout.BeginArea(new Rect(bounds.x + 11, bounds.y + 7, bounds.width - 22, bounds.height - 14));
            tuningScroll = GUILayout.BeginScrollView(tuningScroll);
            GUILayout.Label("Handling settings");
            var s = player.Settings;
            s.Steering = Slider("Low-speed steering", s.Steering, 12, 52);
            s.FastSteering = Slider("High-speed steering", s.FastSteering, 3, 28);
            s.Torque = Slider("Drive torque", s.Torque, 480, 2600);
            s.Brake = Slider("Brake torque", s.Brake, 800, 5400);
            s.Grip = Slider("Tire grip", s.Grip, .4f, 2.3f);
            s.GrassTorque = Slider("Grass drive torque multiplier", s.GrassTorque, .15f, .8f);
            s.GrassGrip = Slider("Grass grip multiplier", s.GrassGrip, .25f, .9f);
            s.GrassSpeed = Slider("Grass speed threshold (m/s)", s.GrassSpeed, 5, 20);
            s.Spring = Slider("Spring rate", s.Spring, 18000, 63000);
            s.Damper = Slider("Damper rate", s.Damper, 1000, 9000);
            s.Travel = Slider("Suspension travel", s.Travel, .10f, .41f);
            s.ChaseDistance = Slider("Camera distance", s.ChaseDistance, 3, 12);
            s.ChaseHeight = Slider("Camera height", s.ChaseHeight, .5f, 6);
            s.CameraResponse = Slider("Camera response", s.CameraResponse, 2, 18);
            s.FieldOfView = Slider("Camera field of view", s.FieldOfView, 45, 100);
            player.ApplySuspension();
            if (GUILayout.Button("Export tuning JSON")) tuningStatus = player.SaveTuning();
            if (GUILayout.Button("Reset defaults")) { player.Settings = new Handling(); player.ApplySuspension(); }
            GUILayout.Label(tuningStatus);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static float Slider(string label, float value, float minimum, float maximum)
        {
            GUILayout.Label(label + "   " + value.ToString("0.##"));
            return GUILayout.HorizontalSlider(value, minimum, maximum);
        }

        private void DebugPanel(Rect bounds)
        {
            GUI.Box(bounds, "");
            GUILayout.BeginArea(new Rect(bounds.x + 10, bounds.y + 6, bounds.width - 20, bounds.height - 12));
            trafficDebugScroll = GUILayout.BeginScrollView(trafficDebugScroll);
            GUILayout.Label(worldSummary);
            GUILayout.Label(bridge.PursuitStatus);
            bridge.PursuitSeconds = Slider("Pursuit seconds", bridge.PursuitSeconds, 1, 120);
            GUILayout.Label(traffic.FleetSummary);
            FleetPanel(traffic.Fleet);
            ParkingPanel();
            GUILayout.Label(connectivitySummary);
            GUILayout.Space(6);
            GUILayout.Label("TRAFFIC DIAGNOSTICS   tick " + traffic.Tick + "   NPCs " + traffic.Active);
            if (graph.IsBreakwater)
                GUILayout.Label($"Active road {traffic.CountedRoadActive}   Parked {traffic.ParkedCount}   Pending {traffic.PendingDepartures}");
            GUILayout.Label("Player lane " + bridge.PlayerLane + "   Director events " + director.Events.Count);
            var nearby = traffic.Drivers.FirstOrDefault(car => car.Lane == bridge.PlayerLane);
            if (nearby != null)
            {
                GUILayout.Label($"NPC {nearby.Id} to {nearby.Destination} via lane {nearby.Next}");
                if (nearby.HeadOnResponse != null) GUILayout.Label(nearby.HeadOnResponse);
                if (!string.IsNullOrEmpty(nearby.Maneuver)) GUILayout.Label(nearby.Maneuver);
                GUILayout.Label(nearby.StoppedTicks == 0 ? nearby.Decision :
                    $"{nearby.StopReason} ({nearby.StoppedTicks * Traffic.Dt:F1}s), blocker {nearby.BlockingId}");
            }
            CrossingPanel();
            paused = GUILayout.Toggle(paused, "Pause traffic");
            if (GUILayout.Button("Step traffic tick")) { paused = true; step = true; }
            timeScale = Slider("Tick speed", timeScale, .25f, 3);
            GUILayout.Label(gps.HasEta
                ? $"ETA to work   Actual model {gps.ActualEta:F1}s   Reported {gps.Eta:F1}s"
                : "ETA to work unavailable");
            if (gps.ReportedTraffic is { } report)
                GUILayout.Label($"{gps.ReportingProviderName}   Sample age {(traffic.Tick - report.SourceTick) * Traffic.Dt:F2}s");
            GUILayout.Label($"Offer provenance   {routeOffers.Provenance}");
            bool enabledNow = GUILayout.Toggle(director.Enabled, "Inconvenience director   F9 powers");
            if (enabledNow != director.Enabled) director.Command("Enable", value: enabledNow ? 1 : 0);
            int pressure = Mathf.RoundToInt(Slider("Director intensity", director.Intensity, 0, 100));
            if (pressure != director.Intensity) director.Command("Intensity", value: pressure);
            if (GUILayout.Button("Trigger eligible event"))
                director.Command("Trigger", "*");
            foreach (var item in director.Events.Skip(Math.Max(0, director.Events.Count - 3)))
                GUILayout.Label(item.ToString());
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", GUILayout.Width(34));
            seedEntry = GUILayout.TextField(seedEntry, 10);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Empty")) Restart(false, 0);
            if (GUILayout.Button($"Light {lightDemand}")) Restart(false, lightDemand);
            if (GUILayout.Button($"Normal {normalDemand}")) Restart(false, normalDemand);
            if (GUILayout.Button($"Heavy {heavyDemand}")) Restart(false, heavyDemand);
            GUILayout.EndHorizontal();
            normalDemand = Mathf.RoundToInt(Slider("Normal target (restart)", normalDemand, 80, 10000));
            heavyDemand = Mathf.RoundToInt(Slider("Heavy target (restart)", heavyDemand, 350, 10000));
            corridorDemand = Slider("Corridor concentration", corridorDemand, .1f, 1);
            traffic.CorridorDemand = corridorDemand;
            recoveryPenalty = Slider("Recovery penalty (seconds)", recoveryPenalty, 0, 60);
            int freeway = traffic.Drivers.Count(car => graph.Lanes[car.Lane].Freeway);
            int displaced = traffic.Drivers.Count(car => car.Displaced);
            int stopped = traffic.Drivers.Count(car => !car.Displaced && car.StoppedTicks > 20);
            GUILayout.Label($"Freeway {freeway}  Surface {traffic.Active - freeway}");
            GUILayout.Label($"Moving {traffic.Active - displaced - stopped}  Stopped {stopped}  Incidents active {displaced}");
            GUILayout.Label($"Completed trips {traffic.CompletedJourneys}  Junctions {traffic.CompletedMovements}");
            GUILayout.Label($"No pavement {bridge.Unsupported}  Elevation {bridge.ElevatedErrors}  Proxy {bridge.ProxyErrors}");
            GUILayout.Label($"Airborne incidents {bridge.AirborneIncidents}  Off-road incidents {bridge.OffRoadIncidents}");
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}


