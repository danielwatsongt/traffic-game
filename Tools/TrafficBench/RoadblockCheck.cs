using Commute.Simulation;
using System.Numerics;

// Capability check on real, deliberately selected openings. A yielding observer
// brakes for the more open of the two lanes. It can choose the faster lane
// instantly and cannot use a shoulder, drive into traffic, or push anyone.
internal static class RoadblockCheck
{
    private static readonly Obstacle[] Empty = Array.Empty<Obstacle>();
    private const float Approach = 29;

    // Reuse the approaches from the Perimeter sighting. Only the ordinary
    // freight scheduler supplies semis in the game. Neither side needs staging.
    private static void FreightPair(RoadNetwork graph, bool mixed, bool interrupt)
    {
        var sim = new Traffic(graph, 197, 0) { InitialFill = false, OutsideCamera = _ => false };
        sim.ConfigureFleet(197);
        var left = graph.Lanes[978];
        var right = graph.Lanes[979];
        Driver Add(Lane lane, float along, bool semi)
        {
            int next = graph.LegalMovements[lane.Id].Single();
            var d = new Driver { Id = lane.Id, Lane = lane.Id, Along = along, Speed = 22, Desired = .92f,
                Headway = 2, Route = new[] { next }, Destination = graph.Lanes[next].To };
            if (semi)
            {
                var p = lane.At(along, out var heading);
                d.Kind = VehicleKind.Semi;
                d.Rig = new FreightRig(lane.From, lane == left, 1, p, heading);
            }
            sim.Drivers.Add(d);
            return d;
        }
        var a = Add(left, 500, !mixed);
        var b = Add(right, right.Project(left.At(500, out _), out _) + 3, true);
        sim.Step(Empty);
        // A 52 m lead is enough for cars at this speed but not a trailer.
        var near = new DirectorContext { Lane = left.Id, Along = a.Along - 52, Speed = 29,
            Severity = 1, Traffic = sim, Ahead = new[] { left.Id } };
        near.Corridor.FromLaneSequence(near);
        if (sim.ProposePair(near, out _) != null)
            throw new Exception("Freight pair ignored trailer braking distance");
        var director = new GodDirector(197, new CommuteSensor());
        director.Register(new RollingRoadblock());
        director.Command("Intensity", value: 100);
        if (mixed || interrupt) director.Command("Trigger", "roadblock");
        int held = 0;
        float at = 415;
        for (int i = 0; i < 400; i++)
        {
            float speed = a.Along - at > 21 ? 29 : a.Speed;
            sim.VisibilityCenter = left.At(at, out _);
            sim.Step(Empty);
            director.Step(sim, left.Id, at, speed, 600);
            if (sim.Active != 2 || !sim.Drivers.Contains(a) || !sim.Drivers.Contains(b))
                throw new Exception("Replaced existing pair");
            if (director.Active.Any(run => run.Phase == "Holding"))
            {
                held++;
                if (a.Along - at < FreightRig.Length / 2 + Traffic.CarLength / 2 ||
                    a.PairGoal != 0 || b.PairGoal != 0 || Math.Abs(a.Speed - b.Speed) > .35f)
                    throw new Exception("Unsafe freight pair spacing or pace");
                if (interrupt && held == 10) b.Displaced = true;
            }
            at += speed * Traffic.Dt;
            if (held > 0 && director.Active.Count == 0) break;
        }
        if (held != (interrupt ? 10 : 140) || director.Starts != 1 || director.Reserved != 0 ||
            director.Active.Count > 0 || a.PairSpeed != 0 || b.PairSpeed != 0)
            throw new Exception($"Freight pair mixed={mixed} interrupted={interrupt} held={held}, {director.LastReason}");
        Console.WriteLine($"Freight pair mixed={mixed} interrupted={interrupt} held={held} ticks");
    }

