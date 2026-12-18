using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class CrossingPower : DirectorPower
    {
        private readonly bool people;
        public CrossingPower(bool people) : base(people ? "pedestrians" : "animals",
            people ? "Late pedestrian" : "Animal crossing", "crossing", 12, 500, .85f) => this.people = people;
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ScheduleCrossing(people, c, out blocker);
    }

    // An actor waits at the far end between crossings. Cancelling never removes
    // an actor in traffic. The next crossing makes the reverse journey.
    public sealed class FootTraffic
    {
        public CrossingSite Site;
        public int Count, Serial, Side = 1, Started, Duration, Next, Scheduled;
        public float Speed;
        public bool Walking, Reserved, WalkSignal, Slow, Regular, Directed;
        internal int Window = -1, Delay;
        internal bool PriorGreen;
        public bool People => Site.Kind == CrossingKind.Pedestrian;
        public bool Deer => Site.Kind == CrossingKind.Deer;
        public float Start => People ? Site.HalfWidth + 1 : Deer ? Site.HalfWidth + 6 : 15;
        public float StopDistance => Deer ? 9 : 5.5f;
        public float Spacing => Site.Kind == CrossingKind.Herd ? 2.7f : 3.5f;
        private float[] delay, spread;
        private float trail;
        public float CrossingLength => 2 * Start + (Deer ? trail : (Count - 1) * Spacing);

        // Independent of the traffic random stream. Vary the running lines
        // and start times on each crossing, with enough room between animals.
        internal void FormPack(int seed)
        {
            var random = new Random(unchecked(seed * 739 + Site.Road * 431 + Serial));
            delay ??= new float[Count];
            spread ??= new float[Count];
            trail = 0;
            for (int i = 0; i < Count; i++)
            {
                int group = i / 3;
                float stagger = (float)random.NextDouble();
                delay[i] = group * 4.6f + 2 * stagger;
                spread[i] = (i % 3 - 1) * 2.55f + (float)random.NextDouble() * 1.3f - .65f;
                if ((group & 1) != 0) spread[i] *= -1;
                trail = Math.Max(trail, delay[i]);
            }
        }

        public float AlongRoad(int index) => spread?[index] ?? 0;
        public float Run(int index, float tick) => (tick - Started) * Speed * Traffic.Dt - (delay?[index] ?? 0);
        public float Offset(int index, float tick)
        {
            if (Deer) return Side * (Start - (Walking ? Math.Clamp(Run(index, tick), 0, 2 * Start) : 0));
            int order = Side > 0 ? index : Count - 1 - index;
            float from = Start + order * Spacing;
            if (!Walking) return Side * from;
            float distance = Math.Clamp((tick - Started) * Speed * Traffic.Dt, 0, 2 * Start + (Count - 1) * Spacing);
            return Side * (from - distance);
        }

        public bool Holding(int tick)
        {
            if (!Walking) return false;
            // A herd can be well inside the pasture while forming up. Release
            // the queue once the last animal clears, not at the far pen.
            float progress = (tick - Started) * Speed * Traffic.Dt;
            return progress <= CrossingLength - Start + Site.HalfWidth + 2;
        }

        public bool Occupied(int tick)
        {
            if (!Walking) return false;
            for (int i = 0; i < Count; i++)
                if (Math.Abs(Offset(i, tick)) <= Site.HalfWidth + 2) return true;
            return false;
        }
    }

    public sealed partial class Traffic
    {
        public readonly List<FootTraffic> Walkers = new();
        public float FarmRadius = CrossingLayout.DefaultRadius;
        public string CrossingReport = "Waiting for a safe crossing";
        public int FocusRoad = -1;
        public bool NaturalWalkers = true;

        public string CrossingStatus(FootTraffic w)
        {
            if (!w.Site.Eligible(FarmRadius))
                return w.People ? "No signal" : w.Site.Kind == CrossingKind.Herd ?
                    "Outside cattle radius" : "Inside cattle radius";
            if (w.Walking) return w.People ? (w.WalkSignal ? "Walk" : "Clearing") :
                w.Occupied(Tick) ? "On road" : "Approach or clearing";
            if (w.Reserved) return $"Reserved in {Math.Max(0, w.Scheduled - Tick) * Dt:F1}s";
            if (!NaturalWalkers) return "Natural events paused";
            if (Tick < w.Next) return $"Next in {(w.Next - Tick) * Dt:F1}s";
            return w.People ? "Wait for compatible signal and clear path" : "Wait for safe approach";
        }
        private Random walkerRandom;
        private FootTraffic[] walkerLanes;
        private float[] walkerStop;

        private void InitializeCrossings(int seed)
        {
            if (Network.Crosswalks == null) return;
            walkerRandom = new Random(seed ^ 0x112ad5);
            walkerLanes = new FootTraffic[Network.Lanes.Length];
            walkerStop = new float[walkerLanes.Length];
            FootTraffic regular = null;
            foreach (var site in Network.Crosswalks.Sites)
            {
                var w = new FootTraffic { Site = site, Next = walkerRandom.Next(100, 1600),
                    Count = site.Kind == CrossingKind.Herd ? walkerRandom.Next(4, 9) :
                        site.Kind == CrossingKind.Deer ? walkerRandom.Next(9, 12) : 1 };
                Walkers.Add(w);
                if (w.People && (regular == null ||
                    Vector3.DistanceSquared(site.Center, Network.Nodes[Network.Work]) <
                    Vector3.DistanceSquared(regular.Site.Center, Network.Nodes[Network.Work]))) regular = w;
                for (int i = 0; i < site.Lanes.Length; i++)
                {
                    int lane = site.Lanes[i];
                    walkerLanes[lane] = w;
                    walkerStop[lane] = site.Stations[i] - w.StopDistance;
                }
            }
            if (regular != null) regular.Regular = true;
        }

        private bool CrossingExclusion(int lane, float along, float advance) =>
            walkerLanes != null && walkerLanes[lane] is { Walking: true } crossing &&
            along + advance >= walkerStop[lane] - 4 && along <= walkerStop[lane] + 2 * crossing.StopDistance + 1;

        private float CrossingStop(Driver car, Lane lane) =>
            walkerLanes != null && walkerLanes[lane.Id] is { Walking: true } w && w.Holding(Tick) &&
            car.Along <= walkerStop[lane.Id] ? walkerStop[lane.Id] : float.PositiveInfinity;

        private bool CrossingBlocked(Driver car, Lane approach) =>
            walkerLanes != null && car.Next >= 0 && walkerLanes[car.Next] is { Walking: true } walk &&
            walk.Site.Node == approach.To;

        private bool ClearToStart(FootTraffic walk)
        {
            // Include riders on the verge, an off-road player and displaced
            // bodies. Lane projections alone miss a car cutting the corner.
            foreach (var body in PhysicalFootprints)
            {
                var delta = body.Position - walk.Site.Center;
                float across = Math.Clamp(Vector3.Dot(delta, walk.Site.Across), -walk.Start, walk.Start);
                float clearance = walk.Deer ? 7 : 3.5f;
                if (Vector3.DistanceSquared(walk.Site.Point(across), body.Position) < clearance * clearance) return false;
            }
            foreach (int id in walk.Site.Lanes)
            {
                float stop = walkerStop[id];
                var cars = occupancy[id];
                int first = Ahead(id, stop - 130);
                for (int i = first; i < cars.Count; i++)
                {
                    var car = cars[i];
                    float gap = stop - Station(car, id);
                    if (gap < -(walk.Deer ? 18 : 10)) break;
                    if (gap < car.Speed * car.Speed / 7 - .01f || car.SurfaceCommitted && gap < 1) return false;
                }
                foreach (var body in obstructions[id])
                    if (body.End >= stop - Math.Max(0, body.Speed) * Math.Max(0, body.Speed) / 6 &&
                        body.Start <= stop + (walk.Deer ? 18 : 10)) return false;
            }
            if (!walk.People) return true;
            int node = walk.Site.Node;
            foreach (var car in crossings[node])
                if (Network.Lanes[car.Next].Road == walk.Site.Road || Network.Lanes[car.Lane].Road == walk.Site.Road)
                    return false;
            foreach (int id in Network.Incoming[node])
                foreach (var car in occupancy[id])
                    if (car.SurfaceCommitted && car.Next >= 0 && Network.Lanes[car.Next].Road == walk.Site.Road)
                        return false;
            return true;
        }

        private void StepCrossings()
        {
            foreach (var w in Walkers)
            {
                if (w.Walking)
                {
                    if (Tick - w.Started < w.Duration)
                    {
                        // Flash clearance after the first two seconds. Nobody new
                        // may enter the crosswalk while this walker finishes.
                        w.WalkSignal = w.People && Tick - w.Started < 40 &&
                            Green(Network.Lanes[w.Site.WalkSignal]);
                        continue;
                    }
                    w.Walking = w.WalkSignal = false;
                    w.Side *= -1;
                    w.Next = Tick + walkerRandom.Next(950, 3800);
                    continue;
                }
                bool green = w.People && Green(Network.Lanes[w.Site.WalkSignal]);
                bool change = green && !w.PriorGreen;
                w.PriorGreen = green;
                if (change)
                {
                    w.Window = Tick;
                    w.Delay = w.Reserved || w.Regular ? 0 : walkerRandom.Next(0, 33);
                }
                if (!w.Reserved && !NaturalWalkers || Tick < (w.Reserved ? w.Scheduled : w.Next)) continue;
                if (!w.Site.Eligible(FarmRadius))
                {
                    CrossingReport = $"Road {w.Site.Road} rejected at cattle radius {FarmRadius:F0} m";
                    w.Next = Tick + 350;
                    continue;
                }
                if (w.People)
                {
                    if (!green || Tick != w.Window + w.Delay) continue;
                    var lane = Network.Lanes[w.Site.WalkSignal];
                    int left = SignalWindow(lane, signalShift[lane.To]).end - SignalPhase(lane.To);
                    // Leave an explicit clearance margin before all-red. A
                    // directed adjustment cannot speed the walker through.
                    if (left < 5 + 2 * w.Start / (1.02f * Dt)) continue;
                    bool conflict = false;
                    foreach (int id in w.Site.Lanes)
                        if (Network.Lanes[id].To == w.Site.Node && SignalFor(Network.Lanes[id]) != SignalAspect.Red)
                            conflict = true;
                    if (conflict) continue;
                }
                if (!ClearToStart(w)) continue;
                w.Directed = w.Reserved;
                w.Slow = w.People && (w.Reserved || w.Regular || walkerRandom.Next(3) == 0);
                w.Speed = w.People ? (w.Slow ? 1.02f : 1.5f + walkerRandom.Next(6) * .1f) :
                    w.Site.Kind == CrossingKind.Herd ? 1.25f + walkerRandom.Next(4) * .1f : 10 + walkerRandom.Next(4);
                if (w.Deer) w.FormPack(responseSeed);
                w.Duration = (int)Math.Ceiling(w.CrossingLength / (w.Speed * Dt));
                w.WalkSignal = w.People;
                w.Walking = true;
                w.Started = Tick;
                w.Serial++;
                CrossingReport = $"{(w.Reserved ? "Director" : "Natural")} {w.Site.Kind} x{w.Count} " +
                    $"road {w.Site.Road} at {Tick * Dt:F1}s for {w.Duration * Dt:F1}s";
                w.Reserved = false;
            }
        }

        private Vector3? CrossingObserver(DirectorContext c)
        {
            foreach (var body in PhysicalFootprints)
                if (body.IsPlayer) return body.Position;
            if (VisibilityCenter != null) return VisibilityCenter;
            return (uint)c.Lane < (uint)Network.Lanes.Length ? Network.Lanes[c.Lane].At(c.Along, out _) : null;
        }

        // A stopped observer can be past the gate or parked on the verge.
        // Use the real nearby site, never a stale GPS match or a synthetic ETA.
        private Intervention LocalCrossing(bool people, DirectorContext c, out string blocker)
        {
            const float range = 150;
            blocker = "No observer position";
            if (CrossingObserver(c) is not Vector3 eye) return null;
            FootTraffic nearest = null;
            float distance = float.PositiveInfinity;
            foreach (var walk in Walkers)
            {
                if (walk.People != people || FocusRoad >= 0 && FocusRoad != walk.Site.Road) continue;
                float gap = Vector3.Distance(walk.Site.Center, eye);
                if (gap >= distance) continue;
                distance = gap;
                nearest = walk;
            }
            blocker = FocusRoad >= 0 ? $"No matching site on road {FocusRoad}" : "No matching sites";
            if (nearest == null) return null;
            var w = nearest;
            string site = $"{w.Site.Kind} road {w.Site.Road}";
            if (distance > range) blocker = $"{site} {distance:F0}m away (limit {range}m)";
            else if (!w.Site.Eligible(FarmRadius)) blocker = $"{site} excluded at radius {FarmRadius:F0}m";
            else if (w.Walking) blocker = $"{site} already crossing";
            else if (w.Reserved) blocker = $"{site} already reserved";
            else if (w.Serial > 0 && Tick - w.Started <= w.Duration + 400)
                blocker = $"{site} recovering for {(w.Started + w.Duration + 401 - Tick) * Dt:F1}s";
            else if (!ClearToStart(w)) blocker = $"{site} path occupied or braking gap unsafe";
            else
            {
                blocker = null;
                int serial = w.Serial;
                var effect = new Intervention($"Road {w.Site.Road}", $"{site}, observer {distance:F0}m",
                    1400, null, () => w.Reserved = false)
                {
                    TargetLane = w.Site.Lanes[0], TargetAlong = w.Site.Stations[0],
                    Timeout = people ? SignalCycle(w.Site.Node) * 2 + 40 : 200,
                    Drained = () => !w.Walking, Effective = () => w.Occupied(Tick)
                };
                effect.Advance = frame =>
                {
                    if (w.Serial != serial)
                    {
                        if (!w.Directed) return EffectState.Failed;
                        effect.Detail = CrossingReportFor(w);
                        return w.Walking ? EffectState.Active : EffectState.Finished;
                    }
                    if (!w.Site.Eligible(FarmRadius) || FocusRoad >= 0 && FocusRoad != w.Site.Road ||
                        CrossingObserver(frame) is not Vector3 now || Vector3.Distance(now, w.Site.Center) > range)
                        return EffectState.Failed;
                    if (!w.Reserved) w.Scheduled = Tick + 1;
                    w.Reserved = true;
                    effect.Detail = !ClearToStart(w) ? $"{site} waiting for clearance" :
                        people ? $"{site} waiting for walk signal" : $"{site} ready";
                    return EffectState.Pending;
                };
                return effect;
            }
            return null;
        }

        internal Intervention ScheduleCrossing(bool people, DirectorContext c, out string blocker)
        {
            if (c.ManualRequest && c.Speed < 1.5f) return LocalCrossing(people, c, out blocker);
            blocker = people ? "No safe crosswalk ahead" : $"No rural gate or cover ahead (radius {FarmRadius:F0} m)";
            float seconds = 0;
            int lastRoad = -1;
            foreach (int id in c.Ahead)
            {
                var lane = Network.Lanes[id];
                if (lane.Road == lastRoad) continue;
                lastRoad = lane.Road;
                float along = id == c.Lane ? c.Along : 0;
                float speed = id == c.Lane ? Math.Max(lane.Speed, c.Speed) : lane.Speed;
                float arrival = seconds + (lane.Length - along) / speed;
                var w = walkerLanes?[id];
                if (w != null && (FocusRoad < 0 || FocusRoad == w.Site.Road) &&
                    w.People == people && !w.Reserved && !w.Walking && w.Site.Eligible(FarmRadius) &&
                    (w.Serial == 0 || Tick - w.Started > w.Duration + 400))
                {
                    float eta = seconds + (walkerStop[id] + w.StopDistance - along) / speed;
                    if (c.Corridor.TryArrival(id, walkerStop[id] + w.StopDistance, out var band))
                        eta = Math.Min(band.Likely, band.Fast + 4);
                    if (c.ManualRequest) blocker = $"Road {lane.Road} arrival {eta:F1}s outside 3-30s";
                    if (eta > 3 && eta < 30)
                    {
                        int serial = w.Serial;
                        float approach = people ? 5 : w.Deer ? 2.1f : 12;
                        int due = Tick + (int)(Math.Max(0, eta - approach) / Dt);
                        if (people)
                        {
                            var parallel = Network.Lanes[w.Site.WalkSignal];
                            int node = w.Site.Node;
                            var phase = SignalWindow(parallel, signalShift[node]);
                            int start = phase.start + (protectedLeftPhase[node, MajorSignalApproach(parallel) ? 0 : 1] ? 50 : 0);
                            int wait = start - SignalPhase(node);
                            if (wait <= 1) wait += SignalCycle(node);
                            // Reserve only real walk windows that overlap arrival.
                            if (wait * Dt > eta + 5 || wait * Dt + 2 * w.Start < eta - 2)
                            {
                                seconds = arrival;
                                blocker = $"Road {lane.Road} walk in {wait * Dt:F1}s misses arrival {eta:F1}s";
                                continue;
                            }
                            due = Tick + wait - 1;
                        }
                        var effect = new Intervention($"Road {lane.Road}", $"{w.Site.Kind} arrival {eta:F1}s",
                            1400, null, () => w.Reserved = false)
                        {
                            Timeout = due - Tick + (people ? 320 : 85), Drained = () => !w.Walking,
                            TargetLane = id, TargetAlong = walkerStop[id] + w.StopDistance,
                            Effective = () => w.Occupied(Tick)
                        };
                        effect.Advance = context =>
                        {
                            if (w.Serial != serial)
                            {
                                if (!w.Directed) return EffectState.Failed;
                                effect.Detail = CrossingReportFor(w);
                                return w.Walking ? EffectState.Active : EffectState.Finished;
                            }
                            if (!w.Site.Eligible(FarmRadius) ||
                                context.Corridor.Confirmed && !context.Corridor.Contains(id) ||
                                context.Lane == id && context.Along > walkerStop[id] + w.StopDistance) return EffectState.Failed;
                            if (context.Lane < 0 || context.Ahead.Length == 0)
                            {
                                w.Reserved = false;
                                return EffectState.Pending;
                            }
                            w.Reserved = true;
                            w.Scheduled = due;
                            return EffectState.Pending;
                        };
                        blocker = null;
                        return effect;
                    }
                }
                seconds = arrival;
                if (seconds > 32) break;
            }
            return null;
        }

        private static string CrossingReportFor(FootTraffic w) =>
            $"{w.Site.Kind} x{w.Count} at {w.Started * Dt:F1}s for {w.Duration * Dt:F1}s";
    }
}
