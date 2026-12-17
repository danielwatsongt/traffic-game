using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using static Commute.Gameplay.CityGeometry;

namespace Commute.Gameplay
{
    public sealed partial class TrafficBridge
    {
        // The proxy has a sliding box, not WheelColliders. Once impact motion has
        // settled, constrain it to rolling on the support plane. The controller
        // never writes a displaced vehicle's position or orientation.
        private const float ArcLength = .9f, MaxCurvature = .22f, Braking = 4;
        private PhysicsMaterial rolling;
        private float nextPlan;
        internal bool TraceManeuvers;
        private readonly List<Arc> search = new();
        private readonly SortedSet<(float priority, int node)> frontier = new();
        private readonly HashSet<(int x, int z, int yaw, int gear)> visited = new();

        private struct Arc
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public float Cost, Curvature;
            public int Parent, Gear, Depth;
        }

        private sealed class Maneuver
        {
            public readonly Stack<Arc> Steps = new();
            public float ReplanAt, Progress, SleepThreshold;
            public Vector3 Last;
            public int Gear;
        }

        private static bool Aligned(Vector3 position, Quaternion rotation, Vector3 ideal, Vector3 heading)
        {
            var delta = ideal - position;
            return Mathf.Abs(delta.y) < .23f &&
                delta.x * delta.x + delta.z * delta.z < .10f * .10f &&
                Vector3.Angle(rotation * Vector3.forward, heading) < 3;
        }

        private Vector3 RejoinPoint(View view, Lane path, Vector3 position, out float along, out Vector3 direction)
        {
            along = path.Project(Numeric(position), out var point);
            path.At(along, out var forward);
            if (path.Id >= 0 && path.Id < traffic.Network.Lanes.Length && traffic.Network.Lanes[path.Id] == path)
            {
                along = traffic.RecoveryStation(path.Id, along);
                point = traffic.RejoinPose(view.Car, path, along, out forward);
            }
            direction = CityGeometry.Unity(forward);
            return CityGeometry.Unity(point) + Vector3.up * (City.RoadHeight + .54f);
        }

        // The contact footprint can span several lanes. It describes an
        // obstruction, not a new route. Keep the original lane, or the
        // movement and receiving lane already committed to on a connector.
        private Lane RecoveryLane(View view)
        {
            var car = view.Car;
            var path = traffic.Network.Lanes[car.Lane];
            if (!view.ImpactOnConnector) return path;
            var connector = traffic.Network.Movement(car.Lane, car.Next);
            var exit = traffic.Network.Lanes[car.Next];
            var p = Numeric(view.Body.position);
            path.Project(p, out var a);
            connector.Project(p, out var b);
            exit.Project(p, out var c);
            if ((c - p).LengthSquared() <= Mathf.Min((a - p).LengthSquared(), (b - p).LengthSquared()))
                return exit;
            return (b - p).LengthSquared() <= (a - p).LengthSquared() ? connector : path;
        }

        // Try a rolling merge first. Aim a few metres beyond the current
        // projection on every step, so any safe downstream station can win.
        private bool ForwardMerge(View view, Lane path, Arc start, float lookahead, int straightSteps = 0)
        {
            var current = start;
            search.Clear();
            search.Add(start);
            for (int i = 0; i < 32; i++)
            {
                float at = path.Project(Numeric(current.Position), out _);
                float aim = Mathf.Min(path.Length - 1, at + lookahead);
                if (aim <= at) return false;
                var point = path.Id >= 0 && path.Id < traffic.Network.Lanes.Length && traffic.Network.Lanes[path.Id] == path
                    ? traffic.RejoinPose(view.Car, path, aim, out _) : path.At(aim, out _);
                var local = Quaternion.Inverse(current.Rotation) *
                    (CityGeometry.Unity(point) + Vector3.up * (City.RoadHeight + .54f) - current.Position);
                float curvature = i < straightSteps ? 0 : Mathf.Clamp(2 * local.x / Mathf.Max(.1f, local.x * local.x + local.z * local.z),
                    -MaxCurvature, MaxCurvature);
                var next = StepArc(current, i, 1, curvature);
                if (!ArcClear(view.Body, current, ref next)) return false;
                var target = RejoinPoint(view, path, next.Position, out float station, out var heading);
                if (station < at - .01f || Vector3.Dot(next.Position - target, heading) > .1f) return false;
                search.Add(next);
                if (Aligned(next.Position, next.Rotation, target, heading)) return true;
                current = next;
            }
            return false;
        }

        private static Arc StepArc(Arc current, int parent, int gear, float curvature)
        {
            var delta = Quaternion.AngleAxis(curvature * gear * ArcLength * Mathf.Rad2Deg, Vector3.up);
            var next = new Arc
            {
                Gear = gear, Curvature = curvature, Parent = parent, Depth = current.Depth + 1,
                Cost = current.Cost + (gear == 1 ? 1 : 1.08f) +
                    (current.Gear != 0 && current.Gear != gear ? 1.5f : 0),
                Rotation = delta * current.Rotation
            };
            next.Position = current.Position + Quaternion.Slerp(current.Rotation, next.Rotation, .5f)
                * Vector3.forward * (gear * ArcLength);
            return next;
        }

