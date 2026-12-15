using System.Numerics;
using Commute.Simulation;

// Fixed observer preserves visible trips without introducing a player obstruction.
// The screenshot supplies a demand and tick reference, not a recorded input trace.
internal static class RavineReview
{
    private sealed class Stats
    {
        public int Stopped, Peak, Served, QueuedTicks, SpillTicks, Oldest, Span;
        public readonly Dictionary<string, int> Reasons = new();
        public readonly List<int> Waits = new();
        public int P95 => Waits.Count == 0 ? 0 : Waits.OrderBy(t => t).ElementAt((Waits.Count - 1) * 95 / 100);
    }

    // Test actual 1.85 x 4.4 m traffic proxies at the junction, including the
    // entry and exit seams. Distinct streams can occupy a long connector at
    // different distances without their vehicle footprints overlapping.
    private readonly record struct Body(Vector2 Point, Vector2 Forward, int Lane, int Next, bool Inside)
    {
        public bool Overlaps(Body b)
        {
            Vector2 delta = b.Point - Point;
            if (delta.LengthSquared() > 25) return false;
            var a = this;
            return Overlap(a.Forward) && Overlap(Right(a.Forward)) && Overlap(b.Forward) && Overlap(Right(b.Forward));

            static Vector2 Right(Vector2 f) => new(f.Y, -f.X);
            static float Extent(Vector2 axis, Vector2 f) =>
                Traffic.CarLength * .5f * Math.Abs(Vector2.Dot(axis, f)) + .925f * Math.Abs(Vector2.Dot(axis, Right(f)));
            bool Overlap(Vector2 axis) => Math.Abs(Vector2.Dot(delta, axis)) < Extent(axis, a.Forward) + Extent(axis, b.Forward);
        }
    }

