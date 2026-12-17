using System;
using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class Railway
    {
        // Installed only by the opt-in Windows fixture. Read physical poses after
        // Physics.Simulate, including the tick on which a tram reverses traction.
        public sealed class Audit
        {
            private readonly Railway scene;
            private readonly RoadNetwork graph;
            private readonly Action<string> fail;
            private readonly HashSet<int> checkedGates = new();
            private readonly HashSet<int> reversed = new();
            private readonly Dictionary<Rigidbody, (Vector3 point, Quaternion rotation, int direction)> previous = new();
            private int edgeRays, stops, reversedBodies;

            public Audit(Railway scene, RoadNetwork graph, Action<string> fail)
            {
                this.scene = scene;
                this.graph = graph;
                this.fail = fail;
                if (!graph.IsBreakwater)
                {
                    CheckEdges(true, 12, 760);
                    CheckEdges(false, 610, 1410);
                }
            }

            private void CheckEdges(bool light, float south, float north)
            {
                var layout = graph.Rail;
                float first = 2 * Mathf.Round(layout.DistanceAtZ(light, south) / 2);
                float last = 2 * Mathf.Round(layout.DistanceAtZ(light, north) / 2);
                // Include every joint and samples within 25 cm of each abutment.
                for (float s = first + .25f; s < last; s += .25f)
                {
                    var p = scene.At(light, s) + Vector3.up * .56f;
                    var right = Vector3.Cross(Vector3.up, scene.At(light, s + 1) - scene.At(light, s - 1)).normalized;
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        edgeRays++;
                        if (!Physics.Raycast(p, right * sign, out var hit, light ? 2.2f : 2.55f,
                            1, QueryTriggerInteraction.Ignore) || hit.collider.name != "Rail bridge parapet")
                            fail($"parapet gap light={light} along={s:F2} side={sign}");
                    }
                }
            }

            public bool Complete => reversed.Count == 2 && checkedGates.Count == graph.Rail.Crossings.Length;

            public void Observe(RailService service)
            {
                for (int i = 0; i < service.Trains.Length; i++)
                {
                    var train = service.Trains[i];
                    if (!train.Active) continue;
                    if (train.Light)
                    {
                        foreach (var body in scene.consists[i])
                        {
                            if (previous.TryGetValue(body, out var old))
                            {
                                if (Vector3.Distance(body.position, old.point) > 1 ||
                                    Quaternion.Angle(body.rotation, old.rotation) > 10)
                                    fail($"tram body discontinuity id={i} tick={service.Tick}");
                                if (train.Direction != old.direction)
                                {
                                    reversed.Add(i);
                                    reversedBodies++;
                                }
                            }
                            previous[body] = (body.position, body.rotation, train.Direction);
                        }
                    }
                    for (int g = 0; g < service.Gates.Length; g++)
                    {
                        var x = graph.Rail.Crossings[g];
                        if (graph.IsBreakwater && train.Line != x.Line && !(x.Id == "L1" && train.Light)) continue;
                        if (train.Light != x.Light || checkedGates.Contains(g) ||
                            Mathf.Abs(train.Center - x.Along) > .5f) continue;
                        checkedGates.Add(g);
                        var state = service.Gates[g];
                        if (!state.Occupied || !state.Protected) fail("unprotected crossing " + x.Id);
                        foreach (var binding in x.Lanes)
                        {
                            stops++;
                            var lane = graph.Lanes[binding.Lane];
                            var center = CityGeometry.Unity(lane.At(binding.Stop, out var tangent)) +
                                Vector3.up * (City.RoadHeight + .54f);
                            var forward = CityGeometry.Unity(tangent);
                            var rotation = Quaternion.LookRotation(forward);
                            // Same box as the NPC proxy. Verify positive arm and hull
                            // detection too, so missing colliders cannot pass by default.
                            var extents = new Vector3(.925f, .54f, Traffic.CarLength / 2);
                            foreach (var hit in Physics.OverlapBox(center, extents, rotation,
                                ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore))
                                if (hit.transform.IsChildOf(scene.root))
                                    fail($"{x.Id} {hit.name} overlaps queued lane {binding.Lane}");
                            var ray = center + Vector3.up * .44f;
                            if (!Physics.SphereCast(ray, .18f, forward, out var arm, 4.5f, 1,
                                QueryTriggerInteraction.Ignore) || arm.collider.name != "Gate beam")
                                fail($"{x.Id} missing closed arm lane {binding.Lane}");
                            var conflict = CityGeometry.Unity(lane.At((binding.Start + binding.End) / 2, out _));
                            if (graph.IsBreakwater)
                            {
                                // Crossing bindings span both tracks. Cast at the
                                // active rail, not into the gap between them.
                                var rail = graph.Rail;
                                float s = rail.Project(train.Line, CityGeometry.Numeric(conflict));
                                conflict = CityGeometry.Unity(rail.LinePoint(train.Line, s, train.Direction));
                            }
                            if (!Physics.Raycast(conflict + Vector3.up * 5, Vector3.down, out var hull, 5, 1,
                                QueryTriggerInteraction.Ignore) || !scene.consists[i].Contains(hull.rigidbody))
                                fail($"{x.Id} missing train hull lane {binding.Lane}");
                        }
                    }
                }
            }

            public void Finish()
            {
                Debug.Log($"RAIL clearance stops={stops} edges={edgeRays} reversals={reversed.Count} bodies={reversedBodies}");
                int expected = 0;
                foreach (var crossing in graph.Rail.Crossings) expected += crossing.Lanes.Length;
                if (!Complete || stops != expected || reversedBodies < 8)
                    fail("incomplete gate or tram reversal coverage");
            }
        }
    }
}
