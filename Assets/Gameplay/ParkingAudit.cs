using System;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Commute.Gameplay
{
    public static class ParkingAudit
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
                Debug.LogError("PARKING audit failed " + error);
                Application.Quit(7);
            }
        }

        public static void Check(Material template)
        {
            var prior = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var root = new GameObject("Parking impact fixture");
            var geometry = new CityGeometry(root.transform, template);
            var start = new Vector3(0, 500, 0);
            var ground = geometry.Box("Road", start - Vector3.up * .5f, new Vector3(60, 1, 120), geometry.Road);
            ground.layer = 9;
            var a = geometry.AddParkedCar("Curbside car", start, Quaternion.identity, geometry.Paint, 4.25f);
            var b = geometry.AddParkedCar("Driveway car", start + Vector3.forward * 5, Quaternion.identity,
                geometry.Concrete, 4.25f);
            var player = PlayerCar.Create(start + new Vector3(0, .6f, -8), Quaternion.identity, geometry.Paint, geometry.Dark);
            player.transform.SetParent(root.transform);
            player.Scripted = true;
            var points = new[] { new N3(0, 499.9f, -50), new N3(0, 499.9f, 50) };
            var lane = new Lane(0, 0, 1, 0, -1, 0, points, 3.5f, 10, false);
            var graph = new RoadNetwork(points, new[] { lane }, new[] { Control.Stop, Control.Stop }, 0, 1);
            var traffic = new Traffic(graph, 197, 0);
            var bridge = new TrafficBridge(traffic, player, geometry);
            try
            {
                Physics.SyncTransforms();
                var parkedA = a.position;
                var parkedB = b.position;
                for (int i = 0; i < 50; i++) Physics.Simulate(.02f);
                if (geometry.DisplacedParking.Count != 0 || Vector3.Distance(a.position, parkedA) > .01f ||
                    Vector3.Distance(b.position, parkedB) > .01f)
                    throw new InvalidOperationException("Untouched parking moved");
                player.Body.linearVelocity = Vector3.forward * 20;
                for (int i = 0; i < 32; i++) Physics.Simulate(.02f);
                float distanceA = a.position.z - parkedA.z;
                float distanceB = b.position.z - parkedB.z;
                if (distanceA < .4f || distanceB < .1f || geometry.DisplacedParking.Count != 2)
                    throw new InvalidOperationException($"No chain impact A={distanceA} B={distanceB}");
                player.Teleport(start + Vector3.right * 24, Quaternion.identity);
                player.Body.isKinematic = true;
                for (int i = 0; i < 250; i++) Physics.Simulate(.02f);
                bridge.Tick();
                if (traffic.PhysicalFootprints.Count != 3 || traffic.Drivers.Count != 0 ||
                    a.position.z < parkedA.z + .4f || b.position.z < parkedB.z + .1f)
                    throw new InvalidOperationException("Displaced parking lost its footprint or became an active driver");

                var driver = new Driver { Lane = 0, Along = 36, Destination = 1,
                    Route = Array.Empty<int>(), Desired = 1, Speed = 4, Headway = 1.1f };
                traffic.Drivers.Add(driver);
                for (int i = 0; i < 180; i++)
                {
                    bridge.Tick();
                    bridge.PhysicsStep();
                    Physics.Simulate(.02f);
                }
                if (driver.Speed > .1f || driver.Along > 50 + a.position.z - 4)
                    throw new InvalidOperationException("NPC drove through displaced parking");
                bridge.Dispose();
                bridge = new TrafficBridge(new Traffic(graph, 197, 0), player, geometry);
                if (geometry.DisplacedParking.Count != 0 || Vector3.Distance(a.position, parkedA) > .01f ||
                    Vector3.Distance(b.position, parkedB) > .01f || a.linearVelocity.sqrMagnitude > .001f)
                    throw new InvalidOperationException("Same-world restart failed to reset parking");
                Debug.Log($"PARKING audit chain A={distanceA:F2}m B={distanceB:F2}m stopped={driver.StoppedTicks} ticks reset passed");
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
