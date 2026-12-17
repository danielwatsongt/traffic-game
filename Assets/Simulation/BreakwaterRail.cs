using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class City
    {
        internal Vector3[] WashMedian;
    }

    public sealed partial class RailLayout
    {
        public bool Breakwater => routes != null;
        public int Lines => Breakwater ? 3 : 2;
        private Track[] routes;

        // Arc lengths and projection work in all directions, including the east-west
        // freight main and metro return out of the Wash median.
        private sealed class Track
        {
            public Vector3[] Points;
            public float[] Distances;
            public float[] Stops;
            public float Length => Distances[^1];

            public Track(params Vector3[] controls)
            {
                var list = new List<Vector3> { controls[0] };
                for (int i=1;i<controls.Length-1;i++)
                {
                    Vector3 p = controls[i], before = controls[i-1]-p, after = controls[i+1]-p;
                    if (before.LengthSquared() < 144 && after.LengthSquared() < 144)
                    {
                        list.Add(p);
                        continue;
                    }
                    float radius = Math.Min(105, Math.Min(before.Length(),after.Length())*.32f);
                    var a = p+Vector3.Normalize(before)*radius;
                    var b = p+Vector3.Normalize(after)*radius;
                    for (int j=0;j<=12;j++)
                    {
                        float t = j/12f;
                        list.Add(Vector3.Lerp(Vector3.Lerp(a,p,t),Vector3.Lerp(p,b,t),t));
                    }
                }
                list.Add(controls[^1]);
                Rebind(list);
            }

            public void Rebind(List<Vector3> list)
            {
                var old=Stops?.Select(At).ToArray();
                Points = list.ToArray();
                Distances = new float[Points.Length];
                for(int i=1;i<Points.Length;i++) Distances[i]=Distances[i-1]+Vector3.Distance(Points[i-1],Points[i]);
                if(old!=null) Stops=old.Select(p=>Project(p)).ToArray();
            }

            public Vector3 At(float s)
            {
                int i = Array.BinarySearch(Distances,s);
                if(i<0)i=~i-1;
                i=Math.Clamp(i,0,Points.Length-2);
                return Vector3.Lerp(Points[i],Points[i+1],(s-Distances[i])/(Distances[i+1]-Distances[i]));
            }

            public float Project(Vector3 p, bool plan = false)
            {
                float best=float.MaxValue,result=0;
                for(int i=1;i<Points.Length;i++)
                {
                    Vector3 a=Points[i-1], d=Points[i]-a;
                    var q=p-a;
                    if(plan)q.Y=d.Y=0;
                    float t=Math.Clamp(Vector3.Dot(q,d)/d.LengthSquared(),0,1);
                    float error=(q-t*d).LengthSquared();
                    if(error>=best)continue;
                    best=error; result=Distances[i-1]+(Distances[i]-Distances[i-1])*t;
                }
                return result;
            }
        }

        public float LineLength(int line) => Breakwater ? routes[line].Length : line==0 ? FreightLength : LightLength;
        public float[] LineStations(int line) => Breakwater ? routes[line].Stops : line==0 ? Array.Empty<float>() : Stations;
        public float Project(int line,Vector3 p) => Breakwater ? routes[line].Project(p) : DistanceAtZ(line!=0,p.Z);
        public int ClosestLine(Vector3 p)
        {
            if (!Breakwater) return p.X>400 ? 1 : 0;
            int line=0;
            float distance=float.MaxValue;
            for(int i=0;i<routes.Length;i++)
            {
                float d=Vector3.DistanceSquared(p,routes[i].At(routes[i].Project(p)));
                if(d<distance){distance=d;line=i;}
            }
            return line;
        }

        public Vector3 LinePoint(int line,float along,int direction=1)
        {
            if (!Breakwater) return Point(line!=0,along,direction);
            var r=routes[line];
            Vector3 p=r.At(along);
            if(direction==0)return p;
            var v=r.At(along+1)-r.At(along-1);
            float offset=2.6f;
            if(line!=0)
            {
                // At the turnback the consist changes ends on the same platform.
                float distance=Math.Min(along-r.Stops[0],r.Stops[^1]-along);
                offset*=Math.Clamp((distance-22)/85,0,1);
            }
            return p+Vector3.Normalize(new Vector3(v.Z,0,-v.X))*(direction*offset);
        }

        private bool NearTracks(Vector3 p,float radius)
        {
            foreach(var r in routes)
            {
                float limit=radius+9;
                for(int i=1;i<r.Points.Length;i++)
                {
                    var a=r.Points[i-1]; var b=r.Points[i];
                    if(p.X<Math.Min(a.X,b.X)-limit||p.X>Math.Max(a.X,b.X)+limit||
                       p.Z<Math.Min(a.Z,b.Z)-limit||p.Z>Math.Max(a.Z,b.Z)+limit)continue;
                    var delta=b-a;
                    float t=Math.Clamp(Vector3.Dot(delta,p-a)/delta.LengthSquared(),0,1);
                    if(Vector3.DistanceSquared(p,a+delta*t)<limit*limit)return true;
                }
            }
            return false;
        }

        internal static Vector3 Survey(float e,float n,float y) => new Vector3(e-6000,y,n-5000);
        private RailCrossing[] BuildBreakwaterRail(City city,RoadNetwork network)
        {
            Vector3 P(float e,float n,float y) => Survey(e,n,y);
            var trunk=new[]{P(4660,1180,3),P(4660,1600,4),P(4660,2080,6),P(4660,2430,14),P(4660,2978,15.89f),
                P(4660,3550,23),P(4420,4510,29),P(4480,5940,50),P(5190,6450,56)};
            var green=trunk.Concat(new[]{P(5180,7190,58),P(5180,7500,64.07f),P(5180,7670,62),P(5303,7980,58.92f),P(5378,8160,63.4f),P(5450,8350,70.4f),
                P(6810,8970,53),P(8400,9160,61)}).ToArray();
            // Cross the westbound freeway on a flyover at each end. Keep
            // the intervening pair on the median, with elevation independent
            // of the adjoining roads and a level boarding area at Milk.
            var median = city.WashMedian.Select(p =>
            {
                float e = p.X + 6000;
                p.Y = Math.Max(11, Math.Max(18.8f - (e - 7770) * .030f,
                    20.5f - (9280 - e) * .029f));
                return p;
            });
            var blue=trunk.Concat(new[]{P(5940,6450,60),P(6800,5950,39),P(7070,5140,18),
                P(7440,4460,10),P(7640,4210,18.4f)})
                .Concat(median).Concat(new[]{P(9390,4030,20.5f),P(9520,4090,20.5f),
                    P(9760,4510,20),P(9690,5630,23),P(9588,6240,35.92f),P(9450,7060,39)}).ToArray();
            routes=new[]{
                new Track(P(2850,0,12),P(2850,2020,12.4954f),P(2850,2630,12),P(3220,3310,13),
                    P(3860,3550,13),P(12000,3550,13)),
                new Track(green),new Track(blue)
            };
            routes[0].Stops=Array.Empty<float>();
            var stations=new[]{P(4660,1310,3),P(4660,2610,15),P(4480,5940,50),P(5190,6450,56)};
            routes[1].Stops=stations.Concat(new[]{P(5450,8350,58),P(8280,9160,51)}).Select(q=>routes[1].Project(q)).ToArray();
            routes[2].Stops=stations.Concat(new[]{P(5940,6450,60),P(8800,4130,11),P(9450,6950,39)}).Select(q=>routes[2].Project(q)).ToArray();
            var crossings=new List<RailCrossing>();
            void Gate(string id,int line,string name,int e,int n)
            {
                var track=routes[line];
                float along=track.Project(P(e,n,0),true);
                var railPoint=track.At(along);
                var lane=network.Lanes.Where(l=>l.Name==name).OrderBy(l=>
                {
                    l.Project(railPoint,out var at);
                    return Vector3.DistanceSquared(at,railPoint);
                }).First();
                var road=city.Streets[lane.Road];
                // Refine the intersection against the actual graded deck, including skew.
                float best=float.PositiveInfinity;
                Vector3 center=default;
                for(int i=1;i<road.Pavement.Length;i++)
                {
                    Vector3 a=road.Pavement[i-1],d=road.Pavement[i]-a;
                    var q=railPoint-a;
                    q.Y=0;
                    float t=Math.Clamp(Vector3.Dot(q,d)/(d.X*d.X+d.Z*d.Z),0,1);
                    float err=(q-t*d).LengthSquared();
                    if(err<best){best=err;center=a+d*t;}
                }
                if(best>36)throw new InvalidOperationException(id+" does not meet "+name+" at "+center);
                along=track.Project(center,true);
                var dir=Vector3.Normalize(track.At(along+1)-track.At(along-1));
                var bindings=new List<RailBinding>();
                float width=0;
                foreach(var l in network.Lanes.Where(l=>l.Road==lane.Road))
                {
                    float s=l.Project(center,out var pos);
                    l.At(s,out var heading);
                    var across=Vector3.Cross(Vector3.UnitY,dir);
                    float sine=Vector3.Dot(heading,across);
                    if(Math.Abs(sine)<.5f)throw new InvalidOperationException("Skew at "+id);
                    s+=Vector3.Dot(center-pos,across)/sine;
                    float box=6.2f/Math.Abs(sine);
                    if(s<box+12 || s+box+12>l.Length)throw new InvalidOperationException("Short approach at "+id);
                    bindings.Add(new RailBinding(l.Id,s-box,s+box,s-box-5.5f));
                    width=Math.Max(width,(road.HalfPavement+2)/Math.Abs(sine));
                }
                // Insert a local level crossing pad. Keep adjacent knots and distances
                // outside the pad stable for timetable and shared trunk stationing.
                foreach(var r in id=="L1" ? new[]{routes[1],routes[2]} : new[]{track})
                {
                    float at=r.Project(center,true);
                    var knots=new List<Vector3>();
                    for(int i=0;i<r.Points.Length;i++)if(r.Distances[i]<at-65)knots.Add(r.Points[i]);
                    foreach(int delta in new[]{-65,-22,0,22,65})
                    {
                        var v=r.At(at+delta);
                        if(Math.Abs(delta)<=22)v.Y=center.Y;
                        knots.Add(v);
                    }
                    for(int i=0;i<r.Points.Length;i++)if(r.Distances[i]>at+65)knots.Add(r.Points[i]);
                    r.Rebind(knots);
                }
                crossings.Add(new RailCrossing{Id=id,Line=line,Light=line!=0,Position=center,Along=track.Project(center,true),
                    HalfWidth=width,Lanes=bindings.ToArray(),Road=lane.Road});
            }
            Gate("F1",0,"Beach Road",2850,2020); Gate("F2",0,"Dock Lane",4120,3550);
            Gate("F3",0,"West",5070,3550); Gate("F4",0,"Produce",7980,3550);
            Gate("F5",0,"Milk",8800,3550); Gate("L1",1,"Hotel",4660,2978);
            Gate("L2",1,"Oaks 1",5180,7500); Gate("L3",1,"Oaks 3",5300,7980);
            Gate("L4",2,"Orchard",9588,6240);
            return crossings.ToArray();
        }
    }
}
