using System;
using System.Linq;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class StreetWorksTests
    {
        [TestCase(197)]
        [TestCase(311)]
        [TestCase(0)]
        public void NamedSitesKeepTravelLanesAndSharedStreetSpace(int seed)
        {
            var city = City.FreewayRevolution(seed);
            var graph = city.Bake();
            var works = city.StreetWorks;
            Assert.That(city.Streets.Count, Is.EqualTo(307));
            Assert.That(graph.Lanes.Length, Is.EqualTo(782));
            Assert.That(city.Streets.Count(r => works[r] == StreetTreatment.Parking), Is.EqualTo(12));
            Assert.That(city.Streets.Count(r => works[r] == StreetTreatment.Downtown), Is.EqualTo(10));
            foreach (var road in city.Streets.Where(r => works[r] != StreetTreatment.None))
            {
                Assert.That(road.Shared || road.Freeway || road.Class == RoadClass.Ramp, Is.False);
                if (works[road] == StreetTreatment.Parking)
                    Assert.That(road.HasParkingChicane, Is.False);
                if (works[road] == StreetTreatment.Narrows || works[road] == StreetTreatment.CreekBridge)
                {
                    Assert.That(road.Elevated, Is.True);
                    var span = road.Pavement.Where(p => StreetWorks.Parapet(works[road], p)).ToArray();
                    Assert.That(span.Length, Is.GreaterThan(40));
                    Assert.That(span.Max(p => p.Y - city.GroundAt(p.X, p.Z)), Is.GreaterThan(6));
                    Assert.That(road.HalfPavement - road.Width * road.Lanes, Is.GreaterThan(.4f));
                }
            }
            Assert.That(City.FirstCommute().StreetWorks, Is.Null);
        }

        [Test]
        public void DrainageLeavesAnOpenCrossingAndShallowBanks()
        {
            var city = City.FreewayRevolution();
            var works = city.StreetWorks;
            var drain = city.Streets.Single(r => works[r] == StreetTreatment.Ditch);
            Vector3 start = city.Nodes[drain.From], end = city.Nodes[drain.To];
            var right = Vector3.Normalize(new Vector3(end.Z - start.Z, 0, start.X - end.X));
            float Sample(float fraction, float width)
            {
                var p = Vector3.Lerp(start, end, fraction) + right * width;
                return works.DrainageHeight(p.X, p.Z);
            }
            Assert.That(Sample(.32f, 18), Is.LessThan(-1));
            Assert.That(Sample(.32f, 25), Is.GreaterThan(.35f));
            for (int i = 0; i < 60; i++)
            {
                float width = i * .5f;
                Assert.That(Sample(.5f, width), Is.Zero);
                Assert.That(Sample(.32f, -width), Is.Zero);
                Assert.That(Math.Abs(Sample(.32f, width + .5f) - Sample(.32f, width)), Is.LessThan(.16f));
            }
        }

        [Test]
        public void NarrowsQueuesBothWaysAndDrainsWithLegalSurfaceBypass()
        {
            var city = City.FreewayRevolution();
            var graph = city.Bake();
            int road = city.Streets.FindIndex(r => city.StreetWorks[r] == StreetTreatment.Narrows);
            var lanes = graph.Lanes.Where(lane => lane.Road == road).ToArray();
            Assert.That(lanes.Length, Is.EqualTo(2));
            foreach (var lane in lanes)
            {
                var alternate = graph.Route(lane.From, lane.To, l =>
                    l.Road == road || l.Freeway || l.Class == RoadClass.Ramp ? float.PositiveInfinity : l.Length / l.Speed);
                Assert.That(alternate, Is.Not.Empty);
                var traffic = new Traffic(graph, 197, 0);
                float bridge = lane.Project(new Vector3(-183, 30, -1178), out _);
                var obstruction = new[] { new Obstacle(lane.Id, bridge - 2, bridge + 2, 0) };
                for (int i = 0; i < 5; i++)
                    traffic.Drivers.Add(new Driver
                    {
                        Id = 100 + i, Lane = lane.Id, Destination = lane.To, Along = bridge - 65 - i * 22,
                        Speed = 9, Desired = 1, Headway = 1.1f, Route = Array.Empty<int>()
                    });
                for (int i = 0; i < 500; i++) traffic.Step(obstruction);
                Assert.That(traffic.Drivers.Count, Is.EqualTo(5));
                Assert.That(traffic.Drivers.All(d => d.Speed < .5f && d.Along < bridge - 2), Is.True);
                for (int i = 0; i < 300 && traffic.Drivers.Any(d => d.Along < bridge); i++)
                    traffic.Step(Array.Empty<Obstacle>());
                Assert.That(traffic.Drivers.All(d => d.Along > bridge), Is.True);
            }
        }
    }
}
