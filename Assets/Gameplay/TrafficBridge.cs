
using System;
using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Gameplay
{
    public sealed class TrafficCollisionRelay : MonoBehaviour
    {
        public Action<Rigidbody> OnContact;
        private void OnCollisionEnter(Collision collision) => OnContact?.Invoke(collision.rigidbody);
    }

    public sealed partial class TrafficBridge
    {
        private sealed class View
        {
            public Rigidbody Body;
            public Transform Tractor, Trailer;
            public Driver Car;
            public Vector3 Target, PreviousTarget, Velocity, Motion, AngularMotion;
            public Quaternion Rotation;
            public float ImpactTime, TargetTime;
            public Maneuver Maneuver;
            public int IncidentStationaryTicks;
            public bool ImpactOnConnector;
            public Renderer PatrolLeft, PatrolRight, SignalLeft, SignalRight;
            public Renderer BrakePair;
            public int BrakeUntil;
            public AudioSource Engine;
            public float Curb;
            public int FootprintStart, FootprintEnd;
        }

        private readonly BrakeLamps brakeLamps;
        private readonly PlayerCar player;
        private readonly Traffic traffic;
        private readonly CityGeometry geometry;
        private readonly bool observeOnly;
        private readonly Dictionary<int, View> views = new();
        private readonly Dictionary<string, Stack<View>> pools = new();
        private readonly HashSet<int> seen = new(), candidates = new();
        private readonly List<int> retired = new();
        private readonly List<Obstacle> obstacles = new();
        private readonly List<Obstacle> recoveryObstacles = new();
        public int PlayerLane { get; private set; } = -1;
        public int Visible => views.Count + previousDistant.Count;
        public double StepMilliseconds { get; private set; }
        public double ViewMilliseconds { get; private set; }
        public int TimedTicks { get; private set; }
        public int VisibleRemovals { get; private set; }
        public Vector3 ObservationCenter { get; set; }
        public int Unsupported, ElevatedErrors, ProxyErrors, AirborneIncidents, OffRoadIncidents;
        public float MaximumElevationError, MaximumProxyError;
        private float time;
        private readonly Collider[] activationHits = new Collider[16];
        private readonly Dictionary<string, (int count, string sample)> lifecycle = new();

        public string LifecycleSummary => "lifecycle=[" + string.Join(", ", System.Linq.Enumerable.Select(
            lifecycle, item => $"{item.Key}={item.Value.count} ({item.Value.sample})")) + "]";

        private void Record(string reason, Driver car, Vector3 position)
        {
            if (lifecycle.TryGetValue(reason, out var prior))
                lifecycle[reason] = (prior.count + 1, prior.sample);
            else
                lifecycle[reason] = (1, $"id={car.Id} pos={position:F1} lane={car.Lane} next={car.Next} " +
                    $"route={car.RouteIndex}/{car.Route.Length} destination={car.Destination} " +
                    $"decision={car.Decision} junction={car.InJunction} playerDistance=" +
                    $"{Vector3.Distance(position, player.Body.position):F1}");
        }

        public void WarmUp(int ticks, bool finishWhenFilled = false)
        {
            foreach (var _ in WarmUpBatches(ticks, finishWhenFilled, int.MaxValue)) { }
        }

        // Yield between complete traffic ticks so setup remains interactive.
        // The same fill threshold and settle time apply to scripted runs.
        public IEnumerable<int> WarmUpBatches(int ticks, bool finishWhenFilled, int budgetMs = 24)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            traffic.VisibilityCenter = CityGeometry.Numeric(Center);
            traffic.PhysicalFootprints.Clear();
            if (!observeOnly)
                AddFootprint(player.Body.position, player.Body.rotation, Vector3.zero);
            int filledTicks = 0;
            for (int i = 0; i < ticks; i++)
            {
                traffic.Step(obstacles);
                if (finishWhenFilled)
                {
                    // Give the admitted traffic three simulated seconds to settle.
                    filledTicks = traffic.Active >= traffic.Target * .99f ? filledTicks + 1 : 0;
                    if (filledTicks >= 60) break;
                }
                if (clock.ElapsedMilliseconds < budgetMs) continue;
                yield return traffic.Active;
                clock.Restart();
            }
            Physics.SyncTransforms();
            UpdateViews();
        }

        private Vector3 Center => observeOnly ? ObservationCenter : player.Body.position;

        public TrafficBridge(Traffic model, PlayerCar car, CityGeometry world, bool observeOnly = false)
        {
            traffic = model; player = car; geometry = world;
            brakeLamps = new BrakeLamps(world.Paint);
            this.observeOnly = observeOnly;
            if (traffic.Network.IsBreakwater)
            {
                visibility = new VisibilityBounds[traffic.Network.Lanes.Length];
                foreach (var lane in traffic.Network.Lanes)
                    visibility[lane.Id] = new VisibilityBounds(lane, traffic.Network.VisibilityDistance + 100);
            }
            geometry.ResetParkedCars();
            traffic.EvasionClear = (driver, target, heading) =>
            {
                if (!views.TryGetValue(driver.Id, out var view)) return false;
                var center = CityGeometry.Unity(target) + Vector3.up * (City.RoadHeight + .54f);
                var rotation = Quaternion.LookRotation(CityGeometry.Unity(heading));
                return ProxySpaceClear(center, rotation, view.Body) &&
                    ProxySpaceClear(Vector3.Lerp(view.Body.position, center, .5f), rotation, view.Body);
            };
            traffic.FleetEvent = message => Debug.Log("FLEET " + message);
            traffic.TripEnded = car => Record("TripCompleted", car,
                CityGeometry.Unity(traffic.Network.Lanes[car.Lane].Points[^1]));
        }

        public bool RecoverySpaceClear(Vector3 point)
        {
            foreach (var driver in traffic.Drivers)
            {
                if (driver.Displaced) continue; // Physical bodies are checked by PlacementClear.
                traffic.Pose(driver, out var position, out var forward);
                var delta = point - CityGeometry.Unity(position);
                if (Mathf.Abs(delta.y) > 1.7f || delta.sqrMagnitude > 64) continue;
                var heading = CityGeometry.Unity(forward);
                var lateral = Vector3.Cross(Vector3.up, heading).normalized;
                if (Mathf.Abs(Vector3.Dot(delta, lateral)) < 2.35f &&
                    Vector3.Dot(delta, heading) is > -5.8f and < 7.4f) return false;
            }
            return true;
        }

        public void Dispose()
        {
            foreach (var view in views.Values) Release(view);
            foreach (var pool in pools.Values) foreach (var view in pool) Release(view);
            brakeLamps.Dispose();
            foreach (var paint in fleetPaint.Values) UnityEngine.Object.Destroy(paint);
            if (rolling != null) UnityEngine.Object.Destroy(rolling);
            if (revClip != null) UnityEngine.Object.Destroy(revClip);
            concreteCars?.Dispose();
            darkCars?.Dispose();
            blueCars?.Dispose();
            previousDistant.Clear();
            views.Clear();
            pools.Clear();
            fleetPaint.Clear();

            static void Release(View view)
            {
                view.Body.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(view.Body.gameObject);
            }
        }

        public int DebugPick(Ray ray)
        {
            if (Physics.Raycast(ray, out var hit, traffic.Network.VisibilityDistance))
                foreach (var view in views.Values)
                    if (view.Body == hit.rigidbody) return view.Car.Id;
            return -1;
        }

        public Driver DebugNearest()
        {
            View nearest = null;
            float distance = 100 * 100;
            foreach (var view in views.Values)
            {
                float candidate = (view.Body.position - player.Body.position).sqrMagnitude;
                if (candidate >= distance) continue;
                distance = candidate;
                nearest = view;
            }
            return nearest?.Car;
        }

        public (float speed, int stationaryTicks) DebugMotion(Driver car) =>
            car.Displaced && views.TryGetValue(car.Id, out var view)
                ? (view.Body.linearVelocity.magnitude, view.IncidentStationaryTicks)
                : (car.Speed, car.StoppedTicks);

        public void RefreshAfterTeleport() => UpdateViews();

        public void Tick()
        {
            traffic.PhysicalFootprints.Clear();
            obstacles.Clear();
            if (!observeOnly)
                PlayerLane = AddFootprint(player.Body.position, player.Body.rotation, player.Body.linearVelocity, isPlayer: true);
            // A late or displaced cow remains a physical obstacle even when
            // the scheduled crossing has finished.
            foreach (var cow in geometry.Cattle)
                AddFootprint(cow.position, cow.rotation, cow.linearVelocity, cow: true);
            // A parked vehicle remains an obstacle even after it goes back to sleep.
            // Only displaced bodies need lane projections or connector footprints.
            foreach (var parked in geometry.DisplacedParking)
                AddFootprint(parked.position, parked.rotation, parked.linearVelocity);
            foreach (var view in views.Values)
            {
                if (!view.Car.Displaced)
                {
                    view.IncidentStationaryTicks = 0;
                    continue;
                }
                view.IncidentStationaryTicks = view.Body.linearVelocity.sqrMagnitude < .25f * .25f
                    ? view.IncidentStationaryTicks + 1 : 0;
                view.FootprintStart = obstacles.Count;
                var body = view.Body;
                AddFootprint(body.position, body.rotation, body.linearVelocity, driver: traffic.IsFacilityCar(view.Car) ? null : view.Car);
                view.FootprintEnd = obstacles.Count;
            }
            foreach (var view in views.Values)
            {
                if (!view.Car.Displaced || view == pursuer || traffic.IsFacilityCar(view.Car)) continue;
                var body = view.Body;
                if (time - view.ImpactTime < 2 || body.linearVelocity.magnitude > .38f ||
                    body.angularVelocity.magnitude > .5f ||
                    Vector3.Dot(body.rotation * Vector3.up, Vector3.up) < .85f) continue;
                recoveryObstacles.Clear();
                for (int i = 0; i < obstacles.Count; i++)
                    if (i < view.FootprintStart || i >= view.FootprintEnd)
                        recoveryObstacles.Add(obstacles[i]);
                if (!TryRejoin(view))
                {
                    if (view.Maneuver == null || view.Maneuver.ReplanAt <= time)
                        PlanRecovery(view);
                    continue;
                }
                ReleaseMotor(view);
                view.Motion = body.linearVelocity;
                view.AngularMotion = body.angularVelocity;
                body.isKinematic = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                // Start the normal lane interpolation at the actual recovered pose.
                view.Target = body.position;
                view.Rotation = body.rotation;
                Record("Rejoined", view.Car, body.position);
            }
            geometry.CheckDrawbridge(traffic);
            traffic.SpawnExclusion = observeOnly ? null : CityGeometry.Numeric(player.Body.position);
            traffic.VisibilityCenter = CityGeometry.Numeric(Center);
            long begin = System.Diagnostics.Stopwatch.GetTimestamp();
            traffic.Step(obstacles);
            long updated = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateViews();
            const double milliseconds = 1000d;
            double ticksToMs = milliseconds / System.Diagnostics.Stopwatch.Frequency;
            StepMilliseconds += (updated - begin) * ticksToMs;
            ViewMilliseconds += (System.Diagnostics.Stopwatch.GetTimestamp() - updated) * ticksToMs;
            TimedTicks++;
        }

        private bool TryRejoin(View view)
        {
            var car = view.Car;
            var lane = RecoveryLane(view);
            if (!CheckRejoinPose(view, lane, out float along, out var direction)) return false;
            float speed = Mathf.Max(0, Vector3.Dot(view.Body.linearVelocity, direction));
            if (view.ImpactOnConnector && lane == traffic.Network.Movement(car.Lane, car.Next))
                return traffic.RejoinConnector(car, along, speed);
            return traffic.Rejoin(car, lane.Id, along, speed, recoveryObstacles);
        }

        private bool CheckRejoinPose(View view, Lane path, out float along, out Vector3 direction)
        {
            var body = view.Body;
            Vector3 ideal = RejoinPoint(view, path, body.position, out along, out direction);
            var playerPosition = player.Body.position + Vector3.up * .45f;
            var rotation = Quaternion.LookRotation(direction);
            return Aligned(body.position, body.rotation, ideal, direction) &&
                !PlayerOccupiesRecoverySpace(playerPosition - body.position, body.rotation, view.Car) &&
                !PlayerOccupiesRecoverySpace(playerPosition - ideal, rotation, view.Car) &&
                RecoveryPathClear(body, ideal, rotation);
        }

        private int AddFootprint(Vector3 position, Quaternion rotation, Vector3 velocity, bool isPlayer = false, Driver driver = null, bool cow = false)
        {
            var network = traffic.Network;
            var numeric = CityGeometry.Numeric(position);
            network.Nearby(numeric, 12, candidates);
            int best = -1;
            float score = float.PositiveInfinity;
            float width = cow ? .4f : driver == null ? .96f : driver.Width * .5f + .035f;
            float length = cow ? 1.2f : (driver?.Length ?? Traffic.CarLength) * .5f;
            foreach (int id in candidates)
            {
                var lane = network.Lanes[id];
                float at = lane.Project(numeric, out var nearest);
                lane.At(at, out var direction);
                Vector3 forward = CityGeometry.Unity(direction);
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                float lateral = Mathf.Abs(Vector3.Dot(position - CityGeometry.Unity(nearest), right));
                float halfWidth = Mathf.Abs(Vector3.Dot(rotation * Vector3.right, right)) * width +
                    Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, right)) * length;
                float halfLength = Mathf.Abs(Vector3.Dot(rotation * Vector3.right, forward)) * width +
                    Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, forward)) * length;
                float longitudinal = Vector3.Dot(position - CityGeometry.Unity(nearest), forward);
                if (Mathf.Abs(position.y - nearest.Y) > 2.1f ||
                    lateral > lane.Width * .5f + halfWidth || Mathf.Abs(longitudinal) > halfLength + 1.4f) continue;
                float speed = Vector3.Dot(velocity, forward);
                float alignment = Vector3.Dot(rotation * Vector3.forward, forward);
                obstacles.Add(Obstacle.Projected(id, at, longitudinal, halfLength, speed, alignment, isPlayer));
                float candidate = lateral + (1 - alignment) * .8f;
                if (candidate < score || candidate == score && id < best) { best = id; score = candidate; }
            }
            if (cow && best < 0) return -1;
            traffic.PhysicalFootprints.Add(new PhysicalFootprint(numeric,
                CityGeometry.Numeric(rotation * Vector3.forward), isPlayer, CityGeometry.Numeric(velocity)));
            return best;
        }

        public void AuditTrajectories()
        {
            AirborneIncidents = OffRoadIncidents = 0;
            foreach (var car in traffic.Drivers)
            {
                if (car.Displaced)
                {
                    if (!views.TryGetValue(car.Id, out var incident)) continue;
                    var position = incident.Body.position;
                    if (!Physics.Raycast(position, Vector3.down, 1.5f, (1 << 8) | (1 << 9)))
                        AirborneIncidents++;
                    else if (!Physics.Raycast(position, Vector3.down, 1.5f, 1 << 9))
                        OffRoadIncidents++;
                    continue;
                }
                // Spread collision-mesh samples across ticks so every live headless car
                // is checked at least once per second.
                if (car.Id % 20 != traffic.Tick % 20) continue;
                traffic.Pose(car, out var location, out _);
                var expected = CityGeometry.Unity(location) + Vector3.up * City.RoadHeight;
                if (views.TryGetValue(car.Id, out var view))
                {
                    float proxyError = Vector3.Distance(view.Body.position, expected + Vector3.up * .54f);
                    MaximumProxyError = Mathf.Max(MaximumProxyError, proxyError);
                    if (proxyError > 5) ProxyErrors++;
                }
                if (!Physics.Raycast(expected + Vector3.up * 1.25f, Vector3.down, out var hit, 2.5f, 1 << 9))
                {
                    if (Unsupported++ == 0) Record("Unsupported", car, expected);
                    continue;
                }
                float error = Mathf.Abs(hit.point.y - expected.y);
                MaximumElevationError = Mathf.Max(MaximumElevationError, error);
                if (error > .30f && ElevatedErrors++ == 0)
                    Record("ElevationMismatch", car, expected);
            }
        }

        private void DisplacedParkingPose(ParkingVisit visit,Rigidbody body)
        {
            traffic.DisplaceVisit(visit,CityGeometry.Numeric(body.position-Vector3.up*.54f),
                CityGeometry.Numeric(body.rotation*Vector3.forward));
        }

        // Road and facility transfers retain the same visible body inside the
        // physics radius. Sleeping inventory outside it keeps its real bay pose.
        private void PresentFacilities(Vector3 center)
        {
            foreach(var visit in traffic.Visits)
            {
                if(visit.Phase==VisitPhase.OnRoad)continue;
                var car=visit.Car;
                views.TryGetValue(car.Id,out var view);
                if(visit.Phase==VisitPhase.Displaced && view!=null)
                {
                    DisplacedParkingPose(visit,view.Body);
                    seen.Add(car.Id);
                    continue;
                }
                var position=CityGeometry.Unity(visit.Position)+Vector3.up*.54f;
                var forward=CityGeometry.Unity(visit.Heading);
                float distance=(position-center).sqrMagnitude;
                if(distance>traffic.Network.VisibilityDistance*traffic.Network.VisibilityDistance)continue;
                if(distance>(view==null ? 145*145 : 175*175))
                {
                    AddDistant(car,position,forward);
                    continue;
                }
                var rotation=Quaternion.LookRotation(forward);
                if(view==null)
                {
                    view=GetView(car,position,rotation);
                    views.Add(car.Id,view);
                }
                seen.Add(car.Id);
                view.PreviousTarget=view.Target;
                view.Target=position;
                view.Rotation=rotation;
                view.TargetTime=time;
                view.Velocity=(position-view.PreviousTarget)/Traffic.Dt;
                UpdatePersonality(view);
                if (view.BrakePair != null)
                {
                    view.BrakeUntil = 0;
                    brakeLamps.Set(view.BrakePair, false);
                }
                view.Body.detectCollisions=!observeOnly;
            }
        }

        private void UpdateViews()
        {
            seen.Clear();
            Vector3 center = Center;
            foreach (var car in traffic.Drivers)
            {
                views.TryGetValue(car.Id, out var view);
                if (car.Displaced)
                {
                    if (view != null) seen.Add(car.Id);
                    continue;
                }
                if (visibility != null && !car.InJunction && car.PreviousLane < 0 && !car.Splitting &&
                    visibility[car.Lane].Outside(center)) continue;
                traffic.Pose(car, out var location, out var heading);
                Vector3 position = CityGeometry.Unity(location) + Vector3.up * (City.RoadHeight + .54f);
                float distance = Vector3.Distance(position, center);
                if (distance > traffic.Network.VisibilityDistance + (view == null ? 10 : 50)) continue;
                Vector3 forward = CityGeometry.Unity(heading);
                if (traffic.Network.IsBreakwater && car.Kind == VehicleKind.Car && car.Character == null &&
                    distance > (view == null ? 210 : 245))
                {
                    AddDistant(car, position, forward);
                    continue;
                }
                var rotation = Quaternion.LookRotation(forward);

                if ((traffic.Network.Trips == null || distance < 125) &&
                    Physics.Raycast(position + Vector3.up * 1.2f, Vector3.down, out var surface, 2.25f, 1 << 9) &&
                    Mathf.Abs(surface.point.y + .54f - position.y) < .32f)
                    position.y = surface.point.y + .54f;
                if (view == null)
                {
                    if (distance < 30 && !ProxySpaceClear(position, rotation, null, car))
                    {
                        Record("ActivationDeferred", car, position);
                        continue;
                    }
                    view = GetView(car, position, rotation);
                    views.Add(car.Id, view);
                    Record("Activated", car, position);
                }
                if (traffic.Network.Trips != null && view.Body.isKinematic)
                {
                    float colliderRange = view.Body.detectCollisions ? 180 : 160;
                    bool collisions = !observeOnly && distance < colliderRange;
                    if (view.Body.detectCollisions != collisions) view.Body.detectCollisions = collisions;
                }
                if (car.Character?.Style == DrivingStyle.Aggressive && distance < 170) TryCurb(view, ref position, rotation);
                seen.Add(car.Id);
                view.PreviousTarget = view.Target;
                view.Target = position;
                view.TargetTime = time;
                view.Rotation = rotation;
                view.Velocity = forward * car.Speed;
                if (view.BrakePair != null)
                {
                    // Hold for 150 ms across short gaps between braking ticks.
                    if (car.LastAcceleration < -.6f || car.StoppedTicks > 0)
                        view.BrakeUntil = traffic.Tick + 3;
                    brakeLamps.Set(view.BrakePair, traffic.Tick < view.BrakeUntil);
                }
                if (car.Rig != null) PoseSemi(view);
                if (car.Character != null || view.SignalLeft!=null) UpdatePersonality(view);
                if (car.Kind == VehicleKind.Police)
                {
                    bool flash = car.Maneuver.Length != 0;
                    view.PatrolLeft.enabled = flash && traffic.Tick % 8 < 4;
                    view.PatrolRight.enabled = flash && traffic.Tick % 8 >= 4;
                }
            }
            PresentFacilities(center);
            retired.Clear();
            foreach (var pair in views)
                if (!seen.Contains(pair.Key)) retired.Add(pair.Key);
            foreach (int id in retired)
            {
                var view = views[id];
                bool visible = Vector3.Distance(view.Body.position, center) < traffic.Network.VisibilityDistance;
                if (visible && !distant.ContainsKey(id) && !traffic.IsFacilityCar(view.Car)) VisibleRemovals++;
                if (!distant.ContainsKey(id) && !traffic.IsFacilityCar(view.Car)) Record(visible ? "RemovedWithinFog" : view.Car.Decision == "Arrived" ?
                    "TripCompletedProxy" : "OutsideFog", view.Car, view.Body.position);
                view.Body.gameObject.SetActive(false);
                Pool(view.Car).Push(view);
                views.Remove(id);
            }
            CommitDistant(center);
        }

        private bool RecoveryPathClear(Rigidbody body, Vector3 target, Quaternion rotation)
        {
            for (int i = 1; i <= 4; i++)
            {
                float t = i / 4f;
                if (!ProxySpaceClear(Vector3.Lerp(body.position, target, t),
                    Quaternion.Slerp(body.rotation, rotation, t), body)) return false;
            }
            return true;
        }

        private bool ProxySpaceClear(Vector3 position, Quaternion rotation, Rigidbody ignore, Driver car = null)
        {
            var size = ignore == null ? new Vector3(car?.Width ?? 1.85f, 1.08f, car?.Length ?? Traffic.CarLength)
                : ignore.transform.localScale;
            if (ignore != null && size == Vector3.one && ignore.TryGetComponent(out BoxCollider box))
                size = box.size;
            int count = Physics.OverlapBoxNonAlloc(position, new Vector3(size.x * .497f, .53f, size.z * .49f),
                activationHits, rotation, ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
            if (count == activationHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (ignore == null || activationHits[i].attachedRigidbody != ignore) return false;
            return true;
        }

        private View GetView(Driver car, Vector3 position, Quaternion rotation)
        {
            if (!Pool(car).TryPop(out var view))
            {
                var obj = geometry.Box("Traffic vehicle", position, new Vector3(car.Width, 1.08f, car.Length),
                    car.Id % 3 == 0 ? geometry.Concrete : car.Id % 2 == 0 ? geometry.Dark : geometry.Paint);
                DressVehicle(obj, car);
                var body = obj.AddComponent<Rigidbody>();
                body.mass = car.Motorcycle ? 265 : car.Kind == VehicleKind.Truck ? 5200 : 1350;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.linearDamping = .47f;
                body.angularDamping = 1.8f;
                view = new View { Body = body };
                if (car.Kind == VehicleKind.Car)
                    view.BrakePair = brakeLamps.Attach(obj.transform, new Vector3(0, .025f, -.506f));
                if (car.Rig != null)
                {
                    view.Tractor = obj.transform.Find("Tractor");
                    view.Trailer = obj.transform.Find("Trailer");
                }
                if (car.Character != null) AttachCharacter(view, car);
                if(traffic.Network.IsBreakwater && car.Kind==VehicleKind.Car)
                {
                    view.SignalLeft=obj.transform.Find("Left flasher").GetComponent<Renderer>();
                    view.SignalRight=obj.transform.Find("Right flasher").GetComponent<Renderer>();
                }
                if (car.Kind == VehicleKind.Police)
                {
                    view.PatrolLeft = obj.transform.Find("Police left").GetComponent<Renderer>();
                    view.PatrolRight = obj.transform.Find("Police right").GetComponent<Renderer>();
                }
                var created = view;
                obj.AddComponent<TrafficCollisionRelay>().OnContact = other =>
                {
                    if (observeOnly || (other != player.Body && (pursuer == null || other != pursuer.Body))) return;
                    if (!created.Car.Displaced) EnterPhysics(created);
                    else
                    {
                        ReleaseMotor(created);
                        created.ImpactTime = time;
                    }
                };
            }
            view.Car = car;
            view.BrakeUntil = 0;
            if (car.Rig != null) view.Body.mass = car.Rig.MassKg;
            view.Curb = 0;
            view.IncidentStationaryTicks = 0;
            view.Target = view.PreviousTarget = position;
            view.Rotation = rotation;
            view.TargetTime = time;
            view.Maneuver = null;
            view.Velocity = view.Motion = view.AngularMotion = Vector3.zero;
            if (car.Character == null && car.Kind == VehicleKind.Car) view.Body.GetComponent<Renderer>().sharedMaterial =
                car.Id % 3 == 0 ? geometry.Concrete : car.Id % 2 == 0 ? geometry.Dark : geometry.Paint;
            var proxy = view.Body;
            proxy.isKinematic = true;
            proxy.interpolation = RigidbodyInterpolation.None;
            proxy.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            // Inactive bodies can keep an old Transform when only their Rigidbody
            // pose is written. Initialize both before the pooled collider participates.
            proxy.transform.SetPositionAndRotation(position, rotation);
            proxy.gameObject.SetActive(true);
            proxy.position = position;
            proxy.rotation = rotation;
            proxy.interpolation = RigidbodyInterpolation.Interpolate;
            return view;
        }

        public void PhysicsStep()
        {
            time += Time.fixedDeltaTime;
            DrivePursuit();
            foreach (var view in views.Values)
            {
                if (view.Car.Displaced)
                {
                    if (view.Maneuver != null) DriveRecovery(view);
                    continue;
                }
                var body = view.Body;
                var separation = player.Body.position + Vector3.up * .45f - body.position;
                var relative = player.Body.linearVelocity - view.Velocity;
                bool impact = !observeOnly && Mathf.Abs(separation.y) < 1.3f && separation.sqrMagnitude < 120 &&
                    Vector3.Dot(separation, relative) < -1.2f && relative.sqrMagnitude > 6 &&
                    (ForecastContact(separation + relative * .06f, player.Body.rotation, body.rotation, view.Car) ||
                     ForecastContact(separation + relative * .085f, player.Body.rotation, body.rotation, view.Car));
                if (impact)
                {
                    EnterPhysics(view);
                    continue;
                }
                float dt = Time.fixedDeltaTime;
                float maxSpeed = Mathf.Max(4, view.Velocity.magnitude + 2.3f);
                Vector3 target = Vector3.Lerp(view.PreviousTarget, view.Target, Mathf.Clamp01((time - view.TargetTime) / Traffic.Dt));
                Vector3 next = Vector3.MoveTowards(body.position, target, maxSpeed * dt);
                Quaternion rotation = Quaternion.RotateTowards(body.rotation, view.Rotation, dt * 170);
                view.Motion = (next - body.position) / dt;
                (rotation * Quaternion.Inverse(body.rotation)).ToAngleAxis(out float angle, out Vector3 axis);
                view.AngularMotion = Mathf.Abs(angle) > .001f
                    ? axis * (Mathf.DeltaAngle(0, angle) * Mathf.Deg2Rad / dt) : Vector3.zero;
                body.MovePosition(next);
                body.MoveRotation(rotation);
            }
        }
        private bool PlayerOccupiesRecoverySpace(Vector3 separation, Quaternion heading, Driver car)
        {
            if (Mathf.Abs(separation.y) > 1.3f || separation.sqrMagnitude > 64) return false;
            // Also protect the first metre of resumed driving against a
            // stationary player beside or directly ahead of the incident.
            return ForecastContact(separation, player.Body.rotation, heading, car) ||
                ForecastContact(separation - heading * Vector3.forward, player.Body.rotation, heading, car);
        }

        private static bool ForecastContact(Vector3 delta, Quaternion playerHeading, Quaternion npcHeading, Driver car)
        {
            var playerForward = Vector3.ProjectOnPlane(playerHeading * Vector3.forward, Vector3.up).normalized;
            var npcForward = Vector3.ProjectOnPlane(npcHeading * Vector3.forward, Vector3.up).normalized;
            var playerRight = Vector3.Cross(Vector3.up, playerForward);
            var npcRight = Vector3.Cross(Vector3.up, npcForward);
            return AxisOverlaps(playerForward) && AxisOverlaps(playerRight) &&
                AxisOverlaps(npcForward) && AxisOverlaps(npcRight);

            bool AxisOverlaps(Vector3 axis)
            {
                float extent = Mathf.Abs(Vector3.Dot(axis, playerForward)) * 2.05f +
                    Mathf.Abs(Vector3.Dot(axis, playerRight)) * .94f +
                    Mathf.Abs(Vector3.Dot(axis, npcForward)) * (car.Length * .5f + .04f) +
                    Mathf.Abs(Vector3.Dot(axis, npcRight)) * (car.Width * .5f + .035f);
                return Mathf.Abs(Vector3.Dot(axis, delta)) <= extent;
            }
        }

        private void EnterPhysics(View view)
        {
            var body = view.Body;
            view.Curb = 0;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = Vector3.ClampMagnitude(view.Motion, view.Velocity.magnitude + 1);
            // Smoothed proxy rotation can turn sharply without physical angular momentum.
            body.angularVelocity = Vector3.ClampMagnitude(view.AngularMotion, 1.2f);
            body.maxDepenetrationVelocity = 2.5f;
            view.ImpactTime = time;
            view.ImpactOnConnector = view.Car.InJunction;
            if (traffic.IsFacilityCar(view.Car))
            {
                view.Car.Displaced=true;
                foreach(var visit in traffic.Visits)
                    if(visit.Car==view.Car) { DisplacedParkingPose(visit,body); break; }
            }
            else traffic.Displace(view.Car);
            Record("Impact", view.Car, body.position);
        }

    }
}

