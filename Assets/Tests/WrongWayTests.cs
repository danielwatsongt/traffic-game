using System;
using System.Linq;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class WrongWayTests
    {
        private static RoadNetwork Street(RoadClass kind = RoadClass.Local, bool oneWay = true)
        {
            var city = new City();
            city.Home = city.Junction(-200, 0, Control.Priority);
            int a = city.Junction(0, 0, Control.Priority);
            int b = city.Junction(0, 400, Control.Priority);
            city.Work = city.Junction(0, 800, Control.Priority);
            city.Road(city.Home, a, 16, oneWay: true, roadClass: RoadClass.Collector);
            city.Road(a, b, 16, oneWay: oneWay, freeway: kind == RoadClass.Freeway, roadClass: kind);
            city.Road(b, city.Work, 16, oneWay: true, roadClass: RoadClass.Collector);
            return city.Bake();
        }

        private static void Drive(Traffic t, float station, float speed = 20, bool reverse = true, float height = 0)
        {
            var p = t.Network.Lanes[1].At(station, out var h) + Vector3.UnitY * height;
            if (reverse) h = -h;
            t.VisibilityCenter = t.SpawnExclusion = p;
            t.PhysicalFootprints.Clear();
            t.PhysicalFootprints.Add(new PhysicalFootprint(p, h, true, h * speed));
            t.Step(new[] { new Obstacle(1, station - 3, station + 3, reverse ? -speed : speed, null, true) });
        }

        [Test]
        public void ShortBlocksCanUseAConnectedUpstreamStreet()
        {
            var city = new City();
            city.Home = city.Junction(0, -350, Control.Priority);
            int a = city.Junction(0, 0, Control.Priority);
            int b = city.Junction(0, 85, Control.Priority);
            city.Work = city.Junction(0, 350, Control.Priority);
            city.Road(city.Home, a, 15, oneWay: true);
            city.Road(a, b, 15, oneWay: true);
            city.Road(b, city.Work, 15, oneWay: true);
            var t = new Traffic(city.Bake(), 197, 0) { InitialFill = false, OutsideCamera = p => p.Z < -100 };
            var d = new DirectorSuite(197).Director;
            d.Command("Intensity", value: 100);
            Drive(t, 30);
            t.Target = 1;
            d.Step(t, -1, 0, 20, 500);
            var car = t.Drivers.Single();
            Assert.That(car.Lane, Is.Zero);
            Assert.That(car.Route[0], Is.EqualTo(1));
            Assert.That(car.Route[1], Is.EqualTo(2));
        }

        [TestCase(RoadClass.Local, true)]
        [TestCase(RoadClass.Arterial, false)]
        [TestCase(RoadClass.Freeway, true)]
        [TestCase(RoadClass.Ramp, true)]
        public void AutomaticDispatchDoesNotNeedGpsOrNaturalTraffic(RoadClass road, bool oneWay)
        {
            var t = new Traffic(Street(road, oneWay), 197, 0) { InitialFill = false };
            var d = new DirectorSuite(197).Director;
            d.Command("Intensity", value: 100);
            Drive(t, 330);
            t.Target = 2;
            t.OutsideCamera = p => p.Z > 0;
            d.Step(t, -1, 0, 20, 500);
            var power = d.Powers.Single(p => p.Id == "wrong-way");
            Assert.That(power.Starts, Is.EqualTo(1), power.Status);
            Assert.That(t.Active, Is.EqualTo(2));
            Assert.That(t.Drivers.All(car => car.Lane == 1 && car.Along < 150 && car.Speed > 0), Is.True);
            Assert.That(power.Encounters, Is.Zero);
            for (int i = 1; i <= 310; i++)
            {
                Drive(t, 330 - i);
                d.Step(t, -1, 0, 20, 500);
                Assert.That(t.Active, Is.LessThanOrEqualTo(t.Target));
            }
            Assert.That(power.Encounters, Is.EqualTo(1));
            Assert.That(t.HeadOnReactions, Is.Positive);
            d.Command("Clear");
            Assert.That(t.Active, Is.EqualTo(2));
            Assert.That(d.Active.Count, Is.Zero);
        }

        [Test]
        public void HiddenFeederTurnsIntoVisibleStreetWithoutTeleporting()
        {
            var t = new Traffic(Street(), 17, 0) { InitialFill = false };
            var d = new DirectorSuite(17).Director;
            d.Command("Trigger", "wrong-way");
            Drive(t, 360);
            t.Target = 1;
            t.OutsideCamera = p => false;
            t.CarOccluded = (p, h) => p.X < -20;
            d.Step(t, -1, 0, 20, 500);
            var driver = t.Drivers.Single();
            Assert.That(driver.Lane, Is.Zero);
            Assert.That(driver.Route[0], Is.EqualTo(1));
            Assert.That(d.Trigger, Is.Null);
            bool crossed = false;
            for (int i = 1; i < 330; ++i)
            {
                t.Pose(driver, out var before, out _);
                Drive(t, 360 - i);
                d.Step(t, -1, 0, 20, 500);
                t.Pose(driver, out var after, out _);
                Assert.That(Vector3.Distance(before, after), Is.LessThan(1.6f));
                crossed |= driver.InJunction;
            }
            Assert.That(crossed, Is.True);
            Assert.That(driver.Lane, Is.EqualTo(1));
            Assert.That(d.Powers.Single(p => p.Id == "wrong-way").Encounters, Is.EqualTo(1));
        }

        [Test]
        public void RejectsVisibleSpawnNormalTravelAndOverpass()
        {
            var t = new Traffic(Street(), 197, 0) { InitialFill = false };
            var d = new DirectorSuite(197).Director;
            Drive(t, 320, reverse: false);
            Assert.That(t.WrongWayLane, Is.EqualTo(-1));
            Drive(t, 320, height: 8);
            Assert.That(t.WrongWayLane, Is.EqualTo(-1));
            Drive(t, 320, speed: 0);
            Assert.That(t.WrongWayLane, Is.EqualTo(-1));
            Drive(t, 320);
            t.Target = 2;
            d.Command("Trigger", "wrong-way");
            d.Step(t, -1, 0, 20, 500);
            Assert.That(t.Active, Is.Zero);
            Assert.That(d.LastReason, Does.Contain("hidden"));
        }

        [Test]
        public void ReusesAFeederWhenAllPopulationSlotsAreTaken()
        {
            var t = new Traffic(Street(), 197, 1) { InitialFill = false, OutsideCamera = _ => true };
            var feeder = t.Network.Lanes[0];
            var car = new Driver { Id = 12, Lane = 0, Along = feeder.Length - 40, Speed = 7,
                Desired = 1, Headway = 1.5f, Route = Array.Empty<int>(), Destination = feeder.To };
            t.Drivers.Add(car);
            Drive(t, 330);
            var d = new DirectorSuite(197).Director;
            d.Command("Trigger", "wrong-way");
            d.Step(t, -1, 0, 20, 500);
            Assert.That(t.Drivers.Single(), Is.SameAs(car));
            Assert.That(car.Next, Is.EqualTo(1));
            Assert.That(d.Export(), Does.Contain("rerouted=1 spawned=0"));
        }

        [Test]
        public void CenteredApproachHasRepeatableMixedTimingAndDirections()
        {
            var graph = Street(RoadClass.Local);
            (int tick, int direction) Run(int seed)
            {
                var t = new Traffic(graph, seed, 1) { InitialFill = false };
                var car = new Driver { Id = 7, Lane = 1, Along = 70, Speed = 14, Desired = 1,
                    Headway = 1.2f, Courtesy = .5f, Route = new[] { 2 }, Destination = graph.Work };
                t.Drivers.Add(car);
                for (int i = 0; i < 78; i++)
                {
                    Drive(t, 210 - i);
                    if (car.AvoidanceOffset != 0) return (i, Math.Sign(car.AvoidanceOffset));
                }
                return (-1, 0);
            }
            var runs = Enumerable.Range(190, 20).Select(Run).ToArray();
            Assert.That(runs, Is.EqualTo(Enumerable.Range(190, 20).Select(Run).ToArray()));
            Assert.That(runs.Any(r => r.direction == 0), "Some drivers should brake in lane");
            Assert.That(runs.Any(r => r.direction < 0) && runs.Any(r => r.direction > 0));
            Assert.That(runs.Select(r => r.tick).Distinct().Count(), Is.GreaterThan(5));
        }

        [Test]
        public void DriversBrakeAndSteerDifferentlyEvenWithoutADirector()
        {
            var graph = Street(RoadClass.Ramp);
            (float offset, float speed) React(string id, bool room)
            {
                var t = new Traffic(graph, 197, 1) { InitialFill = false, EvasionClear = (_, _, _) => room };
                var car = new Driver { Id = 1, Lane = 1, Along = 70, Speed = 14, Desired = 1, Headway = 1.2f,
                    Character = Roster.Ordinary.Single(p => p.Id == id), Route = new[] { 2 }, Destination = graph.Work };
                t.Drivers.Add(car);
                for (int i = 0; i < 38; i++)
                {
                    float previous = car.AvoidanceOffset;
                    Drive(t, 190 - i);
                    Assert.That(Math.Abs(car.AvoidanceOffset - previous), Is.LessThan(.09f));
                }
                var result = (car.AvoidanceOffset, car.Speed);
                t.PhysicalFootprints.Clear();
                for (int i = 0; i < 130; i++) t.Step(Array.Empty<Obstacle>());
                Assert.That(car.AvoidanceOffset, Is.Zero.Within(.001f));
                return result;
            }
            var cautious = React("barbara", true);
            var late = React("gary", true);
            Assert.That(cautious.offset, Is.GreaterThan(late.offset + .4f));
            Assert.That(cautious.speed, Is.LessThan(14));
            Assert.That(React("barbara", false).offset, Is.Zero);
        }
    }
}
