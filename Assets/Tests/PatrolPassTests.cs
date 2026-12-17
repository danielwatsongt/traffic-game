using System;
using System.Linq;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class PatrolPassTests
    {
        private static Traffic Freeway(bool hidden)
        {
            var city = new City();
            city.Home = city.Junction(0, 0, Control.Priority);
            int mid = city.Junction(0, 1400, Control.Priority);
            city.Work = city.Junction(0, 2200, Control.Priority);
            city.Road(city.Home, mid, 25, lanes: 2, freeway: true, oneWay: true, roadClass: RoadClass.Freeway);
            city.Road(mid, city.Work, 25, lanes: 2, freeway: true, oneWay: true, roadClass: RoadClass.Freeway);
            var t = new Traffic(city.Bake(), 197, 0) { InitialFill = false };
            t.ConfigureFleet(197);
            t.Fleet.PoliceChance = 0;
            t.OutsideCamera = p => hidden && p.Z < t.VisibilityCenter.Value.Z - 30;
            return t;
        }

        private static GodDirector Police(bool manual)
        {
            var d = new GodDirector(197, new CommuteSensor());
            d.Register(new TrafficBreakPower());
            d.Command("Intensity", value: manual ? 50 : 100);
            if (manual) d.Command("Trigger", "police");
            return d;
        }

        private static void Drive(Traffic t, GodDirector d, float station, float speed)
        {
            t.VisibilityCenter = t.Network.Lanes[0].At(station, out _);
            t.Target = t.Active;
            t.Step(new[] { new Obstacle(0, station - 2, station + 2, speed, station, true) });
            t.Target = 1;
            d.Step(t, 0, station, speed, 600);
        }

        [Test]
        public void PatrolPrefersFourFollowersAndSweepsRepeatedly()
        {
            var t = Freeway(false);
            var d = Police(true);
            Driver Add(int lane, float station, VehicleKind kind = default)
            {
                var car = new Driver { Id = 100 + t.Drivers.Count, Kind = kind, Lane = lane,
                    Along = station, Speed = 24, Desired = 1, Headway = 1.2f,
                    Route = new[] { 2 + lane }, Destination = t.Network.Work };
                t.Drivers.Add(car);
                return car;
            }
            Add(0, 180, VehicleKind.Police);
            for (int i = 0; i < 4; i++) Add(i % 2, 235 + 24 * i);
            var far = Add(0, 375, VehicleKind.Police);
            int crosses = 0;
            bool across = false;
            for (int i = 0; i < 350; i++)
            {
                Drive(t, d, Math.Min(140, 100 + i), 24);
                if (t.Breaks == 0) continue;
                t.Pose(far, out var p, out _);
                var center = t.Network.Lanes[0].At(far.Along, out _);
                bool other = Math.Abs(p.X - center.X) > 2;
                if (other && !across) crosses++;
                across = other;
            }
            Assert.That(crosses, Is.GreaterThanOrEqualTo(2), d.Export());
            Assert.That(t.PeakBreakQueue, Is.GreaterThanOrEqualTo(3));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EmptyFreewayRequiresARealPassBeforeTheSweep(bool manual)
        {
            var t = Freeway(true);
            var d = Police(manual);
            float at = 110, speed = 29, peak = 0, previous = 0;
            Driver patrol = null;
            bool ahead = false;
            for (int tick = 1; tick <= 950; tick++)
            {
                Drive(t, d, at, speed);
                if (t.Active > 0)
                {
                    var bike = t.Drivers.Single();
                    Assert.That(bike.Kind, Is.EqualTo(VehicleKind.Police));
                    if (patrol == null)
                    {
                        patrol = bike;
                        Assert.That(bike.Lane, Is.EqualTo(1));
                        Assert.That(at - bike.Along, Is.GreaterThan(55));
                    }
                    else
                    {
                        Assert.That(bike, Is.SameAs(patrol));
                        Assert.That(bike.Along - previous, Is.InRange(0, 2.09f));
                    }
                    previous = bike.Along;
                    peak = Math.Max(peak, bike.Speed);
                    if (!ahead && bike.Along - at >= 58) ahead = true;
                    if (t.Breaks == 0)
                    {
                        Assert.That(d.Starts, Is.Zero);
                        Assert.That(d.Reserved, Is.GreaterThan(0));
                    }
                    else
                    {
                        Assert.That(ahead, Is.True);
                        if (bike.Along - at < 10 + (speed * speed - bike.Speed * bike.Speed) / 8)
                            speed = Math.Max(0, speed - .25f);
                        if (d.Active.Count == 0) break;
                    }
                }
                at += speed * Traffic.Dt;
            }
            Assert.That(peak * 3.6f, Is.InRange(140f, 150.01f));
            Assert.That(d.Starts, Is.EqualTo(1));
            Assert.That(t.Breaks, Is.EqualTo(1));
            Assert.That(d.Reserved, Is.Zero);
            Assert.That(d.Active, Is.Empty);
            Assert.That(d.Powers.Single().EncounterSeconds, Is.GreaterThan(5));
            Assert.That(d.Events.Select(e => e.Kind), Is.SupersetOf(new[]
                { "Reserved", "Overtaking", "Approaching", "Ready", "Active", "Releasing", "Completed" }));
        }

        [Test]
        public void VisibleRearAndOccupiedPassingLaneBothPreventThePass()
        {
            foreach (bool occupied in new[] { false, true })
            {
                var t = Freeway(occupied);
                var d = Police(true);
                // No unseen forward stations on the only permitted road.
                t.Fleet.PoliceRoad = 0;
                if (occupied)
                    t.Drivers.Add(new Driver { Id = 11, Lane = 1, Along = 606, Speed = 18, Desired = 1,
                        Headway = 1.2f, Route = new[] { 3 }, Destination = t.Network.Lanes[3].To });
                for (int tick = 0; tick < 10; tick++) Drive(t, d, 650 + tick, 29);
                Assert.That(d.Reserved, Is.Zero);
                Assert.That(t.Drivers.Any(car => car.Kind == VehicleKind.Police), Is.False);
            }
        }

        [Test]
        public void ClearAtResponseSpeedRestoresNormalDrivingWithoutVelocitySnap()
        {
            var t = Freeway(true);
            var d = Police(false);
            for (int i = 0; i < 150; i++) Drive(t, d, 110 + 29 * Traffic.Dt * i, 29);
            var bike = t.Drivers.Single();
            Assert.That(bike.Speed, Is.GreaterThan(38));
            d.Command("Enable", value: 0);
            Assert.That(d.Reserved, Is.Zero);
            for (int i = 150; i < 260; i++)
            {
                float before = bike.Speed;
                Drive(t, d, 110 + 29 * Traffic.Dt * i, 29);
                Assert.That(before - bike.Speed, Is.LessThanOrEqualTo(9 * Traffic.Dt + .001f));
            }
            Assert.That(bike.Speed, Is.LessThan(30));
            Assert.That(t.Breaks, Is.Zero);
        }
    }
}
