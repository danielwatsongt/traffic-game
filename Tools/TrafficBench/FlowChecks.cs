using Commute.Simulation;

// Same population and stop threshold as ActiveMatrix. Keep diagnostics outside the timed step.
internal sealed class FlowSample
{
    private sealed class Counts
    {
        public int Arrivals, Entries, Occupied, Stopped, Age, Green, Idle, Last;
        public readonly Dictionary<string,int> Reasons = new();
    }
    private readonly Traffic sim;
    private readonly Counts[] lanes;
    private readonly Dictionary<Driver,(int,int,int)> seen = new();

    public FlowSample(Traffic traffic)
    {
        sim = traffic;
        lanes = sim.Network.Lanes.Select(_ => new Counts()).ToArray();
        foreach (var d in sim.Drivers) seen[d] = Key(d);
    }

    private (int,int,int) Key(Driver d)
    {
        var lane = sim.Network.Lanes[d.Lane];
        return (lane.From, lane.To, d.TripGeneration);
    }

    public void Observe(Driver d, int tick)
    {
        var c = lanes[d.Lane];
        var key = Key(d);
        if (!seen.TryGetValue(d, out var old) || old != key)
        {
            c.Arrivals++;
            seen[d] = key;
        }
        c.Occupied++;
        if (d.InJunction && d.JunctionTick == sim.Tick) { c.Entries++; c.Last = tick; }
        if (d.Speed >= .25f) return;
        c.Stopped++;
        c.Age = Math.Max(c.Age, d.StoppedTicks);
        c.Reasons[d.StopReason] = c.Reasons.GetValueOrDefault(d.StopReason) + 1;
        var l = sim.Network.Lanes[d.Lane];
        if (d.InJunction || l.Length - d.Along >= 10 || sim.Network.Controls[l.To] != Control.Signal ||
            d.Next < 0 || !sim.SignalAllows(l, sim.Network.Lanes[d.Next])) return;
        c.Green++;
        if (tick - c.Last >= 80) c.Idle++;
    }

    // Cumulative lane counters stay compatible with the ten-minute export.
    // At each quarter hour difference them by node and record the live queue.
    private readonly Dictionary<int, (int arrivals, int entries, int ticks)> previous = new();
    public void Snapshot(string folder, int seed, int target, int seconds, int trips)
    {
        Directory.CreateDirectory(folder);
        string prefix = Path.Combine(folder, $"{seed}-{target}");
        bool quarter = seconds % 900 == 0;
        var active = sim.Drivers.Where(d => !d.Displaced && d.Decision != "Arrived").ToArray();
        // Preserve the immediate blocker, movement and trip identity for long
        // holds between snapshots, including queue heads on other approaches.
        using var trace = new StreamWriter(prefix + "-waits.tsv", append: seconds > 30);
        if (seconds == 30)
            trace.WriteLine("seconds\tid\ttrip\tkind\tlane\tm\tconnector\tnext\tspeed\tstoppedTicks\treason\tblocker\tgoal\tdecision\tplan\tprevious\tscheduled");
        foreach (var d in active)
        {
            if (!quarter && d.StoppedTicks < 600 && d.Speed >= .25f) continue;
            trace.WriteLine(FormattableString.Invariant($"{seconds}\t{d.Id}\t{d.TripGeneration}\t{d.Kind}\t{d.Lane}\t{d.Along:F1}\t{(d.InJunction ? d.ConnectorT : -1):F1}\t{d.Next}\t{d.Speed:F2}\t{d.StoppedTicks}\t{d.StopReason}\t{d.BlockingId}\t{d.Destination}\t{d.Decision}\t{string.Join(",", d.Route.Skip(d.RouteIndex).Take(3))}\t{d.PreviousLane}\t{d.ScheduledTrip}"));
        }
        if (!quarter) return;
        Write($"{prefix}-{seconds / 60:D3}m.tsv");
        using var output = new StreamWriter(prefix + "-junctions.csv", append: seconds > 900);
        if (seconds == 900)
            output.WriteLine("minute,node,x_m,z_m,control,arrivals,departures,queue,stopped_in_connector,oldest_id,trip,lane,wait_s,reason,stopped_vehicle_s");
        var queues = active.Where(d => d.Speed < .25f).ToLookup(d => sim.Network.Lanes[d.Lane].To);
        for (int node = 0; node < sim.Network.Nodes.Length; node++)
        {
            int arrivals = 0, entries = 0, stopped = 0;
            foreach (int id in sim.Network.Incoming[node])
            {
                var lane = lanes[id];
                arrivals += lane.Arrivals;
                entries += lane.Entries;
                stopped += lane.Stopped;
            }
            var last = previous.GetValueOrDefault(node);
            previous[node] = (arrivals, entries, stopped);
            var p = sim.Network.Nodes[node];
            var queue = queues[node];
            var oldest = queue.OrderByDescending(d => d.StoppedTicks).ThenBy(d => d.Id).FirstOrDefault();
            string reason = (oldest?.StopReason ?? "").Replace('"', ' ').Replace(',', ' ');
            output.WriteLine(FormattableString.Invariant($"{seconds/60},{node},{p.X:F1},{p.Z:F1},{sim.Network.Controls[node]},{arrivals-last.arrivals},{entries-last.entries},{queue.Count(d => !d.InJunction)},{queue.Count(d => d.InJunction)},{oldest?.Id},{oldest?.TripGeneration},{oldest?.Lane},{(oldest?.StoppedTicks ?? 0)/20.0:F2},{reason},{(stopped-last.ticks)/20.0:F2}"));
        }
        Console.WriteLine($"  snapshot {seconds / 60}m active {active.Length}, trips {trips}, stopped {queues.Sum(g => g.Count())}");
    }

