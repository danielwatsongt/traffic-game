using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class TrafficBridge
    {
        private View pursuer;
        private float pursuitEnd, stuckSince, reverseUntil;
        public float PursuitSeconds = 30;
        public string PursuitStatus { get; private set; } = "P · debug pursuit";
        public bool Pursuing => pursuer != null;

        // Deliberately absent from the Director registry. A debug activation is an
        // explicit scenario input. Never convert an ordinary visible driver in place.
        public bool StartPursuit(Camera camera)
        {
            if (observeOnly || camera == null || pursuer != null) return false;
            if (traffic.Character(Roster.Zach.Id) != null)
            {
                PursuitStatus = "Zach is already in the world. Restart to repeat.";
                return false;
            }
            var planes = GeometryUtility.CalculateFrustumPlanes(camera);
            var graph = traffic.Network;
            var options = new List<(float cost, int id, float at)>();
            var position = player.Body.position;
            var rear = position - player.Body.rotation * Vector3.forward * 72;
            foreach (var lane in graph.Lanes)
            {
                if (lane.Length < 55 || lane.Auxiliary || lane.LeftPocket) continue;
                float at = Mathf.Clamp(lane.Project(CityGeometry.Numeric(rear), out _), 8, lane.Length - 41);
                var point = CityGeometry.Unity(lane.At(at, out var heading)) + Vector3.up * .65f;
                var delta = position - point;
                if (delta.sqrMagnitude < 50 * 50 || delta.sqrMagnitude > 145 * 145 ||
                    Mathf.Abs(delta.y) > 9 || GeometryUtility.TestPlanesAABB(planes, new Bounds(point, Vector3.one * 6))) continue;
                var forward = CityGeometry.Unity(heading);
                float alignment = Vector3.Dot(delta.normalized, forward);
                if (alignment < .15f || !ProxySpaceClear(point, Quaternion.LookRotation(forward), null)) continue;
                options.Add((delta.magnitude + 50 * (1 - alignment), lane.Id, at));
            }
            options.Sort();
            foreach (var option in options)
            {
                var driver = traffic.TryDeploy(Roster.Zach, option.id, option.at, graph.Work, true) ??
                    traffic.TryDeploy(Roster.Zach, option.id, option.at, graph.Home, true);
                if (driver == null) continue;
                UpdateViews();
                var view = views[driver.Id];
                EnterPhysics(view);
                BeginPursuit(view);
                return true;
            }
            PursuitStatus = "P · no clear hidden approach or fleet slot. Try farther along the road.";
            return false;
        }

        private void BeginPursuit(View view)
        {
            pursuer = view;
            pursuitEnd = time + Mathf.Clamp(PursuitSeconds, 1, 120);
            stuckSince = time;
            reverseUntil = time;
            rolling ??= new PhysicsMaterial("NPC rolling contact")
            {
                dynamicFriction = 0, staticFriction = 0, frictionCombine = PhysicsMaterialCombine.Minimum
            };
            view.Body.GetComponent<BoxCollider>().sharedMaterial = rolling;
            view.Body.linearDamping = .07f;
            view.Body.WakeUp();
            PursuitStatus = $"Pursuing · {view.Car.Character.Name} · #{view.Car.Id}";
            Debug.Log($"PURSUIT start tick={traffic.Tick} lane={view.Car.Lane} at={view.Car.Along:R}");
        }

        public void StopPursuit()
        {
            if (pursuer == null) return;
            var view = pursuer;
            pursuer = null;
            view.Body.linearDamping = .47f;
            view.Body.GetComponent<BoxCollider>().sharedMaterial = null;
            view.ImpactTime = time;
            PursuitStatus = "Pursuit ended · ordinary collision recovery";
            Debug.Log($"PURSUIT release tick={traffic.Tick} separation={Vector3.Distance(view.Body.position, Center):F1}");
        }

        // Physical controller, deliberately separate from the short rejoin maneuvers.
        // Predict a crossing point for side approaches. Opposing and perpendicular
        // traffic remains solid, and the car cannot steer or accelerate while airborne.
        private void DrivePursuit()
        {
            if (pursuer == null) return;
            var body = pursuer.Body;
            var delta = player.Body.position - body.position;
            if (time >= pursuitEnd || delta.sqrMagnitude > 360 * 360)
            {
                StopPursuit();
                return;
            }
            if (!Physics.Raycast(body.position, Vector3.down, out var hit, .9f, PlayerCar.GroundLayers) ||
                Vector3.Dot(body.rotation * Vector3.up, hit.normal) < .7f) return;
            var forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, hit.normal).normalized;
            var right = Vector3.Cross(hit.normal, forward);
            float speed = Vector3.Dot(body.linearVelocity, forward);
            float lead = Mathf.Clamp(delta.magnitude / (12 + Mathf.Abs(speed)), 0, 1.1f);
            var intercept = Vector3.ProjectOnPlane(delta + player.Body.linearVelocity * lead, hit.normal);
            float turn = Vector3.SignedAngle(forward, intercept, hit.normal) * Mathf.Deg2Rad;
            if (Mathf.Abs(speed) > 1 || time < reverseUntil) stuckSince = time;
            if (time - stuckSince > 1.4f || (Mathf.Abs(turn) > 2.1f && speed > 0 && speed < 1))
            {
                reverseUntil = time + 1.2f;
                stuckSince = time;
            }
            bool reverse = time < reverseUntil;
            float desired = reverse ? -4 : Mathf.Lerp(32, 5, Mathf.Clamp01(Mathf.Abs(turn)));
            float thrust = Mathf.Clamp((desired - speed) * 2, -7, 5.8f);
            float slip = Vector3.Dot(body.linearVelocity, right);
            float yaw = Mathf.Clamp(turn * 2.4f, -1, 1) * Mathf.Min(Mathf.Abs(speed) / 5,
                7.5f / Mathf.Max(1, Mathf.Abs(speed))) * (reverse ? -1 : 1);
            float angular = Vector3.Dot(body.angularVelocity, hit.normal);
            body.AddTorque(hit.normal * Mathf.Clamp((yaw - angular) * 8, -4, 4), ForceMode.Acceleration);
            body.AddForce(Vector3.ClampMagnitude(forward * thrust - right * (slip * 9), 8.5f), ForceMode.Acceleration);
        }
    }
}