        private void PlanRecovery(View view)
        {
            // Bound total planning work even in a pileup. Blocked vehicles stay
            // dynamic, keep publishing their footprint, and retry when space opens.
            if (time < nextPlan || (view.Body.position - Center).sqrMagnitude > 160 * 160) return;
            nextPlan = time + .08f;
            var motor = view.Maneuver ??= new Maneuver { SleepThreshold = view.Body.sleepThreshold };
            motor.ReplanAt = time + 1.25f + (view.Car.Id % 7) * .09f;
            var path = RecoveryLane(view);
            var body = view.Body;
            var start = new Arc { Position = body.position, Rotation = body.rotation, Parent = -1 };
            var goal = RejoinPoint(view, path, start.Position, out _, out var forward);
            if (Aligned(start.Position, start.Rotation, goal, forward) ||
                (goal - start.Position).sqrMagnitude > 14 * 14 || Mathf.Abs(goal.y - start.Position.y) > 2) return;

            int best;
            if (Vector3.Dot(start.Rotation * Vector3.forward, forward) > 0 &&
                (ForwardMerge(view, path, start, 3.5f) || ForwardMerge(view, path, start, 2.2f) ||
                 ForwardMerge(view, path, start, 5f) ||
                 // If the nearest merge is obstructed, an aligned car can
                 // continue beside the obstruction before turning back in.
                 Vector3.Dot(start.Rotation * Vector3.forward, forward) > .96f &&
                 (ForwardMerge(view, path, start, 3.5f, 6) || ForwardMerge(view, path, start, 3.5f, 12))))
            {
                best = search.Count - 1;
                goto Found;
            }

            search.Clear();
            visited.Clear();
            frontier.Clear();
            search.Add(start);
            frontier.Add((0, 0));
            best = 0;
            float bestScore = Score(start, goal, forward);
            // The forward merges are obstructed or cannot fix the heading.
            // Allow a bounded multi-point maneuver, stopping at gear changes.
            for (int budget = 0; budget < 144 && frontier.Count > 0; budget++)
            {
                var item = frontier.Min;
                frontier.Remove(item);
                var current = search[item.node];
                if (current.Depth >= 18) continue;
                RejoinPoint(view, path, current.Position, out _, out var heading);
                float align = Vector3.SignedAngle(current.Rotation * Vector3.forward, heading, Vector3.up)
                    * Mathf.Deg2Rad / ArcLength;
                for (int gear = 1; gear >= -1; gear -= 2)
                for (int steer = -2; steer <= 3; steer++)
                {
                    float curvature = steer == 3 ? Mathf.Clamp(gear * align, -MaxCurvature, MaxCurvature)
                        : steer * MaxCurvature * .5f;
                    var next = StepArc(current, item.node, gear, curvature);
                    var cell = (Mathf.RoundToInt(next.Position.x * 5), Mathf.RoundToInt(next.Position.z * 5),
                        Mathf.RoundToInt(next.Rotation.eulerAngles.y / 3), gear);
                    if (visited.Contains(cell) || !ArcClear(body, current, ref next)) continue;
                    visited.Add(cell);
                    var target = RejoinPoint(view, path, next.Position, out _, out var tangent);
                    float error = Score(next, target, tangent);
                    int id = search.Count;
                    search.Add(next);
                    if (Aligned(next.Position, next.Rotation, target, tangent))
                    {
                        best = id;
                        goto Found;
                    }
                    if (error < bestScore - .08f)
                    {
                        best = id;
                        bestScore = error;
                    }
                    frontier.Add((next.Cost + error * 2.6f, id));
                }
            }
            Found:
            if (TraceManeuvers) Debug.Log($"INCIDENT plan t={time:F2} nodes={search.Count} best={best} gear={search[best].Gear} goal={goal:F2}");
            if (best == 0) return;
            for (int i = best; i > 0; i = search[i].Parent) motor.Steps.Push(search[i]);
            motor.Last = body.position;
            motor.Progress = 0;
            motor.ReplanAt = float.PositiveInfinity;
            rolling ??= new PhysicsMaterial("NPC rolling contact")
            {
                dynamicFriction = 0, staticFriction = 0, frictionCombine = PhysicsMaterialCombine.Minimum
            };
            body.GetComponent<BoxCollider>().sharedMaterial = rolling;
            body.sleepThreshold = 0;
            body.WakeUp();

            static float Score(Arc arc, Vector3 target, Vector3 heading) =>
                Vector3.Distance(arc.Position, target) +
                Vector3.Angle(arc.Rotation * Vector3.forward, heading) * Mathf.Deg2Rad / MaxCurvature;
        }

