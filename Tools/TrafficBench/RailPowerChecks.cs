using System.Diagnostics;
using Commute.Simulation;

// Fixed legal route observations isolate rail timing from driver choices.
// A separate stopped convoy exercises actual NPC queueing and release.
internal static class RailPowerChecks
{
    private readonly record struct Pose(int Lane, float Along, float Speed);
    private readonly record struct Scenario(string Id, int WarmTicks, int OffsetSeconds);
    private static readonly Obstacle[] Empty = Array.Empty<Obstacle>();

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("Rail Director: " + message);
    }

    public static int Run()
    {
        if (Environment.GetCommandLineArgs().Contains("--survey")) return Survey();
        var graph = City.FreewayRevolution(197).Bake();
        var frames = Route(graph);
        var cases = new Scenario[] { new("timing", 500, 0), new("long", 500, 0), new("double", 400, 45),
            new("stall", 400, 105), new("slow", 400, 100), new("express", 400, 140), new("dwell", 0, 175) };
        foreach (var scenario in cases)
        {
            var run = Trial(graph, frames, scenario, false, true);
            Require(run == Trial(graph, frames, scenario, false, false), "replay " + scenario.Id);
            Trial(graph, frames, scenario, true, false);
        }
        Combination(graph, frames);
        Console.WriteLine("PASS rail power replay, clearance, blocks, interlocks and disable");
        return 0;
    }

    private static void Combination(RoadNetwork graph, List<Pose> frames)
    {
        var sim = new Traffic(graph, 197, 0);
        var gps = new Navigation(graph);
        var d = new GodDirector(197, new CommuteSensor());
        RailPowers.Register(d);
        for (int i = 0; i < 400; i++) sim.Step(Empty);
        d.Begin(sim.Tick);
        d.Command("Intensity", "", 100);
        d.Command("Solo", "rail-stall");
        bool both = false;
        for (int tick = 0; tick < 3100; tick++)
        {
            // Change the observed approach after the first order, like moving
            // a test vehicle to the next site. Both services run continuously.
            if (tick == 200)
            {
                d.Command("Solo", "rail-dwell");
                d.Command("Trigger", "rail-dwell");
            }
            var p = frames[(tick < 200 ? 105 : 195) * 20 + tick];
            sim.Step(Empty);
            gps.Update(sim, p.Lane, graph.Lanes[p.Lane].Length - p.Along, 0);
            d.Step(sim, p.Lane, p.Along, p.Speed, 900, gps);
            both |= d.Active.Count == 2;
            foreach (var gate in sim.Rail.Gates)
                Require(!gate.Occupied || gate.Protected, "combined gate protection");
        }
        Require(both && d.Starts == 2 && d.Active.Count == 0 && d.Reserved == 0 &&
            d.Powers.Count(p => p.Holds > 0) == 2, "combined freight and light service");
    }

    private static int Survey()
    {
        foreach (int seed in new[] { 197, 311 })
        foreach (var preference in new[] { RoutePreference.Arterial, RoutePreference.Freeway, RoutePreference.Backroads })
        {
            var graph = City.FreewayRevolution(seed).Bake();
            var sim = new Traffic(graph, seed, 1000);
            sim.ConfigureFleet(seed);
            var suite = new DirectorSuite(seed);
            var d = suite.Director;
            var gps = new Navigation(graph, suite.Reporting);
            var offers = new RouteOffers(gps);
            var frames = Route(graph, preference, .82f);
            for (int i = 0; i < 600; i++) sim.Step(Empty);
            sim.InitialFill = false;
            d.Begin(sim.Tick);
            d.Command("Intensity", "", 100);
            var sites = graph.Rail.Crossings.Where(x => x.Lanes.Any(b =>
                frames.Any(p => p.Lane == b.Lane && Math.Abs(p.Along - b.Stop) < 1))).Select(x => x.Id);
            foreach (var p in frames)
            {
                var lane = graph.Lanes[p.Lane];
                sim.VisibilityCenter = lane.At(p.Along, out _);
                sim.Step(Empty);
                gps.Update(sim, p.Lane, lane.Length - p.Along, (int)preference);
                d.Step(sim, p.Lane, p.Along, p.Speed, 900 - d.Tick * Traffic.Dt, gps, offers);
                offers.Update(d.Tick * Traffic.Dt, p.Speed);
            }
            d.Command("Enable", "", 0);
            var rail = d.Powers.Where(p => p.Id.StartsWith("rail-")).ToArray();
            Console.WriteLine($"seed={seed} route={preference} seconds={frames.Count * Traffic.Dt:F1} " +
                $"sites=[{string.Join(",", sites)}] reserved={rail.Sum(p => p.Reservations)} " +
                $"started={rail.Sum(p => p.Starts)} exposed={rail.Sum(p => p.Encounters)}");
            foreach (var e in d.Events.Where(e => e.Kind == "Outcome" && e.Text.StartsWith("rail-")))
                Console.WriteLine(e);
        }
        return 0;
    }

    private static List<Pose> Route(RoadNetwork graph, RoutePreference choice = RoutePreference.Arterial,
        float speedFactor = 1)
    {
        int first = graph.Route(graph.Home, graph.Work, l => l.Length / l.Speed)[0];
        var route = new PlayerRouting(graph).Search(null, first, 0, -1, -1, choice, null);
        var frames = new List<Pose>();
        for (int i = 0; i < route.Legs.Count; i++)
        {
            var leg = route.Legs[i];
            float station = 0;
            foreach (var change in leg.LaneChanges)
            {
                Add(graph.Lanes[change.FromLane], station, change.EndAlong);
                station = change.TargetAlong;
            }
            var lane = graph.Lanes[leg.DepartureLane];
            Add(lane, station, lane.Length);
            if (i + 1 == route.Legs.Count) break;
            var move = graph.Movement(lane.Id, route.Legs[i + 1].EntryLane);
            for (float x = 0; x < move.Length; x += 15 * Traffic.Dt)
                frames.Add(new Pose(lane.Id, lane.Length, 15));
        }
        return frames;

        void Add(Lane lane, float start, float end)
        {
            float speed = lane.Speed * speedFactor;
            for (float x = start; x < end; x += speed * Traffic.Dt)
                frames.Add(new Pose(lane.Id, x, speed));
        }
    }

    private static ulong Trial(RoadNetwork graph, List<Pose> frames, Scenario test, bool cancel, bool print)
    {
        var sim = new Traffic(graph, 197, 0);
        var rail = sim.Rail;
        var gps = new Navigation(graph);
        for (int i = 0; i < test.WarmTicks; i++) sim.Step(Empty);
        var d = new GodDirector(197, new CommuteSensor());
        RailPowers.Register(d);
        d.Begin(sim.Tick);
        var power = d.Powers.Single(p => p.Id == "rail-" + test.Id);
        d.Command("Intensity", "", 100);
        d.Command("Solo", power.Id);
        int target = Array.FindIndex(rail.Layout.Crossings, x => x.Id == (test.Id == "dwell" ? "L1" : "H2"));
        var gate = rail.Gates[target];
        var before = new (bool active, float speed, float length, float center)[4];
        int end = 0, closures = 0, longest = 0, peak = 0;
        bool changed = false, disabled = false, added = false;
        var timer = Stopwatch.StartNew();
        ulong hash = 14695981039346656037UL;
        var cohort = new List<Driver>();
        void Mix(int n) => hash = unchecked((hash ^ (uint)n) * 1099511628211UL);
        var binding = graph.Rail.Crossings[target].Lanes[0];
        for (int i = 20 * test.OffsetSeconds; i < frames.Count; i++)
        {
            foreach (var t in rail.Trains) before[t.Id] = (t.Active, t.Speed, t.Length, t.Center);
            var p = frames[i];
            sim.Step(Empty);
            gps.Update(sim, p.Lane, graph.Lanes[p.Lane].Length - p.Along, 0);
            d.Step(sim, p.Lane, p.Along, p.Speed, 900, gps);
            if (gate.WarningTick == sim.Tick) closures++;
            if (gate.Closed) longest = Math.Max(longest, sim.Tick - gate.WarningTick);
            if (!added && gate.Closed && gate.TrainId == 3 && test.Id == "double")
            {
                added = true;
                for (int n = 0; n < 20; n++)
                {
                    var car = new Driver { Id = n + 1, Lane = binding.Lane, Along = binding.Stop - 8 * n,
                        Destination = graph.Lanes[binding.Lane].To, Route = Array.Empty<int>(),
                        Desired = 1, Headway = 1.1f, ChangeTick = int.MaxValue };
                    cohort.Add(car);
                    sim.Drivers.Add(car);
                }
            }
            peak = Math.Max(peak, sim.RailQueue(target));
            foreach (var t in rail.Trains)
            {
                var prior = before[t.Id];
                Mix(t.Block); Mix(t.Station); Mix(t.Direction); Mix(t.ReadyTick);
                Mix(BitConverter.SingleToInt32Bits(t.Speed));
                Mix(BitConverter.SingleToInt32Bits(t.Center));
                Mix(BitConverter.SingleToInt32Bits(t.Length));
                if (!t.Active) continue;
                if (prior.active)
                {
                    Require(Math.Abs(t.Speed - prior.speed) < .091f, $"braking {test.Id} t{sim.Tick}");
                    Require(Math.Abs(t.Center - prior.center) < 1.502f && t.Length == prior.length,
                        "teleport or length change");
                }
                else Require(t.Nose < -1700 || t.Nose > rail.Layout.FreightLength + 1700, "visible spawn");
                if (t.Light)
                    Require(t.Block == 0 ? rail.SouthBlock == t.Id : t.Block == 1 ?
                        rail.NorthBlock == t.Id : t.Station == 1, "lost light block");
            }
            var f = rail.Trains[2];
            var g = rail.Trains[3];
            if (f.Active && g.Active)
                Require(f.Direction == g.Direction && Math.Abs(f.Center - g.Center) >
                    699 + (f.Length + g.Length) * .5f, "freight separation");
            var a = rail.Trains[0];
            var b = rail.Trains[1];
            if (Math.Abs(a.Center - b.Center) < (a.Length + b.Length) * .5f)
                Require(a.Direction != b.Direction && rail.Layout.LoopOffset(a.Center) > 2 &&
                    rail.Layout.LoopOffset(b.Center) > 2, "opposing light services");
            foreach (var crossing in rail.Gates)
            {
                Require(!crossing.Occupied || crossing.Protected && sim.Tick - crossing.WarningTick >= 159,
                    "unprotected gate " + test.Id);
                Require(!crossing.Closed || sim.Tick - crossing.WarningTick < 2000, "closure over 100s");
                Mix((int)crossing.Phase); Mix(crossing.TrainId);
                Mix(BitConverter.SingleToInt32Bits(crossing.RemainingSeconds));
            }
            if (d.Starts > 0)
            {
                changed |= test.Id switch
                {
                    "timing" => g.Active && g.Length == 460,
                    "long" => g.Active && g.Length == 900,
                    "double" => f.Active && g.Active,
                    "stall" => gate.Occupied && f.Speed < .05f,
                    "slow" => Math.Abs(f.Speed - 12) < .05f,
                    "express" => f.Speed > 22,
                    "dwell" => a.Station == 0 && rail.NorthDueSeconds == 0,
                    _ => false
                };
            }
            if (cancel && !disabled && (changed || test.Id == "timing" && d.Reserved > 0))
            {
                d.Command("Enable", "", 0);
                disabled = true;
                Require(d.Active.Count == 0 && d.Reserved == 0, "disable cleanup");
            }
            if ((disabled || d.Starts > 0) && d.Active.Count == 0 && end == 0)
            {
                d.Command("Enable", "", 0);
                end = sim.Tick + 1100;
            }
            if (end != 0 && sim.Tick >= end) break;
        }
        foreach (char ch in d.Export()) Mix(ch);
        Require(d.Active.Count == 0 && d.Reserved == 0, "leaked reservation");
        if (cancel)
        {
            Require(disabled, "never disabled " + test.Id);
            if (test.Id == "timing") Require(!rail.Trains[3].Active && d.Starts == 0, "cancelled dispatch");
            if (test.Id is "stall" or "slow" or "express")
                Require(Math.Abs(rail.Trains[2].Speed - rail.Trains[2].Cruise) < .05f, "cruise not restored");
            if (test.Id == "dwell") Require(rail.Trains[0].Station != 0, "dwell not released");
        }
        else
        {
            Require(changed && power.Encounters > 0 && d.Starts == 1,
                $"no encounter {test.Id} changed={changed} starts={d.Starts}\n{d.Export()}");
            Require(test.Id != "double" || closures == 2 && peak >= 15 &&
                cohort.All(car => car.Along > binding.End || car.Decision == "Arrived"),
                $"double closures={closures} queue={peak}");
        }
        if (print) Console.WriteLine($"{power.Id} exposure={power.EncounterSeconds:F2}s " +
            $"longest={longest * Traffic.Dt:F2}s queue={peak} hash={hash:x16} " +
            $"test={timer.Elapsed.TotalSeconds:F2}s");
        return hash;
    }
}
