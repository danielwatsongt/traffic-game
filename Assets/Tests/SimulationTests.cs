
using System;
using System.Linq;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class SimulationTests
    {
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

