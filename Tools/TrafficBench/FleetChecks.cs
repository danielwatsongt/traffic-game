using System.Diagnostics;
using System.Numerics;
using Commute.Simulation;

internal static class FleetChecks
{
    private static readonly Obstacle[] Empty = Array.Empty<Obstacle>();

    private sealed class Window : IDirectorSensor
    {
        public bool Observe(DirectorContext c)
        {
            c.Ahead = new[] { c.Lane };
            var leg = new PlayerRouteLeg(c.Lane, c.Lane, PlayerRouteLeg.NoChanges);
            c.Corridor.SetRoute(new PlayerRoute(c.Traffic.Network, new[] { leg }, c.Along, -1));
            c.Corridor.Update(c, c.Traffic.Observe());
            return true;
        }
    }

    private static GodDirector Trigger(Traffic t, string id)
    {
        var d = new GodDirector(197, new Window());
        FleetPowers.Register(d);
        d.Command("ClearSolo", id);
        d.Begin(t.Tick);
        d.Command("Trigger", id);
        return d;
    }

    public static int Run(RoadNetwork graph)
    {
        Require(graph.Trips != null, "Use --sprint-2");
        Collection(graph);
        foreach (int density in new[] { 1, 5, 10 })
            Require(Patrol(density, false) == Patrol(density, false), "Patrol replay");
        Patrol(3, true);
        Patrol(2, false, true);
        Console.WriteLine("PASS police sweep, queue, recovery, cancellation, replay");
        foreach (bool freeway in new[] { true, false })
        {
            Require(Bike(freeway, false) == Bike(freeway, false), "Filter replay");
            Bike(freeway, true);
        }
        Bike(false, false, true);
        Console.WriteLine("PASS collection, elevated freeway / surface filtering, merge fallback, solo and replay");
        foreach (int count in new[] { 1000, 3000, 5000 })
        foreach (bool mixed in new[] { false, true })
        {
            var t = new Traffic(graph, 197, count);
            if (mixed)
            {
                t.ConfigureFleet(197);
                t.Fleet.Characters = t.Fleet.Police = t.Fleet.CollectionDay = false;
            }
            for (int i = 0; i < 600; i++) t.Step(Empty);
            int start = t.CompletedMovements;
            t.InitialFill = false;
            var samples = new double[600];
            for (int i = 0; i < samples.Length; i++)
            {
                long a = Stopwatch.GetTimestamp();
                t.Step(Empty);
                samples[i] = Stopwatch.GetElapsedTime(a).TotalMilliseconds;
                Require(t.Active <= count, "Population cap");
            }
            Array.Sort(samples);
            Console.WriteLine($"density={count} mixed={mixed} crossings/30s={t.CompletedMovements - start} " +
                $"tick p95={samples[570]:F3}ms bikes={t.Bikes} starts={t.FilterStarts} passes={t.FilterPasses}");
        }
        return 0;
    }

    private static void Require(bool value, string failure)
    {
        if (!value) throw new InvalidOperationException(failure);
    }

    private static int Patrol(int density, bool natural, bool cancel = false)
    {
        var t = new Traffic(Straight(true), 197, 0);
        t.ConfigureFleet(197);
        t.Fleet.PoliceChance = 1;
        t.Fleet.PoliceHoldTicks = 120;
        if (natural) for (int i = 0; i < 398; i++) t.Step(Empty);
        var officer = Add(t, 0, 225, 20);
        officer.Kind = VehicleKind.Police;
        for (int i = 0; i < density; i++)
        {
            Add(t, 0, 188 - i * 17, 15);
            Add(t, 1, 188 - i * 17, 15);
        }
        var d = natural ? null : Trigger(t, "police");
        float lateral = 0, speed = officer.Speed, releaseSpeed = 0;
        int hash = 0;
        for (int i = 0; i < 550; i++)
        {
            t.Step(Empty);
            if (i == 55 && cancel) d.Command("Enable", "", 0);
            d?.Step(t, 0, 100, 20, 600);
            t.Pose(officer, out var position, out _);
            lateral = Math.Max(lateral, position.Z);
            hash = unchecked(31 * hash + position.GetHashCode());
            if (officer.Maneuver.Length > 0) Require((speed - officer.Speed) / Traffic.Dt < 3.2f, $"Instant patrol brake {i} {speed} -> {officer.Speed} {officer.Maneuver} {officer.BrakeReason}");
            speed = officer.Speed;
            if (t.Breaks > 0 && officer.Maneuver == "") releaseSpeed = Math.Max(releaseSpeed, speed);
            if (officer.Maneuver == "Patrol hold")
                Require(t.Drivers.All(x => x.Along <= officer.Along), "Bypass");
        }
        Require(t.Breaks == 1 && (d == null || d.Starts == 1 && d.Active.Count == 0 && d.Reserved == 0),
            "Patrol activation and drain " + d?.LastReason);
        Require(lateral > (cancel ? 1 : 3) && officer.Maneuver == "" && releaseSpeed > 4, "Patrol sweep/release");
        Require(cancel || t.PeakBreakQueue >= 2, "Queue on both lanes");
        return hash;
    }

