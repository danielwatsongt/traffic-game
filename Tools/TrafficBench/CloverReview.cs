using Commute.Simulation;
using System.Numerics;

// Seed 197, northeast A, road 195. Measure decisions at the fork separately
// from actual downstream exits. Cars that spawn partway along do not count
// as new diversions, but do contribute to queue time.
internal static class CloverReview
{
    public static void Run(RoadNetwork graph, int seed, int density, int seconds, int fillTicks)
    {
        if (graph.Trips == null || seconds <= 0 || density <= 0 || fillTicks < 0)
            throw new ArgumentException("Use --sprint-2 with positive --density, --seconds and nonnegative --fill-ticks");
        var sim = new Traffic(graph, seed, density)
        {
            CorridorDemand = .78f, VisibilityCenter = new Vector3(-1737.208f, 25.71f, -1597.273f)
        };
        var name = graph.Lanes.Single(l => l.Road == 195 && l.Side == 0).Name;
        var previous = new Dictionary<int, int>();
        var diverted = new HashSet<int>();
        int main = 0, straight = 0, transfer = 0, returned = 0, switched = 0;
        int stopped = 0, loopStopped = 0, outerStopped = 0, peak = 0;
        var queued = new HashSet<int>();
        int mergePeak = 0, discharged = 0;
        int ticks = checked(seconds * 20);
        Console.WriteLine($"{name} seed={seed} density={density} seconds={seconds} fillTicks={fillTicks}");
        for (int tick = 1; tick <= ticks; tick++)
        {
            if (tick == fillTicks + 1) sim.InitialFill = false;
            sim.Step(Array.Empty<Obstacle>());
            int queue = 0, mergeQueue = 0;
            foreach (var car in sim.Drivers)
            {
                var lane = graph.Lanes[car.Lane];
                if (lane.Distributor && lane.Name == name && car.Speed < 1)
                {
                    queue++;
                    // Separate the reported loop merge and its next exit from
                    // traffic entering A via the outer ramp farther downstream.
                    if (lane.Road >= 195 && lane.Road <= 198) loopStopped++;
                    if (lane.Road >= 200 && lane.Road <= 201) outerStopped++;
                }
                if (lane.Road >= 172 && lane.Road <= 174 && car.Speed < 1 && !car.InJunction)
                {
                    mergeQueue++;
                    queued.Add(car.Id);
                }
                // Count actual forward departures, excluding despawns and relocations.
                if (lane.Road == 175 && previous.GetValueOrDefault(car.Id, -1) == 174 && queued.Remove(car.Id))
                    discharged++;
                int before = previous.GetValueOrDefault(car.Id, -1);
                if (before == lane.Road) continue;
                previous[car.Id] = lane.Road;
                if (before == 171 && lane.Road == 172) main++;
                if (before == 171 && lane.Road == 193)
                {
                    diverted.Add(car.Id);
                    var exit = car.Route.Skip(car.RouteIndex).Select(id => graph.Lanes[id])
                        .FirstOrDefault(l => !l.Distributor);
                    if (exit?.Freeway == true) straight++;
                    else if (exit != null) transfer++;
                }
                if (!lane.Distributor && diverted.Remove(car.Id))
                {
                    if (lane.Road == 173) returned++;
                    else switched++;
                }
            }
            mergePeak = Math.Max(mergePeak, mergeQueue);
            peak = Math.Max(peak, queue);
            stopped += queue;
            if (tick == 5107 || tick == ticks)
                Console.WriteLine($"tick={tick} main={main} plannedReturn={straight} plannedTransfer={transfer} " +
                    $"returned={returned} switched={switched} pending={diverted.Count} peak={peak} " +
                    $"stoppedCarSec={stopped * Traffic.Dt:F1} loopCarSec={loopStopped * Traffic.Dt:F1} " +
                    $"outerCarSec={outerStopped * Traffic.Dt:F1} stoppedNow={queue} " +
                    $"mergePeak={mergePeak} mergeNow={mergeQueue} queuedThrough175={discharged}");
        }
    }
}