        private bool ArcClear(Rigidbody body, Arc current, ref Arc next)
        {
            // A recovery may retreat from tracks but cannot plan a new crossing.
            if (traffic.Network.Rail is { } rail)
            {
                foreach (var crossing in rail.Crossings)
                {
                    var offset = next.Position - CityGeometry.Unity(crossing.Position);
                    float reach = crossing.HalfWidth + 8;
                    if (offset.sqrMagnitude > reach * reach) continue;
                    var track = CityGeometry.Unity(rail.Point(crossing.Light, crossing.Along + 1) -
                        rail.Point(crossing.Light, crossing.Along - 1));
                    var normal = Vector3.Cross(Vector3.up, track).normalized;
                    float to = Vector3.Dot(offset, normal);
                    float from = to + Vector3.Dot(current.Position - next.Position, normal);
                    if (to * from < 0 || Mathf.Abs(to) < 4 && Mathf.Abs(to) < Mathf.Abs(from)) return false;
                }
            }
            if (!Physics.Raycast(next.Position + Vector3.up * .4f, Vector3.down, out var hit,
                1.36f, PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .89f) return false;
            next.Position.y = hit.point.y + .54f;
            next.Rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(next.Rotation * Vector3.forward, hit.normal), hit.normal);
            return ProxySpaceClear(next.Position, next.Rotation, body) &&
                ProxySpaceClear((current.Position + next.Position) * .5f,
                    Quaternion.Slerp(current.Rotation, next.Rotation, .5f), body);
        }

        private void ReleaseMotor(View view)
        {
            if (view.Maneuver == null) return;
            view.Body.sleepThreshold = view.Maneuver.SleepThreshold;
            view.Body.GetComponent<BoxCollider>().sharedMaterial = null;
            view.Maneuver = null;
        }

        private void DriveRecovery(View view)
        {
            var motor = view.Maneuver;
            if (motor.Steps.Count == 0) return;
            var body = view.Body;
            float dt = Time.fixedDeltaTime;
            if (Mathf.Abs(Vector3.Dot(body.linearVelocity, body.rotation * Vector3.right)) > .4f ||
                (body.position - motor.Last).sqrMagnitude > .25f || body.linearVelocity.magnitude > 3 ||
                body.angularVelocity.magnitude > 1 || (body.rotation * Vector3.up).y < .85f ||
                !Physics.Raycast(body.position + Vector3.up * .2f, Vector3.down, out var hit, 1,
                    PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .89f)
            {
                // A second impact or lost ground contact returns control to physics.
                ReleaseMotor(view);
                view.ImpactTime = time;
                return;
            }

            var f = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, hit.normal).normalized;
            motor.Progress += Mathf.Max(0, Vector3.Dot(body.position - motor.Last, f) * motor.Gear);
            motor.Last = body.position;
            var arc = motor.Steps.Peek();
            float speed = Vector3.Dot(body.linearVelocity, f);
            float remaining = ArcLength - motor.Progress;
            if (TraceManeuvers && traffic.Tick % 20 == 0)
                Debug.Log($"INCIDENT arc t={time:F2} gear={arc.Gear} speed={speed:F3} remaining={remaining:F2} pos={body.position:F2}");
            // Stop before changing gear. Recheck moving traffic during the maneuver.
            bool blocked = !ProxySpaceClear(arc.Position, arc.Rotation, body);
            bool end = remaining < .025f;
            if (end && !blocked && motor.Steps.Count > 1)
            {
                motor.Steps.Pop();
                if (motor.Steps.Peek().Gear == arc.Gear || Mathf.Abs(speed) < .05f)
                {
                    motor.Progress = 0;
                    arc = motor.Steps.Peek();
                    remaining = ArcLength;
                    end = false;
                }
                else motor.Steps.Push(arc);
            }
            if ((end || blocked) && Mathf.Abs(speed) < .05f)
            {
                ReleaseMotor(view);
                return;
            }

            motor.Gear = arc.Gear;
            float stoppingDistance = remaining;
            if (!end && !blocked)
            {
                bool first = true;
                foreach (var step in motor.Steps)
                {
                    if (first) { first = false; continue; }
                    if (step.Gear != arc.Gear || !ProxySpaceClear(step.Position, step.Rotation, body)) break;
                    stoppingDistance += ArcLength;
                    if (stoppingDistance > 2) break;
                }
            }
            float target = (end || blocked) ? 0 : arc.Gear * Mathf.Min(arc.Gear > 0 ? 1.8f : 1.25f,
                Mathf.Sqrt(2 * Braking * Mathf.Max(0, stoppingDistance - .01f)));
            float signedSpeed = Mathf.MoveTowards(speed, target, dt * (Mathf.Abs(target) < Mathf.Abs(speed) ? Braking : 1.8f));
            // Preserve the suspension/contact velocity. Yaw follows signed travel,
            // so steering reverses when backing up and stops when stationary.
            body.linearVelocity = f * signedSpeed + Vector3.Project(body.linearVelocity, hit.normal);
            body.angularVelocity = Vector3.ProjectOnPlane(body.angularVelocity, hit.normal) +
                hit.normal * (signedSpeed * arc.Curvature);
        }
    }
}
