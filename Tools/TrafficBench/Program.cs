
using System.Diagnostics;
using Commute.Simulation;

int Option(string key, int fallback)
{
    var index = Array.IndexOf(args, key);
    return index >= 0 ? int.Parse(args[index + 1]) : fallback;
}

var city = args.Contains("--breakwater") ? City.Breakwater(Option("--seed", City.DefaultWorldSeed))
    : args.Contains("--sprint-0") ? City.FirstCommute()
    : args.Contains("--sprint-2") ? City.FreewayRevolution(Option("--seed", City.DefaultWorldSeed))
    : City.BuildingTheCity(Option("--seed", City.DefaultWorldSeed), Option("--blocks", 13));
var graph = city.Bake();
if (args.Contains("--publish-world"))
{
    BreakwaterPackage.Publish(graph, args[Array.IndexOf(args,"--publish-world")+1]);
    return;
}
if (args.Contains("--curb-checks")) { CurbChecks.Run(graph); return; }
if (args.Contains("--breakwater-guides")) { Environment.ExitCode = BreakwaterGuideChecks.Run(graph); return; }
if (args.Contains("--breakwater-world")) { BreakwaterWorldChecks.Run(city,graph,args.Contains("--export-atlas") ? args[Array.IndexOf(args,"--export-atlas")+1] : null); return; }
if (args.Contains("--breakwater-parking"))
{
    BreakwaterParkingChecks.Run(graph,Option("--density",3000),Option("--seconds",3600),args.Contains("--wave"),
        Option("--traffic-seed",197), Option("--households",100),
        args.Contains("--parking-focus") ? args[Array.IndexOf(args,"--parking-focus")+1] : null, Option("--parking-share",100));
    return;
}
if (args.Contains("--freight-checks"))
{
    FreightChecks.Run(graph, Option("--density", 3000), Option("--seconds", 60));
    return;
}
if (args.Contains("--breakwater-rail")) { BreakwaterRailChecks.Run(graph); return; }
if (args.Contains("--priority-checks"))
{
    PriorityChecks.Run(graph);
    return;
}
if (args.Contains("--breakwater-freeways"))
{
    BreakwaterFreewayChecks.Run(city, graph);
    return;
}
if (args.Contains("--matrix-checks"))
{
    ActiveMatrix.Check(graph);
    return;
}
if (args.Contains("--east-review")) { FlowChecks.East(graph); return; }
if (args.Contains("--flow-checks")) { FlowChecks.Run(graph); return; }
if (args.Contains("--active-matrix"))
{
    int[] targets = args.Skip(Array.IndexOf(args, "--active-matrix") + 1)
        .TakeWhile(arg => !arg.StartsWith("--", StringComparison.Ordinal)).Select(int.Parse).ToArray();
    Environment.ExitCode = ActiveMatrix.Run(graph, Option("--traffic-seed", 197), Option("--seconds", 600),
        targets.Length == 0 ? new[] { 3000, 5000, 10000 } : targets, args.Contains("--replay"),
        Option("--drain-seconds", 0), graph.IsBreakwater && !args.Contains("--no-parking"),
        args.Contains("--trace-lanes") ? args[Array.IndexOf(args, "--trace-lanes") + 1]
            .Split(',').Select(int.Parse).Distinct().ToArray() : Array.Empty<int>(),
        args.Contains("--flow-export") ? args[Array.IndexOf(args, "--flow-export") + 1] : null);
    return;
}
if (args.Contains("--patrol-pass-check"))
{
    RoadblockCheck.Patrol(graph, Option("--traffic-seed", 197), Option("--density", 3000));
    return;
}
if (args.Contains("--roadblock-check"))
{
    RoadblockCheck.Run(graph, Option("--traffic-seed", 197), Option("--density", 3000));
    return;
}
if (args.Contains("--wrong-way-check"))
{
    WrongWayCheck.Run(graph, Option("--traffic-seed", 197), Option("--density", 3000), !args.Contains("--disabled"));
    return;
}
if (args.Contains("--queue-release-check"))
{
    QueueReleaseCheck.Run(graph, Option("--traffic-seed", 197), Option("--density", 3000));
    return;
}
if (args.Contains("--corridor-checks"))
{
    Environment.ExitCode = CorridorChecks.Run(city, graph);
    return;
}
if (args.Contains("--rail-power-checks"))
{
    Environment.ExitCode = RailPowerChecks.Run();
    return;
}
if (args.Contains("--world-checks"))
{
    Environment.ExitCode = WorldChecks.Run(city, graph);
    return;
}
if (args.Contains("--fleet-checks"))
{
    Environment.ExitCode = FleetChecks.Run(graph);
    return;
}
if (args.Contains("--signal-checks"))
{
    Environment.ExitCode = SignalChecks.Run();
    return;
}
if (args.Contains("--clover-review"))
{
    CloverReview.Run(graph, Option("--traffic-seed", 197), Option("--density", 3000),
        Option("--seconds", 900), Option("--fill-ticks", 278));
    return;
}
if (args.Contains("--ravine-review"))
{
    Environment.ExitCode = RavineReview.Run(graph, Option("--traffic-seed", 197),
        Option("--density", 3000), Option("--seconds", 600), Option("--fill-ticks", 600));
    return;
}
if (args.Contains("--rail-service-checks"))
{
    Environment.ExitCode = RailServiceChecks.Run(graph.Rail) | RailTrafficChecks.Run(graph);
    return;
}
if (args.Contains("--infrastructure"))
{
    Environment.ExitCode = InfrastructureReview.Run(graph, Option("--traffic-seed", 197),
        Option("--density", 1000), Option("--seconds", 1800), args.Contains("--pressure"));
    return;
}
if (args.Contains("--director-review"))
{
    Environment.ExitCode = DirectorReview.Run(graph, args);
    return;
}
if (args.Contains("--intersection-review"))
{
    Environment.ExitCode = IntersectionReview.Run(graph);
    return;
}
int review = Array.IndexOf(args, "--freeway-review");
if (city.IsFreewayRevolution && review >= 0 && review + 1 < args.Length)
{
    FreewayReview.Run(graph, args[review + 1]);
    return;
}
int mapFile = Array.IndexOf(args, "--map");
if (city.IsFreewayRevolution && mapFile >= 0 && mapFile + 1 < args.Length)
{
    LayoutMap.Write(args[mapFile + 1], city, graph);
    return;
}
if (args.Contains("--movements") && graph.Trips is { } region)
{
    for (int i = 0; i < region.Movements.Length; i++)
    {
        var test = region.Movements[i];
        var route = graph.MovementRoute(test);
        Console.WriteLine($"{i:D2} {test.Name}: {string.Join(",", route)}");
        if (route.Length == 0) Environment.ExitCode = 1;
    }
    return;
}
if (args.Contains("--layout-audit"))
{
    Environment.ExitCode = LayoutAudit.Run(city);
    return;
}
Console.WriteLine($"City: {graph.Nodes.Length} nodes, {graph.JunctionCount} junctions, {graph.Lanes.Length} lanes");
foreach (bool freeway in new[] { false, true })
{
    double kilometers = city.Streets.Where(road => road.Freeway == freeway)
        .Sum(road => road.Center.Zip(road.Center.Skip(1),
            (a, b) => System.Numerics.Vector3.Distance(a, b)).Sum()) / (city.IsFreewayRevolution && freeway ? 2000 : 1000);
    Console.WriteLine($"{(freeway ? "Freeway" : "Surface")} centerline: {kilometers:F2} km");
}
var connectivity = graph.CommuteConnectivity();
Console.WriteLine($"From home: {connectivity.reachable}/{graph.Nodes.Length}; to home: {connectivity.returning}/{graph.Nodes.Length}");
if (connectivity.reachable != graph.Nodes.Length || connectivity.returning != graph.Nodes.Length)
{
    Environment.ExitCode = 1;
    return;
}
if (args.Contains("--routing-bench"))
{
    var traffic = new Traffic(graph, city.WorldSeed ?? City.DefaultWorldSeed, Option("--density", 3000));
    var empty = Array.Empty<Obstacle>();
    for (int i = 0; i < 600; i++) traffic.Step(empty);

    var gps = new Navigation(graph);
    var first = graph.Lanes[graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0]];
    var spawn = first.At(13, out var heading);
    gps.Match(spawn, heading);
    int laneId = gps.MatchedLane;
    float remaining = gps.Remaining;
    int startTick = traffic.Tick;
    long start = Stopwatch.GetTimestamp();
    gps.Update(traffic, laneId, remaining, (int)RoutePreference.Arterial);
    double initialMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    if (gps.Plans.Any(route => route == null)) throw new InvalidOperationException("Missing spawn route");
    Console.WriteLine($"Routing spawn lane {laneId}, traffic {traffic.Active}/{traffic.Target}: " +
        $"initial report and three preference searches {initialMs:F2} ms");

    const int updates = 200;
    var candidateRefreshTicks = new List<int>();
    var reportTicks = new List<int>();
    var fastestMs = new List<double>();
    for (int i = 0; i <= updates; i++)
    {
        var previousReport = gps.ReportedTraffic;
        if (i > 0)
        {
            var freeway = gps.Plans[(int)RoutePreference.Freeway];
            var backroads = gps.Plans[(int)RoutePreference.Backroads];
            traffic.Step(empty);
            gps.Update(traffic, laneId, remaining, (int)RoutePreference.Arterial);
            if (freeway != gps.Plans[(int)RoutePreference.Freeway] &&
                backroads != gps.Plans[(int)RoutePreference.Backroads])
                candidateRefreshTicks.Add(traffic.Tick - startTick);
        }
        if (i == 0 || previousReport != gps.ReportedTraffic)
        {
            reportTicks.Add(traffic.Tick - startTick);
            // Time the search an eligible offer would request, without expiry or cooldown.
            for (int query = 0; query < 8; query++)
            {
                start = Stopwatch.GetTimestamp();
                var fastest = gps.FindFastestRoute();
                fastestMs.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if (fastest == null) throw new InvalidOperationException("Missing fastest spawn route");
            }
        }
    }
    fastestMs.RemoveAt(0);
    fastestMs.Sort();
    Console.WriteLine($"Routing fastest at fixed spawn, {fastestMs.Count} warm queries: " +
        $"p50 {fastestMs[fastestMs.Count / 2]:F2} ms, p95 {fastestMs[(int)Math.Ceiling(fastestMs.Count * .95) - 1]:F2} ms");
    Console.WriteLine($"Routing report tick offsets [{string.Join(", ", reportTicks)}]; " +
        $"inactive preference refresh offsets [{string.Join(", ", candidateRefreshTicks)}]");
    return;
}
if (args.Contains("--world-only"))
{
    var traffic = new Traffic(graph, city.WorldSeed ?? City.DefaultWorldSeed, 0);
    var gps = new Navigation(graph);
    int first = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0];
    gps.Update(traffic, first, graph.Lanes[first].Length, 0);
    string[] labels = { "Arterial", "Freeway", "Backroads" };
    for (int i = 0; i < gps.Routes.Length; i++)
    {
        var route = gps.Routes[i].Select(id => graph.Lanes[id]).ToArray();
        Console.WriteLine($"{labels[i]}: {route.Sum(lane => lane.Length) / 1000:F2} km; " +
            $"{route.Sum(lane => lane.Length / lane.Speed):F0} s lane time; " +
            $"{route.Where(lane => lane.Freeway).Sum(lane => lane.Length) / 1000:F2} km freeway");
    }
    if (gps.Routes.Any(route => route.Length == 0) ||
        !gps.Routes[1].Any(id => graph.Lanes[id].Freeway) ||
        gps.Routes[0].SequenceEqual(gps.Routes[2]))
        Environment.ExitCode = 1;
    return;
}
if (args.Contains("--endurance"))
{
    Environment.ExitCode = Endurance.Run(graph, args.Skip(Array.IndexOf(args, "--endurance")).ToArray(), Option("--endurance-seconds", 1800));
    return;
}
var bottleneck = graph.Lanes.Where(lane => lane.From == graph.Home).OrderByDescending(lane => lane.Speed).First();
foreach (int count in new[] { 100, 500, 1000 })
foreach (bool obstructed in new[] { false, true })
{
    var sim = new Traffic(graph, 197, count);
    var empty = Array.Empty<Obstacle>();
    var obstacles = new[] { new Obstacle(bottleneck.Id, bottleneck.Length * .54f,
        bottleneck.Length * .54f + 5, 0) };
    for (int i = 0; i < 900; i++) sim.Step(empty);
    var elapsed = new double[1200];
    uint hash = 2166136261;
    int minimum = sim.Active, peakQueue = 0;
    long allocated = GC.GetAllocatedBytesForCurrentThread();
    var timer = Stopwatch.StartNew();
    for (int i = 0; i < elapsed.Length; i++)
    {
        long start = Stopwatch.GetTimestamp();
        sim.Step(obstructed && i < 900 ? obstacles : empty);
        elapsed[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        minimum = Math.Min(minimum, sim.Active);
        int stopped = 0;
        foreach (var driver in sim.Drivers)
        {
            hash = (hash ^ (uint)driver.Id) * 16777619;
            hash = (hash ^ (uint)driver.Lane) * 16777619;
            hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(driver.Along)) * 16777619;
            if (driver.Lane == bottleneck.Id && driver.Speed < .5f) stopped++;
        }
        peakQueue = Math.Max(stopped, peakQueue);
    }
    timer.Stop();
    Array.Sort(elapsed);
    Console.WriteLine($"{(obstructed ? "Obstruction" : "Steady")} {count} target, min {minimum}, final {sim.Active}; " +
        $"p50 {elapsed[599]:F2} ms, p95 {elapsed[1139]:F2} ms, p99 {elapsed[1187]:F2} ms; " +
        $"{elapsed.Length / timer.Elapsed.TotalSeconds:F0} ticks/s; " +
        $"{(GC.GetAllocatedBytesForCurrentThread() - allocated) / elapsed.Length} bytes/tick; " +
        $"peak stopped on test lane {peakQueue}; hash {hash:x8}");
}
