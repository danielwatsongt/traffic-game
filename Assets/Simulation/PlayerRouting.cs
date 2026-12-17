using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public enum RoutePreference { Arterial, Freeway, Backroads }

    public readonly struct PlayerLaneChange
    {
        public int FromLane { get; }
        public int ToLane { get; }
        public float StartAlong { get; }
        public float EndAlong { get; }
        public float TargetAlong { get; }

        internal PlayerLaneChange(int from, int to, float start, float end, float target)
        {
            FromLane = from;
            ToLane = to;
            StartAlong = start;
            EndAlong = end;
            TargetAlong = target;
        }

        public float FractionAt(float along) => Math.Clamp((along - StartAlong) / (EndAlong - StartAlong), 0, 1);

        internal float MetersFrom(RoadNetwork graph, float along)
        {
            float forward = EndAlong - StartAlong;
            float lateral = Vector3.Distance(graph.Lanes[FromLane].At(EndAlong, out _),
                graph.Lanes[ToLane].At(TargetAlong, out _));
            return MathF.Sqrt(forward * forward + lateral * lateral) * (1 - FractionAt(along));
        }
    }

    public sealed class PlayerRouteLeg
    {
        internal static readonly PlayerLaneChange[] NoChanges = Array.Empty<PlayerLaneChange>();

        public int EntryLane { get; }
        public int DepartureLane { get; }
        public IReadOnlyList<PlayerLaneChange> LaneChanges { get; }

        internal PlayerRouteLeg(int entry, int departure, PlayerLaneChange[] changes)
        {
            EntryLane = entry;
            DepartureLane = departure;
            LaneChanges = changes.Length == 0 ? changes : Array.AsReadOnly(changes);
        }
    }

    public sealed class PlayerRoute
    {
        internal RoadNetwork Network { get; }
        public IReadOnlyList<PlayerRouteLeg> Legs { get; }
        // Station on the first entry lane, including while the first lane change is in progress.
        public float StartAlong { get; }
        // Nonnegative when the first leg's lane and approach delay have already been passed.
        public float FirstConnectorRemaining { get; }
        public RouteDestination Destination { get; }

        internal PlayerRoute(RoadNetwork network, IReadOnlyList<PlayerRouteLeg> legs, float along,
            float connectorRemaining, RouteDestination destination = null)
        {
            Network = network;
            Legs = legs;
            StartAlong = along;
            FirstConnectorRemaining = connectorRemaining;
            Destination = destination;
        }
    }

    // Searches lane entries. Each edge drives one road, with zero or more adjacent changes,
    // followed by a single legal connector. NPCs continue to use RoadNetwork.Route.
    internal sealed class PlayerRouting
    {
        internal RouteDestination Destination { get; set; }
        private const float ChangeSeconds = 1.8f;
        private const float JunctionClearance = 12;
        private const float QueueHeadwaySeconds = 2;
        private readonly RoadNetwork graph;
        private readonly PlayerRouteLeg[][] departures;
        private readonly HashSet<(int from, int to)> turnsBack = new();

        public PlayerRouting(RoadNetwork graph)
        {
            this.graph = graph;
            departures = new PlayerRouteLeg[graph.Lanes.Length][];
            foreach (var from in graph.Lanes)
            foreach (int next in graph.LegalMovements[from.Id])
            {
                var to = graph.Lanes[next];
                if (RouteGuidance.IsUTurn(graph, from, to) || graph.PlayerOnly(to) && !graph.PlayerOnly(from))
                    turnsBack.Add((from.Id, next));
            }
        }

        public PlayerRouteLeg[] Departures(int entry, float along)
        {
            if (along == 0 && departures[entry] != null) return departures[entry];
            var options = new List<PlayerRouteLeg> { new(entry, entry, PlayerRouteLeg.NoChanges) };
            // Changes proceed outward or inward without reversing direction on a road.
            for (int direction = -1; direction <= 1; direction += 2)
            {
                var changes = new List<PlayerLaneChange>();
                int current = entry;
                float station = along;
                while (true)
                {
                    int index = Array.FindIndex(graph.LaneChanges[current], id =>
                        graph.Lanes[id].Side - graph.Lanes[current].Side == direction);

                    if (index < 0) break;
                    int next = graph.LaneChanges[current][index];
                    if (!TryLaneChange(current, next, station, out var change)) break;
                    changes.Add(change);
                    options.Add(new PlayerRouteLeg(entry, next, changes.ToArray()));
                    current = next;
                    station = change.TargetAlong;
                }
            }
            var result = options.ToArray();
            if (along == 0) departures[entry] = result;
            return result;
        }

        private bool TryLaneChange(int from, int to, float along, out PlayerLaneChange change)
        {
            var source = graph.Lanes[from];
            var target = graph.Lanes[to];
            float distance = Math.Max(24, Math.Max(source.Speed, target.Speed) * ChangeSeconds);
            float lastStart = source.Length - distance - JunctionClearance;
            for (float start = along; start <= lastStart; start = Math.Min(start + 6, lastStart))
            {
                if (ParallelAt(source, target, start, out float targetStart) &&
                    ParallelAt(source, target, start + distance / 2, out float targetMiddle) &&
                    ParallelAt(source, target, start + distance, out float targetEnd) &&
                    targetMiddle > targetStart && targetEnd > targetMiddle &&
                    target.Length - targetEnd >= JunctionClearance)
                {
                    change = new PlayerLaneChange(from, to, start, start + distance, targetEnd);
                    return true;
                }
                if (start == lastStart) break;
            }
            change = default;
            return false;
        }

        private static bool ParallelAt(Lane source, Lane target, float along, out float targetAlong)
        {
            var point = source.At(along, out var heading);
            targetAlong = target.Project(point, out var parallel);
            target.At(targetAlong, out var targetHeading);
            return Vector3.DistanceSquared(point, parallel) <= source.Width * source.Width * 1.21f &&
                Vector3.Dot(heading, targetHeading) >= .98f;
        }

        public float LaneSeconds(TrafficSample sample, int id, float distance, bool crossing,
            float along = 0, float elapsed = 0, bool? passedGateAtEnd = null)
        {
            var lane = graph.Lanes[id];
            if (sample == null) return distance / lane.Speed;
            var observed = sample[id];
            var gate = sample.Gate(id);
            float speed = gate.RunningSpeed > 0 ? gate.RunningSpeed : observed.AverageSpeed;
            float moving = lane.Length / Math.Max(lane.Speed * .15f, speed);
            float freeFlow = lane.Length / lane.Speed;
            float wait = observed.SignalDelaySeconds + QueueHeadwaySeconds *
                Math.Max(0, observed.QueuedVehicles - gate.Queued);
            // The smoothed lane speed includes stopped cars. Attribute its overlapping excess
            // to the stop line before applying partial running time or charging a junction wait.
            float running = Math.Max(freeFlow, moving - wait);
            // Arrival is measured in unweighted seconds. Stale reports retain
            // their own gate observations, including after the real gate opens.
            float delay = 0;
            if (gate.Station > 0 && along <= gate.Station &&
                (passedGateAtEnd ?? along + distance > gate.Station))
            {
                float arrival = elapsed + (gate.Station - along) / lane.Length * running;
                float release = arrival >= gate.Close ? gate.Release : 0;
                delay = Math.Max(0, release + QueueHeadwaySeconds * gate.Queued - arrival);
            }
            float reportDelta = observed.CostSeconds - observed.ObservedCostSeconds;
            float partial = Math.Clamp(distance / lane.Length, 0, 1);
            return delay + Math.Max(0, (running + reportDelta) * partial + (crossing ? wait : 0));
        }

        public float ConnectorSeconds(int from, int to, float distance)
        {
            var approach = graph.Lanes[from];
            var exit = graph.Lanes[to];
            approach.At(approach.Length, out var heading);
            exit.At(0, out var departure);
            float speed = Math.Min(approach.Speed, exit.Speed);
            if (graph.Controls[approach.To] != Control.Merge && !graph.IsFreewayPort(approach.To) &&
                Vector3.Dot(heading, departure) < .95f)
                speed = Math.Min(8, speed);
            return distance / speed;
        }

        private float LegSeconds(TrafficSample sample, PlayerRouteLeg leg, float along, int next, float elapsed,
            RouteDestination destination)
        {
            float seconds = 0;
            foreach (var change in leg.LaneChanges)
            {
                // Use the target lane's projection at the change boundary for
                // both adjacent segments, avoiding a gap or duplicate charge.
                float stop = sample?.Gate(change.ToLane).Station ?? 0;
                seconds += LaneSeconds(sample, change.FromLane, change.EndAlong - along, false, along,
                    elapsed + seconds, stop > 0 ? change.TargetAlong > stop : null);
                along = change.TargetAlong;
            }
            int departure = leg.DepartureLane;
            float end = next < 0 && destination?.Facility != null
                ? destination.Facility.EntryAlong : graph.Lanes[departure].Length;
            seconds += LaneSeconds(sample, departure, Math.Max(0,end - along), next >= 0, along, elapsed + seconds);
            if (next >= 0) seconds += ConnectorSeconds(departure, next, graph.Movement(departure, next).Length);
            return seconds;
        }

        public float Estimate(TrafficSample sample, PlayerRoute route)
        {
            float seconds = 0;
            for (int i = 0; i < route.Legs.Count; i++)
            {
                var leg = route.Legs[i];
                int next = i + 1 < route.Legs.Count ? route.Legs[i + 1].EntryLane : -1;
                if (i == 0 && route.FirstConnectorRemaining >= 0)
                    seconds += ConnectorSeconds(leg.DepartureLane, next, route.FirstConnectorRemaining);
                else
                    seconds += LegSeconds(sample, leg, i == 0 ? route.StartAlong : 0, next, seconds, route.Destination);
            }
            return seconds;
        }

        private static float Weight(Lane lane, RoutePreference? preference)
        {
            bool freeway = lane.Freeway || lane.Distributor;
            bool arterial = lane.Class == RoadClass.Arterial ||
                lane.Class == RoadClass.Unclassified && lane.Speed >= 17 && !freeway;
            return preference switch
            {
                RoutePreference.Arterial => arterial ? 1 : freeway ? 12 : 3,
                RoutePreference.Freeway => freeway || lane.Class == RoadClass.Ramp ? 1 : 5,
                RoutePreference.Backroads => freeway ? 20 : arterial || lane.Class == RoadClass.Ramp ? 7 : 1,
                _ => 1
            };
        }

        // A required turnaround can be part of recovery, never an optional offer.
        // Include a block loop that comes back to a junction already on this route.
        public bool ForwardOnly(PlayerRoute route)
        {
            var visited = new HashSet<int> { graph.Lanes[route.Legs[0].EntryLane].From };
            for (int i = 0; i < route.Legs.Count; i++)
            {
                int from = route.Legs[i].DepartureLane;
                if (!visited.Add(graph.Lanes[from].To)) return false;
                if (i + 1 == route.Legs.Count) continue;
                if (turnsBack.Contains((from, route.Legs[i + 1].EntryLane))) return false;
            }
            return true;
        }

        public PlayerRoute Search(TrafficSample sample, int lane, float along, int connectorTarget,
            float connectorRemaining, RoutePreference? preference, (PlayerLaneChange change, float along)? laneChange)
        {
            int root = graph.Lanes.Length;
            int goal = root + 1;
            int entry = connectorTarget >= 0 ? connectorTarget : laneChange?.change.FromLane ?? lane;
            float start = connectorTarget >= 0 ? 0 : laneChange?.along ?? along;
            var distance = new float[goal + 1];
            var arrival = new float[goal + 1];
            if (connectorTarget >= 0)
                arrival[root] = ConnectorSeconds(lane, connectorTarget, connectorRemaining);
            Array.Fill(distance, float.PositiveInfinity);
            var previous = new (int state, PlayerRouteLeg leg)[goal + 1];
            // Minimize turnarounds before applying the existing travel-time and road
            // preference costs. No queue, biased forecast or train delay can make an
            // out-and-back beat an onward path. Keep legal escape from dead ends.
            var returns = new int[goal + 1];
            Array.Fill(returns, int.MaxValue);
            returns[root] = 0;
            var open = new SortedSet<(int returns, float cost, int state)> { (0, 0, root) };
            distance[root] = 0;
            while (open.Count > 0)
            {
                var current = open.Min;
                open.Remove(current);
                if (current.returns != returns[current.state] || current.cost != distance[current.state]) continue;
                if (current.state == goal)
                {
                    var legs = new List<PlayerRouteLeg>();
                    for (int state = goal; state != root; state = previous[state].state)
                        legs.Add(previous[state].leg);
                    if (connectorTarget >= 0) legs.Add(new PlayerRouteLeg(lane, lane, PlayerRouteLeg.NoChanges));
                    legs.Reverse();
                    return new PlayerRoute(graph, legs.AsReadOnly(), connectorTarget >= 0 ? along : start,
                        connectorRemaining, Destination);
                }
                bool first = current.state == root;
                int id = first ? entry : current.state;
                float station = first ? start : 0;
                var options = first && laneChange is { } progress
                    ? ContinueLaneChange(progress.change) : Departures(id, station);
                if (graph.Lanes[id].To == (Destination?.Node ?? graph.Work))
                {
                    // A final lane change may be needed to turn from Work into the lot street.
                    foreach (var option in options)
                    {
                        if (Destination != null && !Destination.CanReachDoor(option,station)) continue;
                        if (Destination == null && graph.Workplace != null &&
                            !graph.AllowsMovement(option.DepartureLane, graph.Workplace.Approach.Id)) continue;
                        Relax(goal, option, -1);
                        break;
                    }
                    if (previous[goal].leg != null) continue;
                }
                foreach (var leg in options)
                    foreach (int next in graph.LegalMovements[leg.DepartureLane])
                        Relax(next, leg, next);

                void Relax(int state, PlayerRouteLeg leg, int next)
                {
                    int reversals = current.returns;
                    if (next >= 0 && turnsBack.Contains((leg.DepartureLane, next))) reversals++;
                    if (reversals > returns[state]) return;
                    float travel = LegSeconds(sample, leg, station, next, arrival[current.state], Destination);
                    float cost = current.cost + travel * Weight(graph.Lanes[id], preference);
                    if (reversals == returns[state] && cost >= distance[state]) return;
                    // A series of turns around the block can serve as an
                    // indirect U-turn back to the same congested junction.
                    if (next >= 0 && reversals == current.returns)
                    {
                        int target = graph.Lanes[next].To;
                        for (int step = current.state; ; step = previous[step].state)
                        {
                            if (graph.Lanes[step == root ? entry : step].From == target)
                            {
                                reversals++;
                                break;
                            }
                            if (step == root) break;
                        }
                        if (reversals > returns[state] || reversals == returns[state] && cost >= distance[state]) return;
                    }
                    returns[state] = reversals;
                    distance[state] = cost;
                    arrival[state] = arrival[current.state] + travel;
                    previous[state] = (current.state, leg);
                    open.Add((reversals, cost, state));
                }
            }
            return null;
        }

        private PlayerRouteLeg[] ContinueLaneChange(PlayerLaneChange change)
        {
            int fromSide = graph.Lanes[change.FromLane].Side;
            int direction = Math.Sign(graph.Lanes[change.ToLane].Side - fromSide);
            var options = new List<PlayerRouteLeg>();
            foreach (var tail in Departures(change.ToLane, change.TargetAlong))
            {
                if ((graph.Lanes[tail.DepartureLane].Side - fromSide) * direction <= 0) continue;
                var changes = new PlayerLaneChange[tail.LaneChanges.Count + 1];
                changes[0] = change;
                for (int i = 0; i < tail.LaneChanges.Count; i++) changes[i + 1] = tail.LaneChanges[i];
                options.Add(new PlayerRouteLeg(change.FromLane, tail.DepartureLane, changes));
            }
            return options.ToArray();
        }
    }
}
