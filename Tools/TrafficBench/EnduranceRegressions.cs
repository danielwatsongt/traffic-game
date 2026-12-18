using Commute.Simulation;

internal static class EnduranceRegressions
{
    private static readonly Obstacle[] Empty = Array.Empty<Obstacle>();

    internal static void Run(RoadNetwork graph)
    {
        var failures = new List<Exception>();
        void Check(Action test)
        {
            try { test(); }
            catch (Exception ex) { failures.Add(ex); }
        }
        foreach (float station in new[] { 32f, 89.47044f, 826.7979f, 873.4788f })
            Check(() => Door(graph, station));
        Check(() => Door(graph, 100f, true));
        Check(() => Zipper(graph));
        Check(() => BlockedFeeder(graph));
        Check(() => Airport(graph));
        if (failures.Count > 0) throw new AggregateException(failures);
    }

    private static void Door(RoadNetwork graph, float station, bool wrongFace = false)
    {
        var sim = new Traffic(graph, 197, 1) { NaturalWalkers = false };
        sim.ScheduleParking(197, destinationPrefix: wrongFace ? "Terminal short 1" : "Airport long 1");
        foreach (var v in sim.Visits) v.Due = int.MaxValue;
        var visit = sim.Visits.First(v => v.Home != null && v.Site.Approach.Id == 436);
        visit.Due = 1;
        while (visit.Phase != VisitPhase.OnRoad && sim.Tick < 900) sim.Step(Empty);
        sim.Target = 0;
        var car = visit.Car;
        var goal = visit.Goal;
        if (visit.Phase != VisitPhase.OnRoad || goal?.Approach.Id != (wrongFace ? 763 : 749))
            throw new Exception("Could not reserve target lot");
        int bay = visit.Reserved, generation = car.TripGeneration;
        // Put the real reservation holder on the final road, just entering
        // the curb lane, at the recorded station. Only the setup moves it.
        car.Lane = wrongFace ? 760 : 749;
        car.Along = station;
        car.PreviousLane = wrongFace ? -1 : 748;
        car.PreviousAlong = station;
        car.ChangeTick = sim.Tick;
        car.Speed = 5;
        car.Next = -1;
        car.Route = Array.Empty<int>();
        car.RouteIndex = 0;
        bool left = false;
        for (int i = 0; i < 18000 && visit.Phase != VisitPhase.Dwelling; i++)
        {
            int lane = car.Lane;
            float before = car.Along;
            sim.Pose(car, out var origin, out _);
            sim.Step(Empty);
            sim.Pose(car, out var current, out _);
            if (System.Numerics.Vector3.Distance(origin, current) > 2.5f)
                throw new Exception($"Position jump on return to bay {bay} from {station}");
            if (visit.Car != car || car.TripGeneration != generation ||
                visit.Phase == VisitPhase.OnRoad && (visit.Goal != goal || visit.Reserved != bay ||
                    !sim.Drivers.Contains(car) || car.Destination != goal.Approach.To))
                throw new Exception("Changed identity or lost reserved destination");
            if (car.Speed < 0 || lane == car.Lane && car.Along < before - .001f ||
                car.InJunction && !graph.AllowsMovement(car.Lane, car.Next))
                throw new Exception($"Invalid missed-door motion from {station} at {lane} {before}->{car.Along}");
            left |= car.InJunction;
        }
        if (left != (station > goal.EntryAlong) || visit.Phase != VisitPhase.Dwelling ||
            visit.Site != goal || visit.Bay != bay || !sim.IsFacilityCar(car) || sim.FacilityArrivals != 1)
            throw new Exception($"Door {station} failed at {car.Lane}@{car.Along} {car.Next} {car.StopReason}");
        Console.WriteLine($"{goal.Name} {station} m returned={left} bay={bay} identity={car.Id}");
    }

    private static Driver Rig(Lane lane, float station, int id, int exit)
    {
        var pos = lane.At(station, out var heading);
        return new Driver { Id = id, Lane = lane.Id, Along = station, Desired = .96f, Headway = 2,
            Kind = VehicleKind.Semi, Rig = new FreightRig(lane.From, true, 1, pos, heading),
            Route = new[] { exit } };
    }

    private static void Zipper(RoadNetwork graph)
    {
        var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var order = new List<int>();
        foreach (int id in new[] { 972, 1330, 1331 })
        for (int i = 0; i < 9; i++)
        {
            float along = graph.Lanes[id].Length - (id == 1331 ? .25f + i * 12 : i * 7);
            var d = id == 1331 && i == 0 ? Rig(graph.Lanes[id], along, 11512, 975) :
                new Driver { Id = sim.Drivers.Count + 1, Lane = id, Along = along, Route = new[] { 975 } };
            d.Next = 975;
            d.Destination = 243;
            d.Headway = 1.3f;
            d.Desired = .045f;
            d.ChangeTick = 999999;
            sim.Drivers.Add(d);
        }
        for (int i = 0; i < 6000 && order.Count < 27; i++)
        {
            sim.Step(Empty);
            foreach (var d in sim.Drivers)
                if (d.InJunction && d.JunctionTick == sim.Tick && d.Next == 975) order.Add(d.Lane);
            var crossing = sim.Drivers.Where(d => d.InJunction && d.Next == 975)
                .OrderBy(d => graph.Movement(d.Lane,975).Length - d.ConnectorT).ToArray();
            for (int j = 1; j < crossing.Length; j++)
            {
                var a = crossing[j-1];
                var b = crossing[j];
                float gap = graph.Movement(b.Lane,975).Length - b.ConnectorT -
                    (graph.Movement(a.Lane,975).Length - a.ConnectorT);
                if (gap < (a.Length + b.Length) / 2) throw new Exception($"Zipper overlap {sim.Tick} {a.Id}/{a.Lane} {b.Id}/{b.Lane} gap {gap} {string.Join(",",order)}");
            }
        }
        Console.WriteLine($"Zipper order {string.Join(",", order)}");
        if (order.Count != 27 || order.Chunk(3).Any(round => round.Distinct().Count() != 3))
            throw new Exception("Starved a ready feeder");
    }

