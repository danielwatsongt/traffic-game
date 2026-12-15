using System;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class DemandPower : DirectorPower
    {
        public DemandPower() : base("demand", "Corridor demand", "demand", 13, 340, .68f) { }
        public override Intervention Propose(DirectorContext context, out string blocker) =>
            context.Traffic.ProposeDemand(context, out blocker);
    }

    public sealed partial class Traffic
    {
        // Only successful normal trips become candidates. The routing cache clears every
        // ten seconds, so retain a bounded window of immutable route arrays across clears.
        private readonly int[][] recentTrips = new int[96][];
        private int tripCursor;
        private DemandBias demandBias;
        public int DirectedTrips { get; private set; }

        private sealed class DemandBias
        {
            public int Origin, Destination, Corridor, Limit, Count, LastId, NextAttempt;
            public bool Attempt;
            public int AcceptUntil;
        }

        private void RecordDemandTrip(Driver car, int source)
        {
            var bias = demandBias;
            if (bias != null && bias.Attempt && source == bias.Origin && car.Destination == bias.Destination)
            {
                bias.Count++;
                bias.LastId = car.Id;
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
                source == b.Origin && destination == b.Destination ||
                !OriginHidden(b.Origin) || !HasDemandRoom(b.Corridor)) return;
            b.NextAttempt = Tick + 20;
            source = b.Origin;
            destination = b.Destination;
            b.Attempt = true;
        }

        internal Intervention ProposeDemand(DirectorContext c, out string blocker)
        {
            blocker = "No off-screen trip serving the corridor";
            if (InitialFill || Target <= 0 || demandBias != null || c.Ahead.Length < 2) return null;

            // Prefer direct overlap. A legal cross street feeding an upcoming junction
            // is also useful when there is no recent through trip on the exact road.
            int best = int.MaxValue;
            int origin = -1, destination = -1, corridor = -1;
            foreach (var prior in recentTrips)
            {
                if (prior == null || prior.Length == 0) continue;
                int from = Network.Lanes[prior[0]].From;
                int to = Network.Lanes[prior[prior.Length - 1]].To;
                if (from == to || !OriginHidden(from)) continue;
                var route = routes.TryGetValue((from, to), out var live) ? live : prior;
                if (route.Length == 0 || !HasDemandRoom(route[0])) continue;
                for (int i = 0; i < Math.Min(8, route.Length); i++)
                {
                    var lane = Network.Lanes[route[i]];
                    for (int j = 1; j < c.Ahead.Length; j++)
                    {
                        var ahead = Network.Lanes[c.Ahead[j]];
                        if (lane.To != ahead.To) continue;
                        int score = (lane.From == ahead.From ? 0 : 32) + i * 2 + j;
                        if (score >= best || !HasDemandRoom(lane.Id) || !HasDemandRoom(ahead.Id)) continue;
                        best = score;
                        origin = from;
                        destination = to;
                        corridor = lane.Id;
                    }
                }
            }
            if (origin < 0) return null;
            blocker = null;
            var bias = new DemandBias { Origin = origin, Destination = destination,
                Corridor = corridor, AcceptUntil = Tick + 240, Limit = 2 + (int)(4 * c.Severity) };
            string Describe() => $"Trips {origin} to {destination}, {bias.Count}/{bias.Limit} diverted" +
                (bias.Count == 0 ? "" : $", latest NPC #{bias.LastId}");
            int recorded = 0;
            Intervention effect = null;
            EffectState Advance(DirectorContext context)
            {
                if (bias.Count != recorded)
                {
                    if (recorded == 0) bias.AcceptUntil = Tick + effect.Duration;
                    recorded = bias.Count;
                    effect.Detail = Describe();
                    return EffectState.Active;
                }
                if (Target <= 0 || !OriginHidden(origin) || !HasDemandRoom(corridor) ||
                    bias.Count >= bias.Limit) return EffectState.Finished;
                demandBias = bias;
                return bias.Count == 0 ? EffectState.Pending : EffectState.Active;
            }
            effect = new Intervention($"Junction {Network.Lanes[corridor].To}, lane {corridor}",
                Describe(), 240 + (int)(200 * c.Severity), Advance,
                () => { if (demandBias == bias) demandBias = null; }) { Timeout = 240 };
            return effect;
        }
    }
}
