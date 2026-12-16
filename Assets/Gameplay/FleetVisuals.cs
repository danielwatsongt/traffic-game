using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class TrafficBridge
    {
        // The pool key also fixes the collision proxy, mass and character trim.
        private Stack<View> Pool(Driver car)
        {
            string key = car.Character?.Id ?? (car.Kind switch
            {
                VehicleKind.Bike => "@bike", VehicleKind.Police => "@police",
                VehicleKind.Truck => "@truck", _ => "@car"
            });
            if (!pools.TryGetValue(key, out var pool)) pools.Add(key, pool = new Stack<View>());
            return pool;
        }

        private readonly Dictionary<uint, Material> fleetPaint = new();

        private Material Paint(uint rgb)
        {
            if (!fleetPaint.TryGetValue(rgb, out var paint))
                fleetPaint[rgb] = paint = CityGeometry.Tint(geometry.Paint,
                    new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
            return paint;
        }

        private void DressVehicle(GameObject vehicle, Driver car)
        {
            if (car.Character == null && car.Kind == VehicleKind.Car)
            {
                geometry.AddVehicleTrim(vehicle, false);
                return;
            }

            var color = Paint(car.Character?.Color ?? (car.Kind == VehicleKind.Truck ? 0x267657u :
                car.Kind == VehicleKind.Police ? 0xf7faffu : 0xe28c23u));
            var body = vehicle.GetComponent<Renderer>();
            body.sharedMaterial = color;
            var dark = geometry.Dark;
            var white = Paint(0xfafae8);
            if (car.Motorcycle)
            {
                body.enabled = false;
                for (int end = -1; end <= 1; end += 2)
                {
                    var wheel = Part("Tire", 0, -.2f, .34f * end, .86f, .13f, .31f, dark, PrimitiveType.Cylinder);
                    wheel.transform.localRotation = Quaternion.Euler(0, 0, 90);
                }
                Part("Fairing", 0, .11f, -.02f, .7f, .45f, .73f, color);
                Part("Seat", 0, .32f, -.12f, .6f, .1f, .38f, dark);
                Part("Rider", 0, .55f, -.03f, .57f, .49f, .2f, dark);
                Part("Helmet", 0, .9f, .045f, .49f, .36f, .18f, color, PrimitiveType.Sphere);
                Part("Bars", 0, .45f, .18f, .98f, .07f, .05f, dark);
                Part("Tail lamp", 0, .24f, -.39f, .33f, .1f, .04f, Paint(0xff2520));
                if (car.Kind == VehicleKind.Police)
                {
                    Part("Shield", 0, .43f, .25f, .82f, .5f, .08f, white);
                    Part("Police left", -.34f, .39f, -.31f, .3f, .21f, .16f, Paint(0xff2828));
                    Part("Police right", .34f, .39f, -.31f, .3f, .21f, .16f, Paint(0x2988ff));
                }
            }
            else
            {
                geometry.AddVehicleTrim(vehicle, false);
                var cabin = vehicle.transform.Find("Cabin");
                if (car.Kind == VehicleKind.Truck)
                {
                    cabin.localPosition = new Vector3(0, .81f, .348f);
                    cabin.localScale = new Vector3(.93f, .73f, .26f);
                    Part("Compactor", 0, 1, -.14f, .99f, 1.24f, .68f, color);
                    Part("Hopper", 0, .8f, -.49f, .88f, .9f, .03f, dark);
                    Part("Hazard band", 0, .18f, -.51f, .94f, .15f, .02f, Paint(0xffc641));
                }
                else
                {
                    var style = car.Character.Style;
                    if (style == DrivingStyle.Competitive)
                    {
                        cabin.localScale = new Vector3(.82f, .12f, .44f);
                        Part("Windshield", 0, .65f, .15f, .78f, .3f, .04f, dark);
                    }
                    if (style == DrivingStyle.Aggressive)
                    {
                        cabin.localPosition = new Vector3(0, .76f, .11f);
                        cabin.localScale = new Vector3(.94f, .62f, .37f);
                        Part("Bed", 0, .51f, -.28f, .81f, .04f, .37f, dark);
                    }
                    if (style == DrivingStyle.Distracted || style == DrivingStyle.Indecisive)
                    {
                        cabin.localScale = new Vector3(.9f, .57f, .72f);
                        Part("Roof", 0, .91f, -.075f, .93f, .08f, .72f, color);
                    }
                }
            }
            if (car.Character == null) return;
            vehicle.name = car.Character.Name + " - " + car.Character.Model;
            Part("Plate", 0, .04f, -.504f, car.Motorcycle ? .76f : .4f, .23f, .01f, white);
            var lettering = new GameObject("Plate lettering");
            lettering.transform.SetParent(vehicle.transform, false);
            lettering.transform.localRotation = Quaternion.Euler(0, 180, 0);
            lettering.transform.localPosition = new Vector3(0, .04f, -.513f);
            lettering.transform.localScale = new Vector3(.72f / car.Width, 1, 1);
            var label = lettering.AddComponent<TextMesh>();
            label.fontSize = 72;
            label.characterSize = .029f;
            label.anchor = TextAnchor.MiddleCenter;
            label.color = Color.black;
            label.text = car.Character.Plate;

            GameObject Part(string name, float x, float y, float z, float w, float h, float d,
                Material material, PrimitiveType type = PrimitiveType.Cube)
            {
                var part = GameObject.CreatePrimitive(type);
                var collider = part.GetComponent<Collider>();
                collider.enabled = false;
                Object.Destroy(collider);
                part.name = name;
                part.transform.SetParent(vehicle.transform, false);
                part.transform.localPosition = new Vector3(x, y, z);
                part.transform.localScale = new Vector3(w, h, d);
                part.GetComponent<Renderer>().sharedMaterial = material;
                return part;
            }
        }
    }
}
