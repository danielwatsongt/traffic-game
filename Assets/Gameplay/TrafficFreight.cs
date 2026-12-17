using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class TrafficBridge
    {
        private void DressSemi(GameObject root)
        {
            // The parent tracks the same reference point as the lane occupancy.
            // Only the two articulated hulls participate in vehicle contacts.
            root.transform.localScale = Vector3.one;
            var aligned = root.GetComponent<BoxCollider>();
            aligned.size = new Vector3(FreightRig.Width, 3.9f, FreightRig.Length);
            aligned.enabled = false;
            root.GetComponent<Renderer>().enabled = false;
            Transform Part(string name, Transform owner, Vector3 p, Vector3 size, Material paint, bool solid = false)
            {
                var item = geometry.Box(name, Vector3.zero, size, paint);
                item.transform.SetParent(owner, false);
                item.transform.localPosition = p;
                item.GetComponent<BoxCollider>().enabled = solid;
                return item.transform;
            }
            var front = new GameObject("Tractor").transform;
            var rear = new GameObject("Trailer").transform;
            front.SetParent(root.transform, false);
            rear.SetParent(root.transform, false);
            Part("Frame", front, Vector3.zero, new Vector3(FreightRig.Width, 1.08f, FreightRig.TractorLength), geometry.Dark, true);
            Part("Cab", front, new Vector3(0, 1.5f, 1.14f), new Vector3(2.5f, 2.8f, 3.55f), Paint(0xa53020), true);
            Part("Windscreen", front, new Vector3(0, 1.8f, 2.93f), new Vector3(2.27f, .85f, .09f), geometry.Dark);
            Part("Container", rear, new Vector3(0, 1.87f, 0), new Vector3(FreightRig.Width, 3, FreightRig.TrailerLength), geometry.Concrete, true);
            Part("Running gear", rear, new Vector3(0, .05f, -2.3f), new Vector3(2.32f, 1.13f, 7.2f), geometry.Dark, true);
            Part("Freight stripe", rear, new Vector3(0, 1.72f, 0), new Vector3(2.58f, .43f, 12.26f), geometry.Paint);
            Part("Rear lights", rear, new Vector3(0, .54f, -6.12f), new Vector3(2.42f, .14f, .07f), Paint(0xff4629));
        }

        private static void PoseSemi(View view)
        {
            var rig = view.Car.Rig;
            var trailerHeading = Quaternion.Inverse(Quaternion.LookRotation(CityGeometry.Unity(rig.TractorForward))) *
                Quaternion.LookRotation(CityGeometry.Unity(rig.TrailerForward));
            // Keep both half-frames on one fifth wheel while smoothing the parent.
            // Incident physics keeps this compound hull at the impact angle.
            view.Tractor.localPosition = Vector3.forward * 5.5f;
            view.Trailer.localRotation = trailerHeading;
            view.Trailer.localPosition = Vector3.forward * 2.4f - trailerHeading * Vector3.forward * 4.8f;
        }
    }
}
