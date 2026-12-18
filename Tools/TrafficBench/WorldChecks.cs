using Commute.Simulation;
using System.Numerics;

internal static class WorldChecks
{
    private static readonly Obstacle[] Empty = Array.Empty<Obstacle>();
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("World fixture: " + message);
    }

    public static int Run(City city, RoadNetwork graph)
    {
        Require(graph.Crosswalks != null, "use --sprint-2");
        foreach (int seed in new[] { 0, 197, 311 })
        {
            var world = City.FreewayRevolution(seed);
            var network = world.Bake();
            var sites = network.Crosswalks;
            Require(sites.CattleGates.Length == 1, "arable site is not cattle");
            foreach (var kind in Enum.GetValues<CrossingKind>())
                Require(sites.Sites.Any(s => s.Kind == kind), $"missing {kind}");
            foreach (var s in sites.Sites.Where(s => s.Kind != CrossingKind.Pedestrian))
            {
                var road = world.Streets[s.Road];
                Require(CrossingLayout.Rural(world, road, s.Center), "illegal crossing");
                Require(s.Eligible(s.FarmDistance) == (s.Kind == CrossingKind.Herd), "boundary");
                Require(!s.Eligible(s.FarmDistance + (s.Kind == CrossingKind.Herd ? -1 : 1)), "radius exclusion");
                Require(!CrossingLayout.Rural(world, road, network.Nodes[network.Work]), "urban substitution");
                foreach (var excluded in world.Streets.Where(r => r.Freeway || r.Class == RoadClass.Ramp))
                    Require(!CrossingLayout.Rural(world, excluded, s.Center), "ramp/freeway");
            }
            Require(CrossingLayout.Nearest(Vector3.Zero, new[] { Vector3.UnitX * 4, Vector3.UnitZ * 2 }) == 2,
                "nearest farm wins overlap");
            var site = network.Workplace = Workplace.Find(world, network);
            Require(site != null && site.Approach.From == network.Work && !network.Rail.Intersects(site.World(20, 20), 65),
                "legal workplace");
            var routing = new PlayerRouting(network);
            foreach (var pref in Enum.GetValues<RoutePreference>())
            {
                var route = routing.Search(null, network.Outgoing[network.Home][0], 0, -1, -1, pref, null);
                Require(network.AllowsMovement(route.Legs[^1].DepartureLane, site.Approach.Id), "illegal driveway approach");
            }
        }
        graph.Workplace = Workplace.Find(city, graph);
        Parking(graph);
        foreach (var kind in Enum.GetValues<CrossingKind>())
            Require(Crossing(graph, kind) == Crossing(graph, kind), "crossing replay");
        Queue(graph);
        UnsafeCrossing(graph);
        StationaryCrossing(graph);
        WestFarmRequest(graph);
        Turning(graph);
        RivalQueue(graph.Workplace);
        Console.WriteLine("PASS workplace clearance, parking physics model, Solo exposure, geography, queues and reset");
        return 0;
    }

    private static void Parking(RoadNetwork graph)
    {
        var site = graph.Workplace;
        var lot = new ParkingLot(site, 10, 0);
        for (int i = 0; i < 40; i++) lot.Step(new Vector2(0, 6), Vector2.UnitY, 0);
        Require(!lot.Parked && lot.Available == site.Capacity, "driveway is not a bay");
        foreach (int direction in new[] { 1, -1 })
        {
            var p = site.Bay(0);
            for (int i = 0; i < 30; i++) lot.Step(p, Vector2.UnitX, 0);
            Require(!lot.Parked, "angle");
            for (int i = 0; i < 30; i++) lot.Step(p, Vector2.UnitY, 3);
            Require(!lot.Parked, "speed");
            for (int i = 0; i < 15; i++) lot.Step(p, Vector2.UnitY * direction, 0);
            Require(!lot.Parked, "dwell");
            for (int i = 0; i < 15; i++) lot.Step(p, Vector2.UnitY * direction, 0);
            Require(lot.Parked, "valid parking");
        }
        lot = new ParkingLot(site, 10, site.Capacity, true);
        Require(lot.Cars.Count == site.Capacity - 1 && lot.Available == 0, "straddling");
        for (int tick = 0; tick < 560 && lot.Available == 0; tick++) lot.Step(new Vector2(1, 7), Vector2.UnitY, 0);
        Require(lot.Available > 0, "full lot release");
        lot = new ParkingLot(site, 10, 1);
        var displaced = lot.Cars[0];
        displaced.Displaced = true;
        displaced.Position = (site.Bay(1) + site.Bay(2)) * .5f;
        lot.Measure();
        Require(lot.Occupants[1] == displaced.Id && lot.Occupants[2] == displaced.Id, "physics reconciliation");
        var t = new Traffic(graph, 197, 0);
        lot = t.Lot = new ParkingLot(site, 197, site.Capacity - 1) { Mode = ParkingMode.Race };
        var director = new DirectorSuite(197).Director;
        director.Command("ClearSolo", "parking");
        director.Begin(0);
        director.Command("Trigger", "parking");
        int free = lot.FreeBay();
        for (int tick = 0; tick < 480; tick++)
        {
            t.Step(Empty);
            lot.Step(lot.Reservation >= 0 ? site.Bay(free) : new Vector2(1, 10), Vector2.UnitY, 0);
            director.Step(t, -1, 0, 0, 800);
            if (lot.Parked) break;
        }
        Require(lot.Parked && lot.PlayerBay == free, "rival cannot claim a bay by intent");
        Require(director.Powers.Single(p => p.Id == "parking").Encounters == 1, "parking encounter");
        Require(new ParkingLot(site, 197, 0).Reservation < 0, "reset");
    }

    private sealed class Approach : IDirectorSensor
    {
        public bool Observe(DirectorContext c) { c.Ahead = new[] { c.Lane }; return true; }
    }

    private static (int, int, int) Crossing(RoadNetwork graph, CrossingKind kind)
    {
        var t = new Traffic(graph, 197, 0);
        bool people = kind == CrossingKind.Pedestrian;
        var w = t.Walkers.First(x => x.Site.Kind == kind && (!people || x.Site.HalfWidth < 7));
        int id = w.Site.Lanes.First(l => !people || graph.Lanes[l].To == w.Site.Node);
        float station = w.Site.Stations[Array.IndexOf(w.Site.Lanes, id)];
        w.Next = int.MaxValue;
        var d = new GodDirector(197, new Approach());
        var power = new CrossingPower(people);
        d.Register(power);
        d.Begin(0);
        d.Command("ClearSolo", power.Id);
        d.Command("Trigger", power.Id);
        var last = Enumerable.Range(0, w.Count).Select(index => w.Offset(index, 0)).ToArray();
        for (int i = 0; i < 4000; i++)
        {
            t.Step(Empty);
            float along = station - (w.Walking ? 10 : Math.Min(90, station));
            d.Step(t, id, along, 8, 800);
            // Include the start, the turn at the far verge and every member
            // of a staggered pack. Each step is bounded by its actual speed.
            for (int index = 0; index < last.Length; index++)
            {
                float current = w.Offset(index, t.Tick);
                Require(Math.Abs(last[index] - current) <= w.Speed * Traffic.Dt + .0001f,
                    $"discontinuous {kind} movement at tick {t.Tick}, actor {index}");
                last[index] = current;
            }
            if (w.Walking && people && w.Started == t.Tick)
                Require(t.Green(graph.Lanes[w.Site.WalkSignal]) && w.Slow, "crosswalk phase");
            if (power.Encounters == 1 && d.Enabled) d.Command("Enable", value: 0);
            if (w.Serial > 0 && !w.Walking && d.Active.Count == 0) break;
        }
        Require(power.Encounters == 1 && power.Holds == 1 && d.Reserved == 0 && !w.Walking,
            $"{kind} solo exposure and drain {d.LastReason}");
        return (w.Started, w.Duration, w.Count);
    }

    private static void RivalQueue(Workplace site)
    {
        foreach (int seed in new[] { 0, 197, 311 })
        {
            var lot = new ParkingLot(site, seed, site.Capacity - 1, true);
            lot.Pressure(ParkingMode.Race);
            bool competing = false;
            int fullTicks = 0;
            for (int i = 0; i < 1750; i++)
            {
                lot.Step(new Vector2(0, 10), Vector2.UnitY, 0);
                if (lot.Waiting != null && lot.WaitingFor == lot.Reservation && lot.Reservation >= 0)
                    competing = true;
                fullTicks = lot.Available == 0 ? fullTicks + 1 : 0;
                Require(fullTicks < 340, "full lot never cleared");
                for (int j = 0; j < lot.Cars.Count; j++)
                for (int k = j + 1; k < lot.Cars.Count; k++)
                {
                    var other = lot.Cars[k];
                    Require(!lot.Cars[j].Intersects(other.Position, other.Heading, 1.8f, 4.4f), "parking overlap");
                }
            }
            Require(competing && lot.Waiting == null && lot.Arrivals >= 2 && lot.Departures > 0,
                "second arrival must queue then compete");
        }
    }

    private static void WestFarmRequest(RoadNetwork graph)
    {
        var t = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var herd = t.Walkers.Single(w => w.Site.Kind == CrossingKind.Herd);
        // Last confirmed sample before Director-197-7640-82 went quiet.
        // Keep the physical location but deliberately drop the road match.
        if (!herd.Site.Lanes.Contains(431)) return;
        var position = graph.Lanes[431].At(381.493958f, out var heading);
        t.VisibilityCenter = position;
        t.PhysicalFootprints.Add(new PhysicalFootprint(position, heading, true));
        float distance = Vector3.Distance(position, herd.Site.Center);
        var director = new DirectorSuite(197).Director;
        director.Command("ClearSolo", "animals");
        director.Begin(0);
        director.Command("Trigger", "animals");
        for (int i = 0; i < 4; ++i)
        {
            t.Step(Empty);
            director.Step(t, -1, 0, 0, 670);
        }
        Require(herd.Directed && herd.Walking && director.Starts == 1 && director.Opportunities == 0,
            $"WestFarm at {distance:F1} m: {director.Export()}");
        Console.WriteLine($"PASS WestFarm lane 431 at 381.49m, gate {distance:F1}m away, no road match");
    }

    private static void StationaryCrossing(RoadNetwork graph)
    {
        foreach (bool lost in new[] { true, false })
        {
            var t = new Traffic(graph, 197, 0) { NaturalWalkers = false };
            var herd = t.Walkers.First(w => w.Site.Kind == CrossingKind.Herd);
            int lane = herd.Site.Lanes[0];
            float station = herd.Site.Stations[0] + 35;
            t.VisibilityCenter = graph.Lanes[lane].At(station, out _);
            var d = new GodDirector(197, new CommuteSensor());
            d.Register(new CrossingPower(false));
            d.Command("ClearSolo", "animals");
            void Tick()
            {
                t.Step(Empty);
                d.Step(t, lost ? -1 : lane, station, 0, 0);
            }
            for (int i = 0; i < 10; i++) Tick();
            int edges = d.Opportunities;
            t.PhysicalFootprints.Add(new PhysicalFootprint(herd.Site.Center, Vector3.UnitZ, true));
            for (int i = 0; i < 17; ++i)
            {
                d.Command("Trigger", "animals");
                Tick();
                Require(d.LastReason.Contains("braking gap") && d.Reserved == 0, "Missing safety diagnosis");
            }
            t.PhysicalFootprints.Clear();
            for (int i = 0; i < 12; ++i) Tick();
            Require(herd.Walking && herd.Directed && d.Starts == 1 && d.Opportunities == edges &&
                d.Reserved == 0 && d.Trigger == null, d.Export());
            d.Command("Clear");
            Require(herd.Walking, "Clear removed an animal on the crossing");
            while (herd.Walking) Tick();
            Require(d.Active.Count == 0, "Herd did not drain");
        }
        Console.WriteLine("PASS parked and unmatched manual herd, 17 blocked requests, retry and drain");
    }

    private static void UnsafeCrossing(RoadNetwork graph)
    {
        var t = new Traffic(graph, 197, 0);
        var deer = t.Walkers.First(x => x.Site.Kind == CrossingKind.Deer);
        t.FocusRoad = deer.Site.Road;
        t.FarmRadius = deer.Site.FarmDistance + 1;
        deer.Next = 1;
        int lane = deer.Site.Lanes[0];
        float along = Math.Max(0, deer.Site.Stations[0] - 100);
        var director = new GodDirector(197, new Approach());
        director.Register(new CrossingPower(false));
        director.Begin(0);
        director.Command("ClearSolo", "animals");
        director.Command("Trigger", "animals");
        for (int tick = 0; tick < 50; tick++)
        {
            t.Step(Empty);
            director.Step(t, lane, along, 10, 900);
        }
        Require(deer.Serial == 0 && !deer.Reserved && director.Starts == 0 && director.Reserved == 0,
            "debug cannot override rural radius");
        director.Command("Enable", value: 0);
        t.FarmRadius = 0;
        t.PhysicalFootprints.Add(new PhysicalFootprint(deer.Site.Point(3), Vector3.UnitZ, true));
        deer.Next = t.Tick + 1;
        t.Step(Empty);
        Require(!deer.Walking, "off-road corner cutting ignored");
        t.PhysicalFootprints.Clear();
        t.Step(new[] { new Obstacle(lane, deer.Site.Stations[0] - 32, deer.Site.Stations[0] - 28, 24, null, true) });
        Require(!deer.Walking, "late braking hazard");
        t.Step(Empty);
        Require(deer.Walking && !deer.Directed, "natural deer crossing did not recover");
    }

    private static void Turning(RoadNetwork graph)
    {
        var t = new Traffic(graph, 197, 0);
        var w = t.Walkers.First(x => x.People && graph.LegalMovements[x.Site.WalkSignal]
            .Any(n => graph.Lanes[n].Road == x.Site.Road));
        w.Next = 1;
        var lane = graph.Lanes[w.Site.WalkSignal];
        var next = graph.LegalMovements[lane.Id].First(n => graph.Lanes[n].Road == w.Site.Road);
        for (int i = 0; i < 2200 && !w.Walking; i++) t.Step(Empty);
        Require(w.Walking && t.Green(lane), "natural compatible walk");
        var car = new Driver { Id = 1, Lane = lane.Id, Along = lane.Length - 10, Desired = 1,
            Speed = 2, Next = next, Headway = 1.2f, Destination = graph.Lanes[next].To, Route = new[] { next } };
        t.Drivers.Add(car);
        bool yielded = false, clearance = false;
        for (int i = 0; i < 1500 && car.Lane == lane.Id; i++)
        {
            t.Step(Empty);
            if (!w.Walking) continue;
            if (!w.WalkSignal) clearance = true;
            if (car.StopReason == "Occupied crossing") yielded = true;
            Require(!car.InJunction && car.Lane == lane.Id, "turn across occupied walk");
            Require(!w.WalkSignal || t.Green(lane), "walk overlaps amber");
            foreach (int id in w.Site.Lanes)
                if (graph.Lanes[id].To == w.Site.Node)
                    Require(t.SignalFor(graph.Lanes[id]) == SignalAspect.Red, "walk overlaps conflicting signal");
        }
        Require(clearance && yielded && car.Lane == next, "yielding turn and subsequent discharge");
    }

    private static void Queue(RoadNetwork graph)
    {
        var t = new Traffic(graph, 197, 0);
        var w = t.Walkers.First(a => a.Site.Kind == CrossingKind.Herd);
        int id = w.Site.Lanes[0];
        var lane = graph.Lanes[id];
        int next = graph.LegalMovements[id].First(n => graph.Lanes[n].To != lane.From);
        var car = new Driver { Id = 1, Lane = id, Along = w.Site.Stations[0] - 70, Desired = 1,
            Speed = 10, Next = next, Headway = 1.2f, Destination = graph.Lanes[next].To, Route = new[] { next } };
        t.Drivers.Add(car);
        w.Next = 1;
        bool held = false;
        for (int i = 0; i < 1450 && car.Along < w.Site.Stations[0] + 5; i++)
        {
            t.Step(Empty);
            if (w.Walking && car.StoppedTicks > 10) held = true;
            Require(!w.Holding(t.Tick) || car.Along < w.Site.Stations[0], "crossing overrun");
        }
        Require(held && !w.Holding(t.Tick) && car.Along > w.Site.Stations[0], "yield and discharge");
    }
}
