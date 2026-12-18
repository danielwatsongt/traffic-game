using System.Diagnostics;
using Commute.Simulation;

// Count traffic that exists on lanes or their connectors. In particular a requested
// departure, parking reservation, parked body or displaced driver is not an active car.
internal static class ActiveMatrix
{
    private record struct Result(ulong Hash, bool Passed);

    public static void Check(RoadNetwork graph)
    {
        var search = new RoadNetwork.TrafficRouting(graph);
        var sim = new Traffic(graph, 197, 2);
        var random = new Random(197);
        int projections = 0;
        foreach (var lane in graph.Lanes)
        for (int j = 0; j < 8; j++)
        {
            float distance = Math.Clamp(lane.Length * j / 7, 0, lane.Length);
            var point = lane.At(distance, out var heading);
            int end = distance <= 0 ? 1 : distance >= lane.Length ? lane.Points.Length - 1 :
                Array.BinarySearch(lane.Distances, distance);
            end = Math.Clamp(end < 0 ? ~end : end, 1, lane.Points.Length - 1);
            var start = lane.Points[end - 1];
            var tangent = System.Numerics.Vector3.Normalize(lane.Points[end] - start);
            if (heading != tangent || point != start + tangent * (distance - lane.Distances[end - 1]))
                throw new InvalidOperationException($"Lane heading mismatch at {lane.Id}, query {j}.");
            if (j > 0 && j < 7)
                point += new System.Numerics.Vector3(random.Next(-90, 90), random.Next(-15, 15), random.Next(-90, 90));
            float expected = ExhaustiveProjection(lane, point, out var nearest);
            if (lane.Project(point, out var actual) != expected || actual != nearest)
                throw new InvalidOperationException($"Lane projection mismatch at {lane.Id}, query {j}.");
            projections++;
        }
        Console.WriteLine($"{projections} exact projection and heading checks passed.");
        int samples = graph.Lanes.Sum(lane => lane.Points.Length);
        var movements = new HashSet<Lane>();
        foreach (var lane in graph.Lanes)
        foreach (int exit in graph.Outgoing[lane.To])
        {
            var movement = graph.Movement(lane.Id, exit);
            if (!movements.Add(movement) || movement.Points[0] != lane.At(lane.Length, out _) ||
                movement.Points[^1] != graph.Lanes[exit].At(0, out _))
                throw new InvalidOperationException($"Incorrect movement table entry {lane.Id}->{exit}.");
        }
        Console.WriteLine($"{movements.Count} unique connectors, {samples * 12 / 1048576f:F2} MiB lane tangent data.");
        for (int query = 0; query < 2000; query++)
        {
            int start = random.Next(graph.Nodes.Length), end = random.Next(graph.Nodes.Length);
            int avoid = query % 2 == 0 && graph.Outgoing[start].Length > 0
                ? graph.Lanes[graph.Outgoing[start][0]].To : -1;
            float Weight(Lane lane) => lane.Id % 13 == query % 13 ? float.PositiveInfinity : sim.Cost(lane);
            var expected = graph.Route(start, end, Weight, avoid, includePlayerReturns: false);
            if (!expected.SequenceEqual(search.Find(start, end, Weight, avoid)))
                throw new InvalidOperationException($"Route mismatch from {start} to {end} avoiding {avoid}");
        }
        var road = graph.Lanes.First(lane => lane.Length > 70 && !lane.Freeway && !lane.LeftPocket &&
            lane.Class is RoadClass.Local or RoadClass.Collector && !graph.PlayerOnly(lane));
        var a = sim.CreateParkedDriver();
        var b = sim.CreateParkedDriver();
        var rig = new Driver { Kind = VehicleKind.Semi,
            Rig = new FreightRig(road.From, true, 1, road.At(10, out var direction), direction) };
        if (Traffic.DepartureSpace(a, rig, -11.607f) || Traffic.DepartureSpace(a, rig, 11.607f) ||
            !Traffic.DepartureSpace(a, rig, -17) || !Traffic.DepartureSpace(a, b, -11.607f))
            throw new InvalidOperationException("Parking lead-in failed to account for articulated length.");
        rig.Speed = 10;
        if (Traffic.DepartureSpace(a, rig, -30))
            throw new InvalidOperationException("Parking lead-in ignored approaching speed.");
        bool Depart(Driver car) => sim.TryDepartParking(car, road.Id, 25, road.To);
        if (sim.CountedRoadActive != 0 || sim.ParkedCount != 2 || !sim.RequestDeparture(a) ||
            sim.RequestDeparture(a) || !sim.RequestDeparture(b) || !Depart(a) || Depart(a) || Depart(b) ||
            sim.PendingDepartures != 1 || sim.CountedRoadActive != 1 || sim.ParkedCount != 1)
            throw new InvalidOperationException("Parking queue or blocked handoff failed");
        if (!sim.RetireToParking(a) || sim.RetireToParking(a))
            throw new InvalidOperationException("Duplicate parking transfer");
        sim.Step(Array.Empty<Obstacle>());
        if (sim.CountedRoadActive != 0 || sim.ParkedCount != 2 || !sim.RequestDeparture(a) || !Depart(a) ||
            !sim.CancelDeparture(b) || sim.PendingDepartures != 0 || !ReferenceEquals(sim.Drivers.Single(), a))
            throw new InvalidOperationException("Replenished parked identity or lost request");
        sim.Displace(a);
        if (sim.CountedRoadActive != 0 || sim.RetireToParking(a))
            throw new InvalidOperationException("Displaced body included in active census");
        Console.WriteLine("2,000 route parity queries and parking ownership checks passed.");
        if (graph.IsBreakwater)
        {
            CheckDepartureRoutes(graph);
            CheckMissedFinalExit(graph);
        }
    }

