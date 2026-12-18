using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public enum FacilityKind { Garage, Driveway, Parallel, Angled, Lot }

    public sealed class ParkingFacility
    {
        public readonly string Name;
        public readonly Lane Approach;
        public readonly int Floors, PerFloor;
        public int Capacity => Floors * PerFloor;
        public readonly FacilityKind Kind;
        public readonly Vector3 Forward, Into, Origin;
        public readonly float EntryAlong, ExitAlong;

        public ParkingFacility(string name,Lane approach,int floors,int bays,FacilityKind kind,float entry)
        {
            Name=name; Approach=approach; Floors=floors; PerFloor=bays; Kind=kind;
            EntryAlong=entry;
            ExitAlong=entry+(kind is FacilityKind.Garage or FacilityKind.Lot ? 68 : 0);
            Origin=approach.At(entry,out var forward)+Vector3.UnitY*City.RoadHeight;
            Forward=Vector3.Normalize(new Vector3(forward.X,0,forward.Z));
            Into=Vector3.Cross(Vector3.UnitY,Forward);
        }

        // The curb follows road grade. Ease the approach apron to a level inside slab.
        public Vector3 World(float x,float z,int floor=0)
        {
            Vector3 p=Origin+x*Forward+z*Into;
            float road=Approach.At(Math.Clamp(EntryAlong+x,0,Approach.Length),out _).Y+City.RoadHeight;
            float level=Origin.Y+.35f+3.6f*floor;
            p.Y=road+(level-road)*Math.Clamp((z-5)/16,0,1);
            return p;
        }

        // Align the garage with the bay and keep the house footprint clear
        // of the parking reservation (17 m deep from the lane centre).
        public const float HouseRadius = 7;
        public Vector3 HouseCenter => World(2.65f, 17 + HouseRadius + .1f);

        public const int MiddleBays = 5 * 17;
        public const int WallBays = 18;
        public const int GarageBays = MiddleBays + 2 * WallBays;
        public const float UpRamp = 104, DownRamp = 96, RearAisle = 79;

        // One local layout for parking reservations, striping and driver paths.
        public (float x, float z, int wall) Stall(int place)
        {
            if (place < MiddleBays)
                return (10 + 3 * (place % 17), (place / 17) switch { 0 => 31, 1 => 45, 2 => 57, 3 => 71, _ => 86 }, 0);
            int wall = place < MiddleBays + WallBays ? -1 : 1;
            return (wall < 0 ? -8.4f : 76.4f, 27 + 3 * ((place - MiddleBays) % WallBays), wall);
        }

        public Vector3 Bay(int index)
        {
            if((uint)index>=Capacity)throw new ArgumentOutOfRangeException(nameof(index));
            if(Kind==FacilityKind.Driveway)return World(0,12);
            if(Kind==FacilityKind.Parallel)return World(-6,3.15f);
            if(Kind==FacilityKind.Angled)return World(1.5f,5);
            var stall = Stall(index % PerFloor);
            return World(stall.x, stall.z, index / PerFloor);
        }

        public Vector3 Facing(int index) => Kind switch
        {
            FacilityKind.Driveway => -Into,
            FacilityKind.Parallel => Forward,
            FacilityKind.Angled => Vector3.Normalize(Into+Forward),
            FacilityKind.Garage when index % PerFloor >= MiddleBays => Stall(index % PerFloor).wall * Forward,
            FacilityKind.Garage when index % PerFloor >= 4 * 17 => Into,
            _ => index%PerFloor/17%2==0 ? -Into : Into
        };

        public bool Contains(Vector3 at,float radius)
        {
            var d=at-Origin;
            float x=Vector3.Dot(d,Forward), z=Vector3.Dot(d,Into);
            bool large=Kind is FacilityKind.Garage or FacilityKind.Lot;
            return x>=-13-radius && x<=(large?81:9)+radius && z>=-radius && z<=(large?110:17)+radius;
        }
    }

    public sealed partial class RoadNetwork
    {
        // Footprints in the same SW survey frame as the district ports.
        private static readonly (int e, int n, int w, int h)[] civicParcels =
        {
            (9330,2700,84,94), (4620,7640,93,94), (4370,7360,78,100),
            (7670,960,134,106), (2130,9140,190,112), (3120,7070,174,212),
            (1205,2310,66,74), (6100,6920,65,110), (5095,6100,75,75),
            (8520,2540,85,128), (8070,1960,187,86), (8340,2210,48,60),
            (4440,2410,92,108), (5790,3370,182,102), (9060,6860,78,90),
            (1720,8490,108,84), (4080,7260,43,45), (9590,2450,42,42),
            (3200,2910,55,52), (1260,1690,130,568), (1970,4490,157,70)
        };

        public static bool CivicParcel(Vector3 p, float radius)
        {
            foreach (var (e, n, w, h) in civicParcels)
                if (Math.Abs(p.X + 6000 - e) < w + radius && Math.Abs(p.Z + 5000 - n) < h + radius) return true;
            return false;
        }

        public ParkingFacility[] Facilities { get; private set; }=Array.Empty<ParkingFacility>();
        internal void BuildFacilities(City city)
        {
            BindOneWay(city);
            var result=new List<ParkingFacility>();
            void Add(string name,int e,int n,string road,int floors,int capacity,FacilityKind kind=FacilityKind.Garage)
            {
                int node=Array.FindIndex(Nodes,p=>Math.Abs(p.X+6000-e)<.5f && Math.Abs(p.Z+5000-n)<.5f);
                int id=Outgoing[node].Where(i=>Lanes[i].Name==road).OrderByDescending(i=>Lanes[i].Side).First();
                Lane lane=Lanes[id];
                if(lane.Length<124)throw new InvalidOperationException($"Short {name} frontage: {lane.Length}");
                result.Add(new ParkingFacility(name,lane,floors,capacity,kind,(lane.Length-68)*.5f));
            }
            Add("G1 Arena",4400,6200,"Gate",4,ParkingFacility.GarageBays);
            Add("G2 Market",4800,6700,"Bee",4,ParkingFacility.GarageBays);
            Add("G3 Civic",5200,6200,"Bay",5,ParkingFacility.GarageBays);
            Add("G4 Fin",5600,6700,"Oak",4,ParkingFacility.GarageBays);
            Add("G5 Dock",6000,5800,"Dock",4,ParkingFacility.GarageBays);
            foreach (var lane in Lanes)
            {
                if(lane.Side!=0 || lane.Length<125 || lane.ChicaneCenter>=0)continue;
                if(city.Streets[lane.Road].CurbBays)
                {
                    var side=lane.Name=="Market" && Nodes[lane.To].X>Nodes[lane.From].X ?
                        FacilityKind.Angled : FacilityKind.Parallel;
                    // Never cut the work throat or a garage court with a second reservation.
                    if(lane.Name=="Market" && Math.Abs(lane.Points[0].X+500)<220) continue;
                    for(int i=0;i<3;i++)
                        result.Add(new ParkingFacility($"Crown {lane.Id}/{i}",lane,1,1,side,lane.Length*.5f+16*(i-1)));
                    continue;
                }
                if(lane.Class!=RoadClass.Local)continue;
                var street=city.Streets[lane.Road];
                var district=city.LandUse(lane.Points[0].X,lane.Points[0].Z);
                if(district!=City.District.Residential)continue;
                var kind=street.HasParking ? FacilityKind.Parallel : FacilityKind.Driveway;
                result.Add(new ParkingFacility($"Home {lane.Id}",lane,1,1,kind,lane.Length*.5f));
            }
            AddVenueFacilities(result);
            // A perpendicular street can face the side of an apartment court
            // or school. Never schedule a household where its house cannot go.
            var courts = result.Where(f => f.Kind is FacilityKind.Lot or FacilityKind.Garage).ToArray();
            result.RemoveAll(f => f.Kind == FacilityKind.Driveway &&
                (CivicParcel(f.HouseCenter, ParkingFacility.HouseRadius) ||
                 courts.Any(other => other.Contains(f.HouseCenter, ParkingFacility.HouseRadius))));
            Facilities=result.ToArray();
        }
    }
}
