using System;
using System.Numerics;

namespace Commute.Simulation
{
    // Tractor and trailer share a fifth wheel. Driver.Along remains the centre of
    // the 17 m aligned footprint, so spacing works with the existing lane index.
    public sealed class FreightRig
    {
        public const float Length = 17, Width = 2.55f, TractorLength = 6, TrailerLength = 12.2f;
        private const float HitchOffset = 2.4f, AxleDistance = 8.3f;
        internal const int MergeTicks = 55, TailTicks = 20;
        public readonly bool Loaded;
        public readonly float MassKg, PowerW;
        public readonly int Origin;
        public Vector3 TractorCenter { get; private set; }
        public Vector3 TractorForward { get; private set; }
        public Vector3 TrailerCenter { get; private set; }
        public Vector3 TrailerForward { get; private set; }
        public Vector3 PreviousTractorCenter { get; private set; }
        public Vector3 PreviousTrailerCenter { get; private set; }
        public Vector3 Hitch => TractorCenter - TractorForward * (5.5f - HitchOffset);
        public float Articulation => MathF.Acos(Math.Clamp(Vector3.Dot(TractorForward,TrailerForward),-1,1));

        internal FreightRig(int origin, bool loaded, float performance, Vector3 center, Vector3 forward)
        {
            Origin = origin;
            Loaded = loaded;
            MassKg = loaded ? 34500 : 14500;
            PowerW = 280000 * performance;
            TractorForward = TrailerForward = forward;
            TractorCenter = PreviousTractorCenter = center + forward * 5.5f;
            TrailerCenter = PreviousTrailerCenter = Hitch - forward * (Length * .5f + HitchOffset - TrailerLength * .5f);
        }

        internal void Advance(Vector3 center, Vector3 direction)
        {
            var axle = Hitch - TrailerForward * AxleDistance;
            PreviousTractorCenter = TractorCenter;
            PreviousTrailerCenter = TrailerCenter;
            var travel = center - (TractorCenter - TractorForward * 5.5f);
            // Rotate only as the tractor travels. An immediate heading change at
            // a lane sample must not sweep a stationary trailer through traffic.
            float distance = travel.Length();
            if (distance < .00001f) return;
            TractorForward = Vector3.Normalize(Vector3.Lerp(TractorForward,direction,Math.Min(1,distance / 1.8f)));
            TractorCenter = center + TractorForward * 5.5f;
            TrailerForward = Vector3.Normalize(Hitch - axle);
            TrailerCenter = Hitch - TrailerForward * (Length * .5f + HitchOffset - TrailerLength * .5f);
        }

        // The fifth wheel is 1.3 m behind the front edge of the box.
        // Grades are the vertical component of a unit road tangent.
        public float AvailableAcceleration(float speed, float grade)
        {
            float drive = Math.Min(Loaded ? 1.18f : 1.85f,PowerW / Math.Max(2,speed) / MassKg);
            return drive - 9.81f * (grade + .007f) - 4.2f * speed * speed / MassKg;
        }

        public float Limit(float speed, float requested, float grade)
        {
            float available = AvailableAcceleration(speed,grade);
            float cap = grade < -.025f ? (Loaded ? 23 : 25) + 62 * (grade + .025f) : 28;
            float braking = Math.Min(0,(cap - speed) / 2);
            float controlled = speed > cap ? Math.Min(requested,braking) : requested;
            // Preserve emergency and car-following braking when more restrictive.
            return Math.Min(controlled,Math.Max(speed < 1 ? .15f : -2.8f,available));
        }
    }
}