    private static void CheckMissedFinalExit(RoadNetwork graph)
    {
        int tests = 0;
        foreach (var gate in graph.Trips.Gateways)
        {
            // Locate the last normal exit on this carriageway. Put an actual
            // reservation holder in the median lane too late to reach the gore.
            var gateway = graph.Lanes[graph.Incoming[gate.Outbound][0]];
            Lane Inbound(Lane lane) => graph.Incoming[lane.From].Select(i => graph.Lanes[i])
                .First(l => l.Freeway && l.Side == 0);
            var approach = Inbound(gateway);
            var feeder = Inbound(approach);
            for (int links = 0; !graph.FreewayDiverge[feeder.To]; links++)
            {
                if (links >= graph.Lanes.Length) throw new InvalidOperationException("No ordinary exit before gate.");
                feeder = Inbound(feeder);
            }
            var missed = graph.Outgoing[feeder.To].Select(i => graph.Lanes[i])
                .First(l => l.Road != graph.Lanes[graph.LegalMovements[feeder.Id][0]].Road);
            if (graph.AllowsMovement(feeder.Id, missed.Id)) throw new InvalidOperationException("Wrong missed-exit fixture.");
            var sim = new Traffic(graph, 197, 1);
            sim.ScheduleParking(197);
            var visit = sim.Visits.First(v => v.Home != null && v.Site.Kind == FacilityKind.Parallel);
            visit.Due = 0;
            while (visit.Phase != VisitPhase.OnRoad && sim.Tick < 600) sim.Step(Array.Empty<Obstacle>());
            if (visit.Phase != VisitPhase.OnRoad) throw new InvalidOperationException("No physical household departure.");
            sim.Target = 0;
            var car = visit.Car;
            var door = visit.Goal.Approach;
            if (car.Route.Any(id => graph.PlayerOnly(graph.Lanes[id])))
                throw new InvalidOperationException("Routine trip used the boundary return.");
            car.Lane = feeder.Id;
            car.Along = feeder.Length - 20;
            car.Speed = 14;
            car.Route = new[] { missed.Id };
            car.RouteIndex = 0;
            car.Next = -1;
            var traversed = new HashSet<int>();
            for (int tick = 0; tick < 4800; tick++)
            {
                sim.Step(Array.Empty<Obstacle>());
                var lane = graph.Lanes[car.Lane];
                if (car.InJunction && !graph.AllowsMovement(car.Lane, car.Next) ||
                    graph.IsExternalDestination(lane.To) || car.Destination != door.To || visit.Goal?.Approach != door)
                    throw new InvalidOperationException($"Illegal turnaround or lost reservation from {feeder.Id}.");
                if (graph.PlayerOnly(lane)) traversed.Add(lane.Id);
                else if (traversed.Count > 0 && lane.Freeway) break;
            }
            if (traversed.Count != 2 || !graph.Lanes[car.Lane].Freeway || car.Route[^1] != door.Id)
                throw new InvalidOperationException($"Missed-exit recovery failed from {feeder.Id} at {car.Lane} {car.Decision}.");
            tests++;
        }
        Console.WriteLine($"{tests} physical missed-final-exit recoveries passed.");
    }

