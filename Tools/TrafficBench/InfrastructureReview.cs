using Commute.Simulation;
using System.Diagnostics;

internal static class InfrastructureReview
{
    public static int Run(RoadNetwork graph, int seed, int density, int seconds, bool pressure)
    {
        var sim = new Traffic(graph, seed, density);
        sim.ConfigureFleet(seed);
        var service = sim.Rail;
        var gates = graph.Rail.Crossings;
        var watches = gates.Select(_ => new Watch()).ToArray();
        foreach (var x in gates)
            Console.WriteLine($"{x.Id} road {x.Road} {x.Position} s={x.Along:F1} lanes={x.Lanes.Length}");
        if (pressure)
        {
            service.Settings.FreightMinLength = service.Settings.FreightMaxLength = 780;
            service.Settings.LightHeadway = 90;
            service.Settings.FreightHeadway = 150;
            service.Request(false, 1);
        }
        int simultaneous = 0, violations = 0, maxStopped = 0, completed = 0;
        int splitWait = 0, splitId = -1, splitLane = -1;
        var durations = new double[seconds * 20];
        for (int tick = 0; tick < durations.Length + 12000; tick++)
        {
            // Stop injecting demand and follow the original queued vehicles
            // until the last one clears. Services continue during this drain.
            bool drain = tick >= durations.Length;
            if (tick == durations.Length)
            {
                completed = sim.CompletedJourneys;
                sim.Target = 0;
            }
            if (drain && watches.All(w => w.Blocked.Count == 0)) break;
            if (tick == 600) sim.InitialFill = false;
            var start = Stopwatch.GetTimestamp();
            sim.Step(Array.Empty<Obstacle>());
            if (!drain) durations[tick] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            int closed = 0;
            for (int i = 0; i < gates.Length; i++)
            {
                var gate = service.Gates[i];
                var watch = watches[i];
                if (gate.Closed)
                {
                    closed++;
                    watch.MaxDuration = Math.Max(watch.MaxDuration, ++watch.Duration);
                    if (watch.Duration == 1) watch.Closures++;
                    watch.MaxQueue = Math.Max(watch.MaxQueue, sim.RailQueue(i));
                }
                else watch.Duration = 0;
                if (gate.Occupied && !gate.Protected) violations++;
                if (gate.Occupied) watch.Occupied++;
                if (watch.MaxDuration > 20 * 120 && !watch.Reported)
                {
                    Console.WriteLine($"Long closure {gates[i].Id} at {tick} phase {gate.Phase} waiting {gate.WaitingForRoad}");
                    watch.Reported = true;
                }
                foreach (var b in gates[i].Lanes)
                {
                    foreach (var car in sim.OnLane(b.Lane))
                    {
                        if (car.Lane != b.Lane || car.Displaced || car.InJunction) continue;
                        if (gate.Occupied && car.Along > b.Start - car.Length / 2 && car.Along < b.End + car.Length / 2)
                        {
                            if (violations++ < 3) Console.WriteLine($"CONFLICT tick {tick} {gates[i].Id} {car.Id} lane {b.Lane}");
                        }
                        if (!drain && gate.Closed && car.StoppedTicks > 10 && car.Along <= b.Stop + .1f && b.Stop - car.Along < 100)
                            watch.Blocked.TryAdd(car, tick);
                    }
                }
                if (tick % 20 == 0)
                {
                    foreach (var (car, since) in watch.Blocked)
                    {
                        if (car.Decision != "Arrived" && !car.InJunction &&
                            gates[i].Lanes.Any(b => b.Lane == car.Lane && car.Along < b.End)) continue;
                        watch.Blocked.Remove(car);
                        watch.Released++;
                        watch.LongestWait = Math.Max(watch.LongestWait, tick - since);
                    }
                }
            }
            simultaneous = Math.Max(simultaneous, closed);
            if (tick % 20 == 0)
                foreach (var rider in sim.Drivers)
                    if (rider.Splitting && rider.StoppedTicks > splitWait)
                    {
                        splitWait = rider.StoppedTicks;
                        splitId = rider.Id;
                        splitLane = rider.Lane;
                    }
            if (tick % 12000 == 11999)
            {
                var oldest = sim.Drivers.MaxBy(c => c.StoppedTicks);
                if (oldest == null) continue;
                maxStopped = Math.Max(maxStopped, oldest.StoppedTicks);
                Console.WriteLine($"t={(tick + 1)/20} journeys={sim.CompletedJourneys} stopped={oldest.StoppedTicks*.05:F1}s lane={oldest.Lane} {oldest.StopReason}");
            }
        }
        Array.Sort(durations);
        Console.WriteLine($"Longest sampled split stop {splitWait * Traffic.Dt:F1}s rider={splitId} lane={splitLane}");
        bool passed = violations == 0;
        for (int i = 0; i < gates.Length; i++)
        {
            var w = watches[i];
            int oldest = w.Blocked.Values.Select(t => sim.Tick - t).DefaultIfEmpty().Max();
            Console.WriteLine($"{gates[i].Id} cycles={w.Closures} longest={w.MaxDuration*.05:F1}s occupied={w.Occupied*.05:F1}s peak={w.MaxQueue} released={w.Released} maxWait={w.LongestWait*.05:F1}s pending={w.Blocked.Count} oldest={oldest*.05:F1}s");
            passed &= w.MaxDuration <= 2400 && w.Blocked.Count == 0 && (seconds < 900 || w.Occupied > 0);
        }
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} seed={seed} density={density} seconds={seconds} pressure={pressure} simultaneous={simultaneous} conflicts={violations} sampledLongestStop={maxStopped*.05:F1}s completed={completed} drain={(sim.Tick-durations.Length)*.05:F1}s p50/95/99={durations[durations.Length/2]:F3}/{durations[durations.Length*95/100]:F3}/{durations[durations.Length*99/100]:F3} ms");
        return passed ? 0 : 1;
    }

    private sealed class Watch
    {
        public int Duration, MaxDuration, Closures, Occupied, MaxQueue, Released, LongestWait;
        public bool Reported;
        public readonly Dictionary<Driver, int> Blocked = new();
    }
}
