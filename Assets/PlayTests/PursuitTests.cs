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
