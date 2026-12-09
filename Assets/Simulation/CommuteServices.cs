
using System;
using System.Collections.Generic;
using System.Linq;

namespace Commute.Simulation
{
    public sealed class Navigation
    {
        private readonly RoadNetwork graph;
        private readonly float[] perceived;
        private readonly Queue<float[]> reports = new();
        public int DelayReports = 3;
        public float Bias = .12f;
        public int[][] Routes { get; private set; } = Array.Empty<int[]>();
        public float Eta { get; private set; }
        private int lastNode = -1;
        private readonly HashSet<int> candidates = new();
        public int MatchedLane { get; private set; } = -1;
        public float Remaining { get; private set; }

        public void Match(System.Numerics.Vector3 position, System.Numerics.Vector3 bearing)
        {
            graph.Nearby(position, 35, candidates);
            int best = -1;
            float score = float.PositiveInfinity, remaining = 0;
            foreach (int id in candidates)
            {
                var lane = graph.Lanes[id];
                float along = lane.Project(position, out var point);
                float lateral = System.Numerics.Vector3.Distance(position, point);
                lane.At(along, out var forward);
                float alignment = System.Numerics.Vector3.Dot(forward, bearing);
                if (Math.Abs(point.Y - position.Y) > 2.4f || lateral > 34 || alignment < -.22f) continue;
                float value = lateral + (1 - alignment) * 8 + (id == MatchedLane ? -1.5f : 0);
                if (value >= score) continue;
                best = id; score = value; remaining = lane.Length - along;
            }
            if (best < 0 && MatchedLane >= 0)
            {
                var previous = graph.Lanes[MatchedLane];
                var center = graph.Nodes[previous.To];
                if (Math.Abs(position.Y - center.Y) < 4 &&
                    System.Numerics.Vector3.Distance(position, center) < 90)
                {
                    Remaining = 0;
                    return;
                }
            }
            MatchedLane = best;
            Remaining = remaining;
        }

        public string Guidance(int choice)
        {
            if (MatchedLane < 0) return "Find a nearby road";
            if (Routes.Length <= choice || Routes[choice].Length == 0) return "Work ahead - slow into arrival area";
            var lane = graph.Lanes[MatchedLane];
            var next = graph.Lanes[Routes[choice][0]];
            lane.At(lane.Length, out var entry);
            next.At(0, out var exit);
            float side = entry.Z * exit.X - entry.X * exit.Z;
            float straight = System.Numerics.Vector3.Dot(entry, exit);
            string turn = straight > .82f ? "Continue straight" : straight < -.8f ? "Turn around safely" :
                side > 0 ? "Turn right" : "Turn left";
            bool ramp = next.Class == RoadClass.Ramp && graph.Controls[next.To] == Control.Merge ||
                next.Class == RoadClass.Unclassified && !next.Freeway && next.Speed >= 20 && graph.Controls[next.To] == Control.Merge;
            if (ramp || !lane.Freeway && next.Freeway) turn += graph.Trips == null ? " onto I-5" : " onto the freeway";
            else if (lane.Freeway && !next.Freeway) turn += " to take the exit";
            else if (next.Freeway) turn += graph.Trips == null ? " on I-5" : " on the freeway";
            else if (next.Speed >= 17) turn += " onto the arterial";
            return turn + (Remaining >= 1000 ? $" in {Remaining / 1000f:F1} km" : $" in {Math.Max(0, Math.Round(Remaining / 10) * 10):F0} m");
        }

        public Navigation(RoadNetwork network)
        {
            graph = network;
            perceived = graph.Lanes.Select(lane => lane.Length / lane.Speed).ToArray();
        }

        public float Cost(int lane) => perceived[lane];

