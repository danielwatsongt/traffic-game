using System;
using System.Linq;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class CorridorFlowTests
    {
        [Test]
        public void CloverleafThroughTrafficStaysOnEachMainlineWithoutBlockingTransfers()
        {
            var graph = City.FreewayRevolution(197).Bake();
            var sim = new Traffic(graph, 197, 0);
            var distributors = graph.Lanes.Where(l => l.Distributor).GroupBy(l => l.Name).ToArray();
            Assert.That(distributors.Length, Is.EqualTo(4));
            foreach (var road in distributors)
            {
                int start = road.First(l => graph.Incoming[l.From].Any(id => graph.Lanes[id].Freeway)).From;
                int end = road.First(l => graph.Outgoing[l.To].Any(id => graph.Lanes[id].Freeway)).To;
                var route = graph.Route(start, end, sim.Cost, includePlayerReturns: false);
                Assert.That(route.Length, Is.Positive, road.Key);
                Assert.That(route.All(id => graph.Lanes[id].Freeway), Is.True, road.Key);

                var exits = road.SelectMany(l => graph.LegalMovements[l.Id])
                    .Select(id => graph.Lanes[id]).Where(l => !l.Distributor && !l.Freeway).Distinct().ToArray();
                Assert.That(exits.Length, Is.EqualTo(2), road.Key);
                foreach (var ramp in exits)
                {
                    var turn = graph.Route(start, ramp.To, sim.Cost, includePlayerReturns: false);
                    Assert.That(turn.Any(id => graph.Lanes[id].Name == road.Key), Is.True, road.Key);
                    Assert.That(turn.Last(), Is.EqualTo(ramp.Id), road.Key);
                }
            }
        }

        [Test]
        public void RavineBendMaintainsParallelLanesAndFourSeparatedGreens()
        {
            var graph = City.FreewayRevolution(197).Bake();
            int node = graph.Trips.RavineEast;
            var entries = graph.Incoming[node].Select(id => graph.Lanes[id]).ToArray();
            var arterial = entries.Where(l => l.Class == RoadClass.Arterial).ToArray();
            Assert.That(arterial.Length, Is.EqualTo(6));
            foreach (var lane in arterial)
            {
                var onward = graph.LegalMovements[lane.Id].Select(id => graph.Lanes[id])
                    .Single(l => l.Class == RoadClass.Arterial && l.To != lane.From);
                Assert.That(onward.Side, Is.EqualTo(lane.Side));
                Assert.That(graph.SignalLeftTurn(lane, onward), Is.False);
            }

            var sim = new Traffic(graph, 197, 0);
            sim.RequestSignalDelay(node);
            var greens = new System.Collections.Generic.HashSet<int>();
            int previous = -1, clearance = 0, transitions = 0;
            for (int tick = 0; tick < 3200; tick++)
            {
                sim.Step(Array.Empty<Obstacle>());
                int active = -1;
                foreach (var lane in entries)
                {
                    if (sim.SignalFor(lane) == SignalAspect.Red) continue;
                    if (active != -1 && active != lane.From) Assert.Fail("Overlapping approach greens");
                    active = lane.From;
                }
                if (active < 0) { clearance++; continue; }
                greens.Add(active);
                if (previous >= 0 && previous != active)
                {
                    Assert.That(clearance, Is.EqualTo(32));
                    transitions++;
                }
                previous = active;
                clearance = 0;
            }
            CollectionAssert.AreEquivalent(graph.Trips.RavineApproaches, greens);
            Assert.That(transitions, Is.GreaterThanOrEqualTo(7));
        }
    }
}
