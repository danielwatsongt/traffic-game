using System.Numerics;
using Commute.Simulation;

internal static class BreakwaterWorldChecks
{
    private static void CheckKevin(RoadNetwork graph)
    {
        foreach (var (seed, forced, parked) in new[] { (197,false,false), (197,true,true), (193,false,true) })
        {
            var traffic = new Traffic(graph, seed, 5000);
            traffic.ConfigureFleet(seed);
            traffic.ScheduleParking(seed);
            if (traffic.AssignKevin(forced) != parked || traffic.Fleet.KevinParked != parked)
                throw new InvalidOperationException("Unexpected Kevin reservation.");
            for (int i=0; i<280; i++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                if (traffic.Drivers.Count(d => d.Character == Roster.Kevin) > (parked ? 0 : 1))
                    throw new InvalidOperationException("Duplicate Kevin.");
            }
            if (parked) continue;
            var kevin = traffic.Character("kevin") ?? throw new InvalidOperationException("Missing Kevin trip.");
            traffic.Pose(kevin, out var point, out _);
            float distance = Vector3.Distance(point,graph.Nodes[graph.Home]);
            if (distance > 500 || traffic.TryParkKevin()) throw new InvalidOperationException("Kevin lost local trip.");
            Console.WriteLine($"Kevin seed {seed} on {graph.Lanes[kevin.Lane].Name}, {distance:F0} m from home.");
        }
    }

    private static void CheckWestDeer(RoadNetwork graph)
    {
        var sim = new Traffic(graph, 197, 0);
        var pack = sim.Walkers.Single(w => w.Deer && graph.Lanes[w.Site.Lanes[0]].Name == "West" &&
            Vector3.Distance(w.Site.Center, new Vector3(-703.278f,49.788f,513.519f)) < 30);
        for (int direction=0; direction<2; direction++)
        {
            pack.Next = sim.Tick + 1;
            sim.Step(Array.Empty<Obstacle>());
            if (!pack.Walking || pack.Count is < 9 or > 11 || pack.Speed < 10 ||
                pack.Side != (direction == 0 ? 1 : -1))
                throw new InvalidOperationException("West deer crossing did not start as a fast pack.");
            var spread = Enumerable.Range(0,pack.Count).Select(pack.AlongRoad).ToArray();
            if (spread.Max()-spread.Min() < 3 || pack.Duration > 100)
                throw new InvalidOperationException("Deer pack failed width or duration check.");
            int peak = 0;
            for (int i=0; i<110; i++)
            {
                int onRoad = Enumerable.Range(0,pack.Count).Count(j =>
                    Math.Abs(pack.Offset(j,sim.Tick)) <= pack.Site.HalfWidth);
                peak = Math.Max(peak, onRoad);
                if (onRoad > 0 && !pack.Holding(sim.Tick)) throw new InvalidOperationException("Released into pack.");
                sim.Step(Array.Empty<Obstacle>());
            }
            if (peak < 5 || pack.Walking) throw new InvalidOperationException("Deer did not cross together and clear.");
        }
        Console.WriteLine($"West deer crossing passed both ways with {pack.Count} deer.");
    }

    private static void CheckDrawbridge(RoadNetwork graph)
    {
        var span = graph.Drawbridge;
        if (span.Approaches.Length != 4 || span.Forward.Y != 0)
            throw new InvalidOperationException("Expected four level drawbridge lanes.");
        var sim = new Traffic(graph, 197, 0) { NaturalWalkers = false };
        var service = sim.Ferry;
        var replay = new FerryService(span);
        int discharged = 0;
        for (int i = 0; i < 8000; i++)
        {
            if (i == 1500)
            {
                foreach (var binding in span.Approaches)
                {
                    var lane = graph.Lanes[binding.Lane];
                    var next = graph.LegalMovements[lane.Id][0];
                    sim.Drivers.Add(new Driver { Id = sim.Drivers.Count+1, Lane = lane.Id, Next = next,
                        Speed = 10, Desired = 1, Headway = 1.4f, Along = binding.Stop - 36,
                        Route = new[] { next }, Destination = graph.Lanes[next].To });
                }
            }
            service.PhysicalOccupancy = replay.PhysicalOccupancy = i >= 1490 && i < 1800;
            sim.Step(Array.Empty<Obstacle>());
            replay.Step(false);
            if (service.Phase != replay.Phase || service.FerryOffset != replay.FerryOffset ||
                service.LiftFraction > 0 && (service.GateFraction < 1 || service.PhysicalOccupancy) ||
                Math.Abs(service.FerryOffset) < 30 && service.LiftFraction != 1)
                throw new InvalidOperationException($"Unsafe or divergent bridge at tick {i}.");
            if (i == 1900 && sim.Drivers.Count(d => d.Speed < .25f) != 4)
                throw new InvalidOperationException("Expected four queued vehicles at the gates.");
            if (i == 2800)
                discharged = sim.Drivers.Count(d => d.Lane != span.Approaches[d.Id - 1].Lane ||
                    d.Along > span.Approaches[d.Id - 1].End);
        }
        if (discharged != 4 || service.Passages != 2 || service.Closed)
            throw new InvalidOperationException($"Drawbridge failed to drain {discharged}/4, passages {service.Passages}.");
        Console.WriteLine("Drawbridge passed both directions, occupied hold, replay and four lane discharge.");
    }

