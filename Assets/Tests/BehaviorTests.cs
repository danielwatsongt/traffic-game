using System;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class DriverPowerTests
    {
        private sealed class Window : IDirectorSensor
        {
            public bool Observe(DirectorContext c)
            {
                c.PreviousLane = 1;
                c.ChangedAt = c.Tick;
                return true;
            }
        }

        private static Traffic Fixture()
        {
            var nodes = new[] { Vector3.Zero, Vector3.UnitX * 1200, Vector3.UnitX * 1800 };
            Lane Parallel(int i) => new(i, 0, 1, 0, 1 - i, i,
                new[] { Vector3.UnitZ * (4 * i), nodes[1] + Vector3.UnitZ * (4 * i) }, 4, 14, false);
            var exit = new Lane(2, 1, 2, 1, -1, 0, new[] { nodes[1] + Vector3.UnitX * 10, nodes[2] }, 4, 14, false);
            var graph = new RoadNetwork(nodes, new[] { Parallel(0), Parallel(1), exit },
                new[] { Control.Priority, Control.Merge, Control.Priority }, 0, 2);
            var traffic = new Traffic(graph, 197, 0);
            void Place(int lane, float station)
            {
                traffic.Drivers.Add(new Driver
                {
                    Lane = lane, Along = station, Id = traffic.Drivers.Count + 1,
                    Speed = 10, Desired = 1, Headway = 1.4f, Route = new[] { 2 }, Destination = 2
                });
            }
            Place(0, 90);
            Place(1, 90);
            Place(0, 135);
            Place(0, 1020);
            return traffic;
        }

        private static GodDirector Select(string id)
        {
            var d = new GodDirector(197, new Window());
            DriverPowers.Register(d);
            d.Command("ClearSolo", id);
            d.Begin(0);
            return d;
        }

        [Test]
        public void LaneChoiceAffectsBothPacesThenReleasesOnDisplacement()
        {
            var traffic = Fixture();
            var d = Select("pace");
            var first = traffic.Drivers[0];
            var old = traffic.Drivers[1];
            void Step()
            {
                traffic.Step(Array.Empty<Obstacle>());
                d.Step(traffic, 0, 5, 8, 400);
            }
            for (int i = 0; i < 12; i++) Step();
            Assert.That(first.TargetSpeed, Is.LessThan(14));
            Assert.That(old.TargetSpeed, Is.GreaterThan(14));
            traffic.Displace(first);
            Step();
            Assert.That(d.Active, Is.Empty);
            Step();
            Assert.That(old.TargetSpeed, Is.EqualTo(14).Within(.001));
        }

        [TestCase("pace")]
        [TestCase("gap")]
        [TestCase("hesitate")]
        [TestCase("yield")]
        [TestCase("cut-in")]
        public void SoloExpiresWithoutForcingAnOccupiedLane(string id)
        {
            var traffic = Fixture();
            var d = Select(id);
            // Keep a follower alongside the incentivized car. An incentive may
            // never force a lane change into the occupied neighbor's footprint.
            var adjacent = traffic.Drivers[1];
            bool isolated = false;
            for (int i = 0; i < 215; i++)
            {
                float before = adjacent.Along;
                traffic.Step(Array.Empty<Obstacle>());
                d.Step(traffic, 0, id == "yield" ? 810 : 5, 8, 400);
                if (d.Starts > 0 && !isolated) { d.Command("All", value: 0); isolated = true; }
                Assert.That(adjacent.Along - before, Is.InRange(0f, 1f));
                if (id == "cut-in" && Math.Abs(adjacent.Along - traffic.Drivers[0].Along) < Traffic.CarLength)
                    Assert.That(adjacent.Lane, Is.EqualTo(1));
            }
            Assert.That(d.Starts, Is.EqualTo(1));
            Assert.That(d.Active, Is.Empty);
            Assert.That(traffic.Drivers[0].TargetSpeed, Is.EqualTo(14).Within(.001));
        }
    }
}

