using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public enum VisitPhase { Dwelling, Leaving, Departing, OnRoad, Entering, Displaced }

    public sealed class ParkingVisit
    {
        public Driver Car { get; internal set; }
        public ParkingFacility Site { get; internal set; }
        public int Bay { get; internal set; }
        public Vector3 Position { get; internal set; }
        public Vector3 Heading { get; internal set; }
        public VisitPhase Phase { get; internal set; }
        public int Due { get; internal set; }
        public int Attempts { get; internal set; }
        public int Trips { get; internal set; }
        internal ParkingFacility Home, Goal;
        internal int Reserved, Cursor, Pause;
        internal float Speed;
        internal readonly List<(Vector3 at,bool reverse)> Path = new();
    }

    public sealed partial class Traffic
    {
        private readonly List<ParkingVisit> visits = new();
        private readonly Dictionary<ParkingFacility,ParkingVisit[]> spaces = new();
        private readonly List<ParkingVisit> movingVisits = new();
        private readonly Dictionary<Driver,ParkingVisit> drivingVisits = new();
        private Random tripClock;
        private int dwellTicks;
        private int[] preferredDestinations = Array.Empty<int>();
        private int preferredShare;
        public IReadOnlyList<ParkingVisit> Visits => visits;
        public bool IsFacilityCar(Driver car) => parked.Contains(car);
        public int FacilityExits { get; private set; }
        public int FacilityArrivals { get; private set; }
        public int ReturnedHome { get; private set; }
        public int RetryParks { get; private set; }
        public int QueuedAtExit { get; private set; }
        public int FullDiversions { get; private set; }
        public int FacilityOccupancy(ParkingFacility site) => spaces.TryGetValue(site,out var bays)
            ? bays.Count(car=>car!=null && car.Site==site && car.Phase!=VisitPhase.OnRoad) : 0;

        // For a debug wave, preload 200 actual stalls per building. Only the release
        // clock is compressed: every ramp, aisle, conflict and road gap remains live.
        public void ScheduleParking(int seed, bool garageWave=false, int windowSeconds=1800, int dwellSeconds=900,
            int householdsPercent=100, string destinationPrefix=null, int destinationPercent=100)
        {
            if (!Network.IsBreakwater || spaces.Count!=0) throw new InvalidOperationException("Schedule once on Breakwater");
            if (householdsPercent < 0 || householdsPercent > 100 || destinationPercent < 0 || destinationPercent > 100)
                throw new ArgumentException("Parking shares must be percentages from 0 to 100.");
            if (!string.IsNullOrWhiteSpace(destinationPrefix))
            {
                preferredDestinations = Enumerable.Range(0, Network.Facilities.Length).Where(i =>
                {
                    var f = Network.Facilities[i];
                    return f.Name.StartsWith(destinationPrefix, StringComparison.OrdinalIgnoreCase) &&
                        !f.Name.StartsWith("Apartment ", StringComparison.Ordinal) &&
                        (f.Kind is FacilityKind.Lot or FacilityKind.Garage || f.Name.StartsWith("Crown ", StringComparison.Ordinal));
                }).ToArray();
                if (preferredDestinations.Length == 0)
                    throw new ArgumentException("Unknown parking destination prefix: " + destinationPrefix);
                preferredShare = destinationPercent;
            }
            var inventory = new Random(seed ^ 0x58ef);
            tripClock=new Random(seed^0x23abc);
            dwellTicks=Math.Max(20,dwellSeconds*20);
            foreach(var site in Network.Facilities)
            {
                var bays=new ParkingVisit[site.Capacity];
                spaces.Add(site,bays);
                bool garage=site.Kind==FacilityKind.Garage;
                bool apartment=site.Name.StartsWith("Apartment ",StringComparison.Ordinal);
                bool downtown=site.Name.StartsWith("Crown ",StringComparison.Ordinal);
                int initial=garageWave ? garage ? 200:0 : garage ? 32:apartment ? 40:site.Kind==FacilityKind.Lot ? 8:downtown ? (site.Name.EndsWith("/1",StringComparison.Ordinal)?1:0):1;
                if(initial>site.Capacity)throw new InvalidOperationException("Insufficient inventory at "+site.Name);
                for(int j=0;j<initial;j++)
                {
                    if ((apartment || site.Name.StartsWith("Home ",StringComparison.Ordinal)) &&
                        householdsPercent < 100 && inventory.Next(100) >= householdsPercent) continue;
                    int bay=j;
                    if(garage)
                    {
                        bay=tripClock.Next(bays.Length);
                        while(bays[bay]!=null)bay=(bay+1)%bays.Length;
                    }
                    var visit=new ParkingVisit
                    {
                        Car=CreateParkedDriver(), Site=site, Bay=bay, Home=downtown || garage || !apartment && site.Kind==FacilityKind.Lot ? null:site,
                        Position=site.Bay(bay), Heading=site.Facing(bay),
                        Due=600+tripClock.Next(1,Math.Max(2,windowSeconds*20))+(garage&&!garageWave?dwellTicks:0)
                    };
                    visits.Add(visit); bays[bay]=visit;
                }
            }
            visits.Sort((a,b)=>a.Due.CompareTo(b.Due));
        }

        public void DisplaceVisit(ParkingVisit v,Vector3 pos,Vector3 heading)
        {
            if (v.Phase==VisitPhase.OnRoad)return;
            v.Phase=VisitPhase.Displaced; v.Position=pos; v.Heading=heading;
            movingVisits.Remove(v);
            CancelDeparture(v.Car);
            if(v.Goal!=null && spaces[v.Goal][v.Reserved]==v)spaces[v.Goal][v.Reserved]=null;
            v.Goal=null;
        }

        private bool ReserveVisit(ParkingVisit v)
        {
            if (v.Goal!=null) return true;
            var sites=Network.Facilities;
            if (v.Home==null) return true; // visitor leaving the city through a real gate
            // Use the five central decks for most household trips. In the other direction
            // only the driver's own registered bay can receive it.
            int dice=tripClock.Next(100);
            int start=dice<48 ? tripClock.Next(5) : dice<76 ? 5+tripClock.Next(Math.Max(1,Array.FindLastIndex(sites,f=>f.Name.StartsWith("Crown ",StringComparison.Ordinal))-4)) : tripClock.Next(sites.Length);
            // Bias the first choice only. A full destination still requires
            // an actual alternative stall before the household may leave.
            if (v.Site == v.Home && preferredShare > 0 && tripClock.Next(100) < preferredShare)
                start = preferredDestinations[tripClock.Next(preferredDestinations.Length)];
            for(int i=0;i<sites.Length;i++)
            {
                var goal=sites[(start+i)%sites.Length];
                if(v.Site==v.Home && goal.Name.StartsWith("Apartment ",StringComparison.Ordinal)) continue;
                if (v.Site==v.Home ? goal.Kind is not (FacilityKind.Garage or FacilityKind.Lot) && !goal.Name.StartsWith("Crown ",StringComparison.Ordinal) : goal!=v.Home)
                    continue;
                var slots=spaces[goal];
                int index=Array.FindIndex(slots,item=>item==null);
                if(index<0){FullDiversions++; continue;}
                slots[index]=v; v.Goal=goal; v.Reserved=index;
                return true;
            }
            return false;
        }

        private void ParkingPath(ParkingVisit v,bool inbound)
        {
            v.Cursor=0;v.Path.Clear();v.Speed=0;
            var f=v.Site;
            void Point(float x,float z,int level=0,bool reverse=false) => v.Path.Add((f.World(x,z,level),reverse));
            if(f.Kind==FacilityKind.Parallel)
            {
                if(inbound)
                {
                    v.Attempts=1+(v.Car.Id%5==0 ? 2:v.Car.Id%3==0 ? 1:0);
                    if(v.Attempts>1)RetryParks++;
                    for(int i=1;i<v.Attempts;i++)
                    {
                        Point(-2,1,0,true);Point(-4,1.65f,0,true);Point(-1,.35f);
                    }
                    Point(-2,1.2f,0,true);Point(-4,2.88f,0,true);Point(-6,3.15f,0,true);
                }
                else {Point(-4,2.9f); Point(-1,.75f); Point(0,0);}
                return;
            }
            if(f.Kind==FacilityKind.Angled)
            {
                if(inbound){Point(-.6f,2.9f);Point(1.5f,5);}
                else {Point(-.6f,2.9f,0,true);Point(-2.5f,.85f,0,true);Point(0,0);}
                return;
            }
            if(f.Kind==FacilityKind.Driveway)
            {
                if(inbound){Point(0,4,0,true); Point(0,8,0,true);v.Path.Add((f.Bay(0),true));}
                else {Point(0,6);Point(0,3);Point(0,0);}
                return;
            }
            int floor=v.Bay/f.PerFloor;
            var stall = f.Stall(v.Bay % f.PerFloor);
            const float up = ParkingFacility.UpRamp, down = ParkingFacility.DownRamp;
            const float cross = ParkingFacility.RearAisle;
            float aisle = stall.z > 75 ? cross : stall.z < 50 ? 38 : 64;
            if (inbound)
            {
                Point(0,7); Point(0,22);
                for (int i=0; i<floor; i++)
                {
                    Point(0,up-6,i); Point(4,up,i); Point(10,up,i);
                    Point(58,up,i+1); Point(64,up,i+1); Point(68,up-4,i+1);
                    if (i+1 == floor && stall.wall > 0) break;
                    Point(68,cross+4,i+1); Point(64,cross,i+1);
                    if (i+1 == floor && stall.z == 86) break;
                    Point(4,cross,i+1); Point(0,cross-3,i+1);
                }
                if (stall.wall != 0)
                {
                    if (floor == 0 && stall.wall > 0)
                    {
                        Point(0,34); Point(4,38); Point(64,38); Point(68,38);
                    }
                    Point(stall.wall < 0 ? 0 : 68, stall.z, floor);
                }
                else
                {
                    if (floor == 0 || stall.z != 86)
                    {
                        Point(0,aisle+(floor==0?-5:5),floor); Point(4,aisle,floor);
                    }
                    Point(stall.x,aisle,floor);
                }
                v.Path.Add((f.Bay(v.Bay),false));
            }
            else
            {
                if (stall.wall != 0)
                    Point(stall.wall < 0 ? 0 : 68, stall.z, floor, true);
                else Point(stall.x,aisle,floor,true);
                if (stall.wall <= 0)
                {
                    if (stall.wall < 0) Point(0,aisle,floor);
                    Point(64,aisle,floor);
                }
                for (int i=floor; i>0; i--)
                {
                    Point(68,down-4,i); Point(64,down,i); Point(58,down,i);
                    Point(10,down,i-1); Point(4,down,i-1); Point(0,down-4,i-1);
                    Point(0,cross+4,i-1); Point(4,cross,i-1); Point(64,cross,i-1);
                }
                if (floor > 0 || stall.wall <= 0) Point(68,(floor > 0 ? cross : aisle)-4);
                Point(68,8); Point(68,3); Point(68,0);
            }
        }

        private bool ClearParking(ParkingVisit v,Vector3 next)
        {
            foreach(var other in movingVisits)
            {
                if(other==v || other.Site!=v.Site) continue;
                var d=other.Position-next;
                if(Math.Abs(d.Y)>2.3f || d.LengthSquared()>32)continue;
                if(d.LengthSquared()<Vector3.DistanceSquared(other.Position,v.Position))return false;
            }
            foreach(var p in PhysicalFootprints)
            {
                var d=p.Position-next;
                if(Math.Abs(d.Y)<2 && d.LengthSquared()<24 && d.LengthSquared()<Vector3.DistanceSquared(p.Position,v.Position))
                    return false;
            }
            return true;
        }

        private bool RoadGap(ParkingVisit v)
        {
            var site=v.Site;
            var id=site.Approach.Id;
            float at=site.ExitAlong;
            foreach(var other in occupancy[id])
            {
                float d=Station(other,id)-at;
                if (!DepartureSpace(v.Car, other, d)) return false;
            }
            foreach(var obstacle in obstructions[id])
                if(obstacle.End>at-9 && obstacle.Start<at+7)return false;
            return true;
        }

        private void StepVisits()
        {
            if (visits.Count==0)return;
            QueuedAtExit=0;
            // Arrival holds are individual stopping distances, not phantom stopped cars.
            foreach(var v in visits)
            {
                if(v.Phase==VisitPhase.OnRoad)
                {
                    var car=v.Car;
                    car.ParkingLimit = float.PositiveInfinity;
                    if (v.Goal == null || car.InJunction || car.Lane != v.Goal.Approach.Id) continue;
                    // A lateral move or recovery can put us beyond the driveway.
                    // Leave the reservation live and circle back via MaintainRoute.
                    if (car.Along > v.Goal.EntryAlong) continue;
                    car.ParkingLimit = v.Goal.EntryAlong;
                    if(car.Speed>.15f || Math.Abs(car.Along-car.ParkingLimit)>.25f)continue;
                    bool blocked=false;
                    foreach(var other in movingVisits)
                    {
                        if(other.Site!=v.Goal)continue;
                        // An occupied exit court must not close the entrance. Admit
                        // the next arrival once the preceding rear clears the throat.
                        if(other.Phase==VisitPhase.Entering &&
                            Vector3.DistanceSquared(other.Position,v.Goal.Origin)<100)
                        {blocked=true;break;}
                    }
                    if(blocked || !RetireToParking(car))continue;
                    car.ParkingLimit=float.PositiveInfinity;
                    drivingVisits.Remove(car);
                    v.Site=v.Goal;v.Bay=v.Reserved;v.Goal=null;
                    v.Position=v.Site.World(0,0);v.Heading=v.Site.Forward;
                    v.Phase=VisitPhase.Entering; v.Car.Indicator=1;
                    ParkingPath(v,true);
                    movingVisits.Add(v);
                }
                else if(v.Phase==VisitPhase.Dwelling && Tick>=v.Due && Target>0)
                {
                    v.Due=Tick+12+(v.Car.Id%11);
                    if(!ReserveVisit(v))continue;
                    // Keep later drivers in their bays until there is aisle space.
                    int moving=0;
                    foreach(var other in movingVisits)if(other.Site==v.Site)moving++;
                    if(moving>=10)continue;
                    bool claimed=false;
                    foreach(var other in movingVisits)
                    {
                        if(other.Site!=v.Site)continue;
                        if(other.Phase==VisitPhase.Entering || other.Cursor<2){claimed=true;break;}
                        // Give a descending car the shared east aisle before a new
                        // release from that floor can trap it at the landing.
                        float y=v.Position.Y;
                        if(other.Position.Y>y-2 && other.Bay/v.Site.PerFloor!=v.Bay/v.Site.PerFloor)
                        {claimed=true;break;}
                    }
                    if(claimed)continue;
                    ParkingPath(v,false);
                    if(!ClearParking(v,v.Path[0].at))continue;
                    if(v.Site.Kind is FacilityKind.Garage or FacilityKind.Lot)
                    {
                        bool blocked=false;
                        foreach(var m in movingVisits)
                        {
                            if(m.Site!=v.Site || Math.Abs(m.Position.Y-v.Position.Y)>2.2f)continue;
                            float lateral=Vector3.Dot(m.Position-v.Site.Origin,v.Site.Into);
                            if(lateral>26 && (m.Bay/v.Site.PerFloor!=v.Bay/v.Site.PerFloor ||
                                (m.Bay/v.Site.PerFloor==0 || lateral<73))){blocked=true;break;}
                        }
                        if(blocked)continue;
                    }
                    v.Phase=VisitPhase.Leaving;v.Car.Indicator=-1;
                    movingVisits.Add(v);
                }
            }
            for(int index=movingVisits.Count-1;index>=0;index--)
            {
                var v=movingVisits[index];
                var site=v.Site;
                bool inbound=v.Phase==VisitPhase.Entering;
                if(inbound && v.Cursor==1 && (site.Kind==FacilityKind.Garage || site.Kind==FacilityKind.Lot))
                {
                    bool waitForAisle=false;
                    foreach(var other in movingVisits)
                    {
                        if(other.Site!=site || other==v || other.Phase==VisitPhase.Entering)continue;
                        // Cars already in the outbound court are completely clear of
                        // the aisles. Drain other cross traffic before driving in.
                        if(Vector3.Dot(other.Position-site.Origin,site.Into)>26)
                        {waitForAisle=true;break;}
                    }
                    if(waitForAisle)continue;
                }
                if(v.Cursor<v.Path.Count)
                {
                    var (point,reverse)=v.Path[v.Cursor];
                    Vector3 delta=point-v.Position;
                    float distance=delta.Length();
                    if(distance<.001f){v.Cursor++;continue;}
                    if(!inbound && v.Phase==VisitPhase.Leaving && Vector3.Dot(point-site.Origin,site.Into)<5)
                    {
                        if(!RoadGap(v)){QueuedAtExit++;continue;}
                        if(!RequestDeparture(v.Car,site.Approach.Id))continue;
                        v.Phase=VisitPhase.Departing;
                    }
                    if(v.Pause>0){v.Pause--;continue;}
                    v.Speed=Math.Min(v.Speed+.1f,reverse?1.4f:4.5f);
                    Vector3 next=v.Position+delta*Math.Min(1,v.Speed*Dt/distance);
                    if(!ClearParking(v,next)){v.Speed=0;continue;}
                    var target=Vector3.Normalize(delta)*(reverse?-1:1);
                    v.Heading=Vector3.Normalize(Vector3.Lerp(v.Heading,target,.17f));
                    v.Position=next;
                    if(Vector3.DistanceSquared(next,point)<.0001f)
                    {
                        v.Cursor++;
                        if(v.Cursor<v.Path.Count && v.Path[v.Cursor].reverse!=reverse){v.Pause=10;v.Speed=0;}
                    }
                    continue;
                }
                if(inbound)
                {
                    v.Car.Indicator=0; v.Phase=VisitPhase.Dwelling;v.Position=site.Bay(v.Bay);v.Heading=site.Facing(v.Bay);
                    v.Due=Tick+dwellTicks+tripClock.Next(600);
                    FacilityArrivals++;
                    if(v.Site==v.Home)ReturnedHome++;
                }
                else
                {
                    int destination=v.Goal?.Approach.To ?? Network.Trips.Gateways[v.Car.Id%Network.Trips.Gateways.Length].Outbound;
                    if(!TryDepartParking(v.Car,site.Approach.Id,site.ExitAlong,destination,0,v.Goal?.Approach))
                    {QueuedAtExit++;continue;}
                    spaces[site][v.Bay]=null;
                    v.Phase=VisitPhase.OnRoad; v.Trips++; FacilityExits++;
                    if(v.Goal!=null)drivingVisits.Add(v.Car,v);
                }
                movingVisits.RemoveAt(index);
            }
            foreach(var v in movingVisits)
            {
                // A car waiting in its parallel bay is clear of the traffic lane.
                // Only a committed pull-out or active arrival occupies pavement.
                if(v.Phase==VisitPhase.Leaving || Vector3.Dot(v.Position-v.Site.Origin,v.Site.Into)>2.65f)continue;
                float at=v.Phase==VisitPhase.Entering ? v.Site.EntryAlong : v.Site.ExitAlong;
                obstructions[v.Site.Approach.Id].Add(new Obstacle(v.Site.Approach.Id,at-6.5f,at+4,0,alignedCenter:at));
            }
        }
    }
}