    public void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.CreateText(path);
        foreach (var l in sim.Network.Lanes)
        {
            var c = lanes[l.Id];
            file.WriteLine($"{l.Id}\t{l.From}\t{l.To}\t{l.Road}\t{l.Name}\t{l.Side}\t{l.Class}\t{sim.Network.Controls[l.To]}\t" +
                $"{c.Arrivals}\t{c.Entries}\t{c.Occupied}\t{c.Stopped}\t{c.Age}\t{c.Green}\t{c.Idle}\t" +
                $"{string.Join("|", c.Reasons.Select(p => p.Key + "=" + p.Value))}\t{string.Join(",", sim.Network.LegalMovements[l.Id])}");
        }
    }
}

internal static class FlowChecks
{
    public static void Run(RoadNetwork graph)
    {
        foreach (var lane in graph.Lanes)
        {
            var moves = graph.LegalMovements[lane.Id];
            if (moves.Length == 0 && graph.Outgoing[lane.To].Length != 0)
                throw new Exception($"No movement {lane.Id} {lane.Name}");
            if (graph.Continuous[lane.To] && (moves.Length != 1 || graph.Lanes[moves[0]].To == lane.From))
                throw new Exception($"Bad continuation {lane.Id}");
            if (lane.Side > 0 && !graph.IsFreewayPort(lane.To) && moves.Any(id => graph.Lanes[id].To == lane.From))
                throw new Exception($"Outside U-turn {lane.Id}");
        }
        if (graph.MovementsConflict(424,426,427,425)) throw new Exception("Milk bend pinches opposing lanes");
        Console.WriteLine($"{graph.Continuous.Count(b => b)} continuous nodes");
        var sim = new Traffic(graph, 197, 0);
        for (int tick = 0; tick < 960; tick++)
        {
            if (sim.Green(graph.Lanes[668]) != sim.Green(graph.Lanes[674]) ||
                sim.Green(graph.Lanes[668]) && sim.Green(graph.Lanes[872]))
                throw new Exception("Skew diamond splits West across phases");
            sim.Step(Array.Empty<Obstacle>());
        }
        var gps = new Navigation(graph);
        // A last-second lateral move can still continue on Crown without
        // returning to the exact departure lane chosen by the original search.
        void Match(int id)
        {
            var lane = graph.Lanes[id];
            var point = lane.At(lane.Length - 12, out var heading);
            gps.Match(point, heading);
            gps.Update(sim, gps.MatchedLane, gps.Remaining, 0);
            if (gps.MatchedLane != id || !gps.HasEta || gps.ActualEta != gps.Eta)
                throw new Exception($"GPS lost lane {id}");
        }
        Match(225);
        int revision = gps.RouteRevision;
        var roads = gps.ActiveRoute.Legs.Select(l => graph.Lanes[l.EntryLane].Road).ToArray();
        Match(226);
        if (gps.RouteRevision != revision || !roads.SequenceEqual(gps.ActiveRoute.Legs.Select(l => graph.Lanes[l.EntryLane].Road)))
            throw new Exception("Ordinary lane change lost the itinerary");
        foreach (var (id, remaining, next) in new[] { (105,57f,100), (257,76f,406), (295,59f,257),
            (755,65f,283), (285,65f,756), (367,65f,362) })
        {
            var t = new Traffic(graph,197,0) { NaturalWalkers=false };
            var l = graph.Lanes[id];
            var car = new Driver { Id=1, Lane=id, Along=l.Length-remaining, Desired=.94f, Headway=2,
                Destination=graph.Lanes[next].To, Route=new[]{next}, Kind=VehicleKind.Semi };
            var point=l.At(car.Along,out var h);
            car.Rig=new FreightRig(l.From,true,1,point,h);
            t.Drivers.Add(car);
            for(int i=0;i<1500 && !car.InJunction;i++)t.Step(Array.Empty<Obstacle>());
            if (!car.InJunction || !graph.AllowsMovement(car.Lane,car.Next) ||
                graph.Lanes[car.Next].Road != graph.Lanes[next].Road)
                throw new Exception($"Truck stranded at {id} for {next}: {car.StopReason}");
        }
        var merge = new Traffic(graph,311,0) { NaturalWalkers = false };
        foreach (var (id, next) in new[] { (258,899), (259,901) })
        {
            var lane = graph.Lanes[id];
            float station = lane.Length - 60;
            var p = lane.At(station, out var heading);
            merge.Drivers.Add(new Driver { Id=id, Lane=id, Along=station, Desired=.95f, Headway=2,
                Destination=graph.Lanes[next].To, Route=new[]{next}, Kind=VehicleKind.Semi,
                Rig=new FreightRig(lane.From,true,1,p,heading) });
        }
        for(int i=0;i<2400 && merge.Drivers.Any(d=>d.Lane is 258 or 259);i++) merge.Step(Array.Empty<Obstacle>());
        if (merge.Drivers.Any(d=>d.Lane is 258 or 259)) throw new Exception("Opposing truck changes blocked");
        // A blockage on one receiving lane must not close its parallel lane.
        var paired = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var obstacle = new[] { new Obstacle(216, 1, 9, 0) };
        Driver Lead(int entry, int exit)
        {
            var d = new Driver { Id = entry, Lane = entry, Next = exit,
                Along = graph.Lanes[entry].Length - Traffic.RegionalStopSetback,
                Desired = 1, Headway = 1.3f, Destination = graph.Lanes[exit].To,
                Route = new[] { exit }, ChangeTick = 100000 };
            paired.Drivers.Add(d);
            return d;
        }
        while (paired.Green(graph.Lanes[210])) paired.Step(Array.Empty<Obstacle>());
        while (!paired.Green(graph.Lanes[210])) paired.Step(Array.Empty<Obstacle>());
        var held = Lead(210, 216);
        var free = Lead(211, 217);
        for (int i = 0; i < 1200 && free.Lane != 217; i++)
        {
            paired.Step(obstacle);
            if (held.InJunction || held.SurfaceCommitted || held.Lane != 210)
                throw new Exception($"Blocked receiver admitted {held.Lane}->{held.Next} at {paired.Tick} {held.Decision}");
        }
        for (int i = 0; i < 1200 && held.Lane != 216; i++) paired.Step(Array.Empty<Obstacle>());
        if (free.Lane != 217 || held.Lane != 216) throw new Exception("Parallel release failed");
        Queue(graph, 5);
        Queue(graph, 20);
        JuniperYield(graph);
        EnduranceRegressions.Run(graph);
    }

