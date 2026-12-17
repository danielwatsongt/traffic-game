using System;
using System.Linq;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class RollingRoadblockTests
    {
        private static Traffic Freeway(int existing, bool hidden = true, int width = 2)
        {
            var city = new City();
            city.Home = city.Junction(0, 0, Control.Priority);
            int mid = city.Junction(0, 1400, Control.Priority);
            city.Work = city.Junction(0, 2200, Control.Priority);
            city.Road(city.Home, mid, 25, lanes: width, freeway: true, oneWay: true, roadClass: RoadClass.Freeway);
            city.Road(mid, city.Work, 25, lanes: width, freeway: true, oneWay: true, roadClass: RoadClass.Freeway);
            var t = new Traffic(city.Bake(), 197, 0) { InitialFill = false, OutsideCamera = _ => hidden };
            for (int i = 0; i < existing; i++)
                t.Drivers.Add(new Driver { Id = 200 + i, Lane = i, Along = 165 + i * 5, Speed = 23 + i,
                    Headway = 1.3f, Desired = 1, Route = new[] { 2 + i }, Destination = city.Work });
            return t;
        }

        private static GodDirector Director(bool manual)
        {
            var d = new GodDirector(197, new CommuteSensor());
            d.Register(new RollingRoadblock());
            d.Command("Intensity", value: 100);
            if (manual) d.Command("Trigger", "roadblock");
            return d;
        }

        private static void Observe(Traffic t, GodDirector d, float at, float speed, int capacity = 2)
        {
            t.VisibilityCenter = t.Network.Lanes[0].At(at, out _);
            t.Target = t.Active;
            t.Step(Array.Empty<Obstacle>());
            t.Target = capacity;
            d.Step(t, 0, at, speed, 600);
        }

        [Test]
        public void EmptyThirdThroughLaneRulesOutAPair()
        {
            var t = Freeway(0, width: 3);
            var d = Director(true);
            for (int i = 0; i < 50; i++) Observe(t, d, 80, 25);
            Assert.That(t.Active, Is.Zero);
            Assert.That(d.Active.Count, Is.Zero);
        }

        [TestCase(0, false)]
        [TestCase(0, true)]
        [TestCase(1, true)]
        [TestCase(2, false)]
        public void ClockStartsOnlyWhenPlayerReachesThePair(int existing, bool manual)
        {
            var t = Freeway(existing, existing < 2);
            var originals = t.Drivers.ToArray();
            var d = Director(manual);
            float at = 80;
            int held = 0;
            bool paired = false;
            for (int tick = 1; tick < 490; tick++)
            {
                // Deliberately spend six seconds well behind, then catch and follow.
                float speed = tick <= 4 || tick > 126 ? 29 : 18.5f;
                if (t.Active == 2 && t.Drivers[0].Along - at < 13) speed = t.Drivers[0].Speed;
                Observe(t, d, at, speed);
                if (tick == 4)
                {
                    Assert.That(t.Active, Is.EqualTo(2));
                    Assert.That(t.Drivers, Is.SupersetOf(originals));
                    Assert.That(d.Reserved, Is.GreaterThan(0));
                }
                if (tick <= 126) Assert.That(d.Starts, Is.Zero);
                if (d.Active.Count > 0)
                {
                    var run = d.Active.Single();
                    paired |= run.Phase == "Paired";
                    if (!run.Pending)
                    {
                        var a = t.Drivers[0];
                        var b = t.Drivers[1];
                        Assert.That(run.Phase, Is.EqualTo("Holding"));
                        Assert.That(a.Along - at, Is.InRange(4f, 18f));
                        Assert.That(b.Along - at, Is.InRange(4f, 18f));
                        Assert.That(Math.Abs(a.Along - b.Along), Is.LessThan(1.1f));
                        Assert.That(Math.Abs(a.Speed - b.Speed), Is.LessThan(.35f));
                        t.Pose(a, out var x, out _);
                        t.Pose(b, out var y, out _);
                        Assert.That(Math.Abs(y.X - x.X) - a.Width, Is.InRange(1.53f, 1.68f));
                        held++;
                    }
                }
                at += speed * Traffic.Dt;
            }
            Assert.That(paired, Is.True);
            Assert.That(held, Is.EqualTo(140));
            Assert.That(d.Starts, Is.EqualTo(1));
            Assert.That(d.Reserved, Is.Zero);
            Assert.That(d.Active, Is.Empty);
            Assert.That(t.Drivers.All(car => car.Speed > 20), Is.True);
        }

        [TestCase(0, false, 2, 29)]
        [TestCase(1, false, 2, 29)]
        [TestCase(0, true, 1, 29)]
        [TestCase(2, true, 2, 6)]
        public void RespectsCameraCapacityAndSlowApproach(int count, bool hidden, int limit, int speed)
        {
            var t = Freeway(count, hidden);
            var d = Director(true);
            for (int tick = 0; tick < 18; tick++) Observe(t, d, 80, speed, limit);
            Assert.That(t.Active, Is.EqualTo(count));
            Assert.That(d.Active, Is.Empty);
            Assert.That(d.Reserved, Is.Zero);
        }

        [Test]
        public void DisplacementCancelsMatchingAndReleasesTheOtherDriver()
        {
            var t = Freeway(2);
            var d = Director(false);
            for (int tick = 0; tick < 6; tick++) Observe(t, d, 80, 29);
            Assert.That(d.Reserved, Is.GreaterThan(0));
            t.Drivers[0].Displaced = true;
            Observe(t, d, 80, 29);
            Assert.That(d.Reserved, Is.Zero);
            Assert.That(d.Active, Is.Empty);
            Assert.That(d.Starts, Is.Zero);
        }
    }
}
