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
            var direction = narrows.Skip(i).Take(5).ToArray();
            DrainNarrows(graph,direction,1);
            DrainNarrows(graph,direction,12);
            DrainNarrows(graph,direction,34);
        }
        Check(city.Streets.Count(s=>s.Name?.StartsWith("C clover loop",StringComparison.Ordinal)==true)==4,"Cloverleaf");
        Check(city.Streets.Count(s=>s.Name?.StartsWith("S flyover",StringComparison.Ordinal)==true)==4,"Stack");
        // Meadowbrook adds its own lane to westbound Perimeter. The two
        // through lanes stay paired until the outside pair zippers together.
        var meadow = graph.Lanes.Single(l => l.Name == "Meadowbrook on");
        var circle = graph.Lanes.Where(l => l.Name == "Ranch Circle").ToArray();
        var feeds = graph.FeederLanes[meadow.Id].Select(id => graph.Lanes[id]).ToArray();
        Check(circle.Length == 4 && circle.All(l => l.Class == RoadClass.Circulating &&
            graph.Controls[l.To] == Control.Roundabout && graph.LegalMovements[l.Id].Any(n => graph.Lanes[n].Name == l.Name)) &&
            feeds.Length == 2 && feeds.Any(l => l.Name == "Ranch slip") &&
            feeds.Any(l => l.From == graph.Trips.Places["meadowbrook/ramp"] &&
                graph.Controls[l.From] == Control.Roundabout) && graph.Controls[meadow.From] == Control.Merge,
            "Ranch circle or slip access");
        var added = graph.Lanes[graph.LegalMovements[meadow.Id].Single()];
        var pair = graph.Incoming[added.From].Select(i => graph.Lanes[i]).Where(l => l.Freeway).ToArray();
        var receiver = graph.LegalMovements[added.Id].Single();
        Check(added.Name == "Perimeter" && added.Side == 2 && added.Length is > 120 and < 300 &&
            graph.FeederLanes[added.Id].SequenceEqual(new[] { meadow.Id }) && pair.Length == 2 &&
            pair.All(l => graph.Lanes[graph.LegalMovements[l.Id].Single()].Side == l.Side) &&
            graph.Outgoing[added.To].Length == 2 && graph.Lanes[receiver].Side == 1 &&
            graph.FeederLanes[receiver].Length == 2, "Meadowbrook added lane or taper");
        var homes = graph.Trips.Places.Where(p => p.Key.StartsWith("home/meadowbrook/")).Select(p => p.Value);
        Check(homes.Any(home => graph.Route(home, graph.Work, l => l.Length / l.Speed).Contains(meadow.Id) &&
            graph.Route(graph.Work, home, l => l.Length / l.Speed).Length > 0), "Meadowbrook commute");
        var slip = graph.Lanes.Single(l => l.Name == "Juniper south slip");
        var ramp = graph.Lanes[graph.LegalMovements[slip.Id].Single()];
        Check(graph.Controls[slip.To] == Control.Merge && graph.FeederLanes[ramp.Id].Length == 2 &&
            graph.FeederLanes[ramp.Id].Any(id => graph.Lanes[id].Name == "Exit 1 Perimeter on") &&
            graph.LegalMovements[ramp.Id].All(id => graph.Lanes[id].Name == "Perimeter"),
            "Juniper slip must join the existing Perimeter ramp");
        var approaches = graph.Lanes.Where(l => l.Name is "School" or "Juniper Gate" &&
            graph.Controls[l.To] == Control.Signal).ToArray();
        Check(approaches.Length == 2 && approaches[0].To != approaches[1].To &&
            approaches.All(l=>graph.LegalMovements[l.Id].Any(i=>graph.Lanes[i].Name=="Juniper Parkway" &&
                graph.SignalLeftTurn(l,graph.Lanes[i]))), "Juniper should have independent signalized lefts");

        // Broad-phase crossing screen for unrelated road decks. The junction
        // inspector and Windows tyre sweeps remain independent acceptance tests.
        var cells = new Dictionary<(int,int), List<(City.Street road, Vector3 point)>>();
        int samples = 0;
        // Inspect all surface roads first, including those authored after ramps.
        foreach (var road in city.Streets.OrderBy(s => s.Freeway || s.Class == RoadClass.Ramp))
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

    // Release increasing demand through all five incoming lanes. Every
    // vehicle must discharge legally even if it cannot make its intended fork.
    private static void DrainNarrows(RoadNetwork graph,City.Street[] links,int rows)
    {
        var sim = new Traffic(graph,197,0);
        int start = links[0].From, end = links[^1].To;
        var branches = graph.Outgoing[end].Select(i=>graph.Lanes[i]).Where(l=>l.Side==0).ToArray();
        var common = links.Select(link=>graph.Outgoing[link.From].First()).ToArray();
        var intended = new Dictionary<int,int>();
        int id = 0, missed = 0, maxQueue = 0;
        int firstQueue = -1, lastQueue = -1, peakAt = -1;
        var discharges = new int[branches.Length];
        foreach (int laneId in graph.Incoming[start])
        {
            var lane = graph.Lanes[laneId];
            int first = graph.LegalMovements[laneId].Single();
            for (int i=0; i<rows; i++)
            {
                float at = lane.Length-24-i*14-(rows==1 ? id*45 : 0);
                if (at<15) throw new InvalidOperationException("Narrows queue storage");
                var branch = branches[id%branches.Length];
                intended.Add(++id,branch.Road);
                var vehicle = new Driver{Id=id,Lane=laneId,Speed=10,Desired=1,Along=at,
                    Headway=1.35f,Courtesy=.5f,Next=first,Route=common.Append(branch.Id).ToArray(),
                    Destination=branch.To};
                sim.Drivers.Add(vehicle);
            }
        }
        var passed = new HashSet<int>();
        for(int t=0;t<12000 && passed.Count<id;t++)
        {
            sim.Step(Array.Empty<Obstacle>());
            int slow=0;
            foreach(var vehicle in sim.Drivers)
            {
                if(passed.Contains(vehicle.Id))continue;
                if(vehicle.InJunction && !graph.AllowsMovement(vehicle.Lane,vehicle.Next))
                    throw new InvalidOperationException("Invalid Narrows connector");
                var lane=graph.Lanes[vehicle.Lane];
                if(lane.Name == "Narrows" && vehicle.Speed<5)slow++;
                if(lane.From!=end)continue;
                passed.Add(vehicle.Id);
                if(lane.Road!=intended[vehicle.Id])missed++;
                discharges[Array.FindIndex(branches,l=>l.Road==lane.Road)]++;
            }
            if(slow>maxQueue) { maxQueue=slow; peakAt=sim.Tick; }
            if(slow>=5)
            {
                if(firstQueue<0)firstQueue=sim.Tick;
                lastQueue=sim.Tick;
            }
        }
        Console.WriteLine($"Narrows {start} to {end}: {passed.Count}/{id} reached forks ({string.Join('/',discharges)}), " +
            $"missed choices {missed}, peak below 5 m/s {maxQueue}" +
            (firstQueue < 0 ? "" : $" at {peakAt*Traffic.Dt:F1}s, queue window {firstQueue*Traffic.Dt:F1}-{lastQueue*Traffic.Dt:F1}s") +
            $", last exit {sim.Tick*Traffic.Dt:F1}s");
        // Count only the shared link. Five or more vehicles under 18 km/h
        // must appear after entry and clear again before the last vehicle exits.
        if(rows==34 && (firstQueue<=0 || maxQueue<10 || lastQueue>=sim.Tick-20))
            throw new InvalidOperationException("Expected congestion and recovery on the heavy pulse");
        if(passed.Count!=id || discharges.Any(n=>n==0))throw new InvalidOperationException("Narrows failed to clear");
    }
}
