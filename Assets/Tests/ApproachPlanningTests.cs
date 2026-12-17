using System;
using System.Linq;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class ApproachPlanningTests
    {
        private static readonly Obstacle[] Clear = Array.Empty<Obstacle>();

        private static RoadNetwork Fixture(bool parallel = false)
        {
            var nodes = new[] { Vector3.Zero, Vector3.UnitX * 200, Vector3.UnitX * 400 };
            var lane = new Lane(0, 0, 1, 0, parallel ? 2 : -1, 0, new[] { nodes[0], nodes[1] }, 4, 10, false);
            var exit = new Lane(1, 1, 2, 1, -1, 0, new[] { nodes[1] + 10 * Vector3.UnitX, nodes[2] }, 4, 10, false);
            var other = new Lane(2, 0, 1, 0, 0, 1,
                new[] { nodes[0] + Vector3.UnitZ * 4, nodes[1] + Vector3.UnitZ * 4 }, 4, 10, false);
            return new RoadNetwork(nodes, parallel ? new[] { lane, exit, other } : new[] { lane, exit },
                new[] { Control.Priority, Control.Signal, Control.Priority }, 0, 2);
        }

        private static Traffic SignalFixture(int start, bool parallel = false)
        {
            var t = new Traffic(Fixture(parallel), 197, 0);
            while (t.Tick < start) t.Step(Clear);
            return t;
        }

        [Test]
        public void SignalDeadlineCatchesAQuietApproachAndRecognizesAnAdjacentStop()
        {
            var t = SignalFixture(700, true);
            var d = new GodDirector(197, new CommuteSensor());
            var power = new SignalPower();
            d.Register(power);
            d.Begin(t.Tick);
            d.Command("Intensity", value: 100);
            // The first road-entry edge has passed. The phase clock has to
            // supply the next assessment before phase zero at traffic tick 823.
            d.Command("All", value: 0);
            RunningPower active = null;
            for (int i = 0; i < 540; i++)
            {
                t.Step(Clear);
                if (i == 10) d.Command("Solo", "signal");
                d.Step(t, i >= 180 ? 2 : 0, i >= 180 ? 189 : 0, i >= 180 ? 0 : 10, 900);
                if (i == 122) active = d.Active.Single();
            }
            Assert.That(active.Pending, Is.False);
            Assert.That(d.Active, Is.Empty, "The lost green has ended before the next complete cycle");
            Assert.That(active.EffectiveTicks, Is.EqualTo(130));
            Assert.That(active.Effect.DeadlineTick, Is.EqualTo(122));
            Assert.That(active.Effect.TargetLane, Is.Zero);
            Assert.That(active.LostGreen, Is.True);
            Assert.That(power.Starts, Is.EqualTo(1));
        }

        [Test]
        public void AGapCanPreservePreparationButCannotAuthorizeALatch()
        {
            var t = SignalFixture(700, true);
            var d = new GodDirector(197, new CommuteSensor());
            var power = new SignalPower();
            d.Register(power);
            d.Begin(t.Tick);
            d.Command("Intensity", value: 100);
            d.Command("Solo", "signal");
            for (int i = 1; i <= 123; i++)
            {
                t.Step(Clear);
                d.Step(t, i < 72 ? 0 : -1, 0, 10, 900);
                if (i == 121) Assert.That(d.Reserved, Is.Positive);
            }
            Assert.That(d.Reserved, Is.Zero);
            Assert.That(power.Starts, Is.Zero);
            Assert.That(d.Export(), Does.Contain("unconfirmed approach at latch"));
        }

        [Test]
        public void AFreeParallelLaneOrOpposingGapChangesFormationRank()
        {
            var city = new City();
            city.Home = city.Junction(0, 0, Control.Priority);
            int middle = city.Junction(400, 0, Control.Signal);
            city.Work = city.Junction(800, 0, Control.Priority);
            city.Road(city.Home, middle, 16, lanes: 3, roadClass: RoadClass.Arterial);
            city.Road(middle, city.Work, 16, lanes: 3, roadClass: RoadClass.Arterial);
            var graph = city.Bake();
            var t = new Traffic(graph, 197, 0);
            void Place(int id, float at)
            {
                t.Drivers.Add(new Driver
                {
                    Id = t.Drivers.Count + 1, Lane = id, Along = at,
                    Desired = 1, Headway = 1.4f, Destination = city.Work, Route = Array.Empty<int>()
                });
            }
            float end = graph.Lanes[0].Length;
            Place(1, end - 70);
            Place(1, end - 78);
            t.Step(Clear);
            var open = t.SurveyApproach(0, end);
            Assert.That(open.ClearLanes, Is.EqualTo(2));
            Assert.That(open.FastestQueue, Is.Zero);
            Assert.That(open.OpposingOpen, Is.True);
            Place(2, end - 72);
            Place(0, end - 80);
            Place(0, end - 88);
            t.Step(Clear);
            var loaded = t.SurveyApproach(1, end);
            Assert.That(loaded.Pressure, Is.GreaterThan(open.Pressure));
            Assert.That(loaded.OpposingOpen, Is.False, "The inside queue limits lateral access");
            Assert.That(loaded.HasFormation, Is.True);
            Assert.That(loaded.FastestQueue, Is.EqualTo(1));
            Assert.That(t.SurveyApproach(1, end - 200).ClearLanes, Is.EqualTo(3));
        }

        [TestCase(1.1f, false)]
        [TestCase(1.5f, true)]
        public void QueueReactionShiftsTheLastCarAcrossOnlyAMarginalGreen(float headway, bool missesCycle)
        {
            var control = Discharge(headway, false);
            var directed = Discharge(headway, true);
            Assert.That(directed.first - control.first, Is.EqualTo(20));
            if (missesCycle) Assert.That(directed.last - control.last, Is.GreaterThan(20 * 20));
            else Assert.That(directed.last - control.last, Is.InRange(19, 22));
        }

        private static (int first, int last) Discharge(float headway, bool directed)
        {
            var t = SignalFixture(795);
            for (int i = 0; i < 10; i++)
                t.Drivers.Add(new Driver
                {
                    Id = i + 1, Along = 197 - i * 7, StoppedTicks = 20, Desired = 1,
                    Headway = headway, Destination = 2, Lane = 0, Next = 1, Route = new[] { 1 }
                });
            var cars = t.Drivers.ToArray();
            var d = new DirectorSuite(197).Director;
            d.Begin(t.Tick);
            d.Command("Intensity", value: 100);
            d.Command("All", value: 0);
            int first = 0;
            for (int i = 0; i < 1080; ++i)
            {
                t.Step(Clear);
                if (directed && i == 21) d.Command("Solo", "hesitate");
                d.Step(t, 0, 70, 0, 900);
                if (first == 0 && cars[0].InJunction) first = t.Tick;
                if (cars[9].InJunction)
                {
                    Assert.That(d.Starts, Is.EqualTo(directed ? 1 : 0));
                    if (directed) Assert.That(d.Export(), Does.Contain("Late launch"));
                    return (first, t.Tick);
                }
            }
            throw new AssertionException("Queue did not clear on either cycle");
        }
    }
}
