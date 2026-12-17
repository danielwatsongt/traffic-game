using System.Diagnostics;
using System.Numerics;
using Commute.Simulation;

// The probe replays legal lane observations. It never inserts a car or follows a reported
// recommendation, so paired trials have identical inputs even if the GPS lies.
internal static class DirectorReview
{
    private readonly record struct Pose(int Lane, float Along, float Speed, int Exit = -1,
        int Preference = -1, float Remaining = 0);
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
        int density = Number("--density", graph.IsBreakwater ? 5000 : 1000, 0, 10000);
        int intensity = Number("--intensity", 100, 0, 100);
        int pace = Number("--freeway-percent", 82, 50, 150);
        bool connectors = args.Contains("--connectors");
        int queueSeconds = Number("--queue-seconds", 0, 0, 1200);
        string observer = Option("--f9-observer", "");
        if (observer != "" && (connectors || queueSeconds != 0 || !args.Contains("--one-lap")))
            throw new ArgumentException("Use --one-lap for F9 observations without generated travel or waits");
        int deadline=Number("--deadline",graph.Trips==null ? (int)CommuteRun.Deadline : 900,60,7200);
        int warmup = 600;
        var poses = observer == "" ? Probe(graph, choice, pace / 100f, connectors) :
            ReadObserver(graph, observer, out warmup);
        if (queueSeconds > 0)
        {
            // Synthetic hold at the signal approach where the 5k Windows
            // drives crawled for minutes. A policy sensitivity test only.
            int at = poses.FindIndex(p => p.Exit < 0 && p.Lane == 6 && p.Along >= 300);
            if (at < 0 || graph.Trips == null) throw new ArgumentException("Expected regional lane 6");
            poses.InsertRange(at, Enumerable.Repeat(poses[at] with { Speed = 0 }, queueSeconds * 20));
        }
        var powers = new DirectorSuite(seed).Director.Powers.Select(p => p.Id).ToArray();
        // Site-specific powers have dedicated activation and exposure fixtures. A legal
        // freeway pose loop cannot park, walk a crosswalk or encounter a grade crossing.
        string[] roadPowers = { "cut-in", "demand", "gap", "gps.bias", "gps.offer", "gps.stale",
            "hesitate", "pace", "restriction", "signal", "stall", "yield" };
        string policy = observer == "" ? ((RoutePreference)choice).ToString() : "F9-observations";
        Console.WriteLine($"Director fixture v1 seed={seed} preference={policy} deadline={deadline} warmup={warmup} " +
            $"lapTicks={poses.Count} seconds={(args.Contains("--one-lap") ? poses.Count * Traffic.Dt : seconds)} freewayPercent={pace} connectors={connectors} queueSeconds={queueSeconds} registered={string.Join(",", powers)}");
        string solo = Option("--solo", "");
        if (solo != "" && !powers.Contains(solo)) throw new ArgumentException("Unknown power " + solo);
        bool matrix = args.Contains("--matrix");
        bool all = args.Contains("--solos");
        bool parity = args.Contains("--parity");
        if (all && powers.Length == 0) throw new InvalidOperationException("Empty power registry");
        bool passed = true;
        foreach (int count in matrix ? graph.IsBreakwater ? new[] { 3000, 5000, 10000 } : new[] { 1000, 3000, 5000 } : new[] { density })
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
            d.ShortMissCooldown = args.Contains("--miss-cooldown");
            d.DeadlineRetry = args.Contains("--deadline-retry");
            if (args.Contains("--diagnostics")) d.Diagnostics = new DirectorDiagnostics();
            var sim = new Traffic(graph, seed, count);
            if (graph.IsBreakwater && count>0) sim.ScheduleParking(seed);
            if (graph.Trips != null && !args.Contains("--car-only")) sim.ConfigureFleet(seed);
            // Keep the same fleet supply, but remove the independent random
            // sweep schedule to diagnose contention on the shared cooldown.
            if (args.Contains("--no-random-breaks")) sim.Fleet.PoliceChance = 0;
            bool emptyPatrol = args.Contains("--no-initial-patrol");
            if (emptyPatrol) sim.Fleet.Police = false;
            var gps = new Navigation(graph, suite.Reporting);
            var offers = new RouteOffers(gps);
            for (int i = 0; i < warmup; i++) sim.Step(Array.Empty<Obstacle>());
            if (emptyPatrol)
            {
                if (sim.Drivers.Any(x => x.Kind == VehicleKind.Police))
                    throw new InvalidOperationException("Unexpected initial officer");
                sim.Fleet.PoliceChance = 0;
                sim.Fleet.Police = true;
            }
            // Optional conservative camera model. Only certify the rear
            // hemisphere, with clearance for a trailing chase camera.
            Vector3 forward = default;
            if (args.Contains("--forward-view"))
                sim.OutsideCamera = p => sim.VisibilityCenter is Vector3 eye &&
                    Vector3.Dot(p - eye, forward) < -30;
            sim.InitialFill = false;
            d.Begin(sim.Tick);
            if (disabled) d.Command("Enable", "", 0);
            else d.Command("Intensity", "", level);
            if (args.Contains("--ignore-cooldown")) d.Command("Cooldown", value: 1);
            if (args.Contains("--ignore-relief")) d.Command("Relief", value: 1);
            if (isolated != "")
            {
                d.Command("ClearSolo", isolated);
                foreach (string command in new[] { "Relief", "Cooldown", "Unlimited" })
                    d.Command(command, "", 1);
            }
            var queues = args.Contains("--queue-audit") ? new QueueAudit() : null;
            int ticks = args.Contains("--one-lap") ? poses.Count : seconds * 20;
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
                    if (d.Diagnostics != null)
                    {
                        var report = new System.Text.StringBuilder();
                        d.Diagnostics.AppendTo(report, d);
                        Console.Write(report);
                        d.Diagnostics = null;
                    }
                    d.Command("Enable", "", 0);
                }
                var pose = poses[i % poses.Count];
                // An unmatched F9 sample cannot initiate a new road encounter.
                // Retain the last location for visibility, never the lane match.
                var lane = graph.Lanes[Math.Max(0, pose.Lane)];
                var segment = pose.Exit < 0 ? lane : graph.Movement(pose.Lane, pose.Exit);
                var positionOnPath = segment.At(pose.Along, out forward);
                if (pose.Lane >= 0) sim.VisibilityCenter = positionOnPath;
                else forward = Vector3.Zero;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                sim.Step(Array.Empty<Obstacle>());
                int observed = pose.Lane;
                float along = pose.Along;
                if (observer != "")
                    gps.Update(sim, observed, observed < 0 ? 0 : lane.Length - along, pose.Preference);
                else if (connectors)
                {
                    gps.Match(positionOnPath, forward, forward * pose.Speed);
                    gps.Update(sim, gps.MatchedLane, gps.Remaining, choice);
                    observed = gps.DirectorLane;
                    along = observed < 0 ? 0 : graph.Lanes[observed].Length - gps.Remaining;
                }
                else gps.Update(sim, lane.Id, lane.Length - pose.Along, choice);
                float remaining = observer != "" ? pose.Remaining :
                    deadline - i % poses.Count * Traffic.Dt;
                d.Step(sim, observed, along, pose.Speed, remaining, gps, offers);
                if (i < ticks) queues?.Observe(d);
                offers.Update(i / 20d, pose.Speed);
                if (i < ticks)
                {
                    time[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    if (d.Active.Count > 0) busy++;
                }
                int preparing = d.Active.Count(r => r.Preparing);
                if (preparing > 2 || d.Active.Count - preparing > 3 || d.Reserved < 0 || d.Balance < 0 || sim.Active - sim.ScheduledOnRoad > count || sim.CountedScheduledActive > sim.ScheduledOnRoad)
                    throw new InvalidOperationException($"Lifecycle violation at tick {i + 1}");
                if (offers.Pending != null && offers.Pending != priorCard) cards++;
                if (args.Contains("--trace") && priorCard != offers.Pending)
                {
                    string change = offers.Pending == null
                        ? $"closed revision={gps.RouteRevision} previous={priorCard.Revision} reason={offers.Rejection}"
                        : $"opened savings={offers.Pending.Savings:F1}s revision={gps.RouteRevision}";
                    Console.WriteLine($"CARD tick={i + 1} {change}");
                }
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
                foreach (var v in sim.Visits)
                {
                    if(v.Phase==VisitPhase.OnRoad)continue;
                    if(prior.TryGetValue(v.Car.Id,out var last) && Vector3.DistanceSquared(v.Position,last.Position)>2.6f*2.6f)
                        jumps++;
                    prior[v.Car.Id]=new Sample(-1,-1,v.Position,v.Car.Relocations);
                    Mix(ref physical,v.Car.Id);
                    Mix(ref physical,(int)v.Phase);
                    Mix(ref physical,v.Bay);
                    Mix(ref physical,BitConverter.SingleToInt32Bits(v.Position.X));
                    Mix(ref physical,BitConverter.SingleToInt32Bits(v.Position.Y));
                    Mix(ref physical,BitConverter.SingleToInt32Bits(v.Position.Z));
                }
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
                            (Vector3.Distance(viewer, position) > graph.VisibilityDistance ||
                             sim.OutsideCamera?.Invoke(position) == true && Vector3.Distance(viewer, position) > 55);
                        if (!hidden && Vector3.DistanceSquared(position, prev.Position) > 2.6f * 2.6f) jumps++;
                        if (!hidden && prev.Lane >= 0 && prev.Lane != car.Lane && prev.Exit != car.Lane &&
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
            queues?.Report();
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
                $"directed={sim.DirectedTrips} arrived={sim.DirectedArrivals} breaks={sim.Breaks} " +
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

    // Use the recorded timing and route as an opportunity probe. Do not
    // replay player inputs, infer off-road positions or claim a delay.
    private static List<Pose> ReadObserver(RoadNetwork graph, string path, out int warmup)
    {
        var poses = new List<Pose>();
        warmup = -1;
        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith("Director v1 "))
                warmup = int.Parse(line.Split(' ').Single(x => x.StartsWith("start="))[6..]);
            if (!line.StartsWith("POSE ") || line.StartsWith("POSE tick ")) continue;
            var fields = line.Split(' ');
            float Read(int i) => float.Parse(fields[i], System.Globalization.CultureInfo.InvariantCulture);
            int tick = int.Parse(fields[1]), road = int.Parse(fields[3]), lane = int.Parse(fields[4]);
            if (tick <= poses.Count || tick - poses.Count > 20 || poses.Count == 0 && tick != 1 ||
                lane < -1 || lane >= graph.Lanes.Length || lane >= 0 && graph.Lanes[lane].Road != road)
                throw new InvalidDataException("Missing samples or mismatched world");
            var next = new Pose(lane, Read(5), Read(6), -1,
                (int)Enum.Parse<RoutePreference>(fields[2]), Read(9));
            if (poses.Count > 0)
            {
                var last = poses[^1];
                int span = tick - poses.Count;
                for (int i = 1; i < span; ++i)
                {
                    float u = (float)i / span;
                    var sample = u < .5f ? last : next;
                    poses.Add(sample with
                    {
                        Along = last.Lane == lane ? last.Along + u * (next.Along - last.Along) : sample.Along,
                        Speed = last.Speed + u * (next.Speed - last.Speed),
                        Remaining = last.Remaining + u * (next.Remaining - last.Remaining)
                    });
                }
            }
            poses.Add(next);
        }
        if (poses.Count == 0 || warmup < 0 || warmup > 100000)
            throw new InvalidDataException("Expected complete DensityQA F9 samples");
        return poses;
    }

    private static List<Pose> Probe(RoadNetwork graph, int choice, float freewayPace, bool connectors)
    {
        int first = graph.Route(graph.Home, graph.Work, lane => lane.Length / lane.Speed)[0];
        var route = new PlayerRouting(graph).Search(null, first, 0, -1, -1, (RoutePreference)choice, null)
            ?? throw new InvalidOperationException("No legal route for Director probe");
        var poses = new List<Pose>();
        int previous = -1;
        foreach (var leg in route.Legs)
        {
            // The legacy lane-only probe skips connector travel even though
            // the Director includes it in the player's arrival estimate.
            if (connectors && previous >= 0)
            {
                var link = graph.Movement(previous, leg.EntryLane);
                float speed = link.Freeway ? graph.Lanes[previous].Speed * freewayPace :
                    graph.Controls[link.From] == Control.Merge ? 8 : 9;
                for (float at = 0; at < link.Length; at += speed * Traffic.Dt)
                    poses.Add(new Pose(previous, at, speed, leg.EntryLane));
            }
            previous = leg.DepartureLane;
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
            float speed = graph.Lanes[id].Speed * (graph.Lanes[id].Freeway ? freewayPace : .82f);
            for (float along = from; along < to; along += speed * Traffic.Dt)
                poses.Add(new Pose(id, along, speed));
        }
    }
}
