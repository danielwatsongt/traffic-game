using System;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        // -commute-lot-check exercises the production surfaces, colliders, NPC
        // bridge and finish path. Only this opt-in audit places the player.
        private void WorkplaceAudit()
        {
            var prior = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var lot = traffic.Lot ?? throw new InvalidOperationException("Missing workplace");
                var site = lot.Site;
                director.Command("Enable", value: 0);
                player.Scripted = true;
                player.DriveForSmokeTest(0, 1, 0);
                Physics.SyncTransforms();
                var forward = Quaternion.LookRotation(CityGeometry.Unity(site.Into));
                int samples = 0;
                Vector3 Check(float x, float z, Quaternion orientation, bool vacant)
                {
                    var point = CityGeometry.Unity(site.World(x, z));
                    if (!Physics.Raycast(point + Vector3.up * 2, Vector3.down, out var ground, 3, 1 << 9) ||
                        Mathf.Abs(ground.point.y - point.y) > .12f)
                        throw new InvalidOperationException($"Missing pavement x={x} z={z} point={point} ground={ground.point}");
                    if (vacant)
                        foreach (var hit in Physics.OverlapBox(point + Vector3.up * .85f,
                            new Vector3(1, .66f, 2.1f), orientation, ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore))
                            if (hit.attachedRigidbody != player.Body && hit.name != "Employee garage shutter")
                                throw new InvalidOperationException($"Blocked by {hit.name} at x={x} z={z}");
                    samples++;
                    return point;
                }
                for (int z = 0; z <= 26; z++) Check(0, z, forward, true);
                if (graph.IsBreakwater)
                {
                    var drive = world.MarketApproach;
                    if (drive.Count < 2) throw new InvalidOperationException("No Market entrance");
                    for (int i = drive.Count - 1; i >= 0; i--)
                    {
                        var point = drive[i];
                        var heading = Quaternion.LookRotation(i == 0 ? drive[0] - drive[1] : drive[i - 1] - drive[i]);
                        if (!Physics.Raycast(point + Vector3.up, Vector3.down, out var floor, 1.35f,
                                PlayerCar.GroundLayers) || floor.collider.gameObject.layer != 9 ||
                            Mathf.Abs(floor.point.y - point.y) > .12f)
                            throw new InvalidOperationException($"Market surface {point} object={floor.collider?.name} floor={floor.point}");
                        foreach (var hit in Physics.OverlapBox(point + Vector3.up * .85f,
                            new Vector3(1, .66f, 2.1f), heading, ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore))
                            if (hit.attachedRigidbody != player.Body)
                                throw new InvalidOperationException($"Market blocked by {hit.name} at {point}");
                        samples++;
                    }
                    for (int x = 0; x < 80; x++) Check(x, 11.5f, Quaternion.LookRotation(-CityGeometry.Unity(site.Forward)), true);
                    Debug.Log($"BREAKWATER workplace access Finch=27 Market={drive.Count} court=80");
                }
                var along = Quaternion.LookRotation(CityGeometry.Unity(site.Forward));
                for (int x = -17; x <= 76; x++) Check(x, Workplace.Aisle, along, true);
                for (int i = 0; i < site.Capacity; i++)
                    Check(site.BayX(i), Workplace.Row, forward, lot.Occupants[i] == 0);
                void Step(int count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        StepSimulation(PhysicsTick);
                        Physics.Simulate(PhysicsTick);
                    }
                }
                player.Teleport(destination + Vector3.up * .32f, forward);
                Physics.SyncTransforms();
                Step(110);
                if (run.Arrival >= 0 || run.Elapsed < 2)
                    throw new InvalidOperationException("Driveway prematurely finished the commute");
                bool full = lot.Available == 0;
                if (full)
                {
                    for (int tick = 0; tick < 2400 && lot.Departures == 0; tick++) Step(1);
                    if (lot.Departures == 0 || lot.Available == 0)
                        throw new InvalidOperationException("Full lot never released a space");
                }
                int free = lot.FreeBay();
                player.Teleport(CityGeometry.Unity(site.World(site.Bay(free))) + Vector3.up * .32f,
                    Quaternion.LookRotation(-CityGeometry.Unity(site.Into)));
                Physics.SyncTransforms();
                float start = run.Elapsed;
                Step(20);
                if (run.Arrival >= 0) throw new InvalidOperationException("No dwell");
                Step(155);
                if (run.Arrival < start + lot.Dwell || lot.PlayerBay != free || gps.Status != NavigationStatus.Arrived)
                    throw new InvalidOperationException($"Bay {free + 1}, position {lot.Player}, held {lot.Held} arrival {run.Arrival}");
                Debug.Log($"WORKPLACE PASS surfaces={samples} capacity={site.Capacity} " +
                    $"full={full} departures={lot.Departures} bay={free + 1} arrival={run.Arrival:F2}");
                Application.Quit(0);
            }
            catch (Exception error)
            {
                Debug.LogError("WORKPLACE FAIL " + error);
                Application.Quit(8);
            }
            finally { Physics.simulationMode = prior; }
        }
    }
}
