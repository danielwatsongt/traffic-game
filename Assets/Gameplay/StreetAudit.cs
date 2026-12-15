using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // Opt-in Windows probe before the first moving vehicle is placed. Exercise
        // the physics scene after renderer batching, not the placement intentions.
        private void AuditStreetWorks()
        {
            Physics.SyncTransforms();
            var objects = root.GetComponentsInChildren<Collider>();
            var names = new[] { "Curbside car", "Driveway car", "Rock cut", "Bridge parapet",
                "Underpass abutment", "Streetfront shops", "Planter", "Patio wall", "Field fence" };
            var counts = names.ToDictionary(name => name, name => objects.Count(c => c.enabled && c.name == name));
            int failures = counts.Values.Count(count => count == 0);
            var probe = new Collider[20];
            int sections = 0, sides = 0, freewaySamples = 0, rampSamples = 0;
            var targets = new HashSet<string>(names) { "Stationary cabin", "Field fence post", "Bridge fascia and soffit" };

            void Failure(string message)
            {
                if (failures++ < 8) Debug.LogWarning("COMMUTE street audit failure " + message);
            }

            foreach (var lane in roads.Lanes)
            {
                // Regression for an upper ramp shoulder intersecting A's outside
                // lane. Check the actual asphalt under the centre and both wheels
                // with the same ray height and tolerance as the NPC audit.
                bool ramp = lane.Name == SouthwestArrival;
                if (ramp || lane.Name == "Freeway A southwest")
                {
                    var stack = new Vector3(386.5f, 30.3f, 365.5f);
                    for (float s = 0; s < lane.Length; s += .5f)
                    {
                        var center = Unity(lane.At(s, out var tangent)) + Vector3.up * City.RoadHeight;
                        if ((center - stack).sqrMagnitude > 35 * 35) continue;
                        var right = Vector3.Cross(Vector3.up, Unity(tangent)).normalized;
                        for (int side = -1; side <= 1; side++)
                        {
                            var wheel = center + right * (side * .85f);
                            if (!Physics.Raycast(wheel + Vector3.up * 1.25f, Vector3.down, out var hit, 2.5f, 1 << 9) ||
                                Mathf.Abs(hit.point.y - wheel.y) > .30f)
                                Failure($"southwest stack lane {lane.Id} station {s} side {side} height {wheel.y} hit {hit.point.y}");
                            if (ramp) rampSamples++;
                            else freewaySamples++;
                        }
                    }
                }
                var kind = city.StreetWorks[city.Streets[lane.Road]];
                if (kind == StreetTreatment.None && !lane.Freeway) continue;
                for (float s = 1; s < lane.Length; s += 2)
                {
                    var point = Unity(lane.At(s, out var heading)) + Vector3.up * .94f;
                    int hits = Physics.OverlapBoxNonAlloc(point, new Vector3(1, .59f, 2.16f), probe,
                        Quaternion.LookRotation(Unity(heading)), ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
                    for (int j = 0; j < hits; j++)
                        if (targets.Contains(probe[j].name))
                            Failure($"{probe[j].name} obstructs lane {lane.Id} at {s} m");
                    sections++;
                }
            }

            // Cast from deck centre away from traffic at every sample along both
            // exposed edges. Test joints independently from the collider count.
            foreach (var street in city.Streets)
            {
                var kind = city.StreetWorks[street];
                if (kind != StreetTreatment.CreekBridge && kind != StreetTreatment.Narrows) continue;
                for (int i = 2; i < street.Pavement.Length - 2; i++)
                {
                    var p = street.Pavement[i];
                    if (!StreetWorks.Parapet(kind, p) || !StreetWorks.Parapet(kind, street.Pavement[i - 1])) continue;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (!Physics.Raycast(Unity(p) + Vector3.up * .56f, Unity(City.Right(street.Pavement, i)) * side,
                            out var hit, street.HalfPavement + .5f, 1) || hit.collider.name != "Bridge parapet")
                            Failure($"{kind} edge {side} missing at {p}");
                        sides++;
                    }
                }
            }

            if (rampSamples == 0 || freewaySamples == 0) Failure("missing southwest stack coverage");
            string totals = string.Join(" ", counts.Select(p => $"{p.Key}={p.Value}"));
            Debug.Log($"COMMUTE street audit {totals} laneSamples={sections} parapetJoints={sides} " +
                $"stackFreeway={freewaySamples} stackRamp={rampSamples} failures={failures}");
        }
    }
}
