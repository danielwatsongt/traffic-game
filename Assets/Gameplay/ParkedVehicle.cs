using System.Collections.Generic;
using UnityEngine;

namespace Commute.Gameplay
{
    // No driver, route, or rejoin timer. PhysX transfers the incoming impulse
    // to the actual parked body, including impacts from another displaced car.
    public sealed class ParkedVehicle : MonoBehaviour
    {
        private Rigidbody body;
        private List<Rigidbody> displaced;
        private Vector3 start;
        private Quaternion orientation;
        private bool hit;

        internal void Initialize(Rigidbody vehicle, List<Rigidbody> impacts)
        {
            body = vehicle;
            displaced = impacts;
            start = transform.position;
            orientation = transform.rotation;
            body.Sleep();
        }

        internal void ResetPose()
        {
            hit = false;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = start;
            body.rotation = orientation;
            body.Sleep();
        }

        private void OnCollisionEnter(Collision contact)
        {
            if (hit || !contact.rigidbody) return;
            hit = true;
            displaced.Add(body);
        }
    }

    public sealed partial class CityGeometry
    {
        private readonly List<ParkedVehicle> parkedCars = new();
        internal readonly List<Rigidbody> DisplacedParking = new();

        internal void ResetParkedCars()
        {
            DisplacedParking.Clear();
            foreach (var car in parkedCars) car.ResetPose();
        }

        internal Rigidbody AddParkedCar(string name, Vector3 ground, Quaternion orientation,
            Material paint, float length)
        {
            // Keep the complete model out of the baked scenery meshes so no
            // stationary image of a displaced car survives at its old position.
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(root, false);
            obj.transform.SetPositionAndRotation(ground + orientation * Vector3.up * .54f, orientation);
            obj.transform.localScale = new Vector3(1.8f, 1.08f, length);
            obj.GetComponent<Renderer>().sharedMaterial = paint;
            AddVehicleTrim(obj, true);
            for (int side = -1; side <= 1; side += 2)
            {
                var lens = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lens.name = "Reflector";
                DisableVisualCollider(lens);
                lens.transform.SetParent(obj.transform, false);
                lens.transform.localPosition = new Vector3(.36f * side, .10f, -.502f);
                lens.transform.localScale = new Vector3(.21f, .17f, .014f);
                lens.GetComponent<Renderer>().sharedMaterial = red;
            }
            var body = obj.AddComponent<Rigidbody>();
            body.mass = 1350;
            body.centerOfMass = new Vector3(0, -.12f, 0);
            body.linearDamping = .47f;
            body.angularDamping = 1.8f;
            body.maxDepenetrationVelocity = 2.5f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var parked = obj.AddComponent<ParkedVehicle>();
            parked.Initialize(body, DisplacedParking);
            parkedCars.Add(parked);
            return body;
        }

        internal void AddVehicleTrim(GameObject obj, bool parked)
        {
            var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            if (!parked) DisableVisualCollider(roof);
            roof.name = parked ? "Stationary cabin" : "Cabin";
            roof.transform.SetParent(obj.transform, false);
            roof.transform.localPosition = new Vector3(0, .61f, -.075f);
            roof.transform.localScale = new Vector3(.82f, .36f, .49f);
            roof.GetComponent<Renderer>().sharedMaterial = Dark;
            for (int i = 0; i < 4; i++)
            {
                var tire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tire.name = "Traffic tire";
                DisableVisualCollider(tire);
                tire.transform.SetParent(obj.transform, false);
                tire.transform.localPosition = new Vector3(i % 2 == 0 ? -.49f : .49f, -.33f,
                    i < 2 ? .32f : -.32f);
                tire.transform.localRotation = Quaternion.Euler(0, 0, 90);
                tire.transform.localScale = new Vector3(.43f, .075f, .145f);
                tire.GetComponent<Renderer>().sharedMaterial = Dark;
            }
        }

        private static void DisableVisualCollider(GameObject visual)
        {
            // Manual validation can run many physics ticks before Destroy is flushed.
            var collider = visual.GetComponent<Collider>();
            collider.enabled = false;
            UnityEngine.Object.Destroy(collider);
        }

    }
}
