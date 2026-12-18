using System;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class IncidentTests
    {
        private sealed class Window : IDirectorSensor
        {
            public bool Observe(DirectorContext c)
            {
                c.Ahead = new[] { 0 };
                return c.Tick == 1;
            }
        }

        private static Traffic Fixture(bool passing, bool freeway = false)
        {
            var nodes = new[] { Vector3.Zero, Vector3.UnitX * 700, Vector3.UnitX * 1000 };
            Lane Parallel(int i) => new(i, 0, 1, 0, passing ? 1 - i : -1, i,
                new[] { Vector3.UnitZ * (4 * i), nodes[1] + Vector3.UnitZ * (4 * i) }, 4, 14, freeway, freeway ? RoadClass.Freeway : RoadClass.Unclassified);
            var exit = new Lane(2, 1, 2, 1, -1, 0, new[] { nodes[1] + Vector3.UnitX * 10, nodes[2] }, 4, 14, false);
            var graph = new RoadNetwork(nodes, new[] { Parallel(0), Parallel(1), exit },
                new[] { Control.Priority, Control.Priority, Control.Priority }, 0, 2);
            var t = new Traffic(graph, 197, 0);
            t.Drivers.Add(new Driver { Lane = 0, Along = 200, Id = 1, Speed = 11, Desired = 1,
                Headway = 1.5f, Route = new[] { 2 }, Destination = 2 });
            return t;
        }

        private static GodDirector Select(string id)
        {
            var d = new GodDirector(197, new Window());
            IncidentPowers.Register(d);
            d.Command("ClearSolo", id);
            d.Begin(0);
            return d;
        }

        private static void Step(Traffic t, GodDirector d, float along = 5)
        {
            t.Step(Array.Empty<Obstacle>());
            d.Step(t, 0, along, 12, 400);
        }

        [TestCase("stall")]
        [TestCase("restriction")]
        public void BrakesContinuouslyAndRestoresOrdinaryAcceleration(string power)
        {
            var t = Fixture(true);
            var d = Select(power);
            var car = t.Drivers[0];
            Step(t, d);
            Assert.That(d.Starts, Is.EqualTo(1));
            for (int i = 0; i < 115; i++)
            {
                float station = car.Along, speed = car.Speed;
                Step(t, d);
                Assert.That(car.Along - station, Is.InRange(0f, 14 * Traffic.Dt));
                Assert.That(speed - car.Speed, Is.LessThanOrEqualTo(2.41f * Traffic.Dt));
            }
            Assert.That(car.Speed, Is.EqualTo(power == "stall" ? 0 : 2.4f).Within(.01));
            Assert.That(t.Stalled(car), Is.EqualTo(power == "stall"));
            Assert.That(t.Observe()[0].AverageSpeed, Is.LessThan(13));
            int lit = 0;
            for (int i = 0; i < 14; i++)
            {
                var lamps = t.Flashers(car);
                Assert.That(lamps.left, Is.EqualTo(lamps.right));
                if (lamps.left) lit++;
                Step(t, d);
            }
            Assert.That(lit, Is.EqualTo(power == "stall" ? 7 : 0));
            for (int i = 0; i < 206; i++) Step(t, d);
            Assert.That(d.Active, Is.Empty);
            Assert.That(t.Stalled(car), Is.False);
            Assert.That(car.Speed, Is.GreaterThan(5));
            Assert.That(t.Active, Is.EqualTo(1));
        }

        [Test]
        public void FreewayFollowerRetriesImmediatelyWhenPassingGapOpens()
        {
            var t = Fixture(true, freeway: true);
            var d = Select("stall");
            for (int i = 0; i < 110; i++) Step(t, d);
            var stalled = t.Drivers[0];
            Assert.That(t.Stalled(stalled), Is.True);
            var follower = new Driver { Lane = 0, Along = stalled.Along - 14, Id = 2,
                Desired = 1, Headway = 1.5f, Route = new[] { 2 }, Destination = 2 };
            var beside = new Driver { Lane = 1, Along = follower.Along, Id = 3,
                Desired = 1, Headway = 1.5f, Route = new[] { 2 }, Destination = 2 };
            t.Drivers.Add(follower);
            t.Drivers.Add(beside);
            Step(t, d);
            Assert.That(follower.Lane, Is.Zero, "Do not sideswipe the adjacent car.");
            beside.Along += 75;
            Step(t, d);
            Assert.That(follower.Lane, Is.EqualTo(1));
            Assert.That(follower.PreviousLane, Is.Zero, "Use the ordinary lane change animation.");
            Assert.That(follower.Decision, Is.EqualTo("Passing stall"));
        }

        [Test]
        public void RejectsBlindOrSoleLaneAndAbortsWhenBypassIsLost()
        {
            var d = Select("stall");
            Step(Fixture(false), d);
            Assert.That(d.Starts, Is.Zero);
            d = Select("stall");
            Step(Fixture(true), d, 190);
            Assert.That(d.Starts, Is.Zero);
            var t = Fixture(true);
            d = Select("stall");
            Step(t, d);
            Assert.That(d.Starts, Is.EqualTo(1));
            t.BlockedJunctions.Add(1);
            Step(t, d);
            Assert.That(d.Active, Is.Empty);
            t.BlockedJunctions.Clear();
            Step(t, d);
            Assert.That(t.Drivers[0].LastAcceleration, Is.Positive);
        }
    }
}
