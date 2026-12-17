using Commute.Simulation;

// Diagnostic experiment only. Compare the same stopped queue against itself,
// without adding trips or changing the production Director or signal schedule.
internal static class QueueReleaseCheck
{
    private enum Treatment { Discover, Control, Pace, Reaction }
    private const int WatchTicks = 1200;
    private static readonly Obstacle[] Empty = Array.Empty<Obstacle>();

    public static void Run(RoadNetwork graph, int seed, int density)
    {
        if (graph.Trips == null) throw new ArgumentException("Use --sprint-2");
        int first = graph.Route(graph.Home, graph.Work, l => l.Length / l.Speed)[0];
        var route = new PlayerRouting(graph);
        var lanes = new[] { RoutePreference.Freeway, RoutePreference.Arterial, RoutePreference.Backroads }
            .SelectMany(choice => route.Search(null, first, 0, -1, -1, choice, null).Legs)
            .Select(l => graph.Lanes[l.DepartureLane]).Distinct().Where(l =>
            graph.Controls[l.To] == Control.Signal && !l.Auxiliary && !l.LeftPocket &&
            l.ChicaneCenter < 0 && l.Length > 100).ToArray();
        (int tick, int lane, int leader, int follower)? baseline = null;
        foreach (var treatment in Enum.GetValues<Treatment>())
        {
            var sim = new Traffic(graph, seed, density);
            sim.ConfigureFleet(seed);
            for (int i = 0; i < 600; ++i) sim.Step(Empty);
            sim.InitialFill = false;
            bool found = false;
            var waiting = new List<(Lane lane, Driver head, Driver second)>();
            for (int i = 0; !found && i < 2400; ++i)
            {
                waiting.Clear();
                foreach (var lane in lanes)
                {
                    if (sim.SignalFor(lane) != SignalAspect.Red || sim.BlockedJunctions.Contains(lane.To)) continue;
                    var line = sim.OnLane(lane.Id);
                    if (line.Count < 2 || line[0].Along < 25) continue;
                    var head = line[^1];
                    var second = line[^2];
                    bool Stopped(Driver car) => car.Lane == lane.Id && car.Kind == VehicleKind.Car &&
                        car.Character == null && car.PreviousLane < 0 && !car.InJunction && !car.Displaced &&
                        !car.SurfaceCommitted && car.Speed < .05f && car.StoppedTicks >= 20;
                    if (!Stopped(head) || !Stopped(second) || head.Next < 0 ||
                        lane.Length - head.Along > 9 || head.Along - second.Along > 13 ||
                        !float.IsPositiveInfinity(head.FleetLimit)) continue;
                    var receiver = graph.Lanes[head.Next];
                    if (!graph.AllowsMovement(lane.Id, head.Next) ||
                        sim.OnLane(receiver.Id).Any(c => c.Along < 20)) continue;
                    waiting.Add((lane, head, second));
                }
                if (baseline.HasValue && baseline.Value.tick == sim.Tick)
                {
                    var b = baseline.Value;
                    var match = waiting.Single(x => x.lane.Id == b.lane && x.head.Id == b.leader && x.second.Id == b.follower);
                    Measure(sim, match.lane, match.head, match.second, treatment, seed);
                    found = true;
                    break;
                }
                sim.Step(Empty);
                if (baseline.HasValue) continue;
                foreach (var (lane, head, second) in waiting)
                {
                    if (!sim.Green(lane) || head.Speed <= .05f || head.Speed > .25f) continue;
                    // Discovery runs one tick past the stop. Restart each trial
                    // from the identical seed and treat only the final red tick,
                    // before the first green movement commits the vehicle.
                    baseline = (sim.Tick - 1, lane.Id, head.Id, second.Id);
                    Console.WriteLine($"SITE seed={seed} n={density} lane={lane.Id} tick={sim.Tick - 1}");
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                if (baseline != null) throw new InvalidOperationException("Missing matched queue");
                Console.WriteLine($"NO SITE seed={seed} n={density}");
                return;
            }
        }
    }

    private static void Measure(Traffic sim, Lane lane, Driver head, Driver second, Treatment treatment, int seed)
    {
        var initial = sim.OnLane(lane.Id).Where(c => c.Lane == lane.Id && c.Speed < .05f).ToArray();
        var served = new HashSet<int>();
        int launch = -1, exit = -1, at = sim.Tick;
        bool firstGreen = true;
        for (int i = 0; i < WatchTicks; ++i)
        {
            bool eligible = head.Lane == lane.Id && !head.InJunction && head.PreviousLane < 0 &&
                !head.SurfaceCommitted && (i == 0 || sim.Green(lane));
            head.Pace = treatment == Treatment.Pace && eligible ? .78f : 1;
            head.FleetLimit = treatment == Treatment.Reaction && eligible && i < 25 ?
                head.Along : float.PositiveInfinity;
            sim.Step(Empty);
            firstGreen &= sim.Green(lane);
            if (firstGreen)
                foreach (var car in initial)
                    if (car.InJunction && car.Lane == lane.Id) served.Add(car.Id);
            if (launch < 0 && second.Speed > 2) launch = i + 1;
            if (exit < 0 && (second.InJunction || second.Lane != lane.Id)) exit = i + 1;
        }
        Console.WriteLine($"QUEUE seed={seed} lane={lane.Id} n={sim.Target} tick={at} " +
            $"head={head.Id} follower={second.Id} stopped={initial.Length} mode={treatment} launchTicks={launch} " +
            $"leftLaneTicks={exit} throughOnGreen={served.Count}");
    }
}
