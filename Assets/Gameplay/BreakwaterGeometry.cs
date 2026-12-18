using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private readonly Dictionary<(int x, int z), (List<Vector3> vertices, List<int> triangles)> barriers = new();

        private static bool IsExpress(City.Street street) =>
            street.Name?.StartsWith("Spine Express", System.StringComparison.Ordinal) == true;

        private City.Street juniperSlip, ranchSlip;

        // The two approaches are trimmed over 50 m back. A convex junction
        // would pave the entire hillside. Follow the two actual zipper paths
        // instead, pairing sections by remaining distance near the merge.
        private void RampMerge(City.Street branch, bool elevated)
        {
            int node = branch.To;
            var exit = roads.Lanes[roads.Outgoing[node].Single()];
            var main = roads.Lanes[roads.Incoming[node].Single(id => roads.Lanes[id].Name != branch.Name)];
            var slip = roads.Lanes[roads.Incoming[node].Single(id => roads.Lanes[id].Name == branch.Name)];
            var left = roads.Movement(main.Id, exit.Id);
            var right = roads.Movement(slip.Id, exit.Id);
            float half = branch.HalfPavement;
            float split = 0;
            while (split < right.Length && N3.Distance(left.At(left.Length - split, out _),
                       right.At(right.Length - split, out _)) < 2 * half) split++;
            int fork = Mathf.CeilToInt((Mathf.Max(left.Length, right.Length) - split) / 2);
            int end = fork + Mathf.CeilToInt(split / 2);

            Vector3 Edge(Lane lane, Lane path, int i, int side)
            {
                if (i == 0 || i == end)
                {
                    var street = city.Streets[i == 0 ? lane.Road : exit.Road];
                    return Unity(City.DeckPoint(street, i == 0 ? street.Pavement.Length - 1 : 0,
                        side * street.HalfPavement)) + Vector3.up * City.RoadHeight;
                }
                float at = i <= fork ? (path.Length - split) * i / fork :
                    path.Length - split * (end - i) / (end - fork);
                var p = path.At(at, out var forward);
                return Unity(p) + Vector3.up * City.RoadHeight +
                    Vector3.Cross(Vector3.up, Unity(forward)).normalized * (half * side);
            }

            var outerLeft = new Vector3[end + 1];
            var outerRight = new Vector3[end + 1];
            var innerLeft = new Vector3[fork + 1];
            var innerRight = new Vector3[fork + 1];
            for (int i = 0; i <= end; i++)
            {
                outerLeft[i] = Edge(main, left, i, -1);
                outerRight[i] = Edge(slip, right, i, 1);
                if (i > fork) continue;
                innerLeft[i] = Edge(main, left, i, 1);
                innerRight[i] = Edge(slip, right, i, -1);
            }
            // Place the nose exactly on the first shared cross-section so
            // a graded merge cannot leave a crack at the tip of the divide.
            innerLeft[fork] = innerRight[fork] = (outerLeft[fork] + outerRight[fork]) * .5f;

            void Band(Vector3[] a, Vector3[] b, int start, int last, Material material)
            {
                var v = new Vector3[2 * (last - start + 1)];
                var triangles = new List<int>();
                for (int i = start; i <= last; i++)
                {
                    int j = 2 * (i - start);
                    v[j] = a[i];
                    v[j + 1] = b[i];
                    if (j > 0) Quad(triangles, j - 1, j - 2, j + 1, j);
                }
                Surface("Ramp merge", v, triangles, material, material != white, verge: material == Grass);
                if (elevated && material == Road)
                {
                    var rows = Enumerable.Range(0, last - start + 1);
                    DeckShell(v, triangles, rows.Select(i => 2*i)
                        .Concat(rows.Reverse().Select(i => 2*i+1)).ToArray());
                }
            }

            Band(outerLeft, innerLeft, 0, fork, Road);
            Band(innerRight, outerRight, 0, fork, Road);
            Band(outerLeft, outerRight, fork, end, Road);
            if (elevated)
            {
                // Keep the physical rail audit on the real perimeter, including
                // both sides of the open wedge between the approach decks.
                junctionOutlines[node] = outerLeft.Concat(outerRight.Reverse())
                    .Concat(innerRight).Concat(innerLeft.Reverse().Skip(1))
                    .Select(p => Numeric(p - Vector3.up * City.RoadHeight)).ToArray();
                // Fade out the divider once there is only room for one lane.
                var divider = new List<N3>();
                for (int i = fork; i <= end && Vector3.Distance(outerLeft[i], outerRight[i]) > 2*half + 2; i++)
                    divider.Add(Numeric((outerLeft[i] + outerRight[i]) * .5f));
                if (divider.Count > 4) Strip(divider.ToArray(), -.075f, .075f, .02f, white, false, true);
                Support(Unity(roads.Nodes[node]), 2.1f, roads);
            }

            // Tie both graded shoulders into the terrain, tapering the inside
            // pair together where the triangular grass island runs out.
            void Border(Vector3[] edge, Vector3[] opposite, int side, bool inside)
            {
                int last = edge.Length - 1;
                var shoulder = elevated ? null : new Vector3[last + 1];
                var toe = elevated ? null : new Vector3[last + 1];
                Vector3 previousRail = default;
                var stripeA = new Vector3[last + 1];
                var stripeB = new Vector3[last + 1];
                for (int i = 0; i <= last; i++)
                {
                    var p = edge[i];
                    var normal = Vector3.Cross(Vector3.up, edge[Mathf.Min(i+1,last)] - edge[Mathf.Max(i-1,0)]).normalized;
                    stripeA[i] = p - normal * (side * .35f + .075f) + Vector3.up * .019f;
                    stripeB[i] = p - normal * (side * .35f - .075f) + Vector3.up * .019f;
                    if (elevated)
                    {
                        var rail = p - Vector3.up * City.RoadHeight;
                        if (!inside || i != last) rail -= normal * (side * .1f);
                        if (i > 0) BarrierBox(previousRail, rail, false);
                        previousRail = rail;
                        continue;
                    }
                    shoulder[i] = ManageableShoulder(p, normal * side, 3.6f);
                    toe[i] = VergeEnd(shoulder[i], normal * side);
                    if (!inside) continue;
                    var middle = (p + opposite[i]) * .5f;
                    float width = Vector3.Distance(p, middle);
                    middle.y = Mathf.Lerp(middle.y, TerrainSurface(middle), Mathf.Clamp01(width / 12));
                    if (width < 12)
                    {
                        toe[i] = middle;
                        shoulder[i] = Vector3.Lerp(p, middle, .3f);
                    }
                }
                Band(stripeA, stripeB, 0, last, white);
                if (elevated) return;
                Band(side > 0 ? edge : shoulder, side > 0 ? shoulder : edge, 0, last, Grass);
                Band(side > 0 ? shoulder : toe, side > 0 ? toe : shoulder, 0, last, Grass);
            }
            Border(outerLeft, outerRight, -1, false);
            Border(outerRight, outerLeft, 1, false);
            Border(innerLeft, innerRight, 1, true);
            Border(innerRight, innerLeft, -1, true);
        }

        private void BuildBreakwaterWater()
        {
            creek = Tint(Grass, new Color(.12f, .44f, .56f));
            // Only the water surface is drawn. Deck and shoreline heights determine
            // which surfaces remain exposed, with no collider across the sea.
            MakeMesh("Pacific and lagoon", new[] {
                new Vector3(-8000, 0, -6600), new Vector3(-8000, 0, 6600),
                new Vector3(-2800, 0, -6600), new Vector3(-2800, 0, 6600)
            }, new List<int> { 0, 1, 2, 1, 3, 2 }, creek, false);
            var bed = new List<N3>();
            for (int x = -3150; x <= 6000; x += 10)
                bed.Add(new N3(x, BreakwaterLand.RiverLevel(x), BreakwaterLand.RiverZ(x)));
            Strip(bed.ToArray(), -60, 60, .01f, creek, false);
        }

        // A kilometre of barrier should not create several hundred Physics actors.
        // Bake both sides and the ends into a static collision mesh per map cell.
        private void BarrierBox(Vector3 a, Vector3 b, bool parapet)
        {
            Vector3 run = b - a;
            if (run.sqrMagnitude < .0001f) return;
            Vector3 d = Vector3.Cross(Vector3.up, run).normalized * (parapet ? .215f : .16f);
            Vector3 trim = run.normalized * .06f;
            a -= trim;
            b += trim;
            BarrierSpan(a - d, a + d, b - d, b + d, parapet);
        }

        private void BarrierSpan(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool parapet)
        {
            var key = (Mathf.FloorToInt(a.x / 250), Mathf.FloorToInt(a.z / 250));
            if (!barriers.TryGetValue(key, out var batch))
                barriers[key] = batch = (new List<Vector3>(), new List<int>());
            var v = batch.vertices;
            var t = batch.triangles;
            int i = v.Count;
            Vector3 lift = Vector3.up * (parapet ? 1.17f : .85f);
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            v.Add(a + lift); v.Add(b + lift); v.Add(c + lift); v.Add(d + lift);
            Quad(t, i, i + 1, i + 2, i + 3);
            Quad(t, i + 4, i + 6, i + 5, i + 7);
            Quad(t, i, i + 2, i + 4, i + 6);
            Quad(t, i + 1, i + 5, i + 3, i + 7);
            Quad(t, i, i + 4, i + 1, i + 5);
            Quad(t, i + 2, i + 3, i + 6, i + 7);
        }

        private void ExpressBarrier(City.Street street, float side)
        {
            // The offset uses exactly the pavement cross-section at every sample,
            // including vertical curves. Shared corners prevent gaps at tile seams.
            Vector3 Edge(int index, float offset) => Unity(City.DeckPoint(street, index, side + offset));
            for (int i = 1; i < street.Pavement.Length; i++)
                BarrierSpan(Edge(i - 1, -.21f), Edge(i - 1, .21f), Edge(i, -.21f), Edge(i, .21f), true);
        }

        private void FinishBarrierMeshes()
        {
            foreach (var pair in barriers)
                MakeMesh("Barrier " + pair.Key, pair.Value.vertices.ToArray(), pair.Value.triangles, Concrete, true);
            barriers.Clear();
        }

        private void BreakwaterSigns()
        {
            foreach (var lane in roads.Lanes)
            {
                if (IsExpress(city.Streets[lane.Road]))
                {
                    foreach (int id in roads.Incoming[lane.From])
                    {
                        if (!roads.AllowsMovement(id, lane.Id)) continue;
                        var entry = roads.Lanes[id];
                        ExpressBoard(entry, Mathf.Max(8, entry.Length - 310), "SPINE EXPRESS  /  NEXT 9 CROWN",
                            "BYPASS B  11  S  /  NO TOLL");
                        if (entry.Length > 180)
                            ExpressBoard(entry, entry.Length - 70, "←  EXPRESS  /  NEXT 9 CROWN", "NO EXITS  B  11  S");
                    }
                    ExpressBoard(lane, Mathf.Max(10, lane.Length - 215), "EXPRESS ENDS", "MERGE RIGHT  /  9 CROWN");
                    continue;
                }
                if (lane.Class == RoadClass.Ramp && roads.LegalMovements[lane.Id].Any(next =>
                    roads.Lanes[next].Name?.StartsWith("Exit 9 Crown West", System.StringComparison.Ordinal) == true))
                {
                    var branches = roads.LegalMovements[lane.Id].Select(id => roads.Lanes[id])
                        .Where(l => l.Name?.StartsWith("Exit 9 Crown", System.StringComparison.Ordinal) == true)
                        .OrderBy(l => BreakwaterGuides.ForkSide(roads, lane, l) == ManeuverArrow.SlightLeft ? 0 : 1)
                        .ToArray();
                    string Terminal(Lane l) => BreakwaterGuides.AddedLane(roads, l) ? "ADDED LANE" :
                        roads.Controls[l.To] == Control.Signal ? "SIGNAL" : "MERGE";
                    if (branches.Length == 2)
                        ExpressBoard(lane, Mathf.Max(5, lane.Length * .2f),
                            "← " + BreakwaterGuides.Destination(roads, lane, branches[0]).ToUpperInvariant() +
                            "  /  " + BreakwaterGuides.Destination(roads, lane, branches[1]).ToUpperInvariant() + " →",
                            Terminal(branches[0]) + "    /    " + Terminal(branches[1]));
                }
                if (lane.Name == "Meadowbrook on")
                {
                    var added = roads.Lanes[roads.LegalMovements[lane.Id].Single()];
                    ExpressBoard(lane, 55, "PERIMETER WEST  ↑", null);
                    ExpressBoard(added, added.Length * .22f, "←  RIGHT LANE ENDS", null);
                    continue;
                }
                if (!lane.Freeway && !lane.Distributor) continue;
                if (lane.Name == "Narrows")
                {
                    var following = roads.Lanes[roads.LegalMovements[lane.Id][0]];
                    int count = roads.Lanes[roads.OutsideLane[lane.Id]].Side + 1;
                    bool split = following.Name != lane.Name;
                    if (split || count == 3)
                    {
                        string name = BreakwaterGuides.NarrowsExit(roads, lane).ToUpperInvariant();
                        var center = Unity(lane.At(lane.Length * .46f, out var bearing));
                        var right = Vector3.Cross(Vector3.up, Unity(bearing)).normalized;
                        var curb = center + right * ((count - .5f - lane.Side) * lane.Width + 1);
                        Sign(name + "  ↑", center + Vector3.up * 6.5f, Unity(bearing), signBlue, lane.Width - .15f,
                            roads, curb);
                    }
                    else if ((count == 5 && lane.Side == 0 || count == 4 &&
                             roads.OutsideLane[lane.Id] == lane.Id) &&
                             roads.Lanes[roads.OutsideLane[following.Id]].Side < count - 1)
                    {
                        ExpressBoard(lane, lane.Length * .36f, lane.Side == 0 ? "LEFT LANE ENDS  →" :
                            "←  RIGHT LANE ENDS", null);
                    }
                    continue;
                }
                if (roads.OutsideLane[lane.Id] != lane.Id) continue;
                var turns = roads.LegalMovements[lane.Id].Select(id => roads.Lanes[id]).ToArray();
                if (turns.Any(l => l.Name == "Narrows"))
                {
                    var left = roads.Lanes[roads.Outgoing[lane.To].First(i => roads.Lanes[i].Side == 0)];
                    var right = roads.Lanes[roads.OutsideLane[left.Id]];
                    ExpressBoard(lane, lane.Length * .53f, "NARROWS  /  5 LANES TO 3",
                        "← " + BreakwaterGuides.NarrowsExit(roads, left).ToUpperInvariant() +
                        "     " + BreakwaterGuides.NarrowsExit(roads, right).ToUpperInvariant() + " →");
                }
                var exit = turns.FirstOrDefault(l => l.Class == RoadClass.Ramp && (!lane.Distributor || !l.Distributor));
                if (exit == null) continue;
                string label = BreakwaterGuides.Destination(roads, lane, exit).ToUpperInvariant();
                bool leftExit = BreakwaterGuides.ForkSide(roads, lane, exit) == ManeuverArrow.SlightLeft;
                string guide = leftExit ? "←  " + label : label + "  →";
                bool fork = exit.Name == "Exit 9 Spine off" && roads.LegalMovements[exit.Id].Any(next =>
                    roads.Lanes[next].Name?.StartsWith("Exit 9 Crown West", System.StringComparison.Ordinal) == true);
                // A short link can sit immediately after another decision.
                // Warn before it on each continuous feeding carriageway.
                if (lane.Length < 175)
                    foreach (int id in roads.FeederLanes[lane.Id])
                    {
                        var prior = roads.Lanes[id];
                        if (prior.Name != lane.Name || prior.Length < 310) continue;
                        ExpressBoard(prior, prior.Length - 278, guide, "NEXT JUNCTION");
                    }
                // The Spine North board belongs past the adjacent South flyover.
                float minStation = exit.Name?.StartsWith("B direct 1/1 ", System.StringComparison.Ordinal) == true ? 34 : 4;
                ExpressBoard(lane, Mathf.Max(minStation, lane.Length - 205), guide,
                    fork ? "WEST AND EAST  /  FORK AHEAD" : null);
            }
        }

        private void ExpressBoard(Lane lane, float along, string text, string second)
        {
            var point = Unity(lane.At(along, out var tangent));
            var forward = Unity(tangent);
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var street = city.Streets[lane.Road];
            float offset = (lane.Side - (street.Lanes - 1) * .5f) * lane.Width;
            var basePoint = point + right * (street.HalfPavement - offset - .18f) + Vector3.up * City.RoadHeight;
            var top = point + Vector3.up * (second == null ? 6.4f : 7.55f);
            Sign(text, top, forward, signBlue, 9.3f, roads, basePoint);
            if (second != null)
                Sign(second, top - Vector3.up * 1.08f, forward, Dark, 9.3f, roads, basePoint);
        }
    }
}