    private static void BlockedFeeder(RoadNetwork graph)
    {
        var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var side = graph.Lanes[1331];
        var rig = Rig(side, side.Length - 16, 11512, 975);
        rig.Destination = 243;
        sim.Drivers.Add(rig);
        var barrier = new[] { new Obstacle(1331, side.Length - 4, side.Length, 0) };
        foreach (int id in new[] { 972, 1330 })
        for (int i = 0; i < 4; i++)
            sim.Drivers.Add(new Driver { Id = sim.Drivers.Count + 1, Lane = id,
                Along = graph.Lanes[id].Length - i * 7, Desired = 1, Headway = 1.3f,
                ChangeTick = 999999, Next = 975, Route = new[] {975}, Destination = 243 });
        for (int i = 0; i < 800; i++) sim.Step(barrier);
        if (rig.InJunction || rig.Lane != 1331 || sim.Drivers.Any(d => d.Lane is 972 or 1330))
            throw new Exception("Unavailable feeder blocked open streams or crossed obstruction");
        for (int i = 0; i < 400 && !rig.InJunction; i++) sim.Step(Empty);
        if (!rig.InJunction || rig.Next != 975) throw new Exception("Reopened feeder not served");
    }

    private static void Airport(RoadNetwork graph)
    {
        // With an open upstream lane the truck can prepare before the bend.
        var upstream = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var early = Rig(graph.Lanes[751], 30, 5484, 754);
        early.Speed = 10;
        early.Route = new[] { 754, 282 };
        early.Destination = graph.Lanes[282].To;
        upstream.Drivers.Add(early);
        for (int i = 0; i < 1500 && early.Lane == 751; i++) upstream.Step(Empty);
        if (early.Lane != 750) throw new Exception("Missed early Airport positioning");

        var ramp = graph.Lanes.Single(l => l.Name == "Meadowbrook on");
        AirportQueue(graph, ramp);
        // Reproduce the original compulsory change without the new detour.
        // Temporarily exclude only this road from NPC routing for this fixture.
        if (!graph.Trips.PlayerReturnRoads.Add(ramp.Road)) throw new Exception("Ramp already excluded");
        try { AirportQueue(graph, null); }
        finally { graph.Trips.PlayerReturnRoads.Remove(ramp.Road); }
    }

    private static void AirportQueue(RoadNetwork graph, Lane detour)
    {
        var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        // Recreate the missed gap with a continuous, slow receiving stream.
        var rig = Rig(graph.Lanes[755], 829.7f, 5484, 282);
        rig.Destination = graph.Lanes[282].To;
        sim.Drivers.Add(rig);
        for (int i = 0; i < 55; i++)
            sim.Drivers.Add(new Driver { Id = i + 1, Lane = 754, Along = 909 - i * 7, Desired = .15f,
                Headway = 1.3f, ChangeTick = 999999, Destination = 157, Route = new[] {559} });
        if (detour != null)
        {
            int added = graph.LegalMovements[detour.Id].Single();
            int beyond = graph.LegalMovements[added].Single();
            bool joined = false;
            // First follow the same 15%-speed queue along 1.2 km of Ranch.
            for (int i = 0; i < 18000 && rig.Lane != beyond; i++)
            {
                sim.Step(Empty);
                joined |= rig.Lane == added;
                if (rig.InJunction && !graph.AllowsMovement(rig.Lane, rig.Next))
                    throw new Exception("Illegal Meadowbrook detour");
            }
            if (!joined || rig.Lane != beyond)
                throw new Exception($"Meadowbrook detour failed at {rig.Lane} {rig.StopReason} {rig.Decision}");
            return;
        }
        for (int i = 0; i < 2400 && rig.Lane != 754; i++)
        {
            sim.Step(Empty);
            if (rig.Lane != 754) continue;
            foreach (var d in sim.Drivers.Where(d => d != rig && d.Lane == 754 && !d.InJunction))
                if (Math.Abs(d.Along - rig.Along) < (d.Length + rig.Length) / 2 + 7)
                    throw new Exception("Unsafe entry into Airport queue");
        }
        if (rig.Lane != 754 || !sim.Drivers.Any(d => d.YieldForChangeUntil > 0))
            throw new Exception("Airport rig could not merge cooperatively within 120s");
        Console.WriteLine($"Airport rig merged at {sim.Tick * Traffic.Dt:F1}s");
        // The last car starts 390 m back and is capped near 2 m/s.
        for (int i = 0; i < 12000 && sim.Drivers.Any(d => d.Lane == 754); i++) sim.Step(Empty);
        if (sim.Drivers.Any(d => d.Lane == 754)) throw new Exception("Cooperating stream never cleared");
    }
}
