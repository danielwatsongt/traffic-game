using Commute.Simulation;

// Read-only screen for short gaps opening in an existing queue. Count each
// observed follower/leader pair once per trip. Eligibility for a real power
// would still require clearance, downstream, timing and arbitration checks.
internal sealed class QueueAudit
{
    private readonly HashSet<(int lane, int car, int trip, int leader)> pairs = new();
    private readonly HashSet<(int lane, int car, int trip, int leader)> assessed = new();
    private readonly HashSet<(int lane, int car, int trip, int leader)> free = new();
    private readonly Dictionary<(int lane, int car, int trip, int leader), int> stopped = new();
    private int opportunities, secondsWithQueue, secondsWithLead, nextSample;

    internal void Observe(GodDirector d)
    {
        var c = d.Context;
        bool edge = d.Opportunities != opportunities;
        opportunities = d.Opportunities;
        if (c.Lane < 0) return;
        var cars = c.Traffic.OnLane(c.Lane);
        int slow = 0;
        bool moving = false;
        for (int i = 0; i < cars.Count; ++i)
        {
            var follower = cars[i];
            if (follower.Lane != c.Lane || follower.InJunction || follower.Displaced ||
                follower.Along < c.Along + 10 || follower.Along > c.Along + 120) continue;
            if (follower.Speed >= 2) { if (slow >= 2) moving = true; continue; }
            ++slow;
            if (i + 1 == cars.Count || follower.Kind != VehicleKind.Car || follower.Character != null ||
                follower.PreviousLane >= 0 || follower.SurfaceCommitted) continue;
            var leader = cars[i + 1];
            float gap = leader.Along - follower.Along;
            if (leader.Lane != c.Lane || leader.InJunction || leader.Displaced || leader.PreviousLane >= 0 ||
                gap < 5 || gap > 25) continue;
            var key = (c.Lane, follower.Id, follower.TripGeneration, leader.Id);
            if (leader.Speed < 2) stopped[key] = c.Tick;
            if (!stopped.TryGetValue(key, out int at) || c.Tick - at > 100 ||
                leader.Speed < follower.Speed + 1 || leader.Speed < 2) continue;
            pairs.Add(key);
            if (edge) assessed.Add(key);
            if (!d.Active.Any(r => r.Power.Group == "vehicle" && !r.Preparing)) free.Add(key);
        }
        if (c.Tick < nextSample) return;
        nextSample = c.Tick + 20;
        if (slow >= 2) ++secondsWithQueue;
        if (moving) ++secondsWithLead;
    }

    internal void Report() => Console.WriteLine($"QUEUES samples={secondsWithQueue} moving={secondsWithLead} " +
        $"stoppedPairs={stopped.Count} opening={pairs.Count} atEdge={assessed.Count} " +
        $"vehicleFree={free.Count} freeWithoutEdge={free.Except(assessed).Count()}");
}
