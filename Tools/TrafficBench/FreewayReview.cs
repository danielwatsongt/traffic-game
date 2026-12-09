using System.Globalization;
using Commute.Simulation;

internal static class FreewayReview
{
    private readonly record struct Site(string Name, int Node, int ReceiverSide, int Feeders);
    private readonly record struct Stream(int Approach, int Receiver, string Role);
    private static readonly System.Reflection.FieldInfo BrakeReason = typeof(Driver).GetField("BrakeReason");

    public static void Run(RoadNetwork graph, string directory)
    {
        Directory.CreateDirectory(directory);
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        using var metrics = File.CreateText(Path.Combine(directory, "metrics.csv"));
        using var speeds = File.CreateText(Path.Combine(directory, "speeds.csv"));
        metrics.WriteLine("site,phase,stream,approach,receiver,offered,admitted,discharged_per_minute,mean_approach_vehicles,mean_receiving_vehicles,approach_occupied_pct,receiving_occupied_pct,max_queue_vehicles,max_queue_tail_m,max_wait_s,mean_kmh,min_kmh,stop_events,end_queue_vehicles,end_pending,last_20s_mean_kmh");
        speeds.WriteLine("site,phase,second,stream,driver,lane,in_connector,station_m,kmh,brake_reason,stop_reason");

        var merges = (Dictionary<int, string>)typeof(RegionalTrips).GetField("MergeNames")?.GetValue(graph.Trips);
        var sites = new List<Site>();
        foreach (var m in graph.Trips.Movements)
        {
            if (m.Name.EndsWith("on-ramp"))
                sites.Add(new Site(m.Name.Replace("on-ramp", "entrance"), m.To, 1, 2));
            else if (m.Name.EndsWith("off-ramp"))
                sites.Add(new Site(m.Name, m.From, 1, 2));
            else if (m.Name.StartsWith("Stack") && !m.Through)
                sites.Add(new Site(m.Name, m.To, m.Name.EndsWith("to B east") ? 2 : 1, 2));
            else if (m.Name.StartsWith("Cloverleaf") && m.Through)
                sites.Add(new Site(m.Name.Replace("through", "return"), m.To, 1, 3));
        }
        foreach (var m in graph.Trips.Movements.Where(m => m.Name.StartsWith("Cloverleaf") && !m.Through))
        {
            var destination = m.Name.Split(" to ")[1];
            var landing = graph.Nodes[m.To] - new System.Numerics.Vector3(-1575, 0, -1417.5f);
            bool loop = landing.X * landing.X + landing.Z * landing.Z < 160 * 160;
            string name = $"Cloverleaf {destination} {(loop ? "loop" : "outer")} arrival";
            sites.Add(new Site(name, m.To, 1, 2));
        }
        for (int i = 0; i < graph.Trips.Gateways.Length; i++)
            sites.Add(new Site($"Gateway {i + 1} external outbound", graph.Trips.Gateways[i].Outbound, 1, 2));

        foreach (var site in sites)
        {
            int node = merges?.Where(pair => pair.Value == site.Name).Select(pair => pair.Key)
                .DefaultIfEmpty(site.Node).Single() ?? site.Node;
            var streams = Streams(graph, site with { Node = node }, merges != null);
            if (streams.Length < 2)
                throw new InvalidOperationException($"Missing streams for {site.Name} at {node}");
            RunSite(graph, site.Name, streams, metrics, speeds, false);
            if (site.Name == "D3 A northeast entrance")
                RunSite(graph, site.Name, streams, metrics, speeds, true);
        }
#if !FREEWAY_BASELINE
        Isolated(graph, speeds);
        SingleEntrances(graph, speeds);
#endif
    }

