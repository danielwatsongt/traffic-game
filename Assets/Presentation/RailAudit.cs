using System;
using System.Collections;
using System.Linq;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        // Opt-in player fixture. Empty roads isolate static clearance and physical train contact.
        private IEnumerator RailAudit()
        {
            yield return null;
            enabled = false;
            player.Scripted = true;
            director.Command("Enable", value: 0);
            manualDrive = true;
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            var layout = graph.Rail;
            int problems = 0;
            void Fail(string message)
            {
                if (++problems <= 24) Debug.LogError("RAIL " + message);
            }
            var physical = new Railway.Audit(railway, graph, Fail);
            var overlaps = new Collider[32];
            foreach (bool light in new[] { false, true })
            {
                float length = light ? layout.LightLength : layout.FreightLength;
                for (float s = 1; s < length; s += 2)
                {
                    for (int sign = 1; sign >= -1; sign -= 2)
                    {
                        if (sign < 0 && (!light || layout.LoopOffset(s) == 0)) continue;
                        var p = CityGeometry.Unity(layout.Point(light, s, sign)) + Vector3.up * City.RoadHeight;
                        var f = CityGeometry.Unity(layout.Point(light, s + 1, sign) - layout.Point(light, s - 1, sign));
                        if (!Physics.Raycast(p + Vector3.up, Vector3.down, out var hit, 1.4f, PlayerCar.GroundLayers) ||
                            Mathf.Abs(hit.point.y - p.y) > .2f)
                            Fail($"unsupported track light={light} s={s} {p} ground={hit.point}");
                        float h = light ? 1.6f : 2.03f;
                        int n = Physics.OverlapBoxNonAlloc(p + Vector3.up * (h + .19f),
                            new Vector3(light ? 1.42f : 1.56f, h, 1.01f), overlaps,
                            Quaternion.LookRotation(f), ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
                        for (int j = 0; j < n; j++)
                            if (!overlaps[j].attachedRigidbody)
                                Fail($"obstruction {overlaps[j].name} light={light} s={s} {p}");
                    }
                }
            }
            foreach (var crossing in layout.Crossings)
                if (!VisitRail(crossing.Light, crossing.Along + 26, 1)) Fail("approach " + crossing.Id);

            var contacts = player.gameObject.AddComponent<TrafficCollisionRelay>();
            int trainHits = 0;
            contacts.OnContact = body =>
            {
                if (body && (body.name == "Light rail unit" || body.name == "Freight wagon")) trainHits++;
            };
            foreach (bool light in new[] { true, false })
            {
                float s = layout.DistanceAtZ(light, light ? 620 : 1100);
                if (!VisitRail(light, s, light ? 1 : -1)) Fail("bridge placement " + light);
                var exit = gps.RecoveryCrossing;
                if (!gps.Recovering || exit == null || exit.Light != light || !gps.RecoveryTarget.HasValue ||
                    gps.DirectorLane >= 0 || gps.ActiveRoute == null || !gps.HasEta ||
                    !(gps.DisplayedEta > 0) || !(gps.RecoveryMeters > 0) ||
                    !(gps.RemainingTripMeters >= gps.RecoveryMeters) ||
                    !exit.Lanes.Any(b => b.Lane == gps.ActiveRoute.Legs[0].EntryLane) ||
                    Mathf.Abs(gps.RecoveryMeters - Mathf.Abs(s - exit.Along)) > 2)
                    Fail($"unsupported recovery estimate light={light} exit={exit?.Id}");
                Debug.Log($"RAIL recovery light={light} exit={exit?.Id} approach={gps.RecoveryMeters:F1}m eta={gps.DisplayedEta:F1}s");
                var origin = player.Body.position;
                player.DriveForSmokeTest(.55f, 0, 0);
                for (int frame = 0; frame < 110; frame++) Simulate();
                float travel = Vector3.Distance(player.Body.position, origin);
                if (travel < 2 || Mathf.Abs(origin.y - player.Body.position.y) > 3)
                    Fail($"bridge drive light={light} travel={travel} pos={player.Body.position}");
                player.DriveForSmokeTest(0, 1, 0);
                int previousHits = trainHits;
                // Advance the same fixed-step world until the naturally scheduled train arrives.
                for (int frame = 0; frame < 22000 && trainHits == previousHits; frame++)
                {
                    Simulate();
                    if (frame % 250 == 0) yield return null;
                }
                if (trainHits == previousHits) Fail("no contact light=" + light);
                Debug.Log($"RAIL bridge light={light} travel={travel:F1} hits={trainHits - previousHits} tick={traffic.Tick}");
                if (!Recover()) Fail("recovery light=" + light);
                Physics.SyncTransforms();
            }
            // Wait for both naturally scheduled terminal turnbacks, even when
            // the two intentional collisions have already been observed.
            player.DriveForSmokeTest(0, 1, 0);
            for (int frame = 0; frame < 30000 && !physical.Complete; frame++)
            {
                Simulate();
                if (frame % 250 == 0) yield return null;
            }
            physical.Finish();
            Debug.Log($"RAIL audit problems={problems} hits={trainHits} gates={layout.Crossings.Length}");
            Application.Quit(problems == 0 ? 0 : 5);

            void Simulate()
            {
                StepSimulation(PhysicsTick);
                Physics.Simulate(PhysicsTick);
                physical.Observe(traffic.Rail);
            }
        }
    }
}
