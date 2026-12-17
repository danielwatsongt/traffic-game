using Commute.Simulation;

internal static class PriorityChecks
{
    public static void Run(RoadNetwork graph)
    {
        if (!graph.IsBreakwater) throw new InvalidOperationException("Use --breakwater.");
        var side = graph.Lanes.Single(l => l.Name == "Store exit" && graph.Controls[l.To] == Control.Priority);
        var major = graph.Incoming[side.To].Select(id => graph.Lanes[id]).Where(l => l.Class == RoadClass.Arterial).ToArray();
        var exits = graph.LegalMovements[side.Id].Select(id => graph.Lanes[id])
            .Where(l => l.Class == RoadClass.Arterial).ToArray();
        var left = exits.First(l => graph.SignalLeftTurn(side, l));
        var right = exits.First(l => !graph.SignalLeftTurn(side, l) && graph.OutsideLane[l.Id] == l.Id);
        foreach (var turn in new[] { left, right })
        {
            int open = RunFlow(turn, 0);
            int busy = RunFlow(turn, 6);
            if (busy <= open || busy != RunFlow(turn, 6))
                throw new InvalidOperationException($"Side-street wait or replay failure for {turn.Id}.");
            Console.WriteLine($"Store {side.Id}->{turn.Id} entry ticks from stop: free {open}, through platoon {busy}.");
        }

        var circles = graph.Lanes.Where(l => l.Class == RoadClass.Circulating).ToArray();
        foreach (var lane in circles)
        {
            bool outside = graph.OutsideLane[lane.Id] == lane.Id;
            var options = graph.LegalMovements[lane.Id].Select(id => graph.Lanes[id]).ToArray();
            if (!options.Any(l => l.Class == RoadClass.Circulating))
                throw new InvalidOperationException($"Broken circle at {lane.Id}.");
            if (!outside && options.Any(l => l.Class != RoadClass.Circulating &&
                (l.Class != RoadClass.Arterial || graph.OutsideLane[l.Id] == l.Id)))
                throw new InvalidOperationException("Illegal inner exit.");
        }
        Console.WriteLine($"Checked {circles.Length} circulating lanes.");

        int RunFlow(Lane exit, int count)
        {
            var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
            if (!sim.RequiresStop(side) || major.Any(sim.RequiresStop))
                throw new InvalidOperationException("Priority stop assignment mismatch.");
            Driver Add(Lane entry, Lane departure, float distance, float speed)
            {
                var driver = new Driver { Id = sim.Drivers.Count + 1, Lane = entry.Id, Next = departure.Id,
                    Route = new[] { departure.Id }, Destination = departure.To, Along = entry.Length - distance,
                    Desired = 1, Headway = 1.4f, Speed = speed };
                sim.Drivers.Add(driver);
                return driver;
            }
            var minor = Add(side, exit, Traffic.RegionalStopSetback, 0);
            foreach (var lane in major)
            {
                var straight = graph.LegalMovements[lane.Id].Select(id => graph.Lanes[id])
                    .Single(l => l.Class == RoadClass.Arterial && l.To != lane.From);
                for (int k = 0; k < count; k++) Add(lane, straight, 36 + 50 * k, 14);
            }
            int stop = 0, accepted = -1;
            for (int tick = 1; tick <= 1400; tick++)
            {
                sim.Step(Array.Empty<Obstacle>());
                if (minor.Lane == side.Id && !minor.InJunction && minor.Speed < .05f) stop++;
                foreach (var through in sim.Drivers)
                    if (through != minor && graph.Lanes[through.Lane].To == side.To && through.Speed < .5f)
                        throw new InvalidOperationException("Priority stream stopped for the side street.");
                if (minor.InJunction && accepted < 0)
                {
                    if (stop < 16 || minor.Next != exit.Id)
                        throw new InvalidOperationException("Side street skipped stop or changed turn.");
                    accepted = tick;
                }
                if (minor.Lane == exit.Id) return accepted;
            }
            throw new InvalidOperationException($"No discharge: {minor.StopReason} {minor.Decision}.");
        }
    }
}
