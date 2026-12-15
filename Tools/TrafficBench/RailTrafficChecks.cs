using Commute.Simulation;

// Exercise the actual lane bindings in both directions, independent of city
// demand. Place the same convoy just before warning on every approach.
internal static class RailTrafficChecks
{
    private const int Seed = 197;

    public static int Run(RoadNetwork graph)
    {
        if (graph.Rail == null) throw new ArgumentException("Use the regional world.", nameof(graph));
        BlockedExit(graph);
        Convoys(graph);
        RegionalQueueRecovery(graph);
        return 0;
    }

    // Reproduce the long-stop cases from the seed-197 Windows observer control.
    // Each probe starts on the actual approach with an empty surrounding network.
    private static void RegionalQueueRecovery(RoadNetwork graph)
    {
        var sim = new Traffic(graph, Seed, 0) { VisibilityCenter = graph.Nodes[36] };
        Driver Place(int id, int lane, int destination, params int[] route)
        {
            var car = new Driver
            {
                Id = id, Lane = lane, Along = graph.Lanes[lane].Length - Traffic.RegionalStopSetback,
                Destination = destination, Route = route, Desired = 1, Headway = 1.1f, ChangeTick = -100
            };
            sim.Drivers.Add(car);
            return car;
        }

        var west = Place(10, 120, 14, 83);
        west.Along = 40;
        west.Speed = 9;
        var turn = Place(11, 371, 14, 120, 83);
        var missed = Place(12, 369, 189, 397);
        var visible = Place(19, 122, 36);
        sim.Step(new[] { new Obstacle(120, 53, 58, 0) });
        if (west.Lane != 120 || turn.Next != 120)
            throw new InvalidOperationException("Optional move into a lane with no onward movement");
        if (missed.Next != 62 || !graph.AllowsMovement(missed.Lane, missed.Next))
            throw new InvalidOperationException("Missed-turn recovery at D4");

        for (int i = 0; i < 3000; i++)
        {
            sim.Step(Array.Empty<Obstacle>());
            if (missed.Decision == "Arrived" && visible.Lane != 122 && turn.Lane != 371) break;
        }
        if (missed.Decision != "Arrived" || visible.Lane == 122 || turn.Lane == 371)
            throw new InvalidOperationException("Stranded approach or visible destination");
        Console.WriteLine("Bench lane selection, D4 route repair and visible trip extension passed");
    }

    private static Driver Add(Traffic sim, RailBinding lane, float behind, float speed)
    {
        var car = new Driver
        {
            Id = sim.Drivers.Count + 1,
            Lane = lane.Lane,
            Along = lane.Stop - behind,
            Speed = speed,
            Destination = sim.Network.Lanes[lane.Lane].To,
            Route = Array.Empty<int>(),
            Desired = 1,
            Headway = 1.1f,
            // Isolate each approach from discretionary overtaking.
            ChangeTick = int.MaxValue
        };
        sim.Drivers.Add(car);
        return car;
    }

    private static void BlockedExit(RoadNetwork graph)
    {
        var sim = new Traffic(graph, Seed, 0);
        var checks = new List<(RailBinding binding, Driver car)>();
        var stopped = new List<Obstacle>();
        foreach (var crossing in graph.Rail.Crossings)
        foreach (var lane in crossing.Lanes)
        {
            if (sim.Rejoin(new Driver(), lane.Lane, lane.Start, 0, Array.Empty<Obstacle>()))
                throw new InvalidOperationException($"Rejoined on tracks at {crossing.Id}");
            var car = Add(sim, lane, 15, 6);
            checks.Add((lane, car));
            stopped.Add(new Obstacle(lane.Lane, lane.End + 4, lane.End + 9, 0));
        }

        for (int tick = 0; tick < 200; tick++)
        {
            sim.Step(stopped);
            foreach (var check in checks)
                if (check.car.Along > check.binding.Stop)
                    throw new InvalidOperationException($"Entered blocked crossing on lane {check.car.Lane}");
        }
        foreach (var check in checks)
            if (check.car.Speed != 0 || check.car.Along < check.binding.Stop - .1f)
                throw new InvalidOperationException($"Missed rail stop line on lane {check.car.Lane}");

        for (int tick = 0; tick < 900; tick++) sim.Step(Array.Empty<Obstacle>());
        foreach (var check in checks)
            if (check.car.Along < check.binding.End + Traffic.CarLength)
                throw new InvalidOperationException($"Failed to resume on lane {check.car.Lane}");
        Console.WriteLine($"Rail spillback and recovery passed on {checks.Count} lanes");
    }

    private static void Convoys(RoadNetwork graph)
    {
        var sim = new Traffic(graph, Seed, 0);
        var timetable = new RailService(graph.Rail, Seed);
        var crossings = graph.Rail.Crossings;
        var queues = new List<(int gate, RailBinding lane, Driver committed, Driver lead, Driver tail)>();
        var started = new bool[crossings.Length];
        var observed = new bool[crossings.Length];
        var opened = new int[crossings.Length];
        int drained = 0;

        for (int tick = 1; tick < 6000; tick++)
        {
            timetable.Step(tick);
            for (int i = 0; i < crossings.Length; i++)
            {
                if (started[i] || timetable.Gates[i].WarningTick != tick) continue;
                started[i] = true;
                foreach (var lane in crossings[i].Lanes)
                {
                    var committed = Add(sim, lane, 1, 8);
                    var lead = Add(sim, lane, 19, 7);
                    Add(sim, lane, 34, 6);
                    var tail = Add(sim, lane, 49, 5);
                    queues.Add((i, lane, committed, lead, tail));
                }
            }

            sim.Step(Array.Empty<Obstacle>());
            for (int i = 0; i < crossings.Length; i++)
            {
                if (!started[i] || opened[i] != 0) continue;
                var gate = sim.Rail.Gates[i];
                if (gate.Occupied && sim.RailQueue(i) >= crossings[i].Lanes.Length * 2)
                    observed[i] = true;
                if (!gate.Closed) opened[i] = tick;
            }

            drained = 0;
            foreach (var q in queues)
            {
                var gate = sim.Rail.Gates[q.gate];
                if (opened[q.gate] == 0)
                {
                    if (gate.Arm > 0 && q.committed.Along <= q.lane.End + Traffic.CarLength * .5f)
                        throw new InvalidOperationException($"Arm lowered on a car on lane {q.lane.Lane}");
                    if (q.lead.Along > q.lane.Stop || q.tail.Along > q.lane.Stop)
                        throw new InvalidOperationException($"Crossed a warning on lane {q.lane.Lane}");
                    continue;
                }
                if (q.tail.Along > q.lane.End + Traffic.CarLength) drained++;
                else if (tick - opened[q.gate] > 400)
                    throw new InvalidOperationException($"Queue failed to drain on lane {q.lane.Lane}");
            }
            if (drained == queues.Count && observed.All(value => value)) break;
        }
        if (drained != queues.Count || !observed.All(value => value))
            throw new InvalidOperationException("Missing closure, queue or release on a rail approach");
        Console.WriteLine($"Rail warnings, committed clearance and queue discharge passed at {crossings.Length} gates ({drained} lanes)");
    }
}
