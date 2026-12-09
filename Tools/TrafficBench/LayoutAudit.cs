using System.Numerics;
using Commute.Simulation;

internal static class LayoutAudit
{
    private const int CellSize = 32;
    private readonly record struct Segment(int Road, Vector3 From, Vector3 To);

    public static int Run(City city)
    {
        if (city.Terrain is { } terrain)
        {
            var samples = Enumerable.Range(0, 101).SelectMany(x => Enumerable.Range(0, 101)
                .Select(z => terrain.NaturalHeight(x * 60 - 3000, z * 60 - 3000))).ToArray();
            Console.WriteLine($"Natural terrain {samples.Min():F1} to {samples.Max():F1} m; " +
                $"home {city.Nodes[city.Home].Y:F1} m; work {city.Nodes[city.Work].Y:F1} m.");
            foreach (var group in city.Streets.GroupBy(road => road.Class))
            {
                var slopes = group.SelectMany(road => road.Center.Zip(road.Center.Skip(1), (a, b) =>
                    Math.Abs(b.Y - a.Y) / Math.Max(.1f, new Vector2(b.X - a.X, b.Z - a.Z).Length())))
                    .OrderBy(slope => slope).ToArray();
                Console.WriteLine($"{group.Key} grade p95 {slopes[(int)(slopes.Length * .95)]:P1}, max {slopes[^1]:P1}.");
            }
        }
        var steepest = city.Streets.Select((road, id) => (id, road, grade: road.Center.Zip(
            road.Center.Skip(1), (a, b) => Math.Abs(b.Y - a.Y) /
                Math.Max(.1f, new Vector2(b.X - a.X, b.Z - a.Z).Length())).Max()));
        foreach (var (id, road, grade) in steepest.Where(item => item.grade > .095f)
            .OrderByDescending(item => item.grade).Take(10))
            Console.WriteLine($"Steep section {id} {road.Class} {road.From}->{road.To} " +
                $"{road.Center[0]} to {road.Center[^1]}: {grade:P1}.");
        var cells = new Dictionary<(int, int), List<Segment>>();
        var conflicts = new Dictionary<(int, int), (float clearance, Vector3 point)>();
        for (int id = 0; id < city.Streets.Count; id++)
        {
            var road = city.Streets[id];
            var pavement = road.Pavement;
            for (int i = 1; i < pavement.Length; i++)
            {
                var a = pavement[i - 1];
                var b = pavement[i];
                for (int x = Cell(Math.Min(a.X, b.X)); x <= Cell(Math.Max(a.X, b.X)); x++)
                for (int z = Cell(Math.Min(a.Z, b.Z)); z <= Cell(Math.Max(a.Z, b.Z)); z++)
                {
                    if (!cells.TryGetValue((x, z), out var near)) cells[(x, z)] = near = new();
                    foreach (var other in near)
                    {
                        if (other.Road == id) continue;
                        if (!Intersection(a, b, other.From, other.To, out var here, out var there)) continue;
                        float clearance = Math.Abs(here.Y - there.Y);
                        if (clearance >= 5.4f) continue;
                        var key = (other.Road, id);
                        if (!conflicts.TryGetValue(key, out var worst) || clearance < worst.clearance)
                            conflicts[key] = (clearance, here);
                    }
                    near.Add(new Segment(id, a, b));
                }
            }
        }
        string Describe(int roadId)
        {
            var road = city.Streets[roadId];
            return $"{roadId}:{road.Class} {road.From}->{road.To} max {road.Center.Max(p => p.Y):F1}";
        }
        foreach (var ((a, b), (clearance, point)) in conflicts.OrderBy(item => item.Value.clearance))
            Console.WriteLine($"{Describe(a)} x {Describe(b)} at {point.X:F0},{point.Z:F0}, clearance {clearance:F1} m");
        Console.WriteLine($"{conflicts.Count} road pairs with centerline crossings below clearance.");
        return conflicts.Count > 0 ? 1 : 0;
    }

    private static int Cell(float value) => (int)MathF.Floor(value / CellSize);
    private static float Cross(Vector3 a, Vector3 b) => a.X * b.Z - a.Z * b.X;

    private static bool Intersection(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out Vector3 here, out Vector3 there)
    {
        var u = b - a;
        var v = d - c;
        var w = c - a;
        float denominator = Cross(u, v);
        here = there = Vector3.Zero;
        if (Math.Abs(denominator) < .001f) return false;
        float s = Cross(w, v) / denominator;
        float t = Cross(w, u) / denominator;
        if (s < 0 || s > 1 || t < 0 || t > 1) return false;
        here = a + u * s;
        there = c + v * t;
        return true;
    }
}
