using System;
using System.Numerics;
using System.Collections.Generic;

namespace Commute.Simulation
{
    public sealed class DemandPower : DirectorPower
    {
        public DemandPower() : base("demand", "Corridor demand", "demand", 13, 340, .68f) { }
        public override float Fit(DirectorContext c) => 1.5f;
        public override Intervention Propose(DirectorContext context, out string blocker) =>
            context.Traffic.ProposeDemand(context, out blocker);
    }

    public sealed partial class Traffic
    {
        // Only successful normal trips become candidates. The routing cache clears every
        // ten seconds, so retain a bounded window of immutable route arrays across clears.
        private readonly int[][] recentTrips = new int[512][];
        private int tripCursor;
        private DemandBias demandBias;
        public int DirectedTrips { get; private set; }

        public int DirectedArrivals { get; private set; }
        private sealed class DemandBias
        {
            public int Origin, Destination, Corridor, Limit, Count, NextAttempt;
            public bool Attempt;
            public int AcceptUntil, Cursor, Arrivals, ArrivalTick;
            public readonly List<(int from, int to, float lead)> Sources = new();
            public readonly List<(Driver car, int generation)> Inbound = new();
        }

        private void RecordDemandTrip(Driver car, int source)
        {
            var bias = demandBias;
            if (bias != null && bias.Attempt && source == bias.Origin && car.Destination == bias.Destination)
            {
                bias.Inbound.Add((car, car.TripGeneration));
                bias.Count++;
                DirectedTrips++;
                return;
            }
            recentTrips[tripCursor] = car.Route;
            tripCursor = (tripCursor + 1) % recentTrips.Length;
        }

        private bool HasDemandRoom(int id)
        {
            var lane = Network.Lanes[id];
            return !BlockedJunctions.Contains(lane.To) && Count(id) * 10 + 12 < lane.Length &&
                (Count(id) < 2 || speeds[id] > lane.Speed * .28f) && DownstreamClear(id);
        }

        private bool OriginHidden(int source)
        {
            if (!(VisibilityCenter is Vector3 viewer)) return true;
            // SpawnTrip may choose a parallel lane or a turn pocket, all starting
            // near the origin. Keep the whole throat outside the visible region.
            float reserve = RetirementRange + 60;
            return Vector3.DistanceSquared(viewer, Network.Nodes[source]) > reserve * reserve;
        }

        // Called only for a normal replacement slot after the ordinary OD roll.
        // Never create a slot, relocate a driver, bypass SpawnTrip or draw extra RNG.
        private void ApplyDemand(ref int source, ref int destination)
        {
            var b = demandBias;
            if (b == null) return;
            b.Attempt = false;
            if (InitialFill || Tick >= b.AcceptUntil || Tick < b.NextAttempt || b.Count >= b.Limit ||
                !DemandStorage(b.Corridor)) return;
            b.NextAttempt = Tick + 6;
            for (int n = 0; n < b.Sources.Count; ++n)
            {
                var feeder = b.Sources[b.Cursor++ % b.Sources.Count];
                float timeLeft = (b.ArrivalTick - Tick) * Dt;
                if (!OriginHidden(feeder.from) || feeder.lead > timeLeft + 9 ||
                    timeLeft > feeder.lead * 1.65f + 55) continue;
                var route = GetRoute(feeder.from, feeder.to);
                if (route.Length == 0 || !HasDemandRoom(route[0])) continue;
                // Recheck the live OD route after every cache expiration.
                bool valid = false;
                for (int j = 0; j < Math.Min(10, route.Length); j++)
                    if (Network.Lanes[route[j]].To == Network.Lanes[b.Corridor].To &&
                        DemandStorage(route[j])) { valid = true; break; }
                if (!valid) continue;
                b.Origin = source = feeder.from;
                b.Destination = destination = feeder.to;
                b.NextAttempt = Tick + 17;
                b.Attempt = true;
                return;
            }
        }

        private bool DemandStorage(int id)
        {
            var lane = Network.Lanes[id];
            if (BlockedJunctions.Contains(lane.To) || Count(id) * 8 + 20 >= lane.Length) return false;
            if (Count(id) > 0 && occupancy[id][0].Speed < 1 && Station(occupancy[id][0], id) < 18) return false;
            foreach (int next in Network.LegalMovements[id])
                if (DownstreamClear(next)) return true;
            return false;
        }

