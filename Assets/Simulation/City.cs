
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class City
    {
        public sealed class Street
        {
            public int From, To, Lanes;
            public float Width, Speed, Bend;
            public bool Freeway, OneWay, Distributor, Divided;
            public RoadClass Class;
            public string Name;
            public int PocketAt = -1;
            public Vector3[] Center, Pavement;
            public Vector3[] Alignment;
            public bool Structure;
            public float Shoulder = 1.15f;
            public bool Shared;
            public float[] CrossGrade;
            public bool CurbBays;
            public bool HasParking => CurbBays || (Class == RoadClass.Local || Class == RoadClass.Collector) &&
                (From * 3 + To) % 7 == 0;
            public bool HasParkingChicane => !CurbBays && HasParking && Class == RoadClass.Local && (From + To) % 13 == 0;
            public float HalfPavement => Width * Lanes * (OneWay ? .5f : 1) +
                (HasParking ? 2.75f : Shoulder);
            public bool Elevated;
        }

        public readonly List<Vector3> Nodes = new();
        public readonly List<Control> Controls = new();
        public readonly List<Street> Streets = new();
        public int Home, Work;
        internal RegionalTrips Trips;
        public int? WorldSeed;
        public float FrontageDensity = 1;
        public const float HalfSize = 2000;
        private const float FreewayTaper = 43;
        public float WorldHalfSize { get; private set; } = HalfSize;
        public RailLayout Rail { get; private set; }
        public RegionalTerrain Terrain { get; private set; }
        public const float RoadHeight = .10f;
        public const float GuardrailDrop = 2.6f;
        public Vector3[][] JunctionEdges { get; private set; }

        public static Vector3 Right(Vector3[] points, int i)
        {
            Vector3 tangent = points[Math.Min(i + 1, points.Length - 1)] - points[Math.Max(i - 1, 0)];
            return Vector3.Normalize(new Vector3(tangent.Z, 0, -tangent.X));
        }

        public static Vector3 DeckPoint(Street road, int i, float offset)
        {
            var p = road.Pavement[i] + Right(road.Pavement, i) * offset;
            p.Y += road.CrossGrade[i] * offset;
            return p;
        }

        public int Junction(float x, float z, Control control, float elevation = 0)
        {
            Nodes.Add(new Vector3(x, GroundAt(x, z) + elevation, z));
            Controls.Add(control);
            return Nodes.Count - 1;
        }

        public void Road(int from, int to, float speed, int lanes = 1, float bend = 0,
            bool freeway = false, bool oneWay = false, RoadClass roadClass = RoadClass.Unclassified, string name = null)
        {
            Streets.Add(new Street { From = from, To = to, Lanes = lanes,
                Speed = speed, Width = freeway ? 3.7f : 3.5f, Bend = bend,
                Freeway = freeway, OneWay = oneWay, Class = roadClass, Name = name });
        }

        public static float Ground(float x, float z) =>
            12 * MathF.Sin(x / 330) * MathF.Sin(z / 420) +
            7 * MathF.Cos((x - z) / 280) + 15 * MathF.Sin(z / 650);

        public float GroundAt(float x, float z) => Terrain?.Height(x, z) ?? Ground(x, z);

        public RoadNetwork Bake()
        {
            Terrain?.ClearSeamCuts();
            var lanes = new List<Lane>();
            // Append only the new outside lanes so existing replay and debug lane IDs stay stable.
            var weavingLanes = new List<Lane>();
            int firstWeavingLane = Trips == null ? 0 :
                Streets.Sum(road => road.Lanes * (road.OneWay ? 1 : 2)) - Trips.WeavingRoads.Count;
            var approaches = Nodes.Select(_ => new List<(Street road, Vector3 direction)>()).ToArray();
            foreach (var road in Streets)
            {
                var delta = Nodes[road.To] - Nodes[road.From];
                var lateral = Vector3.Normalize(new Vector3(delta.Z, 0, -delta.X));
                var bend = lateral * (MathF.PI * road.Bend);
                delta.Y = 0;
                bool uphillRamp = Controls[road.From] != Control.Merge && Controls[road.To] == Control.Merge;
                Vector3 start = uphillRamp ? delta : delta + bend, end = -delta + bend;
                if (road.Alignment is { } alignment)
                {
                    start = alignment[1] - alignment[0];
                    end = alignment[alignment.Length - 2] - alignment[alignment.Length - 1];
                    start.Y = end.Y = 0;
                }
                approaches[road.From].Add((road, Vector3.Normalize(start)));
                approaches[road.To].Add((road, Vector3.Normalize(end)));
            }
            var trims = new float[Nodes.Count];
            for (int node = 0; node < Nodes.Count; node++)
            {
                var mouths = approaches[node];
                trims[node] = mouths.Count == 0 ? 0 : mouths.Max(item => item.road.HalfPavement + 3);
                if (IsBreakwater && mouths.Any(m => m.road.Name is "Ranch" or "Milk" or "Yard" or "Airport" or "High" or "West" or "Produce"))
                {
                    // At the Shore T, Yard only needs room for turns onto
                    // the arterial. Keep the longer apron at freight crossings.
                    bool sideStop = Controls[node] == Control.Priority && mouths.Count == 3 &&
                        mouths.Any(m => m.road.Name == "Yard");
                    trims[node] = Math.Max(trims[node], sideStop ? 15 : 21);
                }
                for (int i = 0; i < mouths.Count; i++)
                for (int j = i + 1; j < mouths.Count; j++)
                {
                    float angle = MathF.Acos(Math.Clamp(Vector3.Dot(mouths[i].direction, mouths[j].direction), -1, 1));
                    if (angle > MathF.PI * .55f) continue;
                    float required = (mouths[i].road.HalfPavement + mouths[j].road.HalfPavement + 2) /
                        (2 * MathF.Tan(Math.Max(.12f, angle * .5f)));
                    trims[node] = Math.Max(trims[node], Math.Min(required, Terrain != null ? 115 : 78));
                }
            }
            if (Trips?.MergeNames != null)
            {
                foreach (int node in Trips.MergeNames.Keys.Concat(Trips.ExitPocketStarts))
                    trims[node] = Math.Max(trims[node], FreewayTaper);
                foreach (int node in Trips.FreewayPorts)
                {
                    // Breakwater's forks include five-lane splits and parallel
                    // collector roads. Keep the full mouth clear of both bridges.
                    if (IsBreakwater)
                    {
                        if (approaches[node].Count > 2)
                        {
                            int minimum = approaches[node].Any(a => a.road.Distributor || a.road.Lanes >= 5) ? 72 : 54;
                            trims[node] = Math.Max(minimum, Math.Min(82,trims[node]));
                        }
                        continue;
                    }
                    var incoming = approaches[node].Where(mouth => mouth.road.To == node).ToArray();
                    if (incoming.Any(m => m.road.Freeway) && incoming.Any(m => !m.road.Freeway))
                        trims[node] = Math.Min(trims[node], 24);
                }
            }

            for (int roadId = 0; roadId < Streets.Count; roadId++)
            {
                var road = Streets[roadId];
                if (road.Alignment == null || Trips?.WeavingRoads.Contains(roadId) == true) continue;
                float length = road.Alignment.Zip(road.Alignment.Skip(1), Vector3.Distance).Sum();
                trims[road.From] = Math.Min(trims[road.From], length * .43f);
                trims[road.To] = Math.Min(trims[road.To], length * .43f);
            }
            var mouthShifts = new Dictionary<(Street street, int node), Vector3>();
            if (IsBreakwater)
            {
                for (int node = 0; node < Nodes.Count; node++)
                {
                    var arms = approaches[node];
                    if (Controls[node] is not (Control.Signal or Control.Yield or Control.Priority) ||
                        arms.Count < 3 || arms.Any(m => m.road.Alignment == null)) continue;
                    // The Blue Line station at Crown and Radio occupies the
                    // space between the existing stop lines. Keep its rail envelope.
                    if (approaches[node].Any(m => m.road.Name == "Radio") &&
                        approaches[node].Any(m => m.road.Name == "Crown")) continue;
                    // Allow a short corner beyond the widest road, with enough
                    // perimeter to fit all mouths at multi-arm ramp terminals.
                    float width = arms.Max(m => m.road.HalfPavement) + 3;
                    float perimeter = arms.Sum(m => 2 * m.road.HalfPavement + 3);
                    float limit = Math.Max(width, perimeter / (2 * MathF.PI) + 1);
                    // Swept trailers need the original corner clearances on
                    // Produce and Ranch, and at both ends of the short Yard block.
                    if (arms.Any(m => m.road.Name is "Produce" or "Ranch")) continue;
                    if (arms.Any(m => m.road.Name == "Yard" &&
                        Vector3.Distance(Nodes[m.road.From], Nodes[m.road.To]) < 100))
                        continue;
                    if (arms.Any(m => m.road.Name == "Terminal")) limit = Math.Max(limit, 22);
                    if (trims[node] <= limit) continue;
                    trims[node] = limit;
                    CompactJunction(node, limit, arms.Select(m => m.road), mouthShifts);
                }
            }
            var edges = Nodes.Select(_ => new List<Vector3>()).ToArray();
            var grades = Nodes.Select(node => new Vector3(
                (GroundAt(node.X + 1, node.Z) - GroundAt(node.X - 1, node.Z)) * .5f, 0,
                (GroundAt(node.X, node.Z + 1) - GroundAt(node.X, node.Z - 1)) * .5f)).ToArray();
            var junctions = Nodes.ToArray();
            for (int node = 0; node < junctions.Length; node++)
            {
                var center = junctions[node];
                if (Terrain != null)
                {
                    var primary = approaches[node].Select(mouth => mouth.road)
                        .Where(road => road.Alignment != null)
                        .OrderByDescending(road => road.Freeway).ThenByDescending(road => road.Lanes)
                        .ThenByDescending(road => road.Speed).FirstOrDefault();
                    grades[node] = primary == null ? Vector3.Zero : ProfileGradient(primary, node);
                    continue;
                }
                float lift = 0;
                for (int angle = 0; angle < 12; angle++)
                {
                    float bearing = angle * MathF.PI / 6;
                    var sample = new Vector3(MathF.Cos(bearing), 0, MathF.Sin(bearing)) * trims[node];
                    lift = Math.Max(lift, GroundAt(center.X + sample.X, center.Z + sample.Z) -
                        (center.Y + Vector3.Dot(grades[node], sample)));
                }
                junctions[node].Y += Math.Min(.8f, lift);
            }
            for (int roadId = 0; roadId < Streets.Count; roadId++)
            {
                var road = Streets[roadId];
                Vector3 a = Nodes[road.From], b = Nodes[road.To], difference = b - a;
                var normal = Vector3.Normalize(new Vector3(difference.Z, 0, -difference.X));
                int segments = Math.Clamp((int)(difference.Length() / 5), 8, 350);
                var center = road.Alignment ?? new Vector3[segments + 1];
                bool uphillRamp = Controls[road.From] != Control.Merge && Controls[road.To] == Control.Merge;
                for (int i = 0; road.Alignment == null && i <= segments; i++)
                {
                    float t = (float)i / segments;
                    float curve = uphillRamp ? MathF.PI * t * t * (1 - t) : MathF.Sin(MathF.PI * t);
                    var point = Vector3.Lerp(a, b, t) + normal * (road.Bend * curve);
                    point.Y = GroundAt(point.X, point.Z) + (a.Y - GroundAt(a.X, a.Z)) * (1 - t)
                        + (b.Y - GroundAt(b.X, b.Z)) * t;
                    center[i] = point;
                }
                road.Center = center;
                road.Elevated = road.Structure || Controls[road.From] == Control.Merge || Controls[road.To] == Control.Merge;
                // Let each lane transition use its full approach or exit taper.
                // Only the short straight between them needs a minimal seam.
                bool weave = Trips?.WeavingRoads.Contains(roadId) == true;
                var firstPoint = Trim(center, weave ? 1 : trims[road.From], false, out int first);
                var lastPoint = Trim(center, weave ? 1 : trims[road.To], true, out int last);
                var deck = new List<Vector3> { firstPoint };
                for (int i = first; i <= last; i++)
                    if (Vector3.DistanceSquared(deck[deck.Count - 1], center[i]) > .0001f &&
                        Vector3.DistanceSquared(center[i], lastPoint) > .0001f)
                        deck.Add(center[i]);
                deck.Add(lastPoint);
                if (mouthShifts.TryGetValue((road, road.From), out var fromShift)) ShiftApproach(deck, fromShift, false);
                if (mouthShifts.TryGetValue((road, road.To), out var toShift)) ShiftApproach(deck, toShift, true);
                firstPoint = deck[0];
                lastPoint = deck[^1];
                road.Pavement = deck.ToArray();
                road.CrossGrade = new float[deck.Count];
                bool reviseCut = false;
                for (int i = 0; i < deck.Count; i++)
                {
                    Vector3 p = road.Pavement[i];
                    Vector3 right = Right(road.Pavement, i);
                    float start = Fade(Vector3.Distance(p, firstPoint) - ProfileSeam(road.From));
                    float finish = Fade(Vector3.Distance(p, lastPoint) - ProfileSeam(road.To));
                    if (Terrain != null && start + finish > 1)
                    {
                        float weight = start + finish;
                        start /= weight;
                        finish /= weight;
                    }
                    float startPlane = junctions[road.From].Y + Vector3.Dot(grades[road.From], p - junctions[road.From]);
                    float finishPlane = junctions[road.To].Y + Vector3.Dot(grades[road.To], p - junctions[road.To]);
                    float adjustment = (startPlane - p.Y) * start + (finishPlane - p.Y) * finish;
                    p.Y += adjustment;
                    road.Pavement[i] = p;
                    reviseCut |= adjustment < -.25f;
                    if (road.Alignment != null)
                    {
                        road.CrossGrade[i] = Vector3.Dot(grades[road.From] * start + grades[road.To] * finish, right);
                        continue;
                    }
                    float crossGrade = (GroundAt(p.X + right.X, p.Z + right.Z) -
                        GroundAt(p.X - right.X, p.Z - right.Z)) * .5f;
                    road.CrossGrade[i] = Vector3.Dot(grades[road.From] * start + grades[road.To] * finish, right)
                        + crossGrade * Math.Max(0, 1 - start - finish);
                }
                if (IsBreakwater && (road.Freeway || road.Class == RoadClass.Ramp)) EaseBreakwaterRamp(road);
                if (reviseCut && Terrain != null) Terrain.FitRoad(road, pavement: true);
                int finishIndex = road.Pavement.Length - 1;
                edges[road.From].Add(DeckPoint(road, 0, -road.HalfPavement));
                edges[road.From].Add(DeckPoint(road, 0, road.HalfPavement));
                edges[road.To].Add(DeckPoint(road, finishIndex, -road.HalfPavement));
                edges[road.To].Add(DeckPoint(road, finishIndex, road.HalfPavement));
                center = road.Pavement;
                segments = center.Length - 1;

                for (int direction = 1; direction >= (road.OneWay ? 1 : -1); direction -= 2)
                {
                    int startId = lanes.Count;
                    for (int lane = 0; lane < road.Lanes; lane++)
                    {
                        var points = new Vector3[center.Length];
                        for (int i = 0; i < points.Length; i++)
                        {
                            int source = direction > 0 ? i : points.Length - 1 - i;
                            float offset = road.OneWay ? lane - (road.Lanes - 1) * .5f : lane + .5f;
                            float lateral = direction * road.Width * offset;
                            if ((road.HasParkingChicane || road.Shared))
                            {
                                var middle = center[center.Length / 2];
                                float blend = Math.Clamp((30 - Vector3.Distance(center[source], middle)) / 23, 0, 1);
                                blend = blend * blend * (3 - 2 * blend);
                                lateral += ((road.Shared ? 0 : -1.6f) - lateral) * blend;
                            }
                            points[i] = DeckPoint(road, source, lateral);
                        }
                        int from = direction > 0 ? road.From : road.To;
                        int to = direction > 0 ? road.To : road.From;
                        bool extension = weave && lane == road.Lanes - 1;
                        var target = extension ? weavingLanes : lanes;
                        target.Add(new Lane(extension ? firstWeavingLane + target.Count : target.Count, from, to, roadId,
                            lane > 0 ? startId + lane - 1 : -1, lane,
                            points, road.Width, road.Speed, road.Freeway, road.Class,
                            (road.HasParkingChicane || road.Shared) ? (direction == 1 ? center.Length / 2 :
                                center.Length - 1 - center.Length / 2) : -1, road.PocketAt == to && lane == 0, road.Distributor,
                            Terrain != null && (road.Freeway && lane >= 2 || road.Distributor && lane >= 1), road.Name));
                    }
                }
            }
            lanes.AddRange(weavingLanes);
            JunctionEdges = edges.Select((edge, index) =>
            {
                if (edge.Count == 2)
                {
                    var node = junctions[index];
                    if (IsFreewayRevolution && index == Home)
                    {
                        // Preserve the exact mouth chord and wrap the turning head behind it.
                        var towardMouth = Vector3.Normalize(new Vector3(
                            (edge[0].X + edge[1].X) * .5f - node.X, 0,
                            (edge[0].Z + edge[1].Z) * .5f - node.Z));
                        var across = new Vector3(towardMouth.Z, 0, -towardMouth.X);
                        const float radius = 11.5f;
                        for (int i = 0; i <= 24; i++)
                        {
                            float angle = MathF.PI * (.38f + i * 1.24f / 24);
                            var offset = radius * (towardMouth * MathF.Cos(angle) + across * MathF.Sin(angle));
                            edge.Add(node + offset + Vector3.UnitY * Vector3.Dot(grades[index], offset));
                        }
                        return ConvexOutline(edge, node);
                    }
                    var lateral = (edge[1] - edge[0]) * .85f;
                    var approach = Vector3.Normalize((edge[0] + edge[1]) * .5f - node);
                    edge.Add(node - approach * 4 + lateral);
                    edge.Add(node - approach * 4 - lateral);
                }
                var origin = junctions[index];
                if (IsFreewayRevolution && edge.Count == 4 && Controls[index] != Control.Merge &&
                    approaches[index].All(mouth => mouth.road.Structure) &&
                    origin.Y - GroundAt(origin.X, origin.Z) >= GuardrailDrop)
                    WidenElevatedBend(edge, origin, grades[index]);
                return ConvexOutline(edge, origin);
            }).ToArray();
            var network = new RoadNetwork(junctions, lanes.ToArray(), Controls.ToArray(), Home, Work, JunctionEdges, Trips);
            if (IsFreewayRevolution) network.Rail = Rail = new RailLayout(this, network);
            if (IsBreakwater)
            {
                network.Drawbridge = new WestDrawbridge(drawbridgeStreet, network, Streets.IndexOf(drawbridgeStreet));
                network.BuildFacilities(this);
                network.CompileManifest();
            }
            network.BindConstraints(this);
            if (IsFreewayRevolution) network.Crosswalks = new CrossingLayout(this, network);
            return network;
        }

        private static void WidenElevatedBend(List<Vector3> edge, Vector3 node, Vector3 grade)
        {
            // Points arrive in pairs, one pair for each road mouth. Keep their
            // exact chords so the road openings stay free of guardrails.
            var first = (edge[0] + edge[1]) * .5f - node;
            var second = (edge[2] + edge[3]) * .5f - node;
            first = Vector3.Normalize(new Vector3(first.X, 0, first.Z));
            second = Vector3.Normalize(new Vector3(second.X, 0, second.Z));
            if (Vector3.Dot(first, second) < -.7f) return;

            var outward = -Vector3.Normalize(first + second);
            var a = Vector3.Dot(edge[0] - edge[1], outward) > 0 ? edge[0] : edge[1];
            var b = Vector3.Dot(edge[2] - edge[3], outward) > 0 ? edge[2] : edge[3];
            var shoulder = outward * 4.5f;
            shoulder.Y = Vector3.Dot(grade, shoulder);
            edge.Add(Vector3.Lerp(a, b, .25f) + shoulder);
            edge.Add(Vector3.Lerp(a, b, .75f) + shoulder);
        }

        private static Vector3 ProfileGradient(Street road, int node)
        {
            var line = road.Alignment;
            bool forward = node == road.From;
            int step = Math.Min(4, line.Length - 1);
            var delta = forward ? line[step] - line[0] : line[line.Length - 1 - step] - line[line.Length - 1];
            var horizontal = new Vector3(delta.X, 0, delta.Z);
            float distance = Math.Max(.1f, horizontal.Length());
            return horizontal / distance * Math.Clamp(delta.Y / distance, -.085f, .085f);
        }

        // The shoulder and the neighbouring travel lane can share pavement beyond
        // the nominal merge mouth. Keep both strips on the junction plane there.
        private float ProfileSeam(int node) => Terrain == null ? 0 : Controls[node] == Control.Merge ? 24 : 6;

        private static float Fade(float distance)
        {
            float value = Math.Clamp(1 - distance / 35, 0, 1);
            return value * value * (3 - 2 * value);
        }

        // On an acute approach, move the two conflicting mouths apart locally.
        // Extending every stop line to clear that pair leaves a plaza in the middle.
        private void CompactJunction(int node, float trim, IEnumerable<Street> streets,
            Dictionary<(Street, int), Vector3> shifts)
        {
            var mouths = streets.Select(road =>
            {
                bool reverse = road.To == node;
                var point = Trim(road.Alignment, trim, reverse, out int next);
                var delta = road.Alignment[next] - point;
                if (delta.LengthSquared() < .0001f) delta = road.Alignment[next + (reverse ? -1 : 1)] - point;
                var right = Vector3.Normalize(new Vector3(delta.Z, 0, -delta.X));
                var p = point - Nodes[node];
                return (road, point, right, angle: MathF.Atan2(p.X, p.Z));
            }).OrderBy(m => m.angle).ToArray();
            var offsets = new float[mouths.Length];
            for (int pass = 0; pass < 12; pass++)
            {
                bool moved = false;
                for (int i = 0; i < mouths.Length; i++)
                {
                    int j = (i + 1) % mouths.Length;
                    var a = mouths[i];
                    var b = mouths[j];
                    if (Vector3.Dot(a.right, b.right) < 0) continue;
                    // The two halves of Crown already have a surveyed median.
                    if (a.road.Divided && b.road.Divided && a.road.Name == b.road.Name) continue;
                    var edgeA = a.point + a.right * (offsets[i] + a.road.HalfPavement);
                    var edgeB = b.point + b.right * (offsets[j] - b.road.HalfPavement);
                    var across = Vector3.Normalize(a.right + b.right);
                    float gap = Vector3.Dot(edgeB - edgeA, across);
                    if (gap >= 2.99f) continue;
                    float adjust = (3 - gap) / Vector3.Dot(a.right + b.right, across);
                    offsets[i] -= adjust;
                    offsets[j] += adjust;
                    moved = true;
                }
                if (!moved) break;
            }
            for (int i = 0; i < mouths.Length; i++)
                if (offsets[i] != 0) shifts[(mouths[i].road, node)] = mouths[i].right * offsets[i];
        }

        private static void ShiftApproach(List<Vector3> deck, Vector3 shift, bool reverse)
        {
            int end = reverse ? deck.Count - 1 : 0;
            var origin = deck[end];
            float length = Math.Min(95, Vector3.Distance(origin, deck[reverse ? 0 : ^1]) * .45f);
            for (int j = 0; j < deck.Count; j++)
            {
                int index = reverse ? end - j : j;
                float t = Vector3.Distance(origin, deck[index]) / length;
                if (t >= 1) break;
                deck[index] += shift * (1 - t * t * (3 - 2 * t));
            }
        }

        private static Vector3[] ConvexOutline(List<Vector3> points, Vector3 origin)
        {
            if (points.Count < 3) return points.ToArray();
            var sorted = points.OrderBy(p => p.X).ThenBy(p => p.Z).ToArray();
            var chain = new List<Vector3>();
            void Push(Vector3 point, int minimum)
            {
                while (chain.Count >= minimum + 2)
                {
                    var a = chain[chain.Count - 1] - chain[chain.Count - 2];
                    var b = point - chain[chain.Count - 1];
                    if (a.X * b.Z - a.Z * b.X > .00001f) break;
                    chain.RemoveAt(chain.Count - 1);
                }
                chain.Add(point);
            }
            foreach (var point in sorted) Push(point, 0);
            int boundary = chain.Count - 1;
            for (int i = sorted.Length - 2; i >= 0; i--) Push(sorted[i], boundary);
            chain.RemoveAt(chain.Count - 1);
            return chain.OrderBy(p => MathF.Atan2(p.X - origin.X, p.Z - origin.Z)).ToArray();
        }

        private static Vector3 Trim(Vector3[] points, float distance, bool reverse, out int boundary)
        {
            int step = reverse ? -1 : 1;
            int index = reverse ? points.Length - 1 : 0;
            for (int i = 1; i < points.Length; i++)
            {
                int next = index + step;
                float length = Vector3.Distance(points[index], points[next]);
                if (distance < length)
                {
                    boundary = next;
                    return Vector3.Lerp(points[index], points[next], distance / length);
                }
                distance -= length;
                index = next;
            }
            throw new InvalidOperationException("Road shorter than junction setback.");
        }

        public static City FirstCommute()
        {
            var city = new City();
            float[] xs = { -1760, -1170, -580, 80, 700, 1250, 1770 };
            float[] zs = { -1570, -900, -270, 530, 1290 };
            var nodes = new int[xs.Length, zs.Length];
            for (int x = 0; x < xs.Length; x++)
            for (int z = 0; z < zs.Length; z++)
            {
                float jitter = MathF.Sin(x * 6 + z * 9) * 76;
                nodes[x, z] = city.Junction(xs[x] + jitter, zs[z] + jitter,
                    z == 2 ? Control.Signal : (x + z) % 3 == 0 ? Control.Stop : Control.Yield);
            }
            for (int x = 0; x < xs.Length; x++)
            for (int z = 0; z < zs.Length; z++)
            {
                if (x + 1 < xs.Length)
                    city.Road(nodes[x, z], nodes[x + 1, z], z == 2 ? 18 : z == 1 ? 13 : 15,
                        z == 2 ? 2 : 1, MathF.Sin(x + z * 2) * (z == 0 ? 95 : 45),
                        oneWay: z == 4 && x == 4);
                if (z + 1 < zs.Length && (x == 0 || x == 6 || (x + z) % 3 == 0) &&
                    (z != 3 || x is 0 or 3 or 6))
                    city.Road(nodes[x, z], nodes[x, z + 1], 14, bend: MathF.Sin(x * 2 + z) * 42);
            }
            int[] highway =
            {
                city.Junction(-1870, 460, Control.Merge, 10),
                city.Junction(-1260, 1150, Control.Merge, 12),
                city.Junction(-500, 1650, Control.Merge, 18),
                city.Junction(400, 1650, Control.Merge, 18),
                city.Junction(1260, 1080, Control.Merge, 12),
                city.Junction(1870, 310, Control.Merge, 10)
            };
            for (int i = 1; i < highway.Length; i++)
                city.Road(highway[i - 1], highway[i], 32, 3, MathF.Sin(i * .7f) * 140, true, name: "I-5");
            city.Road(nodes[0, 3], highway[0], 21, bend: 50, name: "I-5 west ramp");
            city.Road(nodes[1, 3], highway[1], 21, bend: -310, name: "I-5 northwest ramp");
            city.Road(nodes[4, 4], highway[3], 21, bend: -155, name: "I-5 north ramp");
            city.Road(nodes[5, 3], highway[4], 21, bend: -60, name: "I-5 northeast ramp");
            int eastExit = city.Junction(1940, -190, Control.Yield);
            city.Road(eastExit, highway[5], 21, bend: 38, name: "I-5 east ramp");
            city.Road(nodes[6, 2], eastExit, 14, bend: 10);
            var civic = city.Nodes[nodes[3, 2]];
            int northCourt = city.Junction(civic.X + 12, civic.Z + 95, Control.Stop);
            int southCourt = city.Junction(civic.X - 13, civic.Z - 115, Control.Stop);
            city.Road(nodes[3, 2], northCourt, 10);
            city.Road(nodes[3, 2], southCourt, 10);
            city.Home = nodes[0, 2];
            city.Work = nodes[6, 2];
            return city;
        }
    }
}