    private static void CheckDepartureRoutes(RoadNetwork graph)
    {
        // Exhaustive empty-road admission for each legal household/facility pair.
        // This checks ownership and the first/last manoeuvre, not physical travel.
        var sim = new Traffic(graph, 197, 1);
        var car = sim.CreateParkedDriver();
        int tested = 0;
        var schedule = new Traffic(graph, 197, 1);
        schedule.ScheduleParking(197);
        var homes = schedule.Visits.Where(v => v.Home != null).Select(v => v.Home).ToHashSet();
        var outgoingVisitors = schedule.Visits.Where(v => v.Home == null).Select(v => v.Site).ToHashSet();
        if (!homes.Any(f => f.Kind == FacilityKind.Lot))
            throw new InvalidOperationException("No registered apartment households.");
        foreach (var site in graph.Facilities)
        {
            foreach (var goal in graph.Facilities)
                if (homes.Contains(site) != homes.Contains(goal)) Admit(site, goal.Approach.To, goal.Approach);
            if (outgoingVisitors.Contains(site))
                foreach (var gate in graph.Trips.Gateways) Admit(site, gate.Outbound, null);
        }
        if (tested == 0) throw new InvalidOperationException("No facility pairs in Breakwater.");
        var pending = schedule.Visits.First(v => v.Home == null);
        var mouth = pending.Site;
        if (!schedule.RequestDeparture(pending.Car, mouth.Approach.Id))
            throw new InvalidOperationException("Could not reserve scheduled exit.");
        schedule.Target = 0;
        if (!schedule.TryDepartParking(pending.Car, mouth.Approach.Id, mouth.ExitAlong, graph.Trips.Gateways[0].Outbound) ||
            schedule.PendingDepartures != 0 || schedule.CountedAmbientActive != 0 || schedule.CountedScheduledActive != 1)
            throw new InvalidOperationException("Demand drain stranded an in-flight vehicle handoff.");
        Console.WriteLine($"{tested} parking departure path checks passed.");

        void Admit(ParkingFacility site, int destination, Lane final)
        {
            if (!sim.RequestDeparture(car, site.Approach.Id) ||
                !sim.TryDepartParking(car, site.Approach.Id, site.ExitAlong, destination, 0, final) ||
                car.Route.Any(id => graph.PlayerOnly(graph.Lanes[id])) ||
                car.Route.Length > 0 && !graph.AllowsMovement(car.Lane, car.Route[0]) ||
                final != null && car.Route[^1] != final.Id ||
                car.Route.Length > 1 && final != null && !graph.AllowsMovement(car.Route[^2], final.Id) ||
                !sim.RetireToParking(car))
                throw new InvalidOperationException($"Parking handoff {site.Name} to {destination} final {final?.Id} failed.");
            tested++;
        }
    }

