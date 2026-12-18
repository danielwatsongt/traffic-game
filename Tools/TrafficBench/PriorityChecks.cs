using Commute.Simulation;

internal static class PriorityChecks
{
    private static void UnequalTapers(RoadNetwork graph)
    {
        int checkedMerges = 0;
        foreach (var lane in graph.Lanes)
        {
            var pair = graph.FeederLanes[lane.Id];
            if (pair.Length != 2 || !graph.Trips.MergeNames.ContainsKey(lane.From)) continue;
            var ramp = graph.Lanes[pair[0]];
            var main = graph.Lanes[pair[1]];
            float delta = graph.Movement(main.Id, lane.Id).Length - graph.Movement(ramp.Id, lane.Id).Length;
            // The Ranch slip tapers are close in length, but an articulated
            // vehicle can still sit a full cab length behind its own mouth.
            bool ranch = lane.Name == "Meadowbrook on";
            if (Math.Abs(delta) < 10 && !ranch) continue;
            if (delta < 0) (main, ramp) = (ramp, main);
            var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
            Driver Queue(Lane approach, float distance, float desired)
            {
                var driver = new Driver { Id = sim.Drivers.Count + 1, Lane = approach.Id, Next = lane.Id,
                    Along = approach.Length - distance, Desired = desired, Headway = 1.5f,
                    Route = new[] { lane.Id }, Destination = lane.To };
                sim.Drivers.Add(driver);
                return driver;
            }
            // Reproduce the direct feeder starvation under a creeping stream.
            // Previously the truck waited for all twelve, even with a clear zipper.
            for (int i = 0; i < 12; i++) Queue(main, 7 * i, ranch ? .15f : .09f);
            var rig = Queue(ramp, ranch ? 10 : Math.Abs(delta) + 7, 1);
            rig.Kind = VehicleKind.Semi;
            var origin = ramp.At(rig.Along, out var heading);
            rig.Rig = new FreightRig(ramp.From, true, 1, origin, heading);
            for (int tick = 0; tick < 1200 && !rig.InJunction; tick++) sim.Step(Array.Empty<Obstacle>());
            int preceding = sim.Drivers.Count(d => d != rig && (d.InJunction || d.Lane != main.Id));
            if (ranch && preceding != 1)
                throw new InvalidOperationException($"Ranch slip lost its zipper turn after {preceding} cars.");
            if (!rig.InJunction || rig.Next != lane.Id || preceding < 1 || preceding >= 12)
                throw new InvalidOperationException($"Asymmetric zipper failed on {ramp.Id}->{lane.Id} after {preceding} cars.");
            checkedMerges++;
        }
        if (checkedMerges == 0) throw new InvalidOperationException("Missing asymmetric zipper fixture.");
        Console.WriteLine($"Checked {checkedMerges} merge tapers with a waiting tractor.");
    }

    private static void ShortCircleArc(RoadNetwork graph)
    {
        var arc = graph.Lanes.Single(l => l.Name == "Layover Circle" && l.Length < FreightRig.Length && l.Side == 0);
        var approach = graph.Incoming[arc.From].Select(id => graph.Lanes[id])
            .Single(l => l.Name == "Juniper Parkway" && graph.AllowsMovement(l.Id,arc.Id));
        var beyond = graph.LegalMovements[arc.Id].Select(id => graph.Lanes[id]).First(l => l.Side == 0);
        var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        float station = approach.Length - Traffic.RegionalStopSetback - (FreightRig.Length - Traffic.CarLength) * .5f;
        var center = approach.At(station, out var heading);
        var rig = new Driver { Id = 1, Lane = approach.Id, Along = station, Desired = 1, Headway = 1.5f,
            Next = arc.Id, Route = new[] { arc.Id, beyond.Id }, Destination = beyond.To, Kind = VehicleKind.Semi,
            Rig = new FreightRig(approach.From,true,1,center,heading) };
        sim.Drivers.Add(rig);
        var blocked = graph.LegalMovements[arc.Id].Select(i => new Obstacle(i, 1, 6, 0)).ToArray();
        for (int t = 0; t < 150; t++)
        {
            sim.Step(blocked);
            if (rig.SurfaceCommitted || rig.InJunction || rig.Lane != approach.Id)
                throw new InvalidOperationException("Entered a blocked short arc.");
        }
        for (int t = 0; t < 1000; t++)
        {
            sim.Step(Array.Empty<Obstacle>());
            if (rig.Lane == beyond.Id)
            {
                Console.WriteLine($"Loaded tractor cleared the short airport arc {(t+1)*Traffic.Dt:F1}s after release.");
                return;
            }
        }
        throw new InvalidOperationException($"Stuck outside clear circle: {rig.Lane} -> {rig.Next} {rig.StopReason}");
    }

