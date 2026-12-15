using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Presentation
{
    internal static class RoadAccess
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[20];

        // Probe only static obstacles. Queues and scheduled trains can move away.
        // Use the nearest supporting surface at the expected height so an upper
        // deck cannot masquerade as a ramp to the road beneath it.
        public static bool Clear(N3 from, N3 to)
        {
            var a = new Vector3(from.X, from.Y, from.Z);
            var b = new Vector3(to.X, to.Y, to.Z);
            var delta = b - a;
            delta.y = 0;
            float length = delta.magnitude;
            if (length < .1f) return Mathf.Abs(a.y - b.y) <= 1.5f;
            var orientation = Quaternion.LookRotation(delta);
            const int ground = Gameplay.PlayerCar.GroundLayers;
            int steps = Mathf.Clamp(Mathf.CeilToInt(length / 3), 1, 140);
            var last = a - Vector3.up * .55f;
            for (int i = 1; i <= steps; i++)
            {
                var p = Vector3.Lerp(a, b, (float)i / steps);
                p.y = last.y;
                if (!Physics.Raycast(p + Vector3.up * 1.55f, Vector3.down, out var hit, 3.1f,
                    ground, QueryTriggerInteraction.Ignore) || hit.normal.y < .86f ||
                    Mathf.Abs(hit.point.y - last.y) > .48f + .32f * length / steps) return false;
                var segment = hit.point - last;
                float distance = segment.magnitude;
                if (distance < .001f) return false;
                int count = Physics.BoxCastNonAlloc(last + Vector3.up * .93f,
                    new Vector3(.87f, .62f, .05f), segment / distance, Hits, orientation,
                    distance, ~ground, QueryTriggerInteraction.Ignore);
                if (count == Hits.Length) return false;
                for (int k = 0; k < count; k++)
                    if (!Hits[k].rigidbody || Hits[k].rigidbody.TryGetComponent<Gameplay.ParkedVehicle>(out _))
                        return false;
                last = hit.point;
            }
            return Mathf.Abs(last.y - b.y) < .8f;
        }
    }
}