    private static void Collection(RoadNetwork g)
    {
        var t = new Traffic(g, 197, 5);
        t.ConfigureFleet(197);
        t.Step(Empty);
        var truck = t.Drivers[0];
        for (int i = 0; i < 500 && truck.Maneuver != "Collecting"; i++) t.Step(Empty);
        Require(truck.Maneuver == "Collecting", "Natural pickup");
        var d = Trigger(t, "collection");
        int dwell = 0;
        while (truck.Maneuver == "Collecting" && dwell++ < 400)
        {
            t.Step(Empty);
            d.Step(t, truck.Lane, truck.Along - 12, 3, 600);
        }
        Require(d.Starts == 1 && dwell > t.Fleet.StopTicks + 30 && dwell < 400 && d.Reserved == 0,
            $"Collection duration {dwell}, {d.LastReason}");
        d.Command("Clear");
        Require(d.Active.Count == 0, "Curb release");
    }

    private static RoadNetwork Straight(bool freeway, bool narrow = false)
    {
        var origin = Vector3.UnitY * (freeway ? 12 : 0);
        var nodes = new[] { origin, origin + Vector3.UnitX * 700, origin + Vector3.UnitX * 1000 };
        Lane Parallel(int i) => new(i, 0, 1, 0, 1 - i, i,
            new[] { origin + Vector3.UnitZ * (3.5f * i),
                nodes[1] + Vector3.UnitZ * ((narrow ? .6f : 3.5f) * i) }, 3.5f, freeway ? 28 : 14, freeway,
            freeway ? RoadClass.Freeway : RoadClass.Arterial);
        var exit = new Lane(2, 1, 2, 1, -1, 0,
            new[] { nodes[1] + Vector3.UnitX * 10, nodes[2] }, 4, 14, false);
        return new RoadNetwork(nodes, new[] { Parallel(0), Parallel(1), exit },
            new[] { Control.Priority, Control.Signal, Control.Priority }, 0, 2);
    }

    private static Driver Add(Traffic t, int lane, float x, float speed = 0)
    {
        var car = new Driver { Lane = lane, Along = x, Id = 10000 + t.Active, Speed = speed, Desired = 1,
            Headway = 1.5f, Route = new[] { 2 }, Destination = 2 };
        t.Drivers.Add(car);
        return car;
    }

    private static int Bike(bool freeway, bool solo, bool narrow = false)
    {
        var t = new Traffic(Straight(freeway, narrow), 197, 0);
        t.ConfigureFleet(197);
        var bike = Add(t, 0, 180);
        bike.Kind = VehicleKind.Bike;
        for (int i = 0; i < 7; i++)
        {
            Add(t, 0, 190 + i * 8);
            Add(t, 1, 190 + i * 8);
        }
        var block = new[] { new Obstacle(0, 244, 249, 0), new Obstacle(1, 244, 249, 0) };
        var d = solo ? Trigger(t, "filter") : null;
        t.Pose(bike, out var prior, out _);
        int fingerprint = 0;
        for (int i = 0; i < 600; i++)
        {
            t.Step(i < 350 ? block : Empty);
            d?.Step(t, 1, 188, 0, 600);
            t.Pose(bike, out var p, out _);
            Require(Vector3.Distance(prior, p) < 1.8f && p.Y == prior.Y, "Deck continuity");
            prior = p;
            fingerprint = unchecked(31 * fingerprint + p.GetHashCode());
            if (narrow) continue;
            foreach (var car in t.Drivers)
            {
                if (car == bike) continue;
                t.Pose(car, out var q, out _);
                Require(Math.Abs(q.X - p.X) >= (bike.Length + car.Length) * .5f ||
                    Math.Abs(q.Z - p.Z) >= (bike.Width + car.Width) * .5f, $"Rider overlap at {i}");
            }
        }
        Require(narrow ? t.FilterStarts == 0 : t.FilterPasses > 0 && !bike.Splitting, "Safe re-entry");
        if (solo) Require(d.Starts == 1 && d.Reserved == 0 && d.Active.Count == 0, "Filter solo");
        return fingerprint;
    }
}
