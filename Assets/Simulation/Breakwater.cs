using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class RegionalTrips
    {
        public bool Breakwater { get; internal set; }
        internal int[] EastSignals;
        internal int WashInterchange = -1;
        public IReadOnlyDictionary<string, int> Places { get; internal set; }
    }

    public sealed partial class RoadNetwork
    {
        public bool IsBreakwater => Trips?.Breakwater == true;
    }

    public sealed partial class City
    {
        public bool IsBreakwater => Trips?.Breakwater == true;
        public IReadOnlyList<(Vector3 Center,float Radius)> Roundabouts => circles;
        private readonly List<(Vector3 Center,float Radius)> circles = new();

        private Street drawbridgeStreet;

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
                if (name is "Milk" or "West" or "Produce" or "Dock Lane" && start.Z < -1450 && end.Z > -1450)
                {
                    for (int i=1;i<count;i++)
                    {
                        float z=path[i].Z;
                        float target=z < -1450 ? start.Y : end.Y;
                        float limit=z < -1450 ? start.Z : end.Z;
                        float t=Math.Clamp((Math.Abs(z+1450)-18)/(Math.Abs(limit+1450)-18),0,1);
                        path[i].Y=13+(target-13)*t;
                    }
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

            private void Circle(string name,int centerNode,float radius,int lanes)
            {
                var center=city.Nodes[centerNode];
                var arms=city.Streets.Where(r=>r.From==centerNode || r.To==centerNode).Select(r=>
                {
                    var dir = r.Class == RoadClass.Ramp && r.From == centerNode ? r.Alignment[1] - center :
                        city.Nodes[r.From==centerNode ? r.To:r.From]-center;
                    return (road:r,angle:MathF.Atan2(dir.Z,dir.X));
                }).OrderBy(p=>p.angle).ToArray();
                Vector3 Point(float angle) => center + new Vector3(MathF.Cos(angle)*radius,0,MathF.Sin(angle)*radius);
                var ring=new int[arms.Length];
                for(int i=0;i<arms.Length;i++)
                {
                    var (road,angle)=arms[i];
                    if(i==0)
                    {
                        ring[i]=centerNode; city.Nodes[centerNode]=Point(angle);
                        city.Controls[centerNode]=Control.Roundabout;
                    }
                    else
                    {
                        ring[i]=city.Nodes.Count;
                        city.Nodes.Add(Point(angle)); city.Controls.Add(Control.Roundabout);
                    }
                    if(road.From==centerNode) road.From=ring[i]; else road.To=ring[i];
                    if (road.Class == RoadClass.Ramp && road.From == ring[i])
                    {
                        // Keep the flyover profile and crossing clearance beyond the approach.
                        road.Alignment = road.Alignment.SkipWhile(p => Vector3.Distance(p,center) < radius + 3)
                            .Prepend(city.Nodes[ring[i]]).ToArray();
                        int move = Array.FindIndex(city.Trips.Movements, m => m.From == centerNode && m.To == road.To);
                        city.Trips.Movements[move] = new RegionalMovement(road.Name,ring[i],road.To);
                        continue;
                    }
                    for(int j=0;j<road.Alignment.Length;j++)
                        road.Alignment[j]=Vector3.Lerp(city.Nodes[road.From],city.Nodes[road.To],j/(float)(road.Alignment.Length-1));
                }
                for(int i=0;i<arms.Length;i++)
                {
                    int next=(i+1)%arms.Length;
                    Link(name,ring[i],ring[next],lanes,lanes==1?25:35,RoadClass.Circulating,true);
                    var road=city.Streets[^1];
                    float start=arms[i].angle, end=arms[next].angle+(next==0 ? 2*MathF.PI:0);
                    int segments=Math.Max(16,(int)((end-start)*radius/2));
                    road.Alignment=Enumerable.Range(0,segments+1).Select(k=>Point(start+(end-start)*k/segments)).ToArray();
                }
                city.circles.Add((center,radius-lanes*1.75f-1.2f));
            }

            // Run after all splits and roundabouts so a bend, a lane drop or
            // two halves of one divided road cannot masquerade as a crossing.
            private void ControlMultilaneJunctions()
            {
                var arms = city.Streets.SelectMany(s => new[] { (node: s.From, street: s), (node: s.To, street: s) })
                    .ToLookup(arm => arm.node, arm => arm.street);
                foreach (var junction in arms)
                {
                    int node = junction.Key;
                    if (city.Controls[node] != Control.Yield || !junction.Any(s => s.Lanes >= 2) ||
                        junction.Select(s => s.From == node ? s.To : s.From).Distinct().Count() < 3) continue;

                    // A lone side street stops at a continuous two-way arterial.
                    // Crossing traffic or competing main roads get signals.
                    var main = junction.Where(s => s.Class == RoadClass.Arterial && s.Lanes >= 2 && !s.OneWay).ToArray();
                    bool sideStop = junction.Count() == 3 && main.Length == 2 && main[0].Name == main[1].Name &&
                        junction.Any(s => s.Class != RoadClass.Arterial && s.Lanes == 1);
                    city.Controls[node] = sideStop ? Control.Priority : Control.Signal;
                }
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
                AddCivicSites();
                Circle("Oaks Circle",At(4480,7980),31,1);
                Circle("Layover Circle",At(4080,2520),53,2);
                RailOverpasses();
                // Dairy deliveries climb to Field via the north bank. Keep the
                // farm gate upstream of the split and the two expressways above it.
                Route("Creamery",1,50,At(8950,5880),At(8360,5910,28));
                Link("Creamery",At(8360,5910),At(7930,5940,32),speed:50,bridge:true);
                Route("Creamery",1,50,At(7930,5940),At(7450,5960,38),At(6680,5980,59),At(6000,6000));
                Site("job/creamery",8360,5910);
                var trips = city.Trips;
                trips.Places = places;
                trips.WashInterchange = exits[10];
                int[] Group(string prefix) => places.Where(p=>p.Key.StartsWith(prefix,StringComparison.Ordinal)).Select(p=>p.Value).ToArray();
                Site("meadowbrook/ramp",8650,1020);
                trips.Employment = Group("job/");
                trips.Shops = Group("visit/");
                trips.Freight = Group("cargo/");
                city.StreetWorks = new StreetWorks(treatments);
                city.BuildBreakwaterFreeways(trips,exits);
                Meadowbrook();
                Circle("Ranch Circle", At(8650,1020), 60, 1);
                ControlMultilaneJunctions();
                places["meadowbrook/ramp"] = city.Streets.Single(r => r.Name == "Meadowbrook approach").From;
                trips.Residential = Group("home/");
                trips.Movements = trips.Movements.Concat(new[] {
                    new RegionalMovement("Juniper to Crown",city.Home,city.Work),
                    new RegionalMovement("Oaks to Airfield",places["home/oaks"],places["job/terminal"]),
                    new RegionalMovement("Yard to Summit",places["cargo/yard"],places["job/summit"])
                }).ToArray();
            }
        }
    }
}
