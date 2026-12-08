using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class RegionalTrips
    {
        public int[] Residential, Employment, Freight, Shops;
        public (int Inbound, int Outbound)[] Gateways;
        public (int Exit, int Entrance) StackTransfer;
        public RegionalMovement[] Movements;
        public Dictionary<int, int> DiamondSignals;
    }

    public readonly struct RegionalMovement
    {
        public readonly string Name;
        public readonly int From, To;
        public readonly bool Through;
        public readonly int[] Via;

        public RegionalMovement(string name, int from, int to, bool through = false, int[] via = null)
        {
            Name = name;
            From = from;
            To = to;
            Through = through;
            Via = via;
        }
    }

    public sealed partial class City
    {
        public bool IsFreewayRevolution => Terrain != null;

        private static readonly (string Name, float X, float Z, float Radius)[] RegionalReserves =
        {
            ("Future shopping", 1280, -1630, 155), ("Future airfield", 2360, -2460, 265)
        };

        public IEnumerable<(string Name, float X, float Z, float Radius)> DevelopmentReserves =>
            IsFreewayRevolution ? RegionalReserves : ReservedSites;

        public District LandUse(float x, float z)
        {
            if (!IsFreewayRevolution) return DistrictAt(x, z);
            bool Within(float cx, float cz, float width, float depth) =>
                (x - cx) * (x - cx) / (width * width) + (z - cz) * (z - cz) / (depth * depth) < 1;
            if (Within(1930, 1110, 740, 700)) return District.Downtown;
            if (Within(-590, -2070, 840, 530) || Within(2510, -665, 620, 510)) return District.Industrial;
            if (Within(-2030, -1070, 240, 235) || Within(-1090, -767, 230, 170) ||
                Within(1160, -930, 440, 540)) return District.Commercial;
            if (Within(-2310, -1510, 1100, 1010) || Within(-1210, -810, 650, 555) ||
                Within(1070, -1680, 780, 660)) return District.Residential;
            if (Within(-1930, 1780, 1320, 1080) || Within(0, 450, 305, 1130)) return District.Recreation;
            return District.Rural;
        }

        public static City FreewayRevolution(int seed = DefaultWorldSeed, float frontage = 1)
        {
            var city = new City
            {
                Terrain = new RegionalTerrain(seed), WorldHalfSize = RegionalTerrain.HalfSize,
                WorldSeed = seed, FrontageDensity = Math.Clamp(frontage, .25f, 1.5f)
            };
            new RegionalLayout(city, seed).Build();
            foreach (var road in city.Streets) city.Terrain.FitRoad(road);
            foreach (var road in city.Streets)
                if (!road.Structure && road.Alignment.Any(point => point.Y - city.GroundAt(point.X, point.Z) > 3.0f))
                    road.Structure = true;
            return city;
        }

        private sealed class RegionalLayout
        {
            private readonly City city;
            private readonly Random random;
            private readonly Dictionary<string, int> junctions = new();
            private (int Exit, int Entrance) stackTransfer;
            private readonly List<RegionalMovement> movements = new();
            private readonly List<(int Inbound, int Outbound)> gateways = new();
            private readonly Dictionary<int, int> diamondSignals = new();
            private const float HighwaySpeed = 90 / 3.6f;
            private const int CloverleafDistributorReach = 540;

            public RegionalLayout(City city, int seed)
            {
                this.city = city;
                random = new Random(seed);
            }

            // The reference drawing locates regional anchors. Roads, lanes, blocks, and ramps are sized in metres.
            private static Vector3 Map(float x, float y, float height = 0) =>
                new((x - 400) * 7.5f, height, (400 - y) * 7.5f);

            private int At(string name, float x, float y, Control control = Control.Priority, float? height = null)
            {
                var p = Map(x, y);
                int node = city.Junction(p.X, p.Z, control);
                if (height is float level) city.Nodes[node] = new Vector3(p.X, level, p.Z);
                junctions.Add(name, node);
                return node;
            }

            private int Node(Vector3 point, Control control)
            {
                city.Nodes.Add(point);
                city.Controls.Add(control);
                return city.Nodes.Count - 1;
            }

            private void Road(int from, int to, float speed, int lanes, RoadClass roadClass,
                Vector3[] line, bool oneWay = false, bool structure = false)
            {
                city.Road(from, to, speed, lanes, freeway: roadClass == RoadClass.Freeway,
                    oneWay: oneWay, roadClass: roadClass);
                var street = city.Streets[city.Streets.Count - 1];
                street.Alignment = line;
                street.Structure = structure;
                if (roadClass == RoadClass.Ramp && lanes == 1) street.Shoulder = 2.3f;
            }

            private static Vector3[] Cubic(Vector3 start, Vector3 c1, Vector3 c2, Vector3 finish)
            {
                float distance = Vector3.Distance(start, c1) + Vector3.Distance(c1, c2) +
                    Vector3.Distance(c2, finish);
                int count = Math.Max(12, (int)MathF.Ceiling(distance / 5));
                return Enumerable.Range(0, count + 1).Select(i =>
                {
                    float t = (float)i / count, u = 1 - t;
                    return start * (u * u * u) + c1 * (3 * u * u * t) +
                        c2 * (3 * u * t * t) + finish * (t * t * t);
                }).ToArray();
            }

            private void Surface(string[] stops, int lanes, RoadClass cls, float kmh)
            {
                for (int i = 1; i < stops.Length; i++)
                {
                    int from = junctions[stops[i - 1]], to = junctions[stops[i]];
                    var a = city.Nodes[from];
                    var b = city.Nodes[to];
                    var delta = b - a;
                    var points = Cubic(a, a + delta / 3, b - delta / 3, b);
                    if (stops[i] is "RidgeTurn" or "RidgeOverlook" or "Pasture")
                    {
                        var contour = Vector3.Normalize(new Vector3(delta.Z, 0, -delta.X)) *
                            Math.Min(82, new Vector2(delta.X, delta.Z).Length() * .17f);
                        var positive = Cubic(a, a + delta / 3 + contour, b - delta / 3 + contour, b);
                        var negative = Cubic(a, a + delta / 3 - contour, b - delta / 3 - contour, b);
                        float Earthwork(Vector3[] candidates) =>
                            candidates.Sum(p => Math.Abs(p.Y - city.Terrain.NaturalHeight(p.X, p.Z)));
                        points = Earthwork(positive) <= Earthwork(negative) ? positive : negative;
                    }
                    float distance = new Vector2(delta.X, delta.Z).Length();
                    float limit = cls == RoadClass.Local ? .095f : .061f;
                    float grade = delta.Y / Math.Max(1, distance - Math.Min(85, distance * .28f));
                    if (Math.Abs(grade) <= limit)
                    {
                        float transition = Math.Min(85, distance * .28f);
                        for (int j = 1; j < points.Length - 1; j++)
                        {
                            float along = (float)j / (points.Length - 1) * distance;
                            float rise = along < transition ? along * along / (2 * transition)
                                : along > distance - transition ? distance - transition -
                                    (distance - along) * (distance - along) / (2 * transition)
                                : along - transition / 2;
                            points[j].Y = a.Y + rise * grade;
                        }
                    }
                    if (stops[i - 1] == "RavineWest" && stops[i] == "D3")
                    {
                        var crossing = new Vector2(-413, -422);
                        for (int j = 1; j < points.Length - 1; j++)
                        {
                            float t = Math.Clamp(1 - Vector2.Distance(crossing,
                                new Vector2(points[j].X, points[j].Z)) / 92, 0, 1);
                            points[j].Y += 3.2f * t * t * (3 - 2 * t);
                        }
                    }
                    bool elevated = points.Any(p => p.Y - city.GroundAt(p.X, p.Z) > 3);
                    Road(from, to, kmh / 3.6f, lanes, cls, points, structure: elevated);
                }
            }

            private void Streets()
            {
                At("Home", 69, 606, Control.Yield); At("MesaLoop", 82, 628); At("MesaGate", 105, 626, Control.Stop);
                At("MesaShelf", 130, 600); At("MesaBend", 145, 543); At("WestCollector", 121, 484);
                At("Creekside", 206, 487); At("CreeksideShops", 255, 506);
                At("RavineWest", 304, 548, Control.Stop); At("RavineEast", 463, 568, Control.Signal);
                At("Midtown", 480, 512, Control.Stop); At("MidtownNorth", 545, 478);
                At("MidtownEast", 585, 490, Control.Signal); At("BenchWest", 585, 285, Control.Signal);
                At("BenchWestShops", 585, 248, Control.Stop); At("BenchNorth", 585, 207, Control.Signal);
                At("Work", 650, 248, Control.Stop); At("BenchCenter", 650, 287, Control.Signal);
                At("BenchCenterNorth", 650, 205, Control.Signal); At("BenchEast", 690, 287, Control.Signal);
                At("BenchEastShops", 690, 248, Control.Stop); At("BenchEastNorth", 690, 205, Control.Signal);
                At("SouthShelf", 127, 651); At("FreightWest", 227, 673, Control.Signal);
                At("FreightEast", 348, 631); At("SouthValley", 585, 568, Control.Signal);
                At("EastValley", 706, 555); At("Logistics", 707, 464, Control.Signal);
                At("LogisticsEast", 758, 461); At("LogisticsSouth", 768, 528);
                At("CrossValleyWest", 231, 401); At("RavineBridgeEast", 473, 419);
                At("BenchApproach", 564, 370, height: 45); At("WestFarm", 54, 406);
                At("NorthFields", 697, 107, height: 47); At("Pasture", 755, 691); At("Foothills", 718, 629);
                At("RidgeGate", 69, 291); At("RidgeTurn", 107, 230, height: 72); At("RidgeOverlook", 153, 177);
                At("D1", 75, 692, Control.Signal, 43); At("D2", 135, 396, Control.Signal, 37);
                At("D3", 350, 445, Control.Signal, 45); At("D4", 663, 163, Control.Signal, 50);
                At("D5", 680, 375, Control.Signal, 39);
                city.Home = junctions["Home"];
                city.Work = junctions["Work"];

                void Local(params string[] stops) => Surface(stops, 1, RoadClass.Local, 28);
                void Collector(params string[] stops) => Surface(stops, 1, RoadClass.Collector, 46);
                void Secondary(params string[] stops) => Surface(stops, 2, RoadClass.Arterial, 53);
                void Major(params string[] stops) => Surface(stops, 3, RoadClass.Arterial, 69);

                Local("Home", "MesaLoop", "MesaGate");
                Collector("MesaGate", "SouthShelf", "D1");
                Collector("MesaGate", "MesaShelf", "MesaBend", "WestCollector", "D2");
                Collector("WestCollector", "Creekside", "CreeksideShops", "RavineWest", "RavineEast");
                Collector("RavineEast", "Midtown", "MidtownNorth", "MidtownEast");
                Collector("D2", "WestFarm", "RidgeGate", "RidgeTurn", "RidgeOverlook");
                Major("D1", "FreightWest", "FreightEast", "RavineEast", "SouthValley",
                    "BenchCenter", "Work", "BenchCenterNorth", "D4", "NorthFields");
                Major("D2", "CrossValleyWest", "D3", "RavineBridgeEast", "BenchApproach",
                    "BenchWest", "BenchWestShops", "BenchNorth");
                Major("SouthValley", "EastValley", "Logistics", "D5", "BenchEast", "BenchEastShops", "BenchEastNorth");
                Secondary("FreightWest", "RavineWest", "D3");
                Secondary("Logistics", "LogisticsEast", "LogisticsSouth", "EastValley");
                Secondary("BenchApproach", "MidtownEast", "SouthValley");
                Secondary("BenchWest", "BenchCenter", "BenchEast");
                Secondary("BenchNorth", "BenchCenterNorth", "BenchEastNorth");
                Collector("BenchWestShops", "Work", "BenchEastShops");
                Local("EastValley", "Foothills", "Pasture");
                MakeShared(city.Streets[city.Streets.Count - 1]);

                string freightLink = Midpoint("D1", "FreightWest");
                At("Mesa Descent Upper", 150, 643, height: 56);
                At("Mesa Descent Lower", 172, 661, height: 43);
                Collector("SouthShelf", "Mesa Descent Upper", "Mesa Descent Lower", freightLink);

                string southAccess = Midpoint("SouthValley", "EastValley");
                At("SouthWestGate", 535, 593, Control.Priority);
                At("SouthWest", 540, 635, Control.Stop);
                At("SouthPark", 565, 674);
                At("SouthEast", 610, 656, Control.Stop);
                At("SouthShops", 619, 623);
                Collector("SouthValley", "SouthWestGate", "SouthWest", "SouthPark", "SouthEast",
                    "SouthShops", southAccess);
                AddNeighborhood("SouthWest", "SouthPark", "South", -19, 6);
                AddNeighborhood("SouthEast", "SouthShops", "South Shops", 21, 4);

                DowntownBlock("BenchCenterNorth", "BenchEastNorth", "Work", "BenchEastShops");
                DowntownBlock("Work", "BenchEastShops", "BenchCenter", "BenchEast");
                DowntownBlock("BenchWestShops", "Work", "BenchWest", "BenchCenter");

                AddNeighborhood("MesaGate", "MesaShelf", "West", -24, -22);
                AddNeighborhood("Creekside", "CreeksideShops", "Creekside", 1, -29);
                AddNeighborhood("FreightWest", "FreightEast", "Freight", 4, 28);
                AddNeighborhood("Midtown", "MidtownNorth", "Midtown", -26, 1);
                AddNeighborhood("BenchEastShops", "BenchEastNorth", "EastBench", 21, 1);
            }

            private readonly Dictionary<(int, int), string> blockMidpoints = new();

            private void DowntownBlock(string nw, string ne, string sw, string se)
            {
                string top = Midpoint(nw, ne), bottom = Midpoint(sw, se);
                string west = Midpoint(nw, sw), east = Midpoint(ne, se);
                var points = new[] { top, bottom, west, east }.Select(name => city.Nodes[junctions[name]]).ToArray();
                var center = points.Aggregate(Vector3.Zero, (sum, point) => sum + point) / points.Length;
                string middle = $"{nw} interior";
                junctions.Add(middle, Node(center, Control.Stop));
                Surface(new[] { top, middle, bottom }, 1, RoadClass.Local, 32);
                Surface(new[] { west, middle, east }, 1, RoadClass.Local, 32);
            }

            private string Midpoint(string first, string second)
            {
                int a = junctions[first], b = junctions[second];
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (blockMidpoints.TryGetValue(key, out string found)) return found;
                var street = city.Streets.Single(road => (road.From == a && road.To == b) ||
                    (road.From == b && road.To == a));
                int middle = street.Alignment.Length / 2;
                int node = Node(street.Alignment[middle], Control.Priority);
                string name = $"{first} / {second}";
                junctions.Add(name, node);
                blockMidpoints.Add(key, name);
                city.Streets.Remove(street);
                Road(street.From, node, street.Speed, street.Lanes, street.Class,
                    street.Alignment.Take(middle + 1).ToArray(), structure: street.Structure);
                Road(node, street.To, street.Speed, street.Lanes, street.Class,
                    street.Alignment.Skip(middle).ToArray(), structure: street.Structure);
                return name;
            }

            private void AddNeighborhood(string first, string last, string district, float dx, float dy)
            {
                var a = city.Nodes[junctions[first]];
                var b = city.Nodes[junctions[last]];
                float jitter = random.Next(-4, 5);
                string left = district + " West block", right = district + " East block";
                At(left, a.X / 7.5f + 400 + dx, 400 - a.Z / 7.5f + dy + jitter);
                At(right, b.X / 7.5f + 400 + dx, 400 - b.Z / 7.5f + dy - jitter);
                Surface(new[] { first, left, right, last }, 1, RoadClass.Local, 30);
                if (district == "West") MakeShared(city.Streets[city.Streets.Count - 1]);
            }

            private static void MakeShared(Street street)
            {
                street.Shared = true;
                street.Width = 2.35f;
                street.Shoulder = .5f;
                street.Speed = 22 / 3.6f;
            }

            private sealed class Axis
            {
                private readonly Vector3[] points;
                private readonly float[] distances;
                private readonly (float station, float height)[] profile;

                public float Length => distances[distances.Length - 1];

                public Axis(Vector3[] points, params (float x, float y, float height)[] heights)
                {
                    this.points = points;
                    distances = new float[points.Length];
                    for (int i = 1; i < points.Length; i++)
                        distances[i] = distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
                    profile = heights.Select(h => (Station(Map(h.x, h.y)), h.height)).OrderBy(p => p.Item1).ToArray();
                }

                public float Station(Vector3 point)
                {
                    float nearest = float.PositiveInfinity, station = 0;
                    for (int i = 1; i < points.Length; i++)
                    {
                        var delta = points[i] - points[i - 1];
                        float t = Math.Clamp(Vector3.Dot(point - points[i - 1], delta) / delta.LengthSquared(), 0, 1);
                        float square = Vector3.DistanceSquared(point, points[i - 1] + delta * t);
                        if (square >= nearest) continue;
                        nearest = square;
                        station = distances[i - 1] + t * (distances[i] - distances[i - 1]);
                    }
                    return station;
                }

                private Vector3 Center(float station)
                {
                    int i = Array.BinarySearch(distances, station);
                    i = Math.Clamp(i < 0 ? ~i : i, 1, points.Length - 1);
                    return Vector3.Lerp(points[i - 1], points[i], Math.Clamp(
                        (station - distances[i - 1]) / (distances[i] - distances[i - 1]), 0, 1));
                }

                public Vector3 Heading(float station) => Vector3.Normalize(Center(station + 8) - Center(station - 8));

                public Vector3 At(float station, int direction)
                {
                    var p = Center(station);
                    var heading = Heading(station);
                    p += new Vector3(heading.Z, 0, -heading.X) * (7.5f * direction);
                    var a = profile[0];
                    foreach (var b in profile.Skip(1))
                    {
                        if (station <= b.station)
                        {
                            float t = Math.Clamp((station - a.station) / (b.station - a.station), 0, 1);
                            p.Y = a.height + (b.height - a.height) * t * t * (3 - 2 * t);
                            return p;
                        }
                        a = b;
                    }
                    p.Y = a.height;
                    return p;
                }
            }

            private sealed class Carriageway
            {
                public readonly Axis Axis;
                public readonly int Direction;
                public readonly SortedDictionary<float, int> Nodes = new();
                public Carriageway Distributor;
                public float DistributorCenter;
                public bool IsDistributor;
                public float AuxiliaryStart = float.PositiveInfinity, AuxiliaryEnd;
                public readonly string Name;

                public Carriageway(Axis axis, int direction, string name)
                {
                    Axis = axis;
                    Direction = direction;
                    Name = name;
                }

                public Vector3 Heading(float station) => Axis.Heading(station) * Direction;

                public Vector3 At(float station)
                {
                    var position = Axis.At(station, Direction);
                    if (!IsDistributor) return position;
                    float t = Math.Clamp((CloverleafDistributorReach - Math.Abs(station - DistributorCenter)) / 118, 0, 1);
                    var heading = Heading(station);
                    return position + new Vector3(heading.Z, 0, -heading.X) * (18 * t * t * (3 - 2 * t));
                }
            }

            private int Port(Carriageway carriageway, float station, Control control)
            {
                if (carriageway.Nodes.TryGetValue(station, out int present)) return present;
                int node = Node(carriageway.At(station), control);
                carriageway.Nodes.Add(station, node);
                return node;
            }

            private void Mainline(Carriageway way)
            {
                if (!way.IsDistributor)
                {
                    Port(way, 0, Control.Priority);
                    Port(way, way.Axis.Length, Control.Priority);
                }
                var stations = way.Direction > 0 ? way.Nodes.ToArray() : way.Nodes.Reverse().ToArray();
                for (int i = 1; i < stations.Length; i++)
                {
                    var a = stations[i - 1];
                    var b = stations[i];
                    int count = Math.Max(2, (int)MathF.Ceiling(Math.Abs(b.Key - a.Key) / 5));
                    var points = Enumerable.Range(0, count + 1)
                        .Select(j => way.At(a.Key + (b.Key - a.Key) * j / count)).ToArray();
                    bool auxiliary = way.Direction > 0 && a.Key >= way.AuxiliaryStart && b.Key <= way.AuxiliaryEnd;
                    if (auxiliary)
                    {
                        for (int j = 0; j < points.Length; j++)
                        {
                            var heading = way.Heading(a.Key + (b.Key - a.Key) * j / count);
                            points[j] += new Vector3(heading.Z, 0, -heading.X) * 1.85f;
                        }
                    }
                    Road(a.Value, b.Value, way.IsDistributor ? 16 : HighwaySpeed, auxiliary ? 3 : 2,
                        way.IsDistributor ? RoadClass.Ramp : RoadClass.Freeway, points, true,
                        points.Any(p => p.Y - city.GroundAt(p.X, p.Z) > 3));
                }
            }

            private void AddDistributor(Carriageway mainline, Vector3 crossing)
            {
                float center = mainline.Axis.Station(crossing);
                var distributor = new Carriageway(mainline.Axis, mainline.Direction, mainline.Name)
                {
                    IsDistributor = true, DistributorCenter = center
                };
                foreach (int sign in new[] { -1, 1 })
                {
                    float station = center + sign * CloverleafDistributorReach;
                    distributor.Nodes.Add(station, Port(mainline, station, Control.Merge));
                }
                mainline.Distributor = distributor;
            }

            private void SystemRamps(Carriageway from, Carriageway to, Vector3 cross, bool stack, bool commuteTransfer = false)
            {
                float source = from.Axis.Station(cross), target = to.Axis.Station(cross);
                var entry = from.Heading(source);
                var exit = to.Heading(target);
                string movement = $"{(stack ? "Stack" : "Cloverleaf")} {from.Name} to {to.Name}";
                bool left = entry.Z * exit.X - entry.X * exit.Z < 0;
                int fromSign = from.Direction, toSign = to.Direction;
                if (!stack && left)
                {
                    float diverge = source + 105 * fromSign, merge = target - 105 * toSign;
                    int fromNode = Port(from.Distributor, diverge, Control.Merge);
                    int toNode = Port(to.Distributor, merge, Control.Merge);
                    Vector3 start = city.Nodes[fromNode], finish = city.Nodes[toNode];
                    var depart = from.Heading(diverge);
                    var arrive = to.Heading(merge);
                    Vector3 outward = Vector3.Normalize(depart - arrive);
                    var outer = cross + outward * 175;
                    outer.Y = (start.Y + finish.Y) / 2;
                    var tangent = Vector3.Normalize(-depart - arrive);
                    var rightDeparture = new Vector3(depart.Z, 0, -depart.X);
                    var rightArrival = new Vector3(arrive.Z, 0, -arrive.X);
                    var first = Cubic(start, start + depart * 79 + rightDeparture * 24, outer - tangent * 65, outer);
                    var second = Cubic(outer, outer + tangent * 65, finish - arrive * 76 + rightArrival * 25, finish);
                    var loop = first.Concat(second.Skip(1)).ToArray();
                    FitRampGrade(loop);
                    Ramp(fromNode, toNode, loop, 43);
                    movements.Add(new RegionalMovement(movement, fromNode, toNode));
                    return;
                }

                float span = left ? 510 : stack ? 275 : 415;
                float fromStation = source - span * fromSign, toStation = target + span * toSign;
                int a = Port(stack ? from : from.Distributor, fromStation, Control.Merge);
                int b = Port(stack ? to : to.Distributor, toStation, Control.Merge);
                Vector3 startPoint = city.Nodes[a], endPoint = city.Nodes[b];
                movements.Add(new RegionalMovement(movement, a, b));
                if (commuteTransfer)
                {
                    stackTransfer = (a, b);
                    to.AuxiliaryStart = toStation;
                }
                var startHeading = from.Heading(fromStation);
                var endHeading = to.Heading(toStation);
                Vector3 rightIn = new(startHeading.Z, 0, -startHeading.X);
                Vector3 rightOut = new(endHeading.Z, 0, -endHeading.X);
                if (left)
                {
                    var startControl = startPoint + startHeading * (span * .96f) + rightIn * 55;
                    float mergeOffset = to.AuxiliaryStart < float.PositiveInfinity && to.Direction > 0 ? 150 : 55;
                    var endControl = endPoint - endHeading * (span * .96f) + rightOut * mergeOffset;
                    bool upper = from.Axis.At(source, fromSign).Y > to.Axis.At(target, toSign).Y;
                    var line = Cubic(startPoint, startControl, endControl, endPoint);
                    ProfileFlyover(line, upper ? 63 : 53);
                    Ramp(a, b, line, 65);
                }
                else
                {
                    Ramp(a, b, Cubic(startPoint, startPoint + startHeading * (span * .33f) + rightIn * 27,
                        endPoint - endHeading * (span * .33f) + rightOut * 27, endPoint), 68);
                }
            }

            private static void ProfileFlyover(Vector3[] line, float deck)
            {
                var stations = new float[line.Length];
                for (int i = 1; i < stations.Length; i++)
                {
                    var step = line[i] - line[i - 1];
                    stations[i] = stations[i - 1] + new Vector2(step.X, step.Z).Length();
                }
                float length = stations[stations.Length - 1];
                float approach = length * .44f;
                float start = line[0].Y, finish = line[line.Length - 1].Y;
                for (int i = 1; i < line.Length - 1; i++)
                {
                    float distance = stations[i];
                    line[i].Y = distance < approach
                        ? Transition(start, deck, distance, approach)
                        : distance > length - approach ? Transition(finish, deck, length - distance, approach) : deck;
                }
            }

            private static float Transition(float low, float high, float station, float length)
            {
                float ease = Math.Min(65, length * .22f);
                float distance = station < ease ? station * station / (2 * ease)
                    : station > length - ease ? length - ease - (length - station) * (length - station) / (2 * ease)
                    : station - ease / 2;
                return low + (high - low) * distance / (length - ease);
            }

            private void Ramp(int from, int to, Vector3[] points, float kmh) =>
                Road(from, to, kmh / 3.6f, 1, RoadClass.Ramp, points, true, structure: true);

            private void Diamond(Carriageway way, string name)
            {
                int terminal = junctions[name];
                Vector3 cross = city.Nodes[terminal];
                float station = way.Axis.Station(new Vector3(cross.X, 0, cross.Z));
                float diverge = station - 325 * way.Direction, join = station + 325 * way.Direction;
                if (name == "D5" && way.Direction > 0) way.AuxiliaryEnd = diverge;
                int from = Port(way, diverge, Control.Merge);
                int to = Port(way, join, Control.Merge);
                Vector3 heading = way.Heading(station), right = new(heading.Z, 0, -heading.X);
                int rampTerminal = SurfaceTerminal(terminal, cross, right);
                city.Controls[terminal] = Control.Priority;
                diamondSignals.Add(rampTerminal, (name[1] - '1') * 140 + (way.Direction > 0 ? 0 : 220));
                var rampEnd = city.Nodes[rampTerminal];
                movements.Add(new RegionalMovement($"{name} {way.Name} off-ramp", from, rampTerminal));
                movements.Add(new RegionalMovement($"{name} {way.Name} on-ramp", rampTerminal, to));

                var entry = city.Nodes[from];
                var exit = city.Nodes[to];
                var off = Cubic(entry, entry + way.Heading(diverge) * 116 + right * 24,
                    rampEnd - heading * 86, rampEnd);
                var on = Cubic(rampEnd, rampEnd + heading * 86,
                    exit - way.Heading(join) * 116 + right * 24, exit);
                FitRampGrade(off);
                FitRampGrade(on);
                Ramp(from, rampTerminal, off, 55);
                Ramp(rampTerminal, to, on, 55);
            }

            private static void FitRampGrade(Vector3[] line)
            {
                var stations = new float[line.Length];
                for (int i = 1; i < line.Length; i++)
                {
                    var step = line[i] - line[i - 1];
                    stations[i] = stations[i - 1] + new Vector2(step.X, step.Z).Length();
                }
                float length = stations[stations.Length - 1];
                float start = line[0].Y, finish = line[line.Length - 1].Y;
                for (int i = 1; i < line.Length - 1; i++)
                    line[i].Y = Transition(start, finish, stations[i], length);
            }

            private int SurfaceTerminal(int crossing, Vector3 point, Vector3 side)
            {
                var approach = city.Streets.Where(road => road.Class != RoadClass.Ramp &&
                        (road.From == crossing || road.To == crossing))
                    .Select(road =>
                    {
                        bool outbound = road.From == crossing;
                        int other = outbound ? road.To : road.From;
                        var delta = city.Nodes[other] - point;
                        delta.Y = 0;
                        return (road, outbound, alignment: Vector3.Dot(Vector3.Normalize(delta), side));
                    })
                    .OrderByDescending(candidate => candidate.alignment).First();

                if (approach.alignment < .46f)
                {
                    var throat = point + side * 87;
                    int node = Node(throat, Control.Signal);
                    Road(crossing, node, 12, 1, RoadClass.Arterial,
                        Cubic(point, point + side * 29, throat - side * 29, throat), structure: true);
                    return node;
                }

                var best = approach.road;
                var line = approach.outbound ? best.Alignment : best.Alignment.Reverse().ToArray();
                int split = Array.FindIndex(line, p => Vector3.Distance(p, point) >= 85);
                split = Math.Clamp(split, 1, line.Length - 2);
                int terminal = Node(line[split], Control.Signal);
                int far = approach.outbound ? best.To : best.From;
                city.Streets.Remove(best);
                Road(crossing, terminal, best.Speed, best.Lanes, best.Class, line.Take(split + 1).ToArray(), structure: true);
                Road(terminal, far, best.Speed, best.Lanes, best.Class, line.Skip(split).ToArray(), structure: best.Structure);
                return terminal;
            }

            private void BoundaryReturn(Carriageway inbound, Carriageway outbound, bool low)
            {
                float station = low ? 0 : inbound.Axis.Length;
                int from = Port(outbound, station, Control.Priority);
                int to = Port(inbound, station, Control.Priority);
                var a = city.Nodes[from];
                var b = city.Nodes[to];
                var tangent = outbound.Heading(station);
                var lateral = Vector3.Normalize(b - a);
                var turnaround = (a + b) * .5f + tangent * 44;
                int center = Node(turnaround, Control.Merge);
                Ramp(from, center, Cubic(a, a + tangent * 27, turnaround - lateral * 5, turnaround), 16);
                Ramp(center, to, Cubic(turnaround, turnaround + lateral * 5, b + tangent * 27, b), 16);
                gateways.Add((to, from));
                int insideIn = low ? inbound.Nodes.Values.Skip(1).First() : inbound.Nodes.Values.Reverse().Skip(1).First();
                int insideOut = low ? outbound.Nodes.Values.Skip(1).First() : outbound.Nodes.Values.Reverse().Skip(1).First();
                movements.Add(new RegionalMovement($"Gateway {gateways.Count} inbound", to, insideIn, true));
                movements.Add(new RegionalMovement($"Gateway {gateways.Count} outbound", insideOut, from, true));
            }

            public void Build()
            {
                Streets();
                var a = new Axis(new[] { Map(-22, 779.8f), Map(824, 18.4f) },
                    (-22, 779.8f, 35), (190, 589, 25), (350, 445, 34), (500, 310, 29), (824, 18.4f, 40));
                Vector3[] knots =
                {
                    Map(227, 827), Map(233, 708), Map(211, 646), Map(190, 589),
                    Map(161, 519), Map(104, 469), Map(135, 396),
                    Map(165, 319), Map(216, 267), Map(296, 266),
                    Map(373, 264), Map(432, 293), Map(500, 310),
                    Map(566, 327), Map(617, 378), Map(680, 375),
                    Map(719, 373), Map(780, 341), Map(827, 326)
                };
                var bPoints = new List<Vector3> { knots[0] };
                for (int i = 1; i < knots.Length; i += 3)
                    bPoints.AddRange(Cubic(knots[i - 1], knots[i], knots[i + 1], knots[i + 2]).Skip(1));
                var b = new Axis(bPoints.ToArray(),
                    (227, 827, 29), (218, 675, 43), (190, 589, 34), (135, 396, 27), (296, 266, 22),
                    (500, 310, 38), (680, 375, 29), (827, 326, 25));
                var waysA = new[] { new Carriageway(a, 1, "A northeast"), new Carriageway(a, -1, "A southwest") };
                var waysB = new[] { new Carriageway(b, 1, "B east"), new Carriageway(b, -1, "B south") };
                foreach (var way in waysA.Concat(waysB)) AddDistributor(way, Map(190, 589));
                foreach (var wa in waysA)
                foreach (var wb in waysB)
                {
                    SystemRamps(wa, wb, Map(190, 589), false);
                    SystemRamps(wb, wa, Map(190, 589), false);
                    SystemRamps(wa, wb, Map(500, 310), true, wa.Direction == 1 && wb.Direction == 1);
                    SystemRamps(wb, wa, Map(500, 310), true);
                }
                foreach (var way in waysA)
                foreach (string name in new[] { "D1", "D3", "D4" }) Diamond(way, name);
                foreach (var way in waysB)
                foreach (string name in new[] { "D2", "D5" }) Diamond(way, name);
                foreach (var way in waysA.Concat(waysB))
                {
                    foreach (var site in new[] { ("Cloverleaf", Map(190, 589)), ("Stack", Map(500, 310)) })
                    {
                        float station = way.Axis.Station(site.Item2);
                        var before = way.Nodes.Where(node => (node.Key - station) * way.Direction < -210)
                            .OrderBy(node => Math.Abs(node.Key - station)).First();
                        var after = way.Nodes.Where(node => (node.Key - station) * way.Direction > 210)
                            .OrderBy(node => Math.Abs(node.Key - station)).First();
                        movements.Add(new RegionalMovement($"{site.Item1} {way.Name} through",
                            before.Value, after.Value, true));
                    }
                    Mainline(way);
                    Mainline(way.Distributor);
                }
                foreach (var ways in new[] { waysA, waysB })
                {
                    BoundaryReturn(ways[0], ways[1], true);
                    BoundaryReturn(ways[1], ways[0], false);
                }
                var exit = movements.Single(test => test.Name == "D3 A northeast off-ramp");
                var rejoin = movements.Single(test => test.Name == "D5 B east on-ramp");
                movements.Add(new RegionalMovement("D3 to D5 exit and rejoin", exit.From, rejoin.To,
                    via: new[] { exit.To, rejoin.From }));
                int[] Stops(params string[] names) => names.Select(name => junctions[name]).ToArray();
                city.Trips = new RegionalTrips
                {
                    Residential = Stops("MesaGate", "MesaShelf", "MesaBend", "West West block",
                        "Creekside", "Creekside West block", "CreeksideShops", "Midtown",
                        "SouthWest", "SouthPark", "SouthEast", "South West block"),
                    Employment = Stops("Work", "BenchWestShops", "BenchEastShops", "BenchNorth",
                        "BenchEastNorth", "MidtownNorth", "MidtownEast"),
                    Freight = Stops("FreightWest", "FreightEast", "Freight East block",
                        "Logistics", "LogisticsEast", "LogisticsSouth"),
                    Shops = Stops("CreeksideShops", "BenchWestShops", "BenchEastShops", "SouthShops"),
                    Gateways = gateways.ToArray(), StackTransfer = stackTransfer,
                    Movements = movements.ToArray(), DiamondSignals = diamondSignals
                };
            }
        }
    }
}
