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
                    if (overlap > 0 && blocked++ < 10)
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
            int badHeads = 0;
            var covered = new HashSet<int>(heads.Select(h => h.Lane.Id));
            int missingHeads = roads.Lanes.Count(l => roads.Controls[l.To] == Control.Signal && !covered.Contains(l.Id));
            var clock = new Traffic(roads, 197, 0);
            for (int tick = 0; tick < 960; tick++)
            {
                clock.Step(System.Array.Empty<Obstacle>());
                UpdateSignals(clock);
                foreach (var head in heads)
                {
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
            int failures = unsupported + blocked + gaps + missingHeads + badHeads + (checkedRails == 0 ? 1 : 0);
            Debug.Log($"BREAKWATER street audit samples={samples} unsupported={unsupported} obstructions={blocked} " +
                $"expressSamples={checkedRails} gaps={gaps} heads={heads.Count} missing={missingHeads} mismatches={badHeads} failures={failures}");
        }
    }
}
