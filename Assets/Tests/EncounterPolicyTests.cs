using System;
using System.Linq;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class EncounterPolicyTests
    {
        private sealed class Approach : IDirectorSensor
        {
            public bool Observe(DirectorContext c)
            {
                c.Ahead = new[] { 0 };
                return c.Tick == 1 || c.Tick == 2;
            }
        }

        private sealed class Companion : DirectorPower
        {
            internal Companion() : base("demand", "Traffic", "demand", 5, 400, 1) { }
            public override Intervention Propose(DirectorContext c, out string blocker)
            {
                blocker = null;
                return new Intervention("traffic", "test", 70, _ => EffectState.Active, () => { })
                {
                    TargetLane = 0, TargetAlong = 195, ObjectiveNode = 1
                };
            }
        }

        private static Traffic CityTraffic()
        {
            var nodes = new[] { -Vector3.UnitX * 200, Vector3.Zero, -Vector3.UnitZ * 200, Vector3.UnitX * 200 };
            Lane Make(int id, int from, int to) => new(id, from, to, id, -1, 0,
                new[] { nodes[from], nodes[to] }, 4, 10, false);
            var graph = new RoadNetwork(nodes, new[] { Make(0, 0, 1), Make(1, 2, 1), Make(2, 1, 3) },
                new[] { Control.Priority, Control.Signal, Control.Priority, Control.Priority }, 0, 3);
            return new Traffic(graph, 41, 0);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void DeadlineRetryAndMissCooldownAreIndependent(bool retry, bool shorten)
        {
            var t = CityTraffic();
            while (t.Tick < 820) t.Step(Array.Empty<Obstacle>());
            var d = new GodDirector(41, new Approach())
                { DeadlineRetry = retry, ShortMissCooldown = shorten, Diagnostics = new DirectorDiagnostics() };
            var signal = new SignalPower();
            d.Register(new Companion());
            d.Register(signal);
            d.Begin(t.Tick);
            d.Command("Intensity", value: 100);
            d.Command("All", value: 100);
            d.Command("Trigger", "demand");
            for (int tick = 1; tick <= 963; ++tick)
            {
                t.Step(Array.Empty<Obstacle>());
                d.Step(t, 0, 0, 15, 900);
                if (tick == 1) Assert.That(d.Starts, Is.EqualTo(1));
                if (tick == 2 && retry)
                {
                    Assert.That(d.Active.Count, Is.EqualTo(2));
                    Assert.That(d.Active[0].ObjectiveId, Is.EqualTo(d.Active[1].ObjectiveId));
                    Assert.That(d.Reserved, Is.GreaterThan(0));
                }
            }
            Assert.That(d.Starts, Is.EqualTo(retry ? 2 : 1));
            Assert.That(d.Reserved, Is.Zero);
            Assert.That(signal.ReadyAt, Is.EqualTo(retry ? 963 + (shorten ? 80 : 340) : 0));
            Assert.That(d.Unlimited || d.IgnoreCooldown || d.IgnoreRelief, Is.False);
            Assert.That(d.Capacity, Is.EqualTo(130));
            Assert.That(d.Export().Contains("Coordinated"), Is.EqualTo(retry));
        }

        [Test]
        public void ImpactAndRecoveryStayObservationsAndDoNotChangeReplay()
        {
            var t = CityTraffic();
            var d = new GodDirector(41, new Approach()) { Diagnostics = new DirectorDiagnostics() };
            d.Register(new Companion());
            d.Command("All", value: 100);
            d.Begin(t.Tick);
            for (int tick = 1; tick <= 90; ++tick)
            {
                t.Step(Array.Empty<Obstacle>());
                d.Step(t, 0, 165, tick >= 5 && tick < 15 ? 0 : 15, 900);
                if (tick == 5) d.Diagnostics.RecordImpact(d.Tick, 10, true);
                if (tick == 10) d.Diagnostics.RecordRecovery(d.Tick, 5);
            }
            string export = d.Export();
            Assert.That(export, Does.Contain("START tick=1").And.Contain("CONTACT tick=5 npc=True")
                .And.Contain("RECOVERY tick=10 manual=True").And.Contain("CONTACT_END tick=34 since=5 resumed=True")
                .And.Contain("reserved=1 started=1 near=1 exposed=1").And.Contain("slowTicks=10 stoppedTicks=10")
                .And.Contain("impacts=1 recoveries=1 penalty=5.00").And.Contain("ROAD tick=5")
                .And.Contain("firstImpact=5 preContactTicks=4 preContactMin=15.00 preContactStopped=0"));
            Assert.That(d.ReadCommands(export).Count(), Is.EqualTo(1));
            Assert.That(d.Starts, Is.EqualTo(1));
        }
    }
}
