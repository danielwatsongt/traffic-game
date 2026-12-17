using Commute.Simulation;
using System.Numerics;

internal static class FreightChecks
{
    private readonly record struct Body(Driver Car,Vector3 Center,Vector3 Forward,float Length)
    {
        public Vector3 Side => new(Forward.Z,0,-Forward.X);
        public float Radius(Vector3 axis) =>
            .5f*(MathF.Abs(Vector3.Dot(Forward,axis))*Length + MathF.Abs(Vector3.Dot(Side,axis))*Car.Width);
        public bool Overlaps(Body b)
        {
            var v=Center-b.Center;
            if (Car==b.Car || Math.Abs(v.Y)>3) return false;
            return Math.Abs(Vector3.Dot(v,Forward)) < Radius(Forward)+b.Radius(Forward) &&
                Math.Abs(Vector3.Dot(v,b.Forward)) < Radius(b.Forward)+b.Radius(b.Forward) &&
                Math.Abs(Vector3.Dot(v,Side)) < Radius(Side)+b.Radius(Side) &&
                Math.Abs(Vector3.Dot(v,b.Side)) < Radius(b.Side)+b.Radius(b.Side);
        }
    }

    private sealed class Sweep
    {
        private readonly Dictionary<(int,int),int> heads=new();
        private readonly Body[] bodies;
        private readonly int[] next;
        private readonly HashSet<(int,int)> pairs=new();
        public int Contacts => pairs.Count;
        public Sweep(int capacity)
        {
            bodies=new Body[capacity*2+2];
            next=new int[bodies.Length];
        }
        public void Sample(Traffic sim)
        {
            heads.Clear();
            int count=0;
            void Insert(Body body)
            {
                var key=((int)Math.Floor(body.Center.X/14),(int)Math.Floor(body.Center.Z/14));
                bodies[++count]=body;
                heads.TryGetValue(key,out next[count]);
                heads[key]=count;
            }
            foreach (var car in sim.Drivers)
            {
                if (car.Displaced) continue;
                if (car.Rig is FreightRig r)
                {
                    Insert(new Body(car,r.TractorCenter,r.TractorForward,FreightRig.TractorLength));
                    Insert(new Body(car,r.TrailerCenter,r.TrailerForward,FreightRig.TrailerLength));
                }
                else
                {
                    sim.Pose(car,out var p,out var f);
                    Insert(new Body(car,p,f,car.Length));
                }
            }
            for(int index=1;index<=count;index++)
            {
                var a=bodies[index];
                if (a.Car.Rig==null) continue;
                int x=(int)Math.Floor(a.Center.X/14), z=(int)Math.Floor(a.Center.Z/14);
                for(int u=x-1;u<=x+1;u++)
                for(int v=z-1;v<=z+1;v++)
                {
                    if (!heads.TryGetValue((u,v),out int head)) continue;
                    for(int k=head;k>0;k=next[k])
                    {
                        var b=bodies[k];
                        if(!a.Overlaps(b) || !pairs.Add((Math.Min(a.Car.Id,b.Car.Id),Math.Max(a.Car.Id,b.Car.Id))))continue;
                        if (pairs.Count<=8)
                            Console.WriteLine($"tick {sim.Tick} names {sim.Network.Lanes[a.Car.Lane].Name}/{sim.Network.Lanes[b.Car.Lane].Name} prev={a.Car.PreviousLane}|{b.Car.PreviousLane} junctions={a.Car.InJunction}|{b.Car.InJunction} front={a.Length} changeAge={sim.Tick-a.Car.ChangeTick}/{sim.Tick-b.Car.ChangeTick} rig {a.Car.Id} lane {a.Car.Lane}->{a.Car.Next} @ {a.Center} and {b.Car.Id} lane {b.Car.Lane}->{b.Car.Next} @ {b.Center}");
                    }
                }
            }
        }
    }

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
        var sweep=new Sweep(density);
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
            sweep.Sample(sim);
            foreach(var car in sim.Drivers)
            {
                if(graph.Lanes[car.Lane].Freeway && car.Speed>.5f)
                {
                    freeway++;
                    if(car.Rig!=null) heavy++;
                }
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
        }
        Console.WriteLine($"road {sim.CountedRoadActive}/{density} heavy freeway {100d*heavy/freeway:F2}% right two {100d*right/heavy:F2}% | " +
            $"loaded {sim.LoadedDepartures}/{sim.FreightDepartures} arrivals {sim.FreightArrivals} | " +
            $"turns {turns}, illegal {illegal}, sampled contacts {sweep.Contacts}, peak articulation {maxAngle*57.29578f:F1} deg, max centre step {maxStep:F2}m | hash {hash:X16}");
        if(sweep.Contacts!=0 || loadedCount==0 || emptyCount==0 || illegal!=0 || turns==0 || maxStep>3.5f || maxAngle>1.6f)
            throw new InvalidOperationException("Freight motion failed");
    }
}
