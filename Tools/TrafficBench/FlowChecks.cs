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
        Queue(graph, 5);
        Queue(graph, 20);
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
        if (enter.Count != count || launch[5] > 100 || launch[5] <= launch[1]) throw new Exception("Queue failed to discharge");
    }
}
