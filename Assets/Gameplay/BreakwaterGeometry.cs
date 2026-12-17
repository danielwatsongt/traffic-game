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
                        .ToArray();
                    lane.At(lane.Length, out var approach);
                    var right = System.Numerics.Vector3.Cross(System.Numerics.Vector3.UnitY, approach);
                    var left = branches.OrderBy(l => System.Numerics.Vector3.Dot(
                        l.At(Mathf.Min(l.Length, 30), out _) - roads.Nodes[lane.To], right)).First();
                    bool westFirst = left.Name.StartsWith("Exit 9 Crown West", System.StringComparison.Ordinal);
                    ExpressBoard(lane, Mathf.Max(5, lane.Length * .2f),
                        westFirst ? "←  CROWN WEST    /    EAST  →" : "←  CROWN EAST    /    WEST  →",
                        westFirst ? "ADDED LANE    /    SIGNAL" : "SIGNAL    /    ADDED LANE");
                }
                if (!lane.Freeway || roads.OutsideLane[lane.Id] != lane.Id) continue;
                var exit = roads.LegalMovements[lane.Id].Select(id => roads.Lanes[id])
                    .FirstOrDefault(l => l.Class == RoadClass.Ramp);
                if (exit == null) continue;
                if (exit.Name == "Exit 9 Spine off" && roads.LegalMovements[exit.Id].Any(next =>
                    roads.Lanes[next].Name?.StartsWith("Exit 9 Crown West", System.StringComparison.Ordinal) == true))
                {
                    ExpressBoard(lane, Mathf.Max(10, lane.Length - 225), "EXIT 9    CROWN  →",
                        "EAST SIGNAL   /   WEST FREE FLOW");
                    continue;
                }
                string name = string.IsNullOrWhiteSpace(exit.Name) ? "EXIT" : exit.Name.ToUpperInvariant();
                ExpressBoard(lane, Mathf.Max(10, lane.Length - 120), name + "  →", null);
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
