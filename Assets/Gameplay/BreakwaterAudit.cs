using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private int AuditParkingEdges()
        {
            int lots = 0, checks = 0, cuts = 0, failures = 0;
            float maximum = 0;
            foreach (var site in roads.Facilities.Where(f => f.Kind is FacilityKind.Lot or FacilityKind.Garage))
            {
                Vector3 Point(float x, float z) => Unity(site.World(x, z));
                var street = city.Streets[site.Approach.Road];
                float laneOffset = street.OneWay ? site.Approach.Side - (street.Lanes - 1) * .5f : site.Approach.Side + .5f;
                float lip = street.HalfPavement - street.Width * laneOffset + (HasBay(street) ? 2.5f : 0);
                for (int door = 0; door <= 1; door++)
                for (int across = -4; across <= 4; across++)
                for (int strip = 0; strip < 3; strip++)
                {
                    var at = Point(door * 68 + across, lip + .2f + strip * .7f);
                    cuts++;
                    if (!Physics.Raycast(at + Vector3.up, Vector3.down, 2, 1 << PlayerCar.SidewalkLayer) &&
                        Physics.Raycast(at + Vector3.up, Vector3.down, out var surface, 2, PlayerCar.GroundLayers) &&
                        surface.collider.gameObject.layer == 9) continue;
                    if (failures++ < 10) Debug.LogWarning($"Parking apron {site.Name} at={at}");
                }
                if (site.Kind != FacilityKind.Lot) continue;
                lots++;
                void CheckEdge(float x, float z, float dx, float dz)
                {
                    var rim = Point(x, z);
                    for (int step = 1; step <= 2; step++)
                    {
                        var p = rim + (Unity(site.Forward) * dx + Unity(site.Into) * dz) * (.25f * step);
                        checks++;
                        float delta = Physics.Raycast(p + Vector3.up, Vector3.down, out var hit, 3, PlayerCar.GroundLayers)
                            ? Mathf.Abs(hit.point.y - rim.y) : float.PositiveInfinity;
                        maximum = Mathf.Max(delta, maximum);
                        if (delta <= .09f) continue;
                        if (failures++ < 10) Debug.LogWarning($"Lot edge {site.Name} at={p} delta={delta:F3}");
                    }
                }
                for (int x = -12; x <= 80; x++)
                {
                    CheckEdge(x, 90, 0, 1);
                    if (Mathf.Abs(x) > DoorHalfWidth && Mathf.Abs(x - 68) > DoorHalfWidth)
                        CheckEdge(x, 21, 0, -1);
                }
                for (int z = 21; z <= 90; z++)
                {
                    CheckEdge(-12, z, -1, 0);
                    CheckEdge(80, z, 1, 0);
                }
            }
            Debug.Log($"BREAKWATER lot edges lots={lots} samples={checks} maximum={maximum:F3} cuts={cuts} failures={failures}");
            return failures + (checks == 0 ? 1 : 0);
        }

        private int AuditCircleEdges()
        {
            int samples = 0, gaps = 0;
            foreach (var street in city.Streets.Where(s => s.Class == RoadClass.Circulating))
            {
                for (int i = 0; i + 1 < street.Pavement.Length; i++)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 Edge(int station) => Unity(City.DeckPoint(street, station, side * street.HalfPavement))
                        + Vector3.up * City.RoadHeight;
                    var edge = (Edge(i) + Edge(i+1)) * .5f;
                    var normal = Unity(City.Right(street.Pavement, i)) * side;
                    for (int j=1; j<=3; j++)
                    {
                        var p = edge + normal * (.15f*j);
                        samples++;
                        if (Physics.Raycast(p + Vector3.up, Vector3.down, out var hit, 2, PlayerCar.GroundLayers) &&
                            Mathf.Abs(hit.point.y - edge.y) < .09f) continue;
                        if (gaps++ < 6) Debug.LogWarning($"Roundabout edge {street.Name} side={side} at={p} delta={hit.point.y - edge.y:F3}");
                    }
                }
            }
            Debug.Log($"BREAKWATER circle edges samples={samples} gaps={gaps}");
            return gaps + (samples == 0 ? 1 : 0);
        }

        private int AuditMeadowbrook()
        {
            int node = ranchSlip.To;
            int exit = roads.Outgoing[node].Single();
            int failures = 0, samples = 0;
            float Area(System.Numerics.Vector3[] vertices)
            {
                var center = roads.Nodes[node];
                float twice = 0;
                for (int i = 0; i < vertices.Length; i++)
                    twice += System.Numerics.Vector3.Cross(vertices[i] - center,
                        vertices[(i + 1) % vertices.Length] - center).Y;
                return Mathf.Abs(twice) * .5f;
            }
            float before = Area(city.JunctionEdges[node]), after = Area(junctionOutlines[node]);
            if (after >= before || Physics.Raycast(new Vector3(2686.227f, 44, -3761.754f),
                Vector3.down, 3, 1 << 9)) failures++;
            foreach (int id in roads.Incoming[node])
            {
                var gps = new Navigation(roads);
                var path = roads.Movement(id, exit);
                var approach = roads.Lanes[id];
                gps.Match(approach.At(approach.Length - 5, out var heading), heading);
                for (float s = .5f; s < path.Length; s += 1)
                {
                    var p = path.At(s, out heading);
                    gps.Match(p + System.Numerics.Vector3.UnitY * .5f, heading);
                    if (gps.MatchedLane < 0) failures++;
                    var right = Vector3.Cross(Vector3.up, Unity(heading)).normalized;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        samples++;
                        var wheel = Unity(p) + right * side;
                        if (!Physics.Raycast(wheel + Vector3.up, Vector3.down, out var hit, 2, 1 << 9) ||
                            Mathf.Abs(hit.point.y - wheel.y - City.RoadHeight) > .15f) failures++;
                    }
                }
            }
            Debug.Log($"BREAKWATER Meadowbrook area={before:F1}->{after:F1} wheel samples={samples} failures={failures}");
            return failures;
        }

        private int AuditDrawbridge(Traffic clock)
        {
            // Exercise the real vehicle detector, gates and moving collision
            // surface while the independent signal-audit clock is still active.
            var ferry = clock.Ferry;
            var span = ferry.Layout;
            var center = Unity(span.Center);
            var test = new GameObject("Drawbridge occupancy probe");
            test.transform.position = center + Vector3.up;
            test.AddComponent<BoxCollider>().size = new Vector3(2, 1, 4);
            test.AddComponent<Rigidbody>().isKinematic = true;
            Physics.SyncTransforms();
            int failures = 0;
            int samples = 0;
            bool passage = false;
            var empty = System.Array.Empty<Obstacle>();
            for (int i = 0; i < 3000 && ferry.Passages == 0; i++)
            {
                if (i == 450) test.SetActive(false);
                CheckDrawbridge(clock);
                clock.Step(empty);
                UpdateDrawbridge(clock);
                if (i < 450 && (ferry.LiftFraction > 0 || ferry.GateFraction > 0)) failures++;
                if (i % 10 != 0) continue;
                Physics.SyncTransforms();
                bool seated = Physics.Raycast(center + Vector3.up * 2, Vector3.down, 3, 1 << 9);
                if (ferry.LiftFraction == 0 && !seated) failures++;
                if (ferry.Phase != BridgePhase.Passage) continue;
                passage = true;
                if (seated || ferry.GateFraction != 1) failures++;
                foreach (var binding in span.Approaches)
                {
                    var stop = Unity(roads.Lanes[binding.Lane].At(binding.Stop, out var forward));
                    if (!Physics.Raycast(stop + Vector3.up, Unity(forward), 8, 1)) failures++;
                    samples++;
                }
            }
            Object.Destroy(test);
            if (!passage || ferry.Passages != 1 || ferry.Closed ||
                !Physics.Raycast(center + Vector3.up, Vector3.down, 2, 1 << 9)) failures++;
            Debug.Log($"BREAKWATER lift audit gate samples={samples} failures={failures}");
            return failures;
        }

        private void AuditBreakwater()
        {
            Physics.SyncTransforms();
            int unsupported = 0, blocked = 0, samples = 0, gaps = 0, checkedRails = 0;
            var hits = new Collider[24];
            var blockers = new HashSet<string>();
            foreach (var lane in roads.Lanes)
            {
                Check(lane, lane.Id, false);
                foreach (int target in roads.LegalMovements[lane.Id])
                    Check(roads.Movement(lane.Id, target), lane.Id, true);
            }

            void Check(Lane path, int approach, bool connector)
            {
                for (float s = 1; s < path.Length; s += connector ? 2 : 5)
                {
                    var point = Unity(path.At(s, out var facing)) + Vector3.up * City.RoadHeight;
                    samples++;
                    if (!Physics.Raycast(point + Vector3.up * .7f, Vector3.down, out var hit,
                            1.4f, (1 << 8) | (1 << 9)) || hit.collider.gameObject.layer != 9 ||
                        Mathf.Abs(hit.point.y - point.y) > .28f)
                    {
                        if (unsupported++ < 10)
                            Debug.LogWarning($"BREAKWATER support lane={approach} connector={connector} at={point} " +
                                $"surface={hit.collider?.name} delta={hit.point.y - point.y:F2}");
                    }
                    int overlap = Physics.OverlapBoxNonAlloc(point + Vector3.up * .94f, new Vector3(.95f, .55f, 2.08f),
                        hits, Quaternion.LookRotation(Unity(facing)), 1, QueryTriggerInteraction.Ignore);
                    if (overlap == 0) continue;
                    blocked++;
                    if (blockers.Add(hits[0].name))
                        Debug.LogWarning($"BREAKWATER obstruction lane={approach} connector={connector} at={point} object={hits[0].name}");
                }
            }

            foreach (var street in city.Streets.Where(IsExpress))
            {
                var points = street.Pavement;
                for (int i = 0; i < points.Length - 1; i++)
                {
                    var middle = Unity((points[i] + points[i + 1]) * .5f);
                    var bearing = Unity(City.Right(points, i));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        checkedRails++;
                        if (!Physics.Raycast(middle + Vector3.up * .55f, bearing * side,
                            out var hit, street.HalfPavement + .45f, 1) || !hit.collider.name.StartsWith("Barrier "))
                            gaps++;
                    }
                }
            }
            int junctionSpans = 0, junctionGaps = 0;
            for (int node = 0; node < junctionOutlines.Length; node++)
            {
                if (roads.Controls[node] != Control.Merge || node == juniperSlip.To) continue;
                var outline = junctionOutlines[node];
                for (int i = 0; i < outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i + 1) % outline.Length];
                    if (IsRoadMouth(a, b)) continue;
                    int steps = Mathf.Max(1, Mathf.CeilToInt(System.Numerics.Vector3.Distance(a, b) / 2));
                    for (int j = 0; j < steps; j++)
                    {
                        var point = Vector3.Lerp(Unity(a), Unity(b), (j + .5f) / steps);
                        if (point.y - TerrainSurface(point) < City.GuardrailDrop) continue;
                        junctionSpans++;
                        if (Physics.OverlapSphere(point + Vector3.up * .42f, .3f, 1)
                            .Any(hit => hit.name.StartsWith("Barrier "))) continue;
                        if (junctionGaps++ < 12) Debug.LogWarning($"BREAKWATER rail gap node={node} at={point}");
                    }
                }
            }
            int deerBanks = 2 * roads.Crosswalks.Sites.Count(site => site.Kind == CrossingKind.Deer);
            float legacySag = 0;
            foreach (var site in roads.Crosswalks.Sites.Where(site => site.Kind == CrossingKind.Deer && site.Road == 143))
            for (int side = -1; side <= 1; side += 2)
            for (float z = .1f; z < 2.45f; z += .1f)
            {
                var p = Unity(site.Point(side*(site.HalfWidth + z)));
                float old = Mathf.Lerp(p.y, TerrainSurface(p), z * .5f) + City.RoadHeight;
                legacySag = Mathf.Max(legacySag, DeerGround(p) - old);
            }
            Debug.Log($"BREAKWATER deer cover={coveredBanks}/{deerBanks} West old sidewalk sink={legacySag:F3}m");
            int grassGaps = 0;
            for (int i = 1; i < juniperSlip.Pavement.Length - 1; i++)
            for (int side = -1; side <= 1; side += 2)
            {
                var edge = Unity(City.DeckPoint(juniperSlip, i, side * (juniperSlip.HalfPavement + .15f)));
                if (!Physics.Raycast(edge + Vector3.up, Vector3.down, out var hit, 1.2f, 1 << 8) ||
                    Mathf.Abs(hit.point.y - edge.y - City.RoadHeight) > .08f) grassGaps++;
            }
            Debug.Log($"BREAKWATER junction samples={junctionSpans} gaps={junctionGaps} Juniper grass gaps={grassGaps}");
            var airportExit = city.Streets.Single(s => s.Name == "Exit 7 Perimeter off" &&
                roads.Nodes[s.From].X > roads.Nodes[s.To].X);
            int shoulderChecks = 0, shoulderFailures = 0;
            for (int i = 0; i + 1 < airportExit.Pavement.Length; i++)
            {
                if (!city.SideBarrier(airportExit, i)) continue;
                var center = Unity((airportExit.Pavement[i] + airportExit.Pavement[i+1]) * .5f);
                var right = Vector3.Cross(Vector3.up, Unity(airportExit.Pavement[i+1] - airportExit.Pavement[i])).normalized;
                for (int side = -1; side <= 1; side += 2)
                {
                    shoulderChecks++;
                    // Allow the queued car to clear the rail, but no second car alongside it.
                    if (!Physics.Raycast(center + Vector3.up * .48f, right * side, out var hit, 4, 1) ||
                        !hit.collider.name.StartsWith("Barrier ") || hit.distance < 2.4f ||
                        hit.distance - 1.85f / 2 >= 1.78f) shoulderFailures++;
                }
            }
            Debug.Log($"BREAKWATER Airport exit shoulder checks={shoulderChecks} failures={shoulderFailures}");
            int badHeads = 0, permissions = 0, allRed = 0, protectedTurns = 0;
            var byJunction = heads.GroupBy(h => h.Lane.To).ToArray();
            var covered = new HashSet<int>(heads.Select(h => h.Lane.Id));
            int missingHeads = roads.Lanes.Count(l => roads.Controls[l.To] == Control.Signal && !covered.Contains(l.Id));
            var clock = new Traffic(roads, 197, 0);
            foreach (var lane in roads.Lanes)
            {
                if (clock.RequiresStop(lane) != stopBars.Contains(lane.Id)) badHeads++;
                if ((roads.Controls[lane.To] == Control.Roundabout && lane.Class != RoadClass.Circulating) !=
                    yields.Contains(lane.Id)) badHeads++;
            }
            int longestCycle = heads.Max(h => clock.SignalCycle(h.Lane.To));
            for (int tick = 0; tick < longestCycle; tick++)
            {
                clock.Step(System.Array.Empty<Obstacle>());
                UpdateSignals(clock);
                foreach (var group in byJunction)
                    if (group.All(h => h.Circles[0].sharedMaterial == red &&
                        (h.Arrows == null || h.Arrows[0].sharedMaterial == red))) allRed++;
                foreach (var head in heads)
                {
                    foreach (int id in roads.LegalMovements[head.Lane.Id])
                    {
                        var exit = roads.Lanes[id];
                        bool arrow = head.Arrows != null && head.Arrows[2].sharedMaterial == green &&
                            roads.SignalLeftTurn(head.Lane, exit);
                        if (arrow) protectedTurns++;
                        if (clock.SignalAllows(head.Lane, exit) != (arrow || head.Circles[2].sharedMaterial == green))
                            badHeads++;
                        permissions++;
                    }
                    var aspect = clock.SignalFor(head.Lane);
                    if ((head.Circles[0].sharedMaterial == red) != (aspect is SignalAspect.Red or SignalAspect.LeftArrow) ||
                        (head.Circles[1].sharedMaterial == amber) != (aspect == SignalAspect.Amber) ||
                        (head.Circles[2].sharedMaterial == green) != (aspect == SignalAspect.Green)) badHeads++;
                    if (head.Arrows != null &&
                        ((head.Arrows[0].sharedMaterial == red) != (aspect == SignalAspect.Red) ||
                         (head.Arrows[1].sharedMaterial == amber) != (aspect == SignalAspect.Amber) ||
                         (head.Arrows[2].sharedMaterial == green) != (aspect == SignalAspect.LeftArrow))) badHeads++;
                }
            }
            if (allRed == 0 || protectedTurns == 0) badHeads++;
            Debug.Log($"BREAKWATER signal audit junctions={byJunction.Length} movements={permissions} " +
                $"protected={protectedTurns} allRedTicks={allRed} mismatches={badHeads}");
            int boreSections = 0, boreFaults = 0, tubes = 0;
            foreach (var street in city.Streets)
            {
                if (!city.TunnelRange(street, out int first, out int last)) continue;
                tubes++;
                for (int i = first + 1; i < last; i++)
                {
                    var p = Unity(street.Pavement[i]) + Vector3.up;
                    Vector3 side = Unity(City.Right(street.Pavement, i));
                    boreSections++;
                    for (int j = -1; j <= 1; j += 2)
                        if (!Physics.Raycast(p, side * j, out var wall, street.HalfPavement + 3, 1) ||
                            wall.distance < street.HalfPavement) boreFaults++;
                    if (!Physics.Raycast(p, Vector3.up, out var roof, 8, 1) || roof.distance < 4.6f) boreFaults++;
                }
            }
            if (tubes != 2) boreFaults++;
            Debug.Log($"BREAKWATER tunnel audit bores={tubes} sections={boreSections} failures={boreFaults}");
            int driveways = roads.Facilities.Count(site => site.Kind == FacilityKind.Driveway);
            Debug.Log($"BREAKWATER residential audit driveways={driveways} homes={drivewayHomes}");
            int bayChecks = 0, rampChecks = 0, lotFailures = 0, doors = 0;
            foreach (var site in roads.Facilities)
            {
                if (site.Kind is FacilityKind.Garage or FacilityKind.Lot)
                {
                    for (int door = 0; door <= 1; door++)
                    for (int step = 1; step <= 8; step++)
                    {
                        ProbeLot(Unity(site.World(door * 68, step * 2.5f)), Unity(site.Into), site.Name);
                        doors++;
                    }
                }
                for (int i = 0; i < site.Capacity; i++)
                {
                    ProbeLot(Unity(site.Bay(i)), Unity(site.Facing(i)), site.Name);
                    bayChecks++;
                }
                for (int floor = 0; floor + 1 < site.Floors; floor++)
                for (int ramp = 0; ramp < 2; ramp++)
                for (int step = 0; step < 24; step++)
                {
                    float z = ramp == 0 ? 96 : 104;
                    var a = Unity(site.World(10, z, floor));
                    var b = Unity(site.World(58, z, floor + 1));
                    ProbeLot(Vector3.Lerp(a, b, (step + .5f) / 24), (b - a).normalized, site.Name);
                    rampChecks++;
                }
            }
            void ProbeLot(Vector3 at, Vector3 forward, string name)
            {
                int overlap = Physics.OverlapBoxNonAlloc(at + Vector3.up * .98f, new Vector3(.94f, .72f, 2.08f),
                    hits, Quaternion.LookRotation(forward), 1, QueryTriggerInteraction.Ignore);
                if (Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 1.5f, (1 << 8) | (1 << 9)) &&
                    hit.collider.gameObject.layer == 9 && Mathf.Abs(hit.point.y - at.y) < .1f && overlap == 0) return;
                if (lotFailures++ < 12)
                    Debug.LogWarning($"BREAKWATER lot {name} at={at} surface={hit.collider?.name} " +
                        $"delta={hit.point.y - at.y:F2} obstacle={(overlap > 0 ? hits[0].name : "none")}");
            }
            Debug.Log($"BREAKWATER parking audit bays={bayChecks} ramps={rampChecks} approaches={doors} failures={lotFailures}");
            int failures = AuditParkingEdges() + AuditCircleEdges() + AuditMeadowbrook() + Mathf.Abs(deerBanks - coveredBanks) + AuditDrawbridge(clock) + shoulderFailures + (shoulderChecks == 0 ? 1 : 0) + junctionGaps + grassGaps + Mathf.Abs(driveways - drivewayHomes) + boreFaults + lotFailures + unsupported + blocked + gaps + missingHeads + badHeads + (checkedRails == 0 ? 1 : 0);
            Debug.Log($"BREAKWATER street audit samples={samples} unsupported={unsupported} obstructions={blocked} " +
                $"expressSamples={checkedRails} gaps={gaps} heads={heads.Count} missing={missingHeads} mismatches={badHeads} failures={failures}");
        }
    }
}
