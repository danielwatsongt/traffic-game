using System.Linq;
using Commute.Gameplay;
using Commute.Simulation;
using NUnit.Framework;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Tests
{
    public sealed class PursuitTests
    {
        [Test]
        public void NamedPlatesReadLeftToRightFromBehind()
        {
            var root = new GameObject("Plate fixture");
            var template = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var geometry = new CityGeometry(root.transform, template);
            var traffic = new Traffic(City.FirstCommute().Bake(), 197, 0);
            var player = PlayerCar.Create(Vector3.up * 500, Quaternion.identity, geometry.Paint, geometry.Dark);
            player.transform.SetParent(root.transform);
            var bridge = new TrafficBridge(traffic, player, geometry, observeOnly: true);
            var camera = new GameObject("Rear view").AddComponent<Camera>();
            camera.transform.SetParent(root.transform);
            camera.gameObject.AddComponent<Light>().type = LightType.Directional;
            camera.enabled = false;
            var target = RenderTexture.GetTemporary(640, 160, 24);
            var previous = RenderTexture.active;
            var image = new Texture2D(640, 160, TextureFormat.RGB24, false);
            try
            {
                var lane = traffic.Network.Lanes.OrderByDescending(l => l.Length).First();
                bridge.ObservationCenter = CityGeometry.Unity(lane.At(50, out _));
                foreach (var profile in Roster.Ordinary.Append(Roster.Zach))
                    traffic.Drivers.Add(new Driver { Id = traffic.Active + 1, Lane = lane.Id,
                        Along = 15 + 10 * traffic.Active, Kind = profile.Kind, Character = profile, Route = System.Array.Empty<int>() });
                bridge.WarmUp(0);
                var labels = root.GetComponentsInChildren<TextMesh>().Where(t => t.name == "Plate lettering").ToArray();
                CollectionAssert.AreEquivalent(traffic.Drivers.Select(d => d.Character.Plate), labels.Select(t => t.text));
                foreach (var label in labels)
                {
                    var vehicle = label.transform.parent;
                    camera.transform.SetPositionAndRotation(label.transform.position - vehicle.forward * 2, vehicle.rotation);
                    var left = camera.WorldToViewportPoint(label.transform.TransformPoint(Vector3.left));
                    var right = camera.WorldToViewportPoint(label.transform.TransformPoint(Vector3.right));
                    Assert.That(right.x, Is.GreaterThan(left.x), label.text);
                    if (label.text != "LIVLAF" || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                        continue;
                    camera.targetTexture = target;
                    camera.farClipPlane = 3;
                    camera.fieldOfView = 8;
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 640, 160), 0, 0);
                    System.IO.File.WriteAllBytes("Logs/rear-plate.png", image.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
                bridge.Dispose();
                geometry.Dispose();
                Object.Destroy(root);
                Object.Destroy(template);
            }
        }

        [Test]
        public void DebugOnlyDriverClosesDistancePhysicallyAndTimesOut()
        {
            Assert.IsFalse(Roster.Ordinary.Contains(Roster.Zach));
            Assert.IsFalse(new DirectorSuite(197).Director.Powers.Any(p => p.Id == "zach"));
            var prior = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var root = new GameObject("Pursuit fixture");
            var template = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var geometry = new CityGeometry(root.transform, template);
            var start = new Vector3(0, 500, 0);
            var ground = geometry.Box("Road", start - Vector3.up * .5f, new Vector3(60, 1, 320), geometry.Road);
            ground.layer = 9;
            var player = PlayerCar.Create(start + Vector3.up * .6f, Quaternion.identity, geometry.Paint, geometry.Dark);
            player.transform.SetParent(root.transform);
            player.Body.isKinematic = true;
            var eye = new GameObject("Driver");
            eye.transform.SetParent(root.transform);
            eye.transform.position = start + Vector3.up * 2;
            var camera = eye.AddComponent<Camera>();
            camera.enabled = false;
            var points = new[] { new N3(0, 499.9f, -145), new N3(0, 499.9f, 35), new N3(0, 499.9f, 145) };
            Lane Lane(int i) => new(i, i, i + 1, i, -1, 0, new[] { points[i], points[i+1] }, 3.5f, 14, false);
            var graph = new RoadNetwork(points, new[] { Lane(0), Lane(1) },
                new[] { Control.Stop, Control.Priority, Control.Stop }, 0, 2);
            var traffic = new Traffic(graph, 197, 1);
            traffic.ConfigureFleet(197);
            var bridge = new TrafficBridge(traffic, player, geometry) { PursuitSeconds = 4 };
            try
            {
                Physics.SyncTransforms();
                Assert.IsTrue(bridge.StartPursuit(camera), bridge.PursuitStatus);
                Assert.IsFalse(bridge.StartPursuit(camera));
                Assert.IsTrue(traffic.Character("zach").Displaced);
                var body = root.GetComponentInChildren<TrafficCollisionRelay>().GetComponent<Rigidbody>();
                float initial = Vector3.Distance(body.position, player.Body.position);
                Assert.Greater(initial, 50);
                for (int i = 0; i < 210; ++i)
                {
                    var before = body.position;
                    bridge.PhysicsStep();
                    if (i % 5 is 0 or 3) bridge.Tick();
                    Physics.Simulate(.02f);
                    Assert.Less(Vector3.Distance(before, body.position), .9f);
                }
                Assert.IsFalse(bridge.Pursuing);
                Assert.Less(Vector3.Distance(body.position, player.Body.position), initial - 20);
                Assert.AreEqual(1, traffic.Active);
            }
            finally
            {
                bridge.Dispose();
                geometry.Dispose();
                root.SetActive(false);
                Object.Destroy(root);
                Object.Destroy(template);
                Physics.simulationMode = prior;
            }
        }
    }
}