    public static void Run(City city,RoadNetwork graph, string mapFile=null)
    {
        static void Require(bool passed,string what)
        {
            if(!passed)throw new InvalidOperationException(what);
        }
        // Measure the actual horizontal junction fan, excluding freeway tapers.
        // Crown/Radio needs its larger footprint for the Blue Line station.
        int measured = 0;
        float largest = 0;
        for (int node = 0; node < graph.Nodes.Length; node++)
        {
            if (graph.Controls[node] is not (Control.Signal or Control.Yield)) continue;
            var corners = city.JunctionEdges[node];
            var center = graph.Nodes[node];
            float area = 0;
            for (int i = 0; i < corners.Length; i++)
                area += Vector3.Cross(corners[i] - center, corners[(i + 1) % corners.Length] - center).Y * .5f;
            bool station = graph.Incoming[node].Any(id => graph.Lanes[id].Name == "Radio") &&
                graph.Incoming[node].Any(id => graph.Lanes[id].Name == "Crown");
            Require(float.IsFinite(area) && area <= (station ? 5500 : 2000), $"Oversize junction {node}: {area:F0} m2");
            if (!station) largest = Math.Max(largest, area);
            measured++;
        }
        Console.WriteLine($"{measured} signal/yield junctions, largest outside Blue Line station {largest:F0} m2");
        CheckKevin(graph);
        CheckWestDeer(graph);
        CheckDrawbridge(graph);
        var atlas=graph.Manifest;
        var next=City.Breakwater(311).Bake();
        var rebuilt=next.CompileManifest(atlas);
        Console.WriteLine($"World {atlas.Fingerprint} {atlas.Tiles.Count} spatial tiles, retained {rebuilt.Reused}");
        Require(atlas.Fingerprint==rebuilt.Fingerprint && rebuilt.Reused==atlas.Tiles.Count,"Seed moved geography");
        Require(graph.CommuteConnectivity()==(graph.Nodes.Length,graph.Nodes.Length),"Isolated island");
        Require(graph.Workplace!=null || Workplace.Find(city,graph)!=null,"No finish");
        Require(city.Roundabouts.Count==3 && graph.Trips.Gateways.Length>=4,"Missing external or circle access");
        var crossings=graph.Crosswalks.Sites.Where(s=>s.Eligible(120)).ToArray();
        Console.WriteLine(string.Join(" ",crossings.GroupBy(s=>s.Kind).Select(g=>$"{g.Key}={g.Count()}")));
        Require(crossings.Count(s=>s.Kind==CrossingKind.Herd)>=2,"Missing farm");
        Require(crossings.Any(s=>s.Kind==CrossingKind.Deer) && crossings.Any(s=>s.Kind==CrossingKind.Pedestrian),"Crossings");
        var jobs=graph.Trips.Places.Where(p=>p.Key.StartsWith("job/")).Select(x=>x.Value).ToArray();
        var homes=graph.Trips.Residential.Distinct().ToArray();
        int pairs=0;
        foreach(int home in homes)
        foreach(int job in jobs)
        foreach(var (a,b) in new[]{(home,job),(job,home)})
        {
            Require(graph.Route(a,b,l=>l.Length/l.Speed,includePlayerReturns:false).Length>0,"Missing OD "+a+" -> "+b);
            pairs++;
        }
        Console.WriteLine($"{pairs} directed home-job pairs");
        // Stronger than basin membership: conservatively remove every low surface
        // and connector, including those isolated from the river.
        foreach(int stage in new[]{5,9,13})
        foreach(var (a,b) in new[]{(graph.Home,graph.Work),(graph.Work,graph.Home)})
        {
            var pending=new Queue<int>();var seen=new HashSet<int>();
            bool Open(int id)=>!graph.PlayerOnly(graph.Lanes[id]) && graph.Lanes[id].Points.All(p=>p.Y>stage);
            foreach(int id in graph.Outgoing[a])if(Open(id)){pending.Enqueue(id);seen.Add(id);}
            int found=-1;
            while(pending.TryDequeue(out int id))
            {
                if(graph.Lanes[id].To==b){found=id;break;}
                foreach(int later in graph.LegalMovements[id])
                {
                    if(seen.Contains(later)||!Open(later)||graph.Movement(id,later).Points.Any(p=>p.Y<=stage))continue;
                    seen.Add(later);pending.Enqueue(later);
                }
            }
            Require(found>=0 && Workplace.Find(city,graph).World(12,35).Y>stage,"Lost high route at "+stage);
            Console.WriteLine($"Dry +{stage}m {a}->{b} legal approach {found}");
        }
        var first=graph.Route(graph.Home,graph.Work,l=>l.Length/l.Speed)[0];
        var routing=new PlayerRouting(graph);
        var polylines=new Dictionary<string,List<float[]>>();
        float[] Point(Vector3 p)=>new[]{(p.X+6000)/1000,(p.Z+5000)/1000,p.Y};
        foreach(var pref in Enum.GetValues<RoutePreference>())
        {
            var route=routing.Search(null,first,0,-1,-1,pref,null);
            Require(route!=null && routing.ForwardOnly(route),"No legal "+pref);
            var points=new List<float[]>();
            foreach(var leg in route.Legs)points.AddRange(graph.Lanes[leg.DepartureLane].Points.Select(Point));
            polylines.Add(pref.ToString(),points);
            var ids=route.Legs.Select(l=>l.DepartureLane).ToHashSet();
            Console.WriteLine(string.Join(" -> ",route.Legs.Select(l=>graph.Lanes[l.DepartureLane].Name).Distinct()));
            Console.WriteLine($"{pref} estimate {routing.Estimate(null,route):F0}s, gates {string.Join(",",graph.Rail.Crossings.Where(c=>c.Lanes.Any(b=>ids.Contains(b.Lane))).Select(g=>g.Id))}, " +
                $"sites {string.Join(",",crossings.Where(s=>s.Lanes.Any(ids.Contains)).Select(s=>s.Kind))}");
        }
        var branch=graph.Lanes.First(l=>l.Name=="Milk" && graph.Nodes[l.From].Z==-1180 && graph.Nodes[l.To].Z>-1180);
        var dairy=routing.Search(null,branch.Id,0,-1,-1,RoutePreference.Backroads,null);
        Console.WriteLine("Milk estimate "+routing.Estimate(null,dairy)+" "+string.Join(",",dairy.Legs.Select(l=>graph.Lanes[l.DepartureLane].Name)));
        Require(dairy!=null && routing.ForwardOnly(dairy) && dairy.Legs.Any(l=>crossings.Any(c=>c.Kind==CrossingKind.Herd && c.Lanes.Contains(l.DepartureLane))),"No direct farm exposure");
        if (mapFile!=null)
        {
            var roads=city.Streets.Select(r=>new{r.Name,r.OneWay,r.Lanes,kind=r.Class.ToString(),
                points=r.Center.Where((_,i)=>i%3==0||i==r.Center.Length-1).Select(Point)});
            var rail=Enumerable.Range(0,graph.Rail.Lines).Select(i=>Enumerable.Range(0,(int)graph.Rail.LineLength(i)/10)
                .Select(j=>Point(graph.Rail.LinePoint(i,j*10,0))));
            var parking=graph.Facilities.Select(site=>new{site.Name,at=Point(site.Origin),site.Capacity});
            var gates=graph.Rail.Crossings.Select(g=>new{g.Id,at=Point(g.Position)});
            File.WriteAllText(mapFile,System.Text.Json.JsonSerializer.Serialize(new{atlas.Fingerprint,roads,rail,parking,gates,
                routes=polylines,home=Point(graph.Nodes[graph.Home]),work=Point(graph.Nodes[graph.Work])}));
        }
        // A local edit must invalidate the affected tiles only and agree with a clean compile.
        var lane=next.Lanes[first];
        lane.Points[lane.Points.Length/2]+=Vector3.UnitY;
        var edited=next.CompileManifest(rebuilt);
        Require(edited.Reused>0 && edited.Reused<rebuilt.Tiles.Count && edited.Fingerprint!=atlas.Fingerprint,"Unexpected dependencies");
        Require(next.CompileManifest().Fingerprint==edited.Fingerprint,"Incremental hash mismatch");
        Console.WriteLine($"Changed one lane: reused {edited.Reused}/{edited.Tiles.Count} tile records");
    }
}
