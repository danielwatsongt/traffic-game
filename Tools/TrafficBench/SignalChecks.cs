using System.Numerics;
using Commute.Simulation;

internal static class SignalChecks
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Signal check: " + detail);
    }

    private static readonly Obstacle[] Empty = Array.Empty<Obstacle>();

    private static RoadNetwork Fixture()
    {
        var nodes = new[] { -Vector3.UnitX * 200, Vector3.Zero, -Vector3.UnitZ * 200, Vector3.UnitX * 200 };
        Lane Lane(int id, int from, int to, int road) => new(id, from, to, road, -1, id == 3 ? 1 : 0,
            new[] { nodes[from], nodes[to] }, 4, 10, false);
        return new RoadNetwork(nodes, new[] { Lane(0, 0, 1, 0), Lane(1, 2, 1, 1),
            Lane(2, 1, 3, 2), Lane(3, 0, 1, 0) },
            new[] { Control.Priority, Control.Signal, Control.Priority, Control.Priority }, 0, 3);
    }

    public static int Run()
    {
        var graph = Fixture();
        var lane = graph.Lanes[0];
        var normal = new Traffic(graph, 197, 0);
        var longer = new Traffic(graph, 197, 0, 1);
        Check(longer.AmberSeconds(lane) > normal.AmberSeconds(lane) &&
            longer.Observe()[0].SignalDelaySeconds > normal.Observe()[0].SignalDelaySeconds,
            "warning duration and GPS observation");
        for (int i = 0; i < 960; i++)
        {
            normal.Step(Empty);
            int phase = (normal.Tick + 137) % 960;
            var a = normal.SignalFor(lane);
            var b = normal.SignalFor(graph.Lanes[1]);
            Check(a == (phase < 410 ? SignalAspect.Green : phase < 460 ? SignalAspect.Amber : SignalAspect.Red),
                "major aspect");
            Check(b == (phase < 491 || phase >= 920 ? SignalAspect.Red :
                phase < 870 ? SignalAspect.Green : SignalAspect.Amber), "minor aspect");
        }

        void Dilemma(float room, bool gary, bool commit)
        {
            var t = new Traffic(graph, 197, 0);
            while (t.Tick < 272) t.Step(Empty);
            Driver Car(int id, float gap) => new()
            {
                Id = id, Lane = 0, Next = 2, Route = new[] { 0, 2 }, RouteIndex = 1, Destination = 3,
                Along = lane.Length - 2.25f - gap, Speed = 10, Headway = .9f, Desired = 1, Courtesy = .5f
            };
            var lead = Car(1, room);
            if (gary) lead.Character = Roster.Ordinary.Single(p => p.Id == "gary");
            var follower = Car(2, room + 35);
            t.Drivers.Add(lead);
            t.Drivers.Add(follower);
            for (int i = 0; i < 260; i++)
            {
                float before = lead.Speed;
                t.Step(Empty);
                Check(before - lead.Speed <= 8 * Traffic.Dt + .001f, "impossible braking");
            }
            Check((lead.InJunction || lead.Lane != 0) == commit,
                $"dilemma zone room={room} gary={gary} at={lead.Along}");
            Check(follower.Lane == 0 && follower.Speed < .1f && !follower.InJunction, "following car stops");
        }
        Dilemma(12, false, true);
        Dilemma(23, false, false);
        Dilemma(23, true, true);
        Dilemma(36, true, false);
        FreewayTransition();
        Check(RunReservation(graph, "") == RunReservation(graph, ""), "replay");
        foreach (var reason in new[] { "departed", "blocked", "competing", "lost road" })
            RunReservation(graph, reason);
        Console.WriteLine("PASS signal amber, GPS warning, dilemma zone, Gary, parallel approach, cancellation, delayed latch, exposure, replay");
        return 0;
    }

    // The owner trace stored opportunities, not a full physical replay.
    // Reuse the observed road transition and clock with zero ambient traffic.
    private static void FreewayTransition()
    {
        var graph = City.FreewayRevolution(197).Bake();
        var traffic = new Traffic(graph, 197, 0);
        var gps = new Navigation(graph);
        var director = new GodDirector(197, new CommuteSensor());
        director.Register(new SignalPower());
        while (traffic.Tick < 279 + 5346) traffic.Step(Empty);
        director.Begin(279);
        director.Command("Intensity", "", 100);
        director.Command("Solo", "signal");
        for (int tick = 5347; tick <= 5410; tick++)
        {
            traffic.Step(Empty);
            int lane = tick < 5401 ? 507 : 511;
            float along = tick < 5401 ? 103 : (tick - 5400) * 1.4f;
            gps.Update(traffic, lane, graph.Lanes[lane].Length - along, 1);
            director.Step(traffic, gps.DirectorLane, along, 29, 630, gps);
            if (tick >= 5350) Check(director.Reserved > 0, $"Freeway reservation lost at {tick}");
        }
        Check(director.Events.Count(e => e.Kind == "Reserved") == 1, "unexpected rebooking");
    }

    private sealed class Sensor : IDirectorSensor
    {
        public bool Observe(DirectorContext c)
        {
            c.Ahead = c.Lane < 0 ? Array.Empty<int>() : new[] { c.Lane };
            return c.Tick == 1 || c.Tick == 1720;
        }
    }

    private static string RunReservation(RoadNetwork graph, string reason)
    {
        var t = new Traffic(graph, 197, 0);
        while (t.Tick < 700) t.Step(Empty);
        var d = new GodDirector(197, new Sensor());
        var power = new SignalPower();
        d.Register(power);
        d.Begin(t.Tick);
        d.Command("Solo", "signal");
        for (int i = 1; i <= 2150; i++)
        {
            int lane = i <= 10 ? 0 : i <= 13 ? -1 : 3;
            if (i > 14 && i < 120)
            {
                if (reason == "departed") lane = 1;
                if (reason == "lost road") lane = -1;
                if (reason == "blocked") t.BlockedJunctions.Add(1);
                if (reason == "competing") t.RequestSignalDelay(1);
            }
            t.Step(Empty);
            d.Step(t, lane, i < 300 || i >= 1400 ? 0 : 195, 10, 900);
            if (i == 1) Check(d.Reserved > 0, "first reservation");
            if (i == 123)
            {
                Check(d.Reserved == 0, "reservation refund");
                if (reason != "")
                {
                    Check(d.Starts == 0 && d.Events.Any(e => e.Kind == "Failed" && e.Text.Contains(reason)),
                        "failure reason " + reason);
                    return d.Export();
                }
                Check(d.Starts == 1, "pending survived lane change");
            }
        }
        Check(power.Encounters > 0 && d.Starts == 2, $"exposure or repeated latch {power.Encounters} {d.Starts}");
        return d.Export();
    }
}