        private int[] FreewayRoute(int origin, int current, int[] fallback)
        {
            if (graph.Trips is { } region)
            {
                var incoming = graph.Lanes[current];
                if (Routes.Length > 1)
                {
                    int previous = Array.FindIndex(Routes[1], id =>
                        graph.Lanes[id].Road == incoming.Road && graph.Lanes[id].To == incoming.To);
                    if (previous >= 0) return Routes[1].Skip(previous + 1).ToArray();
                }
                int avoidReturn = incoming.From;
                if (System.Numerics.Vector3.Distance(graph.Nodes[origin], graph.Nodes[graph.Home]) < 1300)
                {
                    var access = graph.Route(origin, region.StackTransfer.Exit,
                        road => perceived[road.Id] * (road.Freeway ? 1 : 2), avoidReturn);
                    var transfer = graph.Route(region.StackTransfer.Exit, region.StackTransfer.Entrance,
                        road => perceived[road.Id]);
                    var local = graph.Route(region.StackTransfer.Entrance, graph.Work, road => perceived[road.Id]);
                    if (access.Length > 0 && transfer.Length > 0 && local.Length > 0)
                        return access.Concat(transfer).Concat(local).Select(id => graph.Lanes[id].Freeway
                            ? graph.OutsideLane[id] : id).ToArray();
                }
                return graph.Route(origin, graph.Work, road => perceived[road.Id] *
                    (road.Freeway || road.Class == RoadClass.Ramp ? 1 : 1.5f), avoidReturn);
            }
            var ramps = Enumerable.Range(0, graph.Nodes.Length)
                .Where(node => graph.Outgoing[node].Any(id => graph.Lanes[id].Freeway)).ToArray();
            int[] best = fallback;
            float bestCost = float.PositiveInfinity;
            float axis = MathF.Sign(graph.Nodes[graph.Work].X - graph.Nodes[graph.Home].X);
            if ((graph.Nodes[graph.Work].X - graph.Nodes[origin].X) * axis < 800) return fallback;
            int avoid = graph.Lanes[current].From;
            foreach (int entry in ramps)
            {
                if ((graph.Nodes[entry].X - graph.Nodes[origin].X) * axis < -600) continue;
                var access = graph.Route(origin, entry, road => road.Freeway ||
                    (road.From == origin && road.To == avoid) ? float.PositiveInfinity : perceived[road.Id]);
                if (access.Length == 0 && origin != entry) continue;
                foreach (int exit in ramps)
                {
                    if ((graph.Nodes[exit].X - graph.Nodes[entry].X) * axis < 1000) continue;
                    var freeway = graph.Route(entry, exit,
                        road => road.Freeway ? perceived[road.Id] : float.PositiveInfinity);
                    if (freeway.Length == 0) continue;
                    var local = graph.Route(exit, graph.Work,
                        road => road.Freeway ? float.PositiveInfinity : perceived[road.Id]);
                    if (local.Length == 0 && exit != graph.Work) continue;
                    float cost = access.Sum(id => perceived[id]) + freeway.Sum(id => perceived[id]) +
                        local.Sum(id => perceived[id]);
                    if (cost >= bestCost) continue;
                    bestCost = cost;
                    best = access.Concat(freeway.Select(id => graph.OutsideLane[id])).Concat(local).ToArray();
                }
            }
            return best;
        }

        public void Update(Traffic traffic, int lane, float remaining, int choice, bool sampleTraffic = true)
        {
            if (sampleTraffic && traffic.Tick % 40 == 0)
            {
                reports.Enqueue(graph.Lanes.Select(traffic.Cost).ToArray());
                if (reports.Count > DelayReports)
                {
                    var report = reports.Dequeue();
                    for (int i = 0; i < report.Length; i++)
                        perceived[i] = Math.Max(graph.Lanes[i].Length / graph.Lanes[i].Speed,
                            report[i] * (1 + Bias * MathF.Sin(i * 1.31f)));
                }
            }

            if (lane < 0) return;
            int origin = graph.Lanes[lane].To;
            if (lastNode != origin || traffic.Tick % 140 == 0)
            {
                lastNode = origin;
                var arterial = graph.Route(origin, graph.Work, road => perceived[road.Id] *
                    (road.Freeway ? 10 : road.Class == RoadClass.Arterial ||
                        road.Class == RoadClass.Unclassified && road.Speed >= 17 && road.Speed < 20 ? 1 : 2.7f));
                var freeway = FreewayRoute(origin, lane, arterial);
                var backroad = graph.Route(origin, graph.Work,
                    road => perceived[road.Id] * (road.Freeway || road.Class == RoadClass.Arterial || road.Class == RoadClass.Ramp ||
                        road.Class == RoadClass.Unclassified && road.Speed > 16 ? 5f : 1));
                if (backroad.SequenceEqual(arterial))
                {
                    var usedRoads = new HashSet<int>(arterial.Select(id => graph.Lanes[id].Road));
                    var alternative = graph.Route(origin, graph.Work,
                        road => perceived[road.Id] * (road.Freeway ? 9 : usedRoads.Contains(road.Road) ? 3 : 1));
                    if (alternative.Length > 0) backroad = alternative;
                }
                Routes = new[] { arterial, freeway, backroad };
                foreach (var route in Routes)
                    for (int i = 0; i < route.Length - 1; i++)
                        route[i] = graph.LaneForPocket(graph.Lanes[route[i]], graph.Lanes[route[i + 1]]).Id;
            }
            if (Routes.Length == 0) return;
            Eta = remaining * perceived[lane] / graph.Lanes[lane].Length
                + Routes[Math.Clamp(choice, 0, Routes.Length - 1)].Sum(id => perceived[id]);
        }
    }

