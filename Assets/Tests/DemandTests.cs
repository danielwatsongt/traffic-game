using System;
using System.Linq;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class DemandPowerTests
    {
        private sealed class Corridor : IDirectorSensor
        {
            public int[] Route = Array.Empty<int>();
            public bool Observe(DirectorContext context)
            {
                context.Ahead = Route;
                return true;
            }
        }

        [Test]
        public void NaturalSlotsOnlyAndClearReleasesBias()
        {
            var traffic = new Traffic(City.FirstCommute().Bake(), 197, 100);
            for (int i = 0; i < 80; i++) traffic.Step(Array.Empty<Obstacle>());
            traffic.InitialFill = false;
            var sensor = new Corridor { Route = traffic.Drivers.First(d => d.Route.Length > 2).Route };
            var director = new GodDirector(197, sensor);
            director.Register(new DemandPower());
            director.Begin(traffic.Tick);
            director.Command("ClearSolo", "demand");
            void Tick()
            {
                traffic.Step(Array.Empty<Obstacle>());
                director.Step(traffic, sensor.Route[0], 0, 8, 420);
                Assert.That(traffic.Active, Is.LessThanOrEqualTo(traffic.Target));
            }
            // Increasing the requested population provides normal admission slots.
            // The intervention still needs an off-screen route and a free origin.
            for (int i = 0; i < 200 && traffic.DirectedTrips == 0; ++i)
            {
                if (i % 8 == 1) traffic.Target += 4;
                Tick();
            }
            Assert.That(director.Starts, Is.EqualTo(1), director.Export());
            Assert.That(traffic.DirectedTrips, Is.EqualTo(1));
            var admitted = traffic.Drivers.Select(d => d.Id).ToArray();
            director.Command("Enable", value: 0);
            Assert.That(traffic.Drivers.Select(d => d.Id), Is.EqualTo(admitted));
            traffic.Target += 50;
            for (int i = 0; i < 80; i++) Tick();
            Assert.That(traffic.DirectedTrips, Is.EqualTo(1));
            Assert.That(director.Active, Is.Empty);
            Assert.That(director.Reserved, Is.Zero);
        }

        [Test]
        public void ZeroDemandAndBlockedJunctionsRejectEvenManualTriggers()
        {
            var graph = City.FirstCommute().Bake();
            var traffic = new Traffic(graph, 197, 0) { InitialFill = false };
            var sensor = new Corridor { Route = graph.Route(graph.Home, graph.Work, traffic.Cost) };
            var director = new GodDirector(197, sensor);
            director.Register(new DemandPower());
            director.Begin(0);
            director.Command("Trigger", "demand");
            for (int i = 0; i < 65; i++)
            {
                if (i == 2)
                {
                    traffic.Target = 100;
                    for (int node = 0; node < graph.Nodes.Length; node++)
                        traffic.BlockedJunctions.Add(node);
                }
                traffic.Step(Array.Empty<Obstacle>());
                director.Step(traffic, sensor.Route[0], 0, 0, 420);
                Assert.That(director.Active, Is.Empty);
            }
            Assert.That(traffic.DirectedTrips, Is.Zero);
            Assert.That(director.Starts, Is.Zero);
        }
    }
}
