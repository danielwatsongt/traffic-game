using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class Navigation
    {
        private const int SampleIntervalTicks = 40;
        private const int RecoveryRetryTicks = 10;
        private readonly RoadNetwork graph;
        private readonly PlayerRouting routing;
        private readonly ITrafficReportingProvider reporting;
        private readonly HashSet<int> nearby = new();
        private readonly PlayerRoute[] plans = new PlayerRoute[3];
        private int lastSearchTick = -RecoveryRetryTicks;
        private int lastCandidateTick = -SampleIntervalTicks;
        private int connectorTarget = -1;
        private float connectorRemaining = -1;
        private int currentLane = -1;
        private float currentAlong;

        public TrafficSample ActualTraffic { get; private set; }
        public TrafficSample ReportedTraffic { get; private set; }
        public string ReportingProviderName => reporting.Name;
        public RoutePreference Preference { get; private set; }
        public PlayerRoute ActiveRoute => plans[(int)Preference];
        public IReadOnlyList<PlayerRoute> Plans { get; }
        // Lane entries for existing director and benchmark consumers. Use Legs for placement and legality.
        public int[][] Routes { get; } = { Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>() };
        public float Eta { get; private set; }
        public float ActualEta { get; private set; }
        public bool HasEta { get; private set; }
        public int MatchedLane { get; private set; } = -1;
        public float Remaining { get; private set; }

        public Navigation(RoadNetwork network, ITrafficReportingProvider reporting = null)
        {
            graph = network;
            routing = new PlayerRouting(graph);
            this.reporting = reporting ?? new ObservedTrafficReporting();
            Plans = Array.AsReadOnly(plans);
        }

        public void Match(Vector3 position, Vector3 bearing)
        {
            graph.Nearby(position, 35, nearby);
            int best = -1;
            float score = float.PositiveInfinity, remaining = 0;
            foreach (int id in nearby)
            {
                var lane = graph.Lanes[id];
                float along = lane.Project(position, out var point);
                lane.At(along, out var heading);
                float alignment = Vector3.Dot(heading, bearing);
                var offset = position - point;
                float reach = lane.Width / 2 + 1.2f;
                if (Math.Abs(offset.Y) > 2.4f || offset.X * offset.X + offset.Z * offset.Z > reach * reach ||
                    alignment < .5f) continue;
                float lateral = offset.Length();
                float value = lateral + (1 - alignment) * 8 - (id == MatchedLane ? .6f : 0);
                if (value > score || value == score && id > best) continue;
                best = id;
                score = value;
                remaining = lane.Length - along;
            }

            connectorTarget = -1;
            connectorRemaining = -1;
            if (MatchedLane >= 0 && Remaining < 24)
            {
                foreach (int target in graph.LegalMovements[MatchedLane])
                {
                    var connector = graph.Movement(MatchedLane, target);
                    float along = connector.Project(position, out var point);
                    if (along <= .1f || along >= connector.Length - .1f || Math.Abs(point.Y - position.Y) > 2.4f)
                        continue;
                    connector.At(along, out var heading);
                    float alignment = Vector3.Dot(heading, bearing);
                    float lateral = Vector3.Distance(position, point);
                    float value = lateral + (1 - alignment) * 8;
                    if (alignment < .5f || lateral > 6 || value >= score) continue;
                    connectorTarget = target;
                    connectorRemaining = connector.Length - along;
                    score = value;
                }
                if (connectorTarget >= 0)
                {
                    Remaining = 0;
                    return;
                }
            }
            MatchedLane = best;
            Remaining = remaining;
        }

        // Use when the car is explicitly repositioned. Keep the driver's preference and the current samples.
        public void InvalidateMatch()
        {
            MatchedLane = currentLane = connectorTarget = -1;
            connectorRemaining = -1;
            Remaining = 0;
            lastSearchTick = -RecoveryRetryTicks;
            for (int i = 0; i < plans.Length; i++) SetPlan(i, null);
            PublishEta();
        }

        public string Guidance(int choice)
        {
            if (MatchedLane < 0) return "Find a nearby road";
            var path = plans[Math.Clamp(choice, 0, plans.Length - 1)];
            if (path == null) return "Finding a route";
            if (path.Legs.Count == 1) return "Work ahead - slow into arrival area";
            var lane = graph.Lanes[path.Legs[0].DepartureLane];
            var next = graph.Lanes[path.Legs[1].EntryLane];
            lane.At(lane.Length, out var entry);
            next.At(0, out var exit);
            float side = entry.Z * exit.X - entry.X * exit.Z;
            float straight = Vector3.Dot(entry, exit);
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

        public float Cost(int lane) => routing.LaneSeconds(ReportedTraffic, lane, graph.Lanes[lane].Length, true);

        public float EstimateRouteSeconds(TrafficSample sample, PlayerRoute route) => routing.Estimate(sample, route);

        // Explicit query for future offers. The caller controls cadence and offer policy.
        public PlayerRoute FindFastestRoute() => currentLane < 0 ? null : Search(null);

        // Recheck the proposed path at the latest updated pose and publish its ETA from the latest samples.
        public bool TryActivateAlternative(PlayerRoute proposed)
        {
            var aligned = RevalidateRoute(proposed);
            if (aligned == null) return false;
            SetPlan((int)Preference, aligned);
            PublishEta();
            return true;
        }

        public void Update(Traffic traffic, int lane, float remaining, int choice, bool sampleTraffic = true)
        {
            if (sampleTraffic && (ActualTraffic == null || traffic.Tick - ActualTraffic.SourceTick >= SampleIntervalTicks))
            {
                var observation = traffic.Observe();
                var report = reporting.Report(observation);
                if (report == null || !report.HasSameSource(observation) || report.SourceTick > observation.SourceTick)
                    throw new InvalidOperationException("The reporting provider returned an incompatible traffic sample.");
                ActualTraffic = observation;
                ReportedTraffic = report;
            }

            int selected = Math.Clamp(choice, 0, plans.Length - 1);
            bool switched = selected != (int)Preference;
            Preference = (RoutePreference)selected;
            currentLane = lane;
            currentAlong = lane < 0 ? 0 : Math.Clamp(graph.Lanes[lane].Length - remaining, 0, graph.Lanes[lane].Length);
            if (lane != MatchedLane)
            {
                connectorTarget = -1;
                connectorRemaining = -1;
            }

            for (int i = 0; i < plans.Length; i++)
                SetPlan(i, RevalidateRoute(plans[i]));

            if (lane >= 0)
            {
                bool searched = switched || ActiveRoute == null && traffic.Tick - lastSearchTick >= RecoveryRetryTicks;
                if (searched)
                {
                    lastSearchTick = traffic.Tick;
                    SetPlan(selected, Search(Preference));
                }

                if (searched || traffic.Tick - lastCandidateTick >= SampleIntervalTicks)
                {
                    lastCandidateTick = traffic.Tick;
                    for (int i = 0; i < plans.Length; i++)
                        if (i != selected) SetPlan(i, Search((RoutePreference)i));
                }
            }
            PublishEta();
        }

        private PlayerRoute Search(RoutePreference? preference) =>
            routing.Search(ReportedTraffic, currentLane, currentAlong, connectorTarget, connectorRemaining, preference);

        // Rebase a candidate to the latest updated pose without selecting it.
        public PlayerRoute RevalidateRoute(PlayerRoute route)
        {
            if (route == null || route.Network != graph || currentLane < 0) return null;
            var first = route.Legs[0];
            int next = route.Legs.Count > 1 ? route.Legs[1].EntryLane : -1;
            if (connectorTarget >= 0)
            {
                if (currentLane != first.DepartureLane || connectorTarget != next) return null;
                if (route.FirstConnectorRemaining == connectorRemaining) return route;
                return Rebase(route, 0, new PlayerRouteLeg(currentLane, currentLane, PlayerRouteLeg.NoChanges));
            }

            if (currentLane != first.EntryLane &&
                (currentLane == next || next >= 0 && SameRoad(currentLane, next)))
            {
                var second = route.Legs[1];
                var onNext = AlignLeg(second);
                return onNext == null ? null : Rebase(route, 1, onNext);
            }
            if (route.FirstConnectorRemaining >= 0) return null;
            var leg = AlignLeg(first);
            if (leg == null) return null;
            if (leg == first)
                return route.StartAlong == currentAlong ? route : new PlayerRoute(graph, route.Legs, currentAlong, -1);
            return Rebase(route, 0, leg);
        }

        private PlayerRouteLeg AlignLeg(PlayerRouteLeg leg)
        {
            if (currentLane == leg.EntryLane &&
                (leg.LaneChanges.Count == 0 || currentAlong <= leg.LaneChanges[0].StartAlong))
                return leg;
            if (!SameRoad(currentLane, leg.EntryLane)) return null;
            return Array.Find(routing.Departures(currentLane, currentAlong), option => option.DepartureLane == leg.DepartureLane);
        }

        private bool SameRoad(int a, int b) => graph.Lanes[a].Road == graph.Lanes[b].Road &&
            graph.Lanes[a].From == graph.Lanes[b].From && graph.Lanes[a].To == graph.Lanes[b].To;

        private PlayerRoute Rebase(PlayerRoute route, int skip, PlayerRouteLeg first)
        {
            var legs = new PlayerRouteLeg[route.Legs.Count - skip];
            legs[0] = first;
            for (int i = 1; i < legs.Length; i++) legs[i] = route.Legs[i + skip];
            return new PlayerRoute(graph, Array.AsReadOnly(legs), currentAlong, connectorRemaining);
        }

        private void SetPlan(int index, PlayerRoute route)
        {
            if (plans[index] == route) return;
            var previous = plans[index];
            plans[index] = route;
            if (route == null)
                Routes[index] = Array.Empty<int>();
            else if (previous == null || previous.Legs != route.Legs && (previous.Legs.Count != route.Legs.Count ||
                !previous.Legs.Skip(1).SequenceEqual(route.Legs.Skip(1))))
                Routes[index] = route.Legs.Skip(1).Select(leg => leg.EntryLane).ToArray();
        }

        private void PublishEta()
        {
            HasEta = ActiveRoute != null && ReportedTraffic != null;
            Eta = HasEta ? EstimateRouteSeconds(ReportedTraffic, ActiveRoute) : 0;
            ActualEta = HasEta ? EstimateRouteSeconds(ActualTraffic, ActiveRoute) : 0;
        }
    }
}
