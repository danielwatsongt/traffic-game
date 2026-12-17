
using System;
using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class SimulationTests
    {
        [TestCase(197, 13)]
        [TestCase(23, 11)]
        [TestCase(812, 14)]
        public void GeneratedCityHasAConnectedRepeatableRoadNetwork(int seed, int blocks)
        {
            var city = City.BuildingTheCity(seed, blocks);
            var repeat = City.BuildingTheCity(seed, blocks);
            var baseline = City.BuildingTheCity();
            CollectionAssert.AreEqual(city.Nodes, repeat.Nodes);
            Assert.That(city.Nodes[city.Home], Is.EqualTo(baseline.Nodes[baseline.Home]));
            Assert.That(city.Nodes[city.Work], Is.EqualTo(baseline.Nodes[baseline.Work]));
            var graph = city.Bake();
            Assert.That(graph.CommuteConnectivity(), Is.EqualTo((graph.Nodes.Length, graph.Nodes.Length)));
            var traffic = new Traffic(graph, seed, 0);
            var gps = new Navigation(graph);
            var start = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0];
            gps.Update(traffic, start, graph.Lanes[start].Length, 0);
            Assert.That(gps.Routes, Has.Length.EqualTo(3));
            for (int i = 0; i < gps.Routes.Length; i++)
            {
                Assert.That(gps.Routes[i], Is.Not.Empty);
                Assert.That(graph.Lanes[gps.Routes[i][gps.Routes[i].Length - 1]].To, Is.EqualTo(graph.Work));
                for (int j = 0; j < i; j++)
                    CollectionAssert.AreNotEqual(gps.Routes[i], gps.Routes[j]);
            }
        }

        [TestCase(197, 13)]
        [TestCase(23, 11)]
        [TestCase(812, 14)]
        public void TerminalEntranceAndExitDoNotCrossOpposingTraffic(int seed, int blocks)
        {
            var graph = City.BuildingTheCity(seed, blocks).Bake();
            int terminals = 0;
            for (int node = 0; node < graph.Nodes.Length; node++)
            {
                var incoming = graph.Incoming[node].Select(id => graph.Lanes[id]).ToArray();
                var outgoing = graph.Outgoing[node].Select(id => graph.Lanes[id]).ToArray();
                var entry = incoming.SingleOrDefault(lane => lane.Class == RoadClass.Ramp &&
                    graph.Controls[node] == Control.Merge);
                var exit = outgoing.SingleOrDefault(lane => lane.Class == RoadClass.Ramp &&
                    graph.Controls[node] == Control.Merge);
                if (entry == null || exit == null) continue;
                terminals++;
                var mainline = outgoing.First(lane => lane.Freeway);
                int acceleration = graph.FreewayLaneByRamp(mainline, entry);
                Assert.That(graph.Lanes[acceleration].Side, Is.EqualTo(2));
                foreach (var approach in incoming.Where(lane => lane.Freeway))
                    Assert.That(graph.MovementsConflict(approach.Id, exit.Id, entry.Id, acceleration),
                        Is.False, $"terminal={node} inbound lane={approach.Id}");
            }
            Assert.That(terminals, Is.EqualTo(2));
        }

        [Test]
        public void VisibleTripCompletionKeepsTheSameDriverMoving()
        {
            var graph = City.BuildingTheCity().Bake();
            var lane = graph.Lanes.First(l => l.Class == RoadClass.Arterial && l.Length > 90);
            var traffic = new Traffic(graph, 197, 0) { VisibilityCenter = lane.Points[^1] };
            var driver = new Driver
            {
                Id = 1, Lane = lane.Id, Along = lane.Length - 16, Destination = lane.To,
                Desired = 1, Speed = 6, Headway = 1.2f, Route = Array.Empty<int>()
            };
            traffic.Drivers.Add(driver);
            for (int i = 0; i < 400 && traffic.CompletedMovements == 0; i++)
                traffic.Step(Array.Empty<Obstacle>());
            Assert.That(traffic.Drivers.Single(), Is.SameAs(driver));
            Assert.That(traffic.ExtendedTrips, Is.EqualTo(1));
            Assert.That(traffic.CompletedMovements, Is.GreaterThan(0));
        }

        [Test]
        public void OpposingDriversTakeTurnsAtParkedCarChicane()
        {
            var graph = City.BuildingTheCity().Bake();
            var first = graph.Lanes.First(lane => lane.ChicaneCenter > Lane.ChicaneClearance + 24);
            var opposing = graph.Lanes[graph.ChicaneOpposingLane[first.Id]];
            var traffic = new Traffic(graph, 197, 0);
            var a = Approach(first, 1);
            var b = Approach(opposing, 2);
            traffic.Drivers.Add(a);
            traffic.Drivers.Add(b);
            bool yielded = false;
            for (int i = 0; i < 2400 && traffic.CompletedJourneys < 2; i++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                if (!traffic.Drivers.Contains(a) || !traffic.Drivers.Contains(b)) continue;
                Assert.That(Math.Abs(a.Along - first.ChicaneCenter) < 18 &&
                    Math.Abs(b.Along - opposing.ChicaneCenter) < 18, Is.False);
                yielded |= Math.Abs(b.Along - (opposing.ChicaneCenter - Lane.ChicaneClearance)) < 2
                    && b.Speed < 1.2f;
            }
            Assert.That(yielded, Is.True);
            Assert.That(traffic.CompletedJourneys, Is.EqualTo(2));

            Driver Approach(Lane lane, int id) => new Driver
            {
                Id = id, Lane = lane.Id, Destination = lane.To,
                Along = lane.ChicaneCenter - Lane.ChicaneClearance - 18,
                Speed = 7, Desired = 1, Headway = 1.2f, Route = Array.Empty<int>()
            };
        }

        [Test]
        public void SharedStreetQueuesUseTheLeadDriversForPriority()
        {
            var city = City.FreewayRevolution();
            var graph = city.Bake();
            int road = city.Streets.FindIndex(street => street.Shared && street.Pavement.Length > 20);
            var first = graph.Lanes.First(lane => lane.Road == road);
            var opposing = graph.Lanes[graph.ChicaneOpposingLane[first.Id]];
            var traffic = new Traffic(graph, 197, 0);

            Driver Approach(Lane lane, int id, float distance) => new Driver
            {
                Id = id, Lane = lane.Id, Destination = lane.To,
                Along = lane.ChicaneCenter - Lane.ChicaneClearance - distance,
                Desired = 1, Headway = 1.2f, Route = Array.Empty<int>()
            };

            traffic.Drivers.Add(Approach(first, 3, 0));
            traffic.Drivers.Add(Approach(first, 1, 8));
            traffic.Drivers.Add(Approach(opposing, 4, 0));
            traffic.Drivers.Add(Approach(opposing, 2, 8));
            for (int i = 0; i < 2600 && traffic.CompletedJourneys < 4; i++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                bool Inside(Driver car, Lane lane) => car.Lane == lane.Id &&
                    Math.Abs(car.Along - lane.ChicaneCenter) < 22;
                Assert.That(traffic.Drivers.Any(car => Inside(car, first)) &&
                    traffic.Drivers.Any(car => Inside(car, opposing)), Is.False);
            }
            Assert.That(traffic.CompletedJourneys, Is.EqualTo(4));
        }

        [Test]
        public void CityHasDistinctRoutesAndValidConnections()
        {
            var graph = City.FirstCommute().Bake();
            var normal = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed);
            var freeway = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed * (lane.Freeway ? 1 : 4));
            var local = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed * (lane.Speed > 16 ? 5 : 1));
            Assert.That(normal.Length, Is.GreaterThan(0));
            Assert.That(freeway.Any(id => graph.Lanes[id].Freeway), Is.True);
            Assert.That(local.SequenceEqual(normal), Is.False);
            foreach (var path in new[] { normal, freeway, local })
            {
                int junction = graph.Home;
                foreach (int id in path)
                {
                    Assert.That(graph.Lanes[id].From, Is.EqualTo(junction));
                    junction = graph.Lanes[id].To;
                }
                Assert.That(junction, Is.EqualTo(graph.Work));
            }
        }

        [Test]
        public void LaneChangesRequireReciprocalBakeAdjacency()
        {
            var graph = City.FirstCommute().Bake();
            var middle = graph.Lanes.First(lane => lane.Freeway && lane.Side == 1);
            var neighbors = graph.LaneChanges[middle.Id];
            Assert.That(neighbors.Length, Is.EqualTo(2));
            foreach (int id in neighbors)
            {
                var neighbor = graph.Lanes[id];
                Assert.That(neighbor.From, Is.EqualTo(middle.From));
                Assert.That(neighbor.To, Is.EqualTo(middle.To));
                Assert.That(Math.Abs(neighbor.Side - middle.Side), Is.EqualTo(1));
                Assert.That(graph.LaneChanges[id], Has.Member(middle.Id));
            }
            var outside = graph.Lanes.First(lane => lane.Freeway && lane.Side == 2);
            Assert.That(graph.LaneChanges[outside.Id], Has.No.Member(outside.Id + 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GpsOffersThreeDifferentRoutesFromThePlayerSpawn(bool regional)
        {
            var graph = (regional ? City.FreewayRevolution() : City.FirstCommute()).Bake();
            var firstPath = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed);
            var lane = graph.Lanes[firstPath[0]];
            var gps = new Navigation(graph);
            var position = lane.At(13, out var heading);
            gps.Match(position + System.Numerics.Vector3.UnitY * .92f, heading);
            var traffic = new Traffic(graph, 197, 0);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 1);
            Assert.That(gps.MatchedLane, Is.EqualTo(lane.Id));
            var paths = gps.Plans.Select(plan => plan.Legs.Select(leg => graph.Lanes[leg.EntryLane]).ToArray()).ToArray();
            Assert.That(paths[1].Where(road => road.Freeway).Sum(road => road.Length), Is.GreaterThan(1000));
            for (int i = 0; i < paths.Length; i++)
            for (int j = 0; j < i; j++)
                CollectionAssert.AreNotEqual(paths[i].Select(road => road.Road), paths[j].Select(road => road.Road));
            if (regional)
                Assert.That(paths[0].Where(road => road.Class == RoadClass.Arterial).Sum(road => road.Length),
                    Is.GreaterThan(paths[2].Where(road => road.Class == RoadClass.Arterial).Sum(road => road.Length)));
            foreach (var plan in gps.Plans) CheckLegalRoute(graph, plan);
            Assert.That(gps.Guidance(1), Does.Contain(" in "));
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, (int)RoutePreference.Backroads, sampleTraffic: false);
            Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Backroads));
            CollectionAssert.AreEqual(paths[2].Select(road => road.Id), gps.ActiveRoute.Legs.Select(leg => leg.EntryLane));
            Assert.That(gps.Eta, Is.EqualTo(gps.EstimateRouteSeconds(gps.ReportedTraffic, gps.ActiveRoute)));
        }

        [Test]
        public void FreewayThroughLanesPreserveTheRoadsAcrossShortLinksAndConnectors()
        {
            var graph = City.FreewayRevolution().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            const int choice = (int)RoutePreference.Freeway;
            gps.Update(traffic, 477, 30, choice);
            var itinerary = gps.ActiveRoute.Legs.Select(l => graph.Lanes[l.EntryLane].Road).ToArray();
            int revision = gps.RouteRevision;

            void Verify(int roadIndex)
            {
                CheckLegalRoute(graph, gps.ActiveRoute);
                Assert.That(gps.RouteRevision, Is.EqualTo(revision));
                CollectionAssert.AreEqual(itinerary.Skip(roadIndex),
                    gps.ActiveRoute.Legs.Select(l => graph.Lanes[l.EntryLane].Road));
            }

            foreach (int lane in new[] { 478, 477, 478 })
            {
                gps.Update(traffic, lane, 15, choice);
                Assert.That(gps.ActiveRoute.Legs[0].DepartureLane, Is.EqualTo(lane));
                Verify(0);
            }
            var connector = graph.Movement(477, 479);
            var position = connector.At(connector.Length / 2, out var heading);
            gps.Match(position, heading);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, choice);
            Assert.That(gps.ActiveRoute.FirstConnectorRemaining, Is.GreaterThan(0));
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(479));
            Verify(0);
            gps.Update(traffic, 479, 12, choice);
            Verify(1);
            gps.Update(traffic, 483, 20, choice);
            Verify(2);
        }

        [Test]
        public void FreewayRecoveryCannotJumpAcrossLanesAtADivergence()
        {
            var graph = City.FreewayRevolution().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            var lane = graph.Lanes[457];

            void UpdateAt(float along)
            {
                var position = lane.At(along, out var bearing);
                gps.Match(position + System.Numerics.Vector3.UnitY * .92f, bearing);
                Assert.That(gps.MatchedLane, Is.EqualTo(lane.Id));
                gps.Update(traffic, gps.MatchedLane, gps.Remaining, (int)RoutePreference.Freeway);
            }

            UpdateAt(13);
            var earlier = gps.ActiveRoute;
            CheckLegalRoute(graph, earlier);
            Assert.That(earlier.Legs[0].DepartureLane, Is.EqualTo(458));
            Assert.That(earlier.Legs[1].EntryLane, Is.EqualTo(460));
            Assert.That(graph.AllowsMovement(lane.Id, 460), Is.False);
            var change = earlier.Legs[0].LaneChanges[0];
            var upcoming = gps.UpcomingManeuver.Value;
            Assert.That(upcoming.Kind, Is.EqualTo(ManeuverKind.Exit));
            Assert.That(graph.Lanes[upcoming.ToLane].Name, Is.EqualTo("D4 A northeast off-ramp"));
            float laneTravel = change.StartAlong - earlier.StartAlong + change.EndAlong - change.StartAlong +
                graph.Lanes[change.ToLane].Length - change.TargetAlong;
            Assert.That(upcoming.DistanceMeters, Is.GreaterThan(laneTravel));

            UpdateAt(lane.Length - 5);
            var recovery = gps.ActiveRoute;
            Assert.That(gps.DisplayedEta, Is.EqualTo(gps.Eta));
            CheckLegalRoute(graph, recovery);
            Assert.That(recovery.Legs[0].LaneChanges, Is.Empty);
            Assert.That(recovery.Legs[1].EntryLane, Is.EqualTo(459));
            Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Freeway));
            Assert.That(gps.TryActivateAlternative(earlier), Is.False);
            Assert.That(gps.ActiveRoute, Is.SameAs(recovery));

            var connector = graph.Movement(lane.Id, 459);
            var position = connector.At(connector.Length / 2, out var heading);
            gps.Match(position + System.Numerics.Vector3.UnitY * .92f, heading);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, (int)RoutePreference.Freeway);
            Assert.That(gps.ActiveRoute.FirstConnectorRemaining, Is.GreaterThan(0));
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(459));

            var next = graph.Lanes[459];
            position = next.At(12, out heading);
            gps.Match(position + System.Numerics.Vector3.UnitY * .92f, heading);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, (int)RoutePreference.Freeway);
            Assert.That(gps.ActiveRoute.Legs[0].EntryLane, Is.EqualTo(459));
            CollectionAssert.AreEqual(recovery.Legs.Skip(2), gps.ActiveRoute.Legs.Skip(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FreewayLaneChangeKeepsTheExitOnlyWhileFollowingTheDiagonal(bool changeLanes)
        {
            var graph = City.FreewayRevolution().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            const int choice = (int)RoutePreference.Freeway;
            var source = graph.Lanes[520];
            var target = graph.Lanes[521];
            gps.Update(traffic, source.Id, source.Length, choice);
            var route = gps.ActiveRoute;
            var change = route.Legs[0].LaneChanges.Single();
            Assert.That((change.FromLane, change.ToLane), Is.EqualTo((520, 521)));
            Assert.That(change.EndAlong - change.StartAlong, Is.EqualTo(45));
            Assert.That(route.Legs[1].EntryLane, Is.EqualTo(376));
            Assert.That(graph.AllowsMovement(source.Id, 376), Is.False);
            int revision = gps.RouteRevision;
            float eta = gps.Eta;
            float meters = gps.RemainingTripMeters.Value;
            float exitDistance = gps.UpcomingManeuver.Value.DistanceMeters;
            float targetStart = target.Project(source.At(change.StartAlong, out _), out _);

            void Drive(float advanced)
            {
                float fraction = advanced / (change.EndAlong - change.StartAlong);
                var from = source.At(change.StartAlong + advanced, out var bearing);
                var to = target.At(targetStart + (change.TargetAlong - targetStart) * fraction, out _);
                var position = changeLanes ? System.Numerics.Vector3.Lerp(from, to, fraction) : from;
                gps.Match(position + System.Numerics.Vector3.UnitY * .33f, bearing);
                gps.Update(traffic, gps.MatchedLane, gps.Remaining, choice);
            }

            Drive(5);
            Assert.That(gps.MatchedLane, Is.EqualTo(source.Id));
            if (!changeLanes)
            {
                Assert.That(gps.RouteRevision, Is.EqualTo(revision + 1));
                Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(524));
                Assert.That(gps.RevalidateRoute(route), Is.Null);
                CheckLegalRoute(graph, gps.ActiveRoute);
                return;
            }

            float diagonal = System.Numerics.Vector3.Distance(source.At(change.EndAlong, out _),
                target.At(change.TargetAlong, out _));
            float length = change.EndAlong - change.StartAlong;
            float following = gps.FollowingManeuver.Value.DistanceMeters;
            foreach (float advanced in new[] { 5f, 27f, 44f })
            {
                Drive(advanced);
                Assert.That(gps.MatchedLane, Is.EqualTo(advanced == 5 ? source.Id : target.Id));
                Assert.That(gps.RouteRevision, Is.EqualTo(revision));
                Assert.That(gps.ActiveRoute.Legs, Is.SameAs(route.Legs));
                Assert.That(gps.ActiveRoute.StartAlong, Is.EqualTo(advanced).Within(.05f));
                Assert.That(gps.UpcomingManeuver.Value.Kind, Is.EqualTo(ManeuverKind.Exit));
                Assert.That(gps.UpcomingManeuver.Value.ToLane, Is.EqualTo(376));
                Assert.That(gps.UpcomingManeuver.Value.InProgress, Is.False);
                Assert.That(gps.UpcomingManeuver.Value.DistanceMeters, Is.EqualTo(exitDistance -
                    MathF.Sqrt(length * length + diagonal * diagonal) * advanced / length).Within(.06f));
                Assert.That(gps.FollowingManeuver.Value.DistanceMeters, Is.LessThanOrEqualTo(following));
                following = gps.FollowingManeuver.Value.DistanceMeters;
                Assert.That(gps.RemainingTripMeters, Is.EqualTo(meters -
                    MathF.Sqrt(length * length + diagonal * diagonal) * advanced / length).Within(.06f));
                Assert.That(gps.Eta, Is.EqualTo(eta - advanced / source.Speed).Within(.01f));
                var candidate = gps.FindFastestRoute();
                Assert.That(candidate.Legs[0].LaneChanges[0], Is.EqualTo(change));
                Assert.That(gps.RevalidateRoute(candidate), Is.SameAs(candidate));
                CheckLegalRoute(graph, candidate);
            }
            Drive(45);
            Assert.That(gps.RouteRevision, Is.EqualTo(revision));
            Assert.That(gps.ActiveRoute.Legs[0].LaneChanges, Is.Empty);
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(376));
            CheckLegalRoute(graph, gps.ActiveRoute);
        }

        [Test]
        public void GuidanceTracksForkRampMergeAndExitAlongTheLegalRoute()
        {
            var nodes = new[] { new System.Numerics.Vector3(0, 0, 0), new(100, 0, 0), new(200, 0, 30),
                new(200, 0, -30), new(300, 0, 65), new(400, 0, 95), new(500, 0, 70), new(500, 0, 0) };
            Lane MakeLane(int id, int from, int to, RoadClass cls, string name = null)
            {
                var direction = System.Numerics.Vector3.Normalize(nodes[to] - nodes[from]);
                return new Lane(id, from, to, id, -1, 0,
                    new[] { nodes[from] + 5 * direction, nodes[to] - 5 * direction },
                    4, 10, cls == RoadClass.Freeway, cls, name: name);
            }
            var graph = new RoadNetwork(nodes, new[]
            {
                MakeLane(0, 0, 1, RoadClass.Collector), MakeLane(1, 1, 2, RoadClass.Collector),
                MakeLane(2, 1, 3, RoadClass.Local), MakeLane(3, 2, 4, RoadClass.Ramp, "Park entrance"),
                MakeLane(4, 4, 5, RoadClass.Freeway, "Park Freeway"), MakeLane(5, 5, 6, RoadClass.Ramp, "Market exit"),
                MakeLane(6, 6, 7, RoadClass.Local)
            }, new[] { Control.Priority, Control.Merge, Control.Priority, Control.Priority,
                Control.Merge, Control.Merge, Control.Signal, Control.Priority }, 0, 7);
            var gps = new Navigation(graph);
            var traffic = new Traffic(graph, 197, 0);

            void Check(ManeuverKind kind, int from, int to, string name)
            {
                var maneuver = gps.UpcomingManeuver.Value;
                Assert.That(maneuver.Kind, Is.EqualTo(kind));
                Assert.That((maneuver.FromLane, maneuver.ToLane), Is.EqualTo((from, to)));
                Assert.That(maneuver.RoadName, Is.EqualTo(name));
                if (to >= 0) Assert.That(graph.AllowsMovement(from, to), Is.True);
            }

            gps.Update(traffic, 0, 30, 1);
            Check(ManeuverKind.Fork, 0, 1, "collector road");
            Assert.That(gps.UpcomingManeuver.Value.Arrow, Is.EqualTo(ManeuverArrow.SlightLeft));
            float forkLength = graph.Movement(0, 1).Length;
            Assert.That(gps.FollowingManeuver.Value.Kind, Is.EqualTo(ManeuverKind.EnterRamp));
            Assert.That(gps.FollowingManeuver.Value.DistanceMeters,
                Is.EqualTo(30 + forkLength + graph.Lanes[1].Length).Within(.001f));
            float total = 30 + graph.Lanes.Skip(1).Where(lane => lane.Id != 2).Sum(lane => lane.Length);
            for (int i = 1; i < gps.ActiveRoute.Legs.Count; i++)
                total += graph.Movement(gps.ActiveRoute.Legs[i - 1].DepartureLane, gps.ActiveRoute.Legs[i].EntryLane).Length;
            Assert.That(gps.RemainingTripMeters, Is.EqualTo(total).Within(.001f));

            gps.Update(traffic, 0, 10, 1);
            Assert.That(gps.UpcomingManeuver.Value.DistanceMeters, Is.EqualTo(10).Within(.001f));
            Assert.That(gps.RemainingTripMeters, Is.EqualTo(total - 20).Within(.001f));
            var fork = graph.Movement(0, 1);
            var point = fork.At(forkLength * .6f, out var heading);
            gps.InvalidateMatch();
            gps.Match(point + System.Numerics.Vector3.UnitY * .92f, heading);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 1, sampleTraffic: false);
            Check(ManeuverKind.Fork, 0, 1, "collector road");
            Assert.That(gps.UpcomingManeuver.Value.InProgress, Is.True);
            Assert.That(gps.RemainingTripMeters, Is.EqualTo(total - 30 - forkLength * .6f).Within(.01f));

            gps.Update(traffic, 1, 50, 1);
            Check(ManeuverKind.EnterRamp, 1, 3, "Park entrance");
            gps.Update(traffic, 3, 50, 1);
            Check(ManeuverKind.Merge, 3, 4, "Park Freeway");
            gps.Update(traffic, 4, 50, 1);
            Check(ManeuverKind.Exit, 4, 5, "Market exit");
            gps.Update(traffic, 5, 50, 1);
            Check(ManeuverKind.Turn, 5, 6, "local road");
            Assert.That(gps.UpcomingManeuver.Value.Arrow, Is.EqualTo(ManeuverArrow.Right));
            gps.Update(traffic, 6, 1, 1);
            Check(ManeuverKind.Arrival, 6, -1, "Work");
            Assert.That(gps.FollowingManeuver, Is.Null);
            Assert.That(gps.Status, Is.EqualTo(NavigationStatus.EnRoute));
            gps.MarkArrived();
            gps.InvalidateMatch();
            gps.Update(traffic, 0, 10, 0);
            Assert.That(gps.Status, Is.EqualTo(NavigationStatus.Arrived));
            Assert.That(gps.RemainingTripMeters, Is.Zero);
            Assert.That(gps.ActiveRoute, Is.Null);
            Assert.That(gps.FindFastestRoute(), Is.Null);
            Assert.That(gps.UpcomingManeuver, Is.Null);
            Assert.That(gps.HasEta, Is.False);
        }

        [Test]
        public void MissedTurnAndRoadReacquisitionRefreshWithoutAdvancingTraffic()
        {
            var graph = NavigationFixture();
            var gps = new Navigation(graph);
            var traffic = new Traffic(graph, 197, 0);
            int choice = (int)RoutePreference.Backroads;
            gps.Update(traffic, 0, 5, choice);
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(1));
            var connector = graph.Movement(0, 2);
            var point = connector.At(connector.Length * .7f, out var bearing);
            gps.Match(point, bearing);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, choice);
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(2));
            Assert.That(gps.UpcomingManeuver.Value.ToLane, Is.EqualTo(2));
            Assert.That(gps.UpcomingManeuver.Value.InProgress, Is.True);
            CheckLegalRoute(graph, gps.ActiveRoute);

            gps.Match(point + System.Numerics.Vector3.UnitY * 10, bearing);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, choice);
            Assert.That(gps.Status, Is.EqualTo(NavigationStatus.NoRoadMatch));
            Assert.That(gps.ActiveRoute, Is.Null);
            Assert.That(gps.UpcomingManeuver, Is.Null);
            Assert.That(gps.FollowingManeuver, Is.Null);
            Assert.That(gps.RemainingTripMeters, Is.Null);
            point = graph.Lanes[2].At(15, out bearing);
            gps.Match(point, bearing);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, choice);
            Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Backroads));
            Assert.That(gps.ActiveRoute.Legs[0].EntryLane, Is.EqualTo(2));
            CheckLegalRoute(graph, gps.ActiveRoute);
            Assert.That(traffic.Tick, Is.Zero);
        }

        [Test]
        public void UnreachableMatchesShareTheRetryWindowAcrossFlicker()
        {
            var fixture = NavigationFixture();
            var start = new System.Numerics.Vector3(400, 0, 0);
            var end = new System.Numerics.Vector3(500, 0, 0);
            var nodes = fixture.Nodes.Concat(new[] { start, end }).ToArray();
            var lanes = fixture.Lanes.Concat(new[]
            {
                new Lane(4, 4, 5, 4, -1, 0, new[] { start, end }, 4, 10, false),
                new Lane(5, 5, 4, 4, -1, 0, new[] { end, start }, 4, 10, false)
            }).ToArray();
            var graph = new RoadNetwork(nodes, lanes, fixture.Controls.Concat(new[] { Control.Priority, Control.Priority })
                .ToArray(), fixture.Home, fixture.Work);
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);

            gps.Update(traffic, 0, 80, 0);
            gps.Update(traffic, -1, 0, 0);
            int firstRecovery = gps.RouteRevision;
            gps.Update(traffic, 4, 80, 0);
            Assert.That(gps.RouteRevision, Is.EqualTo(firstRecovery + 1));
            gps.Update(traffic, 5, 80, 0);
            int afterBothFailures = gps.RouteRevision;
            Assert.That(afterBothFailures, Is.EqualTo(firstRecovery + 2));

            for (int attempt = 0; attempt < 10; attempt++)
            {
                gps.Update(traffic, -1, 0, 0);
                Assert.That(gps.Status, Is.EqualTo(NavigationStatus.NoRoadMatch));
                gps.Update(traffic, 4 + attempt % 2, 80, 0);
                Assert.That(gps.Status, Is.EqualTo(NavigationStatus.FindingRoute));
                Assert.That(gps.RouteRevision, Is.EqualTo(afterBothFailures));
                Assert.That(gps.Plans, Is.All.Null);
            }

            for (int tick = 0; tick < 9; tick++) traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, 4, 80, 0);
            Assert.That(gps.RouteRevision, Is.EqualTo(afterBothFailures));
            traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, 4, 80, 0);
            Assert.That(gps.RouteRevision, Is.EqualTo(afterBothFailures + 1));
            gps.Update(traffic, 4, 80, 1);
            Assert.That(gps.RouteRevision, Is.EqualTo(afterBothFailures + 2));
            gps.InvalidateMatch();
            int placement = gps.RouteRevision;
            gps.Update(traffic, 4, 80, 1);
            Assert.That(gps.RouteRevision, Is.EqualTo(placement + 1));
            gps.Update(traffic, 0, 80, 1);
            Assert.That(gps.Status, Is.EqualTo(NavigationStatus.EnRoute));
            Assert.That(gps.Plans, Is.All.Not.Null);
        }

        [Test]
        public void HeadingFlipWithoutTravelDoesNotReverseTheRoute()
        {
            var fixture = NavigationFixture();
            var approach = fixture.Lanes[0];
            var offset = new System.Numerics.Vector3(0, 0, 4);
            var opposite = new Lane(4, approach.To, approach.From, approach.Road, -1, 0,
                approach.Points.Reverse().Select(point => point + offset).ToArray(), approach.Width, approach.Speed, false);
            var graph = new RoadNetwork(fixture.Nodes, fixture.Lanes.Append(opposite).ToArray(),
                fixture.Controls, fixture.Home, fixture.Work);
            var gps = new Navigation(graph);
            var traffic = new Traffic(graph, 197, 0);
            var position = graph.Lanes[0].At(30, out var heading);
            gps.Match(position, heading);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, (int)RoutePreference.Backroads);
            Assert.That(gps.HasEta, Is.True);

            int revision = gps.RouteRevision;
            gps.Match(position, -heading);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, (int)RoutePreference.Backroads);
            Assert.That(gps.MatchedLane, Is.EqualTo(approach.Id));
            Assert.That(gps.HasEta, Is.True);
            Assert.That(gps.RouteRevision, Is.EqualTo(revision));
            Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Backroads));
            gps.Match(position - 8 * heading, -heading, -heading * 6);
            Assert.That(gps.MatchedLane, Is.EqualTo(opposite.Id));
        }

        [Test]
        public void SlowReverseCountsNetTravelAcrossPauses()
        {
            var graph = City.FreewayRevolution().Bake();
            var pair = graph.Rail.Crossings.Single(c => c.Id == "H3").Lanes;
            var lane = graph.Lanes[pair[0].Lane];
            var gps = new Navigation(graph);
            var origin = lane.At(lane.Length * .5f, out var heading);
            gps.Match(origin, heading, heading * 8);
            for (int i = 0; i < 4; i++)
            {
                gps.Match(origin - heading, heading, -heading);
                gps.Match(origin, heading, heading);
            }
            for (int i = 1; i <= 10; i++)
            {
                var point = origin - i * heading;
                gps.Match(point, heading, -heading);
                gps.Match(point, -heading, System.Numerics.Vector3.Zero);
                if (i < 5) Assert.That(gps.MatchedLane, Is.EqualTo(lane.Id));
            }
            Assert.That(gps.MatchedLane, Is.EqualTo(pair[1].Lane));
        }

        [Test]
        public void PassingEitherWayOnRavineRoadPreservesGuidanceOnTheFarVerge()
        {
            var graph = City.FreewayRevolution().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var lanes = graph.Rail.Crossings.Single(c => c.Id == "H3").Lanes;
            foreach (var binding in lanes)
            {
                var lane = graph.Lanes[binding.Lane];
                var other = graph.Lanes[lanes.Single(b => b.Lane != lane.Id).Lane];
                var gps = new Navigation(graph);
                float start = lane.Length * .4f;
                void Pose(float along, float offset)
                {
                    var point = lane.At(along, out var heading);
                    other.Project(point, out var opposing);
                    var across = System.Numerics.Vector3.Normalize(opposing - point);
                    // During a skid the velocity is a better indicator than the body orientation.
                    gps.Match(point + across * offset, -heading, heading * 15);
                    gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
                }

                Pose(start, 0);
                int revision = gps.RouteRevision;
                var turn = gps.UpcomingManeuver.Value;
                float remaining = gps.RemainingTripMeters.Value;
                foreach (float offset in new[] { 3.5f, 5.4f, 7.5f, 0 })
                {
                    start += 4;
                    Pose(start, offset);
                    Assert.That(gps.RouteRevision, Is.EqualTo(revision));
                    Assert.That(gps.MatchedLane, Is.EqualTo(lane.Id));
                    Assert.That(gps.DirectorLane, Is.EqualTo(offset == 0 ? lane.Id : -1));
                    Assert.That(gps.HasEta, Is.True);
                    Assert.That(gps.RemainingTripMeters.Value, Is.LessThan(remaining));
                    Assert.That(gps.UpcomingManeuver.Value.Kind, Is.EqualTo(turn.Kind));
                    Assert.That(gps.UpcomingManeuver.Value.ToLane, Is.EqualTo(turn.ToLane));
                    Assert.That(gps.UpcomingManeuver.Value.Kind, Is.Not.EqualTo(ManeuverKind.UTurn));
                    remaining = gps.RemainingTripMeters.Value;
                }
            }
        }

        [TestCase(true, 285)]
        [TestCase(false, 986)]
        public void RailBridgeRecoveryUsesAnActualGradeCrossing(bool light, float north)
        {
            var graph = City.FreewayRevolution().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph) { CanReach = (_, _) => false };
            float along = graph.Rail.DistanceAtZ(light, north);
            var track = graph.Rail.Point(light, along);
            gps.Match(track, System.Numerics.Vector3.UnitZ);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
            Assert.That(gps.MatchedLane, Is.EqualTo(-1));
            Assert.That(gps.Recovering, Is.True);
            Assert.That(gps.RecoveryCrossing.Light, Is.EqualTo(light));
            Assert.That(gps.RecoveryMeters, Is.GreaterThan(100));
            Assert.That(gps.RemainingTripMeters.Value, Is.GreaterThan(gps.RecoveryMeters));
            Assert.That(gps.UpcomingManeuver, Is.Null);
            Assert.That(gps.HasEta, Is.True);
            CheckLegalRoute(graph, gps.ActiveRoute);
            var lane = graph.Lanes[gps.ActiveRoute.Legs[0].EntryLane];
            Assert.That(lane.Road, Is.EqualTo(gps.RecoveryCrossing.Road));
            Assert.That(lane.Freeway, Is.False);
            var position = lane.At(gps.ActiveRoute.StartAlong + 8, out var heading);
            gps.Match(position, heading);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
            Assert.That(gps.Recovering, Is.False);
            Assert.That(gps.Status, Is.EqualTo(NavigationStatus.EnRoute));
            Assert.That(gps.MatchedLane, Is.EqualTo(lane.Id));
        }

        [TestCase(true, 285)]
        [TestCase(false, 986)]
        public void RailRecoveryChecksAccessAcrossTheParapet(bool light, float north)
        {
            var graph = City.FreewayRevolution().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var s = graph.Rail.DistanceAtZ(light, north);
            var center = graph.Rail.Point(light, s);
            var outside = center + System.Numerics.Vector3.UnitX * 3;
            var gps = new Navigation(graph) { CanReach = (_, _) => false };
            gps.Match(outside, System.Numerics.Vector3.UnitZ);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
            Assert.That(gps.Recovering, Is.True);
            Assert.That(gps.RecoveryCrossing, Is.Null);
            Assert.That(gps.RecoveryTarget, Is.Null);
            gps.InvalidateMatch();
            gps.CanReach = (_, to) => System.Numerics.Vector3.Distance(to, center) < .01f;
            gps.Match(outside, System.Numerics.Vector3.UnitZ);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
            Assert.That(gps.RecoveryCrossing, Is.Not.Null);
            Assert.That(gps.RecoveryCrossing.Light, Is.EqualTo(light));
        }

        [Test]
        public void RecoveryChecksPhysicalClearanceAndKeepsTheLastPlanBehindABarrier()
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 197, 0);
            int probes = 0;
            var gps = new Navigation(graph) { CanReach = (_, to) => { probes++; return to.X <= 50; } };
            var field = new System.Numerics.Vector3(68, 0, -70);
            gps.Match(field, System.Numerics.Vector3.UnitX);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 2);
            Assert.That(gps.Recovering, Is.True);
            Assert.That(gps.RecoveryTarget.Value.X, Is.LessThanOrEqualTo(50));
            Assert.That(gps.HasEta, Is.True);
            Assert.That(gps.RecoveryMeters, Is.GreaterThan(70));
            Assert.That(probes, Is.InRange(2, 18));
            CheckLegalRoute(graph, gps.ActiveRoute);
            gps.CanReach = (_, _) => false;
            gps.Match(field - System.Numerics.Vector3.UnitZ * 20, System.Numerics.Vector3.UnitX);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 2);
            Assert.That(gps.RecoveryTarget, Is.Null);
            Assert.That(gps.ActiveRoute, Is.Not.Null);
            Assert.That(gps.UpcomingManeuver, Is.Null);
            Assert.That(gps.HasEta, Is.True);
        }

        private static void CheckLegalRoute(RoadNetwork graph, PlayerRoute plan)
        {
            Assert.That(plan, Is.Not.Null);
            Assert.That(graph.Lanes[plan.Legs[^1].DepartureLane].To, Is.EqualTo(graph.Work));
            for (int i = 0; i < plan.Legs.Count; i++)
            {
                var leg = plan.Legs[i];
                int lane = leg.EntryLane;
                float along = i == 0 ? plan.StartAlong : 0;
                foreach (var change in leg.LaneChanges)
                {
                    Assert.That(change.FromLane, Is.EqualTo(lane));
                    Assert.That(graph.LaneChanges[lane], Does.Contain(change.ToLane));
                    if (i == 0 && change.Equals(leg.LaneChanges[0]) && along > change.StartAlong)
                        Assert.That(along, Is.LessThan(change.EndAlong));
                    else
                        Assert.That(change.StartAlong, Is.GreaterThanOrEqualTo(along));
                    Assert.That(change.EndAlong, Is.InRange(change.StartAlong + 24, graph.Lanes[lane].Length - 12));
                    Assert.That(change.TargetAlong, Is.LessThanOrEqualTo(graph.Lanes[change.ToLane].Length - 12));
                    lane = change.ToLane;
                    along = change.TargetAlong;
                }
                Assert.That(leg.DepartureLane, Is.EqualTo(lane));
                if (i + 1 < plan.Legs.Count)
                    Assert.That(graph.AllowsMovement(lane, plan.Legs[i + 1].EntryLane), Is.True);
            }
        }

        [Test]
        public void GpsReportsObservedTrafficAtABoundedCadence()
        {
            var graph = City.FirstCommute().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            int lane = graph.Route(graph.Home, graph.Work, road => road.Length / road.Speed)[0];
            float remaining = graph.Lanes[lane].Length / 2;
            for (int i = 0; i < 3; i++) traffic.Step(Array.Empty<Obstacle>());

            gps.Update(traffic, lane, remaining, 1);
            var initial = gps.ReportedTraffic;
            var route = gps.Routes[1];
            Assert.That(initial, Is.SameAs(gps.ActualTraffic));
            Assert.That(initial.SourceTick, Is.EqualTo(3));
            Assert.That(gps.HasEta, Is.True);
            Assert.That(gps.ActualEta, Is.EqualTo(gps.Eta));
            Assert.That(initial[graph.Lanes.First(road => graph.Controls[road.To] == Control.Signal).Id]
                .SignalDelaySeconds, Is.GreaterThan(0));

            var active = gps.ActiveRoute;
            var inactive = gps.Plans[0];
            Assert.That(inactive, Is.Not.Null);
            for (int i = 0; i < 39; i++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                gps.Update(traffic, lane, remaining, 1);
                Assert.That(gps.ReportedTraffic, Is.SameAs(initial));
                Assert.That(gps.Plans[0], Is.SameAs(inactive));
            }
            traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, lane, remaining, 1, sampleTraffic: false);
            Assert.That(gps.ReportedTraffic, Is.SameAs(initial));
            Assert.That(gps.Plans[0], Is.Not.SameAs(inactive), "Candidate refresh has its own tick gate");
            gps.Update(traffic, lane, remaining, 1);
            var refreshed = gps.ReportedTraffic;
            Assert.That(refreshed.SourceTick, Is.EqualTo(43));
            Assert.That(gps.Routes[1], Is.SameAs(route));
            Assert.That(gps.ActiveRoute, Is.SameAs(active));
            gps.Update(traffic, lane, remaining, 1);
            Assert.That(gps.ReportedTraffic, Is.SameAs(refreshed));
            traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, lane, remaining, 1);
            Assert.That(gps.ReportedTraffic, Is.SameAs(refreshed));
            int next = route[0];
            gps.Update(traffic, next, graph.Lanes[next].Length, 1);
            CollectionAssert.AreEqual(route.Skip(1), gps.Routes[1]);
            gps.Update(traffic, -1, 0, 1);
            Assert.That(gps.HasEta, Is.False);
        }

        [Test]
        public void FakeReportChangesEtaAndRankingWithoutChangingTheSelectedPath()
        {
            var graph = NavigationFixture();
            var actual = new Traffic(graph, 671, 0);
            var simulated = new Traffic(graph, 671, 0);
            var honest = new Navigation(graph);
            var provider = new DelayedPenaltyReport();
            var gps = new Navigation(graph, provider);
            foreach (var traffic in new[] { actual, simulated })
            {
                traffic.BlockedJunctions.Add(3);
                traffic.Drivers.Add(new Driver { Id = 11, Lane = 2, Along = graph.Lanes[2].Length - 4,
                    Desired = 1, Headway = 1.2f, Route = new[] { 3 }, Destination = graph.Work });
            }
            const float remaining = 45;
            for (int i = 0; i <= 160; i++)
            {
                honest.Update(actual, 0, remaining, 0);
                gps.Update(simulated, 0, remaining, 0);
                Assert.That(gps.Routes[0], Is.EqualTo(new[] { 1 }));
                if (i == 0) Assert.That(gps.FindFastestRoute().Legs[1].EntryLane, Is.EqualTo(1));
                if (i == 160) break;
                actual.Step(Array.Empty<Obstacle>());
                simulated.Step(Array.Empty<Obstacle>());
            }

            Assert.That(provider.Calls, Is.EqualTo(5));
            Assert.That(gps.ReportedTraffic.SourceTick, Is.EqualTo(120));
            Assert.That(gps.ActualTraffic.SourceTick, Is.EqualTo(160));
            Assert.That(gps.ActualEta, Is.EqualTo(honest.Eta));
            Assert.That(gps.Eta - gps.ActualEta, Is.EqualTo(60).Within(.001f));
            var fastest = gps.FindFastestRoute();
            Assert.That(fastest.Legs[1].EntryLane, Is.EqualTo(2));
            Assert.That(gps.EstimateRouteSeconds(gps.ActualTraffic, fastest), Is.GreaterThan(gps.ActualEta));
            Assert.That(gps.EstimateRouteSeconds(gps.ReportedTraffic, fastest), Is.LessThan(gps.Eta));
            Assert.That(gps.Plans[1].Legs[1].EntryLane, Is.EqualTo(2), "Inactive preferences use reported costs");
            Assert.That(gps.TryActivateAlternative(fastest), Is.True);
            Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Arterial));
            Assert.That(gps.Routes[0], Is.EqualTo(new[] { 2, 3 }));
            gps.Update(simulated, 0, remaining, 0);
            Assert.That(gps.Routes[0], Is.EqualTo(new[] { 2, 3 }));
            gps.InvalidateMatch();
            Assert.That(gps.ActiveRoute, Is.Null);
            Assert.That(gps.UpcomingManeuver, Is.Null);
            gps.Update(simulated, 0, remaining - 3, 0, sampleTraffic: false);
            Assert.That(gps.Routes[0], Is.EqualTo(new[] { 2, 3 }));
            Assert.That(simulated.Active, Is.EqualTo(1));
            CollectionAssert.AreEqual(actual.Drivers.Select(car => (car.Id, car.Lane, car.Along, car.Speed, car.Next)),
                simulated.Drivers.Select(car => (car.Id, car.Lane, car.Along, car.Speed, car.Next)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReportedRoutesDoNotChangeLegacyDirectorEvents(bool forceFirstEvent)
        {
            var graph = NavigationFixture(workControl: Control.Signal);
            const int seed = 671;
            const int playerLane = 0;
            var honestTraffic = new Traffic(graph, seed, 0);
            var fakeTraffic = new Traffic(graph, seed, 0);
            var honest = new Navigation(graph);
            var fake = new Navigation(graph, new OfferReport { Penalty = 60 });
            var honestDirector = new Director(seed);
            var fakeDirector = new Director(seed);
            float initialDelay = honestTraffic.Observe()[1].SignalDelaySeconds;
            int eventTick = forceFirstEvent ? 0 : 85;
            // Work's signal latches the requested change at its next cycle boundary.
            const int signalCycleTick = 960 - 2 * 137;

            for (int tick = 0; tick <= signalCycleTick; tick++)
            {
                honest.Update(honestTraffic, playerLane, 80, 0);
                fake.Update(fakeTraffic, playerLane, 80, 0);
                bool force = forceFirstEvent && tick == 0;
                honestDirector.Step(honestTraffic, playerLane, 300, force: force);
                fakeDirector.Step(fakeTraffic, playerLane, 300, force: force);

                Assert.That(fakeDirector.Events, Is.EqualTo(honestDirector.Events), $"Tick {tick}");
                Assert.That((fakeTraffic.BoostNode, fakeTraffic.SlowDriver, fakeTraffic.FastDriver),
                    Is.EqualTo((honestTraffic.BoostNode, honestTraffic.SlowDriver, honestTraffic.FastDriver)), $"Tick {tick}");
                Assert.That(graph.Lanes.Select(fakeTraffic.SignalFor),
                    Is.EqualTo(graph.Lanes.Select(honestTraffic.SignalFor)), $"Tick {tick}");
                if (tick == eventTick)
                {
                    Assert.That(honest.Routes[0], Is.EqualTo(new[] { 1 }));
                    Assert.That(fake.Routes[0], Is.EqualTo(new[] { 2, 3 }));
                    Assert.That(honestDirector.Events.Single(), Does.EndWith("Demand shifted toward junction 1"));
                    Assert.That(honestTraffic.BoostNode, Is.EqualTo(1));
                }
                if (tick == eventTick + 260)
                    Assert.That(honestTraffic.BoostNode, Is.EqualTo(-1), "The demand shift expires on schedule");
                if (tick == signalCycleTick) break;
                honestTraffic.Step(Array.Empty<Obstacle>());
                fakeTraffic.Step(Array.Empty<Obstacle>());
            }

            float actualDelay = honestTraffic.Observe()[1].SignalDelaySeconds;
            Assert.That(actualDelay, Is.LessThan(initialDelay));
            Assert.That(fakeTraffic.Observe()[1].SignalDelaySeconds, Is.EqualTo(actualDelay));
        }

        [Test]
        public void DisplayedEtaRefreshesEveryFiveSecondsWhileRouteProgressStaysLive()
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            float half = graph.Lanes[0].Length / 2;
            gps.Update(traffic, 0, half, 0);
            float original = gps.DisplayedEta.Value;
            int revision = gps.RouteRevision;
            for (int i = 0; i < 99; i++) traffic.Step(Array.Empty<Obstacle>());

            gps.Update(traffic, 0, half / 2, 0);
            Assert.That(gps.RouteRevision, Is.EqualTo(revision));
            Assert.That(gps.Eta, Is.LessThan(original));
            Assert.That(gps.DisplayedEta, Is.EqualTo(original));
            traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, 0, half / 2, 0);
            Assert.That(gps.DisplayedEta, Is.EqualTo(gps.Eta));

            gps.MarkArrived();
            Assert.That(gps.DisplayedEta, Is.Null);
        }

        [Test]
        public void EtaChargesPartialRunningTimeAndOneApproachWait()
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            float half = graph.Lanes[0].Length / 2;
            gps.Update(traffic, 0, half, 0);
            float signal = gps.ActualTraffic[0].SignalDelaySeconds;
            float connector = graph.Movement(0, 1).Length / graph.Lanes[0].Speed;
            float running = (half + graph.Lanes[1].Length) / graph.Lanes[0].Speed;
            Assert.That(signal, Is.GreaterThan(0));
            Assert.That(gps.Eta, Is.EqualTo(running + signal + connector).Within(.001f));
            gps.Update(traffic, 0, half / 2, 0);
            Assert.That(gps.Eta, Is.EqualTo(running + signal + connector - half / 2 / graph.Lanes[0].Speed).Within(.001f));

            // At the stop line the entire wait is still ahead, but on the connector it has been consumed.
            gps.Update(traffic, 0, 0, 0);
            Assert.That(gps.Eta, Is.EqualTo(graph.Lanes[1].Length / graph.Lanes[1].Speed + signal + connector).Within(.001f));
            var before = graph.Lanes[0].At(graph.Lanes[0].Length - 1, out var bearing);
            gps.Match(before, bearing);
            var movement = graph.Movement(0, 1);
            var onConnector = movement.At(movement.Length / 2, out bearing);
            gps.Match(onConnector, bearing);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
            Assert.That(gps.ActiveRoute.FirstConnectorRemaining, Is.EqualTo(movement.Length / 2).Within(.01f));
            Assert.That(gps.Eta, Is.EqualTo(graph.Lanes[1].Length / graph.Lanes[1].Speed + connector / 2).Within(.01f));
        }

        [Test]
        public void RealStoppedTrafficAddsDelayWithoutCountingItsSpeedLossTwice()
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            var lane = graph.Lanes[0];
            float remaining = lane.Length / 2;
            gps.Update(traffic, 0, remaining, 0);
            float emptyEta = gps.Eta;
            gps.Update(traffic, 0, 0, 0);
            float emptyStopLineEta = gps.Eta;
            float emptySignal = gps.ActualTraffic[0].SignalDelaySeconds;
            traffic.BlockedJunctions.Add(lane.To);
            traffic.Drivers.Add(new Driver { Id = 1, Lane = 0, Along = lane.Length - 4,
                Desired = 1, Headway = 1.2f, Route = new[] { 1 }, Destination = graph.Work });
            for (int i = 0; i < 480; i++) traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, 0, remaining, 0);
            var observed = gps.ActualTraffic[0];
            Assert.That(observed.QueuedVehicles, Is.EqualTo(1));
            Assert.That(observed.AverageSpeed, Is.LessThan(lane.Speed));
            Assert.That(gps.ActualEta, Is.EqualTo(gps.Eta));
            float speedLoss = remaining / observed.AverageSpeed - remaining / lane.Speed;
            float extraWait = 2 + observed.SignalDelaySeconds - emptySignal;
            Assert.That(gps.Eta - emptyEta, Is.InRange(extraWait - .001f, extraWait + speedLoss - .001f));
            gps.Update(traffic, 0, 0, 0);
            Assert.That(gps.Eta - emptyStopLineEta, Is.EqualTo(extraWait).Within(.001f));
        }

        [Test]
        public void RouteOfferAcceptsLegalDivergenceAndKeepsPreferenceAndItinerary()
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 671, 0);
            var report = new OfferReport();
            var gps = new Navigation(graph, report);
            const int choice = (int)RoutePreference.Backroads;
            const float remaining = 80;
            gps.Update(traffic, 0, remaining, choice);
            var initial = gps.ActiveRoute;
            var offers = new RouteOffers(gps);
            Assert.That(ShowRouteOffer(offers, gps, traffic, report, choice), Is.Not.Null);
            var offer = offers.Pending;
            Assert.That(gps.ActiveRoute, Is.SameAs(initial));
            Assert.That(offer.CurrentEta, Is.EqualTo(gps.Eta));
            Assert.That(offer.Savings, Is.GreaterThan(15));
            Assert.That(offer.OfferedSourceTick, Is.EqualTo(gps.ReportedTraffic.SourceTick));
            Assert.That(offer.Description, Does.StartWith("Via "));

            report.Penalty = 55;
            AdvanceOfferSample(traffic, gps, 0, remaining - 5, choice);
            float latestCurrentEta = gps.Eta;
            int revision = gps.RouteRevision;
            Assert.That(offers.TryAccept(offer, 3, 10), Is.True);
            Assert.That(gps.RouteRevision, Is.EqualTo(revision + 1));
            Assert.That(gps.ActiveRoute.StartAlong, Is.EqualTo(graph.Lanes[0].Length - (remaining - 5)));
            Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Backroads));
            CollectionAssert.AreEqual(new[] { 2, 3 }, gps.Routes[choice]);
            Assert.That(gps.Eta, Is.EqualTo(offer.AlternativeEta));
            Assert.That(offer.SourceTick, Is.GreaterThan(offer.OfferedSourceTick));
            Assert.That(offer.CurrentEta, Is.EqualTo(latestCurrentEta));
            Assert.That(gps.UpcomingManeuver?.ToLane, Is.EqualTo(2));
            Assert.That(gps.RemainingTripMeters, Is.GreaterThan(remaining));
            for (int i = 1; i < gps.ActiveRoute.Legs.Count; i++)
                Assert.That(graph.AllowsMovement(gps.ActiveRoute.Legs[i - 1].DepartureLane,
                    gps.ActiveRoute.Legs[i].EntryLane), Is.True);
            Assert.That(offers.Pending, Is.Null);
            Assert.That(offers.Provenance, Does.Contain("Accepted").And.Contain(report.Name));

            report.PenaltyLane = 2;
            AdvanceOfferSample(traffic, gps, 0, remaining - 10, choice);
            var reverse = gps.FindFastestRoute();
            Assert.That(gps.Eta - gps.EstimateRouteSeconds(gps.ReportedTraffic, reverse), Is.GreaterThan(15));
            offers.Update(99, 10);
            Assert.That(offers.Pending, Is.Null, "Do not offer an immediate return to the abandoned corridor");
            Assert.That(gps.Routes[choice], Is.EqualTo(new[] { 2, 3 }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RouteOfferDeclineOrExpiryPreservesRouteAndDeduplicatesAfterCooldown(bool expire)
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 671, 0);
            var report = new OfferReport();
            var gps = new Navigation(graph, report);
            gps.Update(traffic, 0, 80, 0);
            var initial = gps.ActiveRoute;
            var offers = new RouteOffers(gps, cooldown: 3, expiry: 2);
            var offer = ShowRouteOffer(offers, gps, traffic, report, 0);
            Assert.That(offer, Is.Not.Null);
            if (expire)
            {
                offers.Update(4, 10);
                Assert.That(offers.TryAccept(offer, 4, 10), Is.False);
            }
            else offers.Decline(offer, 3);
            Assert.That(offers.Pending, Is.Null);
            Assert.That(gps.ActiveRoute, Is.SameAs(initial));
            Assert.That(offers.Provenance, Does.Contain(expire ? "Expired" : "Declined"));

            AdvanceOfferSample(traffic, gps, 0, 75, 0);
            double available = expire ? 7 : 6;
            offers.Update(available - .1, 10);
            Assert.That(offers.Pending, Is.Null);
            offers.Update(available, 10);
            Assert.That(offers.Pending, Is.Null, "Progress on the shared approach must not change the offer identity");
        }

        [TestCase("report")]
        [TestCase("lead")]
        [TestCase("missed")]
        [TestCase("placement")]
        [TestCase("preference")]
        public void RouteOfferRejectsStaleAcceptance(string change)
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 671, 0);
            var report = new OfferReport();
            var gps = new Navigation(graph, report);
            gps.Update(traffic, 0, 80, 0);
            var offers = new RouteOffers(gps);
            var offer = ShowRouteOffer(offers, gps, traffic, report, 0);
            Assert.That(offer, Is.Not.Null);
            switch (change)
            {
                case "report":
                    report.Penalty = 0;
                    AdvanceOfferSample(traffic, gps, 0, 80, 0);
                    break;
                case "lead":
                    gps.Update(traffic, 0, 30, 0);
                    Assert.That(gps.FindFastestRoute().Legs[1].EntryLane, Is.EqualTo(2));
                    break;
                case "missed":
                    gps.Update(traffic, 2, graph.Lanes[2].Length - 10, 0);
                    Assert.That(gps.Status, Is.EqualTo(NavigationStatus.EnRoute));
                    Assert.That(gps.ActiveRoute.Legs[0].EntryLane, Is.EqualTo(2));
                    break;
                case "placement":
                    gps.InvalidateMatch();
                    gps.Update(traffic, 0, 75, 0);
                    break;
                case "preference":
                    gps.Update(traffic, 0, 80, (int)RoutePreference.Freeway);
                    break;
            }
            var current = gps.ActiveRoute;
            Assert.That(offers.TryAccept(offer, 3, 10), Is.False);
            Assert.That(gps.ActiveRoute, Is.SameAs(current));
            Assert.That(offers.Pending, Is.Null);
            Assert.That(offers.Provenance, Does.Contain("Rejected").And.Contain($"{gps.ReportedTraffic.SourceTick} latest"));
        }

        [Test]
        public void RouteOfferRequiresTimeToRespondBeforeTheLeadLimit()
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 671, 0);
            var report = new OfferReport();
            var gps = new Navigation(graph, report);
            gps.Update(traffic, 0, 65, 0);
            report.Penalty = 60;
            AdvanceOfferSample(traffic, gps, 0, 65, 0);
            var offers = new RouteOffers(gps);
            offers.Update(2, 10);
            Assert.That(offers.Pending, Is.Null, "A new offer needs a response window before the five-second lead limit");
        }

        [Test]
        public void RouteOfferIsWithdrawnWhenTheDecisionWindowCloses()
        {
            var graph = NavigationFixture();
            var traffic = new Traffic(graph, 671, 0);
            var report = new OfferReport();
            var gps = new Navigation(graph, report);
            gps.Update(traffic, 0, 80, 0);
            var offers = new RouteOffers(gps);
            Assert.That(ShowRouteOffer(offers, gps, traffic, report, 0), Is.Not.Null);
            var active = gps.ActiveRoute;
            offers.Update(3, 20);
            Assert.That(offers.Pending, Is.Null, "At this speed the divergence is less than five seconds away");
            Assert.That(gps.ActiveRoute, Is.SameAs(active));
        }

        private static RouteOffer ShowRouteOffer(RouteOffers offers, Navigation gps, Traffic traffic,
            OfferReport report, int choice)
        {
            offers.Update(0, 10);
            Assert.That(offers.Pending, Is.Null, "The initial fastest corridor is already active");
            report.Penalty = 60;
            AdvanceOfferSample(traffic, gps, 0, 80, choice);
            offers.Update(2, 10);
            return offers.Pending;
        }

        private static void AdvanceOfferSample(Traffic traffic, Navigation gps, int lane, float remaining, int choice)
        {
            for (int i = 0; i < 40; i++) traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, lane, remaining, choice);
        }

        private sealed class OfferReport : ITrafficReportingProvider
        {
            public float Penalty { get; set; }
            public int PenaltyLane { get; set; } = 1;
            public string Name => "Offer fixture";
            public TrafficSample Report(TrafficSample sample) =>
                sample.WithCosts((id, lane) => lane.CostSeconds + (id == PenaltyLane ? Penalty : 0));
        }

        private static RoadNetwork NavigationFixture(Control workControl = Control.Priority)
        {
            var nodes = new[]
            {
                new System.Numerics.Vector3(0, 0, 0), new System.Numerics.Vector3(100, 0, 0),
                new System.Numerics.Vector3(200, 0, 0), new System.Numerics.Vector3(150, 0, 80)
            };
            Lane MakeLane(int id, int from, int to)
            {
                var direction = System.Numerics.Vector3.Normalize(nodes[to] - nodes[from]);
                return new Lane(id, from, to, id, -1, 0, new[] { nodes[from] + direction * 5, nodes[to] - direction * 5 },
                    4, 10, false, RoadClass.Arterial);
            }
            return new RoadNetwork(nodes, new[] { MakeLane(0, 0, 1), MakeLane(1, 1, 2), MakeLane(2, 1, 3), MakeLane(3, 3, 2) },
                new[] { Control.Priority, Control.Signal, workControl, Control.Priority }, 0, 2);
        }

        private sealed class DelayedPenaltyReport : ITrafficReportingProvider
        {
            private TrafficSample previous;
            public int Calls { get; private set; }
            public string Name => "Test delay and penalty";

            public TrafficSample Report(TrafficSample observation)
            {
                Calls++;
                var source = previous;
                previous = observation;
                return source?.WithCosts((id, lane) => lane.CostSeconds + (id == 1 ? 60 : 0)) ?? observation;
            }
        }

        [Test]
        public void SeededWorldProducesIdenticalTraffic()
        {
            var graph = City.FirstCommute().Bake();
            var first = new Traffic(graph, 671, 100);
            var second = new Traffic(graph, 671, 100);
            for (int i = 0; i < 900; i++)
            {
                first.Step(Array.Empty<Obstacle>());
                second.Step(Array.Empty<Obstacle>());
            }
            Assert.That(first.Active, Is.GreaterThan(80));
            CollectionAssert.AreEqual(first.Drivers.Select(x => (x.Id, x.Lane, x.Along, x.Speed)),
                second.Drivers.Select(x => (x.Id, x.Lane, x.Along, x.Speed)));
        }

        [Test]
        public void TurningPlayerDoesNotPinTheCarLeavingTheJunction()
        {
            var graph = City.FirstCommute().Bake();
            var lane = graph.Lanes[0];
            var traffic = new Traffic(graph, 13, 0);
            var car = new Driver { Id = 1, Lane = lane.Id, Destination = lane.To,
                Along = 3.6f, Speed = 0, Desired = 1, Headway = 1.3f, Route = Array.Empty<int>() };
            traffic.Drivers.Add(car);
            var turning = Obstacle.Projected(lane.Id, 0, -3.05f, 2.25f, 0, .7f, true);
            Assert.That(turning.End, Is.LessThan(0));
            Assert.That(turning.AlignedCenter, Is.Null);
            for (int i = 0; i < 30; i++) traffic.Step(new[] { turning });
            Assert.That(car.Along, Is.GreaterThan(4));
            var backing = Obstacle.Projected(lane.Id, lane.Length, 2, 2.25f, -4, .95f, true);
            Assert.That(backing.Start, Is.EqualTo(lane.Length - .85f).Within(.001f));
        }

        [Test]
        public void CloseFollowingPlayerDoesNotBrakeTheCarAhead()
        {
            var graph = City.FirstCommute().Bake();
            var lane = graph.Lanes[0];
            var traffic = new Traffic(graph, 13, 0);
            var car = new Driver { Id = 1, Lane = lane.Id, Destination = lane.To,
                Along = 60, Speed = 12, Desired = 1, Headway = 1.3f, Route = Array.Empty<int>() };
            traffic.Drivers.Add(car);

            const float playerCenter = 55.4f;
            traffic.Step(new[] { new Obstacle(lane.Id, playerCenter - 2.2f, playerCenter + 5.2f, 20, playerCenter) });
            Assert.That(car.Speed, Is.GreaterThanOrEqualTo(12));
            Assert.That(car.Along, Is.GreaterThan(60.5f));

            float ahead = car.Along + 14;
            float before = car.Speed;
            traffic.Step(new[] { new Obstacle(lane.Id, ahead - 2.2f, ahead + 2.2f, 4, ahead) });
            Assert.That(car.Speed, Is.LessThan(before));
            Assert.That(car.Speed, Is.GreaterThanOrEqualTo(before - .41f));
        }

        [Test]
        public void PlayerCutInMakesDriverBrakeAtABoundedRate()
        {
            var graph = City.FirstCommute().Bake();
            var lane = graph.Lanes[0];
            var traffic = new Traffic(graph, 13, 0);
            var car = new Driver { Id = 1, Lane = lane.Id, Destination = lane.To,
                Along = 60, Speed = 12, Desired = 1, Headway = 1.3f, Route = Array.Empty<int>() };
            traffic.Drivers.Add(car);

            var player = new Obstacle(lane.Id, 62.1f, 66.5f, 2, 64.3f, isPlayer: true);
            traffic.Step(new[] { player });
            Assert.That(car.Speed, Is.EqualTo(12 - 8 * Traffic.Dt).Within(.001f));
            Assert.That(car.Along, Is.EqualTo(60 + car.Speed * Traffic.Dt).Within(.001f));
        }

        [Test]
        public void OpposingPlayerFootprintMakesDriverBrakeWithoutOverlap()
        {
            var graph = City.FirstCommute().Bake();
            var lane = graph.Lanes[0];
            var traffic = new Traffic(graph, 13, 0);
            var car = new Driver { Id = 1, Lane = lane.Id, Destination = lane.To,
                Along = 60, Speed = 12, Desired = 1, Headway = 1.3f, Route = Array.Empty<int>() };
            traffic.Drivers.Add(car);
            for (int i = 0; i < 160; i++)
                traffic.Step(new[] { new Obstacle(lane.Id, 78, 82, -4) });
            Assert.That(car.Speed, Is.LessThan(.5f));
            Assert.That(car.Along + Traffic.CarLength * .5f, Is.LessThanOrEqualTo(78.01f));
            for (int i = 0; i < 100; i++) traffic.Step(Array.Empty<Obstacle>());
            Assert.That(car.Along, Is.GreaterThan(82));
        }

        [Test]
        public void BlockedJunctionHoldsAndReleasesTraffic()
        {
            var graph = City.FirstCommute().Bake();
            var path = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed);
            var lane = graph.Lanes[path[0]];
            var traffic = new Traffic(graph, 13, 0);
            var car = new Driver { Id = 1, Lane = lane.Id, Destination = graph.Work,
                Along = lane.Length - 10, Speed = 4, Desired = 1, Headway = 1.2f, Route = path, RouteIndex = 1 };
            traffic.Drivers.Add(car);
            traffic.BlockedJunctions.Add(lane.To);
            for (int i = 0; i < 200; i++) traffic.Step(Array.Empty<Obstacle>());
            Assert.That(car.InJunction, Is.False);
            Assert.That(car.Lane, Is.EqualTo(lane.Id));
            traffic.BlockedJunctions.Clear();
            for (int i = 0; i < 1600 && car.Lane == lane.Id; i++) traffic.Step(Array.Empty<Obstacle>());
            Assert.That(car.Lane, Is.Not.EqualTo(lane.Id));
        }

        [Test]
        public void CapturedWorldRoundTripsToTheSameLaneGeometry()
        {
            var source = City.FirstCommute();
            var capture = Commute.Gameplay.WorldDefinition.Capture(source);
            string json = UnityEngine.JsonUtility.ToJson(capture);
            var replay = UnityEngine.JsonUtility.FromJson<Commute.Gameplay.WorldDefinition>(json).Materialize();
            var baked = source.Bake();
            var rebuilt = replay.Bake();
            Assert.That(rebuilt.Lanes.Length, Is.EqualTo(baked.Lanes.Length));
            for (int i = 0; i < baked.Lanes.Length; i++)
                CollectionAssert.AreEqual(baked.Lanes[i].Points, rebuilt.Lanes[i].Points);
        }

        [Test]
        public void OpposingAndTurningQueuesClearAcrossFourCycles()
        {
            var city = new City();
            int center = city.Junction(0, 0, Control.Signal);
            int west = city.Junction(-150, 0, Control.Stop);
            int east = city.Junction(150, 0, Control.Stop);
            int south = city.Junction(0, -150, Control.Stop);
            int north = city.Junction(0, 150, Control.Stop);
            foreach (int arm in new[] { west, east, south, north }) city.Road(arm, center, 14);
            city.Home = west; city.Work = east;
            var graph = city.Bake();
            var traffic = new Traffic(graph, 31, 0);
            int count = 0;
            foreach (var arm in new[] { west, east, south, north })
            {
                var incoming = graph.Lanes[graph.Outgoing[arm][0]];
                var exits = graph.Outgoing[center].Where(id => graph.Lanes[id].To != arm).ToArray();
                for (int i = 0; i < 8; i++)
                {
                    int exit = exits[i % exits.Length];
                    traffic.Drivers.Add(new Driver { Id = ++count, Lane = incoming.Id,
                        Destination = graph.Lanes[exit].To, Along = incoming.Length - 3 - i * 7,
                        Desired = 1, Headway = .9f, Courtesy = .5f, RouteIndex = 1,
                        Route = new[] { incoming.Id, exit } });
                }
            }
            int previousCycle = 0;
            for (int tick = 1; tick <= 4 * 960; tick++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                if (tick % 960 == 0 && previousCycle < count)
                {
                    Assert.That(traffic.CompletedMovements, Is.GreaterThan(previousCycle),
                        "A full signal cycle elapsed without any movement");
                    previousCycle = traffic.CompletedMovements;
                }
                if (tick % 9 != 0) continue;
                var crossing = traffic.Drivers.Where(car => car.InJunction).ToArray();
                for (int i = 0; i < crossing.Length; i++)
                for (int j = i + 1; j < crossing.Length; j++)
                {
                    if (crossing[i].Lane == crossing[j].Lane && crossing[i].Next == crossing[j].Next)
                        Assert.That(Math.Abs(crossing[i].ConnectorT - crossing[j].ConnectorT),
                            Is.GreaterThanOrEqualTo(Traffic.CarLength));
                    else
                        Assert.That(graph.MovementsConflict(crossing[i].Lane, crossing[i].Next,
                            crossing[j].Lane, crossing[j].Next), Is.False);
                }
                foreach (var group in traffic.Drivers.Where(car => !car.InJunction).GroupBy(car => car.Lane))
                {
                    var ordered = group.Select(car => car.Along).OrderBy(value => value).ToArray();
                    for (int i = 1; i < ordered.Length; i++)
                        Assert.That(ordered[i] - ordered[i - 1], Is.GreaterThanOrEqualTo(Traffic.CarLength - .02f));
                }
            }
            Assert.That(traffic.CompletedMovements, Is.EqualTo(count));
            Assert.That(traffic.Active, Is.Zero);
        }

        [Test]
        public void ClearRegionalFreewayMovementsRetainSpeedAtLaneBoundaries()
        {
            var graph = City.FreewayRevolution().Bake();
            var movements = graph.Trips.Movements;
            foreach (var fixture in new[] { movements[0], movements[2],
                movements.First(item => item.Through && item.Name.EndsWith("through")),
                movements.First(item => item.Name.EndsWith("off-ramp")),
                movements.First(item => item.Name.EndsWith("on-ramp")) })
            {
                var route = graph.MovementRoute(fixture);
                for (int i = 0; i < route.Length - 1; i++)
                {
                    var approach = graph.Lanes[route[i]];
                    var exit = graph.Lanes[route[i + 1]];
                    if (graph.Controls[approach.To] != Control.Merge) continue;
                    var traffic = new Traffic(graph, 197, 0);
                    var driver = new Driver { Id = 1, Lane = approach.Id, Along = approach.Length - .06f,
                        Speed = Math.Min(approach.Speed, exit.Speed), Desired = 1, Headway = 1.2f,
                        Route = new[] { exit.Id }, RouteIndex = 0, Destination = exit.To };
                    traffic.Drivers.Add(driver);
                    for (int tick = 0; tick < 700 && driver.Lane == approach.Id; tick++)
                    {
                        traffic.Step(Array.Empty<Obstacle>());
                        Assert.That(driver.Speed, Is.GreaterThan(Math.Min(approach.Speed, exit.Speed) * .65f),
                            $"{fixture.Name} {approach.Id}->{exit.Id} at tick {tick}: {driver.StopReason}");
                    }
                    Assert.That(driver.Lane, Is.EqualTo(exit.Id), fixture.Name);
                }
            }
        }

        [Test]
        public void RegionalArterialsUseSignalsAndLeftArrowOnlyReleasesLeftTurns()
        {
            var graph = City.FreewayRevolution(197).Bake();
            Assert.That(graph.Controls[24], Is.EqualTo(Control.Signal));
            var traffic = new Traffic(graph, 197, 0);
            var approach = graph.Lanes[126];
            var through = graph.Lanes[37];
            var left = graph.Lanes[90];
            var crossingRoad = graph.Lanes[92];
            while (traffic.Tick < 960 && traffic.SignalFor(approach) != SignalAspect.LeftArrow)
                traffic.Step(Array.Empty<Obstacle>());
            Assert.That(traffic.SignalFor(approach), Is.EqualTo(SignalAspect.LeftArrow));
            Assert.That(traffic.SignalFor(crossingRoad), Is.EqualTo(SignalAspect.Red));
            Assert.That(traffic.SignalAllows(approach, left), Is.True);
            Assert.That(traffic.SignalAllows(graph.Lanes[128], left), Is.False);
            Assert.That(traffic.SignalAllows(approach, through), Is.False);
            for (int i = 0; i < 50; i++) traffic.Step(Array.Empty<Obstacle>());
            Assert.That(traffic.Green(approach), Is.True);
            Assert.That(traffic.SignalAllows(approach, through), Is.True);
        }

        [Test]
        public void SouthValleyKeepsAllFiveApproachesInACompactJunction()
        {
            var city = City.FreewayRevolution(197);
            var graph = city.Bake();
            const int southValley = 25;
            var outline = city.JunctionEdges[southValley];
            Assert.That(graph.Controls[southValley], Is.EqualTo(Control.Signal));
            Assert.That(graph.Incoming[southValley].Select(id => graph.Lanes[id].From).Distinct().Count(), Is.EqualTo(5));
            Assert.That(outline.Max(point => point.X) - outline.Min(point => point.X), Is.LessThan(60));
            Assert.That(outline.Max(point => point.Z) - outline.Min(point => point.Z), Is.LessThan(60));
        }

        [Test]
        public void StraightTrafficKeepsItsLaneAcrossSignalBeforePreparingForNextTurn()
        {
            var graph = City.FreewayRevolution(197).Bake();
            var traffic = new Traffic(graph, 197, 0);
            var approach = graph.Lanes[126];
            Assert.That(graph.AllowsMovement(126, 38), Is.False);
            Assert.That(graph.AllowsMovement(126, 36), Is.True);
            Assert.That(graph.MovementsConflict(126, 36, 128, 38), Is.False);
            while (traffic.Tick < 960 && !traffic.Green(approach)) traffic.Step(Array.Empty<Obstacle>());
            var driver = new Driver { Id = 1701, Lane = 126, Along = approach.Length - Traffic.RegionalStopSetback,
                Desired = 1, Headway = 1.2f, Route = new[] { 36, 307 }, Destination = graph.Lanes[307].To };
            var neighbor = new Driver { Id = 2, Lane = 128,
                Along = graph.Lanes[128].Length - Traffic.RegionalStopSetback,
                Desired = 1, Headway = 1.2f, Route = new[] { 38, 42 }, Destination = graph.Lanes[42].To };
            traffic.Drivers.Add(driver);
            traffic.Drivers.Add(neighbor);
            for (int i = 0; i < 140 && (!driver.InJunction || !neighbor.InJunction); i++)
                traffic.Step(Array.Empty<Obstacle>());
            Assert.That(driver.Next, Is.EqualTo(36));
            Assert.That(neighbor.Next, Is.EqualTo(38));
            Assert.That(driver.InJunction && neighbor.InJunction, Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void D5EastOffRampSelectsTheDedicatedTurnLane(int side)
        {
            var graph = City.FreewayRevolution().Bake();
            var movement = graph.Trips.Movements.Single(item => item.Name == "D5 B east off-ramp");
            var run = graph.MovementRoute(movement);
            Assert.That(run.Length, Is.EqualTo(4));
            var stem = graph.Lanes[run[1]];
            var pocket = graph.Incoming[movement.To].Select(id => graph.Lanes[id])
                .Single(lane => graph.IsRampTurnLane(lane) && lane.Side == side);
            var otherPocket = graph.Incoming[movement.To].Select(id => graph.Lanes[id])
                .Single(lane => graph.IsRampTurnLane(lane) && lane.Side != side);
            int exit = graph.LegalMovements[pocket.Id].First(id => graph.Lanes[id].Class == RoadClass.Arterial);
            Assert.That(graph.AllowsMovement(otherPocket.Id, exit), Is.False);
            var traffic = new Traffic(graph, 197, 0);
            var car = new Driver { Id = 1, Lane = stem.Id, Along = stem.Length - 4, Speed = 8,
                Desired = 1, Headway = 1.2f, Route = new[] { otherPocket.Id, exit }, Destination = graph.Lanes[exit].To };
            traffic.Drivers.Add(car);
            for (int i = 0; i < 200 && car.Lane == stem.Id; i++) traffic.Step(Array.Empty<Obstacle>());
            Assert.That(car.Lane, Is.EqualTo(pocket.Id));
            for (int i = 0; i < 1600 && car.Lane == pocket.Id; i++) traffic.Step(Array.Empty<Obstacle>());
            Assert.That(graph.Lanes[car.Lane].Road, Is.EqualTo(graph.Lanes[exit].Road));
        }

        [Test]
        public void OutsideArterialLaneReroutesInsteadOfTurningLeft()
        {
            var graph = City.FreewayRevolution(197).Bake();
            var outside = graph.Lanes[44];
            var turn = graph.Lanes[23];
            Assert.That(graph.SignalLeftTurn(outside, turn), Is.True);
            Assert.That(graph.AllowsMovement(outside.Id, turn.Id), Is.False);
            Assert.That(graph.AllowsMovement(42, turn.Id), Is.True);

            var traffic = new Traffic(graph, 197, 0);
            var driver = new Driver { Id = 1562, Lane = outside.Id, Along = outside.Length - Traffic.RegionalStopSetback,
                Desired = 1, Headway = 1.2f, Route = new[] { turn.Id }, Destination = turn.To };
            traffic.Drivers.Add(driver);
            traffic.Step(Array.Empty<Obstacle>());
            Assert.That(driver.Next, Is.GreaterThanOrEqualTo(0));
            Assert.That(graph.AllowsMovement(outside.Id, driver.Next), Is.True);
            Assert.That(graph.Lanes[driver.Next].To, Is.Not.EqualTo(outside.From));
            Assert.That(graph.Lanes[driver.Route[^1]].To, Is.EqualTo(turn.To));
        }

        [TestCase(756, 605, 76)]
        [TestCase(46, 606, 23)]
        public void DriverWhoMissesFinalOffRampContinuesToGateway(int id, int lane, int destination)
        {
            var graph = City.FreewayRevolution(197).Bake();
            var approach = graph.Lanes[lane];
            var departure = graph.LegalMovements[approach.Id].Single();
            var traffic = new Traffic(graph, 197, 0);
            var driver = new Driver { Id = id, Lane = approach.Id, Along = approach.Length,
                Speed = approach.Speed, Desired = 1, Headway = 1.2f, Destination = destination,
                Route = lane == 605 ? new[] { 381, 380, 336, 342, 126, 38, 307 } :
                    new[] { 381, 380, 337, 344, 127 } };
            traffic.Drivers.Add(driver);

            traffic.BlockedJunctions.Add(approach.To);
            traffic.Step(Array.Empty<Obstacle>());
            Assert.That(driver.Speed, Is.Zero, "A stationary vehicle at the lane boundary must report zero speed");
            Assert.That(driver.Next, Is.EqualTo(departure));
            traffic.BlockedJunctions.Clear();
            Assert.That(graph.IsExternalDestination(driver.Destination), Is.True);
            Assert.That(driver.Route.All(id => graph.Lanes[id].Freeway && !graph.PlayerOnly(graph.Lanes[id])), Is.True);
            for (int tick = 0; tick < 3000 && traffic.Active > 0; tick++)
                traffic.Step(Array.Empty<Obstacle>());
            Assert.That(traffic.CompletedJourneys, Is.EqualTo(1));
        }

        [Test]
        public void DriverOnCollectorRampCanRecoverToReachableGateway()
        {
            var graph = City.FreewayRevolution(197).Bake();
            var approach = graph.Lanes[537];
            var planned = graph.Lanes[538];
            const int unreachableDestination = 235;
            Assert.That(graph.AllowsMovement(approach.Id, planned.Id), Is.False);
            Assert.That(graph.LegalMovements[approach.Id], Is.EqualTo(new[] { 324 }));
            Assert.That(graph.Route(113, unreachableDestination, lane => lane.Length / lane.Speed,
                includePlayerReturns: false), Is.Empty);

            var traffic = new Traffic(graph, 197, 0);
            var driver = new Driver { Id = 1687, Lane = approach.Id, Along = approach.Length,
                Desired = 1, Headway = 1.2f, Destination = unreachableDestination,
                Route = new[] { planned.Id } };
            traffic.Drivers.Add(driver);

            for (int tick = 0; tick < 200 && driver.Lane == approach.Id; tick++)
                traffic.Step(Array.Empty<Obstacle>());
            Assert.That(driver.Lane, Is.EqualTo(324));
            Assert.That(graph.IsExternalDestination(driver.Destination), Is.True);
            Assert.That(driver.Route.All(id => !graph.PlayerOnly(graph.Lanes[id])), Is.True);

            for (int tick = 0; tick < 5000 && traffic.Active > 0; tick++)
                traffic.Step(Array.Empty<Obstacle>());
            Assert.That(traffic.CompletedJourneys, Is.EqualTo(1));
        }

        [Test]
        public void CloverleafZipperAlternatesBetweenMovingFeeders()
        {
            var graph = City.FreewayRevolution(197).Bake();
            var receiving = graph.Lanes[547];
            var feeders = graph.FeederLanes[receiving.Id];
            Assert.That(feeders, Is.EqualTo(new[] { 545, 546 }));
            var traffic = new Traffic(graph, 197, 0);
            foreach (int feeder in feeders)
            {
                var approach = graph.Lanes[feeder];
                for (int i = 0; i < 5; i++)
                    traffic.Drivers.Add(new Driver { Id = (feeder - feeders[0]) * 10 + i, Lane = feeder,
                        Along = approach.Length - 25 - i * 12, Speed = 9, Desired = 1, Headway = 1.4f,
                        Destination = receiving.To, Route = new[] { receiving.Id }, ChangeTick = int.MaxValue / 2 });
            }

            var admitted = new System.Collections.Generic.List<Driver>();
            var order = new System.Collections.Generic.List<int>();
            const int dischargeTicks = 300;
            for (int tick = 0; tick < dischargeTicks && order.Count < 10; tick++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                foreach (var driver in traffic.Drivers.Where(driver => feeders.Contains(driver.Lane)))
                {
                    if (!driver.InJunction)
                        Assert.That(driver.StoppedTicks, Is.Zero, $"Feeder {driver.Lane}, car {driver.Id}, tick {tick}");
                    if (!driver.InJunction || admitted.Contains(driver)) continue;
                    admitted.Add(driver);
                    order.Add(driver.Lane);
                }
            }
            Assert.That(order, Is.EqualTo(Enumerable.Range(0, 10).Select(i => feeders[i % 2])));
        }

        [Test]
        public void RegionalMergeDischargesAQueueAfterReceivingLaneOpens()
        {
            var graph = City.FreewayRevolution().Bake();
            int node = graph.Trips.MergeNames.Single(pair => pair.Value == "D3 A northeast entrance").Key;
            var incoming = graph.Incoming[node].Select(id => graph.Lanes[id]).Single(lane => lane.Auxiliary);
            var receiving = graph.Lanes[graph.LegalMovements[incoming.Id].Single()];
            Assert.That(graph.FreewayDiverge[incoming.To], Is.False);
            var traffic = new Traffic(graph, 197, 0);
            const int count = 7;
            for (int i = 0; i < count; i++)
                traffic.Drivers.Add(new Driver { Id = i + 1, Lane = incoming.Id,
                    Along = incoming.Length - 8 - i * 7.2f, Desired = 1, Headway = 1.2f,
                    ChangeTick = int.MaxValue / 2,
                    Route = new[] { receiving.Id }, Destination = receiving.To });

            var closure = new[] { new Obstacle(receiving.Id, 0, 12, 0) };
            for (int tick = 0; tick < 420; tick++) traffic.Step(closure);
            Assert.That(traffic.CompletedMovements, Is.Zero);
            Assert.That(traffic.Drivers.Any(driver => driver.StopReason == "Downstream obstruction" ||
                driver.BrakeReason == "Downstream obstruction"), Is.True);
            var exits = new System.Collections.Generic.List<int>();
            for (int tick = 0; tick < 800 && exits.Count < count; tick++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                int discharged = count - traffic.Drivers.Count(driver => driver.Lane == incoming.Id);
                if (exits.Count < discharged) exits.Add(tick);
                var crossing = traffic.Drivers.Where(driver => driver.InJunction &&
                    driver.Lane == incoming.Id && driver.Next == receiving.Id)
                    .OrderBy(driver => driver.ConnectorT).ToArray();
                for (int i = 1; i < crossing.Length; i++)
                    Assert.That(crossing[i].ConnectorT - crossing[i - 1].ConnectorT, Is.GreaterThan(Traffic.CarLength));
            }
            Assert.That(exits, Has.Count.EqualTo(count));
            Assert.That(exits.Skip(1).Zip(exits, (one, previous) => (one - previous) * Traffic.Dt).Max(),
                Is.LessThan(5.5f), "A queue held with clear downstream storage");
        }

        [Test]
        public void StackArrivalsPreserveThreeThroughLanesAndMergeFromAFourth()
        {
            var graph = City.FreewayRevolution(197).Bake();
            foreach (string name in new[] { "Stack B south to A northeast", "Stack B east to A northeast" })
            {
                var ramp = graph.Lanes.Single(lane => lane.Name == name);
                var accelerationLane = graph.Lanes[graph.LegalMovements[ramp.Id].Single()];
                Assert.That(accelerationLane.Side, Is.EqualTo(3));
                Assert.That(accelerationLane.Length, Is.InRange(80, 130));
                foreach (int id in graph.Incoming[ramp.To].Where(id => graph.Lanes[id].Freeway))
                {
                    var through = graph.Lanes[graph.LegalMovements[id].Single()];
                    Assert.That(through.Side, Is.EqualTo(graph.Lanes[id].Side));
                }
                var receiver = graph.Lanes[graph.LegalMovements[accelerationLane.Id].Single()];
                Assert.That(receiver.Side, Is.EqualTo(2));
                Assert.That(graph.FeederLanes[receiver.Id].Select(id => graph.Lanes[id].Side),
                    Is.EqualTo(new[] { 2, 3 }));
            }
        }

        [Test]
        public void D4NortheastExitHasTwoLanesFromFreewayToSignal()
        {
            var graph = City.FreewayRevolution(197).Bake();
            var ramp = graph.Lanes.Where(lane => lane.Name == "D4 A northeast off-ramp").ToArray();
            Assert.That(ramp, Has.Length.EqualTo(2));
            var approach = graph.Incoming[ramp[0].From].Select(id => graph.Lanes[id]).OrderBy(lane => lane.Side).ToArray();
            Assert.That(approach, Has.Length.EqualTo(4));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(graph.Lanes[graph.LegalMovements[approach[i].Id].Single()].Side, Is.EqualTo(i));
                Assert.That(graph.LegalMovements[approach[i + 2].Id], Is.EqualTo(new[] { ramp[i].Id }));
                Assert.That(graph.LegalMovements[ramp[i].Id], Is.Not.Empty);
            }
            Assert.That(graph.LegalMovements[ramp[0].Id].Intersect(graph.LegalMovements[ramp[1].Id]), Is.Empty);

            var near = graph.LegalMovements[ramp[1].Id].Select(id => graph.Lanes[id])
                .Single(exit => graph.IsDualRampRightTurn(ramp[1], exit));
            int far = graph.DualRampReceivingLane(ramp[0], near);
            Assert.That(graph.Lanes[far].Side, Is.Zero);
            Assert.That(near.Id, Is.EqualTo(graph.OutsideLane[near.Id]));
            Assert.That(graph.MovementsConflict(ramp[0].Id, far, ramp[1].Id, near.Id), Is.False);

            // Route both drivers to the same arterial, starting at the pocket entrance.
            var traffic = new Traffic(graph, 197, 0);
            var pocket = graph.Incoming[approach[2].From].Select(id => graph.Lanes[id])
                .Single(lane => lane.Side == 2);
            for (int i = 0; i < 2; i++)
                traffic.Drivers.Add(new Driver { Id = i, Lane = pocket.Id, Along = pocket.Length - 1 - i * 9,
                    Speed = 8, Desired = 1, Headway = 1.2f, Destination = near.To,
                    Route = new[] { approach[2].Id, ramp[0].Id, far } });
            var used = new HashSet<(int, int)>();
            for (int tick = 0; tick < 1600 && traffic.Active > 0; tick++)
            {
                traffic.Step(Array.Empty<Obstacle>());
                foreach (var driver in traffic.Drivers)
                    if (driver.InJunction && ramp.Any(lane => lane.Id == driver.Lane))
                        used.Add((driver.Lane, driver.Next));
            }
            Assert.That(used, Is.EquivalentTo(new[] { (ramp[0].Id, far), (ramp[1].Id, near.Id) }));
            Assert.That(traffic.CompletedJourneys, Is.EqualTo(2));
        }

        [Test]
        public void RightOnRedRequiresAFullStopAndYieldsToGreenTraffic()
        {
            var graph = City.FreewayRevolution(197).Bake();
            var traffic = new Traffic(graph, 197, 0);
            var ramp = graph.Lanes.Single(lane => lane.Name == "D4 A northeast off-ramp" && lane.Side == 1);
            int turn = graph.LegalMovements[ramp.Id]
                .Single(id => graph.IsDualRampRightTurn(ramp, graph.Lanes[id]));
            var crossing = graph.Incoming[ramp.To].Select(id => graph.Lanes[id])
                .First(lane => lane.Class == RoadClass.Arterial && graph.LegalMovements[lane.Id]
                    .Any(id => graph.MovementsConflict(ramp.Id, turn, lane.Id, id)));
            var empty = Array.Empty<Obstacle>();
            while (traffic.Green(crossing)) traffic.Step(empty);
            while (traffic.Tick < 960 &&
                (traffic.SignalFor(ramp) != SignalAspect.Red || !traffic.Green(crossing)))
                traffic.Step(empty);
            Assert.That(traffic.Tick, Is.LessThan(960));

            var driver = new Driver { Id = 1, Lane = ramp.Id, Along = ramp.Length - Traffic.RegionalStopSetback - 1,
                Speed = 2, Desired = 1, Headway = 1.2f, Destination = graph.Lanes[turn].To, Route = new[] { turn } };
            traffic.Drivers.Add(driver);
            for (int tick = 0; tick < 22; tick++) traffic.Step(empty);
            Assert.That(driver.Speed, Is.Zero.Within(.05f));
            Assert.That(driver.StopReason, Is.EqualTo("Stopping before right on red"));

            var approaching = new[] { new Obstacle(crossing.Id, crossing.Length - 12, crossing.Length - 8, 8) };
            for (int tick = 0; tick < 20; tick++) traffic.Step(approaching);
            Assert.That(driver.Speed, Is.Zero.Within(.05f));
            Assert.That(driver.StopReason, Is.EqualTo("Yielding before right on red"));
            Assert.That(driver.InJunction, Is.False);

            for (int tick = 0; tick < 80 && !driver.InJunction; tick++) traffic.Step(empty);
            Assert.That(traffic.SignalFor(ramp), Is.EqualTo(SignalAspect.Red));
            Assert.That(driver.InJunction, Is.True);
        }

        [Test]
        public void RegionalFreewayPortsKeepIndependentLegalThroughLanes()
        {
            var graph = City.FreewayRevolution().Bake();
            foreach (int node in graph.Trips.FreewayPorts)
            {
                var legal = graph.Incoming[node].SelectMany(from =>
                    graph.LegalMovements[from].Select(to => (from, to))).ToArray();
                Assert.That(legal.GroupBy(move => move.to).All(group => group.Count() <= 2), $"N{node}");
                foreach (var a in legal)
                foreach (var b in legal)
                {
                    if (a.from >= b.from || a.to == b.to) continue;
                    Assert.That(graph.MovementsConflict(a.from, a.to, b.from, b.to), Is.False,
                        $"N{node} L{a.from}→L{a.to} and L{b.from}→L{b.to}");
                }
                var through = legal.Where(move => graph.Lanes[move.from].Freeway &&
                    graph.Lanes[move.to].Freeway && graph.Lanes[move.from].Side < 2 &&
                    graph.Lanes[move.from].Side == graph.Lanes[move.to].Side).ToArray();
                if (graph.Incoming[node].Any(id => graph.Lanes[id].Freeway))
                    Assert.That(through, Has.Length.EqualTo(2), $"N{node}");
            }
        }

        [Test]
        public void RegionalExternalTrafficDoesNotUsePlayerReturnRamps()
        {
            var graph = City.FreewayRevolution().Bake();
            foreach (var source in graph.Trips.Gateways)
            {
                Assert.That(graph.Incoming[source.Outbound], Has.Length.EqualTo(2));
                Assert.That(graph.Outgoing[source.Inbound], Has.Length.EqualTo(2));
                foreach (var sink in graph.Trips.Gateways.Where(gate => gate != source))
                {
                    var route = graph.Route(source.Inbound, sink.Outbound, lane => lane.Length / lane.Speed,
                        includePlayerReturns: false);
                    Assert.That(route, Is.Not.Empty);
                    Assert.That(route.All(id => !graph.PlayerOnly(graph.Lanes[id])), Is.True);
                }
            }
        }

        [Test]
        public void MovementPreservesMouthPositionAndHeading()
        {
            var graph = City.FirstCommute().Bake();
            foreach (var lane in graph.Lanes)
            foreach (int next in graph.Outgoing[lane.To])
            {
                var target = graph.Lanes[next];
                var connector = graph.Movement(lane.Id, next);
                Assert.That(System.Numerics.Vector3.Distance(connector.At(0, out var start),
                    lane.At(lane.Length, out var entry)), Is.LessThan(.003f));
                Assert.That(System.Numerics.Vector3.Distance(connector.At(connector.Length, out var end),
                    target.At(0, out var exit)), Is.LessThan(.003f));
                Assert.That(System.Numerics.Vector3.Dot(start, entry), Is.GreaterThan(.85f));
                Assert.That(System.Numerics.Vector3.Dot(end, exit), Is.GreaterThan(.85f));
            }
        }

        [Test]
        public void SettledIncidentCanRejoinNearItsDestinationJunction()
        {
            var graph = City.FirstCommute().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var lane = graph.Lanes[0];
            var car = new Driver { Id = 1, Lane = lane.Id, Destination = lane.To,
                Along = lane.Length - 8, Desired = 1, Headway = 1.2f, Route = Array.Empty<int>() };
            traffic.Drivers.Add(car);
            traffic.Displace(car);
            Assert.That(traffic.Rejoin(car, lane.Id, car.Along, 0,
                new[] { new Obstacle(lane.Id, car.Along - 1, car.Along + 1, 0) }), Is.False);
            Assert.That(traffic.Rejoin(car, lane.Id, car.Along, 0, Array.Empty<Obstacle>()), Is.True);
            for (int i = 0; i < 140; i++) traffic.Step(Array.Empty<Obstacle>());
            Assert.That(traffic.Recoveries, Is.EqualTo(1));
            Assert.That(traffic.Active, Is.Zero);
        }

        [Test]
        public void CommuteRequiresSlowArrivalAndStopsTheClock()
        {
            var commute = new CommuteRun();
            commute.Step(20, false, 0);
            commute.Step(10, true, 16);
            Assert.That(commute.Arrival, Is.LessThan(0));
            commute.Step(2, true, .5f);
            commute.Step(10, false, 14);
            Assert.That(commute.Arrival, Is.EqualTo(32));
            Assert.That(commute.Elapsed, Is.EqualTo(32));
            Assert.That(new CommuteRun().Elapsed, Is.Zero);
        }
    }
}
