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
            int sections = 0, sides = 0;
            var targets = new HashSet<string>(names) { "Stationary cabin", "Field fence post", "Bridge fascia and soffit" };

            void Failure(string message)
            {
                if (failures++ < 8) Debug.LogWarning("COMMUTE street audit failure " + message);
            }

            foreach (var lane in roads.Lanes)
            {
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

            string totals = string.Join(" ", counts.Select(p => $"{p.Key}={p.Value}"));
            Debug.Log($"COMMUTE street audit {totals} laneSamples={sections} parapetJoints={sides} failures={failures}");
        }
    }
}
