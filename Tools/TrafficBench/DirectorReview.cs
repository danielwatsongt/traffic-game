using System.Diagnostics;
using System.Numerics;
using Commute.Simulation;

// The probe replays legal lane observations. It never inserts a car or follows a reported
// recommendation, so paired trials have identical inputs even if the GPS lies.
internal static class DirectorReview
{
    private readonly record struct Pose(int Lane, float Along, float Speed);
    private readonly record struct Sample(int Lane, int Exit, Vector3 Position, int Relocations);
    private readonly record struct Fingerprint(ulong Physical, ulong Guidance, ulong Decisions);

    public static int Run(RoadNetwork graph, string[] args)
    {
        string Option(string key, string fallback)
        {
            int i = Array.IndexOf(args, key);
            return i < 0 ? fallback : i + 1 < args.Length ? args[i + 1] : throw new ArgumentException(key);
        }
        int Number(string key, int fallback, int min, int max) =>
            int.TryParse(Option(key, fallback.ToString()), out int value) && value >= min && value <= max
                ? value : throw new ArgumentException(key);
        int seed = Number("--traffic-seed", 197, 0, int.MaxValue);
        int choice = Number("--probe-choice", 0, 0, 2);
        int seconds = Number("--seconds", 120, 1, 3600);
        int density = Number("--density", 1000, 0, 5000);
        int intensity = Number("--intensity", 100, 0, 100);
        var poses = Probe(graph, choice);
        var powers = new DirectorSuite(seed).Director.Powers.Select(p => p.Id).ToArray();
        // Site-specific powers have dedicated activation and exposure fixtures. A legal
        // freeway pose loop cannot park, walk a crosswalk or encounter a grade crossing.
        string[] roadPowers = { "cut-in", "demand", "gap", "gps.bias", "gps.offer", "gps.stale",
            "hesitate", "pace", "restriction", "signal", "stall", "yield" };
        Console.WriteLine($"Director fixture v1 seed={seed} preference={(RoutePreference)choice} " +
            $"lapTicks={poses.Count} seconds={seconds} registered={string.Join(",", powers)}");
        string solo = Option("--solo", "");
        if (solo != "" && !powers.Contains(solo)) throw new ArgumentException("Unknown power " + solo);
        bool matrix = args.Contains("--matrix");
        bool all = args.Contains("--solos");
        bool parity = args.Contains("--parity");
        if (all && powers.Length == 0) throw new InvalidOperationException("Empty power registry");
        bool passed = true;
        foreach (int count in matrix ? new[] { 1000, 3000, 5000 } : new[] { density })
        foreach (int level in parity ? new[] { 0 } : matrix ? new[] { 0, 25, 50, 75, 100 } : new[] { intensity })
        foreach (string id in all ? roadPowers : new[] { solo })
        {
            var first = Trial(count, level, id, args.Contains("--disabled"));
            if (!parity && !args.Contains("--replay")) continue;
            var second = Trial(count, level, id, parity);
            int difference = -1;
            for (int i = 0; i < first.Length; i++)
            {
                if (first[i].Physical == second[i].Physical && first[i].Guidance == second[i].Guidance &&
                    (parity || first[i].Decisions == second[i].Decisions)) continue;
                difference = i;
                break;
            }
            Console.WriteLine($"{(parity ? "zero vs disabled" : "fresh replay")} " +
                (difference < 0 ? "MATCH" : $"FAIL tick={difference + 1} {first[difference]} vs {second[difference]}"));
            passed &= difference < 0;
        }
        return passed ? 0 : 1;

        Fingerprint[] Trial(int count, int level, string isolated, bool disabled)
        {
            var suite = new DirectorSuite(seed);
            var d = suite.Director;
            var sim = new Traffic(graph, seed, count);
            if (graph.Trips != null && !args.Contains("--car-only")) sim.ConfigureFleet(seed);
            var gps = new Navigation(graph, suite.Reporting);
            var offers = new RouteOffers(gps);
            for (int i = 0; i < 600; i++) sim.Step(Array.Empty<Obstacle>());
            sim.InitialFill = false;
            d.Begin(sim.Tick);
            if (disabled) d.Command("Enable", "", 0);
            else d.Command("Intensity", "", level);
            if (isolated != "")
            {
                d.Command("ClearSolo", isolated);
                foreach (string command in new[] { "Relief", "Cooldown", "Unlimited" })
                    d.Command(command, "", 1);
            }
            int ticks = seconds * 20;
            // Follow the release for at least one complete signal cycle.
            const int drain = 1800;
            var trace = new Fingerprint[ticks + drain];
            var time = new double[ticks];
            var prior = new Dictionary<int, Sample>(count);
            sim.TripEnded = car => prior.Remove(car.Id);
            ulong physical = 14695981039346656037UL, guidance = physical, decisions = physical;
            int jumps = 0, illegal = 0, stopPeak = 0, stopped = 0, atClear = 0, busy = 0;
            int startTrips = sim.CompletedJourneys, clearTrips = 0, cards = 0, eventNumber = 0;
            float peakError = 0;
            long bytes = 0;
            RouteOffer priorCard = null;
            for (int i = 0; i < trace.Length; i++)
            {
                if (i == ticks)
                {
                    atClear = stopped;
                    clearTrips = sim.CompletedJourneys;
                    d.Command("Enable", "", 0);
                }
                var pose = poses[i % poses.Count];
                var lane = graph.Lanes[pose.Lane];
                sim.VisibilityCenter = lane.At(pose.Along, out _);
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                sim.Step(Array.Empty<Obstacle>());
                gps.Update(sim, lane.Id, lane.Length - pose.Along, choice);
                d.Step(sim, lane.Id, pose.Along, pose.Speed, (graph.Trips == null ? CommuteRun.Deadline : 900) - i % poses.Count * Traffic.Dt, gps, offers);
                offers.Update(i / 20d, pose.Speed);
                if (i < ticks)
                {
                    time[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    if (d.Active.Count > 0) busy++;
                }
                if (d.Active.Count > 3 || d.Reserved < 0 || d.Balance < 0 || sim.Active > count)
                    throw new InvalidOperationException($"Lifecycle violation at tick {i + 1}");
                if (offers.Pending != null && offers.Pending != priorCard) cards++;
                priorCard = offers.Pending;
                if (gps.HasEta) peakError = Math.Max(peakError, Math.Abs(gps.Eta - gps.ActualEta));
                Mix(ref guidance, BitConverter.SingleToInt32Bits(gps.Eta));
                Mix(ref guidance, BitConverter.SingleToInt32Bits(gps.ActualEta));
                Mix(ref guidance, gps.RouteRevision);
                Mix(ref guidance, offers.Pending?.SourceTick ?? -1);
                if (d.Sequence != eventNumber)
                {
                    foreach (var e in d.Events)
                        if (e.Sequence > eventNumber)
                        {
                            if (args.Contains("--trace")) Console.WriteLine(e);
                            Mix(ref decisions, e.Tick);
                            foreach (char ch in e.Kind) Mix(ref decisions, ch);
                            foreach (char ch in e.Text) Mix(ref decisions, ch);
                        }
                    eventNumber = d.Sequence;
                }
                stopped = 0;
                if (sim.Rail is { } rail)
                {
                    foreach (var train in rail.Trains)
                    {
                        Mix(ref physical, train.Active ? train.Direction : 0);
                        Mix(ref physical, BitConverter.SingleToInt32Bits(train.Center));
                        Mix(ref physical, BitConverter.SingleToInt32Bits(train.Speed));
                        Mix(ref physical, BitConverter.SingleToInt32Bits(train.Length));
                        Mix(ref physical, train.Block);
                    }
                    foreach (var gate in rail.Gates)
                    {
                        Mix(ref physical, (int)gate.Phase);
                        Mix(ref physical, gate.TrainId);
                    }
                }
                foreach (var actor in sim.Walkers)
                {
                    Mix(ref physical, actor.Serial);
                    Mix(ref physical, BitConverter.SingleToInt32Bits(actor.Offset(0, sim.Tick)));
                }
                Mix(ref decisions, d.Reserved);
                foreach (var car in sim.Drivers)
                {
                    if (car.Speed < .25f) stopped++;
                    sim.Pose(car, out var position, out _);
                    if (!float.IsFinite(position.LengthSquared()) || !float.IsFinite(car.Speed))
                        throw new InvalidOperationException($"Nonfinite car {car.Id} tick {i + 1}");
                    if (prior.TryGetValue(car.Id, out var prev))
                    {
                        bool hidden = car.Relocations == prev.Relocations + 1 && car.Character != null &&
                            sim.VisibilityCenter is Vector3 viewer &&
                            Vector3.Distance(viewer, prev.Position) > graph.VisibilityDistance &&
                            Vector3.Distance(viewer, position) > graph.VisibilityDistance;
                        if (!hidden && Vector3.DistanceSquared(position, prev.Position) > 2.6f * 2.6f) jumps++;
                        if (!hidden && prev.Lane != car.Lane && prev.Exit != car.Lane &&
                            !(car.PreviousLane == prev.Lane && graph.LaneChanges[prev.Lane].Contains(car.Lane))) illegal++;
                    }
                    prior[car.Id] = new Sample(car.Lane, car.InJunction ? car.Next : -1, position, car.Relocations);
                    Mix(ref physical, car.Id);
                    Mix(ref physical, (int)car.Kind);
                    Mix(ref physical, car.SplitLane);
                    if (car.Character != null)
                        foreach (char ch in car.Character.Id) Mix(ref physical, ch);
                    Mix(ref physical, BitConverter.SingleToInt32Bits(position.X));
                    Mix(ref physical, BitConverter.SingleToInt32Bits(position.Z));
                    Mix(ref physical, car.Lane);
                    Mix(ref physical, BitConverter.SingleToInt32Bits(car.Along));
                    Mix(ref physical, BitConverter.SingleToInt32Bits(car.Speed));
                    Mix(ref physical, BitConverter.SingleToInt32Bits(car.ConnectorT));
                }
                if (i < ticks) stopPeak = Math.Max(stopPeak, stopped);
                trace[i] = new Fingerprint(physical, guidance, decisions);
            }
            Array.Sort(time);
            bool ok = jumps == 0 && illegal == 0 && d.Active.Count == 0 && d.Reserved == 0 &&
                (disabled || level == 0 ? d.Starts == 0 : d.Starts > 0) &&
                (isolated == "" || d.Powers.All(p => p.Id == isolated || p.Starts == 0));
            passed &= ok;
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} density={count} intensity={(disabled ? "off" : level.ToString())} " +
                $"solo={isolated} opportunities={d.Opportunities} starts={d.Starts} busy={busy * 100d / ticks:F1}% " +
                $"powers=[{string.Join(",", d.Powers.Select(p => $"{p.Id}={p.Starts}"))}] " +
                $"offers={cards} maxEtaError={peakError:F1}s journeys={clearTrips - startTrips}+{sim.CompletedJourneys - clearTrips} " +
                $"stopped(peak/clear/+90s)={stopPeak}/{atClear}/{stopped} jumps={jumps} illegal={illegal} " +
                $"directed={sim.DirectedTrips} arrived={sim.DirectedArrivals} " +
                $"holds={d.Powers.Sum(p => p.Holds)} exposed={d.Powers.Sum(p => p.Encounters)} " +
                $"misses={d.Powers.Sum(p => p.Misses)} failed={d.Powers.Sum(p => p.Cancelled)} " +
                $"activeAfter={d.Active.Count} reservedAfter={d.Reserved} " +
                $"p50/95/99ms={time[ticks/2]:F3}/{time[ticks*95/100]:F3}/{time[ticks*99/100]:F3} B/tick={bytes/ticks} " +
                $"traffic={physical:x16} guidance={guidance:x16} events={decisions:x16}");
            if (args.Contains("--outcomes"))
                foreach (var p in d.Powers.Where(p => p.Reservations > 0))
                    Console.WriteLine($"POWER {p.Id} reserved={p.Reservations} started={p.Starts} held={p.Holds} " +
                        $"seen={p.Encounters} missed={p.Misses} exposure={p.EncounterSeconds:F1}s deficit={p.SpeedDeficitMeters:F1}m");
            if (!ok) Console.WriteLine(string.Join(Environment.NewLine, d.Events.TakeLast(5)));
            return trace;
        }
    }

    private static void Mix(ref ulong hash, int value) => hash = unchecked((hash ^ (uint)value) * 1099511628211UL);

    private static List<Pose> Probe(RoadNetwork graph, int choice)
    {
        int first = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0];
        var route = new PlayerRouting(graph).Search(null, first, 0, -1, -1, (RoutePreference)choice, null)
            ?? throw new InvalidOperationException("No legal route for Director probe");
        var poses = new List<Pose>();
        foreach (var leg in route.Legs)
        {
            float station = 0;
            foreach (var change in leg.LaneChanges)
            {
                Travel(change.FromLane, station, change.EndAlong);
                station = change.TargetAlong;
            }
            Travel(leg.DepartureLane, station, graph.Lanes[leg.DepartureLane].Length);
        }
        return poses;

        void Travel(int id, float from, float to)
        {
            float speed = graph.Lanes[id].Speed * .82f;
            for (float along = from; along < to; along += speed * Traffic.Dt)
                poses.Add(new Pose(id, along, speed));
        }
    }
}