        internal Intervention ProposeDemand(DirectorContext c, out string blocker)
        {
            blocker = "No hidden legal feeder with sufficient lead and downstream room";
            if (InitialFill || Target <= 0 || demandBias != null || !c.Corridor.Confirmed) return null;
            var bias = new DemandBias { Corridor = -1, Limit = 10 + (int)(16 * c.Severity) };
            var candidates = new List<(float rank, int id, int from, int to, float lead)>();
            float best = float.NegativeInfinity;
            foreach (var leg in c.Corridor.Legs)
            {
                int id = leg.DepartureLane;
                var lane = Network.Lanes[id];
                if (!c.Corridor.TryArrival(id, lane.Length, out var band) || band.Fast > 145) break;
                float eta = Math.Min(band.Likely, band.Fast * 1.3f + 12);
                if (eta < 12 || !DemandStorage(id)) continue;
                float baseScore = Network.Constraints(id, lane.Length * .8f).Constraint * 8 +
                    (lane.Class == RoadClass.Ramp || Network.Controls[lane.To] == Control.Merge ? 5 : 0);
                foreach (var prior in recentTrips)
                {
                    if (prior == null || prior.Length == 0) continue;
                    int from = Network.Lanes[prior[0]].From;
                    int to = Network.Lanes[prior[^1]].To;
                    if (from == to || !OriginHidden(from)) continue;
                    var route = routes.TryGetValue((from, to), out var live) ? live : prior;
                    if (route.Length == 0 || !HasDemandRoom(route[0])) continue;
                    float lead = 2;
                    for (int i = 0; i < Math.Min(10, route.Length); i++)
                    {
                        var via = Network.Lanes[route[i]];
                        lead += Cost(via) + Math.Min(6, Count(via.Id) * .4f);
                        // Keep a five-second formation margin. Longer feeder forecasts
                        // repeatedly missed their junction after upstream signal waits.
                        if (lead > 115 || lead > eta - 5) break;
                        if (via.To != lane.To || !DemandStorage(via.Id)) continue;
                        if (via.Road != lane.Road && Network.Controls[lane.To] == Control.Priority) continue;
                        float score = baseScore + (via.Road == lane.Road ? 10 : 0) -
                            Math.Abs(eta - lead - 30) * .18f - lead * .11f;
                        candidates.Add((-score, id, from, to, lead));
                        if (score > best)
                        {
                            best = score;
                            bias.Corridor = id;
                            bias.ArrivalTick = Tick + (int)(eta / Dt);
                        }
                        break;
                    }
                }
            }
            if (bias.Corridor < 0) return null;
            candidates.Sort();
            var origins = new HashSet<int>();
            foreach (var item in candidates)
                if (item.id == bias.Corridor && origins.Add(item.from))
                {
                    bias.Sources.Add((item.from, item.to, item.lead));
                    if (origins.Count == 6) break;
                }
            blocker = null;
            var target = Network.Lanes[bias.Corridor];
            int duration = Math.Clamp(bias.ArrivalTick - Tick + 180, 400, 4050);
            bias.AcceptUntil = bias.ArrivalTick;
            int lost = 0;
            int Queue()
            {
                int count = 0;
                foreach (var car in occupancy[bias.Corridor]) if (car.Speed < 2) count++;
                return count;
            }
            string Describe() => $"J{target.To} feeders={bias.Sources.Count} lead={bias.Sources[0].lead:F0}s trips={bias.Count}/{bias.Limit} " +
                $"arrived={bias.Arrivals} localQueue={Queue()}";
            var effect = new Intervention($"Demand J{target.To}", Describe(), duration, null,
                () => { if (demandBias == bias) demandBias = null; })
            {
                Timeout = Math.Min(1400, duration), TargetLane = bias.Corridor, TargetAlong = target.Length,
                Effective = () => bias.Arrivals > 0 && Queue() > 0
            };
            effect.Advance = context =>
            {
                lost = context.Corridor.Confirmed && context.Corridor.Contains(bias.Corridor) ? 0 : lost + 1;
                if (Target <= 0 || lost > 80) return EffectState.Finished;
                if (Tick % 20 == 0 && context.Corridor.TryArrival(bias.Corridor, target.Length, out var eta))
                {
                    int predicted = Tick + (int)(Math.Min(eta.Likely, eta.Fast * 1.3f + 12) / Dt);
                    bias.ArrivalTick += Math.Clamp(predicted - bias.ArrivalTick, -80, 40);
                }
                demandBias = bias;
                // A transient blocked receiving lane pauses intake until two seconds
                // after clearance. Never extend the original deadline or slot limit.
                if (!DemandStorage(bias.Corridor)) bias.NextAttempt = Tick + 40;
                for (int i = bias.Inbound.Count - 1; i >= 0; --i)
                {
                    var (car, generation) = bias.Inbound[i];
                    if (car.TripGeneration == generation && car.Decision != "Arrived")
                    {
                        var via = Network.Lanes[car.Lane];
                        if (via.To != target.To || via.Length - car.Along > Math.Max(100, Queue() * 7 + 15)) continue;
                        bias.Arrivals++;
                        DirectedArrivals++;
                    }
                    bias.Inbound.RemoveAt(i);
                }
                if (Tick % 40 == 0) effect.Detail = Describe();
                return bias.Count == 0 ? EffectState.Pending : EffectState.Active;
            };
            return effect;
        }
    }
}
