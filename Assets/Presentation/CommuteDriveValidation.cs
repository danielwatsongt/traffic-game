
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    // Opt-in standalone validation. Every maneuver is produced by steering, braking and throttle.
    internal sealed class CommuteDriveValidation
    {
        private readonly RoadNetwork graph;
        private readonly Traffic traffic;
        private readonly bool ignoreLights = Environment.GetCommandLineArgs().Contains("-commute-ignore-lights");
        private readonly PlayerCar car;
        private readonly CommuteRun run;
        private readonly int choice;
        private readonly string captures;
        private readonly Action<string> renderCapture;
        private readonly List<Station> path = new();
        private readonly HashSet<string> photographed = new();
        private readonly RaycastHit[] obstacles = new RaycastHit[24];
        private int at, screenshotDelay, sequence;
        private Vector3 previous;
        private float meters, stalled, elapsed, maxDeviation, grassSeconds;
        private float nextLog = 35;
        private bool cameraToggle, mapToggle, recoveryChecked;
        private int initialMovements;
        private float nextSequence;
        private readonly bool curbExercise;
        private bool secondLap, finished;
        private float curbOffset;
        private float completedAt;
        private float furthestStation, lastStationProgress;
        private readonly Collider[] recoveryContacts = new Collider[16];
        private float backingUntil, holdAfterBacking, lastBacking = -30;
        private int reversingManeuvers;
        private int exitCode;
        private readonly int requestedRate;
        private readonly bool manual;
        private readonly float timeLimit, stallLimit;
        private int physicsSteps, lotEntrance = -1, selectedBay = -1;
        private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        public bool Finished => finished;

        private readonly struct Station
        {
            public readonly Vector3 Position;
            public readonly float Distance, Speed;
            public readonly Lane Lane;
            public readonly bool Crossing;
            public Station(Vector3 position, float distance, Lane lane, bool crossing, float speed)
            {
                Position = position; Distance = distance; Lane = lane; Crossing = crossing; Speed = speed;
            }
        }

        private readonly int[] fixedRoute;
        private readonly CityGeometry world;

        public CommuteDriveValidation(RoadNetwork graph, Traffic traffic, PlayerCar car, CommuteRun run,
            int choice, string captures, bool curbExercise, Action<string> renderCapture, int requestedRate, bool manual,
            float timeLimit, float stallLimit, CityGeometry world, int[] fixedRoute = null)
        {
            this.world = world;
            this.fixedRoute = fixedRoute;
            this.graph = graph; this.traffic = traffic; this.car = car; this.run = run;
            this.choice = choice; this.captures = captures; this.curbExercise = curbExercise;
            this.renderCapture = renderCapture;
            this.requestedRate = requestedRate; this.manual = manual;
            this.timeLimit = timeLimit; this.stallLimit = stallLimit;
            if (!string.IsNullOrEmpty(captures)) Directory.CreateDirectory(captures);
            previous = car.Body.position;
            car.Scripted = true;
            initialMovements = traffic.CompletedMovements;
        }

        private void Add(Vector3 point, Lane lane, bool crossing, float target)
        {
            float step = path.Count == 0 ? 0 : Vector3.Distance(point, path[path.Count - 1].Position);
            if (path.Count > 0 && step < .025f) return;
            float distance = step + (path.Count == 0 ? 0 : path[path.Count - 1].Distance);
            path.Add(new Station(point, distance, lane, crossing, target));
        }

        private void Build(Navigation gps)
        {
            int incoming = fixedRoute?[0] ?? gps.MatchedLane;
            var first = graph.Lanes[incoming];
            var position = CityGeometry.Numeric(car.Body.position);
            float along = first.Project(position, out _);
            if (!curbExercise)
                Add(CityGeometry.Unity(first.At(along, out _)), first, false, first.Speed);
            else
            {
                int parallel = 0;
                foreach (int id in graph.Outgoing[first.From])
                    if (graph.Lanes[id].Road == first.Road) parallel++;
                curbOffset = (parallel - first.Side - .5f) * first.Width + 1.15f + 2.45f + 1.4f;
                int transition = 12;
                for (int candidate = 12; candidate <= 96; candidate += 6)
                {
                    bool clear = true;
                    for (int measure = candidate; measure <= candidate + 62 && clear; measure += 2)
                    {
                        var sample = CurbPoint(first, along, measure, candidate);
                        clear = !Physics.CheckSphere(sample + Vector3.up * .6f, 1.12f,
                            ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
                    }
                    if (!clear) continue;
                    transition = candidate;
                    break;
                }
                for (int distance = 0; distance <= 194; distance += 2)
                    Add(CurbPoint(first, along, distance, transition), first, false, 6.5f);
                return;
            }
            if (fixedRoute == null)
            {
                BuildPlannedRoute(gps.Plans[choice]);
                Debug.Log($"DRIVE start route={choice} target={traffic.Target} routeMeters={path[path.Count - 1].Distance:F0} " +
                    $"roads={string.Join(",", gps.Routes[choice])}");
                return;
            }

            foreach (var point in first.Points)
            {
                if (first.Project(point, out _) > along + .15f)
                    Add(CityGeometry.Unity(point), first, false, first.Speed);
            }
            var route = fixedRoute.Skip(1).ToArray();
            foreach (int id in route)
            {
                var lane = graph.Lanes[id];
                var movement = graph.Movement(incoming, id);
                var prior = graph.Lanes[incoming];
                foreach (var point in movement.Points)
                    Add(CityGeometry.Unity(point), prior, true,
                        movement.Freeway ? 18 : graph.Controls[prior.To] == Control.Merge ? 8 : 9);
                if (id == route[^1])
                {
                    float endpoint = Mathf.Min(lane.Length - 4, 125);
                    foreach (var point in lane.Points)
                    {
                        if (lane.Project(point, out _) >= endpoint) break;
                        Add(CityGeometry.Unity(point), lane, false, lane.Speed);
                    }
                    Add(CityGeometry.Unity(lane.At(endpoint, out _)), lane, false, 4);
                }
                else
                    foreach (var point in lane.Points)
                        Add(CityGeometry.Unity(point), lane, false, lane.Speed);
                incoming = id;
            }

            Debug.Log($"DRIVE start route={choice} target={traffic.Target} routeMeters={path[path.Count - 1].Distance:F0} " +
                $"roads={string.Join(",", route)}");
        }

        private void BuildPlannedRoute(PlayerRoute plan)
        {
            Lane previous = null;
            for (int i = 0; i < plan.Legs.Count; i++)
            {
                var leg = plan.Legs[i];
                var lane = graph.Lanes[leg.EntryLane];
                if (previous != null)
                {
                    var connector = graph.Movement(previous.Id, lane.Id);
                    foreach (var point in connector.Points)
                        Add(CityGeometry.Unity(point), previous, true,
                            connector.Freeway ? 18 : graph.Controls[previous.To] == Control.Merge ? 8 : 9);
                }
                float along = i == 0 ? plan.StartAlong : 0;
                foreach (var change in leg.LaneChanges)
                {
                    AddLaneSegment(lane, along, change.StartAlong);
                    var next = graph.Lanes[change.ToLane];
                    float targetStart = next.Project(lane.At(change.StartAlong, out _), out _);
                    for (int sample = 1; sample <= 10; sample++)
                    {
                        float t = sample / 10f;
                        var from = lane.At(Mathf.Lerp(change.StartAlong, change.EndAlong, t), out _);
                        var to = next.At(Mathf.Lerp(targetStart, change.TargetAlong, t), out _);
                        var point = Vector3.Lerp(CityGeometry.Unity(from), CityGeometry.Unity(to), Mathf.SmoothStep(0, 1, t));
                        Add(point, t < .5f ? lane : next, false, Mathf.Min(lane.Speed, next.Speed));
                    }
                    lane = next;
                    along = change.TargetAlong;
                }
                if (i == plan.Legs.Count - 1 && traffic.Lot is { } lot)
                {
                    var site = lot.Site;
                    var entry = site.Approach;
                    bool opposite = lane.Road == entry.Road;
                    if (!opposite)
                    {
                        AddLaneSegment(lane, along, lane.Length);
                        var link = graph.Movement(lane.Id, entry.Id);
                        foreach (var point in link.Points) Add(CityGeometry.Unity(point), lane, true, 6);
                        lane = entry;
                        along = 0;
                    }
                    float turn = lane.Project(site.Origin, out _);
                    AddLaneSegment(lane, along, turn - 7);
                    float side = opposite ? 1 : -1;
                    float z = opposite ? -lane.Width : 0;
                    for (int j = 0; j <= 16; j++)
                    {
                        float t = j * Mathf.PI / 32;
                        Add(CityGeometry.Unity(site.World(side * 7 * (1 - Mathf.Sin(t)), z + 7 * (1 - Mathf.Cos(t)))), lane, true, 3.8f);
                    }
                    for (int j = 8; j <= 20; j++) Add(CityGeometry.Unity(site.World(0, j)), lane, true, 3);
                    lotEntrance = path.Count - 1;
                    return;
                }
                AddLaneSegment(lane, along, lane.Length);
                previous = lane;
            }
            Add(CityGeometry.Unity(graph.Nodes[graph.Work]), previous, true, 4);
        }

        private void AddLaneSegment(Lane lane, float start, float end)
        {
            for (int i = 1; i < lane.Points.Length && lane.Distances[i] < end; i++)
                if (lane.Distances[i] > start) Add(CityGeometry.Unity(lane.Points[i]), lane, false, lane.Speed);
            Add(CityGeometry.Unity(lane.At(end, out _)), lane, false, lane.Speed);
        }

        private Vector3 CurbPoint(Lane lane, float along, float travel, int transition)
        {
            var position = CityGeometry.Unity(lane.At(along + travel, out var heading));
            float t = Mathf.Clamp01(Mathf.Min(travel - transition, transition + 60 - travel) / 15);
            position += Vector3.Cross(Vector3.up, CityGeometry.Unity(heading)).normalized *
                Mathf.SmoothStep(0, curbOffset, t);
            if (t > .6f) position.y = world.GroundAt(position.x, position.z);
            return position;
        }

        private void FindBay()
        {
            var lot = traffic.Lot;
            if (lotEntrance < 0 || !lot.Exposed || lot.Player.Y < 16) return;
            // Choose at the aisle rather than the driveway. A rival already
            // manoeuvring through it can take the last slot before we arrive.
            if (selectedBay >= 0)
            {
                if (lot.Occupants[selectedBay] == 0 || lot.Player.Y > 27) return;
                Debug.Log($"DRIVE lost bay={selectedBay + 1} at {lot.Player} t={elapsed:F1}");
                selectedBay = -1;
                path.RemoveRange(lotEntrance + 1, path.Count - lotEntrance - 1);
                at = Mathf.Min(at, lotEntrance - 1);
            }
            if (lot.Moving != null && lot.Phase != LotPhase.Leaving && lot.Player.Y < 20) return;
            int bay = -1;
            for (int i = 0; i < lot.Site.Capacity; i++)
            {
                if (lot.Occupants[i] != 0 || lot.Site.BayX(i) < lot.Player.X + 5.5f) continue;
                if (lot.Reservation == i && lot.Moving != null && lot.Moving.Position.X > lot.Player.X - 3) continue;
                bay = i;
                break;
            }
            if (bay < 0) return;
            selectedBay = bay;
            float x = lot.Site.BayX(bay);
            void Point(float a, float b) => Add(CityGeometry.Unity(lot.Site.World(a, b)), path[lotEntrance].Lane, true, 2.6f);
            for (int j = 1; j <= 16; j++)
            {
                float t = j * Mathf.PI / 32;
                Point(6 * (1 - Mathf.Cos(t)), 20 + 6 * Mathf.Sin(t));
            }
            for (int j = 7; j < x - 6; j++) Point(j, Workplace.Aisle);
            for (int j = 0; j <= 16; j++)
            {
                float t = j * Mathf.PI / 32;
                Point(x - 6 + 6 * Mathf.Sin(t), 32 - 6 * Mathf.Cos(t));
            }
            Point(x, 33); Point(x, 34); Point(x, Workplace.Row);
            Debug.Log($"DRIVE lot bay={bay + 1} t={elapsed:F2} phase={lot.Phase} available={lot.Available}");
        }

        public void Step(Navigation gps, Action<bool> map, Func<bool> recover, float dt)
        {
            if (finished) return;
            physicsSteps++;
            if (path.Count == 0)
            {
                car.DriveForSmokeTest(0, 1, 0);
                if (fixedRoute == null && (gps.MatchedLane < 0 || gps.Plans[choice] == null)) return;
                Build(gps);
            }

            FindBay();
            elapsed += dt;
            if (car.TiresOnGrass >= 2) grassSeconds += dt;
            var position = car.Body.position;
            meters += Vector3.Distance(previous, position);
            previous = position;

            float close = float.PositiveInfinity;
            float station = path[at].Distance;
            int nearest = at;
            bool backing = elapsed < backingUntil;
            for (int i = Mathf.Max(0, at - (backing ? 14 : 2)); i < Mathf.Min(path.Count - 1, at + 34); i++)
            {
                Vector3 a = path[i].Position, b = path[i + 1].Position;
                var span = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(position - a, span) / span.sqrMagnitude);
                float square = (position - a - span * t).sqrMagnitude;
                if (square >= close) continue;
                nearest = i;
                close = square;
                station = Mathf.Lerp(path[i].Distance, path[i + 1].Distance, t);
            }
            at = backing ? nearest : Mathf.Max(at, nearest);
            maxDeviation = Mathf.Max(maxDeviation, Mathf.Sqrt(close));
            var current = path[at];
            float remaining = path[path.Count - 1].Distance - station;
            if (((curbExercise || fixedRoute != null) && remaining < 3 && car.Speed < 2.3f) || run.Arrival >= 0)
            {
                car.DriveForSmokeTest(0, 1, 0);
                float penaltyStart = run.Elapsed;
                if (curbExercise && !recoveryChecked)
                {
                    recoveryChecked = true;
                    bool upright = recover();
                    Debug.Log($"DRIVE recovery={upright} penalty={run.Elapsed - penaltyStart:F1} " +
                        $"grassSeconds={grassSeconds:F1}");
                    if (!upright || grassSeconds < .7f || car.TiresOnGrass > 1)
                    {
                        Finish(false);
                        return;
                    }
                }
                Capture("arrival");
                Finish(true);
                return;
            }

            if (car.Speed < .65f) stalled += dt;
            else stalled = 0;
            if (station > furthestStation + 2)
            {
                furthestStation = station;
                lastStationProgress = elapsed;
            }
            bool noProgress = elapsed - lastStationProgress > stallLimit;
            if (elapsed > timeLimit || noProgress || Mathf.Sqrt(close) > 35)
            {
                string reason = elapsed > timeLimit ? "time-limit" : noProgress ? "no route progress" : "off-path";
                foreach (var nearby in traffic.Drivers)
                {
                    traffic.Pose(nearby, out var near, out _);
                    if (Vector3.Distance(position, CityGeometry.Unity(near)) > 20) continue;
                    Debug.Log($"DRIVE nearby id={nearby.Id} lane={nearby.Lane} next={nearby.Next} " +
                        $"station={nearby.Along:F1} crossing={nearby.InJunction} speed={nearby.Speed:F1} " +
                        $"wait={nearby.WaitTicks} decision={nearby.Decision} stopped={nearby.StoppedTicks * Traffic.Dt:F1} " +
                        $"reason={nearby.StopReason} blocker={nearby.BlockingId}");
                }
                foreach (var collider in Physics.OverlapSphere(position, 3, ~PlayerCar.GroundLayers))
                    if (collider.attachedRigidbody != car.Body)
                        Debug.Log($"DRIVE contact-near {collider.name} pos={collider.transform.position:F1} " +
                            $"kinematic={collider.attachedRigidbody?.isKinematic}");
                Debug.LogError($"DRIVE blocked at lane={current.Lane.Id} station={station:F1} offset={Mathf.Sqrt(close):F1} " +
                    $"position={position:F2} ground={position.y:F1} speed={car.Speed:F1} reason={reason} guidance={gps.Guidance(choice)}");
                var nose = position + car.Body.rotation * Vector3.forward * 2;
                var side = car.Body.rotation * Vector3.right;
                foreach (int wheelSide in new[] { -1, 0, 1 })
                {
                    var probe = nose + side * (wheelSide * .85f);
                    if (Physics.Raycast(probe + Vector3.up * 3f, Vector3.down, out var hit, 6,
                        PlayerCar.GroundLayers))
                        Debug.Log($"DRIVE support side={wheelSide} hit={hit.collider.name} y={hit.point.y:F2} normal={hit.normal:F2}");
                }
                Capture("blocked");
                Finish(false);
                return;
            }

            Vector3 course = path[Mathf.Min(path.Count - 1, at + 1)].Position - current.Position;
            bool inLot = lotEntrance >= 0 && at >= lotEntrance - 13;
            if (!inLot && !curbExercise && CanDriveOut(position, course, Mathf.Sqrt(close))) return;
            if (inLot && elapsed >= nextLog)
            {
                var lot = traffic.Lot;
                Debug.Log($"DRIVE parking t={elapsed:F1} local={lot.Player} heading={lot.Heading} " +
                    $"target={selectedBay + 1} held={lot.Held:F2} free={lot.Available} " +
                    $"mode={lot.Active} phase={lot.Phase} intent={lot.Reservation + 1} " +
                    $"car={lot.Moving?.Position} waiting={lot.WaitTicks}");
            }
            float lookAhead = inLot ? 2.6f : curbExercise ? 5.5f : current.Crossing
                ? Mathf.Clamp(3.2f + car.Speed * .43f, 3.8f, 10)
                : Mathf.Clamp(5 + car.Speed * .60f, 5, 20);
            int look = at + 1;
            while (look < path.Count - 1 && path[look].Distance < station + lookAhead) look++;
            Vector3 target = path[look].Position;
            Vector3 local = Quaternion.Inverse(car.Body.rotation) * (target - position);
            float request = Mathf.Atan2(2 * 2.58f * local.x, Mathf.Max(6, local.x * local.x + local.z * local.z));
            var tune = car.Settings;
            float physicalLimit = Mathf.Lerp(tune.Steering, tune.FastSteering, Mathf.Clamp01(car.Speed / 28));
            float steer = Mathf.Clamp(request * Mathf.Rad2Deg / physicalLimit, -1, 1);
            float desired = Mathf.Min(current.Speed * .90f, curbExercise ? 7 : 25);
            for (int i = at + 1; i < path.Count && path[i].Distance - station < 48; i++)
            {
                float ahead = Mathf.Max(0, path[i].Distance - station - 3);
                desired = Mathf.Min(desired, Mathf.Sqrt(path[i].Speed * path[i].Speed + 2 * 3.0f * ahead));
            }
            desired *= Mathf.Lerp(1, .50f, Mathf.Abs(steer) * Mathf.Abs(steer));
            desired = Mathf.Min(desired, Mathf.Sqrt(Mathf.Max(0, remaining - (inLot ? .28f : 1)) * 5));

            if (!curbExercise && !current.Crossing)
            {
                var lane = current.Lane;
                float left = lane.Length - lane.Project(CityGeometry.Numeric(position), out _);
                if (!ignoreLights && left > 3.8f && left < 90 && graph.Controls[lane.To] == Control.Signal)
                {
                    int next = at + 1;
                    while (next < path.Count && path[next].Lane == lane) next++;
                    var exit = next < path.Count ? path[next].Lane : null;
                    if (!traffic.SignalAllows(lane, exit))
                        desired = Mathf.Min(desired, Mathf.Sqrt(Mathf.Max(0, left - 4.2f) * 5.6f));
                }
            }

            var front = car.Body.rotation * Vector3.forward;
            float reach = Mathf.Clamp(car.Speed * 1.75f + 5, 6, 47);
            int hits = Physics.SphereCastNonAlloc(position + front * 2.18f + Vector3.up * .39f,
                .50f, front, obstacles, reach, ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
                if (obstacles[i].rigidbody != car.Body && obstacles[i].rigidbody != null)
                    desired = Mathf.Min(desired, Mathf.Sqrt(Mathf.Max(0, obstacles[i].distance - (inLot ? .45f : 4.5f)) * 4.8f));

            if (!curbExercise && traffic.Active > 0)
            {
                float reachOnPath = Mathf.Min(52, 11 + car.Speed * 2);
                foreach (var other in traffic.Drivers)
                {
                    if (other.Displaced) continue;
                    traffic.Pose(other, out var p, out var heading);
                    var body = CityGeometry.Unity(p);
                    if ((body - position).sqrMagnitude > (reachOnPath + 5) * (reachOnPath + 5)) continue;
                    desired = LimitForTraffic(body, station, reachOnPath, desired);
                    if (other.InJunction || other.PreviousLane >= 0)
                        desired = LimitForTraffic(body + CityGeometry.Unity(heading) *
                            Mathf.Min(4, other.Speed * .24f), station, reachOnPath, desired);
                }
            }

            float speedError = desired - car.Speed;
            float throttle = Mathf.Clamp01(speedError * .28f + (desired > 3 ? .035f : 0));
            float brake = speedError < -.25f || desired < .3f ? Mathf.Clamp01(-speedError * .30f + .18f) : 0;
            car.DriveForSmokeTest(throttle, brake, steer);
            if (elapsed > 1 && photographed.Add("start")) Capture("residential-chase");
            if (elapsed > 12 && !mapToggle)
            {
                mapToggle = true;
                map(true);
                Capture("expanded-map");
            }
            if (elapsed > 16 && !secondLap)
            {
                secondLap = true;
                map(false);
            }
            if (elapsed > 25 && !cameraToggle)
            {
                cameraToggle = true;
                car.SetCameraForValidation(true);
                Capture("cockpit");
            }
            if (elapsed > 32 && elapsed < 33) car.SetCameraForValidation(false);
            if (current.Crossing && graph.Controls[current.Lane.To] == Control.Signal && photographed.Add("junction"))
                Capture("signal-crossing");
            if (current.Crossing && graph.Outgoing[current.Lane.To].Length >= 4 &&
                graph.Outgoing[current.Lane.To].Select(id => graph.Lanes[id].To).Distinct().Count() >= 4 &&
                photographed.Add("four-way"))
                Capture("four-way");
            if (current.Lane.Speed >= 20 && !current.Lane.Freeway && photographed.Add("ramp"))
                Capture("freeway-ramp");
            if (current.Lane.Freeway && photographed.Add("freeway"))
                Capture("freeway-driving");
            if (graph.Trips == null ? position.x > 1100 :
                Vector3.Distance(position, CityGeometry.Unity(graph.Nodes[graph.Work])) < 260)
            {
                if (photographed.Add("work")) Capture("employment-district");
            }
            if (graph.Trips != null && course.normalized.y < -.032f &&
                CityGeometry.Unity(graph.Nodes[graph.Home]).y - position.y > 9 && photographed.Add("mesa-descent"))
                Capture("mesa-descent");
            if (desired < 2.5f && car.Speed < 5 && hits > 1 && photographed.Add("queue"))
            {
                Capture("queue");
                nextSequence = elapsed + .45f;
            }
            if (nextSequence > 0 && elapsed >= nextSequence && sequence < 3)
            {
                Capture("queue-sequence-" + ++sequence);
                nextSequence += .45f;
            }
            if (elapsed >= nextLog)
            {
                Debug.Log($"DRIVE progress t={elapsed:F0} lane={current.Lane.Id} dist={meters:F0} " +
                    $"remaining={remaining:F0} speed={car.Speed:F1} offset={Mathf.Sqrt(close):F1} " +
                    $"traffic={traffic.Active} crossings={traffic.CompletedMovements - initialMovements}");
                nextLog += 35;
            }
        }

        private bool CanDriveOut(Vector3 position, Vector3 course, float offset)
        {
            Quaternion orientation = car.Body.rotation;
            Vector3 nose = orientation * Vector3.forward;
            Vector3 localCourse = Quaternion.Inverse(orientation) * course.normalized;
            if (elapsed >= backingUntil && elapsed < holdAfterBacking)
            {
                car.DriveForSmokeTest(0, 1, 0);
                return true;
            }
            if (elapsed >= backingUntil)
            {
                if (stalled < 3 || elapsed - lastBacking < 8) return false;
                bool aligned = offset < 2.4f && localCourse.z > .58f;
                if (aligned)
                {
                    var station = path[at];
                    var lane = station.Lane;
                    bool atJunction = station.Crossing || lane.Length -
                        lane.Project(CityGeometry.Numeric(position), out _) < 9;
                    bool blocked = false;
                    int count = Physics.OverlapBoxNonAlloc(position + nose * 4 + Vector3.up * .45f,
                        new Vector3(1.05f, .62f, 3), recoveryContacts, orientation,
                        ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < count; i++)
                    {
                        var body = recoveryContacts[i].attachedRigidbody;
                        if (body != null && body != car.Body &&
                            (!body.isKinematic && stalled >= 6 || atJunction && stalled >= 55))
                            blocked = true;
                    }
                    if (!blocked) return false;
                }
                var rear = position - nose * 2.2f + Vector3.up * .35f;
                if (Physics.SphereCast(rear, .65f, -nose, out _, 2.1f, ~PlayerCar.GroundLayers,
                    QueryTriggerInteraction.Ignore)) return false;
                backingUntil = elapsed + (aligned ? 4.5f : 3.25f);
                holdAfterBacking = backingUntil + (aligned ? 4 : 0);
                lastBacking = elapsed;
                reversingManeuvers++;
                Debug.Log($"DRIVE physical reverse t={elapsed:F1} offset={offset:F1}");
            }
            var localTarget = Quaternion.Inverse(orientation) *
                (path[Mathf.Min(path.Count - 1, at + 4)].Position - position);
            float sign = Mathf.Sign(Mathf.Abs(localCourse.x) > .15f ? localCourse.x : localTarget.x);
            bool clear = !Physics.SphereCast(position - nose * 2.2f + Vector3.up * .35f, .65f,
                -nose, out _, 2.1f, ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
            float power = car.Speed < 2.8f ? .26f : 0;
            if (offset < 1.5f && localCourse.z > .8f) sign = 0;
            car.DriveForSmokeTest(power, clear ? 0 : 1, clear ? -sign : sign, clear);
            return true;
        }

        private float LimitForTraffic(Vector3 point, float station, float reach, float desired)
        {
            for (int i = at; i < path.Count - 1 && path[i].Distance - station < reach; i++)
            {
                var a = path[i].Position;
                var span = path[i + 1].Position - a;
                float t = Mathf.Clamp01(Vector3.Dot(point - a, span) / span.sqrMagnitude);
                float gap = Mathf.Lerp(path[i].Distance, path[i + 1].Distance, t) - station;
                if (gap < .9f || gap >= reach) continue;
                var delta = point - (a + span * t);
                if (Mathf.Abs(delta.y) > 1.7f || delta.x * delta.x + delta.z * delta.z > 1.95f * 1.95f) continue;
                desired = Mathf.Min(desired, Mathf.Sqrt(Mathf.Max(0, gap - 6.5f) * 4.2f));
            }
            return desired;
        }

        private void Capture(string key)
        {
            if (string.IsNullOrEmpty(captures)) return;
            if (screenshotDelay++ >= 18) return;
            renderCapture(Path.Combine(captures, key + ".png"));
        }

        public void TryQuit(bool capturesComplete)
        {
            if (finished && capturesComplete && Time.unscaledTime - completedAt > .35f)
                Application.Quit(exitCode);
        }

        private void Finish(bool success)
        {
            Debug.Log($"DRIVE result success={success} route={choice} traffic={traffic.Target} distance={meters:F1} " +
                $"elapsed={elapsed:F1} arrival={run.Arrival:F1} maxOffset={maxDeviation:F1} " +
                $"crossings={traffic.CompletedMovements - initialMovements} wallSeconds={clock.Elapsed.TotalSeconds:F2} " +
                $"achieved={elapsed / Math.Max(.001, clock.Elapsed.TotalSeconds):F2}x requested={requestedRate}x " +
                $"mode={(manual ? "manual" : "unity")} steps={physicsSteps} reverseManeuvers={reversingManeuvers} incidents={traffic.Incidents} recoveries={traffic.Recoveries}");
            car.DriveForSmokeTest(0, 1, 0);
            finished = true;
            completedAt = Time.unscaledTime;
            exitCode = success ? 0 : 5;
        }
    }
}