    private static void ShortFreightBlock(RoadNetwork graph)
    {
        var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var links = graph.Lanes.Where(l => l.Name == "Yard" && l.Length < 50).ToArray();
        if (links.Length != 2 || links[0].From != links[1].To || links[1].From != links[0].To)
            throw new InvalidOperationException("Expected a short two-way freight block.");
        var obstacles = new List<Obstacle>();
        var entering = new List<Driver>();
        foreach (var link in links)
        {
            var before = graph.Incoming[link.From].Select(i => graph.Lanes[i])
                .Single(l => l.Name == "Yard" && l.From != link.To);
            var after = graph.LegalMovements[link.Id].Select(i => graph.Lanes[i])
                .Single(l => l.Name == "Yard" && l.To != link.From);
            obstacles.Add(new Obstacle(after.Id, 2, 7, 0));
            Driver Rig(Lane lane, int[] route)
            {
                float station = lane.Length - Traffic.RegionalStopSetback - (FreightRig.Length - Traffic.CarLength) * .5f;
                var center = lane.At(station, out var heading);
                var driver = new Driver { Id = sim.Drivers.Count + 1, Lane = lane.Id, Along = station,
                    Desired = 1, Headway = 1.5f, Next = route[0], Route = route, Destination = after.To,
                    Kind = VehicleKind.Semi, Rig = new FreightRig(lane.From, true, 1, center, heading) };
                sim.Drivers.Add(driver);
                return driver;
            }
            Rig(link, new[] { after.Id });
            entering.Add(Rig(before, new[] { link.Id, after.Id }));
        }
        for (int t = 0; t < 300; t++)
        {
            sim.Step(obstacles);
            if (entering.Any(d => d.InJunction || d.SurfaceCommitted || links.Contains(graph.Lanes[d.Lane])))
                throw new InvalidOperationException("Admitted a second rig without clearance for its trailer.");
        }
        for (int t = 0; t < 2000; t++)
        {
            sim.Step(Array.Empty<Obstacle>());
            if (entering.All(d => d.Lane == d.Route[^1]))
            {
                Console.WriteLine($"Both freight directions released after {(t+1)*Traffic.Dt:F1}s.");
                return;
            }
        }
        throw new InvalidOperationException("Opposing trailers failed to clear the short block.");
    }

    public static void Run(RoadNetwork graph)
    {
        if (!graph.IsBreakwater) throw new InvalidOperationException("Use --breakwater.");
        ShortCircleArc(graph);
        ShortFreightBlock(graph);
        UnequalTapers(graph);
        var side = graph.Lanes.Single(l => l.Name == "Store exit" && graph.Controls[l.To] == Control.Priority);
        var exits = graph.LegalMovements[side.Id].Select(id => graph.Lanes[id])
            .Where(l => l.Class == RoadClass.Arterial).ToArray();
        var left = exits.First(l => graph.SignalLeftTurn(side, l));
        var right = exits.First(l => !graph.SignalLeftTurn(side, l) && graph.OutsideLane[l.Id] == l.Id);
        CheckTurns(side, new[] { left, right });
        var yard = graph.Lanes.Single(l => l.Name == "Yard" &&
            graph.Outgoing[l.To].Any(id => graph.Lanes[id].Name == "Shore"));
        var turns = graph.LegalMovements[yard.Id].Select(id => graph.Lanes[id]).ToArray();
        if (turns.Length != 2 || turns.Any(l => l.Name != "Shore") ||
            graph.Incoming[yard.To].Count(id => graph.Lanes[id].Name == "Shore" &&
                graph.ApproachHasPriority(graph.Lanes[id])) != 4)
            throw new InvalidOperationException("Expected both turns from Yard and four priority lanes on Shore.");
        CheckTurns(yard, turns);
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

        void CheckTurns(Lane entry, Lane[] departures)
        {
            foreach (var turn in departures)
            {
                int open = RunFlow(entry, turn, 0);
                int busy = RunFlow(entry, turn, 6);
                if (busy <= open || busy != RunFlow(entry, turn, 6))
                    throw new InvalidOperationException($"Side-street wait or replay failure for {turn.Id}.");
                int truck = RunFlow(entry, turn, 0, true);
                Console.WriteLine($"{entry.Name} {entry.Id}->{turn.Id} entry ticks from stop: free {open}, through platoon {busy}, loaded {truck}.");
            }
        }

        int RunFlow(Lane side, Lane exit, int count, bool loaded = false)
        {
            var major = graph.Incoming[side.To].Select(id => graph.Lanes[id]).Where(l => l.Class == RoadClass.Arterial).ToArray();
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
