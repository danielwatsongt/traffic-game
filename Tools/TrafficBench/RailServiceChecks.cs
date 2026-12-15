using Commute.Simulation;

// Pure service tests exercise the installed city geometry without traffic or a
// Director. Integration with actual queued drivers is covered separately.
internal static class RailServiceChecks
{
    public static int Run(RailLayout layout)
    {
        if (layout == null) throw new ArgumentException("Use the regional world.", nameof(layout));
        Console.WriteLine($"Rail {layout.FreightLength:F1} / {layout.LightLength:F1} m");
        foreach (var crossing in layout.Crossings)
            Console.WriteLine($"{crossing.Id} along {crossing.Along:F1}, half-width {crossing.HalfWidth:F1}");
        Check(layout, 197, false);
        Check(layout, 311, true);
        return 0;
    }

    private static void Check(RailLayout layout, int seed, bool stress)
    {
        var service = Start();
        var replay = Start();
        var blocked = new bool[service.Gates.Length];
        var visits = new int[service.Trains.Length];
        var previous = new (float speed, float center, bool active, int station)[service.Trains.Length];
        var clears = new int[blocked.Length];
        var warnings = new int[blocked.Length];
        var held = new int[blocked.Length];
        var occupied = new bool[blocked.Length];
        int loops = 0, overlap = 0, followers = 0, north = 0, south = 0;
        bool passing = false;
        int tick = 0;
        for (tick = 1; tick <= 7200 / Traffic.Dt; tick++)
        {
            if (stress && tick % 450 == 1)
            {
                foreach (var s in new[] { service, replay })
                {
                    int direction = tick % 900 == 1 ? 1 : -1;
                    s.Request(true, direction);
                    if (s.Request(false, direction)) Require(!s.Request(false, direction), "freight flood");
                }
            }

            foreach (var t in service.Trains)
                previous[t.Id] = (t.Speed, t.Center, t.Active, t.Station);
            service.Step(tick, blocked);
            replay.Step(tick, blocked);

            foreach (var t in service.Trains)
            {
                var r = replay.Trains[t.Id];
                Require((t.Active, t.Center, t.Direction, t.Block, t.Station, t.Speed, t.Length) ==
                        (r.Active, r.Center, r.Direction, r.Block, r.Station, r.Speed, r.Length), "replay");
                if (!t.Active) continue;
                var p = previous[t.Id];
                if (p.active)
                {
                    if (Math.Abs(t.Speed - p.speed) > .091f) Require(false, $"acceleration {t.Id} at {t.Center}, {p.speed} to {t.Speed}");
                    Require(Math.Abs(t.Center - p.center) <= 1.501f, "position jump");
                }
                if (t.Light)
                {
                    Require(t.Block switch
                    {
                        0 => service.SouthBlock == t.Id,
                        1 => service.NorthBlock == t.Id,
                        _ => t.Station == 1 && layout.LoopOffset(t.Nose) > 2 && layout.LoopOffset(t.Tail) > 2
                    }, "block authority");
                    if (t.Station >= 0)
                    {
                        Require(t.Center == layout.Stations[t.Station] && t.Speed == 0, "dwell");
                        if (p.station != t.Station) visits[t.Id]++;
                    }
                }
                else if (!p.active)
                {
                    Require(t.Nose < -1700 || t.Nose > layout.FreightLength + 1700, "visible spawn");
                    if (t.Direction > 0) north++;
                    else south++;
                    if (stress) Require(t.Length == 400, "length override");
                }
            }
            var a = service.Trains[0];
            var b = service.Trains[1];
            bool meeting = Math.Abs(a.Center - b.Center) < (a.Length + b.Length) * .5f;
            if (meeting)
            {
                Require(a.Direction != b.Direction && layout.LoopOffset(a.Center) >= 2 &&
                        layout.LoopOffset(b.Center) >= 2, "opposing trains outside passing loop");
                if (!passing) loops++;
            }
            passing = meeting;
            var f = service.Trains[2];
            var g = service.Trains[3];
            if (f.Active && g.Active)
            {
                followers++;
                Require(f.Direction == g.Direction && Math.Abs(f.Center - g.Center) >=
                    (f.Length + g.Length) * .5f + 699, "freight conflict");
            }

            int count = 0;
            for (int i = 0; i < blocked.Length; i++)
            {
                var gate = service.Gates[i];
                var other = replay.Gates[i];
                Require((gate.Phase, gate.TrainId, gate.Arm, gate.RemainingSeconds) ==
                        (other.Phase, other.TrainId, other.Arm, other.RemainingSeconds), "gate replay");
                if (gate.Closed) count++;
                if (gate.WarningTick == tick)
                {
                    warnings[i]++;
                    if (stress && warnings[i] == 1) held[i] = tick + 900;
                }
                if (blocked[i]) Require(!gate.Protected && !gate.Occupied, "road interlock");
                blocked[i] = tick < held[i];
                if (gate.Occupied)
                {
                    Require(gate.Protected && gate.Arm == 1, "entry without protection");
                    Require((tick - gate.WarningTick) * Traffic.Dt >= 7.95f, "insufficient warning");
                }
                if (!gate.Occupied && occupied[i]) clears[i]++;
                occupied[i] = gate.Occupied;
                if (gate.Closed && tick - gate.WarningTick >= 180 / Traffic.Dt) Require(false, $"stuck gate {i} {gate.Phase} train {gate.TrainId}, centers {string.Join(" ",""+a.Center,b.Center,f.Center,g.Center)}");
            }
            if (count > 1) overlap++;
        }

        Require(clears.Min() >= 3 && visits[0] >= 24 && visits[1] >= 24 && loops > 8, "service starvation");
        Require(overlap > 0 && (!stress || followers > 0), "absent concurrency");
        Require(north > 0 && south > 0, "absent freight direction");
        Console.WriteLine($"Rail seed {seed} stress={stress}, 7200s replay, meets={loops}, freight N/S={north}/{south}, " +
            $"clears={string.Join("/", clears)}, simultaneous gate ticks={overlap}, follower ticks={followers}");

        RailService Start() => new(layout, seed, stress ? new RailSettings
        {
            FreightMinLength = 400, FreightMaxLength = 400, LightHeadway = 120, LightDwell = 6, FreightHeadway = 90
        } : null);

        void Require(bool condition, string cause)
        {
            if (!condition)
                throw new InvalidOperationException($"Rail seed {seed}, tick {tick}, {cause}");
        }
    }
}
