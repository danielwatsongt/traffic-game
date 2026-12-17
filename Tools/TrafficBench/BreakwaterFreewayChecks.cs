using System.Numerics;
using Commute.Simulation;

internal static class BreakwaterFreewayChecks
{
    public static void Run(City city, RoadNetwork graph)
    {
        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        Check(graph.IsBreakwater, "Use --breakwater --breakwater-freeways");
        graph.Workplace ??= Workplace.Find(city,graph);
        var express = graph.Lanes.Single(l => l.Name?.StartsWith("Spine Express", StringComparison.Ordinal) == true);
        var access = graph.Lanes[graph.FeederLanes[express.Id].Single()];
        int exit = graph.LegalMovements[express.Id].Single();
        Check(access.Side == 0 && graph.Lanes[exit].Side == 0, "Median lane assignment");
        Check(graph.LaneChanges[express.Id].Length == 0 && express.Length >= 4200, "Express bypass continuity");
        ExpressChecks.Run(graph,access,express,exit);
        var street = city.Streets[express.Road];
        for (int i = 0; i < street.Pavement.Length - 1; i++)
            Check(city.SideBarrier(street,i), $"Express barrier sample {i}");
        var routing = new PlayerRouting(graph);
        foreach (var lane in new[]{ access, express })
        {
            var route = routing.Search(null,lane.Id,lane == express ? lane.Length * .5f : 0,-1,-1,RoutePreference.Freeway,null);
            Check(route != null && route.Legs.Any(l => l.EntryLane == express.Id), "Express GPS approach");
            Check(route.Legs.Any(l => graph.Lanes[l.EntryLane].Name?.StartsWith("Exit 9 ",StringComparison.Ordinal)==true),
                "No legal GPS recovery via Crown");
            Check(routing.ForwardOnly(route), "Unexpected U-turn");
        }

        var traffic = new Traffic(graph,197,0);
        int source = graph.Trips.Gateways.Single(g => graph.Nodes[g.Inbound].Z < -5000).Inbound;
        int destination = graph.Trips.Places["job/fin"];
        bool ChoosesExpress(float hold) => graph.Route(source,destination,
            l => traffic.Cost(l) + (l.Id == express.Id ? hold : 0), includePlayerReturns:false).Contains(express.Id);
        Check(ChoosesExpress(0) && !ChoosesExpress(300), "Destination and cost responsive express routing");
        foreach (var lane in graph.Lanes)
        {
            if (graph.IsFreewayPort(lane.From)) Check(graph.FeederLanes[lane.Id].Length > 0, $"Missing feeder {lane.Id}");
            if (graph.IsFreewayPort(lane.To)) Check(graph.LegalMovements[lane.Id].Length > 0, $"Trapped lane {lane.Id}");
        }

        var narrows = city.Streets.Where(s => s.Name == "Narrows").ToArray();
        Check(narrows.Length == 10, "Two independent Narrows carriageways");
        for (int i = 0; i < 10; i += 5)
        {
            Check(narrows.Skip(i).Take(5).Select(s => s.Lanes).SequenceEqual(new[]{5,4,3,4,5}), "Taper order");
            Check(graph.Incoming[narrows[i].From].Length == 5 && graph.Outgoing[narrows[i+4].To].Length == 5,
                "Two complete mainlines required");
        }
        Check(city.Streets.Count(s=>s.Name?.StartsWith("C clover loop",StringComparison.Ordinal)==true)==4,"Cloverleaf");
        Check(city.Streets.Count(s=>s.Name?.StartsWith("S flyover",StringComparison.Ordinal)==true)==4,"Stack");

        // Broad-phase crossing screen for unrelated road decks. The junction
        // inspector and Windows tyre sweeps remain independent acceptance tests.
        var cells = new Dictionary<(int,int), List<(City.Street road, Vector3 point)>>();
        int samples = 0;
        foreach (var road in city.Streets)
        {
            foreach (var point in road.Pavement)
            {
                int x=(int)MathF.Floor(point.X/25), z=(int)MathF.Floor(point.Z/25);
                if (road.Freeway || road.Class == RoadClass.Ramp)
                {
                    samples++;
                    for(int i=x-1;i<=x+1;i++)
                    for(int j=z-1;j<=z+1;j++)
                    {
                        if (!cells.TryGetValue((i,j),out var occupants)) continue;
                        foreach (var (other,p) in occupants)
                        {
                            if (other.From == road.From || other.From == road.To || other.To == road.From || other.To == road.To)
                                continue;
                            float width=road.HalfPavement+other.HalfPavement;
                            if (Math.Abs(point.Y-p.Y) < 7.5f && (point.X-p.X)*(point.X-p.X)+(point.Z-p.Z)*(point.Z-p.Z)<width*width)
                                throw new InvalidOperationException($"Crossing clearance {road.Name} {point} vs {other.Name} {p}");
                        }
                    }
                }
                if (!cells.TryGetValue((x,z),out var entries)) cells[(x,z)] = entries=new();
                entries.Add((road,point));
            }
        }
        Console.WriteLine($"Breakwater freeway checks passed. Express {express.Length:F0} m, median entry/exit, Crown recovery, cost diversion, Narrows, stack, loops, {samples} clearance samples.");
    }
}
