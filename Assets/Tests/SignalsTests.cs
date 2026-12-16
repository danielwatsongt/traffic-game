using System;
using System.Linq;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class SignalPowerTests
    {
        private sealed class Approach : IDirectorSensor
        {
            private readonly int[] path;
            public Approach(int lane) => path = new[] { lane };
            public bool Observe(DirectorContext c)
            {
                c.Ahead = path;
                return c.Tick == 1;
            }
        }

        private static GodDirector Request(Traffic traffic, int lane)
        {
            var d = new GodDirector(41, new Approach(lane));
            d.Register(new SignalPower());
            d.Begin(traffic.Tick);
            d.Command("Solo", "signal");
            return d;
        }

        private static void Advance(Traffic traffic, GodDirector d, int lane)
        {
            traffic.Step(Array.Empty<Obstacle>());
            d.Step(traffic, lane, 0, 10, 900);
        }

        [TestCase(0, false)]
        [TestCase(1, false)]
        [TestCase(0, true)]
        public void WaitForBoundaryAndNeverCutACommittedCycleShort(int approach, bool cancelBefore)
        {
            var nodes = new[] { -Vector3.UnitX * 200, Vector3.Zero, -Vector3.UnitZ * 200, Vector3.UnitX * 200 };
            Lane Make(int id, int from, int to) => new Lane(id, from, to, id, -1, 0,
                new[] { nodes[from], nodes[to] }, 4, 10, false);
            var lanes = new[] { Make(0, 0, 1), Make(1, 2, 1), Make(2, 1, 3) };
            var graph = new RoadNetwork(nodes, lanes,
                new[] { Control.Priority, Control.Signal, Control.Priority, Control.Priority }, 0, 3);
            var traffic = new Traffic(graph, 41, 0);
            while (traffic.Tick < 820) traffic.Step(Array.Empty<Obstacle>());
            float baseline = traffic.Observe()[approach].SignalDelaySeconds;
            var d = Request(traffic, approach);
            Advance(traffic, d, approach);
            Assert.That(d.Reserved, Is.Positive);
            Assert.That(d.Starts, Is.Zero);
            if (cancelBefore) d.Command("Clear");
            Advance(traffic, d, approach);
            Assert.That(traffic.Observe()[approach].SignalDelaySeconds, Is.EqualTo(baseline));
            // Junction 1 uses phase (tick + 137) % 960.
            Advance(traffic, d, approach);
            Assert.That(d.Reserved, Is.Zero);
            Assert.That(d.Starts, Is.EqualTo(cancelBefore ? 0 : 1));
            if (!cancelBefore)
                Assert.That(traffic.Observe()[approach].SignalDelaySeconds, Is.GreaterThan(baseline));
            d.Command("ClearSolo", "signal");
            Assert.That(d.Active.Count, Is.EqualTo(cancelBefore ? 0 : 1));
            int boundary = 460 + (cancelBefore ? 0 : approach == 0 ? -56 : 56);
            for (int phase = 0; phase < 960; phase++)
            {
                int amber = (int)Math.Round(traffic.AmberSeconds(lanes[0]) / Traffic.Dt);
                Assert.That(traffic.Green(lanes[0]), Is.EqualTo(phase < boundary - amber));
                Assert.That(traffic.SignalFor(lanes[0]) == SignalAspect.Amber,
                    Is.EqualTo(phase >= boundary - amber && phase < boundary));
                Assert.That(traffic.Green(lanes[1]), Is.EqualTo(phase >= boundary + 31 && phase < 920 - amber));
                Assert.That(traffic.SignalFor(lanes[1]) == SignalAspect.Amber,
                    Is.EqualTo(phase >= 920 - amber && phase < 920));
                Advance(traffic, d, approach);
            }
            Assert.That(d.Active.Count, Is.Zero);
            Assert.That(traffic.Observe()[approach].SignalDelaySeconds, Is.EqualTo(baseline));
        }

        [Test]
        public void DiamondUnderLoadRetainsBothClearancesAndOrdinaryTimingReturns()
        {
            var graph = City.FreewayRevolution(City.DefaultWorldSeed).Bake();
            var traffic = new Traffic(graph, 197, 1000);
            var pair = graph.Trips.DiamondSignals.First(p => graph.Incoming[p.Key].Any(id =>
                graph.Lanes[id].Class == RoadClass.Ramp) && graph.Incoming[p.Key].Any(id =>
                graph.Lanes[id].Class != RoadClass.Ramp));
            var lanes = graph.Incoming[pair.Key].Select(i => graph.Lanes[i]).ToArray();
            var ramp = lanes.First(l => l.Class == RoadClass.Ramp);
            var surface = lanes.First(l => l.Class != RoadClass.Ramp);
            while (traffic.Tick < 600 || (traffic.Tick + pair.Value) % 960 != 958)
                traffic.Step(Array.Empty<Obstacle>());
            traffic.InitialFill = false;
            var d = Request(traffic, ramp.Id);
            int trips = traffic.CompletedJourneys;
            Advance(traffic, d, ramp.Id);
            Advance(traffic, d, ramp.Id);
            Assert.That(d.Starts, Is.EqualTo(1));
            for (int cycle = 0; cycle < 2; cycle++)
            {
                int major = 0, minor = 0;
                for (int phase = 0; phase < 960; phase++)
                {
                    bool a = traffic.SignalFor(surface) != SignalAspect.Red;
                    bool b = traffic.SignalFor(ramp) != SignalAspect.Red;
                    Assert.That(a && b, Is.False);
                    if (a) major++;
                    if (b) minor++;
                    Advance(traffic, d, ramp.Id);
                }
                Assert.That(major, Is.InRange(cycle == 0 ? 270 : 300, cycle == 0 ? 600 : 570));
                Assert.That(minor, Is.GreaterThanOrEqualTo(239));
                Assert.That(major + minor, Is.LessThanOrEqualTo(889));
                Assert.That(d.Active.Count, Is.Zero);
            }
            Assert.That(traffic.CompletedJourneys, Is.GreaterThan(trips));
        }
    }
}
