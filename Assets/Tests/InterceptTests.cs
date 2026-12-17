using System;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class InterceptTests
    {
        private static Traffic Road()
        {
            var city = new City();
            city.Home = city.Junction(0, 0, Control.Priority);
            city.Work = city.Junction(0, 800, Control.Priority);
            city.Road(city.Home, city.Work, 18, oneWay: true, roadClass: RoadClass.Arterial);
            return new Traffic(city.Bake(), 197, 0);
        }

        private static void Drive(Traffic traffic, GodDirector director, int lane, int ticks, float speed, float height = 0)
        {
            for (int i = 0; i < ticks; i++)
            {
                float station = 30 + traffic.Tick * Traffic.Dt * speed;
                var point = traffic.Network.Lanes[0].At(station, out var heading);
                traffic.PhysicalFootprints.Clear();
                traffic.PhysicalFootprints.Add(new PhysicalFootprint(point + Vector3.UnitY * height,
                    heading, true, speed * heading));
                traffic.Step(Array.Empty<Obstacle>());
                director.Step(traffic, lane, lane < 0 ? 0 : station, speed, 900);
            }
        }

        [Test]
        public void SameApproachSurvivesAProjectionGapWithoutCommittingToAnImaginedLane()
        {
            var t = Road();
            var d = new GodDirector(197, new CommuteSensor());
            Drive(t, d, 0, 10, 25);
            Drive(t, d, -1, 52, 25);
            Assert.That(d.Context.Corridor.TrackingGap, Is.True);
            Assert.That(d.Context.Corridor.Confirmed, Is.False);
            Assert.That(d.Context.Corridor.TryArrival(0, 500, out _), Is.False);
            Assert.That(d.Context.Ahead, Is.Empty);
            Drive(t, d, 0, 1, 25);
            Assert.That(d.Context.Corridor.Confirmed, Is.True);
            Assert.That(d.Context.Corridor.TrackingGap, Is.False);
            Assert.That(d.Context.Choice, Is.False);
            Drive(t, d, -1, 1, 25, 8);
            Assert.That(d.Context.Corridor.TrackingGap, Is.False, "Different deck");
            Assert.That(d.Context.Corridor.Contains(0), Is.False);
        }

        [Test]
        public void FastSurfaceApproachReducesForecastAndTrackingExpires()
        {
            float Arrival(float speed)
            {
                var t = Road();
                var d = new GodDirector(197, new CommuteSensor());
                Drive(t, d, 0, 10, speed);
                Assert.That(d.Context.Corridor.TryArrival(0, d.Context.Along + 500, out var band), Is.True);
                Assert.That(band.Likely, Is.InRange(band.Fast, band.Late));
                Drive(t, d, -1, 105, speed);
                Assert.That(d.Context.Corridor.TrackingGap, Is.False);
                return band.Likely;
            }

            Assert.That(Arrival(29), Is.LessThan(Arrival(18) - 6));
        }
    }
}
