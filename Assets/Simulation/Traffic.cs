
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public readonly struct Obstacle
    {
        public readonly int Lane;
        public readonly float Start, End, Speed;
        public readonly float? AlignedCenter;
        public readonly bool IsPlayer;
        public Obstacle(int lane, float start, float end, float speed, float? alignedCenter = null, bool isPlayer = false)
        {
            Lane = lane; Start = start; End = end; Speed = speed;
            AlignedCenter = alignedCenter;
            IsPlayer = isPlayer;
        }

        // Projection onto a finite lane clamps to its endpoints. Keep the signed
        // overhang when the vehicle is still turning through a connector.
        public static Obstacle Projected(int lane, float station, float longitudinal, float halfLength,
            float speed, float alignment, bool isPlayer)
        {
            float center = station + longitudinal;
            return new Obstacle(lane, center - halfLength + Math.Min(0, speed * .15f),
                center + halfLength + Math.Max(0, speed * .15f), speed,
                alignment > .85f ? center : (float?)null, isPlayer);
        }
    }

    public readonly struct PhysicalFootprint
    {
        public readonly Vector3 Position, Heading, Velocity;
        public readonly bool IsPlayer;
        public PhysicalFootprint(Vector3 position, Vector3 heading, bool isPlayer = false, Vector3 velocity = default)
        {
            Position = position; Heading = heading; Velocity = velocity;
            IsPlayer = isPlayer;
        }
    }

    public sealed class Driver
    {
        internal int TripGeneration, IncentiveLane = -1;
        internal float Pace = 1, ExtraHeadway, LaneIncentive;
        public int Id, Lane, Destination, PreviousLane = -1, Next = -1, WaitTicks, ChangeTick;
        public float Along, Speed, Desired, Headway, Courtesy, ConnectorT, LastAcceleration;
        internal float PreviousAlong, ObservedPreviousAlong;
        internal int JunctionTick;
        internal int LastZipperExitTick = -1;
        internal int SurfaceStopTicks;
        internal int YieldForChangeUntil, YieldForChangeLane;
        internal float YieldForChangeAt;
        internal int AmberLane = -1, AmberUntil;
        internal bool SurfaceCommitted;
        internal float ObservedAlong, ObservedSpeed;
        internal int StationIndex;
        internal int ObservedLaneSize, ObservedBlocker;
        internal float ObservedGap, ClaimRank;
        public bool InJunction, Displaced;
        public bool ScheduledTrip { get; internal set; }
        public float TargetSpeed;
        public VehicleKind Kind;
        public string Maneuver = "";
        internal float ParkingLimit = float.PositiveInfinity;
        internal float FleetLimit = float.PositiveInfinity;
        public int SplitLane = -1;
        public bool Splitting => SplitLane >= 0;
        internal int SplitTick, SplitReturn;
        internal bool Encouraged;
        internal float SplitEnd;
        internal Driver SplitLead, MergeYield;
        public NamedDriver Character;
        public bool Revving, Encountered;
        public int Indicator, Relocations;
        internal int ChallengeUntil, ReactionUntil;
        public bool Motorcycle => Kind == VehicleKind.Bike || Kind == VehicleKind.Police;
        public FreightRig Rig { get; internal set; }
        public float Length => Rig != null ? FreightRig.Length : Motorcycle ? 2.1f : Kind == VehicleKind.Truck ? 5f : Traffic.CarLength;
        public float Width => Rig != null ? FreightRig.Width : Motorcycle ? .76f : Kind == VehicleKind.Truck ? 2.08f : 1.85f;
        internal float FollowingGapVariation, LaneOffset;
        internal float EvasionRate;
        internal float Evasion, EvasionTarget, EvasionSlope;
        internal float PairSpeed, PairTrim, PairGoal;
        public string HeadOnResponse { get; internal set; }
        public float AvoidanceOffset => Evasion;
        public int StoppedTicks, BlockingId = -1;
        public string StopReason = "", BrakeReason = "";
        public int[] Route;
        public int RouteIndex;
        public string Decision = "Spawn";
    }

    public enum SignalAspect { Red, Green, LeftArrow, Amber }

    public sealed partial class Traffic
    {
        public const float Dt = .05f;
        public const float CarLength = 4.4f;
        public const float RegionalStopSetback = 5.5f;
        private readonly Random random;
        private readonly List<Driver>[] occupancy;
        private readonly Comparison<Driver>[] stationOrder;
        private readonly List<Obstacle>[] obstructions;
        private readonly int[] signalShift, pendingSignalShift;
        private readonly bool[,] protectedLeftPhase;
        private readonly bool[] protectedLeftApproach;
        private readonly bool[] neighborhoodYield;
        private readonly List<Driver>[] crossings;
        private readonly int[] commuters, workplaces, freewayNodes;
        private readonly Driver[] priority;
        private readonly List<Driver>[] surfaceClaims;
        private readonly List<Driver> surfaceCandidates = new();
        private readonly int[] lastMergeFeeder;
        private readonly float[] speeds;
        private readonly float[] carriagewayLinkSeconds;
        private readonly object observationSource = new();
        private readonly Dictionary<(int, int), int[]> routes = new();
        private readonly Dictionary<(int, int), int> routeExpiry = new();
        private readonly RoadNetwork.TrafficRouting routing;
        private const int LaneChangeTicks = 36;
        private int nextId;
        public int Tick { get; private set; }
        public int Target { get; set; }
        public int Active => Drivers.Count;
        public int RejectedAmbientTrips { get; private set; }
        public int RouteQueries { get; private set; }
        public int LaneChangesStarted { get; private set; }
        public int CompletedJourneys { get; private set; }
        public int CompletedMovements { get; private set; }
        public int Incidents { get; private set; }
        public int Recoveries { get; private set; }
        public float CorridorDemand = .72f;
        private readonly bool denseCity;
        private readonly int[] surfaceDestinations, freewayDestinations;
        public Vector3? VisibilityCenter;
        public Action<Driver> TripEnded;
        public int ExtendedTrips { get; private set; }
        public int RouteRepairs { get; private set; }
        public bool InitialFill = true;
        public readonly RoadNetwork Network;
        public readonly List<Driver> Drivers = new();
        public readonly HashSet<int> BlockedJunctions = new();
        public readonly List<PhysicalFootprint> PhysicalFootprints = new();
        public int BoostNode = -1;
        public Vector3? SpawnExclusion;
        public int SlowDriver = -1, FastDriver = -1;

        public Traffic(RoadNetwork network, int seed, int target, float amberExtraSeconds = 0)
        {
            Network = network; Target = target;
            routing = new RoadNetwork.TrafficRouting(network);
            amberTicks = AmberDurations(network, amberExtraSeconds);
            // NPC search goes node to node. The lane meshes stop short of the
            // merge/diverge connectors, so a segmented distributor would otherwise
            // skip hundreds of metres compared with its parallel mainline.
            carriagewayLinkSeconds = new float[network.Lanes.Length];
            foreach (var lane in network.Lanes)
                if (network.Trips != null && (lane.Freeway || lane.Distributor))
                {
                    float span = Vector3.Distance(network.Nodes[lane.From], network.Nodes[lane.To]);
                    carriagewayLinkSeconds[lane.Id] = Math.Max(0, span - lane.Length) / lane.Speed;
                }
            InitializeRail(seed);
            denseCity = network.Lanes.Any(lane => lane.Class != RoadClass.Unclassified);
            responseSeed = seed;
            random = new Random(seed);
            occupancy = network.Lanes.Select(_ => new List<Driver>()).ToArray();
            stationOrder = network.Lanes.Select(lane => new Comparison<Driver>((a, b) =>
            {
                int comparison = Station(a, lane.Id).CompareTo(Station(b, lane.Id));
                return comparison != 0 ? comparison : a.Id.CompareTo(b.Id);
            })).ToArray();
            obstructions = network.Lanes.Select(_ => new List<Obstacle>()).ToArray();
            crossings = network.Nodes.Select(_ => new List<Driver>()).ToArray();
            // Bearings at a skew diamond can put one direction of the same
            // arterial on the ramp phase. Group both carriageways together.
            rampSignals = new bool[network.Nodes.Length];
            if (network.IsBreakwater)
                foreach (var lane in network.Lanes)
                    if (lane.Class == RoadClass.Ramp && network.Controls[lane.To] == Control.Signal)
                        rampSignals[lane.To] = true;
            signalOffsets = new int[network.Nodes.Length];
            for (int i = 0; i < signalOffsets.Length; i++)
                signalOffsets[i] = network.Trips is { } region && region.DiamondSignals.TryGetValue(i, out int coordinated)
                    ? coordinated : i * 137;
            if (network.Trips?.EastSignals is { } east)
            {
                // Offset cycle starts only. Keep the existing windows, safety
                // intervals, adaptive splits and Director latches on the same clock.
                int first = east[0];
                foreach (int node in east)
                {
                    float distance = network.Nodes[first].Z - network.Nodes[node].Z;
                    int travel = (int)MathF.Round(distance / (30 / 3.6f) / Dt);
                    int cycle = SignalCycle(node);
                    signalOffsets[node] = (signalOffsets[first] - travel % cycle + cycle) % cycle;
                }
            }
            signalShift = new int[network.Nodes.Length];
            pendingSignalShift = new int[network.Nodes.Length];
            protectedLeftPhase = new bool[network.Nodes.Length, 2];
            protectedLeftApproach = new bool[network.Lanes.Length];
            if (network.Trips != null)
                foreach (var lane in network.Lanes)
                {
                    if (network.Controls[lane.To] != Control.Signal || !IsSurfaceJunction(lane)) continue;
                    bool left = network.Incoming[lane.To].Any(id => network.Lanes[id].Road == lane.Road &&
                        network.LegalMovements[id].Any(next => Network.SignalLeftTurn(network.Lanes[id], network.Lanes[next])));
                    protectedLeftApproach[lane.Id] = left;
                    if (left) protectedLeftPhase[lane.To, MajorSignalApproach(lane) ? 0 : 1] = true;
                }
            // Mark the whole junction so a collector entering the 30 km/h
            // residential grid observes the same yield point as the side streets.
            neighborhoodYield = new bool[network.Nodes.Length];
            if (network.IsBreakwater)
                foreach (var lane in network.Lanes)
                    if (lane.Class == RoadClass.Local && lane.Speed <= 30 / 3.6f &&
                        network.Controls[lane.To] == Control.Yield && network.IsJunction(lane.To) &&
                        network.Constraints(lane.Id, lane.Length).Treatment == StreetTreatment.Parking)
                        neighborhoodYield[lane.To] = true;
            priority = new Driver[network.Nodes.Length];
            surfaceClaims = network.Nodes.Select(_ => new List<Driver>()).ToArray();
            lastMergeFeeder = Enumerable.Repeat(-1, network.Lanes.Length).ToArray();
            speeds = network.Lanes.Select(l => l.Speed).ToArray();
            var home = network.Nodes[network.Home];
            var work = network.Nodes[network.Work];
            var axis = Vector3.Normalize(work - home);
            commuters = Enumerable.Range(0, network.Nodes.Length)
                .Where(i => Vector3.Dot(network.Nodes[i] - home, axis) < 1050 && network.Outgoing[i].Length > 0).ToArray();
            workplaces = Enumerable.Range(0, network.Nodes.Length)
                .Where(i => Vector3.Dot(work - network.Nodes[i], axis) < 850 && network.Incoming[i].Length > 0).ToArray();
            surfaceDestinations = Enumerable.Range(0, network.Nodes.Length)
                .Where(i => network.Incoming[i].Any(id => !network.Lanes[id].Freeway &&
                    network.Lanes[id].Class != RoadClass.Ramp) &&
                    network.Outgoing[i].Any(id => !network.Lanes[id].Freeway)).ToArray();
            freewayDestinations = network.Lanes.Where(lane => lane.Class == RoadClass.Ramp &&
                network.Incoming[lane.From].Any(id => network.Lanes[id].Freeway))
                .Select(lane => lane.To).Distinct().ToArray();
            InitializeCrossings(seed);
            freewayNodes = Enumerable.Range(0, network.Nodes.Length)
                .Where(i => network.Outgoing[i].Any(id => network.Lanes[id].Freeway)).ToArray();
        }

        private float EstimatedSignalDelay(Lane lane) => Network.Controls[lane.To] == Control.Signal ? 9 : 0;

        public float Cost(Lane lane) => lane.Length / Math.Max(lane.Speed * .15f, speeds[lane.Id])
            + carriagewayLinkSeconds[lane.Id] + EstimatedSignalDelay(lane);

        public TrafficSample Observe()
        {
            var queued = new int[Network.Lanes.Length];
            foreach (var driver in Drivers)
                if (!driver.Displaced && !driver.InJunction && driver.StoppedTicks > 20)
                    queued[driver.Lane]++;

            var lanes = new LaneObservation[Network.Lanes.Length];
            foreach (var lane in Network.Lanes)
            {
                float delay = ObservedSignalDelay(lane);
                float cost = lane.Length / Math.Max(lane.Speed * .15f, speeds[lane.Id]) + delay;
                lanes[lane.Id] = new LaneObservation(speeds[lane.Id], queued[lane.Id], delay, cost, cost);
            }

            return new TrafficSample(observationSource, Tick, lanes, ObserveRail());
        }

        private float ObservedSignalDelay(Lane lane)
        {
            if (Network.Controls[lane.To] != Control.Signal) return 0;
            int cycle = SignalCycle(lane.To);
            var window = SignalWindow(lane, signalShift[lane.To]);
            bool major = MajorSignalApproach(lane);
            int green = window.end - window.start;
            if (lane.To == Network.Trips?.RavineEast)
                green = RavineGreen(lane);
            else if (protectedLeftPhase[lane.To, major ? 0 : 1] && !protectedLeftApproach[lane.Id]) green -= 50;
            // Amber is only for drivers already inside their stopping horizon.
            int red = cycle - (green - amberTicks[lane.To]);
            // Expected residual red for an approach with an unknown arrival phase.
            return red * red * Dt / (2 * cycle);
        }

        private int[] TrafficRoute(int from, int to, Func<Lane, float> cost, int avoidFirstReturn = -1)
        {
            RouteQueries++;
            return routing.Find(from, to, cost, avoidFirstReturn);
        }

        internal IReadOnlyList<Driver> OnLane(int lane) => occupancy[lane];
        public int Count(int lane) => occupancy[lane].Count;
        public void RequestSignalDelay(int node)
        {
            if (Network.Controls[node] != Control.Signal) return;
            // Timing changes are latched at the next cycle boundary.
            pendingSignalShift[node] = 80;
        }

        // Optional audit instrumentation, never read by simulation decisions.
        public bool ProfileSteps;
        private readonly long[] stageTime = new long[7];
        private int profiledTicks;
        public string StepProfile
        {
            get
            {
                double ms = 1000d / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, profiledTicks);
                return $"occupancy={stageTime[0]*ms:F3} service={stageTime[1]*ms:F3} " +
                    $"claims={stageTime[2]*ms:F3} decisions={stageTime[3]*ms:F3} " +
                    $"motion={stageTime[4]*ms:F3} fleet={stageTime[5]*ms:F3} supply={stageTime[6]*ms:F3}";
            }
        }

        private void MeasureStage(int index, ref long start)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            stageTime[index] += now - start;
            start = now;
        }

        public void Step(IReadOnlyList<Obstacle> obstacles)
        {
            long stage = ProfileSteps ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            Tick++;
            ObserveOncoming();
            for (int node = 0; node < signalShift.Length; node++)
            {
                if (SignalPhase(node) != 0) continue;
                signalShift[node] = pendingSignalShift[node];
                if (Network.Trips != null && Network.Controls[node] == Control.Signal)
                    signalShift[node] += DemandSignalShift(node);
                signalShift[node] = SafeSignalShift(node, signalShift[node]);
                LatchDirectorSignal(node);
                pendingSignalShift[node] = 0;
            }
            Array.Clear(priority, 0, priority.Length);
            foreach (var movement in crossings) movement.Clear();
            foreach (var car in Drivers)
                if (car.InJunction && !car.Displaced && car.Decision != "Arrived")
                    crossings[Network.Lanes[car.Lane].To].Add(car);
            foreach (var lane in occupancy) lane.Clear();
            foreach (var lane in obstructions) lane.Clear();
            foreach (var obstacle in obstacles) obstructions[obstacle.Lane].Add(obstacle);
            foreach (var car in Drivers)
            {
                if (car.Displaced || car.InJunction) continue;
                if (car.PreviousLane >= 0 && Tick - car.ChangeTick >=
                    (car.Rig != null ? FreightRig.MergeTicks + FreightRig.TailTicks : LaneChangeTicks) && !TrailerStillAcross(car))
                    car.PreviousLane = -1;
                car.ObservedAlong = car.Along;
                car.ObservedPreviousAlong = car.PreviousAlong;
                car.ObservedSpeed = car.Speed;
                if (Network.Controls[Network.Lanes[car.Lane].To] == Control.Signal)
                    ObserveAmber(car, Network.Lanes[car.Lane]);
                occupancy[car.Lane].Add(car);
                if (car.PreviousLane >= 0)
                    occupancy[car.PreviousLane].Add(car);
            }
            for (int id = 0; id < occupancy.Length; id++)
            {
                var ordered = occupancy[id];
                if (ordered.Count > 1) ordered.Sort(stationOrder[id]);
                for (int slot = 0; slot < ordered.Count; slot++)
                    if (ordered[slot].Lane == id) ordered[slot].StationIndex = slot;
                if (Tick % 20 != 0) continue;
                float sum = 0;
                foreach (var driver in occupancy[id]) sum += driver.Speed;
                var lane = Network.Lanes[id];
                float observed = occupancy[id].Count == 0 ? lane.Speed :
                    (sum + lane.Speed) / (occupancy[id].Count + 1);
                speeds[id] += (observed - speeds[id]) * .3f;
            }
            if (ProfileSteps) MeasureStage(0, ref stage);
            if (!Network.IsBreakwater && Tick % 200 == 0) routes.Clear();
            StepVisits();
            if (Rail != null) StepRail();
            StepCrossings();
            if (Fleet.Enabled)
            {
                if (Tick == 1) DispatchService();
                StepService();
                StepBreak();
                StepRiders();
            }

            if (ProfileSteps) MeasureStage(1, ref stage);
            foreach (var claims in surfaceClaims) claims.Clear();
            surfaceCandidates.Clear();
            foreach (var car in Drivers)
            {
                if (car.Displaced || car.InJunction) continue;
                var lane = Network.Lanes[car.Lane];
                if (lane.Length - car.Along > 65) continue;
                if (car.SurfaceCommitted)
                {
                    surfaceClaims[lane.To].Add(car);
                    continue;
                }
                if (denseCity && car.Next < 0 && (Tick + car.Id) % 20 == 0)
                    MaintainRoute(car, lane);
                if (Network.IsFreewayPort(lane.To) || car.Next < 0 || (lane.Freeway &&
                    !Network.Lanes[car.Next].Freeway && lane.Length - car.Along < 42))
                    car.Next = NextLane(car, lane);
                if (car.Next >= 0 && !Network.IsBreakwater && Network.Trips != null && lane.Class == RoadClass.Ramp &&
                    Network.Controls[lane.To] == Control.Signal && !Network.IsDualRampRightTurn(lane, Network.Lanes[car.Next]) &&
                    car.WaitTicks >= 80 &&
                    !DownstreamClear(car.Next) && (Tick + car.Id) % 20 == 0)
                    car.Next = DiamondReceivingLane(car.Next);
                if (Network.IsFreewayPort(lane.To)) continue;
                if (lane.Class != RoadClass.Unclassified && (!lane.Freeway || Network.Trips != null) &&
                    car.Next >= 0 && car.WaitTicks > 600 && (Tick + car.Id) % 60 == 0 &&
                    (!DownstreamClear(car.Next) || Network.Trips != null && car.WaitTicks > 900 &&
                        (car.StopReason == "Approach priority" || car.StopReason == "Connector reserved")))
                    TryQueueDetour(car, lane);
                if (IsSurfaceJunction(lane))
                {
                    if (car.Next >= 0 && car.PreviousLane < 0 &&
                        lane.Length - car.Along <= StopSetback(lane,car) + Math.Max(1, car.Speed * .8f) &&
                        occupancy[lane.Id][occupancy[lane.Id].Count - 1] == car)
                        surfaceCandidates.Add(car);
                    continue;
                }
                if (car.Next < 0 || lane.Length - car.Along > StopSetback(lane) + 3 ||
                    occupancy[lane.Id].Count == 0 || occupancy[lane.Id][occupancy[lane.Id].Count - 1] != car)
                    continue;
                bool merge = Network.Controls[lane.To] == Control.Merge && !Network.FreewayDiverge[lane.To];
                // A merge claimant must be able to drain conflicting movements.
                // Requiring an empty connector before competing for priority would
                // let an uninterrupted mainline stream starve a conflicting turn.
                if (merge ? !MergeCanClaim(car, lane) : !MovementAllowed(car, lane))
                    continue;
                var incumbent = priority[lane.To];
                if (incumbent == null || PriorityScore(car, lane) >
                    PriorityScore(incumbent, Network.Lanes[incumbent.Lane]))
                    priority[lane.To] = car;
            }
            SelectSurfaceClaims();
            if (ProfileSteps) MeasureStage(2, ref stage);
            foreach (var car in Drivers)
            {
                if (car.Displaced || car.InJunction) continue;
                var lane = Network.Lanes[car.Lane];
                float desired = FreewayApproachSpeed(lane, lane.Length - car.Along) * car.Desired;
                desired *= car.Pace;
                if (car.Character != null) desired = Personality(car, lane, desired);
                if (Network.IsBreakwater && !lane.Freeway && car.Kind==VehicleKind.Car) desired=CurbApproach(car,lane,desired);
                if (car.Splitting) desired = Math.Min(desired, RiderSpeed(car));
                if (car.Id == SlowDriver) desired *= .65f;
                if (car.Id == FastDriver) desired *= 1.12f;
                Leader(car, lane.Id, out car.ObservedGap, out float leaderSpeed, out car.ObservedBlocker);
                float acceleration = Follow(car, desired, car.ObservedGap, leaderSpeed, MergeFollowingBlend(car, lane));
                car.ObservedLaneSize = occupancy[lane.Id].Count;
                car.BrakeReason = acceleration < -.3f ? "Lane following or desired speed" : "";
                float remaining = lane.Length - car.Along;
                bool freewayPort = Network.IsFreewayPort(lane.To);
                if (lane.ChicaneCenter >= 0)
                {
                    float hold = lane.ChicaneCenter - Lane.ChicaneClearance - car.Along;
                    if (hold >= 0 && hold < 40 && ChicaneOccupied(car, lane))
                        acceleration = Math.Min(acceleration, Follow(car, desired, hold + 2.3f, 0));
                }

                if (freewayPort)
                {
                    acceleration = FreewayExitApproach(car, lane, acceleration, remaining);
                    if (remaining < 65 && car.Next >= 0)
                        acceleration = FollowFreewayPort(car, lane, desired, acceleration, remaining);
                }
                else if (remaining < 65 && car.Next >= 0)
                {
                    var control = Network.Controls[lane.To];
                    if (Network.Trips != null && control == Control.Merge)
                    {
                        float connectorSpeed = RegionalConnectorSpeed(lane, Network.Lanes[car.Next]);
                        float speedAtApproach = MathF.Sqrt(connectorSpeed * connectorSpeed + 5 * remaining);
                        acceleration = Math.Min(acceleration, (speedAtApproach - car.Speed) / Dt);
                    }
                    bool junction = IsSurfaceJunction(lane);
                    // If even a closed entrance would not constrain acceleration,
                    // skip the expensive movement, signal and gap checks. Admission
                    // still runs at the stop line and on every conflicting step.
                    if (junction && (MathF.Sqrt(6 * remaining) - car.Speed) / Dt < acceleration)
                    {
                        float speedAtMouth = SurfaceConnectorSpeed(lane, Network.Lanes[car.Next]);
                        float safeSpeed = MathF.Sqrt(speedAtMouth * speedAtMouth + 6 * remaining);
                        acceleration = Math.Min(acceleration, (safeSpeed - car.Speed) / Dt);
                    }
                    if (junction && !Network.FreewayDiverge[lane.To])
                    {
                        bool rolling = neighborhoodYield[lane.To] && !car.SurfaceCommitted;
                        float room = Math.Max(0, remaining - (rolling ? StopSetback(lane, car) : StopSetback(lane)));
                        float brake = Math.Max(-8, (MathF.Sqrt(6 * room) - car.Speed) / Dt);
                        if (rolling)
                        {
                            // Ease up before an unsigned crossing. Follow the occupied
                            // junction like a queue, then roll on as soon as it clears.
                            float scanSpeed = MathF.Sqrt(6.5f * 6.5f + 3 * room);
                            acceleration = Math.Min(acceleration, Math.Max(-3, (scanSpeed - car.Speed) / Dt));
                            if (room < 30)
                                brake = Math.Min(brake, Math.Max(-3, Follow(car, desired, room + 1.5f, 0)));
                        }
                        if (brake < acceleration && !CanEnter(car, lane)) acceleration = brake;
                    }
                    else if (!CanEnter(car, lane))
                    {
                        float room = Math.Max(.2f, remaining - StopSetback(lane,car) + 2.1f);
                        if (Network.FreewayDiverge[lane.To])
                        {
                            float safeSpeed = MathF.Sqrt(7 * Math.Max(0, room - 2.1f));
                            acceleration = Math.Min(acceleration, Math.Max(-7f, (safeSpeed - car.Speed) / Dt));
                        }
                        else acceleration = Math.Min(acceleration, Follow(car, desired, room, 0));
                    }
                }

                // Recheck gaps immediately behind an actual stall, even if
                // the driver's ordinary decision tick has just passed.
                bool bypass = StallAhead(car, lane);
                if ((bypass || (Tick + car.Id) % 11 == 0) && remaining > 40 && car.Along > 20 &&
                    Tick - car.ChangeTick > 42 && car.Evasion == 0 && !car.Splitting &&
                    float.IsPositiveInfinity(car.ParkingLimit) && float.IsPositiveInfinity(car.FleetLimit) &&
                    !car.SurfaceCommitted && !IncidentHold(car))
                {
                    int exitLane = -1;
                    if (freewayPort && (lane.Freeway || lane.Distributor))
                    {
                        exitLane = FreewayPreparation(car, lane);
                        // A through assignment may have several equivalent legal feeders.
                        if (Network.IsBreakwater && exitLane == lane.Id && car.RouteIndex < car.Route.Length &&
                            Network.Feeds(lane, Network.Lanes[car.Route[car.RouteIndex]]) &&
                            !Network.IsExitOnlyLane(lane)) exitLane = -1;
                    }
                    else if ((lane.Freeway || lane.Distributor) && remaining < 235 && car.RouteIndex < car.Route.Length)
                    {
                        var next = Network.Lanes[car.Route[car.RouteIndex]];
                        if (!next.Freeway && (!next.Distributor || lane.Freeway) && HasContinuingLane(lane))
                            exitLane = Network.FreewayLaneByRamp(lane, next);
                        else if (lane.Auxiliary && next.Freeway && !Network.Lanes[Network.OutsideLane[next.Id]].Auxiliary)
                            exitLane = lane.Adjacent;
                    }
                    if (car.Rig != null && exitLane < 0 && lane.Freeway && Network.Lanes[Network.OutsideLane[lane.Id]].Side > lane.Side + 1)
                        exitLane = Network.OutsideLane[lane.Id] - 1;
                    if (Network.IsBreakwater && !freewayPort && Network.LaneChanges[lane.Id].Length > 0 &&
                        car.RouteIndex < car.Route.Length && (remaining < 260 || car.Rig != null))
                    {
                        var turn = Network.Lanes[car.Route[car.RouteIndex]];
                        var pocket = Network.LaneForPocket(lane, turn);
                        if (car.ScheduledTrip && drivingVisits.TryGetValue(car, out var trip) &&
                            trip.Goal?.Approach.From == lane.To)
                        {
                            // A reserved driveway is lane-specific even when through
                            // traffic can use either side of the same road.
                            int door = trip.Goal.Approach.Id;
                            foreach (int feeder in Network.Incoming[lane.To])
                                if (Network.Lanes[feeder].Road == lane.Road && Network.AllowsMovement(feeder, door))
                                {
                                    pocket = Network.Lanes[feeder];
                                    break;
                                }
                            exitLane = pocket.Id;
                        }
                        else if (pocket != lane) exitLane = pocket.Id;
                        else if (Network.Continuous[lane.To] && car.RouteIndex + 1 < car.Route.Length)
                        {
                            // Across a paired bend there is no choice of receiver.
                            // Line up for the next actual turn before the queue.
                            var onward = Network.Lanes[car.Route[car.RouteIndex + 1]];
                            foreach (int feeder in Network.Incoming[lane.To])
                            {
                                if (Network.Lanes[feeder].Road != lane.Road) continue;
                                var receiver = Network.Lanes[Network.LegalMovements[feeder][0]];
                                if (!Network.Feeds(receiver, onward)) continue;
                                if (exitLane < 0 || feeder == lane.Id) exitLane = feeder;
                            }
                        }
                    }
                    else if (Network.Trips != null && (lane.Class == RoadClass.Arterial || Network.IsRampTurnLane(lane)) && remaining < 260 &&
                        car.RouteIndex < car.Route.Length)
                        exitLane = Network.LaneForPocket(lane, Network.Lanes[car.Route[car.RouteIndex]]).Id;
                    if (car.Character?.Style == DrivingStyle.Indecisive && lane.Freeway && remaining > 95)
                        exitLane = -1;
                    if ((car.PairSpeed <= 0 || exitLane >= 0) && exitLane != lane.Id)
                        TryLaneChange(car, lane, desired, acceleration, exitLane, bypass);
                }
                // A truck missing its only legal approach cannot simply detour
                // down a residential street. Leave space to finish the merge.
                if (Network.IsBreakwater && car.Rig != null && !freewayPort && remaining < 180 &&
                    car.PreviousLane < 0 && car.RouteIndex < car.Route.Length &&
                    Network.LaneForPocket(lane, Network.Lanes[car.Route[car.RouteIndex]]) != lane)
                {
                    // Stagger adjacent merge points. If opposing lane changes
                    // cannot both fit, take a legal detour instead of waiting forever.
                    float reserve = 58 + 30 * lane.Side;
                    if (car.StoppedTicks >= 100 && (Tick + car.Id) % 20 == 0)
                        car.Next = RecoverMissedSurfaceTurn(car, lane);
                    if (car.Next < 0 && lane.Length > reserve + 30)
                        acceleration = Math.Min(acceleration, Follow(car, desired, Math.Max(.1f, remaining - reserve), 0));
                }
                if (car.PreviousLane >= 0)
                    acceleration = Math.Min(acceleration, Acceleration(car, car.PreviousLane, desired));

                if (car.Character != null && desired <= 0) acceleration = Math.Min(acceleration, Math.Max(-5, -car.Speed / Dt));
                // Matching is a gentle speed ceiling. Ordinary following,
                // mandatory lane changes and all stronger braking still win.
                if (car.PairSpeed > 0)
                    acceleration = Math.Min(acceleration, Math.Max(-1.8f, (car.PairSpeed - car.Speed) / Dt));
                if (car.YieldForChangeUntil >= Tick && car.YieldForChangeLane == car.Lane &&
                    car.PreviousLane < 0 && car.YieldForChangeAt > car.Along)
                {
                    float ease = Follow(car, desired, car.YieldForChangeAt - car.Along, 0);
                    acceleration = Math.Min(acceleration, Math.Max(-2.5f, ease));
                }
                acceleration = IncidentAcceleration(car, acceleration);
                if (Rail != null && railApproach[car.Lane] is { } approach && approach.MustStop(car))
                {
                        float distance = approach.StopFor(car) - car.Along;
                    float speed = MathF.Sqrt(8 * distance);
                    float braking = Math.Max(-8, (speed - car.Speed) / Dt);
                    if (braking < acceleration)
                    {
                        acceleration = braking;
                        car.BrakeReason = approach.Reason;
                    }
                }
                float crossingStop = Math.Min(car.ParkingLimit,Math.Min(car.FleetLimit, CrossingStop(car, Network.Lanes[car.Lane])));
                if (crossingStop < float.PositiveInfinity)
                {
                    float decel = rollingBreak?.Officer == car && crossingStop == car.FleetLimit ?
                        rollingBreak.Braking : 3.5f;
                    float step = decel * Dt;
                    float speed = MathF.Sqrt(2 * decel * Math.Max(0, crossingStop - car.Along) + step * step) - step;
                    float braking = Math.Max(-8, (speed - car.Speed) / Dt);
                    if (braking < acceleration)
                    {
                        acceleration = braking;
                        car.BrakeReason = crossingStop == car.FleetLimit ? car.Maneuver :
                        crossingStop == car.ParkingLimit ? "Parking approach" : "Occupied crossing";
                    }
                }
                if (WrongWayLane == car.Lane || car.HeadOnResponse != null || car.EvasionTarget != 0)
                    acceleration = ReactToOncoming(car, acceleration);
                car.TargetSpeed = desired;
                if (car.Rig != null)
                {
                    lane.At(car.Along,out var tangent);
                    acceleration = car.Rig.Limit(car.Speed,acceleration,tangent.Y);
                }
                car.LastAcceleration = acceleration;
            }

            if (ProfileSteps) MeasureStage(3, ref stage);
            foreach (var car in Drivers)
            {
                if (car.Displaced || car.Decision == "Arrived") continue;
                if (car.InJunction)
                {
                    AdvanceConnector(car);
                    continue;
                }
                var lane = Network.Lanes[car.Lane];
                float speedLimit = FreewayApproachSpeed(lane, lane.Length - car.Along);
                car.Speed = Math.Clamp(car.Speed + car.LastAcceleration * Dt, 0, PatrolCeiling(car, speedLimit * 1.2f));
                // A through driver far from control devices has no junction state
                // to advance this tick. Apply the same acceleration and progress
                // cap only while the complete leader observation is still valid.
                if (lane.Length - car.Along > 130 && car.Next < 0 && car.PreviousLane < 0 &&
                    lane.ChicaneCenter < 0 && car.Evasion == 0 && car.EvasionTarget == 0 && car.EvasionSlope == 0 &&
                    car.PairTrim == car.PairGoal && float.IsPositiveInfinity(car.FleetLimit) &&
                    float.IsPositiveInfinity(car.ParkingLimit) &&
                    (Rail == null || railApproach[car.Lane] == null) &&
                    (walkerLanes == null || walkerLanes[car.Lane] == null) &&
                    occupancy[car.Lane].Count == car.ObservedLaneSize && obstructions[car.Lane].Count == 0 &&
                    rollingBreak?.Officer != car && car.ObservedGap >= car.Speed * Dt && car.Speed >= .5f)
                {
                    float forward = car.Along + car.Speed * Dt;
                    float advance = forward - car.Along;
                    if (advance + .0001f < car.Speed * Dt) car.Speed = advance / Dt;
                    car.Along = forward;
                    car.WaitTicks = car.StoppedTicks = 0;
                    car.BlockingId = car.ObservedBlocker;
                    car.StopReason = "";
                    continue;
                }
                bool finish = car.Next < 0 && CanFinish(car, lane);
                bool freewayPort = Network.IsFreewayPort(lane.To);
                bool surface = IsSurfaceJunction(lane);
                bool atMouth = lane.Length - car.Along <= car.Speed * Dt + .01f;
                float setback = freewayPort ? 0 : StopSetback(lane,car);
                // A driver unable to reach the stop line cannot commit during this
                // tick. Defer the second query unless needed for stop diagnostics.
                bool beforeLine = surface && car.Along + car.Speed * Dt < lane.Length - setback - 1;
                bool cleared = finish || car.Next >= 0 &&
                    (freewayPort ? !atMouth || FreewayCanAdvance(car, lane) : beforeLine || CanEnter(car, lane));
                float limit = cleared ? lane.Length : Math.Max(car.Along, lane.Length - setback);
                // Station samples stay frozen until the next tick. Between planning
                // and motion, cars may join a lane but none leave its occupancy
                // list. Re-query on any insertion, lane change or live conflict.
                float gap = car.ObservedGap;
                int blocker = car.ObservedBlocker;
                if (car.PreviousLane >= 0 || occupancy[car.Lane].Count != car.ObservedLaneSize ||
                    lane.Length - car.Along < 100 || obstructions[car.Lane].Count != 0 || rollingBreak?.Officer == car)
                    Leader(car, car.Lane, out gap, out _, out blocker);
                if (car.PreviousLane >= 0)
                {
                    Leader(car, car.PreviousLane, out float oldGap, out _);
                    gap = Math.Min(gap, oldGap);
                }
                if (gap < car.Speed * Dt)
                {
                    // The physical player still affects braking. Unity resolves contact if braking runs out of room.
                    Leader(car, car.Lane, out float hardGap, out _, out _, includePlayer: false);
                    if (car.PreviousLane >= 0)
                    {
                        Leader(car, car.PreviousLane, out float oldGap, out _, out _, includePlayer: false);
                        hardGap = Math.Min(hardGap, oldGap);
                    }
                    limit = Math.Min(limit, car.Along + Math.Max(0, hardGap));
                }
                var rail = Rail == null ? null : railApproach[car.Lane];
                bool yieldingRail = rail != null && rail.MustStop(car);
                if (yieldingRail) limit = Math.Min(limit, rail.StopFor(car));
                float crossingStop = Math.Min(car.ParkingLimit,Math.Min(car.FleetLimit, CrossingStop(car, lane)));
                limit = Math.Min(limit, crossingStop);
                float next = Math.Min(limit, car.Along + car.Speed * Dt);
                bool yieldingChicane = false;
                if (lane.ChicaneCenter >= 0)
                {
                    float holdLine = lane.ChicaneCenter - Lane.ChicaneClearance;
                    if (car.Along <= holdLine && next > holdLine && ChicaneOccupied(car, lane))
                    {
                        next = holdLine;
                        car.Speed = Math.Min(car.Speed, Math.Max(0, (next - car.Along) / Dt));
                        yieldingChicane = true;
                    }
                }
                float progress = next - car.Along;
                if (surface)
                {
                    if (beforeLine && car.Next >= 0 && progress < .25f * Dt && gap >= 4)
                        cleared = CanEnter(car, lane);
                    if (next >= lane.Length - setback - .08f && progress < .05f * Dt &&
                        (RequiresStop(lane) || CanTurnRightOnRed(car, lane)))
                        car.SurfaceStopTicks++;
                    if (car.Next >= 0 && cleared && next > lane.Length - setback && !car.SurfaceCommitted)
                    {
                        car.SurfaceCommitted = true;
                        if (!surfaceClaims[lane.To].Contains(car)) surfaceClaims[lane.To].Add(car);
                    }
                }
                if (progress < .014f && next >= lane.Length - setback - 1) car.WaitTicks++;
                else if (next < lane.Length - setback - 1) car.WaitTicks = 0;
                car.StoppedTicks = progress < .25f * Dt ? car.StoppedTicks + 1 : 0;
                car.BlockingId = blocker;
                if (car.StoppedTicks > 0 && gap >= 4 && lane.ChicaneCenter >= 0 &&
                    Math.Abs(next - (lane.ChicaneCenter - Lane.ChicaneClearance)) < 1f)
                    yieldingChicane |= ChicaneOccupied(car, lane);
                car.StopReason = car.StoppedTicks == 0 ? "" : gap < 4 ?
                    (blocker < 0 ? "Physical obstacle" : "Following gap") :
                    yieldingRail && rail.StopFor(car) - next <= .1f ? rail.Reason :
                    crossingStop - next <= .1f ? (crossingStop == car.FleetLimit ? car.Maneuver :
                        crossingStop == car.ParkingLimit ? "Parking approach" : "Occupied crossing") :
                    yieldingChicane ? "Yielding at shared pavement" :
                    freewayPort && car.Next >= 0 ? FreewayStopReason(car, lane) :
                    !cleared ? car.Next < 0 ? "Waiting for route" : AdmissionBlock(car, lane) : "Starting";
                // Reaching a lane boundary consumes only part of this step. It is
                // not a collision or a reason to enter the connector at crawl speed.
                bool enteringSurface = surface && next >= lane.Length - .001f && car.Next >= 0 &&
                    car.PreviousLane < 0 && cleared;
                if (!enteringSurface && (!cleared || next < lane.Length - .001f || Network.Trips == null ||
                    Network.Controls[lane.To] != Control.Merge) && progress + .0001f < car.Speed * Dt)
                    car.Speed = progress / Dt;
                if (car.PreviousLane >= 0)
                    car.PreviousAlong += progress * Network.Lanes[car.PreviousLane].Length / lane.Length;
                if (car.PairTrim != car.PairGoal)
                {
                    float shift = Math.Min(.23f * Dt, Math.Max(0, progress) * .025f);
                    car.PairTrim += Math.Clamp(car.PairGoal - car.PairTrim, -shift, shift);
                }
                if (car.Evasion != 0 || car.EvasionTarget != 0 || car.EvasionSlope != 0)
                    SteerAside(car, Math.Max(0, progress));
                car.Along = next;
                if (car.Along < lane.Length - .001f || car.PreviousLane >= 0) continue;
                if (car.Next < 0)
                {
                    if (!finish) continue;
                    car.Decision = "Arrived";
                    if (car.ScheduledTrip) ScheduledOnRoad--;
                    CompletedJourneys++;
                    if (car.Rig != null) FreightArrivals++;
                    if (car.Character != null) named.Remove(car.Character.Id);
                    TripEnded?.Invoke(car);
                    continue;
                }
                if (!(freewayPort ? cleared : CanEnter(car, lane)))
                {
                    car.Speed = 0;
                    continue;
                }
                car.Evasion = car.EvasionTarget = car.EvasionSlope = 0;
                car.HeadOnResponse = null;
                car.InJunction = true;
                car.SurfaceCommitted = false;
                car.Along = lane.Length;
                car.JunctionTick = Tick;
                car.PreviousLane = -1;
                car.ConnectorT = enteringSurface ? Math.Max(0, Math.Min(gap, car.Speed * Dt) - progress) : 0;
                crossings[lane.To].Add(car);
                if (freewayPort) lastMergeFeeder[car.Next] = lane.Id;
                car.Decision = freewayPort ? "Following freeway lane" : "Crossing";
            }
            if (ProfileSteps) MeasureStage(4, ref stage);
            Drivers.RemoveAll(car => car.Decision == "Arrived");
            if (Network.IsBreakwater && Fleet.Enabled) StepFreight();
            if (ProfileSteps) MeasureStage(5, ref stage);
            int admissionLimit = AmbientLimit;
            if (Active < admissionLimit)
            {
                // The legacy loop re-evaluates a shrinking deficit, so even a perfect
                // supply can leave half the required slots empty. In Breakwater,
                // bound attempts, not admissions, and leave room for scheduled cars.
                int attempts = InitialFill && Tick < 600 ? 128 : 256;
                for (int count = 0; Network.IsBreakwater
                    ? count < attempts && Active < admissionLimit
                    : count < Math.Min(Network.Trips != null && InitialFill ? 32 : 8, admissionLimit - Active); count++)
                {
                    int before = Active;
                    Spawn();
                    if (Active == before) RejectedAmbientTrips++;
                }
            }
            if (ProfileSteps)
            {
                MeasureStage(6, ref stage);
                profiledTicks++;
            }
        }


        // Avoid allocating a captured predicate in the main per-driver loop.
        private bool HasContinuingLane(Lane lane)
        {
            foreach (int id in Network.Outgoing[lane.To])
            {
                var next = Network.Lanes[id];
                if ((next.Freeway || next.Distributor) && next.To != lane.From) return true;
            }
            return false;
        }

        private bool ChicaneOccupied(Driver car, Lane lane)
        {
            if (Network.Trips != null && !ChicaneExitClear(lane)) return true;

            int opposing = Network.ChicaneOpposingLane[lane.Id];
            var other = Network.Lanes[opposing];
            float entry = other.ChicaneCenter - Lane.ChicaneClearance;
            float exit = other.ChicaneCenter + Lane.ChicaneClearance;
            Driver approaching = null;
            foreach (var driver in occupancy[opposing])
            {
                float position = Station(driver, opposing);
                if (position > entry && position < exit) return true;
                if (position <= entry && position >= entry - 9) approaching = driver;
            }

            // Only the head of each approach can claim the shared section.
            // A lower-ID follower cannot yield on behalf of the vehicle ahead of it.
            return approaching != null && approaching.Id < car.Id &&
                (Network.Trips == null || ChicaneExitClear(other));
        }

        private bool ChicaneExitClear(Lane lane)
        {
            float exit = lane.ChicaneCenter + Lane.ChicaneClearance;
            foreach (var driver in occupancy[lane.Id])
            {
                float position = Station(driver, lane.Id);
                if (position >= exit && position < exit + CarLength + 3) return false;
            }
            return !obstructions[lane.Id].Any(item => item.End >= exit && item.Start < exit + CarLength + 3);
        }

        private static float Station(Driver car, int lane) =>
            car.PreviousLane == lane ? car.ObservedPreviousAlong : car.ObservedAlong;

        private int Ahead(int lane, float along)
        {
            var cars = occupancy[lane];
            int low = 0, high = cars.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (Station(cars[middle], lane) <= along) low = middle + 1;
                else high = middle;
            }
            return low;
        }

        private void Leader(Driver car, int lane, out float gap, out float speed, float station = float.NaN)
            => Leader(car, lane, out gap, out speed, out _, station);

        private void Leader(Driver car, int lane, out float gap, out float speed, out int blocker,
            float station = float.NaN, bool includePlayer = true)
        {
            gap = float.PositiveInfinity; speed = 0; blocker = -1;
            float along = float.IsNaN(station) ? Station(car, lane) : station;
            var cars = occupancy[lane];
            // Lane changes and connector completions can insert into the observed
            // ordering during this tick. Only use an exact, still-valid cursor.
            int slot = car.StationIndex;
            int next = float.IsNaN(station) && car.Lane == lane && slot < cars.Count && cars[slot] == car &&
                (slot + 1 == cars.Count || Station(cars[slot + 1], lane) > along) ? slot + 1 : Ahead(lane, along);
            while (next < cars.Count && IsFiltering(cars[next]) && cars[next].MergeYield != car) next++;
            if (next < cars.Count && !(lane == car.Lane && IsFiltering(car)))
            {
                var leader = cars[next];
                gap = Station(leader, lane) - along - PairLength(car, leader) - .65f;
                speed = leader.ObservedSpeed;
                blocker = leader.Id;
            }
            if (rollingBreak?.Officer == car && lane == car.Lane)
                SweepLeader(rollingBreak, ref gap, ref speed, ref blocker);
            var road = Network.Lanes[lane];
            if (road.Length - along < 100)
            {
                foreach (var crossing in crossings[road.To])
                {
                    if (crossing.Lane != lane || crossing.ConnectorT > 45) continue;
                    float distance = road.Length - along + crossing.ConnectorT - PairLength(car, crossing) - .65f;
                    if (distance >= gap) continue;
                    gap = distance;
                    speed = crossing.Speed;
                    blocker = crossing.Id;
                }
                if (lane == car.Lane && !car.InJunction && car.Next >= 0 && IsSurfaceJunction(road))
                {
                    float distanceToExit = road.Length - along + Network.Movement(lane, car.Next).Length;
                    Leader(car, car.Next, out float receivingGap, out float receivingSpeed,
                        out int receivingBlocker, -distanceToExit, includePlayer);
                    if (receivingGap < gap)
                    {
                        gap = receivingGap;
                        speed = receivingSpeed;
                        blocker = receivingBlocker;
                    }
                }
            }
            if (obstructions[lane].Count == 0) return;
            foreach (var obstacle in obstructions[lane])
            {
                if (obstacle.IsPlayer && (!includePlayer || IsFiltering(car) && ClearOfPlayer(car))) continue;
                if (obstacle.End < along - car.Length * .5f) continue;
                // A following car can overlap the rear clearance envelope before contact.
                if (obstacle.AlignedCenter is float center && center < along) continue;
                float distance = obstacle.Start - along - car.Length * .5f;
                if (distance >= gap) continue;
                gap = distance; speed = obstacle.Speed; blocker = -1;
            }
        }

        private float Acceleration(Driver car, int lane, float desired)
        {
            Leader(car, lane, out float gap, out float speed);
            return Follow(car, desired, gap, speed, MergeFollowingBlend(car, Network.Lanes[lane]));
        }

        private float Follow(Driver car, float desired, float gap, float leaderSpeed, float mergeBlend = 0,
            bool tightMerge = false)
        {
            float closing = car.Speed - leaderSpeed;
            var road = Network.Lanes[car.Lane].Class;
            float headway = car.Headway + car.ExtraHeadway + (road == RoadClass.Freeway ? .24f : road == RoadClass.Local ? -.09f : 0);
            bool surface = !Network.Lanes[car.Lane].Freeway && !Network.Lanes[car.Lane].Distributor &&
                !Network.IsFreewayPort(Network.Lanes[car.Lane].To) &&
                (road == RoadClass.Arterial || road == RoadClass.Collector || road == RoadClass.Local ||
                    IsSurfaceJunction(Network.Lanes[car.Lane]));
            if (surface) headway *= .9f;
            float standstillGap = surface ? .95f + .45f * car.FollowingGapVariation :
                2 + 1.25f * car.FollowingGapVariation;
            if (car.Rig != null) mergeBlend *= .4f;
            headway += ((tightMerge ? .32f : .65f) - headway) * mergeBlend;
            standstillGap += ((tightMerge ? .32f : 1.25f) - standstillGap) * mergeBlend;
            float targetGap = standstillGap +
                Math.Max(0, car.Speed * headway + car.Speed * closing / 5.5f);
            float ratio = car.Speed / Math.Max(1, desired);
            float proximity = targetGap / Math.Max(.25f, gap);
            float power = surface ? 2.7f : road == RoadClass.Freeway || road == RoadClass.Ramp ? 2.25f : 2f;
            if (car.Motorcycle) power *= 1.48f;
            if (car.Character?.Style == DrivingStyle.Aggressive || car.Character?.Style == DrivingStyle.Rider)
                power *= 1.21f;
            if (car.Kind == VehicleKind.Truck) power *= .64f;
            return Math.Clamp(power * (1 - ratio * ratio * ratio * ratio - proximity * proximity), car.Motorcycle ? -9 : -8, power);
        }

        // Let cars already alongside pass. Ask one follower with braking room
        // to ease off for one decision interval. The requester still has to
        // pass the unmodified front gap, rear gap and follower braking tests.
        private void RequestChangeGap(Driver car, int lane, float along, int index)
        {
            for (int i = index - 1; i >= 0; i--)
            {
                var follower = occupancy[lane][i];
                float stop = along - PairLength(car, follower) - (car.Rig == null ? 5 : 9);
                float room = stop - Station(follower, lane);
                if (room > 65) return;
                if (room < follower.Speed * Dt + follower.Speed * follower.Speed / 5) continue;
                if (follower.Lane != lane || follower.PreviousLane >= 0 || follower.Splitting ||
                    follower.SurfaceCommitted || follower.MergeYield != null ||
                    RailExclusion(lane, follower.Along, room)) return;
                if (follower.YieldForChangeUntil < Tick || stop < follower.YieldForChangeAt)
                    follower.YieldForChangeAt = stop;
                follower.YieldForChangeLane = lane;
                follower.YieldForChangeUntil = Tick + 11;
                return;
            }
        }

        private void TryLaneChange(Driver car, Lane lane, float desired, float current, int exitLane, bool bypass)
        {
            bool mandatory = exitLane >= 0;
            bool truckTurn = mandatory && car.Rig != null && Network.IsBreakwater && IsSurfaceJunction(lane);
            if (car.Rig != null && car.Speed < 5 && !truckTurn) return;
            if (car.Rig != null && Network.IsBreakwater && !mandatory &&
                (car.Speed < 8 || Tick - car.ChangeTick < 200)) return;
            float duration = (car.Rig == null ? LaneChangeTicks : FreightRig.MergeTicks + FreightRig.TailTicks) * Dt;
            // Queued drivers cannot reach cruising speed in one lane change.
            // Bound travel using current speed and acceleration, keeping the
            // same buffer as for a tractor preparing to turn.
            bool queuedMerge = truckTurn || (bypass && car.Rig == null);
            float clearance = queuedMerge ? (car.Speed + duration) * duration + FreightRig.Length :
                Math.Max(car.Speed, desired) * duration + 12;
            if (car.PreviousLane >= 0 || lane.Length - car.Along < clearance) return;
            if (RailExclusion(lane.Id, car.Along, lane.Speed * 1.2f * duration) ||
                SplitReserved(lane.Id, car.Along, clearance)) return;
            foreach (int id in Network.LaneChanges[lane.Id])
            {
                var other = Network.Lanes[id];
                if (!mandatory && car.Rig != null && lane.Freeway)
                {
                    if (other.Side < Network.Lanes[Network.OutsideLane[lane.Id]].Side - 1) continue;
                }
                else if (!mandatory && (other.Auxiliary || NoArterialExit(other))) continue;
                if (mandatory && Math.Abs(other.Side - Network.Lanes[exitLane].Side) >=
                    Math.Abs(lane.Side - Network.Lanes[exitLane].Side)) continue;
                if (!mandatory && Network.IsBreakwater && car.RouteIndex < car.Route.Length)
                {
                    if (Network.IsFreewayPort(lane.To))
                    {
                        int required = FreewayPreparation(car, other);
                        if (required >= 0 && required != other.Id) continue;
                    }
                    else if ((lane.Length - car.Along < 260 || car.Rig != null) &&
                        !Network.Feeds(other, Network.Lanes[car.Route[car.RouteIndex]])) continue;
                }
                var cars = occupancy[id];
                var position = lane.At(car.Along, out var heading);
                float along = other.Project(position, out var parallel);
                if (car.ScheduledTrip && drivingVisits.TryGetValue(car, out var visit) &&
                    visit.Goal?.Approach.Id == id && along + clearance > visit.Goal.EntryAlong) continue;
                if (RailExclusion(id, along, other.Speed * 1.2f * duration) ||
                    SplitReserved(id, along, clearance)) continue;
                if (!mandatory && IncidentRestricts(id, along)) continue;
                other.At(along, out var otherHeading);
                if (other.Length - along < clearance ||
                    Vector3.DistanceSquared(position, parallel) > lane.Width * lane.Width * 1.21f ||
                    Vector3.Dot(heading, otherHeading) < .98f) continue;
                int index = Ahead(id, along);
                if (mandatory && Network.IsBreakwater && IsSurfaceJunction(lane) &&
                    car.StoppedTicks >= 40 && car.StoppedTicks % 1000 < 900 &&
                    car.ObservedGap >= car.Length)
                    RequestChangeGap(car, id, along, index);
                float followerLoss = 0;
                if (index > 0)
                {
                    var follower = cars[index - 1];
                    float gap = along - Station(follower, id) - PairLength(car, follower);
                    float future = Follow(follower, other.Speed * follower.Desired, gap, car.Speed);
                    if (gap < (car.Rig == null ? 4 : 8) || future < (car.Rig == null ? -3 : -2)) continue;
                    followerLoss = Math.Max(0, Acceleration(follower, id, other.Speed * follower.Desired) - future);
                }
                Leader(car, id, out float frontGap, out float frontSpeed, along);
                if (frontGap < (car.Rig == null ? 8 + car.Speed * .35f : 12 + car.Speed * .65f)) continue;
                float incentive = car.IncentiveLane == id ? car.LaneIncentive : 0;
                // A queue visible ahead matters even before car-following forces braking.
                // Require a real advantage and retain the normal front/rear gap tests.
                if (!mandatory && Network.IsBreakwater && cars.Count + 2 < occupancy[lane.Id].Count)
                    incentive += Math.Clamp((speeds[id] - speeds[lane.Id]) * .12f, 0, 1);
                if (car.Character != null) incentive += PersonalIncentive(car, lane, other);
                // A stationary queue can have zero acceleration advantage.
                // Prefer a viable passing lane without relaxing either gap,
                // the player exclusion or signed exit preparation.
                if (bypass && !mandatory && (frontSpeed > 2 || frontGap > roadHold.Car.Along - car.Along))
                    incentive += 1.5f;
                if (!mandatory && incentive > 0)
                {
                    bool nearPlayer = false;
                    foreach (var footprint in obstructions[id])
                        if (footprint.IsPlayer && footprint.Start <= along + 15 &&
                            footprint.End >= along - Math.Max(35, 2.5f * footprint.Speed))
                            nearPlayer = true;
                    if (nearPlayer) continue;
                }
                if (!mandatory && Follow(car, desired, frontGap, frontSpeed) - current < .35f + car.Courtesy * followerLoss - incentive)
                    continue;
                car.PreviousLane = car.Lane;
                car.PreviousAlong = car.Along;
                car.ObservedPreviousAlong = car.ObservedAlong;
                car.ObservedAlong = car.Along = along;
                car.ChangeTick = Tick;
                LaneChangesStarted++;
                car.Lane = id;
                car.Next = -1;
                cars.Insert(index, car);
                car.Decision = mandatory ? "Preparing exit" : bypass ? "Passing stall" : "Overtaking";
                break;
            }
        }

        private float RetirementRange => Network.VisibilityDistance + 100;

        private bool CanFinish(Driver car, Lane lane) =>
            !denseCity || (!car.ScheduledTrip || !drivingVisits.ContainsKey(car)) && lane.To == car.Destination && (!lane.Freeway || Network.IsExternalDestination(lane.To)) &&
            (VisibilityCenter is not Vector3 center ||
                Vector3.DistanceSquared(center, lane.Points[^1]) > RetirementRange * RetirementRange);

        private PlayerRouting parkingRecovery;

        private void MaintainRoute(Driver car, Lane lane)
        {
            if (car.RouteIndex < car.Route.Length && lane.To != car.Destination &&
                ValidNext(lane, Network.Lanes[car.Route[car.RouteIndex]]))
                return;
            if (drivingVisits.TryGetValue(car,out var visit) && visit.Goal!=null)
            {
                if (visit.Goal.Approach.Id == lane.Id && car.Along <= visit.Goal.EntryAlong) return;
                // If a congestion diversion or missed turn led to the wrong face of a
                // block, circle to the reserved door rather than retiring at the node.
                var door=visit.Goal.Approach;
                if(lane.To!=door.From)
                {
                    int[] loop=TrafficRoute(lane.To,door.From,l =>
                        (l.From==lane.To && !Network.AllowsMovement(lane.Id,l.Id) ||
                         l.To==door.From && !Network.AllowsMovement(l.Id,door.Id))
                            ? float.PositiveInfinity : Cost(l));
                    if(loop.Length>0)
                    {
                        Array.Resize(ref loop,loop.Length+1);
                        loop[^1]=door.Id;
                        car.Route=loop;
                        car.RouteIndex=0;
                        car.Destination=door.To;
                        return;
                    }
                }
                if (lane.To==visit.Goal.Approach.From && Network.AllowsMovement(lane.Id,visit.Goal.Approach.Id))
                {
                    car.Route = new[]{visit.Goal.Approach.Id};
                    car.RouteIndex=0;
                    return;
                }
                // A one-way loop may have to revisit the same node from
                // the opposite side. Only the lane search can distinguish
                // those arrivals. Start at the mouth to pin our actual lane.
                parkingRecovery ??= new PlayerRouting(Network);
                parkingRecovery.Destination = new RouteDestination(visit.Goal.Name, door.To,
                    visit.Goal.Origin, visit.Goal);
                RouteQueries++;
                var pathToBay = parkingRecovery.Search(Observe(), lane.Id, lane.Length, -1, -1, null, null);
                if (pathToBay != null && pathToBay.Legs.Count > 1)
                {
                    car.Route = pathToBay.Legs.Skip(1).Select(leg => leg.EntryLane).ToArray();
                    car.RouteIndex = 0;
                    car.Destination = door.To;
                }
                return;
            }
            if (CanFinish(car, lane)) return;
            bool extending = lane.To == car.Destination;
            int destination = car.Destination;
            if (extending)
            {
                if (surfaceDestinations.Length == 0) return;
                destination = surfaceDestinations[random.Next(surfaceDestinations.Length)];
                if (destination == lane.To) return;
            }
            var path = TrafficRoute(lane.To, destination, Cost,
                Network.Outgoing[lane.To].Any(id => Network.Lanes[id].To != lane.From) ? lane.From : -1);
            // A visible trip cannot retire. At a fork whose other branch is a
            // cul-de-sac, a permitted return can be the only route out.
            if (path.Length == 0 && extending && Network.Trips != null && IsSurfaceJunction(lane))
            {
                var returning = TrafficRoute(lane.To, destination, Cost);
                if (returning.Length > 0 && Network.AllowsMovement(lane.Id, returning[0]))
                    path = returning;
            }
            if (path.Length == 0) return;
            car.Destination = destination;
            car.Route = path;
            car.RouteIndex = 0;
            if (extending) { ExtendedTrips++; car.TripGeneration++; }
            else RouteRepairs++;
        }

        private bool ValidNext(Lane lane, Lane next) =>
            next.From == lane.To && !(denseCity && lane.Freeway && next.Freeway && next.To == lane.From);

        // The outside lane of the westbound Bench approach ends at a left-only
        // junction. Avoid optional moves into it that would require merging back.
        private bool NoArterialExit(Lane lane) => Network.Trips != null &&
            lane.Class == RoadClass.Arterial && Network.LegalMovements[lane.Id].Length == 0;

        private int NextLane(Driver car, Lane lane)
        {
            if ((lane.To == car.Destination && (!car.ScheduledTrip || !drivingVisits.ContainsKey(car))) ||
                car.RouteIndex >= car.Route.Length) return -1;
            var candidate = Network.Lanes[car.Route[car.RouteIndex]];
            if (!ValidNext(lane, candidate)) return -1;
            if(car.ScheduledTrip && drivingVisits.TryGetValue(car,out var visit) &&
               visit.Goal?.Approach.From==lane.To && Network.AllowsMovement(lane.Id,visit.Goal.Approach.Id))
                return visit.Goal.Approach.Id;
            if (Network.IsFreewayPort(lane.To)) return FreewayNext(car, lane, candidate);
            if (Network.IsBreakwater && Network.Controls[lane.To] == Control.Roundabout)
                return RoundaboutNext(car, lane, candidate);
            if (Network.IsBreakwater)
            {
                int receiving = SurfaceReceiver(car, lane, candidate);
                if (receiving >= 0) return receiving;
                return lane.Length - car.Along > 40 ? -1 : RecoverMissedSurfaceTurn(car, lane);
            }
            // A long tractor turning into a multi-lane road needs a wider
            // receiving arc to keep its trailer clear of the opposing queue.
            // Retain protected approach assignments and through continuity.
            if (car.Rig != null && candidate.Class == RoadClass.Arterial &&
                Network.SignalThroughLane(lane,candidate) == null)
            {
                int outer = Network.OutsideLane[candidate.Id];
                if (Network.AllowsMovement(lane.Id,outer)) return outer;
            }
            if (Network.IsDualRampRightTurn(lane, candidate))
                return Network.DualRampReceivingLane(lane, candidate);
            var through = Network.SignalThroughLane(lane, candidate);
            if (through != null) return through.Id;
            if ((Network.HasArterialTurnLanes(lane) || Network.IsRampTurnLane(lane)) &&
                !Network.AllowsMovement(lane.Id, candidate.Id))
                return lane.Length - car.Along > 40 ? -1 : RecoverMissedSurfaceTurn(car, lane);
            if ((lane.Freeway || lane.Distributor && !candidate.Distributor) && !candidate.Freeway &&
                lane.Length - car.Along < 42 &&
                lane.Id != Network.FreewayLaneByRamp(lane, candidate))
            {
                foreach (int id in Network.Outgoing[lane.To])
                {
                    var continuation = Network.Lanes[id];
                    if (!continuation.Freeway || continuation.To == lane.From || continuation.Side != lane.Side)
                        continue;
                    var plan = TrafficRoute(continuation.To, car.Destination, Cost, lane.To);
                    if (plan.Length == 0 && continuation.To != car.Destination) continue;
                    car.Route = new[] { id }.Concat(plan).ToArray();
                    car.RouteIndex = 0;
                    car.Decision = "Missed exit, rerouting";
                    return id;
                }
            }
            if (!lane.Freeway && (candidate.Freeway || candidate.Distributor && !lane.Distributor))
                return Network.FreewayLaneByRamp(candidate, lane);
            if (Network.Trips != null && lane.Class == RoadClass.Ramp && Network.Controls[lane.To] == Control.Signal)
                return DiamondReceivingLane(candidate.Id);
            if (car.RouteIndex + 1 < car.Route.Length)
            {
                var exit = Network.Lanes[car.Route[car.RouteIndex + 1]];
                var pocket = Network.LaneForPocket(candidate, exit);
                if (pocket.LeftPocket || pocket != candidate) return pocket.Id;
            }
            foreach (int id in Network.Outgoing[candidate.From])
            {
                var parallel = Network.Lanes[id];
                if (parallel.Road == candidate.Road && parallel.To == candidate.To &&
                    parallel.Side == lane.Side && !NoArterialExit(parallel))
                    return id;
            }
            if (lane.Class == RoadClass.Freeway && candidate.Class == RoadClass.Freeway)
                return Network.OutsideLane[candidate.Id];
            return candidate.Id;
        }

        private int SurfaceReceiver(Driver car, Lane lane, Lane road)
        {
            int best = -1;
            float bestCost = float.PositiveInfinity;
            foreach (int id in Network.LegalMovements[lane.Id])
            {
                var next = Network.Lanes[id];
                if (next.Road != road.Road || next.To != road.To ||
                    car.ScheduledTrip && drivingVisits.TryGetValue(car, out var trip) &&
                    trip.Goal?.Approach.Road == road.Road && trip.Goal.Approach.To == road.To &&
                    trip.Goal.Approach.Id != id ||
                    car.Rig != null && !FreightTurnAllowed(lane, next)) continue;
                float cost = Cost(next) + (next.Side == lane.Side ? 0 : 1);
                if (!DownstreamClear(id)) cost += 10;
                if (car.RouteIndex + 1 < car.Route.Length &&
                    !Network.Feeds(next, Network.Lanes[car.Route[car.RouteIndex + 1]])) cost += 5;
                if (cost >= bestCost) continue;
                best = id;
                bestCost = cost;
            }
            return best;
        }

        private int RecoverMissedSurfaceTurn(Driver car, Lane lane)
        {
            foreach (int id in Network.LegalMovements[lane.Id])
            {
                var departure = Network.Lanes[id];
                if (departure.To == lane.From || Network.PlayerOnly(departure)) continue;
                bool freight = Network.IsBreakwater && car.Rig != null;
                if (freight && !FreightTurnAllowed(lane, departure)) continue;
                // Do not route straight back to the same impossible turn, e.g.
                // the near reversal from Cold Store onto Yard for a trailer.
                float RecoveryCost(Lane next) => next.Id == lane.Id ? float.PositiveInfinity :
                    freight ? FreightCost(next) : Cost(next);
                var continuation = TrafficRoute(departure.To, car.Destination, RecoveryCost, lane.To);
                // A missed turn at D4 leads to NorthFields. The only legal
                // continuation there turns back toward the interchange.
                if (continuation.Length == 0 && departure.To != car.Destination &&
                    Network.Trips != null && Network.Outgoing[departure.To].All(next =>
                        Network.Lanes[next].To == lane.To))
                    continuation = TrafficRoute(departure.To, car.Destination, freight ? FreightCost : Cost);
                if (continuation.Length == 0 && departure.To != car.Destination) continue;
                car.Route = new[] { id }.Concat(continuation).ToArray();
                car.RouteIndex = 0;
                car.Decision = "Missed turn, rerouting";
                RouteRepairs++;
                return id;
            }
            return -1;
        }

        private int DiamondReceivingLane(int preferred)
        {
            if (DownstreamClear(preferred)) return preferred;
            var road = Network.Lanes[preferred];
            if (road.Class != RoadClass.Arterial) return preferred;
            int nearest = preferred, difference = int.MaxValue;
            foreach (int id in Network.Outgoing[road.From])
            {
                var lane = Network.Lanes[id];
                int separation = Math.Abs(lane.Side - road.Side);
                if (lane.Road != road.Road || lane.To != road.To || separation >= difference || !DownstreamClear(id))
                    continue;
                nearest = id;
                difference = separation;
            }
            return nearest;
        }

        private void TryQueueDetour(Driver car, Lane lane)
        {
            if (Network.IsBreakwater && Network.Controls[lane.To] == Control.Priority &&
                RequiresStop(lane) && car.WaitTicks > 900 && car.Rig == null)
            {
                TryPriorityDetour(car, lane);
                return;
            }
            var path = TrafficRoute(lane.To, car.Destination, candidate =>
            {
                bool freight = Network.IsBreakwater && car.Rig != null;
                if (candidate.From != lane.To) return freight ? FreightCost(candidate) : Cost(candidate);
                if (freight && !FreightTurnAllowed(lane, candidate)) return float.PositiveInfinity;
                if (!Network.AllowsMovement(lane.Id, candidate.Id)) return float.PositiveInfinity;
                return candidate.To == lane.From || !DownstreamClear(candidate.Id)
                    ? float.PositiveInfinity : Cost(candidate);
            }, lane.From);
            if (path.Length == 0) return;
            car.Route = path;
            car.RouteIndex = 0;
            car.Next = NextLane(car, lane);
            car.Decision = "Taking an open cross street";
        }

        private int DemandSignalShift(int node)
        {
            int eastWest = 0, northSouth = 0;
            foreach (int id in Network.Incoming[node])
            {
                var lane = Network.Lanes[id];
                var cars = occupancy[id];
                int queued = 0;
                for (int i = cars.Count - 1; i >= 0 && lane.Length - Station(cars[i], id) < 135; i--)
                    if (cars[i].Speed < 2) queued++;
                if (node == Network.Trips?.RavineEast)
                {
                    if (MajorSignalApproach(lane)) eastWest = Math.Max(eastWest, queued);
                    else northSouth = Math.Max(northSouth, queued);
                }
                else if (MajorSignalApproach(lane)) eastWest += queued;
                else northSouth += queued;
            }
            return Math.Clamp((eastWest - northSouth) * 6, -110, 110);
        }

        // One protected approach at a time at the skew four-way. Two
        // arterial windows and two collector windows, each followed by
        // 1.6 s all-red. Splits latch only at the start of the full cycle.
        private const int RavineSlot = 400, RavineClear = 32;
        // West / Wash Exit 10 serves two ramp queues and the West through
        // lanes. Extend both greens without borrowing any clearance time.
        private int ExtraGreen(int node) => node == Network.Trips?.WashInterchange ? 160 : 0;
        public int SignalCycle(int node) => node == Network.Trips?.RavineEast ? 4 * RavineSlot : 960 + 2 * ExtraGreen(node);
        private int RavineGreen(Lane lane) => RavineSlot - RavineClear +
            (MajorSignalApproach(lane) ? signalShift[lane.To] : -signalShift[lane.To]);

        private readonly bool[] rampSignals;
        private readonly int[] signalOffsets;
        private int SignalPhase(int node) => (Tick + signalOffsets[node]) % SignalCycle(node);

        private bool MajorSignalApproach(Lane lane)
        {
            if (lane.To == Network.Trips?.RavineEast) return lane.Class == RoadClass.Arterial;
            if (rampSignals[lane.To] || Network.Trips is { } region && region.DiamondSignals.ContainsKey(lane.To))
                return lane.Class != RoadClass.Ramp;
            var direction = Network.Nodes[lane.To] - Network.Nodes[lane.From];
            return Math.Abs(direction.X) > Math.Abs(direction.Z);
        }

        // Exclusive end includes amber. Preserve the full all-red gap after it.
        private (int start, int end) SignalWindow(Lane lane, int shift)
        {
            if (lane.To == Network.Trips?.RavineEast)
            {
                int slot = Array.IndexOf(Network.Trips.RavineApproaches, lane.From);
                int offset = slot * RavineSlot + Math.Min(slot, 4 - slot) * shift;
                return (offset, offset + RavineSlot - RavineClear + (MajorSignalApproach(lane) ? shift : -shift));
            }
            int boundary = 460 + ExtraGreen(lane.To) + shift;
            return MajorSignalApproach(lane) ? (0, boundary) : (boundary + 31, SignalCycle(lane.To) - 40);
        }

        public SignalAspect SignalFor(Lane lane)
        {
            int phase = SignalPhase(lane.To);
            var (start, end) = SignalWindow(lane, signalShift[lane.To]);
            if (phase < start || phase >= end) return SignalAspect.Red;
            if (phase >= end - amberTicks[lane.To]) return SignalAspect.Amber;
            if (lane.To != Network.Trips?.RavineEast && phase - start < 50 &&
                protectedLeftPhase[lane.To, MajorSignalApproach(lane) ? 0 : 1])
                return protectedLeftApproach[lane.Id] ? SignalAspect.LeftArrow : SignalAspect.Red;
            return SignalAspect.Green;
        }

        public bool Green(Lane lane) => SignalFor(lane) == SignalAspect.Green;

        public bool SignalAllows(Lane lane, Lane exit) =>
            SignalFor(lane) switch
            {
                SignalAspect.Green => true,
                SignalAspect.LeftArrow => exit != null && Network.AllowsMovement(lane.Id, exit.Id) &&
                    Network.SignalLeftTurn(lane, exit),
                _ => false
            };

        private bool MergeCanClaim(Driver car, Lane lane)
        {
            if (PhysicalClearance(Network.Movement(lane.Id, car.Next), 0) < 6) return false;
            if (DownstreamClear(car.Next)) return true;
            // An aged approach can let an existing stream drain before the next open slot.
            // Return to normal admission periodically if its own receiving lane is blocked.
            return Network.Trips != null && car.WaitTicks >= 180 && (Tick + lane.To * 37) % 240 < 130;
        }

        private float PriorityScore(Driver car, Lane lane)
        {
            float left = lane.Length - car.Along;
            bool committed = Network.Controls[lane.To] == Control.Merge && left < StopSetback(lane) - .001f &&
                (Network.Trips == null || car.Speed >= .45f || left < 2);
            var control = Network.Controls[lane.To];
            if (denseCity && (control == Control.Stop || control == Control.Priority || control == Control.Roundabout))
                return car.WaitTicks - left + (HasRightOfWay(lane) ? 65 : 0);
            return car.WaitTicks + lane.Speed * 1.4f - left + (committed ? 1000000 : 0);
        }

        // Unsigned residential crossings have no marked stop bar. Keep the
        // front bumper about a metre behind the mouth when forced to wait.
        private float StopSetback(Lane lane) => Network.Controls[lane.To] == Control.Merge ? 7.5f :
            Network.Trips == null ? 2.25f : neighborhoodYield[lane.To] ? 3.25f : RegionalStopSetback;
        private float StopSetback(Lane lane, Driver car) => StopSetback(lane) +
            (car.Rig == null ? 0 : (car.Length - CarLength) * .5f);

        private string AdmissionBlock(Driver car, Lane lane)
        {
            if (IsSurfaceJunction(lane)) return SurfaceBlock(car, lane);
            if (BlockedJunctions.Contains(lane.To)) return "Junction blocked";
            if (Network.Controls[lane.To] == Control.Signal && !Green(lane) && !CanClearAmber(car, lane))
                return SignalFor(lane) == SignalAspect.Amber ? "Amber signal" : "Red signal";
            if (RequiresStop(lane) && car.WaitTicks < 16) return "Stop sign";
            if (!DownstreamClear(car.Next))
            {
                var target = occupancy[car.Next];
                if (target.Count > 0) car.BlockingId = target[0].Id;
                return target.Count > 0 ? "Downstream occupied" : "Downstream obstruction";
            }
            if (!HasPriority(car, lane)) return "Approach priority";
            if (crossings[lane.To].Exists(other => Network.MovementsConflict(
                lane.Id, car.Next, other.Lane, other.Next) &&
                (other.Lane != lane.Id || other.Next != car.Next || other.ConnectorT < CarLength + 7)))
                return "Connector reserved";
            if (PhysicalClearance(Network.Movement(lane.Id, car.Next), 0) < 6)
                return "Physical obstacle in connector";
            return Network.Controls[lane.To] == Control.Merge ? "Waiting for merge gap" : "Waiting for clear movement";
        }

        private bool HasPriority(Driver car, Lane lane)
        {
            var first = priority[lane.To];
            return first == null || first == car ||
                !Network.MovementsConflict(lane.Id, car.Next, first.Lane, first.Next);
        }

        private bool CanEnter(Driver car, Lane lane) => IsSurfaceJunction(lane)
            ? car.SurfaceCommitted
                ? !BlockedJunctions.Contains(lane.To) &&
                    PhysicalClearance(Network.Movement(lane.Id, car.Next), 0) >= 6
                : SurfaceBlock(car, lane) == ""
            : HasPriority(car, lane) && MovementAllowed(car, lane);

        private static bool TurnsLeft(Vector3 approach, Vector3 exit) =>
            approach.Z * exit.X - approach.X * exit.Z < -.2f * approach.Length() * exit.Length();

        public bool RequiresStop(Lane lane) => Network.RequiresStop(lane);
        private bool HasRightOfWay(Lane lane) => Network.ApproachHasPriority(lane);

        private bool MovementAllowed(Driver car, Lane lane)
        {
            if (BlockedJunctions.Contains(lane.To)) return false;
            if (Network.Controls[lane.To] == Control.Signal &&
                !SignalAllows(lane, Network.Lanes[car.Next]) && !CanClearAmber(car, lane)) return false;
            if (Network.Controls[lane.To] == Control.Merge)
            {
                // A vehicle beyond its hold line owns the approach until it
                // enters the connector. Other approaches cannot cross its nose.
                foreach (int id in Network.Incoming[lane.To])
                {
                    if (id == lane.Id || occupancy[id].Count == 0) continue;
                    var approach = Network.Lanes[id];
                    var committed = occupancy[id][occupancy[id].Count - 1];
                    if (committed.InJunction || committed.Lane != id || committed.Next < 0 ||
                        approach.Length - committed.Along >= StopSetback(approach) - .001f)
                        continue;
                    if (!Network.MovementsConflict(lane.Id, car.Next, id, committed.Next)) continue;
                    float ownLeft = lane.Length - car.Along;
                    float otherLeft = approach.Length - committed.Along;
                    if (Network.Trips != null && otherLeft >= 2 && committed.Speed < .45f &&
                        priority[lane.To] == car) continue;
                    if (ownLeft >= StopSetback(lane) - .001f ||
                        ownLeft > otherLeft + .001f ||
                        Math.Abs(ownLeft - otherLeft) <= .001f && car.Id > committed.Id)
                        return false;
                }
            }
            foreach (var crossing in crossings[lane.To])
            {
                if (crossing.Lane == lane.Id && crossing.Next == car.Next)
                {
                    if (crossing.ConnectorT < CarLength + 7) return false;
                    continue;
                }
                if (Network.MovementsConflict(lane.Id, car.Next, crossing.Lane, crossing.Next)) return false;
            }
            if (PhysicalClearance(Network.Movement(lane.Id, car.Next), 0) < 6) return false;
            return DownstreamClear(car.Next);
        }

        private bool DownstreamClear(int lane)
        {
            var target = occupancy[lane];
            float storage = CarLength + 4;
            if (Network.Trips != null && Network.Controls[Network.Lanes[lane].From] == Control.Signal)
                storage = CarLength * 2 + 4;
            if (target.Count > 0 && Station(target[0], lane) <= storage) return false;
            foreach (var obstruction in obstructions[lane])
                if (obstruction.End > -3 && obstruction.Start < CarLength + 5) return false;
            return true;
        }

        private static float RegionalConnectorSpeed(Lane approach, Lane exit) =>
            Math.Min(approach.Speed, exit.Speed);

        private void AdvanceConnector(Driver car)
        {
            var lane = Network.Lanes[car.Lane];
            var movement = Network.Movement(lane.Id, car.Next);
            if (Network.IsFreewayPort(lane.To))
            {
                AdvanceFreewayConnector(car, lane, movement);
                return;
            }
            if (IsSurfaceJunction(lane))
            {
                AdvanceSurfaceConnector(car, lane, movement);
                return;
            }
            float travelSpeed = Network.Controls[lane.To] == Control.Merge
                ? (Network.Trips != null ? RegionalConnectorSpeed(lane, Network.Lanes[car.Next]) :
                    movement.Freeway ? 21 : 13) : 8;
            var target = occupancy[car.Next];
            float exitSpace = target.Count == 0 ? float.PositiveInfinity : Station(target[0], car.Next);
            float hardExitSpace = exitSpace;
            foreach (var obstacle in obstructions[car.Next])
                if (obstacle.End > 0 && !(obstacle.AlignedCenter is float center && center < car.ConnectorT - movement.Length))
                {
                    exitSpace = Math.Min(exitSpace, obstacle.Start);
                    if (!obstacle.IsPlayer) hardExitSpace = Math.Min(hardExitSpace, obstacle.Start);
                }
            float remaining = movement.Length - car.ConnectorT;
            float limit = Math.Min(exitSpace + remaining - (target.Count == 0 ? car.Length : PairLength(car, target[0])) - 1,
                PhysicalClearance(movement, car.ConnectorT));
            float hardLimit = Math.Min(hardExitSpace + remaining - (target.Count == 0 ? car.Length : PairLength(car, target[0])) - 1,
                PhysicalClearance(movement, car.ConnectorT, includePlayer: false));
            foreach (var leading in crossings[lane.To])
                if (leading != car && leading.Lane == car.Lane && leading.Next == car.Next &&
                    leading.ConnectorT > car.ConnectorT)
                {
                    float gap = leading.ConnectorT - car.ConnectorT - PairLength(car, leading) - 1.6f;
                    limit = Math.Min(limit, gap);
                    hardLimit = Math.Min(hardLimit, gap);
                }
            float desired = BlockedJunctions.Contains(lane.To) ? 0 :
                Math.Min(travelSpeed, MathF.Sqrt(Math.Max(0, 2 * 4 * limit)));
            car.TargetSpeed = desired;
            car.Speed += Math.Clamp(desired - car.Speed, -Dt * 7, Dt * 3);
            if (BlockedJunctions.Contains(lane.To)) return;
            float progress = Math.Min(car.Speed * Dt, Math.Max(0, hardLimit));
            car.ConnectorT += progress;
            car.StoppedTicks = progress < .25f * Dt ? car.StoppedTicks + 1 : 0;
            car.StopReason = car.StoppedTicks == 0 ? "" : "Connector clearance";
            car.BlockingId = target.Count == 0 ? -1 : target[0].Id;
            if (car.ConnectorT < movement.Length) return;
            CompleteConnector(car, lane, 0);
        }

        private void CompleteConnector(Driver car, Lane lane, float overflow)
        {
            crossings[lane.To].Remove(car);
            car.InJunction = false;
            if (IsZipperMerge(lane.To, car.Next)) car.LastZipperExitTick = Tick;
            car.Lane = car.Next;
            car.RouteIndex++;
            car.Next = -1;
            car.Along = car.ObservedAlong = overflow;
            car.WaitTicks = 0;
            car.SurfaceStopTicks = 0;
            car.Decision = "Following";
            occupancy[car.Lane].Insert(0, car);
            CompletedMovements++;
        }

        private float PhysicalClearance(Lane movement, float station, bool includePlayer = true)
        {
            if (PhysicalFootprints.Count == 0) return float.PositiveInfinity;
            float room = float.PositiveInfinity;
            var current = movement.At(station, out var bearing);
            foreach (var body in PhysicalFootprints)
            {
                if (!includePlayer && body.IsPlayer) continue;
                if (Vector3.DistanceSquared(body.Position, current) > 100 * 100) continue;
                float projected = movement.Project(body.Position, out var nearest);
                Vector3 delta = body.Position - nearest;
                if (Math.Abs(delta.Y) > 2 || projected < station - .5f) continue;
                movement.At(projected, out var tangent);
                if (projected <= .05f && Vector3.Dot(delta, tangent) < -2.8f) continue;
                if (projected >= movement.Length - .05f && Vector3.Dot(delta, tangent) > 7) continue;
                var side = Vector3.Normalize(new Vector3(tangent.Z, 0, -tangent.X));
                float width = Math.Abs(Vector3.Dot(side, body.Heading)) * 2.1f + 1.95f;
                if (Math.Abs(Vector3.Dot(delta, side)) > width) continue;
                // A close follower on the connector cannot obstruct the car ahead.
                float forward = Vector3.Dot(body.Position - current, bearing);
                if (projected < station + .3f && (forward < -3.15f ||
                    forward < -.05f && Vector3.Dot(body.Heading, bearing) > .85f)) continue;
                room = Math.Min(room, projected - station - 4.9f);
            }
            return room;
        }

        public void Pose(Driver car, out Vector3 position, out Vector3 forward)
        {
            var lane = Network.Lanes[car.Lane];
            if (car.InJunction)
            {
                position = Network.Movement(car.Lane, car.Next).At(car.ConnectorT, out forward);
                return;
            }
            position = LanePose(lane, car.Along, car.LaneOffset + car.Evasion + car.PairTrim, out forward);
            if (car.EvasionSlope != 0)
                forward = Vector3.Normalize(forward + new Vector3(forward.Z, 0, -forward.X) * car.EvasionSlope);
            if (rollingBreak?.Officer == car) Sweep(rollingBreak, ref position, ref forward);
            if (car.Splitting) SplitPose(car, ref position, ref forward);
            if (car.PreviousLane < 0) return;
            var old = Network.Lanes[car.PreviousLane];
            var start = LanePose(old, car.PreviousAlong, car.LaneOffset + car.PairTrim, out var oldHeading);
            float durationTicks = car.Rig == null ? LaneChangeTicks : FreightRig.MergeTicks;
            float t = Math.Clamp((Tick - car.ChangeTick) / durationTicks, 0, 1);
            float ease = t * t * (3 - 2 * t);
            var direction = Vector3.Lerp(oldHeading, forward, ease) * Math.Max(2, car.Speed);
            direction += (position - start) * (6 * t * (1 - t) / (durationTicks * Dt));
            position = Vector3.Lerp(start, position, ease);
            forward = Vector3.Normalize(direction);
        }

        public Vector3 RejoinPose(Driver car, Lane lane, float along, out Vector3 forward) =>
            LanePose(lane, along, car.LaneOffset, out forward);

        private static Vector3 LanePose(Lane lane, float along, float offset, out Vector3 forward)
        {
            var position = lane.At(along, out forward);
            if (offset == 0) return position;
            // Use the lane center at both mouths, where the connector begins or ends.
            float taper = Math.Clamp(Math.Min(along, lane.Length - along) / 10, 0, 1);
            taper = taper * taper * (3 - 2 * taper);
            var right = Vector3.Normalize(new Vector3(forward.Z, 0, -forward.X));
            return position + right * (offset * taper);
        }

        public void Displace(Driver car)
        {
            if (car.InJunction) crossings[Network.Lanes[car.Lane].To].Remove(car);
            if (rollingBreak?.Officer == car) FinishBreak();
            if (car.Splitting) EndSplit(car);
            car.Evasion = car.EvasionTarget = car.EvasionSlope = 0;
            car.HeadOnResponse = null;
            car.PairTrim = car.PairGoal = car.PairSpeed = 0;
            car.Displaced = true;
            car.InJunction = false;
            car.Decision = "Incident";
            Incidents++;
        }

        public bool RejoinConnector(Driver car, float station, float speed)
        {
            int node = Network.Lanes[car.Lane].To;
            if (BlockedJunctions.Contains(node) || crossings[node].Any(other =>
                other.Lane == car.Lane && other.Next == car.Next
                    ? Math.Abs(other.ConnectorT - station) < PairLength(car, other) + 2
                    : Network.MovementsConflict(car.Lane, car.Next, other.Lane, other.Next)))
                return false;
            car.ConnectorT = station;
            car.Speed = speed;
            car.InJunction = true;
            car.JunctionTick = Tick;
            crossings[node].Add(car);
            CompleteRecovery(car);
            return true;
        }

        // Seek the closest legal stationary handoff on the same side of a crossing.
        // The incident controller must actually drive there before Rejoin can succeed.
        public float RecoveryStation(int laneId, float along)
        {
            along = Math.Min(along, Math.Max(0, Network.Lanes[laneId].Length - 1f));
            if (!RailExclusion(laneId, along, .05f) || Rail == null || railApproach[laneId] == null) return along;
            var approach = railApproach[laneId];
            var b = approach.Binding;
            return along < (b.Start + b.End) * .5f ? b.Stop - 3.4f : approach.Clear + 8.4f;
        }

        public bool Rejoin(Driver car, int laneId, float along, float speed, IReadOnlyList<Obstacle> currentObstacles)
        {
            var lane = Network.Lanes[laneId];
            if (RailExclusion(laneId, along, speed * speed / 8) || SplitReserved(laneId, along, 15)) return false;
            if (currentObstacles.Any(item => item.Lane == laneId && item.End > along - 3.1f && item.Start < along + 3.1f) ||
                occupancy[laneId].Any(other => Math.Abs(Station(other, laneId) - along) < PairLength(car, other) + .65f) ||
                along > lane.Length - .75f) return false;
            var path = lane.Freeway && denseCity
                ? TrafficRoute(lane.To, car.Destination, Cost, lane.From)
                : GetRoute(lane.To, car.Destination);
            if (path.Length == 0 && lane.To != car.Destination) return false;
            car.Lane = laneId; car.Along = along; car.Speed = speed;
            car.Route = path; car.RouteIndex = 0; car.Next = -1;
            car.InJunction = false; car.PreviousLane = -1;
            car.ObservedAlong = along;
            car.ObservedSpeed = speed;
            var cars = occupancy[laneId];
            cars.Insert(Ahead(laneId, along), car);
            CompleteRecovery(car);
            return true;
        }

        private void CompleteRecovery(Driver car)
        {
            car.Displaced = false;
            car.LastZipperExitTick = -1;
            car.WaitTicks = car.StoppedTicks = 0;
            car.SurfaceStopTicks = 0;
            car.SurfaceCommitted = false;
            car.BlockingId = -1;
            car.StopReason = "";
            car.Decision = "Recovered";
            Recoveries++;
        }

        private int[] GetRoute(int from, int to)
        {
            // Disperse busy OD refreshes across a ten-second window instead of
            // invalidating the entire city in the same frame.
            if (!routes.TryGetValue((from, to), out var route) ||
                Network.IsBreakwater && Tick >= routeExpiry[(from, to)])
            {
                routes[(from, to)] = route = TrafficRoute(from, to, Cost);
                if (Network.IsBreakwater)
                    routeExpiry[(from, to)] = Tick + 100 + (int)(unchecked((uint)(31 * from + 73 * to)) % 101);
            }
            return route;
        }

        private (int source, int destination) MorningTrip(RegionalTrips profile)
        {
            int Pick(int[] sites) => sites[random.Next(sites.Length)];
            int gate = random.Next(profile.Gateways.Length);
            var access = profile.Gateways[gate];
            var other = profile.Gateways[(gate + random.Next(1, profile.Gateways.Length)) % profile.Gateways.Length];
            double roll = random.NextDouble();
            // Airport returns, freight departures, and customers leaving shops
            // share the morning roads with the inbound commute. These are real
            // origin nodes, never mid-road injections once play has started.
            if (Network.IsBreakwater && BoostNode < 0)
            {
                if (roll < .12) return (Pick(profile.Shops), Pick(profile.Residential));
                if (roll < .22) return (Pick(profile.Employment), Pick(profile.Freight));
                if (roll < .30) return (Pick(profile.Freight), random.Next(2) == 0 ?
                    other.Outbound : Pick(profile.Employment));
                roll = (roll - .30) / .70;
            }
            if (BoostNode >= 0 && roll < .18) return (BoostNode, Pick(profile.Employment));
            if (roll < .23) return (access.Inbound, other.Outbound);
            if (roll < .39) return (access.Inbound, Pick(profile.Employment));
            if (roll < .53) return (random.Next(2) == 0 ? access.Inbound : Pick(profile.Residential),
                Pick(profile.Freight));
            if (roll < .60) return (Pick(profile.Employment), other.Outbound);
            if (roll < .60 + .33 * CorridorDemand) return (Pick(profile.Residential), Pick(profile.Employment));
            return (Pick(profile.Residential), random.Next(2) == 0 ? Pick(profile.Shops) : Pick(profile.Residential));
        }

        private void Spawn()
        {
            if (RequestFreight()) { SpawnFreight(); return; }
            int source, destination;
            if (Network.Trips is { } profile) (source, destination) = MorningTrip(profile);
            else
            {
                (source, destination) = LegacyTrip();
            }
            ApplyDemand(ref source, ref destination);
            if (denseCity && Network.Controls[destination] == Control.Merge) return;
            SpawnTrip(source, destination);
        }

        private (int source, int destination) LegacyTrip()
        {
            double concentration = denseCity
                ? CorridorDemand * Math.Clamp(1.05 - Target / 9500d, .58, 1) : CorridorDemand;
            bool corridor = random.NextDouble() < concentration;
            bool freeway = corridor && freewayNodes.Length > 1 && random.NextDouble() < .29;
            int source = BoostNode >= 0 && random.Next(4) == 0 ? BoostNode :
                freeway ? freewayNodes[random.Next(Math.Max(1, freewayNodes.Length / 2))] :
                corridor ? commuters[random.Next(commuters.Length)] : random.Next(Network.Nodes.Length);
            int destination = freeway ? freewayNodes[freewayNodes.Length / 2 + random.Next((freewayNodes.Length + 1) / 2)] :
                corridor ? workplaces[random.Next(workplaces.Length)] : random.Next(Network.Nodes.Length);
            if (corridor && random.NextDouble() < .19 && source != BoostNode)
                (destination, source) = (source, destination);
            if (freeway && freewayDestinations.Length > 0)
            {
                bool eastbound = Network.Nodes[destination].X >= Network.Nodes[source].X;
                destination = freewayDestinations.OrderBy(id => Network.Nodes[id].X * (eastbound ? -1 : 1)).First();
            }
            return (source, destination);
        }

        private readonly HashSet<int> spawnLanes = new();

        // A position on a short lane can fall in the swept end of a connector.
        // Check entry spacing and nearby pavement in 3-D before binding an ID.
        private bool ClearForArrival(Lane lane, float along)
        {
            if (along + 10 > lane.Length || lane.Length < 25) return false;
            foreach (var driver in occupancy[lane.Id])
            {
                float gap = along - Station(driver, lane.Id);
                if (gap > 0 && gap < 8 + driver.Speed + driver.Speed * driver.Speed / 7) return false;
            }
            foreach (var driver in crossings[lane.From])
                if (driver.Next == lane.Id && along < 8 + driver.Speed + driver.Speed * driver.Speed / 7)
                    return false;
            var center = lane.At(along, out _);
            Network.Nearby(center, 6, spawnLanes);
            foreach (int id in spawnLanes)
            {
                if (id == lane.Id || occupancy[id].Count == 0) continue;
                foreach (var other in occupancy[id])
                {
                    Pose(other, out var position, out _);
                    if (Vector3.DistanceSquared(center, position) < 5.5f * 5.5f) return false;
                }
            }
            return true;
        }

        private void SpawnTrip(int source, int destination, bool freight = false)
        {
            bool directed = !freight && demandBias?.Attempt == true;
            var route = freight ? FreightPath(source,destination) : directed ? demandBias.Route : GetRoute(source, destination);
            if (route.Length == 0) return;
            int index = InitialFill && Tick < 600 ? random.Next(route.Length) : 0;
            var lane = Network.Lanes[route[index]];
            var exits = Network.Outgoing[lane.From];
            int offset = random.Next(exits.Length);
            for (int i = 0; i < exits.Length; i++)
            {
                var alternative = Network.Lanes[exits[(i + offset) % exits.Length]];
                if (alternative.To != lane.To || alternative.Road != lane.Road) continue;
                if (freight && lane.Freeway && alternative.Side < Network.Lanes[Network.OutsideLane[lane.Id]].Side - 1)
                    continue;
                if (!freight && alternative.Auxiliary && (index + 1 >= route.Length ||
                    Network.Lanes[route[index + 1]].Freeway || Network.Trips.WeavingRoads.Contains(alternative.Road)))
                    continue;
                lane = alternative;
                break;
            }
            if (index + 1 < route.Length)
                lane = Network.LaneForPocket(lane, Network.Lanes[route[index + 1]]);
            float along = InitialFill && Tick < 600
                ? 10 + (float)random.NextDouble() * Math.Max(0, lane.Length - 60) : Network.IsBreakwater ? 20 : 7;
            if (freight && (along < 14 || along + 18 > lane.Length)) return;
            if (RailExclusion(lane.Id, along, freight ? 9 : 0) || SplitReserved(lane.Id, along, 15)) return;
            if (lane.ChicaneCenter >= 0 && Math.Abs(along - lane.ChicaneCenter) <= Lane.ChicaneClearance)
                return;
            if (directed && VisibilityCenter != null && !SpawnClear(lane, along)) return;
            if (!directed && Network.Trips != null && !InitialFill && VisibilityCenter is Vector3 observer &&
                Vector3.DistanceSquared(observer, lane.At(along, out _)) <= RetirementRange * RetirementRange) return;
            if (SpawnExclusion is Vector3 exclusive &&
                Vector3.DistanceSquared(exclusive, lane.At(along, out _)) < 45 * 45)
                return;
            foreach (var other in occupancy[lane.Id])
                if (Math.Abs(Station(other, lane.Id) - along) < (freight || other.Rig != null ? 23 : 14)) return;
            foreach (var item in obstructions[lane.Id])
                if (item.Start < along + 20 && item.End > along - 10) return;
            if (Network.IsBreakwater && !ClearForArrival(lane, along)) return;
            float desired = .85f + (float)random.NextDouble() * .28f;
            float spacing = (float)random.NextDouble();
            float courtesy = (float)random.NextDouble();
            var car = new Driver { Id = ++nextId, Lane = lane.Id, Destination = destination, ObservedAlong = along,
                Route = route, RouteIndex = index + 1, Along = along, Desired = desired,
                Headway = 1.03f + spacing * .75f, FollowingGapVariation = Network.Trips == null ? 0 : 2 * spacing - 1,
                Courtesy = courtesy, LaneOffset = Network.Trips == null ? 0 : .22f * (2 * courtesy - 1) };
            Drivers.Add(car);
            if (freight) AssignFreight(source,car,lane);
            else if (Fleet.Enabled && !NaturalDriver(car)) AssignVehicle(car);
            RecordDemandTrip(car, source);
            var cars = occupancy[car.Lane];
            cars.Insert(Ahead(car.Lane, along), car);
        }
    }
}
