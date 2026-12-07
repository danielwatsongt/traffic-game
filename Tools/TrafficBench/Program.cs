
using System.Diagnostics;
using Commute.Simulation;

var city = City.FirstCommute();
var graph = city.Bake();
Console.WriteLine($"City: {graph.Nodes.Length} nodes, {graph.Lanes.Length} lanes");
foreach (bool freeway in new[] { false, true })
{
    double kilometers = city.Streets.Where(road => road.Freeway == freeway)
        .Sum(road => road.Center.Zip(road.Center.Skip(1),
            (a, b) => System.Numerics.Vector3.Distance(a, b)).Sum()) / 1000;
    Console.WriteLine($"{(freeway ? "Freeway" : "Surface")} centerline: {kilometers:F2} km");
}
if (args.Contains("--endurance"))
{
    Environment.ExitCode = Endurance.Run(graph, args);
    return;
}
var bottleneck = graph.Lanes.First(lane => lane.From == graph.Home && lane.Speed == 18);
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