    private static float ExhaustiveProjection(Lane lane, System.Numerics.Vector3 point, out System.Numerics.Vector3 nearest)
    {
        float best = float.PositiveInfinity, station = 0;
        nearest = lane.Points[0];
        for (int i = 1; i < lane.Points.Length; i++)
        {
            var a = lane.Points[i - 1];
            var delta = lane.Points[i] - a;
            float t = Math.Clamp(System.Numerics.Vector3.Dot(point - a, delta) / delta.LengthSquared(), 0, 1);
            var p = a + delta * t;
            float square = System.Numerics.Vector3.DistanceSquared(point, p);
            if (square >= best) continue;
            best = square;
            nearest = p;
            station = lane.Distances[i - 1] + t * (lane.Distances[i] - lane.Distances[i - 1]);
        }
        return station;
    }

    public static int Run(RoadNetwork graph, int seed, int seconds, int[] targets, bool replay, int drainSeconds,
        bool parking, int[] traceLanes, string export = null)
    {
        if (seconds < 1 || seconds > 7200 || targets.Any(v => v < 1) || drainSeconds < 0 || drainSeconds > 10800)
            throw new ArgumentOutOfRangeException("Use positive targets and 1..7200 measured seconds and 0..10800 drain seconds.");
        if (traceLanes.Any(id => (uint)id >= graph.Lanes.Length))
            throw new ArgumentOutOfRangeException(nameof(traceLanes), "Lane ID outside this graph.");
        if (graph.IsBreakwater) Console.WriteLine($"Breakwater package v{BreakwaterManifest.Version} {graph.Manifest.Fingerprint}");
        Console.WriteLine($"Active matrix | seed {seed} | {seconds}s after 600 ticks | director off | fleet on | schedule {parking} | " +
            $"nodes {graph.Nodes.Length}, lanes {graph.Lanes.Length}, lane km {graph.Lanes.Sum(l => l.Length) / 1000:F1}");
        bool passed = true;
        foreach (int target in targets)
        {
            var first = Drive(graph, seed, seconds, target, drainSeconds, parking, traceLanes, export);
            passed &= first.Passed;
            if (!replay) continue;
            var second = Drive(graph, seed, seconds, target, drainSeconds, parking, traceLanes);
            bool match = first.Hash == second.Hash;
            Console.WriteLine($"Replay {target}: {(match ? "MATCH" : "MISMATCH")}");
            passed &= match && second.Passed;
        }
        return passed ? 0 : 1;
    }

    // Include both connecting tapers when identifying the current tail of a
    // queue. Adjacent probes overlap and must never be added to the census.
    private static void Trace(Traffic sim, int[] lanes, int[] departures, int seconds)
    {
        foreach (int id in lanes)
        {
            int total = 0, stopped = 0;
            Driver worst = null;
            foreach (var car in sim.Drivers)
            {
                if (car.Displaced || car.Decision == "Arrived" ||
                    car.Lane != id && !(car.InJunction && car.Next == id)) continue;
                total++;
                if (car.Speed < .25f) stopped++;
                if (car.StoppedTicks > (worst?.StoppedTicks ?? 0)) worst = car;
            }
            string detail = worst == null ? "no hold" :
                $"hold {worst.StoppedTicks * Traffic.Dt:F1}s driver {worst.Id} {worst.Lane}->{worst.Next} " +
                $"{worst.StopReason} blocker {worst.BlockingId}";
            Console.WriteLine($"  trace {seconds}s {sim.Network.Lanes[id].Name} {id} out={departures[id]} " +
                $"queue={stopped}/{total} {detail}");
            departures[id] = 0;
        }
    }

