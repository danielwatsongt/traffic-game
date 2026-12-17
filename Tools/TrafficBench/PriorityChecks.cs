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
            int truck = RunFlow(turn, 0, true);
            Console.WriteLine($"Store {side.Id}->{turn.Id} entry ticks from stop: free {open}, through platoon {busy}, loaded {truck}.");
        }
        var delayed = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var driver = new Driver { Id = 59, Lane = side.Id, Along = side.Length - Traffic.RegionalStopSetback,
            WaitTicks = 1100, SurfaceStopTicks = 1100, StopReason = "Approach priority",
            Desired = 1, Headway = 1.4f, Route = new[] { left.Id }, Next = left.Id, Destination = left.To };
        delayed.Drivers.Add(driver);
        delayed.Step(Array.Empty<Obstacle>());
        if (driver.Next != right.Id || driver.Route[0] != driver.Next ||
            driver.Route.Length < 2 || graph.Lanes[driver.Route[1]].To == side.To ||
            graph.Lanes[driver.Route[^1]].To != left.To)
            throw new InvalidOperationException("Reroute failed to bind a legal right and recovery route.");

        var circles = graph.Lanes.Where(l => l.Class == RoadClass.Circulating).ToArray();
        if (!circles.Any(l => l.Side == 1) || !circles.Any(l => graph.Lanes[graph.OutsideLane[l.Id]].Side == 0))
            throw new InvalidOperationException("Need both a single and dual lane circle.");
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
        int entries = 0;
        foreach (var approach in graph.Lanes.Where(l => graph.Controls[l.To] == Control.Roundabout &&
                     l.Class != RoadClass.Circulating))
        {
            var ring = graph.Lanes[graph.LegalMovements[approach.Id].Single()];
            var onCircle = graph.Lanes[graph.Incoming[approach.To].Single(id =>
                graph.Lanes[id].Class == RoadClass.Circulating && graph.Lanes[id].Side == ring.Side)];
            if (!graph.AllowsMovement(onCircle.Id, ring.Id))
                throw new InvalidOperationException($"Unreachable circulating lane {ring.Id}.");
            var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
            var entering = new Driver { Id = 1, Lane = approach.Id, Next = ring.Id,
                Route = new[] { ring.Id }, Destination = ring.To, Desired = 1, Headway = 1.4f,
                Along = approach.Length - Traffic.RegionalStopSetback };
            var circulating = new Driver { Id = 2, Lane = onCircle.Id, Next = ring.Id,
                Route = new[] { ring.Id }, Destination = ring.To, Desired = 1, Headway = 1.4f,
                Speed = 5, Along = onCircle.Length - Traffic.RegionalStopSetback - 1 };
            sim.Drivers.Add(entering);
            sim.Drivers.Add(circulating);
            if (sim.RequiresStop(approach)) throw new InvalidOperationException("Circle is yield controlled.");
            for (int tick = 0; tick < 500 && entering.Lane != ring.Id; tick++)
            {
                sim.Step(Array.Empty<Obstacle>());
                if (entering.SurfaceCommitted && circulating.Lane == onCircle.Id)
                    throw new InvalidOperationException($"Entered a contested circular movement at {ring.Id}.");
            }
            if (entering.Lane != ring.Id || circulating.Lane != ring.Id)
                throw new InvalidOperationException($"Circle {ring.Id} did not discharge.");
            entries++;
        }
        Console.WriteLine($"Checked {circles.Length} circulating lanes and {entries} yielding approaches.");

        int RunFlow(Lane exit, int count, bool loaded = false)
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
            if (loaded)
            {
                minor.Along -= (FreightRig.Length - Traffic.CarLength) * .5f;
                var point = side.At(minor.Along, out var direction);
                minor.Kind = VehicleKind.Semi;
                minor.Rig = new FreightRig(side.From, true, 1, point, direction);
            }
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