    public sealed class Director
    {
        private readonly Random random;
        public readonly List<string> Events = new();
        public bool Enabled = true;
        public float Probability = .62f;
        public int Cooldown = 620;
        private int previousLane = -1, lane = -1, entered, nextEvent, expires;

        public Director(int seed) => random = new Random(seed ^ 0x63254);

        public void Step(Traffic traffic, int playerLane, int[] route, float remainingTime, bool force = false)
        {
            if (traffic.Tick >= expires || !Enabled)
            {
                traffic.SlowDriver = traffic.FastDriver = traffic.BoostNode = -1;
            }
            if (playerLane < 0) return;
            if (lane != playerLane)
            {
                previousLane = lane; lane = playerLane; entered = traffic.Tick;
            }

            if (!force && (!Enabled || traffic.Tick < nextEvent || remainingTime < 20 ||
                traffic.Tick % 85 != 0 || traffic.Tick - entered < 35)) return;
            if (!force && random.NextDouble() >= Probability)
            {
                nextEvent = traffic.Tick + 100;
                return;
            }
            var current = traffic.Network.Lanes[lane];
            var old = previousLane >= 0 ? traffic.Network.Lanes[previousLane] : null;
            var slower = traffic.Drivers.FirstOrDefault(car => !car.Displaced && car.Lane == lane && car.Speed > 4);
            var faster = traffic.Drivers.FirstOrDefault(car => old != null && old.Road == current.Road
                && car.Lane == previousLane && !car.Displaced);
            if (slower != null && (old?.Road == current.Road || force))
            {
                traffic.SlowDriver = slower.Id;
                traffic.FastDriver = faster?.Id ?? -1;
                AddEvent(traffic.Tick, "Lane pace changed on road " + current.Road);
            }
            else if (route.Length > 0)
            {
                var ahead = traffic.Network.Lanes[route[Math.Min(route.Length - 1, 1)]];
                traffic.BoostNode = ahead.From;
                traffic.RequestSignalDelay(ahead.To);
                AddEvent(traffic.Tick, "Demand shifted toward junction " + ahead.From);
            }
            else return;
            expires = traffic.Tick + 260;
            nextEvent = traffic.Tick + Cooldown + random.Next(150);
        }

        private void AddEvent(int tick, string description)
        {
            Events.Add((tick * Traffic.Dt).ToString("F1") + "s  " + description);
            if (Events.Count > 60) Events.RemoveAt(0);
        }
    }

    public sealed class CommuteRun
    {
        public float Elapsed { get; private set; }
        public float Arrival { get; private set; } = -1;
        public const float Deadline = 420;
        public void ApplyPenalty(float seconds)
        {
            if (Arrival < 0) Elapsed += Math.Max(0, seconds);
        }
        public void Step(float seconds, bool inArrivalZone, float speed)
        {
            if (Arrival >= 0) return;
            Elapsed += seconds;
            if (inArrivalZone && speed < 3) Arrival = Elapsed;
        }
    }
}

