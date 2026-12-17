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
            public bool Attempt, Confirmed;
            public int[] Route;
            public int InitialQueue;
            public int AcceptUntil, Cursor, Arrivals, ArrivalTick;
            public readonly List<(int from, int to, float lead, int[] route)> Sources = new();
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
            return Vector3.DistanceSquared(viewer, Network.Nodes[source]) > reserve * reserve ||
                OutsideCamera != null && Hidden(Network.Nodes[source]);
        }

        // Called only for a normal replacement slot after the ordinary OD roll.
        // Never create a slot, relocate a driver, bypass SpawnTrip or draw extra RNG.
        private void ApplyDemand(ref int source, ref int destination)
        {
            var b = demandBias;
            if (b == null) return;
            b.Attempt = false;
            if (!b.Confirmed || InitialFill || Tick >= b.AcceptUntil || Tick < b.NextAttempt || b.Count >= b.Limit ||
                !DemandStorage(b.Corridor)) return;
            b.NextAttempt = Tick + 6;
            for (int n = 0; n < b.Sources.Count; ++n)
            {
                var feeder = b.Sources[b.Cursor++ % b.Sources.Count];
                float timeLeft = (b.ArrivalTick - Tick) * Dt;
                if (!OriginHidden(feeder.from) || feeder.lead > timeLeft - 2 ||
                    timeLeft > (Network.Trips == null ? feeder.lead * 1.65f + 55 : feeder.lead + 42)) continue;
                var route = feeder.route;
                if (route.Length == 0 || !HasDemandRoom(route[0])) continue;
                // Recheck storage on the selected legal trip suffix before admission.
                bool valid = false;
                for (int j = 0; j < Math.Min(10, route.Length); j++)
                    if (Network.Lanes[route[j]].To == Network.Lanes[b.Corridor].To &&
                        DemandStorage(route[j])) { valid = true; break; }
                if (!valid) continue;
                b.Route = route;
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
            var candidates = new List<(float rank, int id, int from, int to, float lead, int[] route, int index)>();
            float best = float.NegativeInfinity;
            foreach (var leg in c.Corridor.Legs)
            {
                int id = leg.DepartureLane;
                var lane = Network.Lanes[id];
                if (!c.Corridor.TryArrival(id, lane.Length, out var band) || band.Fast > 145) break;
                float eta = Math.Min(band.Likely, band.Fast * 1.3f + 12);
                if (eta < 12 || Network.Trips != null && eta > 80 || !DemandStorage(id)) continue;
                var formation = SurveyApproach(id, lane.Length);
                if (formation.HasFormation && formation.FastestQueue >= 3) continue;
                // A free-flowing route absorbs extra trips without a queue.
                // Favor a loaded but draining approach with a red phase or merge.
                int slow = 0;
                foreach (var car in occupancy[id]) if (car.Speed < lane.Speed * .55f) ++slow;
                float baseScore = Network.Constraints(id, lane.Length * .8f).Constraint * 8 +
                    (lane.Class == RoadClass.Ramp || Network.Controls[lane.To] == Control.Merge ? 5 : 0) +
                    (Network.Controls[lane.To] == Control.Signal ? 6 : 0) +
                    Math.Min(8, Count(id)) + Math.Min(4, slow) * 2 + formation.Pressure * 4;
                foreach (var prior in recentTrips)
                {
                    if (prior == null || prior.Length == 0) continue;
                    int to = Network.Lanes[prior[^1]].To;
                    if (denseCity && Network.Controls[to] == Control.Merge) continue;
                    // A replacement trip can begin at a later hidden origin on
                    // a known route. Work back from the actual bottleneck so
                    // vehicles do not spend the entire window reaching it.
                    for (int i = 0; i < prior.Length; ++i)
                    {
                        var via = Network.Lanes[prior[i]];
                        if (via.To != lane.To || via.Road != lane.Road &&
                            Network.Controls[lane.To] == Control.Priority || !DemandStorage(via.Id)) continue;
                        float lead = Network.Trips == null ? 2 : 4;
                        for (int k = i; k >= Math.Max(0, i - 5); --k)
                        {
                            var origin = Network.Lanes[prior[k]];
                            // Arrival means joining the approach, before its
                            // last signal. Include intervening turns and waits.
                            lead += Network.Trips == null ? Cost(origin) + Math.Min(6, Count(origin.Id) * .4f) :
                                k == i ? Math.Max(0, origin.Length - 60) / Math.Max(4, speeds[origin.Id]) :
                                Cost(origin) + Math.Min(8, Count(origin.Id) * .6f) + 2;
                            if (lead > (Network.Trips == null ? 115 : 48) || lead > eta - 5) break;
                            if (Network.Trips != null && lead > band.Fast + 4) break;
                            if (Network.Trips != null && eta - lead > 38 || origin.From == to || !OriginHidden(origin.From) ||
                                !HasDemandRoom(origin.Id)) continue;
                            float score = baseScore + (via.Road == lane.Road ? 10 : 0) -
                                Math.Abs(eta - lead - 18) * .35f - lead * .25f;
                            candidates.Add((-score, id, origin.From, to, lead, prior, k));
                            if (score <= best) continue;
                            best = score;
                            bias.Corridor = id;
                            bias.ArrivalTick = Tick + (int)(eta / Dt);
                        }
                        break;
                    }
                }
            }
            if (bias.Corridor < 0) return null;
            candidates.Sort((a, b) => a.rank.CompareTo(b.rank));
            var origins = new HashSet<int>();
            foreach (var item in candidates)
                if (item.id == bias.Corridor && origins.Add(item.from))
                {
                    var suffix = new int[item.route.Length - item.index];
                    Array.Copy(item.route, item.index, suffix, 0, suffix.Length);
                    bias.Sources.Add((item.from, item.to, item.lead, suffix));
                    if (origins.Count == 6) break;
                }
            blocker = null;
            var target = Network.Lanes[bias.Corridor];
            int duration = Math.Clamp(bias.ArrivalTick - Tick + 180, 400, 4050);
            bias.AcceptUntil = bias.ArrivalTick;
            float minimumLead = float.PositiveInfinity;
            foreach (var source in bias.Sources) minimumLead = Math.Min(minimumLead, source.lead);
            int lost = 0;
            int Queue()
            {
                int count = 0;
                foreach (var car in occupancy[bias.Corridor]) if (car.Speed < 2) count++;
                return count;
            }
            bias.InitialQueue = Queue();
            string Describe() => $"J{target.To} feeders={bias.Sources.Count} lead={bias.Sources[0].lead:F0}s trips={bias.Count}/{bias.Limit} " +
                $"arrived={bias.Arrivals} localQueue={Queue()}";
            var effect = new Intervention($"Demand J{target.To}", Describe(), duration, null,
                () => { if (demandBias == bias) demandBias = null; })
            {
                ObjectiveNode = target.To, Preparation = true, Phase = "Staging", Timeout = duration, TargetLane = bias.Corridor, TargetAlong = target.Length,
                Effective = () => bias.Arrivals > 0 && Queue() > bias.InitialQueue
            };
            effect.Advance = context =>
            {
                bool onRoute = context.Corridor.Contains(bias.Corridor);
                bias.Confirmed = onRoute && context.Corridor.Confirmed;
                lost = onRoute && (bias.Confirmed || context.Corridor.TrackingGap) ? 0 : lost + 1;
                bool open = Tick < bias.AcceptUntil && bias.Count < bias.Limit &&
                    Tick + (minimumLead + 2) / Dt < bias.ArrivalTick;
                if (Target <= 0 || lost > 30 || Tick >= bias.AcceptUntil + 160 ||
                    bias.Arrivals == 0 && bias.Inbound.Count == 0 && !open)
                {
                    effect.Detail = Describe() + (lost > 30 ? " left corridor" : " intake window closed");
                    return EffectState.Finished;
                }
                if (Tick % 20 == 0 && context.Corridor.TryArrival(bias.Corridor, target.Length, out var eta))
                {
                    int predicted = Tick + (int)(Math.Min(eta.Likely, eta.Fast * 1.3f + 12) / Dt);
                    bias.ArrivalTick += Math.Clamp(predicted - bias.ArrivalTick, -80, 40);
                }
                demandBias = bias;
                // A transient blocked receiving lane pauses intake until two seconds
                // after clearance. Never extend the original deadline or slot limit.
                if (!DemandStorage(bias.Corridor) || Queue() >= bias.InitialQueue + 6) bias.NextAttempt = Tick + 40;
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
                // Recheck admitted trips against actual progress. Inbound
                // cars remain ordinary traffic when the reservation ends.
                if (Network.Trips != null && bias.Confirmed && Tick % 20 == 0 && !open &&
                    bias.Arrivals == 0 && bias.Inbound.Count > 0)
                {
                    bool possible = false;
                    foreach (var (car, _) in bias.Inbound)
                    {
                        if (car.Displaced || car.Route == null) continue;
                        var via = Network.Lanes[car.Lane];
                        for (int k = car.RouteIndex; via.To != target.To && k < car.Route.Length; ++k)
                            via = Network.Lanes[car.Route[k]];
                        if (via.To != target.To) continue;
                        float earliest = EarliestArrival(car, via, Math.Max(0, via.Length - Math.Max(100, Queue() * 7 + 15)));
                        if (earliest <= (bias.ArrivalTick - Tick) * Dt + 2) { possible = true; break; }
                    }
                    if (!possible)
                    {
                        effect.Detail = Describe() + " no reachable arrivals";
                        return EffectState.Failed;
                    }
                }
                bool delivered = (bias.Arrivals > 0 || Network.Trips == null && bias.Count > 0) &&
                    (bias.Confirmed || effect.Phase == "Active");
                string phase = delivered ? (effect.CanActivate ? "Active" : "Ready") :
                    bias.Count == 0 ? "Staging" : "Approaching";
                if (Tick % 40 == 0 || effect.Phase != phase) effect.Detail = Describe();
                effect.Phase = phase;
                return delivered && effect.CanActivate ? EffectState.Active : EffectState.Pending;
            };
            return effect;
        }
    }
}
