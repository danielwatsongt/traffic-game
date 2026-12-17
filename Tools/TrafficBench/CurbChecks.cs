using Commute.Simulation;
using System.Numerics;

internal static class CurbChecks
{
    public static void Run(RoadNetwork graph)
    {
        int quick=RunArrival(graph,false,false);
        int slow=RunArrival(graph,true,false);
        int held=RunArrival(graph,true,true);
        if(slow<=quick || held<=slow || RunArrival(graph,true,false)!=slow)
            throw new Exception("Expected repeatable, ordered exposure");
        Console.WriteLine($"Curb arrival: quick {quick*.05:F2}s, multi {slow*.05:F2}s, directed {held*.05:F2}s");
    }

    // Initialize a legitimate reserved approach with a following driver. The
    // controller then owns motion, lane obstruction, parking and clearance.
    private static int RunArrival(RoadNetwork graph,bool novice,bool pressure)
    {
        var t=new Traffic(graph,197,2);
        t.ScheduleParking(197);
        var v=t.Visits.First(q=>q.Site.Kind==FacilityKind.Parallel && graph.IsSingleFile(q.Site.Approach)
            && ((q.Car.Id%3==0 || q.Car.Id%5==0)==novice));
        var site=v.Site;
        var lane=site.Approach;
        if(!t.RequestDeparture(v.Car) || !t.TryDepartParking(v.Car,lane.Id,site.EntryAlong-22,lane.To,4))
            throw new Exception("No eligible approach");
        v.Phase=VisitPhase.OnRoad;v.Goal=site;v.Reserved=v.Bay;
        var follower=t.CreateParkedDriver();
        if(!t.RequestDeparture(follower)||!t.TryDepartParking(follower,lane.Id,site.EntryAlong-40,lane.To,4))
            throw new Exception("Cannot place legal follower");
        t.Target=0;
        int start=-1,finish=-1;
        bool blocked=false,indicated=false;
        var context=new DirectorContext{Traffic=t,Lane=lane.Id,Along=site.EntryAlong-20,Severity=1};
        Intervention order=null;
        Vector3? previous=null;
        for(int i=1;i<=1600;i++)
        {
            t.Step(Array.Empty<Obstacle>());
            context.Tick=t.Tick;
            if(v.Phase==VisitPhase.OnRoad)indicated|=v.Car.Indicator==1;
            if(v.Phase==VisitPhase.Entering)
            {
                if(start<0)
                {
                    start=i;
                    if(pressure)order=new ParkingPower().Propose(context,out _)??throw new Exception("No curb opportunity");
                }
                if(previous.HasValue && Vector3.Distance(previous.Value,v.Position)>.26f)throw new Exception("Parking jump");
                previous=v.Position;
                // A prompt manoeuvre can clear while the following car is still
                // creeping. A multi-attempt manoeuvre must actually stop it.
                blocked|=novice ? follower.StoppedTicks>5 : follower.Speed<.5f;
                if(follower.Along>site.EntryAlong-5)throw new Exception("Occupied approach overrun");
                order?.Advance(context);
            }
            if(v.Phase==VisitPhase.Dwelling && finish<0)
            {
                finish=i;
                if(start<0 || !blocked || !indicated || t.FacilityOccupancy(site)!=1 || v.Attempts< (novice?2:1))
                    throw new Exception($"Bad handoff {start} {blocked} {indicated} {v.Attempts}");
            }
            if(finish>0 && follower.Along>site.EntryAlong+5)return finish-start;
        }
        throw new Exception($"Uncleared curb: {v.Phase} start {start} finish {finish} at {v.Car.Along} stop {site.EntryAlong}, follower {follower.Along}");
    }
}