    private static void JuniperYield(RoadNetwork graph)
    {
        var empty = Array.Empty<Obstacle>();
        Driver Approach(int lane, int exit, float distance, float speed) => new Driver
        {
            Id = lane, Lane = lane, Along = graph.Lanes[lane].Length - distance, Speed = speed,
            Headway = 1.3f, Desired = 1, Route = new[] { exit }, Destination = graph.Lanes[exit].To
        };

        // Water Tower / Juniper 3. Check every legal turn and through movement.
        int node = graph.Lanes[436].To;
        foreach (int entry in graph.Incoming[node])
        foreach (int exit in graph.LegalMovements[entry])
        {
            var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
            var lane = graph.Lanes[entry];
            var car = Approach(entry, exit, 50, lane.Speed);
            sim.Drivers.Add(car);
            float slowest = lane.Speed;
            while (!car.InJunction && sim.Tick < 200)
            {
                sim.Step(empty);
                slowest = Math.Min(slowest, car.Speed);
            }
            if (sim.RequiresStop(lane) || !car.InJunction || car.Next != exit || slowest < 4 || slowest > 7)
                throw new Exception($"Bad clear Juniper approach {entry}->{exit} at {slowest:F2} m/s");
        }

        // A short crossing can clear during the approach. A sustained blockage
        // must still make the same driver stop outside the intersection.
        foreach (bool blocked in new[] { false, true })
        {
            var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
            var across = Approach(512, 514, 5.5f, 5.5f);
            var car = Approach(436, 438, 17.5f, graph.Lanes[436].Speed);
            sim.Drivers.Add(across);
            sim.Drivers.Add(car);
            var obstruction = new[] { new Obstacle(438, 0, 8, 0) };
            float slowest = car.Speed;
            while (!car.InJunction && sim.Tick < 240)
            {
                bool closed = blocked && sim.Tick < 120;
                sim.Step(closed ? obstruction : empty);
                slowest = Math.Min(slowest, car.Speed);
                if (closed && (car.SurfaceCommitted || car.Along + car.Length / 2 >= graph.Lanes[436].Length))
                    throw new Exception("Entered Juniper without receiving space");
                if ((car.SurfaceCommitted || car.InJunction) && across.Lane == 512 &&
                    (!across.InJunction || across.ConnectorT <= graph.LastConflict(512, 514, 436, 438)))
                    throw new Exception("Failed to yield to cross traffic");
            }
            if (!car.InJunction || car.Next != 438 || (blocked ? slowest > .05f : slowest < 1))
                throw new Exception($"Juniper release failed, blocked={blocked}, min={slowest:F2} m/s");
        }
    }

