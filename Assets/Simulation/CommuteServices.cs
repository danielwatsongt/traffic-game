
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

        public Navigation(RoadNetwork network)
        {
            graph = network;
            perceived = graph.Lanes.Select(lane => lane.Length / lane.Speed).ToArray();
        }

        public float Cost(int lane) => perceived[lane];

        public void Update(Traffic traffic, int lane, float remaining, int choice)
        {
            if (traffic.Tick % 40 == 0)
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
                var fastest = graph.Route(origin, graph.Work, road => perceived[road.Id]);
                var freeway = graph.Route(origin, graph.Work,
                    road => perceived[road.Id] * (road.Freeway ? 1 : 3.4f));
                var backroad = graph.Route(origin, graph.Work,
                    road => perceived[road.Id] * (road.Freeway || road.Speed > 16 ? 5f : 1));
                if (backroad.SequenceEqual(fastest))
                {
                    var usedRoads = new HashSet<int>(fastest.Select(id => graph.Lanes[id].Road));
                    var alternative = graph.Route(origin, graph.Work,
                        road => perceived[road.Id] * (road.Freeway ? 9 : usedRoads.Contains(road.Road) ? 3 : 1));
                    if (alternative.Length > 0) backroad = alternative;
                }
                Routes = new[] { fastest, freeway, backroad };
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
        public void Step(float seconds, bool inArrivalZone, float speed)
        {
            if (Arrival >= 0) return;
            Elapsed += seconds;
            if (inArrivalZone && speed < 3) Arrival = Elapsed;
        }
    }
}

