using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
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
            for (int tick = 0; tick < 960; tick++)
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
            int failures = boreFaults + lotFailures + unsupported + blocked + gaps + missingHeads + badHeads + (checkedRails == 0 ? 1 : 0);
            Debug.Log($"BREAKWATER street audit samples={samples} unsupported={unsupported} obstructions={blocked} " +
                $"expressSamples={checkedRails} gaps={gaps} heads={heads.Count} missing={missingHeads} mismatches={badHeads} failures={failures}");
        }
    }
}
