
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

    public sealed class TrafficBridge
    {
        private sealed class View
        {
            public Rigidbody Body;
            public Driver Car;
            public Vector3 Target, PreviousTarget, Velocity, Motion, AngularMotion;
            public Quaternion Rotation;
            public float ImpactTime, RecoveryTime, TargetTime;
            public bool Recovering;
            public int FootprintStart, FootprintEnd, LaneAtImpact;
        }

        private readonly PlayerCar player;
        private readonly Traffic traffic;
        private readonly CityGeometry geometry;
        private readonly Dictionary<int, View> views = new();
        private readonly Stack<View> pool = new();
        private readonly HashSet<int> seen = new(), candidates = new();
        private readonly List<int> retired = new();
        private readonly List<Obstacle> obstacles = new();
        private readonly List<Obstacle> recoveryObstacles = new();
        public int PlayerLane { get; private set; } = -1;
        private float time;

        public TrafficBridge(Traffic model, PlayerCar car, CityGeometry world)
        {
            traffic = model; player = car; geometry = world;
        }

        public void Tick()
        {
            traffic.PhysicalFootprints.Clear();
            obstacles.Clear();
            PlayerLane = AddFootprint(player.Body.position, player.Body.rotation, player.Body.linearVelocity);
            foreach (var view in views.Values)
            {
                if (!view.Car.Displaced) continue;
                view.FootprintStart = obstacles.Count;
                var body = view.Body;
                view.LaneAtImpact = AddFootprint(body.position, body.rotation, body.linearVelocity);
                view.FootprintEnd = obstacles.Count;
            }
            foreach (var view in views.Values)
            {
                if (!view.Car.Displaced) continue;
                var body = view.Body;
                int lane = view.LaneAtImpact;
                if (lane < 0 || time - view.ImpactTime < 2 || body.linearVelocity.magnitude > 1.2f)
                    continue;
                var road = traffic.Network.Lanes[lane];
                float along = road.Project(CityGeometry.Numeric(body.position), out _);
                road.At(along, out var forward);
                Vector3 ideal = CityGeometry.Unity(road.At(along, out _)) + Vector3.up * (City.RoadHeight + .54f);
                if (Vector3.Distance(ideal, body.position) > 2.2f ||
                    Vector3.Dot(body.rotation * Vector3.forward, CityGeometry.Unity(forward)) < .55f ||
                    Vector3.Dot(body.rotation * Vector3.up, Vector3.up) < .85f) continue;
                recoveryObstacles.Clear();
                for (int i = 0; i < obstacles.Count; i++)
                    if (i < view.FootprintStart || i >= view.FootprintEnd)
                        recoveryObstacles.Add(obstacles[i]);
                Vector3 motion = body.linearVelocity;
                Vector3 angularMotion = body.angularVelocity;
                if (!traffic.Rejoin(view.Car, lane, along,
                    Mathf.Max(0, Vector3.Dot(motion, CityGeometry.Unity(forward))), recoveryObstacles))
                    continue;
                view.Recovering = true;
                view.RecoveryTime = time;
                view.Motion = motion;
                view.AngularMotion = angularMotion;
                body.isKinematic = true;
            }
            traffic.SpawnExclusion = CityGeometry.Numeric(player.Body.position);
            traffic.Step(obstacles);
            UpdateViews();
        }

        private int AddFootprint(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            var network = traffic.Network;
            var numeric = CityGeometry.Numeric(position);
            network.Nearby(numeric, 12, candidates);
            int best = -1;
            float score = float.PositiveInfinity;
            foreach (int id in candidates)
            {
                var lane = network.Lanes[id];
                float at = lane.Project(numeric, out var nearest);
                lane.At(at, out var direction);
                Vector3 forward = CityGeometry.Unity(direction);
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                float lateral = Mathf.Abs(Vector3.Dot(position - CityGeometry.Unity(nearest), right));
                float halfWidth = Mathf.Abs(Vector3.Dot(rotation * Vector3.right, right)) * .96f +
                    Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, right)) * 2.2f;
                float halfLength = Mathf.Abs(Vector3.Dot(rotation * Vector3.right, forward)) * .96f +
                    Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, forward)) * 2.2f;
                float depth = Mathf.Abs(Vector3.Dot(position - CityGeometry.Unity(nearest), forward));
                if (Mathf.Abs(position.y - nearest.Y) > 2.1f ||
                    lateral > lane.Width * .5f + halfWidth || depth > halfLength + 1.4f) continue;
                float speed = Vector3.Dot(velocity, forward);
                obstacles.Add(new Obstacle(id, at - halfLength + Mathf.Min(0, speed * .15f),
                    at + halfLength + Mathf.Max(0, speed * .15f), speed));
                float candidate = lateral + (1 - Vector3.Dot(rotation * Vector3.forward, forward)) * .8f;
                if (candidate < score || candidate == score && id < best) { best = id; score = candidate; }
            }
            traffic.PhysicalFootprints.Add(new PhysicalFootprint(numeric,
                CityGeometry.Numeric(rotation * Vector3.forward)));
            return best;
        }

        private void UpdateViews()
        {
            seen.Clear();
            foreach (var car in traffic.Drivers)
            {
                traffic.Pose(car, out var location, out var heading);
                Vector3 position = CityGeometry.Unity(location) + Vector3.up * (City.RoadHeight + .54f);
                float distance = Vector3.Distance(position, player.Body.position);
                if (views.TryGetValue(car.Id, out var view) && car.Displaced)
                {
                    if (time - view.ImpactTime > 12 &&
                        Vector3.Distance(view.Body.position, player.Body.position) > 710)
                        car.Decision = "Arrived";
                    else seen.Add(car.Id);
                    continue;
                }
                if (distance > 710) continue;
                Vector3 forward = CityGeometry.Unity(heading);
                var rotation = Quaternion.LookRotation(forward);
                if (view == null)
                {
                    view = GetView(car, position, rotation);
                    views.Add(car.Id, view);
                }
                seen.Add(car.Id);
                if (Physics.Raycast(position + Vector3.up * 1.2f, Vector3.down, out var surface, 2.25f, 1 << 9) &&
                    Mathf.Abs(surface.point.y + .54f - position.y) < .32f)
                    position.y = surface.point.y + .54f;
                view.PreviousTarget = view.Target;
                view.Target = position;
                view.TargetTime = time;
                view.Rotation = rotation;
                view.Velocity = forward * car.Speed;
            }
            retired.Clear();
            foreach (var pair in views)
                if (!seen.Contains(pair.Key)) retired.Add(pair.Key);
            foreach (int id in retired)
            {
                var view = views[id];
                view.Body.gameObject.SetActive(false);
                pool.Push(view);
                views.Remove(id);
            }
        }

        private View GetView(Driver car, Vector3 position, Quaternion rotation)
        {
            if (!pool.TryPop(out var view))
            {
                var obj = geometry.Box("Traffic vehicle", position, new Vector3(1.85f, 1.08f, Traffic.CarLength),
                    car.Id % 3 == 0 ? geometry.Concrete : car.Id % 2 == 0 ? geometry.Dark : geometry.Paint);
                var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(roof.GetComponent<Collider>());
                roof.name = "Cabin";
                roof.transform.SetParent(obj.transform, false);
                roof.transform.localPosition = new Vector3(0, .61f, -.075f);
                roof.transform.localScale = new Vector3(.82f, .36f, .49f);
                roof.GetComponent<Renderer>().sharedMaterial = geometry.Dark;
                for (int i = 0; i < 4; i++)
                {
                    var tire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    tire.name = "Traffic tire";
                    UnityEngine.Object.Destroy(tire.GetComponent<Collider>());
                    tire.transform.SetParent(obj.transform, false);
                    tire.transform.localPosition = new Vector3(i % 2 == 0 ? -.49f : .49f, -.33f,
                        i < 2 ? .32f : -.32f);
                    tire.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    tire.transform.localScale = new Vector3(.43f, .075f, .145f);
                    tire.GetComponent<Renderer>().sharedMaterial = geometry.Dark;
                }
                var body = obj.AddComponent<Rigidbody>();
                body.mass = 1350;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.linearDamping = .47f;
                body.angularDamping = 1.8f;
                view = new View { Body = body };
                var created = view;
                obj.AddComponent<TrafficCollisionRelay>().OnContact = other =>
                {
                    if (other == player.Body && !created.Car.Displaced) EnterPhysics(created);
                };
            }
            view.Body.isKinematic = true;
            view.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            view.Body.position = position;
            view.Body.rotation = rotation;
            view.Body.gameObject.SetActive(true);
            view.Target = view.PreviousTarget = position;
            view.Car = car;
            view.Recovering = false;
            view.Motion = Vector3.zero;
            view.AngularMotion = Vector3.zero;
            return view;
        }

        public void PhysicsStep()
        {
            time += Time.fixedDeltaTime;
            foreach (var view in views.Values)
            {
                if (view.Car.Displaced) continue;
                var body = view.Body;
                var separation = player.Body.position + Vector3.up * .45f - body.position;
                var relative = player.Body.linearVelocity - view.Velocity;
                bool impact = Mathf.Abs(separation.y) < 1.3f && separation.sqrMagnitude < 120 &&
                    Vector3.Dot(separation, relative) < -1.2f && relative.sqrMagnitude > 6 &&
                    (ForecastContact(separation + relative * .06f, player.Body.rotation, body.rotation) ||
                     ForecastContact(separation + relative * .115f, player.Body.rotation, body.rotation));
                if (impact)
                {
                    EnterPhysics(view);
                    continue;
                }
                float dt = Time.fixedDeltaTime;
                float blend = view.Recovering ? Mathf.SmoothStep(0, 1, (time - view.RecoveryTime) / .85f) : 1;
                float maxSpeed = Mathf.Max(4, view.Velocity.magnitude + 2.3f);
                Vector3 target = Vector3.Lerp(view.PreviousTarget, view.Target, Mathf.Clamp01((time - view.TargetTime) / Traffic.Dt));
                Vector3 tracked = Vector3.MoveTowards(body.position, target, maxSpeed * dt);
                Vector3 next = Vector3.Lerp(body.position + view.Motion * dt, tracked, blend);
                Quaternion trackedRotation = Quaternion.RotateTowards(body.rotation, view.Rotation,
                    dt * (view.Recovering ? 50 : 170));
                float spin = view.AngularMotion.magnitude;
                Quaternion coast = spin > .001f ? Quaternion.AngleAxis(spin * Mathf.Rad2Deg * dt,
                    view.AngularMotion / spin) * body.rotation : body.rotation;
                Quaternion rotation = Quaternion.Slerp(coast, trackedRotation, blend);
                view.Motion = (next - body.position) / dt;
                (rotation * Quaternion.Inverse(body.rotation)).ToAngleAxis(out float angle, out Vector3 axis);
                view.AngularMotion = Mathf.Abs(angle) > .001f
                    ? axis * (Mathf.DeltaAngle(0, angle) * Mathf.Deg2Rad / dt) : Vector3.zero;
                body.MovePosition(next);
                body.MoveRotation(rotation);
                if (view.Recovering && blend >= 1 && Vector3.Distance(body.position, view.Target) < .30f &&
                    Quaternion.Angle(body.rotation, view.Rotation) < 4) view.Recovering = false;
            }
        }
        private static bool ForecastContact(Vector3 delta, Quaternion playerHeading, Quaternion npcHeading)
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
                    Mathf.Abs(Vector3.Dot(axis, npcForward)) * 2.24f +
                    Mathf.Abs(Vector3.Dot(axis, npcRight)) * .96f;
                return Mathf.Abs(Vector3.Dot(axis, delta)) <= extent;
            }
        }

        private void EnterPhysics(View view)
        {
            var body = view.Body;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = view.Motion;
            body.angularVelocity = view.AngularMotion;
            view.ImpactTime = time;
            traffic.Displace(view.Car);
        }

    }
}

