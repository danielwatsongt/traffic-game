using System.Diagnostics;
using System.Numerics;
using Commute.Simulation;

internal static class Endurance
{
    private record struct Sample(int Id, int Lane, int Next, bool Crossing, Vector3 Position, Vector3 Heading);
    private const float CellSize = 5;

    public static int Run(RoadNetwork graph, string[] args, int seconds = 1800)
    {
        bool passed = true;
        var targets = args.Skip(1).TakeWhile(value => !value.StartsWith("--", StringComparison.Ordinal)).Select(int.Parse).ToArray();
        foreach (int target in targets.Length == 0 ? new[] { 300, 700, 1000, 2500, 5000 } : targets)
        {
            int ticks = Math.Clamp(seconds, 60, 3600) * 20;
            var sim = new Traffic(graph, 197, target);
            var previous = new Dictionary<int, (Sample sample, int stopped)>();
            var cells = new Dictionary<(int, int), int>();
            var samples = new Sample[target];
            var nextInCell = new int[target];
            var timings = new double[ticks];
            int illegal = 0, jumps = 0, wrongHeading = 0, overlaps = 0, persistent = 0;
            int maxStopped = 0, minActive = target, longStopsEnded = 0;
            string longestStop = "";
            var priorContacts = new HashSet<(int, int)>();
            var contacts = new HashSet<(int, int)>();
            var contactSites = new Dictionary<(int fromA, int toA, int fromB, int toB), (int ticks, Vector3 first)>();
            using var process = Process.GetCurrentProcess();
            long managedStart = GC.GetTotalMemory(true);
            for (int i = 0; i < ticks; i++)
            {
                long start = Stopwatch.GetTimestamp();
                sim.Step(Array.Empty<Obstacle>());
                timings[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (i >= 600) minActive = Math.Min(minActive, sim.Active);
                cells.Clear();
                contacts.Clear();
                int index = 0;
                foreach (var car in sim.Drivers)
                {
                    sim.Pose(car, out var position, out var heading);
                    var sample = new Sample(car.Id, car.Lane, car.Next, car.InJunction, position, heading);
                    int stopped = 0;
                    if (previous.TryGetValue(car.Id, out var prior))
                    {
                        if (prior.sample.Lane != car.Lane &&
                            !(car.PreviousLane == prior.sample.Lane && graph.LaneChanges[prior.sample.Lane].Contains(car.Lane)) &&
                            !(prior.sample.Crossing && prior.sample.Next == car.Lane))
                            illegal++;
                        var motion = position - prior.sample.Position;
                        if (!float.IsFinite(position.LengthSquared()) || motion.LengthSquared() > 2.6f * 2.6f)
                            jumps++;
                        if (motion.LengthSquared() > .1f * .1f &&
                            Vector3.Dot(Vector3.Normalize(motion), heading) < .5f)
                        {
                            if (wrongHeading++ == 0)
                                Console.WriteLine($"First heading deviation at {i * Traffic.Dt:F2}s: " +
                                    $"{prior.sample} -> {sample}, lane change from {car.PreviousLane}");
                        }
                        stopped = car.Speed < .25f ? prior.stopped + 1 : 0;
                        if (stopped == 0 && prior.stopped >= 120 / Traffic.Dt) longStopsEnded++;
                        if (stopped > maxStopped)
                        {
                            maxStopped = stopped;
                            longestStop = $"car {car.Id}, lane {car.Lane}, next {car.Next}, " +
                                $"{car.StopReason}, at {(i + 1) * Traffic.Dt:F1}s";
                        }
                    }
                    previous[car.Id] = (sample, stopped);
                    var cell = ((int)MathF.Floor(position.X / CellSize), (int)MathF.Floor(position.Z / CellSize));
                    for (int x = cell.Item1 - 1; x <= cell.Item1 + 1; x++)
                    for (int z = cell.Item2 - 1; z <= cell.Item2 + 1; z++)
                    {
                        if (!cells.TryGetValue((x, z), out int other)) continue;
                        for (; other >= 0; other = nextInCell[other])
                        {
                            var candidate = samples[other];
                            if (!Overlap(sample, candidate)) continue;
                            var pair = (Math.Min(sample.Id, candidate.Id), Math.Max(sample.Id, candidate.Id));
                            contacts.Add(pair);
                            overlaps++;
                            if (!priorContacts.Contains(pair)) continue;
                            persistent++;
                            var first = sample.Lane < candidate.Lane ? sample : candidate;
                            var second = sample.Lane < candidate.Lane ? candidate : sample;
                            var key = (first.Lane, first.Crossing ? first.Next : -1, second.Lane, second.Crossing ? second.Next : -1);
                            contactSites.TryGetValue(key, out var hit);
                            contactSites[key] = (hit.ticks + 1, hit.ticks == 0 ? first.Position : hit.first);
                            if (persistent == 1)
                                Console.WriteLine($"First consecutive overlap at {i * Traffic.Dt:F1}s: {sample} and {candidate}");
                        }
                    }
                    nextInCell[index] = cells.TryGetValue(cell, out int head) ? head : -1;
                    cells[cell] = index;
                    samples[index++] = sample;
                }
                (priorContacts, contacts) = (contacts, priorContacts);
                if (i % 600 == 0)
                {
                    var live = sim.Drivers.Select(car => car.Id).ToHashSet();
                    foreach (int id in previous.Keys.Where(id => !live.Contains(id)).ToArray())
                        previous.Remove(id);
                }
                if ((i + 1) % 12000 == 0)
                    Console.WriteLine($"{target} target, {(i + 1) * Traffic.Dt / 60:F0} min, active {sim.Active}, " +
                        $"freeway {sim.Drivers.Count(car => graph.Lanes[car.Lane].Freeway)}, " +
                        $"stopped {sim.Drivers.Count(car => car.Speed < .25f)}, journeys {sim.CompletedJourneys}, " +
                        $"overlap ticks {overlaps}, jumps {jumps}; " +
                        string.Join(", ", sim.Drivers.Where(car => car.StoppedTicks > 20)
                            .GroupBy(car => car.StopReason).Select(group => $"{group.Key}={group.Count()}")));
            }
            var longest = sim.Drivers.MaxBy(car => car.StoppedTicks);
            foreach (var site in contactSites.OrderByDescending(item => item.Value.ticks).Take(12))
            {
                var (fromA, toA, fromB, toB) = site.Key;
                Console.WriteLine($"Contact {site.Value.ticks} consecutive samples | " +
                    $"{graph.Lanes[fromA].Name} {fromA}->{toA} vs {graph.Lanes[fromB].Name} {fromB}->{toB} " +
                    $"first at {site.Value.first}");
            }
            if (longest != null && longest.StoppedTicks * Traffic.Dt > 120)
            {
                int node = graph.Lanes[longest.Lane].To;
                foreach (int id in graph.Incoming[node])
                {
                    foreach (var car in sim.Drivers.Where(car => car.Lane == id)
                        .OrderByDescending(car => car.Along).Take(2))
                        Console.WriteLine($"Approach {id} #{car.Id} next {car.Next} " +
                            $"left {graph.Lanes[id].Length - car.Along:F3} crossing {car.InJunction} " +
                            $"connector {car.ConnectorT:F1} speed {car.Speed:F2} wait {car.WaitTicks} " +
                            $"stopped {car.StoppedTicks * Traffic.Dt:F1} {car.StopReason} blocker {car.BlockingId}");
                }
            }
            foreach (var car in sim.Drivers.OrderByDescending(car => car.StoppedTicks).Take(3))
                Console.WriteLine($"Longest current stop: car {car.Id}, lane {car.Lane}, next {car.Next}, " +
                    $"station {car.Along:F2}/{graph.Lanes[car.Lane].Length:F2}, {car.StoppedTicks * Traffic.Dt:F1}s, " +
                    $"{car.StopReason}, blocker {car.BlockingId}, crossing {car.InJunction}");
            Array.Sort(timings);
            process.Refresh();
            Console.WriteLine($"Peak stop location: {longestStop}. Stops of at least 120s that ended: {longStopsEnded}.");
            Console.WriteLine($"{target} min active {minActive}, max stop {maxStopped * Traffic.Dt:F1}s, " +
                $"illegal {illegal}, jumps {jumps}, heading deviations {wrongHeading}, " +
                $"overlap samples {overlaps}, consecutive {persistent}, " +
                $"p95 {timings[(int)(ticks * .95)]:F3}ms, " +
                $"managed change {(GC.GetTotalMemory(true) - managedStart) / 1048576d:F1}MiB, process working set {process.WorkingSet64 / 1048576d:F1}MiB");
            passed &= illegal == 0 && jumps == 0 && wrongHeading == 0 && persistent == 0 && sim.CompletedJourneys > 0;
        }
        return passed ? 0 : 1;
    }

    private static bool Overlap(Sample a, Sample b)
    {
        var delta = a.Position - b.Position;
        if (MathF.Abs(delta.Y) > .85f || delta.LengthSquared() > 24) return false;
        var aForward = Vector2.Normalize(new Vector2(a.Heading.X, a.Heading.Z));
        var bForward = Vector2.Normalize(new Vector2(b.Heading.X, b.Heading.Z));
        var aRight = new Vector2(aForward.Y, -aForward.X);
        var bRight = new Vector2(bForward.Y, -bForward.X);
        var separation = new Vector2(delta.X, delta.Z);
        return Intersects(aForward) && Intersects(aRight) && Intersects(bForward) && Intersects(bRight);

        bool Intersects(Vector2 axis)
        {
            float extent = (MathF.Abs(Vector2.Dot(axis, aForward)) + MathF.Abs(Vector2.Dot(axis, bForward))) * 2.2f +
                (MathF.Abs(Vector2.Dot(axis, aRight)) + MathF.Abs(Vector2.Dot(axis, bRight))) * .925f;
            return MathF.Abs(Vector2.Dot(axis, separation)) < extent - .10f;
        }
    }
}