    // Replay identical arrivals through the three East signals and competing streets.
    public static void East(RoadNetwork graph)
    {
        var signals = graph.Trips.EastSignals;
        foreach (int interval in new[] { 180, 90 })
        foreach (bool offset in new[] { false, true })
        {
            graph.Trips.EastSignals = offset ? signals : null;
            var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
            graph.Trips.EastSignals = signals;
            var start = new Dictionary<Driver, int>();
            var stopped = new HashSet<Driver>();
            var done = new HashSet<Driver>();
            int stops = 0, duration = 0, cross = 0, spill = 0, discharge = 0, sideCars = 0, id = 0;
            const int cut = 24000;
            for (int tick = 0; tick < cut + 12000; tick++)
            {
                void Feed(int period, int shift, params int[] route)
                {
                    if (tick >= cut || tick % period != shift) return;
                    var lane = graph.Lanes[route[0]];
                    if (sim.OnLane(lane.Id).Any(d => d.Along < 16)) throw new Exception("Blocked origin");
                    var car = new Driver { Id = ++id, Lane = lane.Id, Along = 5, Desired = .94f + id % 7 * .02f,
                        Headway = 1.3f, Speed = lane.Speed, Route = route[1..], Destination = graph.Lanes[route[^1]].To,
                        ChangeTick = 100000 };
                    sim.Drivers.Add(car);
                    if (lane.Name == "East") start.Add(car, tick);
                    else sideCars++;
                }
                Feed(interval * 2, 0, 199,172,145,114,59);
                Feed(interval * 2, interval, 200,173,146,115,60);
                Feed(500,40,175,171);
                Feed(700,100,170,174);
                Feed(360,60,108,116);
                Feed(400,80,109,117);
                Feed(300,10,110,118);
                Feed(400,130,119,111);
                Feed(360,30,120,112);
                Feed(300,50,121,113);
                Feed(630,70,57,61);
                Feed(680,140,62,58);
                sim.Step(Array.Empty<Obstacle>());
                foreach (var d in sim.Drivers)
                {
                    if (!start.ContainsKey(d)) { if (d.Speed < .25f) cross++; continue; }
                    if (d.Lane is 59 or 60)
                    {
                        if (done.Add(d))
                        {
                            duration += tick - start[d];
                            if (tick < cut) discharge++;
                        }
                        continue;
                    }
                    if (d.Speed < .25f)
                    {
                        if (stopped.Add(d)) stops++;
                        if (d.Along < 15) spill++;
                    }
                    else if (d.Speed > 2) stopped.Remove(d);
                }
            }
            Console.WriteLine($"{interval} offset={offset} completed {done.Count}/{start.Count} stops {stops} " +
                $"mean {duration * .05 / done.Count:F1}s cut {discharge} spill {spill * .05:F1}s " +
                $"cross stop {cross * .05 / sideCars:F1}s N={sideCars}");
            if (done.Count != start.Count || sim.Drivers.Count != 0) throw new Exception($"East failed to drain: {string.Join(";",sim.Drivers.Select(d => $"{d.Lane}->{d.Next} {d.StopReason}"))}");
        }
    }

