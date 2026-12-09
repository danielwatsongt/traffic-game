using System.Numerics;
using Commute.Simulation;

internal static class IntersectionReview
{
    private readonly record struct Stream(int Entry, int Exit);

    public static int Run(RoadNetwork graph)
    {
        int failures = 0;
        void Check(bool passed, string metric)
        {
            if (passed) return;
            Console.WriteLine($"FAIL {metric}");
            failures++;
        }

        Stream[] Straight(int node) => graph.Incoming[node]
            .Where(id => graph.Lanes[id].Length > 65 && !graph.Lanes[id].LeftPocket)
            .SelectMany(id => graph.LegalMovements[id].Where(exit =>
                graph.Lanes[id].Side == graph.Lanes[exit].Side && !graph.Lanes[exit].LeftPocket &&
                graph.Lanes[exit].Length > 45 && Heading(graph.Lanes[id], graph.Lanes[exit]) > .95f)
                .Select(exit => new Stream(id, exit)))
            .ToArray();

        bool Conflict(Stream a, Stream b) => graph.MovementsConflict(a.Entry, a.Exit, b.Entry, b.Exit);
        var traffic = new Traffic(graph, 197, 0);
        var arterial = Enumerable.Range(0, graph.Nodes.Length)
            .Where(node => graph.Controls[node] == Control.Signal)
            .SelectMany(node => Straight(node).Where(s => traffic.Green(graph.Lanes[s.Entry]))
                .GroupBy(s => graph.Lanes[s.Entry].From)
                .Where(group => group.Count() >= 3)
                .Select(group => (node, streams: group.Take(3).ToArray())))
            .Where(site => site.streams.All(a => site.streams.All(b => a == b || !Conflict(a, b))))
            .OrderByDescending(site => graph.Movement(site.streams[0].Entry, site.streams[0].Exit).Length)
            .First();
        var one = arterial.streams[0];
        var opposite = Straight(arterial.node).First(s =>
            traffic.Green(graph.Lanes[s.Entry]) && !Conflict(one, s) &&
            Vector3.Dot(Direction(graph.Lanes[one.Entry]), Direction(graph.Lanes[s.Entry])) < -.9f);
        var turns = graph.Incoming[arterial.node].Where(id => traffic.Green(graph.Lanes[id]))
            .SelectMany(id => graph.LegalMovements[id].Where(exit =>
                graph.Lanes[exit].To != graph.Lanes[id].From &&
                Math.Abs(Heading(graph.Lanes[id], graph.Lanes[exit])) < .65f)
                .Select(exit => new Stream(id, exit))).ToArray();
        var compatible = turns.SelectMany(a => turns.Where(b => !Conflict(a, b)).Select(b => new[] { a, b })).First();
        var conflicting = turns.SelectMany(a => turns.Where(b => a.Entry != b.Entry && a.Exit != b.Exit && Conflict(a, b))
            .Select(b => new[] { a, b })).FirstOrDefault() ??
            new[] { turns.First(s => s.Entry != one.Entry && Conflict(s, one)), one };
        var stop = Enumerable.Range(0, graph.Nodes.Length)
            .Where(node => graph.Controls[node] == Control.Stop)
            .Select(node => Straight(node).GroupBy(s => graph.Lanes[s.Entry].From).Select(g => g.First()).ToArray())
            .Where(group => group.Length == 4)
            .OrderBy(group => group.Max(s => graph.Movement(s.Entry, s.Exit).Length))
            .First();
        Console.WriteLine($"Arterial node {arterial.node}, connector length {graph.Movement(one.Entry, one.Exit).Length:F1} m");

        RunQueue("single lane", new[] { one }, 20, true);
        RunQueue("three lanes", arterial.streams, 20, true);
        RunQueue("opposing through", new[] { one, opposite }, 20, true);
        RunQueue("compatible turns", compatible, 20, false);
        RunQueue("conflicting turns", conflicting, 20, false, conflict: true);
        RunQueue("four-way stop", stop, 100, false, allWayStop: true);
        RunQueue("blocked exit", new[] { one }, 20, false, reopen: 8);
        var ramp = graph.Trips?.DiamondSignals.Keys
            .SelectMany(node => graph.Incoming[node].Where(id => graph.Lanes[id].Class == RoadClass.Ramp &&
                graph.Lanes[id].Length > 65)
                .SelectMany(id => graph.LegalMovements[id].Where(exit => graph.Lanes[exit].Class == RoadClass.Arterial)
                    .Select(exit => new Stream(id, exit))))
            .FirstOrDefault();
        if (ramp is Stream rampMovement)
            RunQueue("diamond off-ramp", new[] { rampMovement }, 18, false);

        traffic = new Traffic(graph, 197, 0);
        StartGreen(one, 5);
        var free = Add(one, graph.Lanes[one.Entry].Length - 55, graph.Lanes[one.Entry].Speed, 1);
        float initial = free.Speed, minimum = initial;
        for (int i = 0; i < 220 && free.Lane == one.Entry; i++)
        {
            traffic.Step(Array.Empty<Obstacle>());
            minimum = Math.Min(minimum, free.Speed);
        }
        Console.WriteLine($"clear green: {initial:F2} m/s approach, {minimum:F2} m/s minimum, exited {free.Lane != one.Entry}");
        Check(free.Lane != one.Entry && minimum >= initial * .90f, "clear green speed");
        return failures == 0 ? 0 : 1;

        void StartGreen(Stream stream, float offset = 0)
        {
            var lane = graph.Lanes[stream.Entry];
            while (traffic.Green(lane)) traffic.Step(Array.Empty<Obstacle>());
            while (!traffic.Green(lane)) traffic.Step(Array.Empty<Obstacle>());
            for (int i = 0; i < offset / Traffic.Dt; i++) traffic.Step(Array.Empty<Obstacle>());
        }

        Driver Add(Stream stream, float station, float speed, int id)
        {
            var car = new Driver
            {
                Id = id, Lane = stream.Entry, Along = station, Speed = speed, Next = stream.Exit,
                Route = new[] { stream.Exit }, Destination = graph.Lanes[stream.Exit].To,
                Desired = 1, Headway = 1.3f, ChangeTick = 1_000_000
            };
            traffic.Drivers.Add(car);
            return car;
        }

        void RunQueue(string name, Stream[] streams, float duration, bool saturatedGreen,
            bool conflict = false, bool allWayStop = false, float reopen = 0)
        {
            traffic = new Traffic(graph, 197, 0);
            if (!allWayStop) StartGreen(streams[0]);
            var entries = streams.Select(_ => new List<float>()).ToArray();
            var exits = streams.Select(_ => new List<float>()).ToArray();
            var owners = new Dictionary<Driver, int>();
            var entered = new HashSet<Driver>();
            var exited = new HashSet<Driver>();
            float idle = 0, idleRun = 0, longestIdle = 0, minConnectorGap = float.PositiveInfinity;
            int peakSame = 0, peakStreams = 0, conflictTicks = 0, blockedEntries = 0, id = 0;
            var obstruction = new[] { new Obstacle(streams[0].Exit, 2, 10, 0) };
            float Hold(Lane lane) => lane.Length - Traffic.RegionalStopSetback;
            for (int i = 0; i < streams.Length; i++)
            {
                var lane = graph.Lanes[streams[i].Entry];
                for (float station = Hold(lane); station > Math.Max(0, Hold(lane) - 96); station -= 6.05f)
                    owners.Add(Add(streams[i], station, 0, ++id), i);
            }

            for (int tick = 1; tick <= duration / Traffic.Dt; tick++)
            {
                float second = tick * Traffic.Dt;
                bool blocked = second <= reopen;
                traffic.Step(blocked ? obstruction : Array.Empty<Obstacle>());
                var crossing = new int[streams.Length];
                var connectorStations = streams.Select(_ => new List<float>()).ToArray();
                bool queued = false;
                foreach (var car in traffic.Drivers.ToArray())
                {
                    int lane = owners[car];
                    if (car.InJunction)
                    {
                        crossing[lane]++;
                        connectorStations[lane].Add(car.ConnectorT);
                        if (entered.Add(car))
                        {
                            entries[lane].Add(second);
                            if (blocked) blockedEntries++;
                        }
                    }
                    else if (car.Lane != streams[lane].Entry)
                    {
                        if (exited.Add(car)) exits[lane].Add(second);
                        // Keep the downstream link free-flowing without removing the leader at the mouth.
                        if (car.Along > 35)
                        {
                            traffic.Drivers.Remove(car);
                            owners.Remove(car);
                            entered.Remove(car);
                            exited.Remove(car);
                        }
                    }
                    else if (Hold(graph.Lanes[car.Lane]) - car.Along < 1 && car.Speed < .25f)
                        queued = true;
                }
                for (int i = 0; i < streams.Length; i++)
                {
                    var stream = streams[i];
                    float source = Math.Max(0, Hold(graph.Lanes[stream.Entry]) - 95);
                    if (allWayStop && !traffic.Drivers.Any(car => car.Lane == stream.Entry && car.Along < source + 6.1f))
                        owners.Add(Add(stream, source, 0, ++id), i);
                    var stations = connectorStations[i];
                    stations.Sort();
                    for (int j = 1; j < stations.Count; j++)
                        minConnectorGap = Math.Min(minConnectorGap, stations[j] - stations[j - 1]);
                }
                int active = crossing.Count(count => count != 0);
                peakSame = Math.Max(peakSame, crossing.Max());
                peakStreams = Math.Max(peakStreams, active);
                if (conflict && active > 1) conflictTicks++;
                idleRun = queued && active == 0 && !blocked ? idleRun + Traffic.Dt : 0;
                if (idleRun > 0) idle += Traffic.Dt;
                longestIdle = Math.Max(longestIdle, idleRun);
            }

            Console.WriteLine($"{name}: peak same connector {peakSame}, simultaneous streams {peakStreams}, " +
                $"queued idle {idle:F2} s total / {longestIdle:F2} s longest, minimum same-path center gap {minConnectorGap:F2} m");
            for (int i = 0; i < streams.Length; i++)
            {
                var times = entries[i];
                var headways = times.Zip(times.Skip(1), (a, b) => b - a).ToArray();
                float startup = times.Count == 0 ? float.PositiveInfinity : times[0] - reopen;
                Console.WriteLine($"  {streams[i].Entry}->{streams[i].Exit}: {times.Count} entered, " +
                    $"{exits[i].Count} exited, startup {startup:F2} s, mean headway " +
                    $"{(headways.Length == 0 ? 0 : headways.Average()):F2} s, longest headway " +
                    $"{(headways.Length == 0 ? 0 : headways.Max()):F2} s");
                Check(times.Count > 0, $"{name} stream {i} service");
                if (saturatedGreen)
                    Check(times.Count >= 8 && startup < 3 && headways.Length > 0 && headways.Average() < 2.5f,
                        $"{name} stream {i} throughput");
                if (allWayStop)
                    Check(times.Count >= 6 && startup < 15 && headways.DefaultIfEmpty(100).Max() < 20,
                        $"{name} stream {i} fairness");
            }
            if (saturatedGreen) Check(peakSame >= 2, $"{name} same-connector platoon");
            if (!conflict && streams.Length > 1) Check(peakStreams >= 2, $"{name} concurrency");
            Check(conflictTicks == 0, $"{name} conflicting occupancy");
            Check(minConnectorGap >= Traffic.CarLength, $"{name} connector spacing");
            if (allWayStop) Check(longestIdle < 5, "four-way stop idle");
            if (reopen > 0)
                Check(blockedEntries == 0 && entries[0].Count > 0 && entries[0][0] - reopen < 3, "downstream recovery");
        }
    }

    private static Vector3 Direction(Lane entry)
    {
        entry.At(entry.Length, out var direction);
        return direction;
    }

    private static float Heading(Lane entry, Lane exit)
    {
        exit.At(0, out var direction);
        return Vector3.Dot(Direction(entry), direction);
    }
}
