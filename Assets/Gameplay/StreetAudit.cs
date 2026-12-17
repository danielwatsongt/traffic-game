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
                "Underpass abutment", "Streetfront shops", "Planter", "Patio wall", "Field fence",
                "Pasture cow", "Barn", "Farmhouse", "Farm drive" };
            var counts = names.ToDictionary(name => name, name => objects.Count(c => c.enabled && c.name == name));
            int failures = counts.Values.Count(count => count == 0);
            var probe = new Collider[20];
            int sections = 0, sides = 0, freewaySamples = 0, rampSamples = 0;
            var targets = new HashSet<string>(names) { "Stationary cabin", "Field fence post", "Bridge fascia and soffit" };

            void Failure(string message)
            {
                if (failures++ < 8) Debug.LogWarning("COMMUTE street audit failure " + message);
            }

            // Outside corners of Mesa Loop and the two West block bends.
            // Check the topmost surface so grass poking through also fails.
            int curbSamples = 0;
            foreach (int node in new[] { 1, 71, 72 })
            {
                var outline = junctionOutlines[node];
                if (outline.Length != 6) Failure($"missing outer landing at {node}");
                int before = curbSamples;
                for (int i = 0; i < outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i + 1) % outline.Length];
                    if (IsRoadMouth(a, b)) continue;
                    var p = Unity(a) + Vector3.up * City.RoadHeight;
                    var q = Unity(b) + Vector3.up * City.RoadHeight;
                    if (!vergeEnds.TryGetValue(p, out var left) || !vergeEnds.TryGetValue(q, out var right))
                    {
                        Failure($"missing curb section at {node}");
                        continue;
                    }
                    foreach (float t in new[] { .06f, .5f, .94f })
                    {
                        var point = Vector3.Lerp(Vector3.Lerp(p, q, t), Vector3.Lerp(left.rim, right.rim, t), .45f);
                        if (!Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 1.3f, PlayerCar.GroundLayers)
                            || hit.collider.gameObject.layer != PlayerCar.SidewalkLayer)
                            Failure($"exposed corner at {node} {point}");
                        curbSamples++;
                    }
                }
                if (curbSamples == before) Failure($"missing curb coverage at {node}");
            }

            // Follow three tyre lines across the opposed gates and both graded
            // aprons. A high deck over bare terrain would otherwise pass a ray
            // test even when there is a wheel-dropping step beside the road.
            var farm = city.Streets.Single(s => city.StreetWorks[s] == StreetTreatment.FarmFence);
            int middle = PastureGate(farm);
            if (!FarmAccess(farm, middle)) Failure("WestFarm gates miss the road opening");
            var gate = Unity(farm.Pavement[middle]) + Vector3.up * City.RoadHeight;
            var across = Unity(City.Right(farm.Pavement, middle)).normalized;
            var tangentToGate = Vector3.Cross(across, Vector3.up);
            int gateSamples = 0;
            for (int tyre = -1; tyre <= 1; tyre++)
            {
                float? previous = null;
                for (int step = -80; step <= 80; step++)
                {
                    var p = gate + across * (step * .25f) + tangentToGate * tyre;
                    if (!Physics.Raycast(p + Vector3.up * 4, Vector3.down, out var support, 10, PlayerCar.GroundLayers))
                    {
                        Failure($"WestFarm missing ground at {p}");
                        continue;
                    }
                    if (previous.HasValue && Mathf.Abs(previous.Value - support.point.y) > .16f)
                        Failure($"WestFarm abrupt step at {support.point}");
                    previous = support.point.y;
                    if (Physics.CheckSphere(support.point + Vector3.up * .68f, .42f,
                        ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore))
                        Failure($"WestFarm gate obstructed at {support.point}");
                    gateSamples++;
                }
            }
            foreach (int side in new[] { -1, 1 })
                if (!objects.Any(o => o.name == "Pasture cow" &&
                    Vector3.Distance(o.transform.position, gate) < 180 &&
                    Vector3.Dot(o.transform.position - gate, across) * side > 10))
                    Failure($"WestFarm missing cattle on side {side}");
            if (cropPlots < 2 || accessDrives < 2 || counts["Farm drive"] != accessDrives)
                Failure("Missing farm fields or drive surfaces");
            int driveFaces = 0;
            foreach (var drive in objects.OfType<MeshCollider>().Where(c => c.name == "Farm drive"))
            {
                var vertices = drive.sharedMesh.vertices;
                var faces = drive.sharedMesh.triangles;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    var p = vertices[faces[i]];
                    var ab = vertices[faces[i + 1]] - p;
                    var ac = vertices[faces[i + 2]] - p;
                    if (Vector3.Cross(ab, ac).y <= 0) Failure($"Folded farm drive at {p}");
                    driveFaces++;
                }
            }
            if (driveFaces == 0) Failure("No farm drive collision triangles");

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

            // D1: reproduce the reported straight run off the T onto the freeway.
            // Sweep the entire exposed side between the two original shoulders,
            // including both joints of the new deck, independently of its shape.
            int junction = roads.Lanes[6].To;
            var origin = new Vector3(-2420.597f, 43.351f, -2177.165f);
            if (!Physics.Raycast(origin, Quaternion.Euler(0, 230.88f, 0) * Vector3.forward,
                out var rail, 30, 1) || rail.collider.name != "Deck guardrail")
                Failure("D1 straight-ahead drop unprotected");
            var rim = city.JunctionEdges[junction];
            int longest = Enumerable.Range(0, rim.Length).OrderByDescending(i =>
                (rim[i] - rim[(i + 1) % rim.Length]).LengthSquared()).First();
            var start = Unity(rim[longest]);
            var end = Unity(rim[(longest + 1) % rim.Length]);
            var outward = Vector3.Cross(end - start, Vector3.up).normalized;
            if (Vector3.Dot(outward, origin - start) > 0) outward = -outward;
            int samples = Mathf.CeilToInt(Vector3.Distance(start, end) / .25f);
            for (int i = 0; i <= samples; i++)
            {
                var point = Vector3.Lerp(start, end, (float)i / samples) + Vector3.up * .5f;
                if (!Physics.Raycast(point - outward, outward, out var guard, 15, 1) ||
                    guard.collider.name != "Deck guardrail")
                    Failure($"D1 open edge at {point}");
            }

            int sweeps = 0;
            void CheckPath(Lane path, float from, float to)
            {
                for (float s = from; s <= to; s += .5f)
                {
                    var point = Unity(path.At(s, out var tangent)) + Vector3.up * .94f;
                    int hits = Physics.OverlapBoxNonAlloc(point, new Vector3(1, .59f, 2.16f), probe,
                        Quaternion.LookRotation(Unity(tangent)), 1, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < hits; i++)
                        if (probe[i].name == "Deck guardrail") Failure($"D1 obstructed path at {point}");
                    sweeps++;
                }
            }
            foreach (int id in roads.Incoming[junction])
            {
                var lane = roads.Lanes[id];
                CheckPath(lane, Mathf.Max(0, lane.Length - 12), lane.Length);
                foreach (int next in roads.LegalMovements[id])
                {
                    var path = roads.Movement(id, next);
                    CheckPath(path, 0, path.Length);
                }
            }
            foreach (int id in roads.Outgoing[junction])
                CheckPath(roads.Lanes[id], 0, Mathf.Min(12, roads.Lanes[id].Length));

            if (rampSamples == 0 || freewaySamples == 0) Failure("missing southwest stack coverage");
            // Exercise the real batched scene with a disposable clock before the commute starts.
            var clock = new Traffic(roads, 197, 0);
            var yellow = new HashSet<int>();
            var cleared = new HashSet<int>();
            for (int tick = 0; tick < 1800; ++tick)
            {
                clock.Step(System.Array.Empty<Obstacle>());
                UpdateSignals(clock);
                foreach (var (lane, lamp, arrow) in signs)
                {
                    var aspect = clock.SignalFor(lane);
                    if (aspect == SignalAspect.Amber)
                    {
                        yellow.Add(lane.Id);
                        if (lamp.sharedMaterial != amber || !lamp.enabled || arrow != null && arrow.enabled)
                            Failure($"Lane {lane.Id} failed to display amber");
                    }
                    if (aspect == SignalAspect.Red && yellow.Contains(lane.Id) && lamp.sharedMaterial == red)
                        cleared.Add(lane.Id);
                }
            }
            if (signs.Count == 0 || cleared.Count != signs.Count) Failure("Incomplete amber to red transition");
            Debug.Log($"COMMUTE signal audit heads={signs.Count} amber={yellow.Count} redAfterAmber={cleared.Count}");
            string totals = string.Join(" ", counts.Select(p => $"{p.Key}={p.Value}"));
            Debug.Log($"COMMUTE street audit {totals} laneSamples={sections} parapetJoints={sides} " +
                $"stackFreeway={freewaySamples} stackRamp={rampSamples} d1Rail={samples + 1} " +
                $"d1Sweeps={sweeps} curbSamples={curbSamples} cropPlots={cropPlots} " +
                $"gateSamples={gateSamples} driveFaces={driveFaces} failures={failures}");
        }
    }
}
