using System;
using Commute.Simulation;

public class DirectorProof
{
    [NUnit.Framework.Test]
    public void ArbitrationAndCleanupAreIndependentOfRegistrationOrder() =>
        NUnit.Framework.Assert.That(Run(false), NUnit.Framework.Is.EqualTo(Run(true)));

    [NUnit.Framework.Test]
    public void CommandExportRoundTripsAtRecordedTick()
    {
        var sensor = new Sensor();
        var d = new GodDirector(17, sensor);
        d.Register(new Synthetic("a", sensor));
        d.Register(new Synthetic("b", sensor));
        var t = new Traffic(City.FirstCommute().Bake(), 17, 0);
        d.Begin(0);
        string trace = Run(false);
        foreach (var command in d.ReadCommands(trace))
        {
            while (d.Tick < command.Tick)
            {
                t.Step(Array.Empty<Obstacle>());
                if (d.Tick >= 12) d.Context.Eta = 300;
                foreach (Synthetic p in d.Powers) p.Fail = p.Id == "a" && d.Tick >= 15 && d.Tick < 20;
                d.Step(t, 0, 0, 0, 100);
            }
            d.Replay(command);
        }
        NUnit.Framework.Assert.That(d.Export(), NUnit.Framework.Is.EqualTo(trace));
    }

    [NUnit.Framework.Test]
    public void DiagnosticsRecordDisabledTravelAndLeaveReplayCommandsIntact()
    {
        var sensor = new Sensor();
        var d = new GodDirector(17, sensor) { Diagnostics = new DirectorDiagnostics() };
        d.Register(new Synthetic("a", sensor));
        var t = new Traffic(City.FirstCommute().Bake(), 17, 0);
        d.Begin(0);
        d.Command("Enable", value: 0);
        for (int i = 0; i < 20; i++)
        {
            t.Step(Array.Empty<Obstacle>());
            d.Step(t, -1, 0, 0, 420);
        }
        d.Diagnostics.RecordNavigation(20, new Navigation(t.Network), true);
        var disabled = d.Export();
        NUnit.Framework.Assert.That(disabled, NUnit.Framework.Does.Contain("ticks=20 arrivedTick=-1 stopped=20 unmatched=20")
            .And.Contain("GPS_SUMMARY notices=1 dropped=0").And.Contain("GPS tick=20 ")
            .And.Contain("POSE 20 ").And.Not.Contain("DECISIONS a"));
        d.Command("Enable", value: 1);
        d.Command("Trigger", "a");
        for (int i = 0; i < 5; i++)
        {
            t.Step(Array.Empty<Obstacle>());
            d.Step(t, 0, 1, 7, 419);
        }
        var trace = d.Export();
        NUnit.Framework.Assert.That(trace, NUnit.Framework.Does.Contain("DECISIONS a group=crossing checks=2 manual=1 evaluated=1 proposed=1 ranked=1 reserved=1 started=1")
            .And.Contain("REJECT a 1 Cooldown"));
        NUnit.Framework.Assert.That(System.Linq.Enumerable.Count(d.ReadCommands(trace)), NUnit.Framework.Is.EqualTo(3));
    }

    private sealed class Sensor : IDirectorSensor
    {
        public int Crossing;
        public bool Observe(DirectorContext c) { Crossing = c.Tick / 5; return c.Tick % 5 == 0; }
    }

    private sealed class Synthetic : DirectorPower
    {
        public bool Applied, Fail;
        public Synthetic(string id, Sensor s) : base(id, id, "crossing", 5, 5, 1, s) {}
        public override Intervention Propose(DirectorContext c, out string blocker)
        {
            blocker = null;
            return new Intervention("crossing " + ((Sensor)Sensor).Crossing, "test", 2,
                _ => { if (Fail) return EffectState.Failed; Applied = true; return EffectState.Active; },
                () => Applied = false);
        }
    }

    public static string Run(bool reverse)
    {
        var t = new Traffic(City.FirstCommute().Bake(), 17, 0);
        var s = new Sensor();
        var d = new GodDirector(17, s);
        var a = new Synthetic("a", s);
        var b = new Synthetic("b", s);
        d.Register(reverse ? a : b); d.Register(reverse ? b : a);
        d.Begin(0);
        void Step(int n)
        {
            while(n-- > 0) { t.Step(Array.Empty<Obstacle>()); d.Step(t, 0, 0, 0, 100); }
        }
        void Check(bool ok) { if (!ok) throw new Exception(d.Export()); }
        d.Command("Intensity", "", 0); d.Command("Trigger","a"); Step(5);
        Check(d.Starts == 0);
        d.Command("Intensity", "", 100); d.Command("All","",100);
        Step(5); Check(d.Starts == 1 && a.Applied != b.Applied);
        Step(2); Check(d.Active.Count == 0 && !a.Applied && !b.Applied);
        d.Command("ClearSolo","a"); d.Command("Cooldown","",1);
        d.Context.Eta = 300;
        Step(3); Check(d.Starts == 1);
        d.Command("Relief","",1); a.Fail = true;
        float before = d.Balance; Step(5); Check(d.Balance >= before && d.Reserved == 0 && d.Active.Count == 0);
        a.Fail = false; Step(5); Check(a.Applied);
        d.Command("ClearSolo","b"); Check(!a.Applied && d.Effective(a)==0 && d.Effective(b)==100);
        d.Command("All","",0); d.Command("Trigger","b"); Step(1); Check(b.Applied);
        d.Command("Enable","",0); Check(!b.Applied);
        return d.Export();
    }
}
