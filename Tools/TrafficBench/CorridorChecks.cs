using Commute.Simulation;

internal static class CorridorChecks
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    // Use actual generated roads for eligibility, travel windows and constraint reporting.
    // The scripted observer below reacts to the leader. It never steers a physical car.
    private sealed class Site : IDirectorSensor
    {
        public bool Observe(DirectorContext c)
        {
            c.Ahead = new[] { c.Lane };
            return c.Tick == 1;
        }
    }

    public static int Run(City city, RoadNetwork graph)
    {
        var samples = graph.Lanes.Select(l => (lane: l, site: graph.Constraints(l.Id, l.Length * .5f))).ToList();
        foreach (var group in samples.GroupBy(x => x.site.Treatment))
        {
            var (lane, site) = group.OrderByDescending(x => x.site.Constraint).First();
            Console.WriteLine($"{site.Treatment} road {lane.Road} lane {lane.Id} {site.District} " +
                $"shoulder={site.Shoulder:F1} lanes={site.Lanes} exits={site.Exits} barrier={site.Guarded} " +
                $"storage={site.Storage} constraint={site.Constraint:F2}");
        }
        var open = samples.Where(x => x.site.District == City.District.Rural &&
            x.site.Treatment == StreetTreatment.None && !x.site.Guarded).MinBy(x => x.site.Constraint);
        var narrow = samples.First(x => x.site.Treatment == StreetTreatment.Narrows);
        Check(narrow.site.Constraint > open.site.Constraint, "Open road outranked Narrows");
        var pasture = samples.First(x => x.site.Treatment == StreetTreatment.FarmFence);
        var farm = city.Streets[pasture.lane.Road];
        float gap = pasture.lane.Project(farm.Pavement[CrossingLayout.PastureGate(farm)], out _);
        Check(!graph.Constraints(pasture.lane.Id, gap).Guarded, "Gate shown as a barrier");

        foreach (int road in new[] { 182, 186 })
        {
            var lane = graph.Lanes.Where(l => l.Road == road && !l.Auxiliary &&
                l.Length > 240 && graph.LaneChanges[l.Id].Any(i => !graph.Lanes[i].Auxiliary))
                .OrderByDescending(l => l.Length).First();
            foreach (var power in new[] { "restriction", "stall" })
            {
                var control = Trial(lane, power, false, false);
                var directed = Trial(lane, power, true, false);
                var escaped = Trial(lane, power, true, true);
                Check(control.time < directed.time && escaped.time < directed.time,
                    $"Road {road}: no distinction between exposure and bypass");
                Console.WriteLine($"{road} {power} control={control.time:F1}s hold={directed.time:F1}s " +
                    $"legal bypass={escaped.time:F1}s peak queue={directed.queue} exposure={directed.seen:F1}s");
            }
        }
        Console.WriteLine("PASS physical targeting, missed arrivals, bounded hold, legal escape and recovery");
        return 0;

        (float time, int queue, float seen) Trial(Lane lane, string id, bool enabled, bool bypass)
        {
            var traffic = new Traffic(graph, 197, 0);
            var director = new GodDirector(197, new Site());
            IncidentPowers.Register(director);
            director.Begin(0);
            director.Command("Intensity", value: 100);
            director.Command("ClearSolo", id);
            if (!enabled) director.Command("Enable", value: 0);
            int exit = graph.LegalMovements[lane.Id].First();
            var leader = new Driver { Id = 1, Lane = lane.Id, Along = 114, Speed = 9,
                Headway = 1.4f, Desired = 1, Route = new[] { exit }, Destination = graph.Lanes[exit].To };
            traffic.Drivers.Add(leader);
            int observer = lane.Id, queue = 0;
            float speed = 14, station = 0, time = 0;
            float finish = Math.Min(205, lane.Length - 30);
            float prior = 0;
            for (int tick = 1; tick <= 1000; ++tick)
            {
                traffic.Step(Array.Empty<Obstacle>());
                director.Step(traffic, observer, station, speed, 900);
                if (tick == 1 && enabled)
                {
                    Check(director.Starts == 1, director.Export());
                    Check(director.Context.Corridor.TryArrival(lane.Id, 140, out var arrival) &&
                        arrival.Fast <= arrival.Likely && arrival.Likely <= arrival.Late, "Unordered arrival");
                    prior = arrival.Likely;
                }
                if (tick == 50 && enabled)
                    Check(director.Context.Corridor.TryArrival(lane.Id, 140, out var now) &&
                        now.Likely < prior, "Stale station");
                if (bypass && tick == 122)
                    observer = graph.LaneChanges[lane.Id].First(i => !graph.Lanes[i].Auxiliary);
                float target = 14;
                if (observer == lane.Id && !leader.InJunction && leader.Lane == observer)
                    target = Math.Min(target, MathF.Sqrt(Math.Max(0, leader.Along - station - 7) * 5));
                speed += Math.Clamp(target - speed, -4 * Traffic.Dt, 3 * Traffic.Dt);
                station += speed * Traffic.Dt;
                if (time == 0 && station >= finish) time = tick * Traffic.Dt;
                queue = Math.Max(queue, traffic.OnLane(lane.Id).Count(c => c.Speed < 1));
            }
            var p = director.Powers.Single(x => x.Id == id);
            Check(time > 0 && director.Active.Count == 0 && director.Reserved == 0, "Did not drain");
            Check(!enabled || p.Encounters == 1 && p.Holds == 1, director.Export());
            return (time, queue, p.EncounterSeconds);
        }
    }
}
