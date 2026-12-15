using System;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class CommuteSensorTests
    {
        private static RoadNetwork ParallelRoad()
        {
            var nodes = new[] { Vector3.Zero, new Vector3(200, 0, 0), new Vector3(400, 0, 0) };
            Lane Make(int id, int road, int adjacent, int side)
            {
                var offset = new Vector3(0, 0, side * 4);
                return new Lane(id, road, road + 1, road, adjacent, side,
                    new[] { nodes[road] + offset + Vector3.UnitX * 5,
                        nodes[road + 1] + offset - Vector3.UnitX * 5 }, 4, 10, false);
            }
            return new RoadNetwork(nodes, new[] { Make(0, 0, 1, 0), Make(1, 0, 0, 1), Make(2, 1, -1, 0) },
                new[] { Control.Priority, Control.Priority, Control.Priority }, 0, 2);
        }

        [Test]
        public void DebouncesLaneMatchesAndDoesNotMistakeRoadChangesOrRecoveryForChoices()
        {
            var t = new Traffic(ParallelRoad(), 197, 0);
            var d = new GodDirector(197, new CommuteSensor());
            d.Begin(0);
            void Drive(int lane, int ticks)
            {
                while (ticks-- > 0)
                {
                    t.Step(Array.Empty<Obstacle>());
                    d.Step(t, lane, 5, 10, 420);
                }
            }
            Drive(0, 5);
            Drive(1, 2);
            Drive(0, 3);
            Assert.That(d.Opportunities, Is.EqualTo(1));
            Assert.That(d.Context.Choice, Is.False);
            Drive(1, 5);
            Assert.That(d.Context.Choice, Is.True);
            Assert.That(d.Context.PreviousLane, Is.EqualTo(0));
            Assert.That(d.Opportunities, Is.EqualTo(2));
            Drive(1, 120);
            Assert.That(d.Context.Choice, Is.False);
            Assert.That(d.Opportunities, Is.EqualTo(3));
            Drive(2, 6);
            Assert.That(d.Context.Choice, Is.False);
            Drive(-1, 2);
            Assert.That(d.Context.Ahead, Is.Empty);
            Assert.That(float.IsNaN(d.Context.Eta), Is.True);
            Drive(0, 5);
            Assert.That(d.Context.Choice, Is.False);
        }

        private sealed class Inflated : ITrafficReportingProvider
        {
            public string Name => "Inflated";
            public TrafficSample Report(TrafficSample observation) =>
                observation.WithCosts((id, lane) => lane.CostSeconds + 100);
        }

        [Test]
        public void ReportsCannotChangeTruthfulTargetOrRelief()
        {
            var graph = ParallelRoad();
            var t = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            var fake = new Navigation(graph, new Inflated());
            var first = new GodDirector(197, new CommuteSensor());
            var second = new GodDirector(197, new CommuteSensor());
            for (int i = 0; i < 85; ++i)
            {
                t.Step(Array.Empty<Obstacle>());
                gps.Update(t, 0, 185, 0);
                fake.Update(t, 0, 185, 0);
                first.Step(t, 0, 5, 10, 420, gps);
                second.Step(t, 0, 5, 10, 420, fake);
                Assert.That(first.Opportunities, Is.EqualTo(second.Opportunities));
            }
            Assert.That(fake.Eta, Is.GreaterThan(gps.Eta));
            Assert.That(second.Context.Eta, Is.EqualTo(gps.ActualEta).Within(.001f));
            Assert.That(second.Context.Slack, Is.EqualTo(first.Context.Slack));
            Assert.That(second.Context.Ahead, Is.EqualTo(new[] { 0, 2 }));
            Assert.That(second.Context.Ahead, Is.EqualTo(first.Context.Ahead));
        }
    }
}
