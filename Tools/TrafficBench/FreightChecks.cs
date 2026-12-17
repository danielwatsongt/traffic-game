using Commute.Simulation;
using System.Numerics;

internal static class FreightChecks
{
    static float Climb(bool loaded, float grade)
    {
        var truck = new FreightRig(0,loaded,1,Vector3.Zero,Vector3.UnitZ);
        float speed=24, station=0;
        for(int i=0; station<1200 && i<12000; i++)
        {
            speed = Math.Clamp(speed+truck.Limit(speed,1.4f,grade)*Traffic.Dt,0,25);
            station += speed*Traffic.Dt;
        }
        return speed;
    }

    public static void Run(RoadNetwork graph,int density,int seconds)
    {
        if (!graph.IsBreakwater) throw new ArgumentException("Use --breakwater");
        float flat=Climb(true,0), loaded=Climb(true,.06f), empty=Climb(false,.06f), downhill=Climb(true,-.06f);
        Console.WriteLine($"1200 m test | loaded flat {flat:F1}, loaded uphill {loaded:F1}, empty uphill {empty:F1}, downhill {downhill:F1} m/s");
        if (!(loaded < empty && loaded < flat && downhill < flat && loaded > 0))
            throw new InvalidOperationException("Power/grade check failed");

        var sim=new Traffic(graph,197,density);
        sim.ConfigureFleet(197);
        float maxAngle=0,maxStep=0;
        long loadedCount=0,emptyCount=0,heavy=0,freeway=0,right=0;
        int turns=0,illegal=0;
        ulong hash=14695981039346656037UL;
        void Add(float v) => hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;
        int ticks=seconds*20;
        for(int i=0;i<ticks;i++)
        {
            if(i==600)sim.InitialFill=false;
            sim.Step(Array.Empty<Obstacle>());
            foreach(var car in sim.Drivers)
            {
                if(car.Rig is not FreightRig rig) continue;
                if(rig.Loaded) loadedCount++; else emptyCount++;
                float articulation=rig.Articulation;
                maxAngle=Math.Max(articulation,maxAngle);
                maxStep=Math.Max(maxStep,Math.Max(Vector3.Distance(rig.TractorCenter,rig.PreviousTractorCenter),
                    Vector3.Distance(rig.TrailerCenter,rig.PreviousTrailerCenter)));
                Add(rig.TrailerCenter.X); Add(rig.TrailerCenter.Z); Add(rig.TractorCenter.X); Add(rig.TractorCenter.Z); Add(car.Speed);
                if(!float.IsFinite(maxStep+maxAngle) || Math.Abs(Vector3.Distance(rig.Hitch,rig.TrailerCenter)-4.8f)>.005f)
                    throw new InvalidOperationException("Uncoupled freight");
                if(car.InJunction && car.JunctionTick==sim.Tick)
                {
                    turns++;
                    if(!graph.AllowsMovement(car.Lane,car.Next))illegal++;
                }
                var lane=graph.Lanes[car.Lane];
                if(lane.Freeway && car.Speed>.5f && lane.Side+1>=graph.Lanes[graph.OutsideLane[car.Lane]].Side)right++;
            }
            heavy+=sim.MovingHeavyVehicles;
            freeway+=sim.MovingFreewayVehicles;
        }
        Console.WriteLine($"road {sim.CountedRoadActive}/{density} heavy freeway {100d*heavy/freeway:F2}% right two {100d*right/heavy:F2}% | " +
            $"loaded {sim.LoadedDepartures}/{sim.FreightDepartures} arrivals {sim.FreightArrivals} | " +
            $"turns {turns}, illegal {illegal}, peak articulation {maxAngle*57.29578f:F1} deg, max centre step {maxStep:F2}m | hash {hash:X16}");
        if(loadedCount==0 || emptyCount==0 || illegal!=0 || turns==0 || maxStep>3.5f || maxAngle>1.6f)
            throw new InvalidOperationException("Freight motion failed");
    }
}
