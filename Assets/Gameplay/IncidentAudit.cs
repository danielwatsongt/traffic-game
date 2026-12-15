using System;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Commute.Gameplay
{
    public static class IncidentAudit
    {
        public static void Run(Material template)
        {
            try
            {
                Check(template);
                Application.Quit(0);
            }
            catch (Exception error)
            {
                Debug.LogError("INCIDENT audit failed " + error);
                Application.Quit(6);
            }
        }

        public static void Check(Material template)
        {
            var prior = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var root = new GameObject("Incident fixture");
            var geometry = new CityGeometry(root.transform, template);
            var start = new Vector3(0, 500, 0);
            var ground = geometry.Box("Road", start - Vector3.up * .5f, new Vector3(60, 1, 120), geometry.Road);
            ground.layer = 9;
            var player = PlayerCar.Create(start + new Vector3(0, .6f, -5), Quaternion.identity, geometry.Paint, geometry.Dark);
            player.transform.SetParent(root.transform);
            player.Scripted = true;
            var points = new[] { new N3(0, 499.9f, -50), new N3(0, 499.9f, 50) };
            var lane = new Lane(0, 0, 1, 0, -1, 0, points, 3.5f, 10, false);
            var graph = new RoadNetwork(points, new[] { lane }, new[] { Control.Stop, Control.Stop }, 0, 1);
            var traffic = new Traffic(graph, 197, 0);
            var driver = new Driver { Lane = 0, Along = 50, Destination = 1, Route = Array.Empty<int>(), Desired = 1 };
            traffic.Drivers.Add(driver);
            var bridge = new TrafficBridge(traffic, player, geometry) { TraceManeuvers = true };
            try
            {
                bridge.RefreshAfterTeleport();
                var body = root.transform.GetComponentInChildren<TrafficCollisionRelay>().GetComponent<Rigidbody>();
                player.Body.linearVelocity = Vector3.forward * 14;
                for (int i = 0; i < 10; i++)
                {
                    bridge.PhysicsStep();
                    Physics.Simulate(.02f);
                }
                if (!driver.Displaced || body.isKinematic || body.linearVelocity.magnitude < .1f)
                    throw new InvalidOperationException("Impact did not transfer momentum");
                player.Teleport(start - Vector3.forward * 25, Quaternion.identity);
                player.Body.isKinematic = true;

                // Fix the post-contact pose for a repeatable obstacle course.
                var pose = start + new Vector3(1.6f, .54f, 0);
                var rotation = Quaternion.Euler(0, 42, 0);
                body.position = pose;
                body.rotation = rotation;
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                var front = geometry.Box("Stopped queue", pose + rotation * Vector3.forward * 2.5f,
                    new Vector3(5, 2, .25f), geometry.Concrete);
                var rear = geometry.Box("Follower", pose - rotation * Vector3.forward * 2.5f,
                    new Vector3(5, 2, .25f), geometry.Concrete);
                front.transform.rotation = rear.transform.rotation = rotation;
                Physics.SyncTransforms();
                int ticks = 0;
                void Step()
                {
                    bridge.PhysicsStep();
                    if (ticks++ % 5 is 0 or 3) bridge.Tick();
                    Physics.Simulate(.02f);
                }
                for (int i = 0; i < 350; i++) Step();
                if (!driver.Displaced || Vector3.Distance(body.position, pose) > .1f ||
                    Quaternion.Angle(body.rotation, rotation) > 2 || traffic.PhysicalFootprints.Count < 2)
                    throw new InvalidOperationException("Boxed vehicle moved or stopped blocking");
                rear.gameObject.SetActive(false);
                bool reverse = false, forward = false;
                float maxSlip = 0;
                for (int i = 0; i < 1800 && driver.Displaced; i++)
                {
                    var p = body.position;
                    var r = body.rotation;
                    Step();
                    if (!driver.Displaced) break;
                    var move = body.position - p;
                    var distance = Vector3.Dot(move, r * Vector3.forward);
                    maxSlip = Mathf.Max(maxSlip, Mathf.Abs(Vector3.Dot(move, r * Vector3.right)));
                    if (distance < -.005f) reverse = true;
                    if (reverse && distance > .005f) forward = true;
                    if (i == 200) front.gameObject.SetActive(false);
                }
                Debug.Log($"INCIDENT audit reverse={reverse} forward={forward} rejoined={!driver.Displaced} fixedSteps={ticks} " +
                    $"maxLateralStep={maxSlip:F4} position={body.position:F2} heading={body.rotation.eulerAngles.y:F1}");
                if (!reverse || !forward || driver.Displaced || traffic.Recoveries != 1 || maxSlip > .004f ||
                    Mathf.Abs(body.position.x) > .13f || Vector3.Angle(body.rotation * Vector3.forward, Vector3.forward) > 3.5f)
                    throw new InvalidOperationException("No controlled multi-point recovery");
            }
            finally
            {
                bridge.Dispose();
                geometry.Dispose();
                root.SetActive(false);
                Object.Destroy(root);
                Physics.simulationMode = prior;
            }
        }
    }
}
