
using System;
using System.Collections.Generic;
using System.Linq;

namespace Commute.Simulation
{
    public sealed class Director
    {
        private readonly Random random;
        public readonly List<string> Events = new();
        public bool Enabled = true;
        public float Probability = .62f;
        public int Cooldown = 620;
        private int previousLane = -1, lane = -1, entered, nextEvent, expires;

        public Director(int seed) => random = new Random(seed ^ 0x63254);

        public void Step(Traffic traffic, int playerLane, float remainingTime, bool force = false, bool arrived = false)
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
            else if (!arrived && DemandLane(traffic, current) is { } ahead)
            {
                traffic.BoostNode = ahead.From;
                traffic.RequestSignalDelay(ahead.To);
                AddEvent(traffic.Tick, "Demand shifted toward junction " + ahead.From);
            }
            else return;
            expires = traffic.Tick + 260;
            nextEvent = traffic.Tick + Cooldown + random.Next(150);
        }

        private static Lane DemandLane(Traffic traffic, Lane current)
        {
            var network = traffic.Network;
            if (current.To == network.Work) return null;

            var distance = new float[network.Lanes.Length];
            Array.Fill(distance, float.PositiveInfinity);
            var previous = new int[network.Lanes.Length];
            var open = new SortedSet<(float cost, int lane)> { (0, current.Id) };
            distance[current.Id] = 0;
            while (open.Count > 0)
            {
                var entry = open.Min;
                open.Remove(entry);
                if (entry.cost != distance[entry.lane]) continue;
                if (network.Lanes[entry.lane].To == network.Work)
                {
                    // Target the second lane ahead, or the first if it reaches work.
                    int ahead = entry.lane;
                    while (previous[ahead] != current.Id && previous[previous[ahead]] != current.Id)
                        ahead = previous[ahead];
                    return network.Lanes[ahead];
                }
                foreach (int next in network.LegalMovements[entry.lane])
                {
                    float cost = entry.cost + traffic.Cost(network.Lanes[next]);
                    if (cost >= distance[next]) continue;
                    distance[next] = cost;
                    previous[next] = entry.lane;
                    open.Add((cost, next));
                }
            }
            return null;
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