    private static Stream[] Streams(RoadNetwork graph, Site site, bool after)
    {
        var incoming = graph.Incoming[site.Node].Select(id => graph.Lanes[id]).ToArray();
        if (site.Name.Contains("external outbound"))
        {
            if (after) return incoming.Select(l => new Stream(l.Id, -1, $"through {l.Side + 1}")).ToArray();
            int ramp = graph.Outgoing[site.Node].Single();
            return incoming.Select(l => new Stream(l.Id, ramp, $"through {l.Side + 1}")).ToArray();
        }
        var outgoing = graph.Outgoing[site.Node].Select(id => graph.Lanes[id]).ToArray();
        var carriageway = outgoing.Where(l => l.Freeway || l.Distributor)
            .OrderBy(l => l.Side).ToArray();
        if (site.Name.EndsWith("off-ramp"))
        {
            var through = incoming.Single(l => l.Freeway && l.Side == 1);
            int ramp = outgoing.Single(l => l.Class == RoadClass.Ramp).Id;
            int outer = incoming.Where(l => l.Freeway).OrderBy(l => l.Side).Last().Id;
            return new[] { new Stream(through.Id, carriageway[1].Id, "outside through"),
                new Stream(outer, ramp, "exit"),
                new Stream(incoming.Single(l => l.Freeway && l.Side == 0).Id, carriageway[0].Id, "independent inner") };
        }
        int receiver = carriageway[Math.Min(site.ReceiverSide, carriageway.Length - 1)].Id;
        if (after && incoming.Any(l => l.Auxiliary)) receiver = carriageway[^1].Id;

        var streams = new List<Stream>();
        var main = incoming.Where(l => l.Freeway || l.Distributor).ToArray();
        bool returnPort = site.Feeders == 3;
        var nonCarr = incoming.Where(l => !l.Freeway && !l.Distributor).ToArray();
        if (after && nonCarr.Length == 0)
        {
            var first = main[^2];
            var second = main[^1];
            streams.Add(new Stream(first.Id, receiver, "receiving approach"));
            streams.Add(new Stream(second.Id, receiver, "ramp 1"));
            if (returnPort) streams.Add(new Stream(second.Id, receiver, "ramp 2"));
            if (first.Freeway && first.Side > 0)
                streams.Add(new Stream(main[0].Id, carriageway[0].Id, "independent inner"));
        }
        else
        {
            var primary = main.FirstOrDefault(l => l.Freeway) ?? main[0];
            var parallel = main.Where(l => l.Road == primary.Road).ToArray();
            int side = site.Name == "Stack A northeast to B east" ? 1 : Math.Min(site.ReceiverSide, parallel.Length - 1);
            int receivingApproach = parallel[side].Id;
            streams.Add(new Stream(receivingApproach,
                site.Name == "Stack A northeast to B east" ? carriageway[1].Id : receiver, "receiving approach"));
            var ramps = returnPort ? incoming.Where(l => l.Road != primary.Road).ToArray() : nonCarr;
            for (int i = 0; i < ramps.Length; i++)
                streams.Add(new Stream(ramps[i].Id, receiver, $"ramp {i + 1}"));
            if (primary.Freeway) streams.Add(new Stream(primary.Id, carriageway[0].Id, "independent inner"));
        }
        return streams.ToArray();
    }

    private sealed class Counts
    {
        public int Offered, Admitted, Discharged, MaxQueue, EndQueue, Stops;
        public float MaxWait, MaxTail, MinSpeed = float.PositiveInfinity;
        public double Speed, Approach, Receiving, TailSpeed;
        public int SpeedSamples, Samples, TailSamples, ApproachOccupied, ReceivingOccupied;
    }