    private static void Queue(RoadNetwork graph, int count)
    {
        var lane = graph.Lanes[210];
        var exit = graph.Lanes[216];
        // Hold the longer queue behind a closure and release under continuous permission.
        var control = graph.Controls[lane.To];
        if (count == 20) graph.Controls[lane.To] = Control.Yield;
        var sim = new Traffic(graph, 197, 0);
        void Step() => sim.Step(Array.Empty<Obstacle>());
        if (count == 5)
        {
            while (sim.Green(lane)) Step();
            while (!sim.Green(lane)) Step();
            while (sim.Green(lane)) Step();
        }
        else sim.BlockedJunctions.Add(lane.To);
        var cars = new List<Driver>();
        for (int i = 0; i < count; i++)
        {
            var d = new Driver { Id = i + 1, Lane = lane.Id, Along = lane.Length - 12 - i * 9, Speed = 4,
                Desired = 1, Headway = 1.3f, Destination = exit.To, Route = new[] {exit.Id}, ChangeTick = 100000 };
            sim.Drivers.Add(d);
            cars.Add(d);
        }
        if (count == 5) { while (!sim.Green(lane)) Step(); }
        else { for (int i = 0; i < 1400; i++) Step(); sim.BlockedJunctions.Clear(); }
        if (cars.Any(d => d.Speed > .25f || d.InJunction)) throw new Exception("Queue failed to form");
        var start = sim.Tick;
        var launch = new Dictionary<int,int>();
        var enter = new Dictionary<int,int>();
        while (sim.Tick - start < 1400 && enter.Count < count)
        {
            Step();
            float previous = float.PositiveInfinity;
            foreach (var d in cars)
            {
                if (d.Speed > .25f) launch.TryAdd(d.Id, sim.Tick - start);
                if (d.InJunction) enter.TryAdd(d.Id, sim.Tick - start);
                if (d.Lane != lane.Id) continue;
                float station = d.InJunction ? lane.Length + d.ConnectorT : d.Along;
                if (previous - station < d.Length) throw new Exception("Queue overlap");
                previous = station;
            }
        }
        graph.Controls[lane.To] = control;
        Console.WriteLine($"{count} cars, launch ticks {string.Join(",", launch.Values.Take(5))}, entries {enter.Count}, last {enter.Values.LastOrDefault() * Traffic.Dt:F2}s");
        if (enter.Count != count || launch.Count != count || launch[5] > 100 ||
            Enumerable.Range(2, 4).Any(i => launch[i] <= launch[i - 1]))
            throw new Exception("Queue failed to discharge in order");
    }
}