    public static void Run(RoadNetwork graph, int seed, int target)
    {
        if (graph.Trips == null) throw new ArgumentException("Use --sprint-2");
        if (graph.IsBreakwater)
        {
            FreightPair(graph, false, false);
            FreightPair(graph, true, false);
            FreightPair(graph, false, true);
        }
        Traffic Start()
        {
            var t = new Traffic(graph, seed, target);
            t.ConfigureFleet(seed);
            for (int i = 0; i < (target >= 5000 ? 800 : 275); i++) t.Step(Empty);
            t.InitialFill = false;
            t.OutsideCamera = _ => false;
            return t;
        }

        var preview = Start();
        var routing = new PlayerRouting(graph);
        var candidates = graph.Lanes.Where(l => l.Freeway && l.Side == 0 && !l.Auxiliary &&
            !l.Distributor && l.Length > 460 && graph.LaneChanges[l.Id].Length == 1).ToArray();
        for (int tick = 0; tick < 800; tick++)
        {
            preview.Step(Empty);
            if (tick % 20 != 0) continue;
            foreach (var lane in candidates)
            foreach (var lead in preview.OnLane(lane.Id))
            {
                if (lead.Speed < 15 || lead.Along < 100 || lane.Length - lead.Along < 290) continue;
                float station = lead.Along - 85;
                int neighbor = graph.LaneChanges[lane.Id][0];
                if (graph.Lanes[neighbor].Auxiliary || preview.OnLane(neighbor).Count == 0 ||
                    routing.Search(null, lane.Id, station, -1, -1, RoutePreference.Freeway, null) == null) continue;
                preview.VisibilityCenter = lane.At(station, out _);
                var context = new DirectorContext { Lane = lane.Id, Along = station, Speed = Approach,
                    Severity = 1, Traffic = preview, Ahead = new[] { lane.Id } };
                context.Corridor.FromLaneSequence(context);
                var proposal = preview.ProposePair(context, out _);
                preview.VisibilityCenter = null;
                if (proposal == null) continue;
                int start = preview.Tick;
                foreach (bool late in new[] { false, true })
                {
                    float off = Drive(Start(), lane, neighbor, start, station, seed, 0, late);
                    float on = Drive(Start(), lane, neighbor, start, station, seed, 100, late);
                    Console.WriteLine($"PAIR late={late} seed={seed} density={target} tick={start} road={lane.Road} " +
                        $"350m off={off:F2}s on={on:F2}s delta={on - off:F2}s");
                }
                return;
            }
        }
        throw new InvalidOperationException("No eligible natural pair in 40 seconds");
    }

    private static float Drive(Traffic sim, Lane road, int adjacent, int start, float origin, int seed, int level, bool late)
    {
        var director = new GodDirector(seed, new CommuteSensor());
        var pair = new RollingRoadblock();
        director.Register(pair);
        director.Command("Intensity", value: level);
        while (sim.Tick < start) sim.Step(Empty);
        director.Begin(start);
        float station = origin, speed = Approach;
        int active = sim.Active;
        float Available(int id)
        {
            var lane = sim.Network.Lanes[id];
            foreach (var car in sim.OnLane(id))
            {
                if (car.InJunction || car.Displaced || car.Lane != id) continue;
                float gap = car.Along * road.Length / lane.Length - station;
                if (gap < -4) continue;
                // Early braking assumes the leader could brake just as hard.
                // Late braking budgets only for closing speed at 5 m/s^2.
                float reserve = 10 * Math.Max(0, gap - 12);
                return late ? car.Speed + MathF.Sqrt(reserve) :
                    MathF.Sqrt(car.Speed * car.Speed + reserve);
            }
            return Approach;
        }

        int finish = 0;
        while (director.Tick < 900 && (finish == 0 || director.Active.Count != 0))
        {
            sim.VisibilityCenter = road.At(station, out _);
            sim.Step(Empty);
            director.Step(sim, road.Id, station, speed, 900);
            float limit = Math.Min(Approach, Math.Max(Available(road.Id), Available(adjacent)));
            speed += Math.Clamp(limit - speed, -5 * Traffic.Dt, 3 * Traffic.Dt);
            station += speed * Traffic.Dt;
            if (finish == 0 && station >= origin + 350) finish = director.Tick;
            if (station >= road.Length) break;
        }
        if (finish == 0 || level == 0 && pair.Reservations > 0)
            throw new InvalidOperationException("Incomplete observer or invalid control");
        Console.WriteLine($"level={level} active={active} reserved={pair.Reservations} " +
            $"starts={pair.Starts} exposure={pair.EncounterSeconds:F2}s");
        return finish * Traffic.Dt;
    }

