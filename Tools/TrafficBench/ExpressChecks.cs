using Commute.Simulation;

internal static class ExpressChecks
{
    private static void Require(bool value,string reason)
    {
        if(!value) throw new InvalidOperationException("Express: "+reason);
    }

    internal static void Run(RoadNetwork graph,Lane approach,Lane express,int receiver)
    {
        var traffic = new Traffic(graph,197,0);
        var gps = new Navigation(graph);
        void Locate(Lane lane,float station)
        {
            var pos=lane.At(station,out var heading);
            gps.Match(pos,heading,heading*22);
            Require(gps.MatchedLane==lane.Id, "lost signed carriageway at "+station);
            gps.Update(traffic,gps.MatchedLane,gps.Remaining,(int)RoutePreference.Freeway);
            Require(gps.HasEta && gps.ActualEta == gps.Eta,"untruthful Director-off ETA");
        }
        Locate(approach,100);
        Require(gps.UpcomingManeuver?.ToLane==express.Id &&
            gps.UpcomingManeuver?.Arrow==ManeuverArrow.SlightLeft,"advance assignment");
        Locate(express,500);
        Require(gps.UpcomingManeuver?.ToLane==receiver &&
            gps.UpcomingManeuver?.Arrow==ManeuverArrow.SlightRight,"median return");
        for(float d=600;d<express.Length-50;d+=60)
        {
            Locate(express,d);
            Require(gps.ActiveRoute.Legs[1].EntryLane==receiver,"intermediate escape");
        }
        var regular=graph.Lanes[graph.LegalMovements[approach.Id].Single(id=>id!=express.Id)];
        Locate(regular,120);
        Require(gps.ActiveRoute.Legs.All(l=>l.EntryLane!=express.Id),"crossed barrier to recover");
        var signed=graph.Lanes[receiver];
        Locate(signed,signed.Length-5);
        Require(graph.Lanes[gps.ActiveRoute.Legs[1].EntryLane].Freeway && gps.ActiveRoute.Legs[0].LaneChanges.Count == 0 && graph.AllowsMovement(receiver,gps.ActiveRoute.Legs[1].EntryLane),
            "missed 9 recovery cuts across the gore");
        var work = gps.ActiveRoute;
        int facilities = 0;
        foreach (var f in graph.Facilities.Where(site=>site.Kind is FacilityKind.Garage or FacilityKind.Lot))
        {
            Require(gps.SetDestination(f),"unknown facility "+f.Name);
            Locate(express,600);
            Require(gps.RevalidateRoute(work)==null,"stale offer crossed destination change");
            Require(gps.ActiveRoute.Legs[1].EntryLane==receiver &&
                gps.ActiveRoute.Legs[^1].DepartureLane==f.Approach.Id,"door route "+f.Name);
            gps.InvalidateMatch();
            Locate(f.Approach,f.EntryAlong - 12);
            Require(Math.Abs(gps.RemainingTripMeters.Value - 12)<1 && gps.UpcomingManeuver?.RoadName == f.Name,
                "door station "+f.Name);
            facilities++;
        }
        foreach (var place in graph.Trips.Places)
        {
            Require(gps.SetDestination(place.Key),"place lookup");
            Locate(express,600);
            Require(graph.Lanes[gps.ActiveRoute.Legs[^1].DepartureLane].To==place.Value,
                "missed destination "+place.Key);
        }
        gps.ResetDestination();
        Locate(express,600);
        Require(gps.Destination==null && graph.Lanes[gps.ActiveRoute.Legs[^1].DepartureLane].To==graph.Work,
            "restore work");
        var flyover = graph.Lanes.Single(l=>l.Name?.StartsWith("Exit 9 Crown West",StringComparison.Ordinal)==true);
        int landing = graph.LegalMovements[flyover.Id].Single();
        Require(graph.Lanes[landing].Name=="Crown" && graph.Lanes[landing].Side==2 &&
            graph.FeederLanes[landing].SequenceEqual(new[]{flyover.Id}) &&
            graph.IsFreewayPort(flyover.To) && graph.Controls[flyover.To]==Control.Merge,
            "westbound exit needs its own arterial lane");
        Require(graph.Outgoing[flyover.To].Length==3 && graph.Incoming[flyover.To].Length==3 &&
            graph.Outgoing[flyover.To].All(id=>graph.FeederLanes[id].Length==1),
            "forced merge at westbound lane addition");
        Locate(flyover,100);
        Require(gps.ActiveRoute.Legs[1].EntryLane==landing,"missed continuous arterial lane");
        var eastbound = graph.Lanes.Single(l=>l.Name=="Exit 9 Crown East");
        Locate(eastbound,20);
        Require(gps.ActiveRoute.Legs.All(l=>l.EntryLane!=flyover.Id) && gps.ActiveRoute.Legs.Count>2,
            "Crown East fork recovery");
        Console.WriteLine($"Verified routes from committed express to {facilities} parking entrances and {graph.Trips.Places.Count} places.");

        // Paired lane followers start at the same station and speed. The
        // measured interval ends at the far merge, before any downtown turns.
        var ordinary=graph.Route(approach.To,express.To,
            l=>l.Name=="Spine" ? l.Length/l.Speed : float.PositiveInfinity);
        Require(ordinary.Length>3,"through lanes missing");
        int northGate=graph.Trips.Gateways.Single(g=>graph.Nodes[g.Outbound].Z>5000 &&
            graph.Nodes[g.Outbound].X>0).Outbound;
        int[] rest=graph.Route(express.To,northGate,l=>traffic.Cost(l));
        Driver Add(Traffic sim,int id,int lane,float along,float desired,int[] route)
        {
            var driver=new Driver{Id=id,Lane=lane,Along=along,Speed=20,Desired=desired,Headway=1.35f,
                Courtesy=.6f,Destination=northGate,Route=route,Next=route[0]};
            sim.Drivers.Add(driver);
            return driver;
        }
        float Traverse(bool useExpress,bool slow,bool peak=false)
        {
            var sim=new Traffic(graph,197,0);
            int[] option=useExpress?new[]{express.Id}:ordinary;
            var subject=Add(sim,1,approach.Id,approach.Length-120,1,option.Concat(rest).ToArray());
            if(slow) Add(sim,2,express.Id,100,.60f,rest);
            if(peak)
            {
                int id=2;
                for(int i=0;i<ordinary.Length;i++)
                {
                    var start=graph.Lanes[ordinary[i]];
                    int[] suffix=ordinary.Skip(i+1).Concat(rest).ToArray();
                    foreach(int candidate in graph.Outgoing[start.From])
                    {
                        var parallel=graph.Lanes[candidate];
                        if(parallel.Road!=start.Road)continue;
                        for(float station=45;station<parallel.Length-45;station+=13)
                        {
                            var car=Add(sim,id++,candidate,station,1,suffix);
                            car.Speed=3;
                        }
                    }
                }
            }
            for(int step=0;step<20000;step++)
            {
                sim.Step(Array.Empty<Obstacle>());
                if(subject.Lane==receiver) return sim.Tick*Traffic.Dt;
                if(graph.Lanes[subject.Lane].From==express.To) return sim.Tick*Traffic.Dt;
            }
            throw new InvalidOperationException("No discharge");
        }
        float solo=Traverse(true,false), ordinarySeconds=Traverse(false,false), held=Traverse(true,true);
        Require(solo<ordinarySeconds && held>ordinarySeconds, "no time tradeoff");
        Console.WriteLine($"Approach to north merge | ordinary {ordinarySeconds:F1}s, express {solo:F1}s, express behind slower driver {held:F1}s");

        float congested=Traverse(false,false,true), bypass=Traverse(true,false,true);
        Console.WriteLine($"Matched peak discharge | ordinary {congested:F1}s, express {bypass:F1}s, saving {congested-bypass:F1}s");
        Require(congested>bypass,"empty bypass failed to beat queued mainline");
        foreach(bool rolling in new[]{false,true})
        {
            var sim=new Traffic(graph,197,0);
            var c=new DirectorContext {Traffic=sim,Severity=1,Lane=express.Id,Along=300,Speed=22,Ahead=new[]{express.Id}};
            c.Corridor.FromLaneSequence(c);
            Require(sim.ProposeIncident(c,rolling,out _)==null,"invented a hidden actor");
            var leader=Add(sim,1,express.Id,495,1,rest);
            sim.Step(Array.Empty<Obstacle>());
            c.Corridor.FromLaneSequence(c);
            Require(sim.ProposePair(c,out _)==null,"two-car blockade crosses barrier");
            var hold=sim.ProposeIncident(c,rolling,out string reason);
            Require(hold!=null,reason);
            int active=0;
            for(int i=0;i<=hold.Duration;i++)
            {
                if(hold.Advance(c)!=EffectState.Active) break;
                sim.Step(Array.Empty<Obstacle>());
                c.Tick=sim.Tick;
                if(hold.Effective())active++;
            }
            hold.Cancel();
            Require(active>0 && active<=162,"hold window");
            for(int i=0;i<180;i++)sim.Step(Array.Empty<Obstacle>());
            Require(leader.Speed>10 && leader.Lane==express.Id,"release");
            Console.WriteLine($"Express {(rolling?"rolling restriction":"stall")} | existing actor, effective {active*Traffic.Dt:F2}s, released to {leader.Speed:F1} m/s");
        }
    }
}
