using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class RegionalTrips
    {
        public bool Breakwater { get; internal set; }
        public IReadOnlyDictionary<string, int> Places { get; internal set; }
    }

    public sealed partial class RoadNetwork
    {
        public bool IsBreakwater => Trips?.Breakwater == true;
    }

    public sealed partial class City
    {
        public bool IsBreakwater => Trips?.Breakwater == true;

        public static City Breakwater(int seed = DefaultWorldSeed, float frontage = 1)
        {
            var city = new City
            {
                WorldSeed = seed, WorldHalfSize = 6000, Terrain = new RegionalTerrain(seed) { Breakwater = true },
                FrontageDensity = Math.Clamp(frontage, .25f, 1.5f),
                Trips = new RegionalTrips { Breakwater = true, DiamondSignals = new(), RavineApproaches = Array.Empty<int>() }
            };
            new BreakwaterPlan(city).Build();
            foreach (var road in city.Streets) city.Terrain.FitRoad(road);
            return city;
        }

        // District ports use survey metres from the SW corner. Only shared ports connect.
        // A geometric crossing between levels never creates a turn implicitly.
        private sealed partial class BreakwaterPlan
        {
            private readonly City city;
            private readonly Dictionary<(int e, int n), int> ports = new();
            private readonly Dictionary<string, int> places = new();
            private readonly Dictionary<Street, StreetTreatment> treatments = new();
            private readonly Dictionary<int, int> exits = new();
            private readonly HashSet<(int,int)> edges = new();

            public BreakwaterPlan(City city) => this.city = city;

            private int At(int e, int n, float? level = null, Control control = Control.Yield)
            {
                if (ports.TryGetValue((e,n), out int existing))
                {
                    if (control == Control.Signal) city.Controls[existing] = control;
                    if (level.HasValue && Math.Abs(city.Nodes[existing].Y-level.Value) > .1f)
                        throw new InvalidOperationException($"Conflicting elevation at {e},{n}");
                    return existing;
                }
                int id = city.Nodes.Count;
                ports.Add((e,n),id);
                city.Nodes.Add(new Vector3(e-6000, level ?? BreakwaterLand.Height(e-6000,n-5000), n-5000));
                city.Controls.Add(control);
                return id;
            }

            private int Site(string key, int e, int n)
            {
                int id = ports[(e,n)];
                places.Add(key,id);
                return id;
            }

            private void Link(string name, int a, int b, int lanes = 1, int speed = 40,
                RoadClass kind = RoadClass.Collector, bool one = false, StreetTreatment treatment = StreetTreatment.None,
                bool bridge = false, float bend = 0)
            {
                if (a == b || !edges.Add((Math.Min(a,b),Math.Max(a,b))))
                    throw new InvalidOperationException($"Duplicate street {name} {a}-{b}");
                var start = city.Nodes[a]; var end = city.Nodes[b];
                int count = Math.Max(8,(int)(Vector3.Distance(start,end)/5));
                var normal = Vector3.Normalize(Vector3.Cross(Vector3.UnitY,end-start));
                var path = new Vector3[count+1];
                for (int i=0; i<=count; i++)
                {
                    float t = i/(float)count;
                    path[i] = Vector3.Lerp(start,end,t) + normal*(bend*MathF.Sin(MathF.PI*t));
                }
                city.Road(a,b,speed/3.6f,lanes,oneWay:one,roadClass:kind,name:name);
                var road = city.Streets[^1];
                road.Structure = bridge;
                road.Alignment = path;
                if (treatment != StreetTreatment.None) treatments.Add(road,treatment);
            }

            private void Route(string name, int lanes, int speed, params int[] nodes)
            {
                for (int i=1; i<nodes.Length; i++)
                    Link(name,nodes[i-1],nodes[i],lanes,speed,lanes>1 ? RoadClass.Arterial : RoadClass.Collector);
            }

            public void Build()
            {
                void Exit(int k,int e,int n,float y) => exits.Add(k,At(e,n,y,Control.Signal));
                Exit(1,10250,3000,33); Exit(2,10250,7150,58); Exit(3,8280,8350,51);
                Exit(4,5450,8350,49); Exit(5,3060,8420,38); Exit(6,3450,3000,16);
                Exit(7,4860,1850,14); Exit(8,7450,1850,27); Exit(9,6500,6450,79);
                Exit(10,5070,4130,19); Exit(11,6500,3000,20);
                foreach (var exit in exits) places.Add("exit/"+exit.Key,exit.Value);
                Crown();
                Basin();
                Juniper();
                North();
                West();
                var trips = city.Trips;
                trips.Places = places;
                int[] Group(string prefix) => places.Where(p=>p.Key.StartsWith(prefix,StringComparison.Ordinal)).Select(p=>p.Value).ToArray();
                trips.Residential = Group("home/");
                trips.Employment = Group("job/");
                trips.Shops = Group("visit/");
                trips.Freight = Group("cargo/");
                city.StreetWorks = new StreetWorks(treatments);
                city.BuildBreakwaterFreeways(trips,exits);
                trips.Movements = trips.Movements.Concat(new[] {
                    new RegionalMovement("Juniper to Crown",city.Home,city.Work),
                    new RegionalMovement("Oaks to Airfield",places["home/oaks"],places["job/terminal"]),
                    new RegionalMovement("Yard to Summit",places["cargo/yard"],places["job/summit"])
                }).ToArray();
            }
        }
    }
}
