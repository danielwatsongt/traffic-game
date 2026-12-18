using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class Navigation
    {
        private const int SampleIntervalTicks = 40;
        private const int RecoveryRetryTicks = 10;
        private const int EtaDisplayIntervalTicks = (int)(5 / Traffic.Dt);
        private readonly RoadNetwork graph;
        private readonly PlayerRouting routing;
        private readonly ITrafficReportingProvider reporting;
        private readonly HashSet<int> nearby = new();
        private readonly PlayerRoute[] plans = new PlayerRoute[3];
        private readonly Dictionary<int, int> failedSearchTicks = new();
        private int lastCandidateTick = -SampleIntervalTicks;
        private int connectorTarget = -1;
        private float connectorRemaining = -1;
        private int currentLane = -1;
        private float currentAlong;
        private Vector3? matchedPosition;
        private (PlayerLaneChange change, float along)? laneChange;
        private PlayerRoute suspendedRoute;
        private bool arrived;
        private int updateTick;
        private int displayedEtaTick;
        private int displayedEtaRevision;

        public TrafficSample ActualTraffic { get; private set; }
        public TrafficSample ReportedTraffic { get; private set; }
        public string ReportingProviderName => reporting.Name;
        public RoutePreference Preference { get; private set; }
        public int RouteRevision { get; private set; }
        public PlayerRoute ActiveRoute => plans[(int)Preference];
        public IReadOnlyList<PlayerRoute> Plans { get; }
        // Lane entries for existing director and benchmark consumers. Use Legs for placement and legality.
        public int[][] Routes { get; } = { Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>() };
        public float Eta { get; private set; }
        public float ActualEta { get; private set; }
        public float? DisplayedEta { get; private set; }
        public bool HasEta { get; private set; }
        public int MatchedLane { get; private set; } = -1;
        // Remaining distance on the matched lane, for the pose update API.
        public float Remaining { get; private set; }
        public NavigationStatus Status { get; private set; }
        public float? RemainingTripMeters { get; private set; }
        public RouteManeuver? UpcomingManeuver { get; private set; }
        public RouteManeuver? FollowingManeuver { get; private set; }

        public Navigation(RoadNetwork network, ITrafficReportingProvider reporting = null)
        {
            graph = network;
            routing = new PlayerRouting(graph);
            this.reporting = reporting ?? new ObservedTrafficReporting();
            Plans = Array.AsReadOnly(plans);
        }

        public void Match(Vector3 position, Vector3 bearing) => Match(position, bearing, bearing * 5);

        public void Match(Vector3 position, Vector3 forward, Vector3 velocity)
        {
            var bearing = TravelDirection(position, forward, velocity);
            matchedPosition = position;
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
                float reach = CorridorReach(lane);
                // A wider lateral corridor must not extend the lane beyond a junction.
                if ((along <= .01f || along >= lane.Length - .01f) &&
                    Math.Abs(Vector3.Dot(heading, offset)) > 2.5f) continue;
                if (Math.Abs(offset.Y) > 2.4f || offset.X * offset.X + offset.Z * offset.Z > reach * reach ||
                    alignment < .5f) continue;
                float lateral = offset.Length();
                float value = lateral + (1 - alignment) * 8 - (id == MatchedLane ? .6f : 0);
                if (value > score || value == score && id > best) continue;
                if (!CorridorAccessible(position, lane, point)) continue;
                best = id;
                score = value;
                remaining = lane.Length - along;
            }

            connectorTarget = -1;
            connectorRemaining = -1;
            if (MatchedLane >= 0 && Remaining < 24)
            {
                CheckConnectors(MatchedLane);
                foreach (int adjacent in graph.LaneChanges[MatchedLane]) CheckConnectors(adjacent);
            }
            if (connectorTarget < 0 && (best < 0 || MatchedLane < 0 &&
                Math.Min(remaining, graph.Lanes[best].Length - remaining) < 4))
            {
                foreach (int source in nearby)
                    if (source != MatchedLane) CheckConnectors(source);
            }
            projected = false;
            if (best >= 0 && connectorTarget < 0)
            {
                var lane = graph.Lanes[best];
                var point = lane.At(lane.Length - remaining, out _);
                projected = HorizontalDistance(position, point) > lane.Width * .5f;
                // While passing outside the travel lane, advance the planned corridor.
                // Do not infer a missed lane change from lateral position alone.
                if (projected && ActiveRoute is { } path && SameRoad(best, path.Legs[0].EntryLane))
                {
                    var leg = path.Legs[0];
                    best = leg.DepartureLane;
                    lane = graph.Lanes[best];
                    remaining = lane.Length - lane.Project(position, out _);
                }
            }
            MatchedLane = best;
            Remaining = connectorTarget >= 0 ? 0 : remaining;

            void CheckConnectors(int source)
            {
                var lane = graph.Lanes[source];
                float reach = CorridorReach(lane);
                float toMouth = Vector3.Distance(position, lane.Points[^1]);
                foreach (int target in graph.LegalMovements[source])
                {
                    var connector = graph.Movement(source, target);
                    if (toMouth > connector.Length + reach + 2.4f) continue;
                    float along = connector.Project(position, out var point);
                    if (along <= .1f || along >= connector.Length - .1f || Math.Abs(point.Y - position.Y) > 2.4f)
                        continue;
                    connector.At(along, out var heading);
                    float alignment = Vector3.Dot(heading, bearing);
                    var offset = position - point;
                    bool planned = ActiveRoute is { } active && active.Legs.Count > 1 &&
                        source == active.Legs[0].DepartureLane && target == active.Legs[1].EntryLane;
                    float value = offset.Length() + (1 - alignment) * 8 - (planned && alignment > .95f ? .7f : 0);
                    if (alignment < .5f || offset.X * offset.X + offset.Z * offset.Z > reach * reach ||
                        value > score || value == score && (connectorTarget < 0 || source > best ||
                            source == best && target >= connectorTarget)) continue;
                    if (!Accessible(position, point, lane.Width)) continue;
                    best = source;
                    connectorTarget = target;
                    connectorRemaining = connector.Length - along;
                    score = value;
                }
            }
        }

        // Use when the car is explicitly repositioned. Keep the driver's preference and the current samples.
        public void InvalidateMatch()
        {
            RouteRevision++;
            suspendedRoute = ActiveRoute ?? suspendedRoute;
            MatchedLane = currentLane = connectorTarget = -1;
            connectorRemaining = -1;
            Remaining = 0;
            matchedPosition = null;
            laneChange = null;
            failedSearchTicks.Clear();
            lastPosition = null;
            travel = default;
            reverseDistance = 0;
            ClearRecovery();
            ClearPlans();
            Publish();
        }

        public void MarkArrived()
        {
            routing.Destination = null;
            RouteRevision++;
            arrived = true;
            ClearRecovery();
            suspendedRoute = null;
            ClearPlans();
            Publish();
        }

        public string Guidance(int choice)
        {
            if (arrived) return "Arrived at work";
            if (Recovering) return RecoveryLabel;
            if (currentLane < 0) return "Finding road access";
            int index = Math.Clamp(choice, 0, plans.Length - 1);
            var maneuver = index == (int)Preference ? UpcomingManeuver :
                plans[index] is { } path ? RouteGuidance.Describe(path).upcoming : null;
            if (!maneuver.HasValue) return "Finding a route";
            var next = maneuver.Value;
            if (next.Kind == ManeuverKind.Arrival && Destination != null)
                return Destination.Name + (Destination.Facility == null ? " ahead" : " entrance ahead");
            if (next.Kind == ManeuverKind.Arrival) return graph.Workplace == null
                ? "Work ahead - slow into arrival area" : "Work ahead - follow signs for employee parking";
            string side = next.Arrow is ManeuverArrow.Left or ManeuverArrow.SlightLeft ? "left" : "right";
            string instruction = next.Kind switch
            {
                ManeuverKind.Turn => $"Turn {side} onto {next.RoadName}",
                ManeuverKind.UTurn => "Make a U-turn",
                ManeuverKind.EnterRamp => $"Enter {next.RoadName}",
                ManeuverKind.Exit => $"Take {next.RoadName}",
                ManeuverKind.Merge => $"Merge onto {next.RoadName}",
                ManeuverKind.Fork => next.Arrow == ManeuverArrow.Straight ? $"Stay on {next.RoadName}" :
                    $"Keep {side} for {next.RoadName}",
                _ => $"Continue onto {next.RoadName}"
            };
            if (next.InProgress) return instruction + " now";
            float meters = next.DistanceMeters;
            return instruction + (meters >= 1000 ? $" in {meters / 1000f:F1} km" : $" in {Math.Round(meters):F0} m");
        }

        public float Cost(int lane) => routing.LaneSeconds(ReportedTraffic, lane, graph.Lanes[lane].Length, true);

        public float EstimateRouteSeconds(TrafficSample sample, PlayerRoute route) => routing.Estimate(sample, route);

        // The caller controls cadence and offer policy.
        public PlayerRoute FindFastestRoute() => currentLane < 0 || arrived ? null : Search(null);

        // Recheck the proposed path at the latest updated pose and publish its ETA from the latest samples.
        public bool TryActivateAlternative(PlayerRoute proposed)
        {
            var aligned = RevalidateRoute(proposed);
            if (aligned == null || !CanOfferForward(aligned)) return false;
            SetPlan((int)Preference, aligned);
            RouteRevision++;
            Publish();
            return true;
        }

        public void Update(Traffic traffic, int lane, float remaining, int choice, bool sampleTraffic = true)
        {
            updateTick = traffic.Tick;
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
            var previousRoute = ActiveRoute ?? suspendedRoute;
            Preference = (RoutePreference)selected;
            var position = lane == MatchedLane && remaining == Remaining ? matchedPosition : null;
            matchedPosition = null;
            if (!position.HasValue) projected = false;
            if (!arrived && lane < 0 && position.HasValue)
            {
                if (UpdateRecovery(position.Value, switched))
                {
                    Publish();
                    return;
                }
            }
            ClearRecovery();
            currentLane = lane;
            currentAlong = lane < 0 ? 0 : Math.Clamp(graph.Lanes[lane].Length - remaining, 0, graph.Lanes[lane].Length);
            if (lane != MatchedLane || remaining > 0)
            {
                connectorTarget = -1;
                connectorRemaining = -1;
            }
            MatchedLane = lane;
            Remaining = lane < 0 ? 0 : graph.Lanes[lane].Length - currentAlong;
            laneChange = position.HasValue && lane >= 0 && connectorTarget < 0
                ? MatchLaneChange(previousRoute, position.Value) : null;

            if (switched)
            {
                suspendedRoute = null;
                failedSearchTicks.Clear();
            }
            if (arrived || lane < 0)
            {
                if (switched || ActiveRoute != null) RouteRevision++;
                if (!switched && !arrived) suspendedRoute = ActiveRoute ?? suspendedRoute;
                ClearPlans();
                Publish();
                return;
            }

            for (int i = 0; i < plans.Length; i++)
                SetPlan(i, RevalidateRoute(plans[i]));
            bool resuming = suspendedRoute != null;
            if (suspendedRoute != null)
            {
                SetPlan(selected, ResumeRoute(suspendedRoute));
                suspendedRoute = null;
            }

            // A missed *lane* is not necessarily a missed road. Keep the selected
            // itinerary when another legal chain of through lanes reaches it.
            if (!switched && ActiveRoute == null && previousRoute != null && !resuming &&
                (graph.IsBreakwater || graph.Lanes[currentLane].Freeway) && laneChange == null)
            {
                SetPlan(selected, FollowItinerary(previousRoute));
                // Refresh the estimate for a different lane path without
                // invalidating the selected road itinerary or its offers.
                DisplayedEta = null;
            }

            bool searched = switched || ActiveRoute == null && (previousRoute != null ||
                !failedSearchTicks.TryGetValue(lane, out int failureTick) ||
                traffic.Tick - failureTick >= RecoveryRetryTicks);
            if (searched)
            {
                RouteRevision++;
                SetPlan(selected, Search(Preference));
                if (ActiveRoute == null) failedSearchTicks[lane] = traffic.Tick;
                else failedSearchTicks.Remove(lane);
            }

            // Preferences change the costs of the same legal graph. A failed search leaves
            // no reachable candidate for the inactive preferences to find.
            if (ActiveRoute != null && (searched || resuming || traffic.Tick - lastCandidateTick >= SampleIntervalTicks))
            {
                lastCandidateTick = traffic.Tick;
                for (int i = 0; i < plans.Length; i++)
                    if (i != selected) SetPlan(i, Search((RoutePreference)i));
            }
            Publish();
        }

        // Retain the committed approach, including lane changes and any
        // in-progress connector. Search from the exact next entry lane.
        internal PlayerRoute FindLaterAlternative(int prefix)
        {
            var active = ActiveRoute;
            if (active == null || prefix < 1 || prefix >= active.Legs.Count - 1) return null;
            var suffix = routing.Search(ReportedTraffic, active.Legs[prefix].EntryLane, 0, -1, -1, null, null);
            if (suffix == null) return null;
            var legs = active.Legs.Take(prefix).Concat(suffix.Legs).ToArray();
            var visited = new HashSet<int>();
            foreach (var leg in legs)
                if (!visited.Add(graph.Lanes[leg.EntryLane].From)) return null;
            return new PlayerRoute(graph, Array.AsReadOnly(legs), active.StartAlong, active.FirstConnectorRemaining, Destination);
        }

        private PlayerRoute Search(RoutePreference? preference) =>
            routing.Search(ReportedTraffic, currentLane, currentAlong, connectorTarget, connectorRemaining, preference, laneChange);

        // Rebase a candidate to the latest updated pose without selecting it.
        public PlayerRoute RevalidateRoute(PlayerRoute route)
        {
            if (route == null || route.Network != graph || route.Destination != Destination ||
                currentLane < 0 || arrived) return null;
            if (PassedDoor(route)) return null;
            var first = route.Legs[0];
            if (laneChange is { } progress)
            {
                if (first.LaneChanges.Count == 0 || !first.LaneChanges[0].Equals(progress.change)) return null;
                return route.StartAlong == progress.along ? route :
                    new PlayerRoute(graph, route.Legs, progress.along, -1, Destination);
            }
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
            var leg = AlignLeg(first);
            if (leg == null) return null;
            if (leg == first)
                return route.FirstConnectorRemaining < 0 && route.StartAlong == currentAlong ? route :
                    new PlayerRoute(graph, route.Legs, currentAlong, -1, Destination);
            return Rebase(route, 0, leg);
        }

        private PlayerRoute FollowItinerary(PlayerRoute route)
        {
            if (PassedDoor(route)) return null;
            var legs = route.Legs;
            int skip = SameRoad(currentLane, legs[0].EntryLane) ? 0 : 1;
            if (skip >= legs.Count || !SameRoad(currentLane, legs[skip].EntryLane)) return null;

            // Keep the original suffix as soon as we rejoin its entry lane.
            // Memoize failed branches so a long run of parallel lanes stays linear
            // in the number of reachable lane/leg pairs.
            var path = new PlayerRouteLeg[legs.Count - skip];
            var failed = new HashSet<(int index, int lane)>();
            int start = skip;
            int entry = currentLane;
            if (connectorTarget >= 0)
            {
                path[0] = new PlayerRouteLeg(entry, entry, PlayerRouteLeg.NoChanges);
                entry = connectorTarget;
                start++;
            }
            if (!Connect(start, entry)) return null;
            return new PlayerRoute(graph, Array.AsReadOnly(path), currentAlong, connectorRemaining, Destination);

            bool Connect(int index, int lane)
            {
                if (index >= legs.Count || !SameRoad(lane, legs[index].EntryLane)) return false;
                if (index > skip && lane == legs[index].EntryLane)
                {
                    for (int i = index; i < legs.Count; i++) path[i - skip] = legs[i];
                    return true;
                }
                if (failed.Contains((index, lane))) return false;
                foreach (var option in routing.Departures(lane, index == skip ? currentAlong : 0))
                {
                    // Prefer continuing straight over inventing another lane change.
                    path[index - skip] = option;
                    if (index == legs.Count - 1 && graph.IsBreakwater)
                    {
                        if (Destination?.CanReachDoor(option, index == skip ? currentAlong : 0) != false) return true;
                        continue;
                    }
                    if (option.DepartureLane == legs[index].DepartureLane)
                    {
                        for (int i = index + 1; i < legs.Count; i++) path[i - skip] = legs[i];
                        return true;
                    }
                    if (index + 1 == legs.Count) continue;
                    foreach (int next in graph.LegalMovements[option.DepartureLane])
                        if (Connect(index + 1, next)) return true;
                }
                failed.Add((index, lane));
                return false;
            }
        }

        private PlayerRoute ResumeRoute(PlayerRoute route)
        {
            var aligned = RevalidateRoute(route);
            if (aligned != null) return aligned;
            for (int i = 1; i < route.Legs.Count; i++)
            {
                var leg = route.Legs[i];
                if (connectorTarget < 0)
                {
                    var onLane = AlignLeg(leg);
                    if (onLane != null) return Rebase(route, i, onLane);
                }
                else if (currentLane == leg.DepartureLane && i + 1 < route.Legs.Count &&
                    connectorTarget == route.Legs[i + 1].EntryLane)
                    return Rebase(route, i, new PlayerRouteLeg(currentLane, currentLane, PlayerRouteLeg.NoChanges));
            }
            return null;
        }

        private PlayerRouteLeg AlignLeg(PlayerRouteLeg leg)
        {
            if (currentLane == leg.EntryLane &&
                (leg.LaneChanges.Count == 0 || currentAlong <= leg.LaneChanges[0].StartAlong))
                return leg;
            if (!SameRoad(currentLane, leg.EntryLane)) return null;
            for (int i = 0; i < leg.LaneChanges.Count; i++)
            {
                if (leg.LaneChanges[i].ToLane != currentLane) continue;
                var remaining = leg.LaneChanges.Skip(i + 1).ToArray();
                if (remaining.Length == 0 || currentAlong <= remaining[0].StartAlong)
                    return new PlayerRouteLeg(currentLane, leg.DepartureLane, remaining);
                break;
            }
            return Array.Find(routing.Departures(currentLane, currentAlong), option => option.DepartureLane == leg.DepartureLane);
        }

        private (PlayerLaneChange change, float along)? MatchLaneChange(PlayerRoute route, Vector3 position)
        {
            if (route == null || route.FirstConnectorRemaining >= 0 || route.Legs[0].LaneChanges.Count == 0)
                return null;
            var change = route.Legs[0].LaneChanges[0];
            if (currentLane != change.FromLane && currentLane != change.ToLane) return null;
            var source = graph.Lanes[change.FromLane];
            var target = graph.Lanes[change.ToLane];
            float along = source.Project(position, out var center);
            if (along <= change.StartAlong || along >= change.EndAlong) return null;
            target.Project(center, out var parallel);
            var across = parallel - center;
            across.Y = 0;
            float width = across.Length();
            if (width < .1f) return null;
            float lateral = Vector3.Dot(position - center, across) / width;
            float expected = width * change.FractionAt(along);
            // A centered car has missed this start. Allow steering variation within the diagonal.
            if (lateral <= .05f || lateral >= width || Math.Abs(lateral - expected) > width * .35f)
                return null;
            return (change, along);
        }

        internal bool SameRoad(int a, int b) => graph.Lanes[a].Road == graph.Lanes[b].Road &&
            graph.Lanes[a].From == graph.Lanes[b].From && graph.Lanes[a].To == graph.Lanes[b].To;

        internal bool CanOfferForward(PlayerRoute route) =>
            Status == NavigationStatus.EnRoute && !projected && reverseDistance == 0 &&
            route != null && route.Network == graph && routing.ForwardOnly(route);

        internal bool HasOfferLead(PlayerRoute active, PlayerRoute alternative, int divergentLeg,
            float leadSeconds, float speed)
        {
            // Use moving speeds and ignore traffic waits. A stopped queue cannot guarantee decision time.
            for (int i = 0; i < divergentLeg; i++)
            {
                var leg = alternative.Legs[i];
                var lane = graph.Lanes[leg.DepartureLane];
                int next = alternative.Legs[i + 1].EntryLane;
                float pace = Math.Max(speed, Math.Max(lane.Speed, graph.Lanes[next].Speed));
                bool crossing = i == 0 && alternative.FirstConnectorRemaining >= 0;
                int entry = leg.EntryLane;
                float along = i == 0 ? alternative.StartAlong : 0;
                pace = Math.Max(pace, graph.Lanes[entry].Speed);
                if (leg.DepartureLane != active.Legs[i].DepartureLane || next != active.Legs[i + 1].EntryLane)
                {
                    if (crossing) return false;
                    float travel = leadSeconds * pace;
                    if (leg.LaneChanges.Count > 0 && along > leg.LaneChanges[0].StartAlong)
                    {
                        var change = leg.LaneChanges[0];
                        travel = Math.Max(0, travel - change.MetersFrom(graph, along));
                        entry = change.ToLane;
                        along = change.TargetAlong;
                    }
                    // At the end of the response window, the alternative departure must still be reachable.
                    float laterAlong = along + travel;
                    return laterAlong < graph.Lanes[entry].Length &&
                        Array.Exists(routing.Departures(entry, laterAlong), option => option.DepartureLane == lane.Id);
                }

                float connector = crossing ? alternative.FirstConnectorRemaining : graph.Movement(lane.Id, next).Length;
                if (!crossing)
                {
                    foreach (var change in leg.LaneChanges)
                    {
                        connector += Math.Max(0, change.StartAlong - along) + change.MetersFrom(graph, along);
                        along = change.TargetAlong;
                    }
                    connector += lane.Length - along;
                }
                leadSeconds = Math.Max(0, leadSeconds - connector / pace);
            }
            return false;
        }

        private PlayerRoute Rebase(PlayerRoute route, int skip, PlayerRouteLeg first)
        {
            var legs = new PlayerRouteLeg[route.Legs.Count - skip];
            legs[0] = first;
            for (int i = 1; i < legs.Length; i++) legs[i] = route.Legs[i + skip];
            return new PlayerRoute(graph, Array.AsReadOnly(legs), currentAlong, connectorRemaining, Destination);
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

        private void ClearPlans()
        {
            for (int i = 0; i < plans.Length; i++) SetPlan(i, null);
        }

        internal void RefreshReport()
        {
            if (ActualTraffic == null) return;
            var report = reporting.Report(ActualTraffic);
            if (report == null || !report.HasSameSource(ActualTraffic) || report.SourceTick > ActualTraffic.SourceTick)
                throw new InvalidOperationException("The reporting provider returned an incompatible traffic sample.");
            ReportedTraffic = report;
            DisplayedEta = null;
            Publish();
        }

        private void Publish()
        {
            var route = ActiveRoute;
            Status = arrived ? NavigationStatus.Arrived : currentLane < 0 ? NavigationStatus.NoRoadMatch :
                route == null ? NavigationStatus.FindingRoute : NavigationStatus.EnRoute;
            HasEta = route != null && ReportedTraffic != null;
            float approach = RecoveryMeters / 7f;
            Eta = HasEta ? approach + EstimateRouteSeconds(ReportedTraffic, route) : 0;
            ActualEta = HasEta ? approach + EstimateRouteSeconds(ActualTraffic, route) : 0;
            if (!HasEta) DisplayedEta = null;
            else if (!DisplayedEta.HasValue || displayedEtaRevision != RouteRevision ||
                updateTick - displayedEtaTick >= EtaDisplayIntervalTicks)
            {
                DisplayedEta = Eta;
                displayedEtaRevision = RouteRevision;
                displayedEtaTick = updateTick;
            }
            if (route != null)
            {
                (RemainingTripMeters, UpcomingManeuver, FollowingManeuver) = RouteGuidance.Describe(route);
                if (Recovering)
                {
                    RemainingTripMeters += RecoveryMeters;
                    UpcomingManeuver = FollowingManeuver = null;
                }
            }
            else
            {
                RemainingTripMeters = arrived ? 0 : null;
                UpcomingManeuver = FollowingManeuver = null;
            }
        }
    }
}
