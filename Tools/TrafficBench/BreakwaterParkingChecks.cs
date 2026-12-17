using Commute.Simulation;
using System.Numerics;

internal static class BreakwaterParkingChecks
{
    public static void Run(RoadNetwork graph,int density,int seconds,bool wave, int seed, int households, string focus, int share)
    {
        var sim=new Traffic(graph,seed,density);
        sim.ScheduleParking(seed,wave,300,60,households,focus,share);
        Console.WriteLine($"Seed {seed}, households {households}%, preference {focus ?? "ordinary"} at {share}%, stock {sim.Visits.Count}");
        int focused = 0;
        var assigned = new HashSet<int>();
        var capacities=graph.Facilities.GroupBy(x=>x.Kind).Select(g=>$"{g.Key} {g.Count()}/{g.Sum(x=>x.Capacity)}");
        Console.WriteLine(string.Join(", ",capacities));
        if(wave && sim.ParkedCount!=1000)throw new Exception("Invalid departure stock");
        // Record the original request clock. A blocked exit reschedules its next
        // gap check without erasing how long the driver has been waiting.
        var requests=sim.Visits.ToDictionary(v=>v,v=>v.Due);
        var released=new HashSet<ParkingVisit>();
        var delays=new List<double>();
        int peakBacklog=0, backlog=0;
        int max=0;var last=new Dictionary<int,Vector3>();
        for(int t=0;t<(seconds+30)*20;t++)
        {
            sim.Step(Array.Empty<Obstacle>());
            if(t==599)sim.InitialFill=false;
            max=Math.Max(max,sim.QueuedAtExit);
            if(t%20!=0 && !(wave && sim.FacilityExits==1000))continue;
            if (wave)
            {
                backlog=0;
                foreach (var (v,requested) in requests)
                {
                    if (sim.Tick<requested) continue;
                    if (v.Phase!=VisitPhase.OnRoad) backlog++;
                    else if (released.Add(v)) delays.Add((sim.Tick-requested)/20.0);
                }
                peakBacklog=Math.Max(peakBacklog,backlog);
            }
            foreach(var v in sim.Visits)
            {
                if (v.Home!=null && v.Goal!=null && v.Site==v.Home && assigned.Add(v.Car.Id) &&
                    focus!=null && v.Goal.Name.StartsWith(focus,StringComparison.OrdinalIgnoreCase)) focused++;
                if (v.Phase==VisitPhase.OnRoad)continue;
                if(last.TryGetValue(v.Car.Id,out var pos)&&Vector3.Distance(v.Position,pos)>6 && v.Phase!=VisitPhase.Entering)
                    throw new Exception($"Jump {v.Car.Id} {v.Phase} {v.Position} from {pos}");
                last[v.Car.Id]=v.Position;
            }
            if(t%6000==0)
            {
                Summary();
                var tracked=sim.Drivers.ToHashSet();
                foreach(var visit in sim.Visits)
                    if(visit.Home!=null && visit.Phase==VisitPhase.OnRoad && !tracked.Contains(visit.Car))
                        throw new Exception("Household driver lost "+visit.Car.Id);
            }
            if(wave&&sim.FacilityExits==1000)break;
        }
        Summary();
        foreach(var g in sim.Visits.Where(x=>x.Phase!=VisitPhase.OnRoad).GroupBy(x=>x.Site.Name).Take(5))
        {
            var first=g.OrderByDescending(x=>x.Phase).First();
            Console.WriteLine($"{g.Key} {g.Count()} {first.Phase} {first.Position} {first.Cursor}/{first.Path.Count}");
        }
        foreach(var v in sim.Visits.Where(x=>x.Phase==VisitPhase.Leaving||x.Phase==VisitPhase.Departing).Take(15))
        {
            var site=v.Site;
            var loc=v.Position-site.Origin;
            Console.WriteLine($"{site.Name} {v.Bay} {v.Phase} {v.Cursor}/{v.Path.Count} x={Vector3.Dot(loc,site.Forward):F1} z={Vector3.Dot(loc,site.Into):F1} Y={v.Position.Y:F1}");
        }
        if (wave && delays.Count>0)
        {
            delays.Sort();
            Console.WriteLine($"Wave peak requests outstanding {peakBacklog}, remaining {backlog}, " +
                $"sampled waits seconds median {delays[delays.Count/2]:F1} p95 {delays[delays.Count*95/100]:F1} max {delays[^1]:F1}");
            foreach (var deck in sim.Visits.GroupBy(v=>v.Site.Name))
                Console.WriteLine($"{deck.Key} on road {deck.Count(v=>v.Phase==VisitPhase.OnRoad)}/{deck.Count()}");
        }
        Console.WriteLine($"First household reservations {assigned.Count}, focused {focused}, full alternatives tried {sim.FullDiversions}");
        if(wave ? sim.FacilityExits!=1000 : sim.ReturnedHome==0)Environment.ExitCode=1;
        void Summary()=>Console.WriteLine($"t={sim.Tick/20f-30:F1} active={sim.CountedRoadActive} parked={sim.ParkedCount} pending={sim.PendingDepartures} peakGapWaiters={max} outstandingWave={backlog} exits={sim.FacilityExits} parkedAgain={sim.FacilityArrivals} home={sim.ReturnedHome} retries={sim.RetryParks}");
    }
}
