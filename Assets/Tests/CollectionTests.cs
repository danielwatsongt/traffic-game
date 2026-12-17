using System;
using System.Linq;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public class CollectionTests
    {
        [Test]
        public void NaturalRoundsFinishAndInterruptedTruckStaysPhysical()
        {
            var graph = City.FreewayRevolution(City.DefaultWorldSeed).Bake();
            Traffic Make(int seed)
            {
                var t = new Traffic(graph, seed, 5);
                t.ConfigureFleet(seed);
                t.Fleet.StopTicks = 45;
                t.Step(Array.Empty<Obstacle>());
                return t;
            }
            Assert.That(Make(198).TrucksDispatched, Is.Zero);
            var a = Make(197);
            var b = Make(197);
            Assert.That(a.TrucksDispatched, Is.EqualTo(5));
            Assert.That(a.Drivers.Select(c => c.Lane), Is.EqualTo(b.Drivers.Select(c => c.Lane)));
            var hit = b.Drivers[0];
            b.Displace(hit);
            b.Step(Array.Empty<Obstacle>());
            Assert.That(hit.Displaced && b.Drivers.Contains(hit), Is.True);
            Assert.That(b.MissedCollections, Is.EqualTo(1));
            int stopped = 0;
            var nearHome = a.Drivers[0];
            for (int tick = 0; tick < 12000 && a.RoutesServiced < a.TrucksDispatched; tick++)
            {
                a.Step(Array.Empty<Obstacle>());
                if (nearHome.Maneuver == "Collecting") stopped++;
                Assert.That(a.Active, Is.LessThanOrEqualTo(a.Target));
            }
            Assert.That(stopped, Is.GreaterThan(45));
            Assert.That(a.StopsServiced, Is.GreaterThan(9));
            Assert.That(a.RoutesServiced, Is.EqualTo(a.TrucksDispatched));
        }
    }
}