    private static Result Drive(RoadNetwork graph, int seed, int seconds, int target, int drainSeconds,
        bool parking, int[] traceLanes, string export = null)
    {
        using var process = Process.GetCurrentProcess();
        int ticks = seconds * 20;
        var sim = new Traffic(graph, seed, target);
        sim.ConfigureFleet(seed);
        if (parking) sim.ScheduleParking(seed);
        var elapsed = new double[ticks];
        var active = new int[ticks];
        var scheduled = new int[ticks];
        int minAmbient = int.MaxValue, peakAmbient = 0, ambientTargetTicks = 0;
        ulong hash = 14695981039346656037;
        void Add(int value) => hash = (hash ^ (uint)value) * 1099511628211;
        long moving = 0, queued = 0;
        int peakStop = 0, invalid = 0, targetTicks = 0;
        double debt = 0, peakDebt = 0;
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < 600; i++) sim.Step(Array.Empty<Obstacle>());
        sim.InitialFill = false;
        Console.WriteLine($"Requested {target} | warmup {timer.Elapsed.TotalSeconds:F2}s | " +
            $"road-active at start {sim.CountedRoadActive} | raw drivers {sim.Active} | " +
            $"parked {sim.ParkedCount}, pending {sim.PendingDepartures}, rejected {sim.RejectedAmbientTrips}");
        var gc = Enumerable.Range(0, 3).Select(GC.CollectionCount).ToArray();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var flow = export == null ? null : new FlowSample(sim);
        int completed = sim.CompletedJourneys;
        int queries = sim.RouteQueries, laneChanges = sim.LaneChangesStarted;
        int narrowsExits = 0, expressExits = 0;
        var departures = traceLanes.Length == 0 ? null : new int[graph.Lanes.Length];
        int blockJourneys = completed, blockNarrows = 0, blockExpress = 0, stalledBlocks = 0;
        int[] closedTicks = new int[sim.Rail?.Gates.Length ?? 0];
        var narrows = graph.Lanes.Select(lane => lane.Name == "Narrows").ToArray();
        var express = graph.Lanes.Select(lane => lane.Name?.Contains("Express") == true).ToArray();
        for (int i = 0; i < ticks; i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step(Array.Empty<Obstacle>());
            elapsed[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            debt = Math.Max(0, debt + elapsed[i] - 50);
            peakDebt = Math.Max(debt, peakDebt);
            foreach (var driver in sim.Drivers)
            {
                if (driver.Displaced || driver.Decision == "Arrived") continue;
                active[i]++;
                flow?.Observe(driver, i);
                if (driver.ScheduledTrip) scheduled[i]++;
                if (driver.InJunction && driver.JunctionTick == sim.Tick && driver.Next >= 0)
                {
                    if (departures != null) departures[driver.Lane]++;
                    if (narrows[driver.Lane] && !narrows[driver.Next]) narrowsExits++;
                    if (express[driver.Lane] && !express[driver.Next]) expressExits++;
                }
                if (driver.Speed >= .25f) moving++;
                else queued++;
                peakStop = Math.Max(peakStop, driver.StoppedTicks);
                if (!float.IsFinite(driver.Along) || !float.IsFinite(driver.Speed) ||
                    !float.IsFinite(driver.ConnectorT) || driver.Speed < 0 ||
                    driver.InJunction && !graph.AllowsMovement(driver.Lane, driver.Next))
                {
                    if (++invalid <= 10)
                        Console.WriteLine($"  invalid tick {sim.Tick} driver {driver.Id} {driver.Kind} " +
                            $"{driver.Lane}@{driver.Along:R} -> {driver.Next} junction {driver.InJunction} " +
                            $"station {driver.ConnectorT:R} speed {driver.Speed:R} {driver.Decision} " +
                            $"stop {driver.StopReason} parking {driver.ParkingLimit} fleet {driver.FleetLimit}");
                }
                Add(driver.Id);
                Add(driver.Lane);
                Add(driver.Next);
                Add(driver.Destination);
                Add(driver.RouteIndex);
                Add(driver.InJunction ? 1 : 0);
                Add(BitConverter.SingleToInt32Bits(driver.Along));
                Add(BitConverter.SingleToInt32Bits(driver.ConnectorT));
                Add(BitConverter.SingleToInt32Bits(driver.Speed));
            }
            if (departures != null && ((i + 1) % 2400 == 0 || i + 1 == ticks))
                Trace(sim, traceLanes, departures, (i + 1) / 20);
            Add(sim.CompletedJourneys);
            for (int g = 0; g < closedTicks.Length; g++)
            {
                if (sim.Rail.Gates[g].Closed) closedTicks[g]++;
                Add((int)sim.Rail.Gates[g].Phase);
            }
            if (sim.ParkedCount > 0)
            {
                Add(sim.ParkedCount);
                Add(sim.PendingDepartures);
            }
            if (flow != null && seconds >= 900)
            {
                int tick = i + 1;
                if (tick == 12000) Console.WriteLine($"  600s hash {hash:x16}");
                if (tick % 600 == 0)
                    flow.Snapshot(export, seed, target, tick / 20, sim.CompletedJourneys - completed);
            }
            if (active[i] >= target) targetTicks++;
            int ambient = active[i] - scheduled[i];
            minAmbient = Math.Min(minAmbient, ambient);
            peakAmbient = Math.Max(peakAmbient, ambient);
            if (ambient >= target) ambientTargetTicks++;
            if ((i + 1) % 12000 == 0)
            {
                // A startup burst cannot excuse a subsequent citywide standstill.
                // Also record local discharge, without asserting that a particular
                // route must attract a trip during every interval.
                if (sim.CompletedJourneys == blockJourneys) stalledBlocks++;
                Console.WriteLine($"  at {(i+1)/20}s ambient {ambient}, scheduled {scheduled[i]}, " +
                    $"min ambient {minAmbient}, departures {sim.FacilityExits}, arrivals {sim.FacilityArrivals}, " +
                    $"completed {sim.CompletedJourneys}, active {active[i]}, queued {sim.Drivers.Count(d => d.Speed < .25f)}, " +
                    $"10min journeys/Narrows/express {sim.CompletedJourneys-blockJourneys}/{narrowsExits-blockNarrows}/{expressExits-blockExpress}, " +
                    $"stopped >120s {sim.Drivers.Count(d => d.StoppedTicks > 2400)}");
                blockJourneys = sim.CompletedJourneys;
                blockNarrows = narrowsExits;
                blockExpress = expressExits;
            }
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        for (int g = 0; g < gc.Length; g++) gc[g] = GC.CollectionCount(g) - gc[g];
        process.Refresh();
        Array.Sort(elapsed);
        Array.Sort(active);
        Array.Sort(scheduled);
        double P(double percentile) => elapsed[(int)Math.Ceiling(ticks * percentile) - 1];
        double rate = seconds * 1000d / elapsed.Sum();
        int journeys = sim.CompletedJourneys - completed;
        bool sustained = minAmbient >= target;
        bool realtime = rate >= 1 && elapsed[(int)Math.Ceiling(ticks * .95) - 1] <= 50;
        Console.WriteLine($"  active min/median/max {active[0]}/{active[ticks/2]}/{active[^1]} | " +
            $"at target {targetTicks}/{ticks} ticks | mean moving {moving/(double)ticks:F1}, queued {queued/(double)ticks:F1} | " +
            $"journeys {journeys}, longest stop {peakStop * Traffic.Dt:F1}s, invalid {invalid}, repairs {sim.RouteRepairs} | " +
            $"parked {sim.ParkedCount}, pending {sim.PendingDepartures}, rejected {sim.RejectedAmbientTrips}");
        Console.WriteLine($"  NPC searches {sim.RouteQueries - queries}, changes {sim.LaneChangesStarted - laneChanges} | " +
            $"exits Narrows {narrowsExits}, express {expressExits} | closed gate ticks [{string.Join(",", closedTicks)}]");
        Console.WriteLine($"  ambient min/max {minAmbient}/{peakAmbient} | ambient target {ambientTargetTicks}/{ticks} ticks | " +
            $"scheduled min/median/max {scheduled[0]}/{scheduled[ticks/2]}/{scheduled[^1]} | " +
            $"departures {sim.FacilityExits}, arrivals {sim.FacilityArrivals}, returned {sim.ReturnedHome}");
        foreach (var driver in sim.Drivers.Where(d => d.StoppedTicks > 2400 && d.StopReason != "Following gap")
            .OrderByDescending(d => d.StoppedTicks).Take(5))
            Console.WriteLine($"  waiting {driver.StoppedTicks * Traffic.Dt:F1}s {driver.Id} {graph.Lanes[driver.Lane].Name} " +
                $"{driver.Lane}->{driver.Next} {driver.StopReason} blocker {driver.BlockingId}");
        if (traceLanes.Length > 0)
            foreach (var d in sim.Drivers.Where(d => traceLanes.Contains(d.Lane)).OrderBy(d => d.Lane).ThenBy(d => d.Along))
                Console.WriteLine($"  vehicle {d.Id} {d.Kind} {d.Lane}@{d.Along:F1}/{graph.Lanes[d.Lane].Length:F1} " +
                    $"speed {d.Speed:F2} -> {d.Next}, destination {d.Destination}, scheduled {d.ScheduledTrip}, " +
                    $"door {sim.Visits.FirstOrDefault(v=>v.Car==d)?.Goal?.Approach.Id}, " +
                    $"next lanes [{string.Join(",",d.Route.Skip(d.RouteIndex).Take(4))}], " +
                    $"stop {d.StoppedTicks * Traffic.Dt:F1}s {d.StopReason} blocker {d.BlockingId}, decision {d.Decision}");
        Console.WriteLine($"  step p50/p95/p99/max ms {P(.5):F2}/{P(.95):F2}/{P(.99):F2}/{P(1):F2} | " +
            $"rate {rate:F2}x | peak/final debt {peakDebt:F1}/{debt:F1}ms | " +
            $"allocated {allocated / ticks} B/tick | GC {string.Join("/", gc)} | " +
            $"process peak {process.PeakWorkingSet64 / 1048576d:F1} MiB | hash {hash:x16} | " +
            $"sustained {sustained}, realtime {realtime}, 10min blocks without completions {stalledBlocks}");
        flow?.Write(Path.Combine(export, $"{seed}-{target}.tsv"));
        if (drainSeconds > 0)
        {
            sim.Target = 0;
            int before = sim.CountedRoadActive;
            for (int i = 0; i < drainSeconds * 20 && sim.Active > 0; i++)
            {
                sim.Step(Array.Empty<Obstacle>());
                Add(sim.Active);
                if ((i + 1) % 12000 == 0 || i + 1 == 2400 && drainSeconds > 120)
                    Console.WriteLine($"  release +{(i + 1)/20}s {sim.CountedRoadActive} active, " +
                        $"{sim.Drivers.Count(d => d.StoppedTicks > 2400)} stopped over 120s");
            }
            if (drainSeconds > 120)
                foreach (var d in sim.Drivers.OrderBy(d => d.StopReason == "Following gap").ThenByDescending(d => d.StoppedTicks).Take(25))
                    Console.WriteLine($"  remaining {d.Id} {d.Kind} {d.Lane}@{d.Along:F1} -> {d.Next} " +
                        $"goal {d.Destination} scheduled {d.ScheduledTrip} prev {d.PreviousLane} change {d.ChangeTick} door {sim.Visits.FirstOrDefault(v=>v.Car==d)?.Goal?.Approach.Id} route [{string.Join(",", d.Route.Skip(d.RouteIndex).Take(4))}] " +
                        $"{d.StoppedTicks * Traffic.Dt:F1}s {d.StopReason} blocker {d.BlockingId}");
            Console.WriteLine($"  drain {drainSeconds}s {before}->{sim.CountedRoadActive} active, " +
                $"{sim.Drivers.Count(d => d.StoppedTicks > 2400)} stopped over 120s");
        }
        return new Result(hash, sustained && realtime && invalid == 0 && journeys > 0 && stalledBlocks == 0);
    }
}