    private static void RunSite(RoadNetwork graph, string name, Stream[] streams,
        StreamWriter metrics, StreamWriter profile, bool blocked)
    {
        var traffic = new Traffic(graph, 197, 0);
        var queues = streams.Select(_ => new Queue<int>()).ToArray();
        var active = new Dictionary<int, (int Stream, float Wait, bool Stopped, bool Counted)>();
        var counts = streams.Select(_ => new Counts()).ToArray();
        const int moving = 900, heavy = 3300, end = 9200;
        int id = 0, phaseStart = 0;
        var obstacle = streams[1].Receiver >= 0
            ? new[] { new Obstacle(streams[1].Receiver, 3, 18, 0) }
            : Array.Empty<Obstacle>();
        string Phase(int tick) => (blocked ? "blocked_" : "") +
            (tick < moving ? "moving" : tick < heavy ? "sustained" : "recovery");

        for (int tick = 0; tick <= end; tick++)
        {
            if (tick == moving || tick == heavy || tick == end)
            {
                float minutes = (tick - phaseStart) * Traffic.Dt / 60;
                for (int s = 0; s < streams.Length; s++)
                {
                    var c = counts[s];
                    var stream = streams[s];
                    metrics.WriteLine($"{name},{Phase(tick - 1)},{stream.Role},{stream.Approach},{stream.Receiver}," +
                        $"{c.Offered},{c.Admitted},{c.Discharged / minutes:F1},{c.Approach / Math.Max(1, c.Samples):F2}," +
                        $"{c.Receiving / Math.Max(1, c.Samples):F2},{100.0 * c.ApproachOccupied / Math.Max(1, c.Samples):F1}," +
                        $"{100.0 * c.ReceivingOccupied / Math.Max(1, c.Samples):F1},{c.MaxQueue},{c.MaxTail:F1},{c.MaxWait:F2}," +
                        $"{c.Speed * 3.6 / Math.Max(1, c.SpeedSamples):F2},{(float.IsInfinity(c.MinSpeed) ? 0 : c.MinSpeed * 3.6f):F2},{c.Stops}," +
                        $"{c.EndQueue},{queues[s].Count},{c.TailSpeed * 3.6 / Math.Max(1, c.TailSamples):F2}");
                    if (graph.Trips.GetType().GetField("MergeNames") != null)
                    {
                        string phase = Phase(tick - 1);
                        if (phase.EndsWith("moving") && c.Stops != 0 ||
                            phase == "sustained" && c.Discharged == 0 ||
                            stream.Role == "independent inner" && c.Stops != 0 ||
                            phase == "blocked_recovery" && (c.EndQueue != 0 || c.Discharged == 0 ||
                                c.TailSpeed * 3.6 / Math.Max(1, c.TailSamples) < 78))
                            throw new InvalidOperationException($"{name} {phase} {stream.Role} failed flow checks.");
                    }
                    counts[s] = new Counts();
                }
                if (tick == heavy)
                    foreach (var queue in queues) queue.Clear(); // Withdraw demand which has not entered the test road.
                phaseStart = tick;
            }
            if (tick == end) break;
            int cadence = tick < moving ? 155 : tick >= heavy ? 285 : blocked ? 68 : 47;
            for (int s = 0; s < streams.Length; s++)
            {
                var stream = streams[s];
                if (tick % cadence == (s * 39) % cadence)
                {
                    queues[s].Enqueue(tick);
                    counts[s].Offered++;
                }
                var approach = graph.Lanes[stream.Approach];
                if (queues[s].Count > 0 && Enumerable.Range(0, streams.Length).Any(other =>
                    streams[other].Approach == stream.Approach && queues[other].Count > 0 &&
                    queues[other].Peek() < queues[s].Peek())) continue;
                float at = Math.Max(1, approach.Length - 145);
                if (queues[s].Count == 0 || traffic.Drivers.Any(d => d.Lane == stream.Approach &&
                    !d.InJunction && Math.Abs(d.Along - at) < 12)) continue;
                queues[s].Dequeue();
                int destination = stream.Receiver < 0 ? approach.To : graph.Lanes[stream.Receiver].To;
                var driver = new Driver { Id = ++id, Lane = stream.Approach, Along = at, Destination = destination,
                    Route = stream.Receiver < 0 ? Array.Empty<int>() : new[] { stream.Receiver },
                    Speed = approach.Speed, Desired = 1, Headway = 1.1f, ChangeTick = int.MaxValue / 2 };
                traffic.Drivers.Add(driver);
                counts[s].Admitted++;
                active[id] = (s, 0, false, false);
            }

            var before = traffic.Drivers.ToArray();
            traffic.Step(blocked && tick >= moving && tick < heavy ? obstacle : Array.Empty<Obstacle>());
            foreach (var driver in before)
            {
                var state = active[driver.Id];
                var stream = streams[state.Stream];
                var c = counts[state.Stream];
                bool receiver = driver.Lane == stream.Receiver;
                bool discharged = receiver && !driver.Displaced || stream.Receiver < 0 && driver.Decision == "Arrived";
                if (discharged && !state.Counted) c.Discharged++;
                bool stopped = driver.Speed < .5f && driver.Decision != "Arrived";
                float wait = state.Wait + (stopped ? Traffic.Dt : 0);
                c.MaxWait = Math.Max(c.MaxWait, wait);
                if (stopped && !state.Stopped) c.Stops++;
                active[driver.Id] = (state.Stream, wait, stopped, state.Counted || discharged);
                if (tick % 5 == 0)
                {
                    c.Speed += driver.Speed;
                    c.MinSpeed = Math.Min(c.MinSpeed, driver.Speed);
                    c.SpeedSamples++;
                    int until = tick < moving ? moving : tick < heavy ? heavy : end;
                    if (until - tick <= 400)
                    {
                        c.TailSpeed += driver.Speed;
                        c.TailSamples++;
                    }
                }
                if (tick % 20 == 0 && (blocked || driver.Id % 13 == 0))
                    profile.WriteLine($"{name},{Phase(tick)},{tick * Traffic.Dt:F1},{stream.Role},{driver.Id},{driver.Lane}," +
                        $"{driver.InJunction},{(driver.InJunction ? driver.ConnectorT : driver.Along):F2}," +
                        $"{driver.Speed * 3.6f:F2},{BrakeReason?.GetValue(driver)},{driver.StopReason}");
                if (driver.Decision == "Arrived" || receiver && driver.Along >=
                    Math.Min(105, graph.Lanes[stream.Receiver].Length - 5))
                {
                    traffic.Drivers.Remove(driver);
                    active.Remove(driver.Id);
                }
            }
            for (int s = 0; s < streams.Length; s++)
            {
                var c = counts[s];
                var stream = streams[s];
                var onApproach = traffic.Drivers.Where(d => d.Lane == stream.Approach && !d.InJunction).ToArray();
                var queued = onApproach.Where(d => d.Speed < 2).ToArray();
                c.Approach += onApproach.Length;
                int receiving = traffic.Drivers.Count(d => d.Lane == stream.Receiver && !d.InJunction);
                c.Receiving += receiving;
                if (onApproach.Length > 0) c.ApproachOccupied++;
                if (receiving > 0) c.ReceivingOccupied++;
                c.Samples++;
                c.EndQueue = queued.Length;
                c.MaxQueue = Math.Max(c.MaxQueue, queued.Length);
                if (queued.Length > 0)
                    c.MaxTail = Math.Max(c.MaxTail, graph.Lanes[stream.Approach].Length - queued.Min(d => d.Along));
            }
        }
    }

#if !FREEWAY_BASELINE
    private static void Isolated(RoadNetwork graph, StreamWriter profile)
    {
        foreach (var approach in graph.Lanes.Where(l => l.Freeway && l.Side < 2 || l.Class == RoadClass.Ramp))
        foreach (int receiver in graph.LegalMovements[approach.Id])
        {
            var exit = graph.Lanes[receiver];
            if (!exit.Freeway || !graph.IsFreewayPort(approach.To) ||
                !approach.Freeway && !exit.Auxiliary || approach.Freeway && approach.Side != exit.Side) continue;
            var traffic = new Traffic(graph, 197, 0);
            var driver = new Driver { Id = 1, Lane = approach.Id, Along = Math.Max(0, approach.Length - 60),
                Destination = exit.To, Route = new[] { receiver }, Headway = 1.1f, Desired = 1, Speed = approach.Speed };
            traffic.Drivers.Add(driver);
            string name = $"N{approach.To} L{approach.Id} to L{receiver}";
            int tick = 0;
            for (; tick < 700 && driver.Lane == approach.Id; tick++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                if (tick % 5 == 0)
                    profile.WriteLine($"{name},isolated,{tick * Traffic.Dt:F2},single,1,{driver.Lane},{driver.InJunction}," +
                        $"{(driver.InJunction ? driver.ConnectorT : driver.Along):F2},{driver.Speed * 3.6f:F2},{driver.BrakeReason},{driver.StopReason}");
                if (driver.Speed < approach.Speed * .88f)
                    throw new InvalidOperationException($"{name} slowed to {driver.Speed:F1}: {driver.BrakeReason} {driver.StopReason}");
            }
            if (tick == 700) throw new InvalidOperationException($"{name} stalled");
        }
    }
    private static void SingleEntrances(RoadNetwork graph, StreamWriter profile)
    {
        foreach (var entry in graph.Trips.Movements.Where(m => m.Name.EndsWith("on-ramp")))
        {
            var ramp = graph.Incoming[entry.To].Select(id => graph.Lanes[id]).Single(lane => !lane.Freeway);
            var auxiliary = graph.Lanes[graph.LegalMovements[ramp.Id].Single()];
            int receiving = graph.LegalMovements[auxiliary.Id].Single();
            var traffic = new Traffic(graph, 197, 0);
            var driver = new Driver { Id = 1, Lane = ramp.Id, Along = Math.Max(0, ramp.Length - 125),
                Destination = graph.Lanes[receiving].To, Route = new[] { auxiliary.Id, receiving },
                Headway = 1.1f, Desired = 1, Speed = ramp.Speed, ChangeTick = int.MaxValue / 2 };
            traffic.Drivers.Add(driver);
            for (int tick = 0; tick < 950 && driver.Lane != receiving; tick++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                if (tick % 5 == 0)
                    profile.WriteLine($"{entry.Name},single_entry,{tick * Traffic.Dt:F2},single,1,{driver.Lane},{driver.InJunction}," +
                        $"{(driver.InJunction ? driver.ConnectorT : driver.Along):F2},{driver.Speed * 3.6f:F2},{driver.BrakeReason},{driver.StopReason}");
                if (driver.Speed < 2) throw new InvalidOperationException($"{entry.Name} stopped.");
            }
            if (driver.Lane != receiving || driver.Speed < 21)
                throw new InvalidOperationException($"{entry.Name} entered at {driver.Speed * 3.6f:F1} km/h.");
        }
    }
#endif
}
