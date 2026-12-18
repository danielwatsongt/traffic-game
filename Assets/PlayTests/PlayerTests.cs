
using System.Collections;
using System.Linq;
using Commute.Gameplay;
using Commute.Simulation;
using Commute.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Commute.Tests
{
    public sealed class PlayerTests
    {
        private static IEnumerator BeginDrive()
        {
            yield return new WaitUntil(() => Object.FindAnyObjectByType<CommuteGame>() is { Ready: true });
            Assert.That(Object.FindAnyObjectByType<CommuteGame>().StartCommute(), Is.True);
        }

        [UnityTest]
        public IEnumerator SetupFreezesWorldAndAppliesOnlyFinalChoicesBeforeTickOne()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return new WaitUntil(() => Object.FindAnyObjectByType<CommuteGame>()?.Setup != null);
            var game = Object.FindAnyObjectByType<CommuteGame>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            T Field<T>(string name) => (T)typeof(CommuteGame).GetField(name, flags).GetValue(game);
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(Field<Camera>("view").cullingMask, Is.Zero);
            Assert.That(game.StartCommute(), Is.False);

            var setup = game.Setup;
            setup.Route = 1;
            setup.Seed = "311";
            setup.Population = "1000";
            setup.Preview.Command("Intensity", value: 0);
            setup.Preview.Command("Intensity", value: 100);
            setup.Preview.Command("Unlimited", value: 1);
            setup.Preview.Command("Cooldown", value: 1);
            setup.Preview.Command("Relief", value: 1);
            setup.Preview.Command("Solo", "signal");
            yield return new WaitUntil(() => game.Ready);
            var stale = Field<Traffic>("traffic");
            Assert.That(stale.Target, Is.EqualTo(1000));
            setup.Seed = "197";
            setup.Population = "3000";
            Assert.That(game.Ready, Is.False);
            Assert.That(game.StartCommute(), Is.False);
            yield return new WaitUntil(() => game.Ready);
            var traffic = Field<Traffic>("traffic");
            var director = Field<GodDirector>("director");
            var run = Field<CommuteRun>("run");
            var body = Object.FindAnyObjectByType<PlayerCar>().Body;
            var position = body.position;
            int filled = traffic.Tick;
            for (int i = 0; i < 5; ++i) yield return null;
            Assert.That(traffic, Is.Not.SameAs(stale));
            Assert.That(traffic.Tick, Is.EqualTo(filled));
            Assert.That(traffic.Target, Is.EqualTo(3000));
            Assert.That(run.Elapsed, Is.Zero);
            Assert.That(body.position, Is.EqualTo(position));
            Assert.That(director.Events, Is.Empty);
            Assert.That(game.StartCommute(), Is.True);
            Assert.That(game.StartCommute(), Is.False);
            Assert.That(Field<Camera>("view").cullingMask, Is.Not.Zero);
            Assert.That(Time.timeScale, Is.EqualTo(1));
            Assert.That(Field<Navigation>("gps").Preference, Is.EqualTo(RoutePreference.Freeway));
            Assert.That(director.Tick, Is.Zero);
            Assert.That(director.StartTick, Is.EqualTo(filled));
            Assert.That(director.Seed, Is.EqualTo(197));
            Assert.That(director.Intensity, Is.EqualTo(100));
            Assert.That(director.Unlimited && director.IgnoreCooldown && director.IgnoreRelief, Is.True);
            Assert.That(director.Overrides, Is.True);
            Assert.That(director.Powers.All(p => p.Percent == (p.Id == "signal" ? 100 : 0)), Is.True);
            Assert.That(director.Events.All(e => e.Tick == 0), Is.True);
            Assert.That(director.Events.Count(e => e.Text.StartsWith("Intensity|")), Is.EqualTo(1));
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Assert.That(director.Tick, Is.Positive);
            Assert.That(run.Elapsed, Is.Positive);
        }

        [UnityTest]
        public IEnumerator WrongWayRampChecksTheLiveCameraAndRoadDeck()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var player = Object.FindAnyObjectByType<PlayerCar>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var traffic = (Traffic)typeof(CommuteGame).GetField("traffic", flags).GetValue(game);
            var camera = (Camera)typeof(CommuteGame).GetField("view", flags).GetValue(game);
            var ramp = traffic.Network.Lanes.Single(l => l.Name == "D4 A northeast on-ramp");
            var point = ramp.At(ramp.Length - 12, out var tangent);
            var forward = -CityGeometry.Unity(tangent);
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var body = player.Body;
            var start = body.position;
            var position = camera.transform.position;
            var rotation = camera.transform.rotation;
            try
            {
                body.position = CityGeometry.Unity(point) + Vector3.up * .4f;
                camera.transform.SetPositionAndRotation(body.position + Vector3.up * 3 - forward * 5,
                    Quaternion.LookRotation(forward));
                Physics.SyncTransforms();
                var visible = ramp.At(ramp.Length - 100, out var heading);
                Assert.That(traffic.OutsideCamera(visible), Is.False);
                Assert.That(traffic.CarOccluded(visible, heading), Is.False, "Visible ramp falsely hidden");
                int hidden = 0;
                foreach (int id in traffic.Network.Incoming[ramp.From])
                {
                    var source = traffic.Network.Lanes[id];
                    if (!traffic.Network.AllowsMovement(id, ramp.Id)) continue;
                    for (float back = 52; back < source.Length - 7; back += 20)
                    {
                        var p = source.At(source.Length - back, out var h);
                        if (traffic.CarOccluded(p, h)) hidden++;
                    }
                }
                Debug.Log($"D4 occluded feeder stations looking up the ramp: {hidden}");
                camera.transform.rotation = Quaternion.LookRotation(-right);
                Assert.That(traffic.OutsideCamera(visible), Is.True);
            }
            finally
            {
                body.position = start;
                camera.transform.SetPositionAndRotation(position, rotation);
                Physics.SyncTransforms();
            }
        }

        [UnityTest]
        public IEnumerator CattleTakeAnImpulseAndWalkBack()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var car = Object.FindAnyObjectByType<PlayerCar>();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var traffic = (Traffic)typeof(CommuteGame).GetField("traffic",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(game);
            traffic.NaturalWalkers = false;
            var herd = traffic.Walkers.Single(w => w.Site.Kind == CrossingKind.Herd);
            var cows = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)
                .Where(b => b.name == "Herd" || b.name == "Pasture cow").ToArray();
            Assert.That(cows.Count(b => b.name == "Herd"), Is.EqualTo(herd.Count - 1));
            Assert.That(cows.Any(b => b.name == "Pasture cow"));
            foreach (var body in cows)
            {
                Assert.That(body.isKinematic, Is.False);
                Assert.That(body.mass, Is.EqualTo(car.Body.mass));
            }
            var cow = cows.First(b => b.name == "Herd");
            Assert.That(herd.Walking, Is.False);
            Vector3 start = cow.position;
            var side = cow.rotation * Vector3.right;
            var bumper = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bumper.transform.SetPositionAndRotation(start + Vector3.up - side * 1.6f, Quaternion.LookRotation(side));
            var incoming = bumper.AddComponent<Rigidbody>();
            incoming.mass = car.Body.mass;
            incoming.useGravity = false;
            incoming.linearVelocity = side * 9;
            float prior = 0, peak = 0;
            for (int i = 0; i < 260; i++)
            {
                yield return new WaitForFixedUpdate();
                if (i == 10) Object.Destroy(bumper);
                float moved = Vector3.Dot(cow.position - start, side);
                Assert.That(Mathf.Abs(moved - prior), Is.LessThan(.4f), "Cow snapped");
                peak = Mathf.Max(moved, peak);
                prior = moved;
            }
            Assert.That(peak, Is.GreaterThan(.6f), "No collision response");
            Assert.That(Mathf.Abs(prior), Is.LessThan(.4f), "Cow did not return");
        }

        [UnityTest]
        public IEnumerator RoadSignsKeepTheirGlyphsWhenRuntimeTextChanges()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var signs = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => r.name == "WORK / PARKING lettering" || r.name.StartsWith("CLOVERLEAF TRANSFERS") && r.name.EndsWith(" lettering")).ToArray();
            Assert.That(signs.Any(r => r.name.StartsWith("WORK")), Is.True);
            Assert.That(signs.Any(r => r.name.StartsWith("CLOVERLEAF")), Is.True);
            var atlas = signs[0].sharedMaterial.mainTexture;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.That(atlas, Is.Not.SameAs(font.material.mainTexture));
            font.RequestCharactersInTexture("BIGDAWG B SAFE U MAD SENDIT", 72, FontStyle.Normal);
            yield return null;
            foreach (var sign in signs)
            {
                Assert.That(sign.sharedMaterial.mainTexture, Is.SameAs(atlas));
                Assert.That(sign.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(32));
            }
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var camera = new GameObject("Sign check").AddComponent<Camera>();
            camera.enabled = false;
            var image = new Texture2D(640, 160, TextureFormat.RGB24, false);
            var target = RenderTexture.GetTemporary(640, 160, 24);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.fieldOfView = 24;
                foreach (var sign in signs.GroupBy(s => s.name).Select(g => g.First()))
                {
                    var pose = sign.transform;
                    bool work = sign.name.StartsWith("WORK");
                    camera.transform.SetPositionAndRotation(pose.position - pose.forward * (work ? 5 : 4.8f), pose.rotation);
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 640, 160), 0, 0);
                    System.IO.File.WriteAllBytes(work ? "Logs/work-sign.png" : "Logs/freeway-sign.png", image.EncodeToPNG());
                    Assert.That(image.GetPixels32().Count(p => p.r > 235 && p.g > 235 && p.b > 235), Is.GreaterThan(250));
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
                Object.Destroy(camera.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator RegionalHudKeyboardControlsReachTheLiveGame()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var car = Object.FindAnyObjectByType<PlayerCar>();
            const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var type = typeof(CommuteGame);
            var gps = (Navigation)type.GetField("gps", members).GetValue(game);
            var traffic = (Traffic)type.GetField("traffic", members).GetValue(game);
            var map = type.GetField("mapLarge", members);
            var diagnostics = type.GetField("diagnostics", members);
            using var input = new TestKeyboard();
            try
            {
                Key[] selections = { Key.Digit1, Key.Digit2, Key.Digit3 };
                for (int i = 0; i < selections.Length; i++)
                {
                    yield return input.Press(selections[i]);
                    Assert.That(gps.Preference, Is.EqualTo((RoutePreference)i));
                    Assert.That(gps.ActiveRoute, Is.Not.Null);
                    Assert.That(gps.UpcomingManeuver, Is.Not.Null);
                }

                yield return input.Press(Key.Escape);
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(diagnostics.GetValue(game), Is.False);
                int held = traffic.Tick;
                yield return input.Press(Key.M);
                Assert.That(map.GetValue(game), Is.False);
                Assert.That(traffic.Tick, Is.EqualTo(held));
                yield return input.Press(Key.Escape);
                Assert.That(Time.timeScale, Is.EqualTo(1));
                yield return input.Press(Key.M);
                Assert.That(map.GetValue(game), Is.True);
                yield return input.Press(Key.Escape);
                Assert.That(map.GetValue(game), Is.False);
                yield return input.Press(Key.F2);
                Assert.That(car.Tuning, Is.True);
                yield return input.Press(Key.F2);
                Assert.That(car.Tuning, Is.False);
                var rail = type.GetField("showRail", members);
                Assert.That(traffic.Rail, Is.Not.Null);
                yield return input.Press(Key.F10);
                Assert.That(rail.GetValue(game), Is.True);
                Assert.That(traffic.Rail.PendingFreightDirection, Is.Zero);
                yield return input.Press(Key.F3);
                Assert.That(rail.GetValue(game), Is.False);
                Assert.That(type.GetField("debug", members).GetValue(game), Is.True);
                yield return input.Press(Key.F4);
                Assert.That(diagnostics.GetValue(game), Is.True);
                Assert.That(type.GetField("debug", members).GetValue(game), Is.False);
                yield return input.Press(Key.F5);
                Assert.That(Time.timeScale, Is.Zero);
                int tick = traffic.Tick;
                var inspected = type.GetField("inspectedNpc", members);
                inspected.SetValue(game, int.MaxValue);
                yield return input.Press(Key.F6);
                Assert.That(inspected.GetValue(game), Is.Not.EqualTo(int.MaxValue));
                Assert.That(traffic.Tick, Is.EqualTo(tick));
                yield return input.Press(Key.F5);
                Assert.That(Time.timeScale, Is.EqualTo(1));
            }
            finally
            {
                Time.timeScale = 1;
            }
        }

        private sealed class TestKeyboard : System.IDisposable
        {
            private readonly InputSettings settings = InputSystem.settings;
            private readonly InputSettings.BackgroundBehavior previousBackground;
            private readonly InputSettings.EditorInputBehaviorInPlayMode previousEditorInput;
            private readonly Keyboard keyboard;

            public TestKeyboard()
            {
                previousBackground = settings.backgroundBehavior;
                previousEditorInput = settings.editorInputBehaviorInPlayMode;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
            }

            public IEnumerator Press(Key key)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                Assert.That(keyboard[key].isPressed, Is.True, $"Input System did not process {key}");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }

            public void Dispose()
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = previousEditorInput;
                settings.backgroundBehavior = previousBackground;
            }
        }

        [UnityTest]
        public IEnumerator JunctionTourVisitsEveryJunctionWhileTrafficIsHeld()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var player = Object.FindAnyObjectByType<PlayerCar>();
            const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var type = typeof(CommuteGame);
            var graph = (RoadNetwork)type.GetField("graph", members).GetValue(game);
            var traffic = (Traffic)type.GetField("traffic", members).GetValue(game);
            var gps = (Navigation)type.GetField("gps", members).GetValue(game);
            var nodes = (int[])type.GetField("debugJunctions", members).GetValue(game);
            var cursor = type.GetField("junctionCursor", members);
            var blocked = type.GetField("junctionJumpBlocked", members);
            var jump = type.GetMethod("JumpToJunction", members);
            var hold = type.GetMethod("ToggleDiagnosticsHold", members);
            Assert.That(nodes.Length, Is.EqualTo(graph.JunctionCount));
            Assert.That(nodes.Length, Is.GreaterThan(0));
            Assert.That(gps.Status, Is.EqualTo(NavigationStatus.EnRoute));
            type.GetMethod("SelectRoute", members).Invoke(game, new object[] { 2 });
            int tick = traffic.Tick;
            int population = traffic.Active;
            var repro = type.GetMethod("ReproduceStartup", members);
            var reproArgs = new[] { "-commute-repro-at", "0", "-commute-teleport", "0,500,0,90", "-commute-repro-hold" };
            Assert.That(repro.Invoke(game, new object[] { reproArgs }), Is.EqualTo(true));
            try
            {
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(gps.Status, Is.EqualTo(NavigationStatus.NoRoadMatch));
                Assert.That(gps.ActiveRoute, Is.Null);
                Assert.That(gps.RemainingTripMeters, Is.Null);
                Assert.That(gps.UpcomingManeuver, Is.Null);
                int start = (int)type.GetMethod("NearestDebugJunction", members).Invoke(game, null);
                int routed = 0;
                for (int offset = 1; offset <= nodes.Length; offset++)
                {
                    jump.Invoke(game, new object[] { 1 });
                    int expected = (start + offset) % nodes.Length;
                    Assert.That(cursor.GetValue(game), Is.EqualTo(expected));
                    Assert.That(blocked.GetValue(game), Is.False, $"Junction {nodes[expected]}");
                    Assert.That(Vector3.Distance(player.Body.position, CityGeometry.Unity(graph.Nodes[nodes[expected]])),
                        Is.LessThan(255), $"Junction {nodes[expected]}");
                    Assert.That(player.Speed, Is.Zero);
                    Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Backroads));
                    Assert.That(gps.MatchedLane, Is.GreaterThanOrEqualTo(0));
                    if (gps.ActiveRoute is { } route)
                    {
                        routed++;
                        Assert.That(gps.Status, Is.EqualTo(NavigationStatus.EnRoute));
                        Assert.That(route.Legs[0].EntryLane, Is.EqualTo(gps.MatchedLane));
                        Assert.That(gps.UpcomingManeuver, Is.Not.Null);
                    }
                    else
                    {
                        Assert.That(gps.Status, Is.EqualTo(NavigationStatus.FindingRoute));
                        Assert.That(gps.HasEta, Is.False);
                        Assert.That(gps.UpcomingManeuver, Is.Null);
                        Assert.That(gps.FollowingManeuver, Is.Null);
                        Assert.That(gps.RemainingTripMeters, Is.Null);
                    }
                }
                Assert.That(routed, Is.GreaterThan(0));
                jump.Invoke(game, new object[] { -1 });
                Assert.That(cursor.GetValue(game), Is.EqualTo((start + nodes.Length - 1) % nodes.Length));
                Assert.That(traffic.Tick, Is.EqualTo(tick));
                Assert.That(traffic.Active, Is.EqualTo(population));
            }
            finally
            {
                hold.Invoke(game, null);
            }
        }

        [UnityTest]
        public IEnumerator BakedRoadsAndJunctionsHavePhysicalSupportAtLaneMouths()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            yield return new WaitForFixedUpdate();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var graph = (RoadNetwork)typeof(CommuteGame)
                .GetField("graph", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(game);
            foreach (var lane in graph.Lanes)
            {
                AssertSupport(lane.At(0, out _), $"lane {lane.Id} start");
                AssertSupport(lane.At(lane.Length - .4f, out _), $"lane {lane.Id} end");
                for (float along = 3; along < lane.Length; along += 13)
                {
                    var point = lane.At(along, out var roadHeading);
                    string label = $"lane {lane.Id} at {along}";
                    AssertClearance(point, roadHeading, label);
                    AssertSupport(point, label);
                }
                foreach (int outgoing in graph.LegalMovements[lane.Id])
                {
                    if (graph.Lanes[outgoing].To == lane.From) continue;
                    var movement = graph.Movement(lane.Id, outgoing);
                    for (int fraction = 1; fraction < 8; fraction++)
                    {
                        var point = movement.At(movement.Length * fraction / 8, out var forward);
                        AssertSupport(point, $"movement {lane.Id}->{outgoing}");
                        AssertClearance(point, forward, $"movement {lane.Id}->{outgoing}");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator ReportedBridgeJunctionHasPhysicalGuardrail()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            Physics.SyncTransforms();

            AssertRail(new Vector3(-2050.014f, 65.65f, -1880.559f), 142.53f, 9.5f, 10.5f);
            AssertRail(new Vector3(-1718.172f, 43.25f, -1949.195f), 145.27f, 16, 17);
            AssertRail(new Vector3(-1985.243f, 37.45f, 26.513f), 359.69f, 10.5f, 16);
            AssertRail(new Vector3(-1706.006f, 26.05f, 527.837f), 307.45f, 4, 9);

            var abovePatch = new Vector3(-2087.5044f, 47, -611.8573f);
            Assert.That(Physics.Raycast(abovePatch, Vector3.down, out var pavement, 12, 1 << 9), Is.True);
            Assert.That(Physics.Raycast(abovePatch, Vector3.down, out var grass, 12, 1 << 8), Is.True);
            Assert.That(grass.point.y, Is.LessThan(pavement.point.y - .02f));

            static void AssertRail(Vector3 origin, float heading, float minimum, float maximum)
            {
                var forward = Quaternion.Euler(0, heading, 0) * Vector3.forward;
                var rail = Physics.RaycastAll(origin, forward, maximum)
                    .FirstOrDefault(hit => hit.collider.name == "Deck guardrail");
                Assert.That(rail.collider, Is.Not.Null, $"Missing rail ahead of {origin}");
                Assert.That(rail.distance, Is.InRange(minimum, maximum));
            }
        }

        [UnityTest]
        public IEnumerator SurfaceRoadEdgesAllowPhysicalDepartureAndReturn()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            typeof(CommuteGame).GetMethod("Restart", members).Invoke(game, new object[] { false, 0 });
            yield return BeginDrive();
            yield return null;
            var geometry = typeof(CommuteGame).GetField("world", members).GetValue(game);
            var city = (City)typeof(CityGeometry).GetField("city", members).GetValue(geometry);
            var car = Object.FindAnyObjectByType<PlayerCar>();
            car.Scripted = true;
            var samples = city.Streets.Where(road => !road.Elevated && !road.Freeway &&
                road.Pavement.Length > 10 && road.Class != RoadClass.Ramp)
                .SelectMany(road => Enumerable.Range(4, road.Pavement.Length - 8).Select(i =>
                {
                    var a = CityGeometry.Unity(road.Pavement[i] - road.Pavement[i - 3]).normalized;
                    var b = CityGeometry.Unity(road.Pavement[i + 3] - road.Pavement[i]).normalized;
                    return (road, i, grade: Mathf.Abs((a.y + b.y) * .5f), bend: Vector3.Angle(a, b));
                })).ToArray();
            var cases = new[]
            {
                samples.Where(x => !x.road.Shared).OrderBy(x => x.grade + x.bend * .005f),
                samples.Where(x => !x.road.Shared).OrderBy(x => Mathf.Abs(x.grade - .06f)),
                samples.Where(x => !x.road.Shared).OrderByDescending(x => x.bend),
                samples.Where(x => x.road.Shared).OrderBy(x => Mathf.Abs(x.grade - .025f))
            };
            var mode = Physics.simulationMode;
            game.enabled = false;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                foreach (var group in cases)
                {
                    bool exercised = false;
                    foreach (var sample in group.Take(160))
                    {
                        var center = CityGeometry.Unity(sample.road.Pavement[sample.i]);
                        var right = CityGeometry.Unity(City.Right(sample.road.Pavement, sample.i));
                        float half = sample.road.HalfPavement;
                        if (!ClearCrossing(right) || !ClearCrossing(-right)) continue;
                        foreach (int side in new[] { -1, 1 })
                        {
                            var outward = right * side;
                            var inner = center + outward * (half - 2.5f);
                            Assert.That(Place(inner, outward), Is.True);
                            var label = $"road {sample.road.From}->{sample.road.To}, sample {sample.i}, side {side}";
                            Assert.That(DrivePast(outward, half + 3.6f), Is.True, label + " leaving");
                            var outer = center + outward * (half + 4.6f);
                            Assert.That(Place(outer, -outward), Is.True, label);
                            bool returned = DrivePast(-outward, -(half - 1.8f));
                            if (!returned)
                            {
                                var heights = Enumerable.Range(0, 19).Select(i =>
                                {
                                    float offset = half - 2.5f + i * .5f;
                                    return Ground(center + outward * offset, out var hit)
                                        ? $"{offset:F1}={hit.point.y - center.y:F2}/{hit.collider.gameObject.layer}"
                                        : $"{offset:F1}=none";
                                });
                                Assert.Fail(label + $" returning: lateral {Vector3.Dot(car.Body.position - center, outward):F2}, " +
                                    $"speed {car.Speed:F2}, profile {string.Join(", ", heights)}");
                            }
                        }
                        exercised = true;
                        break;

                        bool ClearCrossing(Vector3 outward)
                        {
                            for (float offset = half - 3; offset <= half + 6; offset += 1)
                            {
                                var point = center + outward * offset;
                                if (!Ground(point, out var ground) ||
                                    Physics.CheckSphere(ground.point + Vector3.up * .8f, .8f, ~PlayerCar.GroundLayers,
                                        QueryTriggerInteraction.Ignore)) return false;
                            }
                            return true;
                        }

                        bool DrivePast(Vector3 axis, float distance)
                        {
                            car.DriveForSmokeTest(.72f, 0, 0);
                            for (int step = 0; step < 260; step++)
                            {
                                car.PhysicsStep();
                                Physics.Simulate(.02f);
                                if (Vector3.Dot(car.Body.position - center, axis) > distance) return true;
                            }
                            return false;
                        }
                    }
                    Assert.That(exercised, Is.True, "No clear road-edge fixture found");
                }
            }
            finally
            {
                Physics.simulationMode = mode;
                game.enabled = true;
            }

            bool Place(Vector3 point, Vector3 forward)
            {
                if (!Ground(point, out var ground)) return false;
                var rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, ground.normal), ground.normal);
                car.transform.SetPositionAndRotation(ground.point + Vector3.up * .62f, rotation);
                car.Body.position = car.transform.position;
                car.Body.rotation = rotation;
                car.Body.linearVelocity = car.Body.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
                return true;
            }

            static bool Ground(Vector3 point, out RaycastHit hit) =>
                Physics.Raycast(point + Vector3.up * 2.2f, Vector3.down, out hit, 4.4f, PlayerCar.GroundLayers);
        }

        [UnityTest]
        public IEnumerator RecoveryUsesSupportedRoadLevelAndChargesOnlyOnSuccess()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            typeof(CommuteGame).GetMethod("Restart", members).Invoke(game, new object[] { false, 0 });
            yield return BeginDrive();
            yield return null;
            var recovery = typeof(CommuteGame).GetMethod("Recover", members);
            var run = (CommuteRun)typeof(CommuteGame).GetField("run", members).GetValue(game);
            var graph = (RoadNetwork)typeof(CommuteGame).GetField("graph", members).GetValue(game);
            var gps = (Navigation)typeof(CommuteGame).GetField("gps", members).GetValue(game);
            var geometry = typeof(CommuteGame).GetField("world", members).GetValue(game);
            var city = (City)typeof(CityGeometry).GetField("city", members).GetValue(geometry);
            var car = Object.FindAnyObjectByType<PlayerCar>();
            var homeRoad = city.Streets.First(street => street.From == city.Home);
            var steep = graph.Lanes.Where(lane => !lane.Freeway && lane.Class != RoadClass.Ramp)
                .OrderByDescending(lane => Mathf.Abs(lane.Points[^1].Y - lane.Points[0].Y) / lane.Length).First();
            var freeway = graph.Lanes.First(lane => lane.Freeway && lane.Length > 100 &&
                lane.Id == graph.OutsideLane[lane.Id]);
            var bridge = graph.Lanes.Where(lane => !lane.Freeway && lane.Class != RoadClass.Ramp &&
                    city.Streets[lane.Road].Elevated)
                .Select(lane => (lane, sample: lane.At(lane.Length * .5f, out _)))
                .OrderByDescending(pair => pair.sample.Y - city.GroundAt(pair.sample.X, pair.sample.Z)).First();

            int station = homeRoad.Pavement.Length / 2;
            var surface = CityGeometry.Unity(homeRoad.Pavement[station]);
            var right = CityGeometry.Unity(City.Right(homeRoad.Pavement, station));
            var steepPoint = CityGeometry.Unity(steep.At(steep.Length * .55f, out _));
            var freewayPoint = CityGeometry.Unity(freeway.At(freeway.Length * .4f, out var forward));
            var shoulder = Vector3.Cross(Vector3.up, CityGeometry.Unity(forward)).normalized * (freeway.Width * .55f);

            var priorMode = Physics.simulationMode;
            game.enabled = false;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                Check(surface + right * (homeRoad.HalfPavement + 3.5f), "grass");
                Check(surface + right * (homeRoad.HalfPavement + 1), "sidewalk");
                Check(surface + right * (homeRoad.HalfPavement - .12f), "pavement edge");
                Check(steepPoint, "steep grade");
                Check(freewayPoint + shoulder, "freeway shoulder");
                Check(CityGeometry.Unity(bridge.lane.At(bridge.lane.Length * .22f, out _)), "bridge approach");

                var blocker = new GameObject("Blocked recovery fixture");
                try
                {
                    blocker.AddComponent<BoxCollider>().size = new Vector3(18000, 360, 18000);
                    Physics.SyncTransforms();
                    float elapsed = run.Elapsed;
                    Assert.That(recovery.Invoke(game, null), Is.EqualTo(false));
                    Assert.That(run.Elapsed, Is.EqualTo(elapsed));
                }
                finally { Object.Destroy(blocker); }
            }
            finally
            {
                Physics.simulationMode = priorMode;
                game.enabled = true;
            }

            void Check(Vector3 position, string label)
            {
                Assert.That(Physics.Raycast(position + Vector3.up * 2, Vector3.down, out var hit, 4,
                    PlayerCar.GroundLayers), Is.True, label);
                var before = hit.point + Vector3.up * .55f;
                car.transform.SetPositionAndRotation(before, Quaternion.LookRotation(right));
                car.Body.position = before;
                car.Body.rotation = car.transform.rotation;
                car.Body.linearVelocity = Vector3.zero;
                car.Body.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
                float elapsed = run.Elapsed;
                Assert.That(recovery.Invoke(game, null), Is.EqualTo(true), label);
                Assert.That(run.Elapsed, Is.EqualTo(elapsed + 15), label);
                Assert.That(gps.MatchedLane, Is.GreaterThanOrEqualTo(0), label);
                Assert.That(gps.ActiveRoute.Legs[0].EntryLane, Is.EqualTo(gps.MatchedLane), label);
                Assert.That(gps.RemainingTripMeters, Is.GreaterThan(0), label);
                Vector3 placed = car.Body.position;
                Assert.That(Mathf.Abs(placed.y - before.y), Is.LessThan(3.5f), label);
                Assert.That(Vector3.Distance(before, placed), Is.LessThan(35), label);
                car.Scripted = true;
                car.DriveForSmokeTest(.6f, 0, 0);
                for (int i = 0; i < 65; i++)
                {
                    car.PhysicsStep();
                    Physics.Simulate(.02f);
                }
                Assert.That(Vector3.Distance(placed, car.Body.position), Is.GreaterThan(.55f), label);
            }
        }

        private static void AssertSupport(System.Numerics.Vector3 point, string name)
        {
            var start = CityGeometry.Unity(point) + Vector3.up * 1.6f;
            Assert.That(Physics.Raycast(start, Vector3.down, out var hit, 3.2f, (1 << 8) | (1 << 9)), Is.True, name);
            Assert.That(hit.collider.gameObject.layer, Is.EqualTo(9), name + " has terrain above the pavement");
            Assert.That(Mathf.Abs(hit.point.y - point.Y - City.RoadHeight), Is.LessThan(.85f), name);
        }

        private static readonly Collider[] Nearby = new Collider[24];

        private static void AssertClearance(System.Numerics.Vector3 point, System.Numerics.Vector3 forward, string name)
        {
            var position = CityGeometry.Unity(point) + Vector3.up * 1.10f;
            var direction = CityGeometry.Unity(forward);
            int hit = Physics.OverlapBoxNonAlloc(position, new Vector3(.8f, .45f, .65f), Nearby,
                Quaternion.LookRotation(direction), ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hit; i++)
                Assert.That(Nearby[i].attachedRigidbody, Is.Not.Null, name + " obstructed by " + Nearby[i].name);
        }

        [Test]
        public void BrakeLightsFollowPedalAndResetOnTeleport()
        {
            var paint = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var car = PlayerCar.Create(Vector3.up * 200, Quaternion.identity, paint, paint);
            try
            {
                var lamps = car.transform.Find("Brake lamps").GetComponent<Renderer>();
                var dark = lamps.sharedMaterial;
                car.DriveForSmokeTest(0, 1, 0);
                car.PhysicsStep();
                Assert.That(lamps.sharedMaterial.color.r, Is.GreaterThan(dark.color.r));
                car.DriveForSmokeTest(1, 0, 0);
                car.PhysicsStep();
                Assert.That(lamps.sharedMaterial, Is.SameAs(dark));
                car.DriveForSmokeTest(0, 1, 0);
                car.PhysicsStep();
                car.Teleport(Vector3.up * 202, Quaternion.identity);
                Assert.That(lamps.sharedMaterial, Is.SameAs(dark));
            }
            finally
            {
                Object.Destroy(car.gameObject);
                Object.Destroy(paint);
            }
        }

        [UnityTest]
        public IEnumerator FullThrottleCoversLessGroundOnGrassAndSidewalks()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var paint = new Material(shader);
            var asphalt = MakeSurface(0, 9);
            var grass = MakeSurface(30, 8);
            var sidewalk = MakeSurface(60, PlayerCar.SidewalkLayer);
            var pavedCar = PlayerCar.Create(new Vector3(0, 200.7f, -120), Quaternion.identity, paint, paint);
            var grassCar = PlayerCar.Create(new Vector3(30, 200.7f, -120), Quaternion.identity, paint, paint);
            var sidewalkCar = PlayerCar.Create(new Vector3(60, 200.7f, -120), Quaternion.identity, paint, paint);
            try
            {
                foreach (var car in new[] { pavedCar, grassCar, sidewalkCar })
                {
                    car.Settings = new Handling();
                    car.ApplySuspension();
                    car.Scripted = true;
                    car.DriveForSmokeTest(1, 0, 0);
                }
                for (int i = 0; i < 650; i++)
                {
                    pavedCar.PhysicsStep();
                    grassCar.PhysicsStep();
                    sidewalkCar.PhysicsStep();
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(grassCar.TiresOnGrass, Is.EqualTo(4));
                Assert.That(pavedCar.TiresOnGrass, Is.Zero);
                Assert.That(sidewalkCar.Speed, Is.LessThan(pavedCar.Speed * .82f));
                Assert.That(sidewalkCar.Speed, Is.GreaterThan(grassCar.Speed));
                Assert.That(grassCar.Speed, Is.LessThan(pavedCar.Speed * .6f));
                Assert.That(grassCar.Body.position.z + 120, Is.LessThan((pavedCar.Body.position.z + 120) * .65f));
            }
            finally
            {
                Object.Destroy(pavedCar.gameObject);
                Object.Destroy(grassCar.gameObject);
                Object.Destroy(sidewalkCar.gameObject);
                Object.Destroy(sidewalk);
                Object.Destroy(asphalt);
                Object.Destroy(grass);
                Object.Destroy(paint);
            }

            static GameObject MakeSurface(float x, int layer)
            {
                var surface = new GameObject("Surface handling fixture") { layer = layer };
                surface.transform.position = new Vector3(x, 199.5f, 0);
                surface.AddComponent<BoxCollider>().size = new Vector3(14, 1, 600);
                return surface;
            }
        }

        [UnityTest]
        public IEnumerator HeavyCommutesRestartAndRecoverWithOccupiedPreferredPose()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.NonPublic;
            var demand = typeof(CommuteGame).GetField("nextDemand", flags);
            var seed = typeof(CommuteGame).GetField("nextSeed", flags);
            var previousDemand = demand.GetValue(null);
            var previousSeed = seed.GetValue(null);
            try
            {
                yield return SceneManager.LoadSceneAsync(0);
                yield return BeginDrive();
                var game = Object.FindAnyObjectByType<CommuteGame>();
                const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic;
                var restart = typeof(CommuteGame).GetMethod("Restart", members);
                var recover = typeof(CommuteGame).GetMethod("Recover", members);
                var graph = typeof(CommuteGame).GetField("graph", members);
                var originalGraph = graph.GetValue(game);
                foreach (int target in new[] { 3000, 5000 })
                foreach (int trafficSeed in new[] { 23, 197, 812 })
                {
                    typeof(CommuteGame).GetField("seedEntry", members).SetValue(game, trafficSeed.ToString());
                    restart.Invoke(game, new object[] { false, target });
                    yield return BeginDrive();
                    yield return null;
                    Assert.That(graph.GetValue(game), Is.SameAs(originalGraph));
                    var car = Object.FindAnyObjectByType<PlayerCar>();
                    var traffic = (Traffic)typeof(CommuteGame).GetField("traffic",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(game);
                    string label = $"target={target} seed={trafficSeed} active={traffic.Active}";
                    Assert.That(traffic.Target, Is.EqualTo(target), label);
                    Assert.That(traffic.Active, Is.GreaterThan(2800), label);
                    for (int i = 0; i < 5; i++)
                    {
                        Assert.That(car.PlacementClear(car.Body.position, car.Body.rotation), Is.True, label);
                        yield return new WaitForFixedUpdate();
                    }

                    var occupied = car.Body.position;
                    var blocker = new GameObject("Occupied recovery pose");
                    try
                    {
                        blocker.transform.SetPositionAndRotation(occupied + Vector3.up * .4f, car.Body.rotation);
                        blocker.AddComponent<BoxCollider>().size = new Vector3(1.85f, 1.08f, Traffic.CarLength);
                        blocker.AddComponent<Rigidbody>().isKinematic = true;
                        Assert.That(car.PlacementClear(occupied, car.Body.rotation), Is.False, label);
                        Assert.That((bool)recover.Invoke(game, null), Is.True, label);
                        Assert.That(Vector3.Distance(occupied, car.Body.position), Is.GreaterThan(1.8f), label);
                        Assert.That(car.PlacementClear(car.Body.position, car.Body.rotation), Is.True, label);
                        car.Scripted = true;
                        car.DriveForSmokeTest(.5f, 0, 0);
                        var recovered = car.Body.position;
                        for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                        Assert.That(Vector3.Distance(recovered, car.Body.position), Is.GreaterThan(.6f), label);
                    }
                    finally { Object.Destroy(blocker); }
                }
            }
            finally
            {
                demand.SetValue(null, previousDemand);
                seed.SetValue(null, previousSeed);
            }
        }

        [UnityTest]
        public IEnumerator RouteOfferResponseKeepsDrivingActive()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var car = Object.FindAnyObjectByType<PlayerCar>();
            var offers = DrivingOfferFixture();
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var offerField = typeof(CommuteGame).GetField("routeOffers", fields);
            var original = offerField.GetValue(game);
            using var input = new TestKeyboard();
            try
            {
                offerField.SetValue(game, offers);
                car.Scripted = true;
                car.DriveForSmokeTest(.7f, 0, 0);
                Vector3 initial = car.Body.position;
                for (int i = 0; i < 75; i++) yield return new WaitForFixedUpdate();
                Assert.That(offers.Pending, Is.Not.Null);
                Assert.That(Vector3.Distance(initial, car.Body.position), Is.GreaterThan(.5f));

                var beforeDecline = car.Body.position;
                yield return input.Press(Key.F8);
                Assert.That(offers.Pending, Is.Null);
                Assert.That(offers.Provenance, Does.Contain("Declined"));
                for (int i = 0; i < 35; i++) yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(beforeDecline, car.Body.position), Is.GreaterThan(1));

                offers = DrivingOfferFixture();
                offerField.SetValue(game, offers);
                yield return input.Press(Key.F7);
                Assert.That(offers.Pending, Is.Null);
                Assert.That(offers.Provenance, Does.Contain("Accepted"));
            }
            finally
            {
                offerField.SetValue(game, original);
                car.Scripted = false;
            }
        }

        private static RouteOffers DrivingOfferFixture()
        {
            var nodes = new[]
            {
                new System.Numerics.Vector3(0, 0, 0), new System.Numerics.Vector3(120, 0, 0),
                new System.Numerics.Vector3(240, 0, 0), new System.Numerics.Vector3(180, 0, 70)
            };
            Lane Connect(int id, int from, int to)
            {
                var direction = System.Numerics.Vector3.Normalize(nodes[to] - nodes[from]);
                return new Lane(id, from, to, id, -1, 0,
                    new[] { nodes[from] + direction * 5, nodes[to] - direction * 5 }, 4, 10, false);
            }
            var graph = new RoadNetwork(nodes,
                new[] { Connect(0, 0, 1), Connect(1, 1, 2), Connect(2, 1, 3), Connect(3, 3, 2) },
                Enumerable.Repeat(Control.Priority, nodes.Length).ToArray(), 0, 2);
            var traffic = new Traffic(graph, 671, 0);
            var gps = new Navigation(graph, new DrivingOfferReport());
            gps.Update(traffic, 0, 100, 0);
            for (int i = 0; i < 40; i++) traffic.Step(System.Array.Empty<Obstacle>());
            gps.Update(traffic, 0, 100, 0);
            var offers = new RouteOffers(gps, expiry: 60);
            offers.Update(Time.unscaledTimeAsDouble, 0);
            Assert.That(offers.Pending, Is.Not.Null);
            return offers;
        }

        private sealed class DrivingOfferReport : ITrafficReportingProvider
        {
            public string Name => "Driving offer fixture";
            public TrafficSample Report(TrafficSample sample) => sample.SourceTick == 0 ? sample :
                sample.WithCosts((id, lane) => lane.CostSeconds + (id == 1 ? 60 : 0));
        }

        [UnityTest]
        public IEnumerator SceneRestartsAndPlayerRespondsToThrottle()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return BeginDrive();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var car = Object.FindAnyObjectByType<PlayerCar>();
            Assert.That(game, Is.Not.Null);
            Assert.That(car, Is.Not.Null);
            car.Scripted = true;
            car.DriveForSmokeTest(.7f, 0, .18f);
            Vector3 initial = car.Body.position;
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Distance(initial, car.Body.position), Is.GreaterThan(4));
            Assert.That(Mathf.Abs(car.Body.position.y - initial.y), Is.LessThan(6));

            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var graph = typeof(CommuteGame).GetField("graph", fields);
            var world = typeof(CommuteGame).GetField("world", fields);
            var initialGraph = graph.GetValue(game);
            var initialWorld = world.GetValue(game);
            var navigation = typeof(CommuteGame).GetField("gps", fields);
            var routeOffers = typeof(CommuteGame).GetField("routeOffers", fields);
            typeof(CommuteGame).GetMethod("SelectRoute", fields).Invoke(game, new object[] { 1 });
            routeOffers.SetValue(game, DrivingOfferFixture());
            for (int i = 0; i < 3; i++)
            {
                var oldGps = (Navigation)navigation.GetValue(game);
                var oldOffers = (RouteOffers)routeOffers.GetValue(game);
                typeof(CommuteGame).GetMethod("Restart", fields).Invoke(game, new object[] { false, 300 });
                yield return BeginDrive();
                var gps = (Navigation)navigation.GetValue(game);
                var offers = (RouteOffers)routeOffers.GetValue(game);
                Assert.That(gps, Is.Not.SameAs(oldGps));
                Assert.That(offers, Is.Not.SameAs(oldOffers));
                Assert.That(offers.Pending, Is.Null);
                Assert.That(offers.Provenance, Is.EqualTo("None"));
                Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Freeway));
                Assert.That(gps.Status, Is.EqualTo(NavigationStatus.EnRoute));
                Assert.That(gps.UpcomingManeuver, Is.Not.Null);
                yield return null;
                Assert.That(graph.GetValue(game), Is.SameAs(initialGraph));
                Assert.That(world.GetValue(game), Is.SameAs(initialWorld));
                Assert.That(Object.FindObjectsByType<PlayerCar>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
            }
            var restarted = Object.FindAnyObjectByType<PlayerCar>();
            Assert.That(restarted, Is.Not.Null);
            Assert.That(restarted.Scripted, Is.False);
            Assert.That(Vector3.Distance(initial, restarted.Body.position), Is.LessThan(2));

            var finalGps = (Navigation)navigation.GetValue(game);
            var run = (CommuteRun)typeof(CommuteGame).GetField("run", fields).GetValue(game);
            var work = (Vector3)typeof(CommuteGame).GetField("destination",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
            var step = typeof(CommuteGame).GetField("step", fields);
            var simulate = typeof(CommuteGame).GetMethod("StepSimulation", fields);
            restarted.Teleport(work + Vector3.up, Quaternion.identity);
            restarted.Body.linearVelocity = Vector3.forward * 10;
            step.SetValue(game, true);
            simulate.Invoke(game, new object[] { 0f });
            Assert.That(run.Arrival, Is.LessThan(0));
            restarted.Body.linearVelocity = Vector3.zero;
            step.SetValue(game, true);
            simulate.Invoke(game, new object[] { 0f });
            Assert.That(run.Arrival, Is.LessThan(0), "Stopping at the work entrance cannot finish the commute");
            float searchStart = run.Elapsed;
            var traffic = (Traffic)typeof(CommuteGame).GetField("traffic", fields).GetValue(game);
            var lot = traffic.Lot;
            int free = lot.FreeBay();
            Assert.That(free, Is.GreaterThanOrEqualTo(0));
            var point = CityGeometry.Unity(lot.Site.World(lot.Site.Bay(free)));
            Assert.That(Physics.Raycast(point + Vector3.up * 2, Vector3.down, out var support, 3, 1 << 9), Is.True);
            Assert.That(support.point.y, Is.EqualTo(point.y).Within(.05f));
            restarted.Teleport(point + Vector3.up * .32f, Quaternion.LookRotation(-CityGeometry.Unity(lot.Site.Into)));
            restarted.Scripted = true;
            restarted.DriveForSmokeTest(0, 1, 0);
            for (int tick = 0; tick < 20; tick++) yield return new WaitForFixedUpdate();
            Assert.That(run.Arrival, Is.LessThan(0), "Hold through dwell");
            for (int tick = 0; tick < 120 && run.Arrival < 0; tick++) yield return new WaitForFixedUpdate();
            Assert.That(run.Arrival, Is.GreaterThanOrEqualTo(searchStart + lot.Dwell));
            Assert.That(lot.PlayerBay, Is.EqualTo(free));
            Assert.That(finalGps.Status, Is.EqualTo(NavigationStatus.Arrived));
            Assert.That(finalGps.ActiveRoute, Is.Null);
            Assert.That(finalGps.RemainingTripMeters, Is.Zero);
        }
    }
}

