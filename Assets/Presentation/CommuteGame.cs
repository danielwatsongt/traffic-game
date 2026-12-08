
using System;
using System.Linq;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Commute.Presentation
{
    public sealed class CommuteGame : MonoBehaviour
    {
        public Material MaterialTemplate;
        private RoadNetwork graph;
        private Traffic traffic;
        private TrafficBridge bridge;
        private PlayerCar player;
        private CityGeometry world;
        private Camera view;
        private Navigation gps;
        private NavigationMap navigationMap;
        [SerializeField] private float recoveryPenalty = 15;
        private string recentRecovery;
        private float recoveryNotice;
        private static readonly string[] RouteLabels = { "Arterial", "Freeway", "Backroads" };
        private static float corridorDemand;
        private static int lightDemand, normalDemand, heavyDemand;
        private Director director;
        private CommuteRun run;
        private const float RegionalCommuteDeadline = 15 * 60;
        private float deadline;
        private float tickTime, timeScale = 1;
        private bool debug, paused, step, mapLarge;
        private int routeChoice;
        private string tuningStatus = "";
        private string seedEntry;
        private static int nextSeed;
        private static int nextDemand;
        private static bool provingGround;
        private static Vector3 destination;
        private int seed, demand;
        private bool testing;
        private static int smokePhase;
        private CommuteDriveValidation driveValidation;
        private bool manualDrive;
        private int auditTicks, auditNode, nextAuditReport, auditFrames;
        private Vector3 auditCameraPosition, auditCameraTarget;
        private string auditCaptures;
        private double auditStart;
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

        private static string Argument(string key, string fallback = null)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, key);
            return index >= 0 && index < args.Length - 1 ? args[index + 1] : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBoot()
        {
            nextSeed = 197;
            bool fixture = Environment.GetCommandLineArgs().Any(arg => arg == "-commute-sprint-0" || arg == "-commute-sprint-1");
            lightDemand = fixture ? 100 : 1000;
            nextDemand = normalDemand = fixture ? 300 : 3000;
            heavyDemand = fixture ? 700 : 5000;
            corridorDemand = .78f;
            smokePhase = 0;
            provingGround = Environment.GetCommandLineArgs().Contains("-commute-smoke");
        }

        private void Awake()
        {
            seed = nextSeed;
            string driveRoute = Argument("-commute-drive");
            bool pathRequested = int.TryParse(Argument("-commute-movement"), out int movementIndex);
            bool validateDrive = int.TryParse(driveRoute, out int selected) || pathRequested;
            if (int.TryParse(Argument("-commute-audit"), out int seconds))
                auditTicks = Mathf.Clamp(seconds, 5, 3600) * 20 + 600;
            bool audit = auditTicks > 0;
            demand = (validateDrive || audit) && int.TryParse(Argument("-commute-density"), out int requested)
                ? Mathf.Clamp(requested, 0, 5000) : nextDemand;
            testing = provingGround;
            seedEntry = seed.ToString();
            var definition = Resources.Load<TextAsset>("FirstCommuteWorld");
            bool legacy = Environment.GetCommandLineArgs().Contains("-commute-sprint-0");
            bool sprintOne = Environment.GetCommandLineArgs().Contains("-commute-sprint-1");
            int worldSeed = int.TryParse(Argument("-commute-world-seed"), out int configuredSeed)
                ? configuredSeed : City.DefaultWorldSeed;
            int blocks = int.TryParse(Argument("-commute-city-blocks"), out int configuredBlocks)
                ? Mathf.Clamp(configuredBlocks, 10, 15) : 13;
            float frontage = WorldDensity(Argument("-commute-frontage-density"));
            var generation = System.Diagnostics.Stopwatch.StartNew();
            var city = legacy ? (definition == null ? City.FirstCommute() :
                JsonUtility.FromJson<WorldDefinition>(definition.text).Materialize())
                : sprintOne ? City.BuildingTheCity(worldSeed, blocks, frontage) : City.FreewayRevolution(worldSeed, frontage);
            if (validateDrive && Environment.GetCommandLineArgs().Contains("-commute-reverse"))
                (city.Home, city.Work) = (city.Work, city.Home);
            graph = city.Bake();
            int[] movement = pathRequested && graph.Trips != null && movementIndex >= 0 &&
                movementIndex < graph.Trips.Movements.Length
                ? graph.MovementRoute(graph.Trips.Movements[movementIndex]) : null;
            if (pathRequested && (movement == null || movement.Length < 2))
            {
                Debug.LogError($"Invalid regional movement index {movementIndex}");
                Application.Quit(2);
                enabled = false;
                return;
            }
            var (reachable, returning) = graph.CommuteConnectivity();
            float surfaceKm = Centerline(false), freewayKm = Centerline(true);
            int districts = legacy ? 0 : city.Nodes.Select(node => city.LandUse(node.X, node.Z)).Distinct().Count();
            worldSummary = legacy ? "Sprint 0 world" : city.IsFreewayRevolution ? $"Sprint 2 world | seed {worldSeed} | 6 \u00d7 6 km | {districts} land uses" : $"World seed {worldSeed} | {blocks} blocks per axis | {districts} districts";
            connectivitySummary = $"From home {reachable}/{graph.Nodes.Length} | Return {returning}/{graph.Nodes.Length}";
            worldSummary += $"\n{surfaceKm:F1} km surface | {freewayKm:F1} km freeway | {graph.JunctionCount} junctions";

            float Centerline(bool freeway) => city.Streets.Where(road => road.Freeway == freeway)
                .Sum(road => road.Center.Zip(road.Center.Skip(1), System.Numerics.Vector3.Distance).Sum()) *
                (city.IsFreewayRevolution && freeway ? .0005f : .001f);
            if (MaterialTemplate == null) MaterialTemplate = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            world = new CityGeometry(transform, MaterialTemplate);
            world.Build(city, graph);
            Debug.Log($"{worldSummary} | {connectivitySummary} | generation {generation.ElapsedMilliseconds} ms | " +
                $"{world.ObjectCount} world objects");
            Vector3 testStart = testing ? world.ProvingGround() : default;
            traffic = new Traffic(graph, seed, testing ? 0 : demand) { CorridorDemand = corridorDemand };
            var first = graph.Lanes[movement?[0] ?? graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0]];
            var start = first.At(movement == null ? 13 : Mathf.Max(3, first.Length - 220), out var heading);
            traffic.SpawnExclusion = audit ? null : start;

            traffic.CorridorDemand = corridorDemand;
            gps = new Navigation(graph);
            navigationMap = new NavigationMap(city, graph);
            director = new Director(seed);
            run = new CommuteRun();
            deadline = city.IsFreewayRevolution ? RegionalCommuteDeadline : CommuteRun.Deadline;

            var last = movement == null ? null : graph.Lanes[movement[^1]];
            destination = CityGeometry.Unity(last == null ? graph.Nodes[graph.Work] :
                last.At(Mathf.Min(last.Length - 4, 125), out _));
            player = PlayerCar.Create(testing ? testStart : CityGeometry.Unity(start) + Vector3.up * .92f,
                testing ? Quaternion.LookRotation(Vector3.right) : Quaternion.LookRotation(CityGeometry.Unity(heading)),
                world.Paint, world.Dark);
            player.transform.SetParent(transform, true);
            bridge = new TrafficBridge(traffic, player, world, audit);

            var marker = world.Box("Work destination", destination + Vector3.up * 4 +
                new Vector3(9, 0, 10), new Vector3(1.3f, 8, 1.3f), world.Paint);
            marker.name = "WORK";
            Destroy(marker.GetComponent<Collider>());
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
            var camera = new GameObject("Driver camera");
            camera.transform.SetParent(transform, false);
            view = camera.AddComponent<Camera>();
            camera.AddComponent<AudioListener>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = RenderSettings.fogColor;
            view.farClipPlane = 1700;
            PositionCamera(true);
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
            if (!testing) bridge.WarmUp(600);
            traffic.InitialFill = false;
            if (!audit && !player.PlacementClear(player.Body.position, player.Body.rotation) && !player.RecoverToGround())
                throw new InvalidOperationException("No clear supported position for the commuter");
            PositionCamera(true);
            if (validateDrive || audit)
            {
                routeChoice = Mathf.Clamp(selected, 0, RouteLabels.Length - 1);
                director.Enabled = !audit && Environment.GetCommandLineArgs().Contains("-commute-director");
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
            if (Environment.GetCommandLineArgs().Contains("-commute-smoke"))
                StartCoroutine(StandaloneSmoke());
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
                : traffic.Active >= 280 && bridge.PlayerLane >= 0 && gps.Routes.Length == 3 && run.Elapsed > 2;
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
            Restart(false, 300);
        }

        private void FixedUpdate()
        {
            if (!manualDrive) StepSimulation(Time.fixedDeltaTime);
        }

        private void StepSimulation(float dt)
        {
            driveValidation?.Step(gps, value => mapLarge = value, Recover, dt);
            player.PhysicsStep();
            bridge.PhysicsStep();
            if (!paused) tickTime += dt * timeScale;
            while (step || tickTime >= Traffic.Dt)
            {
                if (step) step = false; else tickTime -= Traffic.Dt;
                bridge.Tick();
                if (auditTicks > 0) AuditTraffic();
                else if (debug) bridge.AuditTrajectories();
                world.UpdateSignals(traffic);
                gps.Match(CityGeometry.Numeric(player.Body.position), CityGeometry.Numeric(player.Body.rotation * Vector3.forward));
                int lane = gps.MatchedLane;
                gps.Update(traffic, lane, gps.Remaining, routeChoice);
                var route = gps.Routes.Length == 0 ? Array.Empty<int>() : gps.Routes[routeChoice];
                if (!testing)
                {
                    director.Step(traffic, bridge.PlayerLane, route, deadline - run.Elapsed);
                    run.Step(Traffic.Dt, (player.Body.position - destination).sqrMagnitude < 21 * 21, player.Speed);
                }
            }
        }

        private void AuditTraffic()
        {
            bridge.AuditTrajectories();
            int tick = traffic.Tick;
            if (!string.IsNullOrEmpty(auditCaptures) && tick is 700 or 710 or 720 or 730 or 740)
            {
                Directory.CreateDirectory(auditCaptures);
                captures.Enqueue((Path.Combine(auditCaptures, $"node-{auditNode}-{tick}.png"), false));
            }
            if (tick < nextAuditReport && tick < auditTicks) return;
            nextAuditReport += 12000;
            var frameTimes = auditFrameTimes.Take(Math.Min(auditFrames, auditFrameTimes.Length)).ToArray();
            Array.Sort(frameTimes);
            float p95 = frameTimes.Length == 0 ? 0 : frameTimes[(int)(frameTimes.Length * .95f)];
            int freeway = traffic.Drivers.Count(car => graph.Lanes[car.Lane].Freeway);
            int stopped = traffic.Drivers.Count(car => car.StoppedTicks > 20);
            var queues = traffic.Drivers.Where(car => car.StoppedTicks > 20).GroupBy(car => car.StopReason)
                .Select(group => $"{group.Key}={group.Count()}");
            long managed = GC.GetTotalMemory(false) / 1048576;
            Debug.Log($"AUDIT seconds={(tick - 600) * Traffic.Dt:F1} active={traffic.Active} visible={bridge.Visible} " +
                $"freeway={freeway} surface={traffic.Active - freeway} stopped={stopped} " +
                $"maxStop={traffic.Drivers.Select(car => car.StoppedTicks).DefaultIfEmpty().Max() * Traffic.Dt:F1} " +
                $"journeys={traffic.CompletedJourneys} unsupported={bridge.Unsupported} " +
                $"elevationErrors={bridge.ElevatedErrors} maxElevation={bridge.MaximumElevationError:F3} " +
                $"proxyErrors={bridge.ProxyErrors} visibleRemovals={bridge.VisibleRemovals} maxProxyError={bridge.MaximumProxyError:F3} " +
                $"incidents={traffic.Incidents} airborne={bridge.AirborneIncidents} offRoad={bridge.OffRoadIncidents} " +
                $"frameP95ms={p95:F2} managedMiB={managed} wallSeconds={RealSeconds() - auditStart:F1} " +
                $"queues=[{string.Join(", ", queues)}] extended={traffic.ExtendedTrips} repairs={traffic.RouteRepairs} {bridge.LifecycleSummary}");
            if (tick >= auditTicks)
                Application.Quit(bridge.Unsupported == 0 && bridge.ElevatedErrors == 0 && bridge.ProxyErrors == 0 &&
                    bridge.VisibleRemovals == 0 ? 0 : 4);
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
            if (driveValidation != null || auditTicks > 0)
            {
                if (auditTicks > 0 && !Application.isBatchMode)
                    auditFrameTimes[auditFrames++ % auditFrameTimes.Length] = Time.unscaledDeltaTime * 1000;
                if (manualDrive) PumpPhysics();
                else driveValidation?.TryQuit(captures.Count == 0);
                return;
            }
            var key = Keyboard.current;
            if (key?.f3Key.wasPressedThisFrame == true || key?.f4Key.wasPressedThisFrame == true) debug = !debug;
            if (key?.mKey.wasPressedThisFrame == true) mapLarge = !mapLarge;
            if (key?.digit1Key.wasPressedThisFrame == true) routeChoice = 0;
            if (key?.digit2Key.wasPressedThisFrame == true) routeChoice = 1;
            if (key?.digit3Key.wasPressedThisFrame == true) routeChoice = 2;
            if (key?.backspaceKey.wasPressedThisFrame == true) Recover();
            if (key?.rKey.wasPressedThisFrame == true && !debug && !player.Tuning) Restart(testing, demand);
            if (key?.escapeKey.wasPressedThisFrame == true)
            {
                if (mapLarge) mapLarge = false;
                else Application.Quit();
            }
        }

        private void LateUpdate()
        {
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
            navigationMap.Composite(pixels, frame.width, frame.height, capture.expanded, gps, traffic,
                routeChoice, player.Body.position, player.transform.forward, destination);
            frame.SetPixels32(pixels);
            File.WriteAllBytes(capture.path, frame.EncodeToPNG());
            Destroy(frame);
        }

        private void OnDestroy()
        {
            if (manualDrive) Physics.simulationMode = SimulationMode.FixedUpdate;
            if (qaTarget != null) { qaTarget.Release(); Destroy(qaTarget); }
            navigationMap?.Dispose();
            world?.Dispose();
        }

        private bool Recover()
        {
            bool success = player.RecoverToGround();
            if (success)
            {
                run.ApplyPenalty(recoveryPenalty);
                PositionCamera(true);
            }
            recentRecovery = success ? $"Recovered ? +{recoveryPenalty:0} s" : "No safe ground nearby";
            recoveryNotice = Time.unscaledTime + 4;
            return success;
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
            nextDemand = newDemand;
            provingGround = testArea;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private void OnGUI()
        {
            if (player == null) return;
            float scale = Mathf.Clamp(Screen.height / 900f, .68f, 1.35f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale, height = Screen.height / scale;
            GUI.Box(new Rect(18, 16, 342, 127), "");
            GUILayout.BeginArea(new Rect(29, 22, 320, 120));
            GUILayout.Label(testing ? "HANDLING PROVING GROUND" : "BE THERE IN FIVE");
            GUILayout.Label(Mathf.RoundToInt(player.Speed * 3.6f) + " km/h   " + Clock(run.Elapsed) +
                " elapsed   " + (run.Elapsed < deadline ? Clock(deadline - run.Elapsed) + " left" : "LATE"));
            GUILayout.Label(RouteLabels[routeChoice] + " ? " + Clock(gps.Eta) + " to work");
            GUILayout.Label(Time.unscaledTime < recoveryNotice ? recentRecovery : gps.Guidance(routeChoice));
            GUILayout.Label("M map   C camera   Backspace recover   F2/F3/F4");
            GUILayout.EndArea();

            float size = mapLarge ? Mathf.Min(600, height - 125) : 242;
            var map = new Rect(width - size - 20, 18, size, size);
            navigationMap.Draw(map, gps, traffic, routeChoice, debug, player.Body.position, player.transform.forward, destination);
            GUILayout.BeginArea(new Rect(map.x, map.yMax + 4, size, 98));
            GUILayout.BeginHorizontal();
            for (int i = 0; i < RouteLabels.Length; i++)
                if (GUILayout.Toggle(routeChoice == i, (i + 1) + " " + RouteLabels[i], GUI.skin.button))
                    routeChoice = i;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(testing ? "Commute" : "Test track")) Restart(!testing, demand);
            if (GUILayout.Button("Restart")) Restart(testing, demand);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            if (!testing && run.Arrival >= 0)
            {
                GUI.Box(new Rect(width * .5f - 150, height - 100, 300, 65),
                    "ARRIVED AT WORK\n" + Clock(run.Arrival) + "   " +
                    (run.Arrival <= deadline ? "On time" : Clock(run.Arrival - deadline) + " late") +
                    "\nKeep driving or press R to start again");
            }
            if (player.Tuning) Tuning(new Rect(18, 152, 305, 660));
            if (debug) DebugPanel(new Rect(370, 16, 380, 730));
        }

        private static string Clock(float seconds) =>
            TimeSpan.FromSeconds(Mathf.Max(0, seconds)).ToString(@"mm\:ss");

        private void Tuning(Rect bounds)
        {
            GUI.Box(bounds, "");
            GUILayout.BeginArea(new Rect(bounds.x + 11, bounds.y + 7, bounds.width - 22, bounds.height - 14));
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
            GUILayout.Label(worldSummary);
            GUILayout.Label(connectivitySummary);
            GUILayout.Space(6);
            GUILayout.Label("TRAFFIC DIAGNOSTICS   tick " + traffic.Tick + "   NPCs " + traffic.Active);
            GUILayout.Label("Player lane " + bridge.PlayerLane + "   Director events " + director.Events.Count);
            var nearby = traffic.Drivers.FirstOrDefault(car => car.Lane == bridge.PlayerLane);
            if (nearby != null)
            {
                GUILayout.Label($"NPC {nearby.Id} to {nearby.Destination} via lane {nearby.Next}");
                GUILayout.Label(nearby.StoppedTicks == 0 ? nearby.Decision :
                    $"{nearby.StopReason} ({nearby.StoppedTicks * Traffic.Dt:F1}s), blocker {nearby.BlockingId}");
            }
            paused = GUILayout.Toggle(paused, "Pause traffic");
            if (GUILayout.Button("Step traffic tick")) { paused = true; step = true; }
            timeScale = Slider("Tick speed", timeScale, .25f, 3);
            gps.Bias = Slider("GPS reporting error", gps.Bias, 0, .55f);
            gps.DelayReports = Mathf.RoundToInt(Slider("GPS lag (two-second samples)", gps.DelayReports, 0, 12));
            director.Enabled = GUILayout.Toggle(director.Enabled, "Inconvenience director");
            director.Probability = Slider("Intervention probability", director.Probability, 0, 1);
            if (GUILayout.Button("Trigger eligible event"))
                director.Step(traffic, bridge.PlayerLane,
                    gps.Routes.Length == 0 ? Array.Empty<int>() : gps.Routes[routeChoice], 300, true);
            foreach (var item in director.Events.Skip(Math.Max(0, director.Events.Count - 3)))
                GUILayout.Label(item);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", GUILayout.Width(34));
            seedEntry = GUILayout.TextField(seedEntry, 10);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Empty")) Restart(false, 0);
            if (GUILayout.Button($"Light {lightDemand}")) Restart(false, lightDemand);
            if (GUILayout.Button($"Medium {normalDemand}")) Restart(false, normalDemand);
            if (GUILayout.Button($"Heavy {heavyDemand}")) Restart(false, heavyDemand);
            GUILayout.EndHorizontal();
            normalDemand = Mathf.RoundToInt(Slider("Medium target (restart)", normalDemand, 80, 5000));
            heavyDemand = Mathf.RoundToInt(Slider("Heavy target (restart)", heavyDemand, 350, 5000));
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
            GUILayout.EndArea();
        }
    }
}