    public static int Run(RoadNetwork graph, int seed, int density, int seconds, int fillTicks)
    {
        const int node = 9;
        if (graph.Rail == null || seconds <= 0 || density <= 0 || fillTicks < 0)
            throw new ArgumentException("Use --sprint-2 with positive --density, --seconds and nonnegative --fill-ticks");
        int ticks = checked(seconds * 20);
        var sim = new Traffic(graph, seed, density) { CorridorDemand = .78f, VisibilityCenter = graph.Nodes[node] };
        var approaches = graph.Incoming[node].GroupBy(id => graph.Lanes[id].Road)
            .ToDictionary(g => g.Key, g => new Stats());
        var neighbors = graph.Outgoing[node].Select(id => graph.Lanes[id].To).Distinct().ToDictionary(n => n, _ => new Stats());
        var heads = new Driver[graph.Lanes.Length];
        var bodies = new List<Body>();
        var active = new Dictionary<Driver, (int lane, int exit)>();
        var waits = new Dictionary<Driver, int>();
        var movements = new Dictionary<(int lane, int exit), int>();
        int illegal = 0, conflictTicks = 0, busyTicks = 0, peak = 0, stoppedTicks = 0;
        Console.WriteLine($"RavineEast node={node} seed={seed} density={density} seconds={seconds} fillTicks={fillTicks} demand={sim.CorridorDemand} rail=on");
        for (int tick = 1; tick <= ticks; tick++)
        {
            if (tick == fillTicks + 1) sim.InitialFill = false;
            sim.Step(Array.Empty<Obstacle>());
            foreach (var stat in approaches.Values) stat.Stopped = stat.Span = 0;
            foreach (var stat in neighbors.Values) stat.Stopped = 0;
            foreach (int id in graph.Incoming[node]) heads[id] = null;
            bodies.Clear();
            bool busy = false;

            foreach (var car in sim.Drivers)
            {
                var lane = graph.Lanes[car.Lane];
                if (lane.To == node && (car.InJunction || lane.Length - car.Along < 6) ||
                    lane.From == node && !car.InJunction && car.Along < 6)
                {
                    sim.Pose(car, out var p, out var f);
                    var body = new Body(new Vector2(p.X, p.Z), Vector2.Normalize(new Vector2(f.X, f.Z)),
                        car.Lane, car.Next, car.InJunction);
                    foreach (var other in bodies)
                        if ((body.Inside || other.Inside) && body.Overlaps(other))
                        {
                            if (conflictTicks++ < 3) Console.WriteLine($"Overlap at {tick}: {body} and {other}");
                        }
                    bodies.Add(body);
                }
                if (lane.To != node)
                {
                    if (car.StoppedTicks > 0 && !car.InJunction && neighbors.TryGetValue(lane.To, out var nearby))
                        nearby.Stopped++;
                    continue;
                }

                var stat = approaches[lane.Road];
                if (car.InJunction)
                {
                    if (!graph.AllowsMovement(car.Lane, car.Next)) illegal++;
                    busy = true;
                    active[car] = (car.Lane, car.Next);
                }
                else if (car.StoppedTicks > 0)
                {
                    stat.Stopped++;
                    stat.Span = Math.Max(stat.Span, (int)(lane.Length - car.Along));
                    int wait = waits[car] = waits.GetValueOrDefault(car) + 1;
                    stat.Oldest = Math.Max(stat.Oldest, wait);
                    if (car.Along < 20) stat.SpillTicks++;
                }
                if (!car.InJunction && (heads[car.Lane] == null || heads[car.Lane].Along < car.Along))
                    heads[car.Lane] = car;
            }
            foreach (int id in graph.Incoming[node])
            {
                var head = heads[id];
                var lane = graph.Lanes[id];
                if (head == null || head.StoppedTicks == 0 || lane.Length - head.Along > 12) continue;
                var reasons = approaches[lane.Road].Reasons;
                string reason = string.IsNullOrEmpty(head.StopReason) ? "Unspecified" : head.StopReason;
                reasons[reason] = reasons.GetValueOrDefault(reason) + 1;
            }
            foreach (var (car, path) in active)
            {
                if (car.InJunction) continue;
                active.Remove(car);
                if (car.Lane != path.exit) illegal++;
                var stat = approaches[graph.Lanes[path.lane].Road];
                stat.Served++;
                waits.Remove(car, out int wait);
                stat.Waits.Add(wait);
                movements[path] = movements.GetValueOrDefault(path) + 1;
            }
            int stopped = 0;
            foreach (var stat in approaches.Values)
            {
                stopped += stat.Stopped;
                stat.Peak = Math.Max(stat.Peak, stat.Stopped);
                stat.QueuedTicks += stat.Stopped;
            }
            foreach (var stat in neighbors.Values) stat.QueuedTicks += stat.Stopped;
            stoppedTicks += stopped;
            peak = Math.Max(peak, stopped);
            if (busy) busyTicks++;
            if (tick == 7011 || tick == ticks)
                Console.WriteLine($"tick={tick} active={sim.Active} stopped={stopped} served={approaches.Values.Sum(a => a.Served)} " +
                    string.Join(" ", approaches.Select(p => $"road{p.Key}={p.Value.Stopped}({p.Value.Span}m)")));
        }
        foreach (var (road, s) in approaches)
        {
            var lanes = graph.Incoming[node].Where(id => graph.Lanes[id].Road == road);
            Console.WriteLine($"road={road} lanes={string.Join(',', lanes)} served={s.Served} stoppedCarSec={s.QueuedTicks * .05:F1} " +
                $"avg={s.QueuedTicks / (double)ticks:F1} peak={s.Peak} stoppedNearStartCarSec={s.SpillTicks * .05:F1} " +
                $"servedP95Wait={s.P95 * .05:F1}s maxWait={s.Oldest * .05:F1}s headSec=[" +
                string.Join(", ", s.Reasons.OrderByDescending(p => p.Value).Select(p => $"{p.Key}={p.Value * .05:F1}")) + "]");
        }
        Console.WriteLine("Exits " + string.Join(" ", movements.OrderBy(p => p.Key).Select(p => $"{p.Key.lane}->{p.Key.exit}={p.Value}")));
        Console.WriteLine("Neighbor mean stopped " + string.Join(" ", neighbors.Select(p => $"node{p.Key}={p.Value.QueuedTicks / (double)ticks:F1}")));
        Console.WriteLine($"Total served={approaches.Values.Sum(s => s.Served)} stoppedCarSec={stoppedTicks * .05:F1} " +
            $"avg={stoppedTicks / (double)ticks:F1} peak={peak} busy={busyTicks * 100d / ticks:F1}% trips={sim.CompletedJourneys} " +
            $"illegal={illegal} overlapPairTicks={conflictTicks}");
        return illegal + conflictTicks == 0 ? 0 : 1;
    }
}