    // Separate from the full commute replays. Find a reachable stretch
    // with an entry gap, without requiring the next 800 m to be empty.
    public static void Patrol(RoadNetwork graph, int seed, int target)
    {
        if (graph.Trips == null) throw new ArgumentException("Use --sprint-2");
        var routing = new PlayerRouting(graph);
        var roads = graph.Lanes.Where(l => l.Freeway && !l.Auxiliary && !l.Distributor &&
            l.Side == 0 && l.Length > 960 && graph.LaneChanges[l.Id].Length == 1 &&
            routing.Search(null, l.Id, 150, -1, -1, RoutePreference.Freeway, null) != null)
            .OrderByDescending(l => l.Length).ToArray();
        var t = new Traffic(graph, seed, target);
        t.ConfigureFleet(seed);
        t.Fleet.PoliceChance = 0;
        t.Fleet.Police = false;
        for (int i = 0; i < (target >= 5000 ? 800 : 275); i++) t.Step(Empty);
        t.InitialFill = false;
        if (t.Drivers.Any(p => p.Kind == VehicleKind.Police))
            throw new InvalidOperationException("Unexpected patrol before dispatch");
        t.Fleet.Police = true;
        var sections = from lane in roads
            from start in Enumerable.Range(0, (int)((lane.Length - 900) / 50)).Select(i => i * 50)
            let inside = t.OnLane(lane.Id).Where(a => a.Along >= start && a.Along < start + 800).ToArray()
            let outside = t.OnLane(graph.LaneChanges[lane.Id][0])
                .Where(a => a.Along >= start && a.Along < start + 800).ToArray()
            where !inside.Any(a => a.Along < start + 250) && !outside.Any(a => a.Along < start + 240)
            orderby inside.Length + outside.Length, start
            select (lane, start, count: inside.Length + outside.Length);
        var pick = sections.FirstOrDefault();
        var road = pick.lane;
        if (road == null)
        {
            Console.WriteLine($"NO ENTRY density={target} seed={seed}");
            return;
        }

        var d = new GodDirector(seed, new CommuteSensor());
        d.Register(new TrafficBreakPower());
        d.Command("Intensity", value: 100);
        float station = 110 + pick.start, speed = Approach, peak = 0;
        int active = t.Active;
        Driver officer = null;
        for (int tick = 1; tick < 900 && station < road.Length; tick++)
        {
            var eye = road.At(station, out var tangent);
            t.VisibilityCenter = eye;
            t.OutsideCamera = p => Vector3.Dot(p - eye, tangent) < -30;
            t.Step(new[] { new Obstacle(road.Id, station - 2, station + 2, speed, station, true) });
            d.Step(t, road.Id, station, speed, 600);
            if (t.Active > target) throw new InvalidOperationException("Patrol exceeded population cap");
            officer ??= t.Drivers.FirstOrDefault(p => p.Kind == VehicleKind.Police &&
                graph.Lanes[p.Lane].Road == road.Road);
            if (officer != null)
            {
                peak = Math.Max(peak, officer.Speed);
                if (t.Breaks > 0 && officer.Along - station < 10 + (speed * speed - officer.Speed * officer.Speed) / 8)
                    speed = Math.Max(0, speed - 5 * Traffic.Dt);
            }
            station += speed * Traffic.Dt;
            if (t.Breaks > 0 && d.Active.Count == 0) break;
        }
        bool rear = d.Events.Any(e => e.Kind == "Overtaking");
        Console.WriteLine($"PATROL density={target} active={active} seed={seed} road={road.Road} " +
            $"start={pick.start} nearby={pick.count} rear={rear} started={d.Starts} " +
            $"peakKph={peak * 3.6f:F1} exposure={d.Powers[0].EncounterSeconds:F2}s");
        if (!rear || d.Starts == 0 || d.Active.Count != 0 || d.Reserved != 0 || peak * 3.6f > 150.01f)
            throw new InvalidOperationException(d.Export());
    }
}
