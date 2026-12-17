using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        // Independent of GPS recovery, route choice and Director enablement.
        private readonly HashSet<int> nearPlayer = new();
        public int WrongWayLane { get; private set; } = -1;
        public float WrongWayAlong { get; private set; }
        public bool TurningIntoRamp { get; private set; }
        public int HeadOnReactions { get; private set; }
        public int PullOvers { get; private set; }
        public Func<Driver, Vector3, Vector3, bool> EvasionClear;
        private readonly int responseSeed;

        // Stable per driver, independent of update order and traffic RNG draws.
        private float Response(int id, uint salt)
        {
            unchecked
            {
                uint x = (uint)responseSeed ^ (uint)id * 0x9e3779b9u ^ salt;
                x = (x ^ (x >> 16)) * 0x7feb352du;
                x = (x ^ (x >> 15)) * 0x846ca68bu;
                return (x ^ (x >> 16)) / 4294967296f;
            }
        }

        private float closingSpeed, playerOffset;
        private int lastClosingTick = -100;

        private void ObserveOncoming()
        {
            int previous = WrongWayLane;
            WrongWayLane = -1;
            TurningIntoRamp = false;
            foreach (var body in PhysicalFootprints)
            {
                if (!body.IsPlayer) continue;
                Network.Nearby(body.Position, 18, nearPlayer);
                float best = float.PositiveInfinity;
                foreach (int id in nearPlayer)
                {
                    var lane = Network.Lanes[id];
                    if (Network.PlayerOnly(lane) || lane.ChicaneCenter >= 0) continue;
                    float at = lane.Project(body.Position, out var point);
                    lane.At(at, out var forward);
                    var delta = body.Position - point;
                    if (Math.Abs(delta.Y) > 2.1f) continue;
                    var right = Vector3.Normalize(new Vector3(forward.Z, 0, -forward.X));
                    float side = Vector3.Dot(delta, right);
                    float align = Vector3.Dot(body.Heading, forward);
                    float speed = -Vector3.Dot(body.Velocity, forward);
                    // A slow turn across the downstream ramp mouth can be seen
                    // while the upstream part of the ramp is still behind the camera.
                    bool turning = lane.Class == RoadClass.Ramp && lane.Length - at < 10 &&
                        Math.Abs(side) < 6 && Math.Abs(Vector3.Dot(delta, forward)) < 9 &&
                        Network.Controls[lane.To] == Control.Merge && align < .25f &&
                        body.Velocity.LengthSquared() < 16 * 16 &&
                        Vector3.Dot(body.Velocity, right) * Math.Sign(side) < -1.2f &&
                        Vector3.Dot(body.Heading, right) * Math.Sign(side) < -.55f;
                    if (!turning && (align > -.65f || Math.Abs(side) > lane.Width * .5f + .15f ||
                        Math.Abs(Vector3.Dot(delta, forward)) > 2.5f ||
                        speed < 2 && !(previous == id && Tick - lastClosingTick <= 25 && speed > -1))) continue;
                    float score = delta.LengthSquared() + (turning ? 10 : 0);
                    if (score > best || score == best && id > WrongWayLane) continue;
                    best = score;
                    WrongWayLane = id;
                    WrongWayAlong = at;
                    TurningIntoRamp = turning;
                    closingSpeed = Math.Max(0, speed);
                    playerOffset = side;
                }
                if (WrongWayLane >= 0 && (TurningIntoRamp || closingSpeed >= 2)) lastClosingTick = Tick;
                return;
            }
        }

        private float ReactToOncoming(Driver car, float acceleration)
        {
            car.EvasionTarget = 0;
            var lane = Network.Lanes[car.Lane];
            float gap = WrongWayAlong - car.Along;
            float closing = car.Speed + closingSpeed;
            if (WrongWayLane != car.Lane || TurningIntoRamp || gap < -4 || gap > 150 ||
                gap > Math.Max(12, closing * 4.5f))
            {
                car.HeadOnResponse = null;
                return acceleration;
            }

            // Named styles and ordinary drivers' persistent traits affect how
            // early they yield. Never weaken normal following or emergency braking.
            var style = car.Character?.Style ?? DrivingStyle.Ordinary;
            float caution = style switch
            {
                DrivingStyle.Cautious => 1,
                DrivingStyle.Aggressive or DrivingStyle.Competitive => .12f,
                DrivingStyle.Distracted => .04f,
                DrivingStyle.Indecisive => .48f,
                DrivingStyle.Rider => .85f,
                _ => Math.Clamp(.7f * car.Courtesy + .3f * (car.Headway - 1), 0, 1)
            };
            float ttc = Math.Max(0, gap - 5) / Math.Max(1, closing);
            float notice = 1.55f + 1.65f * caution + 1.3f * Response(car.Id, 1);
            float delay = (.15f + .85f * Response(car.Id, 2)) * (1 - .75f * caution);
            if (ttc > Math.Max(.85f, notice - delay) && car.HeadOnResponse == null) return acceleration;
            float resolve = Response(car.Id, 3);
            car.EvasionRate = 1.05f + .68f * resolve;
            if (car.HeadOnResponse == null) HeadOnReactions++;
            bool panic = style == DrivingStyle.Distracted || style == DrivingStyle.Indecisive;
            car.HeadOnResponse = panic ? "Panic braking" : "Yielding to oncoming car";
            float brake = panic ? 7.8f : Math.Clamp(car.Speed / Math.Max(.5f, ttc - .45f), 2, 7.5f);
            if (acceleration > -brake)
            {
                acceleration = -brake;
                car.BrakeReason = car.HeadOnResponse;
            }

            // Hold the chosen line through the encounter.
            car.EvasionTarget = car.Evasion;
            if (car.PreviousLane >= 0 || car.SurfaceCommitted || car.Splitting || car.Motorcycle ||
                IncidentHold(car) || SplitReserved(car.Lane, car.Along, 25) ||
                RailExclusion(car.Lane, car.Along, 25) || car.Along < 10 || lane.Length - car.Along < 12 ||
                gap < 5 || resolve < .16f && caution < .6f || panic && ttc > 1.25f ||
                ttc > notice - delay - (1 - resolve) * (1 - caution) * 1.1f && ttc > .75f) return acceleration;

            // Move away from the player's line. Stay within the lane except on
            // the paved outside shoulder of a ramp. Never cross a neighboring lane.
            int sign = car.Evasion != 0 ? Math.Sign(car.Evasion) :
                Math.Abs(playerOffset) > .35f ? -Math.Sign(playerOffset) :
                lane.Class == RoadClass.Ramp && caution > .8f ? 1 :
                Response(car.Id, 4) < .5f ? -1 : 1;
            if (TrySide(sign) || car.Evasion != 0 || Math.Abs(playerOffset) > .35f) return acceleration;
            TrySide(-sign);
            return acceleration;

            bool TrySide(int sign)
            {
                float shoulder = sign > 0 && lane.Class == RoadClass.Ramp && Network.OutsideLane[lane.Id] == lane.Id
                    ? Network.Constraints(lane.Id, car.Along).Shoulder : 0;
                float room = lane.Width * .5f + shoulder - car.Width * .5f - .38f;
                float offset = sign * Math.Min(Math.Max(0, room), .55f + 1.65f * caution);
                if (sign * (offset - car.LaneOffset) <= 0 || car.Evasion * sign < 0) return false;
                var target = LanePose(lane, car.Along, offset, out var bearing);
                if (EvasionClear != null && !EvasionClear(car, target, bearing)) return false;
                car.EvasionTarget = offset - car.LaneOffset;
                car.HeadOnResponse = "Pulling aside";
                return true;
            }
        }

        private void SteerAside(Driver car, float progress)
        {
            // Couple lateral movement to actual rolling distance. No sideways
            // sliding while stopped. The lane pose tapers to zero at junctions.
            float max = Math.Min(car.EvasionRate * Dt, .17f * progress);
            float step = Math.Clamp(car.EvasionTarget - car.Evasion, -max, max);
            if (car.Evasion == 0 && step != 0) PullOvers++;
            car.Evasion += step;
            float slope = progress > .01f ? step / progress : 0;
            car.EvasionSlope += Math.Clamp(slope - car.EvasionSlope, -.035f, .035f);
        }
    }
}
