using System;
using System.Linq;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class ForwardRouteTests
    {
        private sealed class Penalty : ITrafficReportingProvider
        {
            public string Name => "Turn queue";
            public float Seconds;
            public int Lane;
            public TrafficSample Report(TrafficSample sample) => sample.WithCosts((id, lane) =>
                lane.CostSeconds + (id == Lane ? Seconds : 0));
        }

        // From the outside lane the driver may change left before the stop line.
        // Continuing straight leads to a legal U-turn, then a right to the same destination.
        private static RoadNetwork LeftTurn()
        {
            var nodes = new[] { new Vector3(-200, 0, 0), Vector3.Zero,
                new Vector3(0, 0, 120), new Vector3(65, 0, 0) };
            Lane Link(int id, int from, int to, int road, int side = 0)
            {
                var h = Vector3.Normalize(nodes[to] - nodes[from]);
                var offset = Vector3.Cross(Vector3.UnitY, h) * (side + .5f) * 3.5f;
                return new Lane(id, from, to, road, side == 0 ? -1 : 0, side,
                    new[] { nodes[from] + h * 6 + offset, nodes[to] - h * 6 + offset },
                    3.5f, 10, false, RoadClass.Arterial);
            }
            return new RoadNetwork(nodes, new[] { Link(0, 0, 1, 0), Link(1, 0, 1, 0, 1),
                Link(2, 1, 2, 1), Link(3, 1, 3, 2), Link(4, 3, 1, 2) },
                new[] { Control.Priority, Control.Signal, Control.Priority, Control.Priority }, 0, 2,
                trips: new RegionalTrips { DiamondSignals = new(), FreewayPorts = new() });
        }

        [Test]
        public void AvoidsGoingOutAndBackEvenWhenTheLeftLaneCostsMore()
        {
            var graph = LeftTurn();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph, new Penalty { Seconds = 500 });
            gps.Update(traffic, 1, 180, 0);
            foreach (var plan in gps.Plans.Append(gps.FindFastestRoute()))
            {
                Assert.That(plan.Legs.Count, Is.EqualTo(2));
                Assert.That(plan.Legs[0].DepartureLane, Is.EqualTo(0));
                Assert.That(plan.Legs[1].EntryLane, Is.EqualTo(2));
            }
            Assert.That(gps.Eta, Is.GreaterThan(400), "The reported queue remains real to the navigator");
            var offers = new RouteOffers(gps);
            offers.Update(0, 10);
            Assert.That(offers.Pending, Is.Null);
        }

        [TestCase(30f)]
        [TestCase(120f)]
        public void SouthValleyLeftQueueCannotInduceAReturnViaTheSouthNeighborhood(float seconds)
        {
            var graph = City.FreewayRevolution(197).Bake();
            var outside = graph.Lanes.Single(l => l.Road == 20 && l.From == 9 && l.Side == 2);
            var left = graph.Lanes.Single(l => l.Road == outside.Road && l.From == 9 && l.Side == 0);
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph, new Penalty { Seconds = seconds, Lane = left.Id });
            gps.Update(traffic, outside.Id, 645, (int)RoutePreference.Backroads);
            foreach (var plan in gps.Plans.Append(gps.FindFastestRoute()))
            {
                Assert.That(plan, Is.Not.Null);
                var nodes = plan.Legs.Select(l => graph.Lanes[l.EntryLane].To).ToArray();
                Assert.That(nodes.Distinct().Count(), Is.EqualTo(nodes.Length));
                Assert.That(nodes.Count(node => node == outside.To), Is.EqualTo(1));
                Assert.That(plan.Legs.Any(l => graph.PlayerOnly(graph.Lanes[l.EntryLane])), Is.False);
            }
            if (seconds == 30)
            {
                // The owner observed a right onto road 43, then an immediate U-turn.
                Assert.That(gps.ActiveRoute.Legs[0].DepartureLane, Is.EqualTo(left.Id));
                Assert.That(graph.Lanes[gps.ActiveRoute.Legs[1].EntryLane].Road, Is.EqualTo(21));
            }
            Assert.That(gps.FollowingManeuver?.Kind, Is.Not.EqualTo(ManeuverKind.UTurn));
        }

        [Test]
        public void UnavoidableReturnCanGuideAMissedTurnButCannotBeAcceptedAsAnOffer()
        {
            var graph = LeftTurn();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            gps.Update(traffic, 1, 5, 0);
            var recovery = gps.ActiveRoute;
            Assert.That(recovery.Legs.Select(l => l.EntryLane), Is.EqualTo(new[] { 1, 3, 4, 2 }));
            Assert.That(gps.UpcomingManeuver?.Kind, Is.EqualTo(ManeuverKind.UTurn));
            var earlier = new Navigation(graph);
            earlier.Update(traffic, 1, 180, 0);
            var forward = earlier.ActiveRoute;
            Assert.That(earlier.RevalidateRoute(recovery), Is.Not.Null);
            Assert.That(earlier.TryActivateAlternative(recovery), Is.False);
            Assert.That(earlier.ActiveRoute, Is.SameAs(forward));
        }

        private sealed class PenalizedExit : ITrafficReportingProvider
        {
            public string Name => "Exit queue";
            public TrafficSample Report(TrafficSample sample) => sample.SourceTick == 0 ? sample :
                sample.WithCosts((id, lane) => lane.CostSeconds + (id == 1 ? 100 : 0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void APreviouslyValidOfferCannotRedirectAReversingOrPassingDriver(bool reversing)
        {
            var points = new[] { Vector3.Zero, new Vector3(180, 0, 0), new Vector3(360, 0, 0),
                new Vector3(270, 0, 90) };
            Lane Link(int id, int from, int to) =>
                new(id, from, to, id, -1, 0, new[] { points[from], points[to] }, 3.5f, 10, false);
            var graph = new RoadNetwork(points, new[] { Link(0, 0, 1), Link(1, 1, 2),
                Link(2, 1, 3), Link(3, 3, 2) }, new Control[4], 0, 2);
            var traffic = new Traffic(graph, 197, 0);
            var report = new PenalizedExit();
            var gps = new Navigation(graph, report);
            var lane = graph.Lanes[0];
            var point = lane.At(10, out var heading);
            gps.Match(point, heading, heading * 10);
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
            var offers = new RouteOffers(gps);
            for (int i = 0; i < 40; i++) traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, 0, gps.Remaining, 0);
            offers.Update(0, 10);
            Assert.That(offers.Pending, Is.Not.Null);
            var active = gps.ActiveRoute;
            var offer = offers.Pending;
            var pose = reversing ? point - heading : point + Vector3.UnitZ * 3.5f;
            gps.Match(pose, heading, heading * (reversing ? -3 : 10));
            gps.Update(traffic, gps.MatchedLane, gps.Remaining, 0);
            Assert.That(offers.TryAccept(offer, 1, 10), Is.False);
            Assert.That(offers.Pending, Is.Null);
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(active.Legs[1].EntryLane));
        }
    }
}
