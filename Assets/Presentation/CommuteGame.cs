
using System;
using System.Linq;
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
        private Director director;
        private CommuteRun run;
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBoot()
        {
            nextSeed = 197;
            nextDemand = 300;
            smokePhase = 0;
            provingGround = Environment.GetCommandLineArgs().Contains("-commute-smoke");
        }

        private void Awake()
        {
            seed = nextSeed;
            demand = nextDemand;
            testing = provingGround;
            seedEntry = seed.ToString();
            var definition = Resources.Load<TextAsset>("FirstCommuteWorld");
            var city = definition == null ? City.FirstCommute() :
                JsonUtility.FromJson<WorldDefinition>(definition.text).Materialize();
            graph = city.Bake();
            if (MaterialTemplate == null) MaterialTemplate = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            world = new CityGeometry(transform, MaterialTemplate);
            world.Build(city, graph);
            Vector3 testStart = world.ProvingGround();
            traffic = new Traffic(graph, seed, testing ? 0 : demand);
            if (!testing)
                for (int tick = 0; tick < 600; tick++) traffic.Step(Array.Empty<Obstacle>());
            gps = new Navigation(graph);
            director = new Director(seed);
            run = new CommuteRun();

            var first = graph.Lanes[graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0]];
            var start = first.At(13, out var heading);
            destination = CityGeometry.Unity(graph.Nodes[graph.Work]);
            player = PlayerCar.Create(testing ? testStart : CityGeometry.Unity(start) + Vector3.up * .92f,
                testing ? Quaternion.LookRotation(Vector3.right) : Quaternion.LookRotation(CityGeometry.Unity(heading)),
                world.Paint, world.Dark);
            player.transform.SetParent(transform, true);
            bridge = new TrafficBridge(traffic, player, world);

            var marker = world.Box("Work destination", destination + Vector3.up * 4 +
                new Vector3(9, 0, 10), new Vector3(1.3f, 8, 1.3f), world.Paint);
            marker.name = "WORK";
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
            RenderSettings.fogStartDistance = 500;
            RenderSettings.fogEndDistance = 700;
            var camera = new GameObject("Driver camera");
            camera.transform.SetParent(transform, false);
            view = camera.AddComponent<Camera>();
            camera.AddComponent<AudioListener>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = RenderSettings.fogColor;
            view.farClipPlane = 1700;
            PositionCamera(true);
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
            bridge.PhysicsStep();
            if (!paused) tickTime += Time.fixedDeltaTime * timeScale;
            while (step || tickTime >= Traffic.Dt)
            {
                if (step) step = false; else tickTime -= Traffic.Dt;
                bridge.Tick();
                world.UpdateSignals(traffic);
                int lane = bridge.PlayerLane;
                float remaining = 0;
                if (lane >= 0)
                {
                    var road = graph.Lanes[lane];
                    remaining = road.Length - road.Project(CityGeometry.Numeric(player.Body.position), out _);
                }
                gps.Update(traffic, lane, remaining, routeChoice);
                var route = gps.Routes.Length == 0 ? Array.Empty<int>() : gps.Routes[routeChoice];
                if (!testing)
                {
                    director.Step(traffic, lane, route, CommuteRun.Deadline - run.Elapsed);
                    run.Step(Traffic.Dt, (player.Body.position - destination).sqrMagnitude < 21 * 21, player.Speed);
                }
            }
        }

        private void Update()
        {
            var key = Keyboard.current;
            if (key?.f3Key.wasPressedThisFrame == true) debug = !debug;
            if (key?.mKey.wasPressedThisFrame == true) mapLarge = !mapLarge;
            if (key?.digit1Key.wasPressedThisFrame == true) routeChoice = 0;
            if (key?.digit2Key.wasPressedThisFrame == true) routeChoice = 1;
            if (key?.digit3Key.wasPressedThisFrame == true) routeChoice = 2;
            if (key?.rKey.wasPressedThisFrame == true && !debug && !player.Tuning) Restart(testing, demand);
            if (key?.escapeKey.wasPressedThisFrame == true)
            {
                if (mapLarge) mapLarge = false;
                else Application.Quit();
            }
        }

        private void LateUpdate() => PositionCamera(false);

        private void OnDestroy() => world?.Dispose();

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
            GUI.Box(new Rect(18, 16, 303, 117), "");
            GUILayout.BeginArea(new Rect(29, 22, 286, 106));
            GUILayout.Label(testing ? "HANDLING PROVING GROUND" : "I'LL BE THERE IN FIVE");
            GUILayout.Label(Mathf.RoundToInt(player.Speed * 3.6f) + " km/h   " + Clock(run.Elapsed) +
                " elapsed   " + (run.Elapsed < CommuteRun.Deadline ? Clock(CommuteRun.Deadline - run.Elapsed) + " left" : "LATE"));
            GUILayout.Label(bridge.PlayerLane < 0 ? "GPS - Finding a nearby road" : "GPS - " + Clock(gps.Eta) + " to work");
            GUILayout.Label("M map   C camera   F2 tuning   F3 debug");
            GUILayout.EndArea();

            float size = mapLarge ? Mathf.Min(600, height - 125) : 242;
            var map = new Rect(width - size - 20, 18, size, size);
            DrawMap(map);
            GUILayout.BeginArea(new Rect(map.x, map.yMax + 4, size, 98));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("1 Fastest")) routeChoice = 0;
            if (GUILayout.Button("2 Freeway")) routeChoice = 1;
            if (GUILayout.Button("3 Backroads")) routeChoice = 2;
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
                    (run.Arrival <= CommuteRun.Deadline ? "On time" : Clock(run.Arrival - CommuteRun.Deadline) + " late") +
                    "\nKeep driving or press R to start again");
            }
            if (player.Tuning) Tuning(new Rect(18, 147, 305, 537));
            if (debug) DebugPanel(new Rect(334, 16, 305, 446));
        }

        private static string Clock(float seconds) =>
            TimeSpan.FromSeconds(Mathf.Max(0, seconds)).ToString(@"mm\:ss");

        private void DrawMap(Rect map)
        {
            GUI.color = new Color(.09f, .13f, .16f, .96f);
            GUI.DrawTexture(map, Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (Event.current.type != EventType.Repaint) return;
            foreach (var lane in graph.Lanes)
            {
                if (!debug && lane.Side != 0) continue;
                float load = debug ? Mathf.Clamp01(traffic.Count(lane.Id) * 24 / lane.Length) :
                    Mathf.Clamp01(gps.Cost(lane.Id) * lane.Speed / lane.Length - 1);
                var color = Color.Lerp(new Color(.38f, .50f, .50f), new Color(.96f, .37f, .27f), load);
                DrawLane(lane, map, color, lane.Freeway ? 2 : 1);
            }
            if (gps.Routes.Length > routeChoice)
                foreach (int id in gps.Routes[routeChoice]) DrawLane(graph.Lanes[id], map, new Color(.33f, .90f, .84f), 2.8f);
            Dot(MapPoint(destination, map), new Color(.99f, .70f, .32f), 8);
            Dot(MapPoint(player.Body.position, map), Color.white, 7);
        }

        private static void DrawLane(Lane lane, Rect map, Color color, float lineWidth)
        {
            int stride = Mathf.Max(1, lane.Points.Length / 18);
            for (int i = 0; i < lane.Points.Length - 1; i += stride)
            {
                var a = MapPoint(CityGeometry.Unity(lane.Points[i]), map);
                var b = MapPoint(CityGeometry.Unity(lane.Points[Math.Min(i + stride, lane.Points.Length - 1)]), map);
                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(Vector2.SignedAngle(Vector2.right, b - a), a);
                GUI.color = color;
                GUI.DrawTexture(new Rect(a.x, a.y - lineWidth / 2, (b - a).magnitude, lineWidth), Texture2D.whiteTexture);
                GUI.matrix = matrix;
                GUI.color = Color.white;
            }
        }

        private static Vector2 MapPoint(Vector3 p, Rect map) => new(
            map.x + Mathf.Clamp01((p.x + City.HalfSize) / (City.HalfSize * 2)) * map.width,
            map.yMax - Mathf.Clamp01((p.z + City.HalfSize) / (City.HalfSize * 2)) * map.height);

        private static void Dot(Vector2 p, Color color, float size)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(p.x - size * .5f, p.y - size * .5f, size, size), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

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
            GUILayout.Label("TRAFFIC DIAGNOSTICS   tick " + traffic.Tick + "   NPCs " + traffic.Active);
            GUILayout.Label("Player lane " + bridge.PlayerLane + "   Director events " + director.Events.Count);
            var nearby = traffic.Drivers.FirstOrDefault(car => car.Lane == bridge.PlayerLane);
            if (nearby != null)
                GUILayout.Label("NPC " + nearby.Id + " to " + nearby.Destination + "  " + nearby.Decision);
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
            if (GUILayout.Button("Normal")) Restart(false, 300);
            if (GUILayout.Button("Heavy")) Restart(false, 700);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}


