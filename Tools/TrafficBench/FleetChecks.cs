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
            var graph = c.Traffic.Network;
            var path = new List<PlayerRouteLeg> { leg };
            if (graph.Trips != null && graph.Lanes[c.Lane].Length > 1400)
            {
                int exit = graph.LegalMovements[c.Lane].FirstOrDefault(id => graph.Lanes[id].To != graph.Lanes[c.Lane].From);
                if (exit != 0) path.Add(new PlayerRouteLeg(exit, exit, PlayerRouteLeg.NoChanges));
            }
            c.Corridor.SetRoute(new PlayerRoute(graph, path, c.Along, -1));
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
        RegionalPatrol(graph);
        FastApproach();
        NamedApproach();
        Staging();
        Characters(graph);
        Personalities();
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
        SaturatedReentry();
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

    private static void Personalities()
    {
        var graph = Straight(false);
        var profiles = Roster.Ordinary.ToDictionary(driver => driver.Id);
        Driver Cast(Traffic t, string name, float at, float speed = 0)
        {
            var actor = Add(t, 0, at, speed);
            var p = profiles[name];
            actor.Character = p;
            actor.Desired = p.Pace;
            actor.Headway = p.Headway;
            actor.Kind = p.Kind;
            return actor;
        }
        var traffic = new Traffic(graph, 197, 0);
        var kevin = Cast(traffic, "kevin", 110, 6);
        Add(traffic, 1, 107, 9);
        var linda = Cast(traffic, "linda", 420);
        traffic.Step(Empty);
        Require(kevin.Maneuver == "Contesting overtake" && kevin.TargetSpeed > 16, "Kevin competition");
        int flash = linda.Indicator;
        for (int i = 0; i < 75; i++) traffic.Step(Empty);
        Require(flash != 0 && linda.Indicator == -flash, "Linda indecision");

        foreach (string name in new[] { "gary", "barbara", "chad" })
        {
            var t = new Traffic(graph, 197, 0);
            var lane = graph.Lanes[0];
            while (t.SignalFor(lane) != SignalAspect.Red) t.Step(Empty);
            var actor = Cast(t, name, lane.Length - 2.25f);
            var follower = Add(t, 0, lane.Length - 10);
            bool revved = false, delayed = false, yellow = false;
            for (int i = 0; i < 960; i++)
            {
                t.Step(Empty);
                revved |= actor.Revving;
                delayed |= t.Green(lane) && actor.Speed < .01f;
                yellow |= t.SignalFor(lane) == SignalAspect.Amber && actor.InJunction && !follower.InJunction;
            }
            if (name == "gary") Require(delayed && yellow, "Gary late departure");
            if (name == "barbara") Require(delayed && actor.Speed < lane.Speed, "Barbara hesitation");
            if (name == "chad") Require(revved && actor.Headway < 1, "Chad revs");
        }
        var queue = new Traffic(graph, 197, 0);
        queue.ConfigureFleet(197);
        var derek = Cast(queue, "derek", 170);
        Add(queue, 0, 185);
        Add(queue, 0, 197);
        var block = new[] { new Obstacle(0, 206, 212, 0) };
        for (int i = 0; i < 260; i++) queue.Step(block);
        Require(queue.FilterPasses > 0 && derek.Along > 195, $"Derek overtaking {derek.Along} {queue.FilterStarts}");
        Console.WriteLine("PASS six ordinary driving policies");
    }

    private static void Characters(RoadNetwork graph)
    {
        var city = new Traffic(graph, 197, 3000);
        city.ConfigureFleet(197);
        city.Fleet.Police = false;
        for (int i = 0; i < 600; i++) city.Step(Empty);
        Require(city.Character("zach") == null, "No natural Zach");
        foreach (var profile in Roster.Ordinary)
        {
            Require(city.Drivers.Count(c => c.Character == profile) == 1, $"Natural {profile.Name}");
            string first = Deployment(graph, profile);
            Require(first == Deployment(graph, profile), $"{profile.Name} replay");
        }
        var lot = new Traffic(graph, 197, 1000);
        lot.ConfigureFleet(197);
        Require(lot.TryParkKevin() && !lot.TryParkKevin(), "Kevin parking reservation");
        for (int i = 0; i < 150; i++) lot.Step(Empty);
        Require(lot.Character("kevin") == null, "Parked Kevin duplicated");
        Console.WriteLine("PASS six natural identities, solo deployment, hidden relocation, budget, parking and replay");
    }

    private static string Deployment(RoadNetwork graph, NamedDriver profile)
    {
        var t = new Traffic(graph, 197, 1) { VisibilityCenter = graph.Nodes[graph.Home] };
        t.ConfigureFleet(197);
        t.Fleet.CollectionDay = false;
        t.Fleet.Characters = false;
        t.Step(Empty);
        t.Fleet.Characters = true;
        t.Target = 2;
        var d = Trigger(t, profile.Id);
        Require(!d.Powers.Any(x => x.Id == "zach"), "Campaign driver registered");
        Require(t.TryDeploy(profile, 0, 25, graph.Work) == null, "Visible spawn");
        var candidates = graph.Lanes.Where(l => l.Length > 1400 && !l.Auxiliary &&
            graph.LegalMovements[l.Id].Length > 0 && graph.LegalMovements[l.Id].Any(id => graph.Lanes[id].Length > 95))
            .OrderByDescending(l => l.Length).ToArray();
        float before = d.Balance;
        int lane = -1;
        foreach (var entry in candidates)
        {
            t.VisibilityCenter = entry.At(entry.Length - 1430, out _);
            d.Step(t, entry.Id, entry.Length - 1430, entry.Speed, 600);
            if (d.Reserved > 0) { lane = entry.Id; break; }
            t.Target = t.Active;
            t.Step(Empty);
            t.Target = 2;
        }
        Require(d.Starts == 0 && d.Reserved > 0 && d.Balance >= before, $"Dispatch {profile.Name} {d.LastReason}");
        var actor = t.Character(profile.Id);
        t.VisibilityCenter = graph.Lanes[actor.Lane].At(actor.Along, out _);
        t.Step(Empty);
        d.Step(t, actor.Lane, actor.Along, 24, 600);
        Require(d.Starts == 1 && d.Reserved == 0 && d.Balance < before, "Charge on encounter");
        Require(actor != null && actor.Character == profile && actor.Kind == profile.Kind &&
            t.TryDeploy(profile, lane, 15, graph.Work) == null, "Duplicate identity");
        d.Command("Clear");
        Require(d.Powers.Single(x => x.Id == profile.Id).ReadyAt > 0, "Character cooldown");
        var second = Trigger(t, profile.Id);
        int other = -1;
        foreach (var entry in candidates)
        {
            if (Vector3.Distance(entry.Points[0], graph.Lanes[actor.Lane].At(actor.Along, out _)) < 1300) continue;
            t.VisibilityCenter = entry.At(entry.Length - 1430, out _);
            t.Step(Empty);
            second.Step(t, entry.Id, entry.Length - 1430, entry.Speed, 600);
            if (second.Reserved > 0) { other = entry.Id; break; }
        }
        Require(second.Starts == 0 && second.Reserved > 0 && actor.Relocations == 1 && t.Character(profile.Id) == actor,
            $"Hidden relocation {profile.Name} {second.LastReason}");
        t.VisibilityCenter = graph.Lanes[actor.Lane].At(actor.Along, out _);
        t.Step(Empty);
        second.Step(t, actor.Lane, actor.Along, 24, 600);
        Require(second.Starts == 1 && actor.Encountered && t.CharacterEncounters == 2, $"Physical encounter {profile.Name}");
        return d.Export() + second.Export();
    }

    // Matched traffic probe, not player physics. This observer yields to a
    // live rolling sweep. The separate corridor probe takes a legal bypass.
    private static void FastApproach()
    {
        float Trial(bool enabled)
        {
            var t = new Traffic(Straight(true, length: 3300), 197, 1);
            t.ConfigureFleet(197);
            t.Fleet.PoliceChance = 0;
            t.Fleet.CollectionDay = false;
            Add(t, 0, 2700, 27);
            var d = new GodDirector(197, new CommuteSensor());
            d.Register(new TrafficBreakPower());
            d.Command("Intensity", value: 100);
            if (!enabled) d.Command("Enable", value: 0);
            const float cruise = 32;
            float along = 0, speed = cruise;
            for (int tick = 1; tick < 3500; tick++)
            {
                t.VisibilityCenter = t.Network.Lanes[0].At(along, out _);
                t.Step(new[] { new Obstacle(0, along - 2, along + 2, speed, along, true) });
                d.Step(t, 0, along, speed, 600);
                Require(t.Active <= 1, "Excess population during patrol");
                var bike = t.Drivers.Find(car => car.Kind == VehicleKind.Police);
                float desired = cruise;
                if (bike != null && bike.Lane == 0 && bike.Along > along)
                {
                    float room = Math.Max(0, bike.Along - along - 8 - speed * .6f);
                    desired = Math.Min(cruise, MathF.Sqrt(bike.Speed * bike.Speed + 8 * room));
                }
                speed += Math.Clamp(desired - speed, -5 * Traffic.Dt, 3 * Traffic.Dt);
                along += speed * Traffic.Dt;
                if (along < 3050) continue;
                Require(t.Breaks == (enabled ? 1 : 0) && d.Active.Count == 0 && d.Reserved == 0, d.Export());
                return tick * Traffic.Dt;
            }
            throw new InvalidOperationException("Observer did not clear the break");
        }

        float off = Trial(false), on = Trial(true);
        Require(on > off + 3, $"Fast approach off={off} on={on}");
        Console.WriteLine($"PASS 32 m/s yielding observer over 3050 m off={off:F2}s staged={on:F2}s");
    }

    private static void NamedApproach()
    {
        foreach (string id in new[] { "chad", "derek" })
        {
            var t = new Traffic(Straight(true), 197, 0);
            t.ConfigureFleet(197);
            t.Fleet.CollectionDay = false;
            var d = Trigger(t, id);
            float closest = 1000;
            for (int tick = 0; tick < 240; ++tick)
            {
                float at = 200 + tick * Traffic.Dt * 18;
                t.VisibilityCenter = t.Network.Lanes[0].At(at, out _);
                t.OutsideCamera = point => point.X < at - 60;
                t.Target = t.Active;
                t.Step(new[] { new Obstacle(0, at - 2, at + 2, 18, at, true) });
                t.Target = 1;
                d.Step(t, 0, at, 18, 600);
                var actor = t.Character(id);
                Require(actor != null && t.Active == 1, $"Missing {id}");
                if (tick == 0) Require(actor.Along < at - 60 && d.Reserved > 0 && d.Starts == 0, "Visible placement");
                Require(actor.Lane != 0 || Math.Abs(actor.Along - at) > 4, "Player overlap");
                closest = Math.Min(closest, Math.Abs(actor.Along - at));
            }
            Require(closest < 35 && d.Starts == 1 && d.Reserved == 0, $"Failed delivery {id} distance={closest}");
            Console.WriteLine($"PASS physical {id} approach, minimum longitudinal separation={closest:F1}m");
        }
    }

    private static void RegionalPatrol(RoadNetwork graph)
    {
        var t = new Traffic(graph, 197, 0);
        t.ConfigureFleet(197);
        t.Fleet.PoliceChance = 0;
        var d = new GodDirector(197, new CommuteSensor());
        d.Register(new TrafficBreakPower());
        d.Command("Intensity", value: 100);
        d.Command("ClearSolo", "police");
        d.Command("Trigger", "police");
        int first = graph.Lanes.First(l => l.Road == 182 && !l.Auxiliary).Id;
        var route = new PlayerRouting(graph).Search(null, first, 420, -1, -1, RoutePreference.Freeway, null);
        int previous = -1;
        foreach (var leg in route.Legs)
        {
            var lane = graph.Lanes[leg.EntryLane];
            if (previous >= 0)
            {
                float length = graph.Movement(previous, lane.Id).Length;
                for (float x = 0; x < length; x += 18 * Traffic.Dt)
                {
                    t.Target = t.Active;
                    t.Step(Empty);
                    d.Step(t, -1, 0, 18, 600);
                }
            }
            previous = leg.DepartureLane;
            for (float at = lane.Id == first ? 420 : 0; at < lane.Length; at += 18 * Traffic.Dt)
            {
                var eye = lane.At(at, out var forward);
                t.VisibilityCenter = eye;
                t.OutsideCamera = point => Vector3.Dot(point - eye, forward) < (point - eye).Length() * .45f;
                t.Target = t.Active;
                t.Step(Empty);
                t.Target = 1;
                d.Step(t, lane.Id, at, 18, 600);
                if (d.Starts == 1)
                {
                    var patrol = t.Drivers.Single();
                    Require(t.Breaks == 1 && graph.Lanes[patrol.Lane].Road == 186 &&
                        d.Reserved == 0 && !graph.Lanes[patrol.Lane].Auxiliary, "Regional sweep");
                    Console.WriteLine($"PASS hidden patrol from road 182 to 186 at {d.Tick * Traffic.Dt:F1}s");
                    return;
                }
            }
        }
        throw new InvalidOperationException(d.Export());
    }

    private static void Staging()
    {
        foreach (bool manual in new[] { false, true })
        {
            var t = new Traffic(Straight(true, length: 3300), 197, 0);
            t.ConfigureFleet(197);
            t.Fleet.PoliceChance = 0;
            var d = new GodDirector(197, new CommuteSensor());
            d.Register(new TrafficBreakPower());
            d.Command("Intensity", value: 100);
            d.Begin(0);
            var phases = new HashSet<string>();
            Driver patrol = null;
            float prior = 0;
            for (int tick = 1; tick <= 2150; tick++)
            {
                float at = tick * Traffic.Dt * 28;
                t.VisibilityCenter = t.Network.Lanes[0].At(at, out _);
                t.Target = t.Active;
                t.Step(Empty);
                if (tick == 5 && manual) d.Command("Trigger", "police");
                t.Target = manual && tick <= 4 ? 0 : 1;
                d.Step(t, 0, at, 28, 600);
                if (t.Active == 0) continue;
                Require(t.Active == 1, "Staging exceeded cap");
                var bike = t.Drivers.Single();
                if (patrol == null)
                {
                    Require(bike.Kind == VehicleKind.Police && bike.Along - at > 800 && bike.Speed == 0 &&
                        (!manual || tick == 5), "Hidden dispatch on request");
                    patrol = bike;
                    prior = bike.Along;
                }
                Require(bike == patrol && bike.Along >= prior && bike.Along - prior <= 2, "Patrol jumped");
                prior = bike.Along;
                if (d.Active.Count == 0) break;
                var run = d.Active.Single();
                phases.Add(run.Phase);
                Require(run.Pending ? d.Reserved > 0 && d.Starts == 0 : d.Reserved == 0 && d.Starts == 1,
                    "Patrol charged before setup");
                if (run.Pending && tick % 400 == 399) t.Fleet.PoliceChance = 1;
            }
            Require(d.Starts == 1 && d.Reserved == 0 && d.Active.Count == 0 && t.Breaks == 1 &&
                phases.IsSupersetOf(new[] { "Staging", "Approaching", "Ready", "Active", "Releasing" }),
                $"Staged patrol manual={manual} phases={string.Join(",", phases)} {d.Export()}");
        }
        foreach (string id in new[] { "pace", "hesitate", "cut-in", "gap", "stall", "restriction", "filter" })
        {
            var t = new Traffic(Straight(true), 197, 0);
            t.ConfigureFleet(197);
            var d = new GodDirector(197, new Window());
            DriverPowers.Register(d);
            IncidentPowers.Register(d);
            FleetPowers.Register(d);
            d.Command("ClearSolo", id);
            d.Command("Trigger", id);
            t.VisibilityCenter = t.Network.Lanes[0].At(100, out _);
            if (id == "filter") Add(t, 0, 56);
            if (id == "gap") Add(t, 0, 221, 10);
            int initial = t.Active;
            for (int i = 0; i < 4; i++)
            {
                t.Target = t.Active;
                t.Step(Empty);
                if (i != 1) t.Target = initial + 1;
                t.OutsideCamera = _ => i > 0;
                d.Step(t, 0, 100, 24, 600);
                if (i < 2) Require(t.Active == initial && d.Reserved == 0, $"Visible or over-cap {id}");
                if (d.Starts > 0) break;
            }
            Require(t.Active == initial + 1 && d.Starts == 1, $"Hidden {id} {d.Export()}");
            d.Command("Clear");
        }
        Console.WriteLine("PASS empty freeway automatic and manual patrol, hidden vehicle fallbacks");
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

    private static RoadNetwork Straight(bool freeway, bool narrow = false, float length = 700)
    {
        var origin = Vector3.UnitY * (freeway ? 12 : 0);
        var nodes = new[] { origin, origin + Vector3.UnitX * length, origin + Vector3.UnitX * (length + 300) };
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

    private static void SaturatedReentry()
    {
        // Regression for rider #3107 on lane 370 under 5k pressure, seed 311.
        // A nose-to-tail discharge must leave room ahead of one safe follower.
        var t = new Traffic(Straight(false), 311, 0);
        t.ConfigureFleet(311);
        var lane = t.Network.Lanes[0];
        while (t.SignalFor(lane) != SignalAspect.Red) t.Step(Empty);
        var bike = Add(t, 0, 610);
        bike.Kind = VehicleKind.Bike;
        for (int i = 0; i < 13; i++) Add(t, 0, 697.75f - i * 6.25f);
        bool courtesy = false;
        for (int i = 0; i < 2700; i++)
        {
            t.Step(Empty);
            courtesy |= bike.MergeYield != null;
            if (bike.InJunction || bike.Lane != 0) break;
        }
        Require(courtesy && !bike.Splitting && (bike.InJunction || bike.Lane != 0), $"Saturated queue re-entry courtesy={courtesy} starts={t.FilterStarts} pos={bike.Along} reason={bike.StopReason} mode={bike.Maneuver}");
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
