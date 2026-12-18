using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class RegionalTrips
    {
        // One bit per allowed lane pair, indexed in direction of travel from the median.
        // Missing pairs in an authored port are illegal, including cross-barrier moves.
        internal Dictionary<(int fromRoad, int toRoad), ulong> FreewayTurns;
        internal int ExpressRoad = -1;
    }

    public sealed partial class City
    {
        internal void BuildBreakwaterFreeways(RegionalTrips trips, IReadOnlyDictionary<int, int> interchanges)
            => new BreakwaterFreeways(this, trips).Build(interchanges);

        // Blend out the profile correction from City.Bake over the entire
        // approach. Pin the two seam heights and the crossing elevation.
        private static void EaseBreakwaterRamp(Street road)
        {
            var points = road.Pavement;
            var d = new float[points.Length];
            for (int i = 1; i < d.Length; i++)
            {
                var v = points[i] - points[i-1];
                d[i] = d[i-1] + MathF.Sqrt(v.X * v.X + v.Z * v.Z);
            }
            float rise = Math.Abs(points[^1].Y - points[0].Y);
            float grade = Math.Max(road.Freeway ? .068f : .082f,rise / d[^1]);
            // Smallest grade-limited upper envelope, intersected with the
            // cones reachable from the two fixed landing pads.
            float a = points[0].Y, b = points[^1].Y;
            for (int i = 1; i < d.Length - 1; i++)
                points[i].Y = Math.Min(points[i].Y, Math.Min(a + grade * d[i], b + grade * (d[^1] - d[i])));
            for (int i = 1; i < d.Length - 1; i++)
                points[i].Y = Math.Max(points[i].Y,points[i-1].Y-grade*(d[i]-d[i-1]));
            for (int i = d.Length-2; i > 0; i--)
                points[i].Y = Math.Max(points[i].Y,points[i+1].Y-grade*(d[i+1]-d[i]));
        }

        private sealed class BreakwaterFreeways
        {
            private readonly City city;
            private readonly RegionalTrips trips;
            private readonly List<(int, int)> gates = new();
            private readonly List<RegionalMovement> movements = new();
            private readonly Dictionary<int, int> roadOffsets = new();
            private readonly HashSet<int> leftDrops = new(), rightAdds = new();
            private readonly Dictionary<int,float> braids = new();
            private int expressRoad;
            private readonly List<Way> ways = new();
            private readonly Dictionary<int, (Way forward, Way reverse, float station)> exits = new();
            private const float Speed = 90 / 3.6f;

            internal BreakwaterFreeways(City city, RegionalTrips trips)
            {
                this.city = city;
                this.trips = trips;
                trips.FreewayTurns = new();
                trips.FreewayPorts ??= new();
                trips.MergeNames ??= new();
                trips.PlayerReturnRoads ??= new();
                trips.ExitOnlyPorts ??= new();
                trips.ExitPocketStarts ??= new();
                trips.RampTurnTerminals ??= new();
            }

            private static Vector3 Flat(Vector3 p) => new(p.X, 0, p.Z);
            private static Vector3 Unit(Vector3 p) => Vector3.Normalize(Flat(p));
            private static Vector3 Side(Vector3 tangent) => new(tangent.Z, 0, -tangent.X);

            // Horizontal stations follow arc length, not normalized spline time. Metres
            // above the ocean are authored independently of the natural terrain sample.
            private sealed class Alignment
            {
                private readonly Vector3[] p, tangent;
                private readonly float[] station;
                public float Length => station[^1];
                public float At(int anchor) => station[anchor];

                public Alignment(params (int east, int north, int elevation)[] controls)
                {
                    var points = controls.Select(c => new Vector3(c.east - 6000, c.elevation, c.north - 5000)).ToArray();
                    var samples = new List<Vector3> { points[0] };
                    for (int i = 0; i + 1 < points.Length; i++)
                    {
                        var a = points[i]; var b = points[i + 1];
                        var run = Flat(b - a).Length();
                        var start = Unit(b - points[Math.Max(i - 1, 0)]);
                        var end = Unit(points[Math.Min(i + 2, points.Length - 1)] - a);
                        int count = (int)Math.Ceiling(run / 4);
                        for (int j = 1; j <= count; j++)
                        {
                            float t = j / (float)count;
                            var s = Bezier(a, a + start * run / 3, b - end * run / 3, b, t);
                            s.Y = a.Y + (b.Y - a.Y) * t;
                            samples.Add(s);
                        }
                    }
                    p = samples.ToArray();
                    station = new float[p.Length];
                    tangent = new Vector3[p.Length];
                    for (int i = 0; i < p.Length; i++)
                    {
                        if (i > 0) station[i] = station[i - 1] + Flat(p[i] - p[i - 1]).Length();
                        tangent[i] = Unit(p[Math.Min(i + 1, p.Length - 1)] - p[Math.Max(i - 1, 0)]);
                    }
                    // Ease the vertical grade changes without shifting the alignment in plan.
                    var raw = (Vector3[])p.Clone();
                    for (int i = 1; i < p.Length - 1; i++)
                    {
                        int radius = Math.Min(9, Math.Min(i, p.Length - i - 1));
                        for (int j = 1; j <= radius; j++) p[i].Y += raw[i + j].Y + raw[i - j].Y;
                        p[i].Y /= 2 * radius + 1;
                    }
                }

                public float Near(int east, int north)
                {
                    float best = float.MaxValue, result = 0;
                    var target = new Vector3(east - 6000, 0, north - 5000);
                    for (int i = 0; i < p.Length; i++)
                    {
                        float d = Vector3.DistanceSquared(Flat(p[i]), target);
                        if (d < best) { best = d; result = station[i]; }
                    }
                    return result;
                }

                public Vector3 Point(float d, float offset = 0)
                {
                    if (d < 0) return p[0] + tangent[0] * d + Side(tangent[0]) * offset;
                    if (d > Length) return p[^1] + tangent[^1] * (d - Length) + Side(tangent[^1]) * offset;
                    int k = Array.BinarySearch(station, d);
                    if (k >= 0) return p[k] + Side(tangent[k]) * offset;
                    k = ~k;
                    float t = (d - station[k - 1]) / (station[k] - station[k - 1]);
                    return Vector3.Lerp(p[k - 1], p[k], t) + Side(Vector3.Lerp(tangent[k - 1], tangent[k], t)) * offset;
                }
            }

            private sealed class Way
            {
                public readonly Alignment Axis;
                public readonly int Sign;
                public readonly string Name;
                public readonly SortedDictionary<float, int> Nodes = new();
                public Func<float, int> Count;
                public Func<float, float> Offset;
                public bool Distributor;

                public Way(Alignment axis, int sign, string name, int lanes, float offset)
                {
                    Axis = axis; Sign = sign; Name = name;
                    Count = _ => lanes;
                    Offset = _ => offset;
                }

                public Vector3 Point(float d, float extra = 0) => Axis.Point(d, Sign * (Offset(d) + extra));
                public Vector3 Forward(float d) => Unit(Point(d + Sign * 3) - Point(d - Sign * 3));
            }

            private (Way forward, Way reverse) Pair(Alignment axis, string label, int lanes, float offset)
            {
                var a = new Way(axis, 1, label, lanes, offset);
                var b = new Way(axis, -1, label, lanes, offset);
                ways.Add(a); ways.Add(b);
                return (a, b);
            }

            private int Node(Vector3 position, bool external = false)
            {
                int node = city.Nodes.Count;
                city.Nodes.Add(position);
                city.Controls.Add(external ? Control.Priority : Control.Merge);
                if (!external) trips.FreewayPorts.Add(node);
                return node;
            }

            private int Port(Way way, float d, bool external = false)
            {
                if (way.Nodes.TryGetValue(d, out int node)) return node;
                node = Node(way.Point(d), external);
                way.Nodes.Add(d, node);
                return node;
            }

            private int AddStreet(int from, int to, string name, int lanes, Vector3[] line,
                RoadClass kind = RoadClass.Freeway, float speed = Speed, bool distributor = false)
            {
                int id = city.Streets.Count;
                city.Road(from, to, speed, lanes, freeway: kind == RoadClass.Freeway, oneWay: true,
                    roadClass: kind, name: name);
                var street = city.Streets[id];
                street.Alignment = line;
                street.Distributor = distributor;
                street.Structure = true;
                street.Shoulder = kind == RoadClass.Ramp ? 1.6f : 1.2f;
                return id;
            }

            private Vector3[] Follow(Way way, float start, float end, int from, int to, float extra = 0)
            {
                int count = Math.Max(12, (int)Math.Ceiling(Math.Abs(end - start) / 5));
                var line = new Vector3[count + 1];
                for (int i = 0; i <= count; i++)
                {
                    float t = i / (float)count;
                    float d = start + (end - start) * t;
                    line[i] = way.Point(d, extra);
                }
                // At a convergence or express opening, shift each approach gradually
                // onto the common port, never join two roads with a lateral jump.
                var a = city.Nodes[from] - line[0];
                var b = city.Nodes[to] - line[^1];
                float liftStart = braids.TryGetValue(from,out float s) ? s : 0;
                float liftEnd = braids.TryGetValue(to,out float e) ? e : 0;
                a.Y -= liftStart;
                b.Y -= liftEnd;
                for (int i = 0; i <= count; i++)
                {
                    float w = Math.Min(1, Math.Abs(end - start) / 115);
                    float samples = Math.Max(1, Math.Min(count / 2, extra != 0 ? 10 : way.Distributor ? 12 : 17 * w));
                    // Vertically stagger opposing merges where the left
                    // branch passes across the reverse carriageway.
                    float deck = Math.Min(525, Math.Abs(end-start));
                    line[i].Y += liftStart * Math.Min(1,Math.Max(0, (deck - 5*i)/(deck*.70f))) +
                        liftEnd * Math.Min(1,Math.Max(0,(deck - 5*(count-i))/(deck*.70f)));
                    line[i] += a * Math.Max(0, 1 - i / samples) + b * Math.Max(0, 1 - (count - i) / samples);
                }
                return line;
            }

            private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
            {
                float u = 1 - t;
                return a * (u * u * u) + b * (3 * t * u * u) + c * (3 * t * t * u) + d * (t * t * t);
            }

            private static Vector3[] Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float? deck = null)
            {
                int count = Math.Max(18, (int)Math.Ceiling((Vector3.Distance(a,b) +
                    Vector3.Distance(b,c) + Vector3.Distance(c,d)) / 5));
                var path = new Vector3[count + 1];
                for (int i = 0; i <= count; i++)
                {
                    float t = (float)i / count;
                    var p = Bezier(a, b, c, d, t);

                    path[i] = p;
                }
                var stations = new float[count + 1];
                for (int i = 1; i <= count; i++)
                    stations[i] = stations[i-1] + Flat(path[i] - path[i-1]).Length();
                for (int i = 1; i < count; i++)
                {
                    float u = stations[i] / stations[count];
                    path[i].Y = deck is float h
                        ? u < .5f ? a.Y + (h - a.Y) * Math.Min(1, u / .42f)
                                  : d.Y + (h - d.Y) * Math.Min(1, (1 - u) / .42f)
                        : a.Y + (d.Y - a.Y) * u;
                }
                return path;
            }

            private int Ramp(int from, int to, string name, Vector3[] path, float kmh, int lanes = 1)
            {
                movements.Add(new RegionalMovement(name, from, to));
                return AddStreet(from, to, name, lanes, path, RoadClass.Ramp, kmh / 3.6f);
            }

            private void Local(int exit, (Way forward, Way reverse) pair, int x, int z)
                => exits.Add(exit, (pair.forward, pair.reverse, pair.forward.Axis.Near(x,z)));

            private void Diamond(int number, int terminal)
            {
                var (forward, reverse, station) = exits[number];
                city.Controls[terminal] = Control.Signal;
                foreach (var way in new[] { forward, reverse })
                foreach (int sign in new[] { -1, 1 })
                {
                    bool depart = sign < 0;
                    float length = number switch { 1 => 310, 7 => 390, 9 => 340, 10 => 305, 11 => 290, _ => 335 };
                    float d = station + way.Sign * sign * length;
                    int port = Port(way, d);
                    Vector3 p = city.Nodes[port], center = city.Nodes[terminal];
                    Vector3 direction = way.Forward(d) * -sign;
                    var outboard = Side(way.Forward(d));
                    var start = p + direction * (length * .38f) + outboard * (number == 2 ? 58 : number == 6 ? 49 : 40);
                    var end = center - direction * (length * .24f) + outboard * 42;
                    // In these two districts a diagonal local also meets the
                    // signal. Rotate the ramp mouth away from the local.
                    if (depart && way.Sign < 0 && number == 4) end.Z -= 18;
                    if (depart && way.Sign < 0 && number == 5) end = center + new Vector3(-48,0,115);
                    if (depart && way.Sign > 0 && number == 6) end = center + new Vector3(45,0,-113);
                    string label = $"Exit {number} {way.Name} {(depart ? "off" : "on")}";
                    if (depart)
                    {
                        int leg = Ramp(port, terminal, label, Curve(p, start, end, center), 54);
                        // Westbound Exit 7 queues back from the Airport signal.
                        // Keep one lane and 1.665 m between a centered car and
                        // either rail, less than the commuter's 1.78 m chassis.
                        if (number == 7 && p.X > center.X) city.Streets[leg].Shoulder = 1.1f;
                        if (number == 9 && way.Sign > 0) crownExit = leg;
                    }
                    else Ramp(terminal, port, label, Curve(center, end, start, p), 62);
                }
            }

            private Action connectCrown;
            private int crownExit = -1, crownLanding = -1, eastLanding = -1;

            private void JuniperAccess(int terminal)
            {
                // Let southbound airport and cargo traffic turn off the end
                // of the neighborhood collector before the Parkway signal.
                // Both approaches must zipper onto the same existing ramp.
                var outer = city.Streets.First(s => s.Name == "Outer" && s.To == terminal);
                var ramp = city.Streets.Single(s => s.Name == "Exit 1 Perimeter on" &&
                    s.From == terminal && city.Nodes[s.To].Z < city.Nodes[s.From].Z);
                int port = ramp.To;
                int split = ramp.Alignment.Length / 2;
                var point = ramp.Alignment[split];
                int join = Node(point);
                var tail = ramp.Alignment.Skip(split).ToArray();
                ramp.To = join;
                ramp.Alignment = ramp.Alignment.Take(split + 1).ToArray();
                int original = movements.FindIndex(m => m.From == terminal && m.To == port);
                if (original >= 0) movements[original] = new RegionalMovement(ramp.Name,terminal,join);
                Ramp(join,port,"Exit 1 Perimeter south",tail,62);
                Vector3 start = city.Nodes[outer.From];
                Ramp(outer.From,join,"Juniper south slip",
                    Curve(start,start+new Vector3(84,0,7),point+new Vector3(-60,0,51),point),45);

                // School and Milk share a four-arm, two-direction crossing.
                // Give both streets measured clearances and a protected left
                // on the multi-lane trunk. This also serves school walkers.
                var school = city.Streets.Single(s => s.Name == "School");
                city.Controls[school.To] = Control.Signal;

                // Add a second parkway approach one block west of the school
                // entrance. Split the existing boulevard at the new signal.
                var parkway = city.Streets.Single(s => s.Name == "Juniper Parkway" && s.To == school.To);
                int bench = city.Streets.Single(s => s.Name == "Juniper 3" && s.From == school.From).To;
                int cut = Array.FindIndex(parkway.Alignment,p => p.X <= city.Nodes[bench].X);
                int junction = city.Nodes.Count;
                city.Nodes.Add(parkway.Alignment[cut]);
                city.Controls.Add(Control.Signal);
                var west = parkway.Alignment.Skip(cut).ToArray();
                parkway.Alignment = parkway.Alignment.Take(cut+1).ToArray();
                parkway.To = junction;
                city.Road(junction,school.To,parkway.Speed,parkway.Lanes,roadClass:RoadClass.Arterial,name:parkway.Name);
                city.Streets[^1].Alignment = west;
                city.Road(bench,junction,40/3.6f,1,roadClass:RoadClass.Collector,name:"Juniper Gate");
                city.Streets[^1].Alignment = Curve(city.Nodes[bench],city.Nodes[bench]+Vector3.UnitZ*60,
                    city.Nodes[junction]-Vector3.UnitZ*60,city.Nodes[junction]);
            }

            private void CrownFlyover(int terminal)
            {
                if (crownExit < 0) return;
                var freewayRamp = city.Streets[crownExit];
                var streets = city.Streets;
                int west = streets.FindIndex(s => s.Name == "Crown" && s.To == terminal &&
                    city.Nodes[s.From].X < city.Nodes[terminal].X);
                if (west < 0) return;
                var through = streets[west];
                int pike = through.From;
                var entry = city.Nodes[freewayRamp.From];
                var east = city.Nodes[terminal];
                var end = city.Nodes[pike];
                var forkPoint = new Vector3(598,87,1260);
                int fork = Node(forkPoint);
                freewayRamp.To = fork;
                freewayRamp.Alignment = Curve(entry,entry+new Vector3(32,0,56),forkPoint-new Vector3(22,0,60),forkPoint);
                int original = movements.FindIndex(m => m.From == freewayRamp.From && m.To == terminal);
                if (original >= 0)
                    movements[original] = new RegionalMovement(freewayRamp.Name,freewayRamp.From,fork);

                // Eastbound and westbound use independent mouths. Retain the
                // original six lane IDs so existing visit coordinates stay stable.
                Vector3 station = new(174,76.4f,1456.4f);
                int landing = Node(station);
                Vector3 Push(Vector3 origin, float x, float z) => origin + new Vector3(x,0,z);
                through.OneWay = through.Divided = true;
                through.Shoulder = .85f;
                through.Alignment = Curve(end,Push(end,100,-7.8f),Push(east,-100,-7.8f),east);
                for (int i=0;i<through.Alignment.Length;i++)
                    through.Alignment[i].Z=1443.6f;
                // Ease into the through carriageway under the terminal signal.
                var crown = new Street
                {
                    Name="Crown", From=landing, To=pike, Lanes=3, Width=3.5f, OneWay=true, Divided=true, Shoulder=.85f,
                    Speed=through.Speed, Class=RoadClass.Arterial,
                    Alignment=Curve(station,Push(station,-60,0),Push(end,65,6.4f),Push(end,0,6.4f))
                };
                streets.Insert(west+1,crown);

                int eastRoad = streets.FindIndex(s => s.Name == "Crown" && s.From == terminal &&
                    city.Nodes[s.To].X > east.X);
                var towardsHigh = streets[eastRoad];
                int high = towardsHigh.To;
                var highEnd = city.Nodes[high];
                var eastPoint = new Vector3(940,74.8f,1443.6f);
                eastLanding = Node(eastPoint);
                towardsHigh.OneWay = towardsHigh.Divided = true;
                towardsHigh.From = eastLanding;
                towardsHigh.Shoulder = .85f;
                towardsHigh.Alignment = Curve(eastPoint,Push(eastPoint,145,0),Push(highEnd,-165,-6.4f),Push(highEnd,0,-6.4f));
                streets.Insert(eastRoad+1,new Street
                {
                    Name="Crown", From=high, To=terminal, Lanes=3, Width=3.5f, OneWay=true, Divided=true, Shoulder=.85f,
                    Speed=through.Speed, Class=RoadClass.Arterial,
                    Alignment=Curve(Push(highEnd,0,6.4f),Push(highEnd,-310,6.4f),Push(east,315,6.4f),Push(east,0,6.4f))
                });

                // Signals control only the lower movements. The elevated
                // branch crosses the eastbound lanes and descends west of
                // Spine into lane three. The two existing lanes keep their IDs.
                connectCrown = () =>
                {
                    Ramp(fork,eastLanding,"Exit 9 Crown East",
                        Curve(forkPoint,Push(forkPoint,146,74),Push(eastPoint,-117,-29),eastPoint),55);
                    var summit = new Vector3(515,101,1710);
                    var fall = new Vector3(275,84,1540);
                    var line = Curve(forkPoint,Push(forkPoint,104,170),Push(summit,155,0),summit)
                        .Concat(Curve(summit,Push(summit,-112,0),Push(fall,52,69),fall).Skip(1))
                        .Concat(Curve(fall,Push(fall,-44,-64),Push(station,41,2),station).Skip(1)).ToArray();
                    Ramp(fork,landing,"Exit 9 Crown West • added lane",line,60);
                    var link = Curve(Push(east,0,4.65f),Push(east,-110,4.65f),Push(station,110,-1.75f),Push(station,0,-1.75f));
                    int general = AddStreet(terminal,landing,"Crown",2,link,RoadClass.Arterial,through.Speed);
                    city.Streets[general].Shoulder = .85f;
                    int local = AddStreet(terminal,eastLanding,"Crown",2,
                        Curve(Push(east,0,-4.65f),Push(east,147,-4.65f),Push(eastPoint,-147,1.75f),Push(eastPoint,0,1.75f)),
                        RoadClass.Arterial,through.Speed);
                    city.Streets[local].Shoulder = .85f;
                    crownLanding = landing;
                };
            }

            private void SystemCrossing(string key, (Way forward, Way reverse) a,
                (Way forward, Way reverse) b, int x, int z)
            {
                float sa = a.forward.Axis.Near(x,z), sb = b.forward.Axis.Near(x,z);
                Way[] first = { a.forward, a.reverse }, second = { b.forward, b.reverse };
                if (key == "C")
                {
                    first = first.Select(w => Distributor(w, sa)).ToArray();
                    second = second.Select(w => Distributor(w, sb)).ToArray();
                }
                foreach (var w in first)
                foreach (var v in second)
                {
                    Transfer(key, w, v, sa, sb, 25);
                    Transfer(key, v, w, sb, sa, 34);
                }
            }

            private Way Distributor(Way main, float center)
            {
                var collector = new Way(main.Axis, main.Sign, "Cloverleaf distributor", 2,
                    main.Offset(center) + 18) { Distributor = true };
                ways.Add(collector);
                foreach (int sign in new[] { -1, 1 })
                {
                    float d = center + sign * main.Sign * 640;
                    collector.Nodes.Add(d, Port(main,d));
                }
                return collector;
            }

            private void Transfer(string key, Way from, Way to, float source, float target, float deck)
            {
                bool left = Vector3.Dot(Side(from.Forward(source)), to.Forward(target)) < 0;
                bool loop = key == "C" && left;
                float span = loop ? -127 : key == "C" ? 395 : left ? key == "N" ? 545 : 510 : 285;
                float start = source - span * from.Sign;
                float end = target + span * to.Sign;
                if (key == "N" && left && deck > 25)
                {
                    start -= 70 * from.Sign;
                    end += 64 * to.Sign;
                }
                int a = Port(from,start), b = Port(to,end);
                Vector3 p = city.Nodes[a], q = city.Nodes[b];
                Vector3 u = from.Forward(start), v = to.Forward(end);
                string label = key + (loop ? " clover loop" : left ? " flyover" : " direct") +
                    $" {from.Sign}/{to.Sign} {a}";
                if (loop)
                {
                    const float r = 91, control = r * .552285f;
                    var side = Side(u);
                    var east = p + r * (u + side);
                    var south = p + 2 * r * side;
                    var line = Curve(p, p + u * control, east - side * control, east)
                        .Concat(Curve(east, east + side * control, south + u * control, south).Skip(1))
                        .Concat(Curve(south, south - u * control, q - v * control, q).Skip(1)).ToArray();
                    for (int i = 0; i < line.Length; i++)
                        line[i].Y = p.Y + (q.Y - p.Y) * (float)i / (line.Length - 1);
                    Ramp(a,b,label,line,39);
                    return;
                }
                float arm = span * (left ? .82f : key == "C" ? .22f : .42f);
                float flare = left ? (key == "N" ? 108 : 110) : key == "C" ? 172 : key == "S" || key == "B" ? 34 : 20;
                var c1 = p + u * arm + Side(u) * flare;
                var c2 = q - v * arm + Side(v) * flare;
                float? height = null;
                if (left)
                {
                    float baseHeight = Math.Max(from.Axis.Point(source).Y, to.Axis.Point(target).Y);
                    height = key == "S" ? deck + 4f : key == "N" ?
                        (deck == 25 ? 96.5f : 109) : baseHeight + (deck - 13);
                    if (key == "S" && from.Name == "Wash" && from.Sign == 1)
                        trips.StackTransfer = (a,b);
                }
                Ramp(a,b,label,Curve(p,c1,c2,q,height),left ? 67 : 63);
            }

            private void Gateway((Way forward, Way reverse) pair, bool low)
            {
                var inbound = low ? pair.forward : pair.reverse;
                var outbound = low ? pair.reverse : pair.forward;
                float d = low ? 0 : inbound.Axis.Length;
                int a = Port(outbound,d), b = Port(inbound,d);
                float far = d + outbound.Sign * 1650;
                gates.Add((Port(inbound,far,true), Port(outbound,far,true)));
                // A staffed turnaround before the hidden background boundary is
                // reachable from the player graph but never part of a normal trip.
                var p = city.Nodes[a]; var q = city.Nodes[b];
                var u = outbound.Forward(d);
                var right = Side(u);
                var crown = (p + q) * .5f + u * 295 + Vector3.UnitY * 10;
                int middle = Node(crown);
                trips.PlayerReturnRoads.Add(Ramp(a, middle, "Boundary return",
                    Curve(p, p + u * 195 + right * 38, crown + right * 107, crown), 48));
                trips.PlayerReturnRoads.Add(Ramp(middle, b, "Boundary return",
                    Curve(crown, crown - right * 107, q + u * 195 - right * 38, q), 48));
            }

            private void Narrows(Way common, Way ringSouth, Way ringNorth, Way coast, Way wash)
            {
                bool north = common.Sign > 0;
                float distance = common.Axis.Length;
                float Station(float d) => north ? d : distance - d;
                common.Count = x =>
                {
                    float s = Station(x);
                    return s < 600 || s >= 2430 ? 5 : s < 1180 || s >= 1960 ? 4 : 3;
                };
                int t = Port(common,0), y = Port(common,distance);
                void Lift(int node, float amount)
                {
                    city.Nodes[node] += Vector3.UnitY * amount;
                    braids[node] = amount;
                }
                Lift(t, north ? 0 : 11);
                Lift(y, north ? 11 : 0);
                ringSouth.Nodes.Add(ringSouth.Axis.Length,t);
                wash.Nodes.Add(0,t);
                ringNorth.Nodes.Add(0,y);
                coast.Nodes.Add(0,y);
                leftDrops.Add(Port(common,Station(600)));
                Port(common,Station(1180));
                rightAdds.Add(Port(common,Station(1960)));
                Port(common,Station(2430));
                movements.Add(new RegionalMovement("Narrows " + (north ? "north" : "south"),
                    north ? t : y, north ? y : t, true));
            }

            private void Bypass(Way from, Way to)
            {
                float d = from.Name == "Wash" ? 685 : from.Axis.Length - 685;
                float e = to.Name == "Wash" ? 685 : to.Axis.Length - 685;
                int a = Port(from,d), b = Port(to,e);
                Vector3 p = city.Nodes[a], q = city.Nodes[b];
                var u = from.Forward(d); var v = to.Forward(e);
                float flare = from.Name == "Wash" ? 100 : 74;
                Ramp(a,b,"T south-east bypass",Curve(p, p + u * 292 + Side(u) * flare,
                    q - v * 292 + Side(v) * flare, q, from.Name == "Wash" ? 37 : 20),65);
            }

            private void Mainlines(Way way)
            {
                var ordered = way.Nodes.OrderBy(kv => way.Sign * kv.Key).ToArray();
                for (int i = 1; i < ordered.Length; i++)
                {
                    var a = ordered[i - 1]; var b = ordered[i];
                    int lanes = way.Count((a.Key + b.Key) / 2);
                    int road = AddStreet(a.Value,b.Value,way.Name,lanes,
                        Follow(way,a.Key,b.Key,a.Value,b.Value),
                        way.Distributor ? RoadClass.Ramp : RoadClass.Freeway,
                        way.Distributor ? 18 : Speed, way.Distributor);
                    // Left and right branches connect to disjoint ranges of a
                    // five-lane cross section at each end of the Narrows.
                    if (way.Name == "Wash") roadOffsets[road] = way.Sign < 0 ? 2 : 0;
                    if (way.Name == "Perimeter") roadOffsets[road] = way.Sign < 0 ? i == 1 ? 3 : 0 : i == 1 ? 2 : 0;
                    if (way.Name == "Coast") roadOffsets[road] = way.Sign < 0 ? 3 : 0;
                }
            }

            private int meadowJoin = -1;

            private void MeadowbrookRamp(Way west)
            {
                // Split the existing link in place so the rest of the city's
                // lane bindings stay stable. The new outside lane runs only
                // between the flyover and the two-lane approach to Exit 8.
                float join = west.Axis.Near(8300,1590), drop = join + 275;
                var before = west.Nodes.Last(n => n.Key < join);
                var after = west.Nodes.First(n => n.Key > drop);
                var link = city.Streets.Single(s => s.From == before.Value && s.To == after.Value);
                meadowJoin = Port(west, join);
                int taper = Port(west, drop);
                link.To = meadowJoin;
                link.Alignment = Follow(west, before.Key, join, before.Value, meadowJoin);
                AddStreet(meadowJoin, taper, west.Name, 3, Follow(west, join, drop, meadowJoin, taper, link.Width / 2));
                AddStreet(taper, after.Value, west.Name, 2, Follow(west, drop, after.Key, taper, after.Value));

                int start = trips.Places["meadowbrook/ramp"];
                var p = city.Nodes[start];
                var q = city.Nodes[meadowJoin];
                var crest = new Vector3(2710, 54, -3470);
                var up = Curve(p, p + Vector3.UnitZ * 190, crest - Vector3.UnitZ * 160, crest);
                var heading = west.Forward(join);
                var down = Curve(crest, crest + Vector3.UnitZ * 270,
                    q - heading * 165 + Side(heading) * 48, q, 54);
                var path = up.Concat(down.Skip(1)).ToArray();
                // Most westbound Ranch traffic turns right. Let it bypass the
                // circle and zipper onto the same ramp as the Lark approach.
                int joinPoint = up.Length / 2;
                var endpoint = path[joinPoint];
                int merge = Node(endpoint);
                Ramp(merge, meadowJoin, "Meadowbrook on", path.Skip(joinPoint).ToArray(), 60);
                Ramp(start, merge, "Meadowbrook approach", path.Take(joinPoint + 1).ToArray(), 50);
                var ranch = city.Streets.Single(s => s.Name == "Ranch" && s.To == start);
                int cut = Array.FindIndex(ranch.Alignment, v => v.X < 2910);
                Vector3 splitPoint = ranch.Alignment[cut];
                int split = city.Nodes.Count;
                city.Nodes.Add(splitPoint);
                city.Controls.Add(Control.Yield);
                city.Road(split, start, ranch.Speed, ranch.Lanes, roadClass:ranch.Class, name:ranch.Name);
                city.Streets[^1].Alignment = ranch.Alignment.Skip(cut).ToArray();
                ranch.To = split;
                ranch.Alignment = ranch.Alignment.Take(cut + 1).ToArray();
                Ramp(split, merge, "Ranch slip", Curve(splitPoint, splitPoint + new Vector3(-115,0,47),
                    endpoint + new Vector3(38,0,-112), endpoint), 50);
            }

            private void Turns()
            {
                foreach (var node in trips.FreewayPorts)
                {
                    var roads = city.Streets;
                    var incoming = Enumerable.Range(0,roads.Count).Where(id => roads[id].To == node).ToArray();
                    var outgoing = Enumerable.Range(0,roads.Count).Where(id => roads[id].From == node).ToArray();
                    if (incoming.Length > 1 || incoming.Length == 1 && outgoing.Length == 1 &&
                        roads[incoming[0]].Lanes > roads[outgoing[0]].Lanes)
                        trips.MergeNames[node] = roads[outgoing[0]].Name;
                    foreach (int a in incoming)
                    foreach (int b in outgoing)
                    {
                        var source = roads[a]; var target = roads[b];
                        ulong mask = 0;
                        void Allow(int i, int j) => mask |= 1UL << (8 * i + j);
                        if (node == crownLanding || node == eastLanding || node == meadowJoin)
                        {
                            if (source.Class == RoadClass.Ramp) Allow(0,2);
                            else { Allow(0,0); Allow(1,1); }
                        }
                        else if (a == expressRoad || b == expressRoad)
                            Allow(0,0);
                        else if (source.Freeway && target.Freeway &&
                                 (source.Name == "Narrows") != (target.Name == "Narrows"))
                        {
                            bool join = target.Name == "Narrows";
                            int offset = roadOffsets[join ? a : b];
                            for (int i = 0; i < (join ? source.Lanes : target.Lanes); i++)
                                Allow(i + (join ? 0 : offset), i + (join ? offset : 0));
                        }
                        else if (source.Freeway != target.Freeway || source.Distributor != target.Distributor)
                            {
                            if (source.Freeway && target.Distributor)
                            {
                                Allow(source.Lanes - 1,0);
                                Allow(source.Lanes - 1,1);
                            }
                            else if (source.Distributor && target.Freeway)
                            {
                                Allow(0,target.Lanes - 1);
                                Allow(1,target.Lanes - 1);
                            }
                            else Allow(source.Lanes - 1, target.Lanes - 1);
                        }
                        else
                        {
                            int shift = leftDrops.Contains(node) ? -1 :
                                target.Name == "Narrows" && target.Lanes > source.Lanes && !rightAdds.Contains(node) ? 1 : 0;
                            for (int i = 0; i < source.Lanes; i++)
                                Allow(i, Math.Clamp(i + shift,0,target.Lanes - 1));
                            if (target.Lanes > source.Lanes)
                            {
                                if (shift == 1) Allow(0,0);
                                else Allow(source.Lanes - 1,target.Lanes - 1);
                            }
                        }
                        trips.FreewayTurns.Add((a,b),mask);
                    }
                }
            }


            internal void Build(IReadOnlyDictionary<int,int> terminals)
            {
                var ring = Pair(new Alignment(
                    (3630,7430,59),(3760,7740,57),(4030,7980,42),(4700,8390,42),(5450,8350,60),
                    (5920,8330,75),(6140,8350,74),(6500,8350,74),(6890,8350,74),(7310,8450,72),(8280,8350,62),
                    (9120,8190,92),(9420,8050,98),(9870,7720,88),(10250,7150,70),
                    (10170,6540,58),(10040,5790,37),(10180,4830,19),(10250,4130,22),
                    (10250,3530,25),(10250,3000,44),(10000,2070,63),(9180,1570,52),
                    (8290,1590,36),(7450,1850,38),(6500,1850,31),(5690,1720,25),
                    (4860,1850,25),(4080,2110,25),(3450,3000,27),(3380,3760,24),
                    (3540,4650,19)), "Perimeter",2,10);
                var wash = Pair(new Alignment(
                    (3540,4650,19),(3760,4250,17),(4150,4140,11),(4620,4090,9),
                    (5070,4130,8),(5780,4210,8),(6500,4130,7),(7120,4080,9),
                    (7450,4130,9),(8140,4220,10),(8800,4130,11),(9440,4030,11),
                    (10250,4130,12),(11160,4290,15),(12000,4130,17)), "Wash",3,19);
                // The metro must interpolate the same curve as the flanking
                // carriageways. Sharing control points alone produces a chord
                // error larger than the entire median along the east bend.
                var axis = wash.forward.Axis;
                float metroStart = axis.Near(7770,4180), metroEnd = axis.Near(9280,4050);
                var median = new List<Vector3>();
                for (float s = metroStart; s < metroEnd; s += 9)
                    median.Add(axis.Point(s));
                city.WashMedian = median.ToArray();
                var spine = Pair(new Alignment(
                    (6140,0,20),(6270,680,22),(6420,1290,26),(6500,1850,20),(6500,3000,31),
                    (6420,3650,25),(6500,4130,16),(6660,4780,18),(6640,5180,40),
                    (6500,6030,90),(6500,6450,90),(6500,7550,83),(6500,7880,83),(6500,8350,84),
                    (6500,9040,83),(6590,9390,66),(6830,10000,47)), "Spine",3,14);
                var coast = Pair(new Alignment((3630,7430,59),(3520,7770,55),(3060,8420,49),
                    (2860,8950,57),(2950,9520,53),(2920,10000,44)), "Coast",2,9);
                var narrows = Pair(new Alignment((3540,4650,19),(3490,5040,21),(3350,5610,30),
                    (3390,6020,38),(3510,6450,57),(3620,6830,56),(3630,7430,59)), "Narrows",5,13);

                Local(1,ring,10250,3000); Local(2,ring,10250,7150);
                Local(3,ring,8280,8350); Local(4,ring,5450,8350);
                Local(5,coast,3060,8420); Local(6,ring,3450,3000);
                Local(7,ring,4860,1850); Local(8,ring,7450,1850);
                Local(9,spine,6500,6450); Local(10,wash,5070,4130); Local(11,spine,6500,3000);
                for (int i = 1; i <= 11; i++)
                    if (terminals.TryGetValue(i,out int terminal)) Diamond(i,terminal);

                float belt = ring.forward.Axis.Near(6500,1850);
                foreach (var w in new[]{ring.forward,ring.reverse})
                {
                    float M(int exit) => exits[exit].station + (w.Sign > 0 ? -1 : 1) * (exit == 7 ? 390 : exit == 1 ? 310 : 335);
                    w.Count = d => d < M(4) || d > M(2) && d < M(1) || d > belt && d < M(7) ? 3 : 2;
                    Port(w,belt);
                }
                foreach (var w in new[] { spine.forward,spine.reverse })
                    w.Count = d => d < exits[9].station - w.Sign * 340 ? 3 : 2;

                Narrows(narrows.forward, ring.forward, ring.forward, coast.forward, wash.reverse);
                Narrows(narrows.reverse, ring.reverse, ring.reverse, coast.reverse, wash.forward);
                Bypass(wash.reverse,ring.reverse);
                Bypass(ring.forward,wash.forward);
                SystemCrossing("C", wash, ring,10250,4130);
                SystemCrossing("S", wash, spine,6500,4130);
                SystemCrossing("B", ring, spine,6500,1850);
                SystemCrossing("N", ring, spine,6500,8350);
                if (terminals.TryGetValue(9,out int crownTerminal)) CrownFlyover(crownTerminal);
                Gateway(coast,false); Gateway(spine,true); Gateway(spine,false); Gateway(wash,false);

                // One uninterrupted carriageway. No node exists opposite B, 11 or S:
                // neither the navigation graph nor NPC lane changes can cross the barrier.
                float start = 545, finish = spine.forward.Axis.Near(6640,5180) + 155;
                int begin = Port(spine.forward,start), end = Port(spine.forward,finish);
                expressRoad = AddStreet(begin,end,"Spine Express · next 9 Crown",1,
                    Follow(spine.forward,start,finish,begin,end,-11.7f),speed: 95 / 3.6f);
                city.Streets[expressRoad].Shoulder = 1.45f;
                trips.ExpressRoad = expressRoad;
                foreach (var way in ways) Mainlines(way);
                connectCrown?.Invoke();
                if (terminals.TryGetValue(1,out int juniperTerminal)) JuniperAccess(juniperTerminal);
                MeadowbrookRamp(ring.forward);
                Turns();
                trips.Gateways = gates.ToArray();
                trips.Movements = movements.ToArray();
            }
        }
    }
}
