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
                VehicleKind.Truck => "@truck", VehicleKind.Semi => "@semi", _ => "@car"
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

        private AudioClip revClip;
        private void AttachCharacter(View view, Driver car)
        {
            var style = car.Character.Style;
            if (style == DrivingStyle.Indecisive)
            {
                view.SignalLeft = view.Body.transform.Find("Left flasher").GetComponent<Renderer>();
                view.SignalRight = view.Body.transform.Find("Right flasher").GetComponent<Renderer>();
            }
            if (style != DrivingStyle.Aggressive && style != DrivingStyle.Rider) return;
            if (revClip == null)
            {
                const int frequency = 16000;
                var samples = new float[frequency];
                float phase = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    float envelope = Mathf.Sin(i * Mathf.PI / frequency);
                    phase += (55 + 46 * envelope) * (2 * Mathf.PI / frequency);
                    samples[i] = envelope * (.51f * Mathf.Sin(phase) + .26f * Mathf.Sin(2 * phase) +
                        .15f * Mathf.Sin(5 * phase));
                }
                revClip = AudioClip.Create("Rev", frequency, 1, frequency, false);
                revClip.SetData(samples, 0);
            }
            view.Engine = view.Body.gameObject.AddComponent<AudioSource>();
            view.Engine.playOnAwake = false;
            view.Engine.spatialBlend = 1;
            view.Engine.volume = .24f;
            view.Engine.minDistance = 6;
            view.Engine.maxDistance = 55;
            view.Engine.pitch = car.Motorcycle ? 2.15f : .86f;
            view.Engine.clip = revClip;
        }

        private void UpdatePersonality(View view)
        {
            if (view.SignalLeft != null)
            {
                view.SignalLeft.enabled = view.Car.Indicator < 0 && traffic.Tick % 14 < 7;
                view.SignalRight.enabled = view.Car.Indicator > 0 && traffic.Tick % 14 < 7;
            }
            if (view.Engine != null && view.Car.Revving && !view.Engine.isPlaying &&
                (view.Body.position - Center).sqrMagnitude < 55 * 55) view.Engine.Play();
        }

        // Only the outside wheels mount a low, supported bevel. The simulated
        // truck keeps its lane and longitudinal gap so it cannot pass through a
        // queue. Test the physical sidewalk, furniture and occupied parking first.
        private void TryCurb(View view, ref Vector3 position, Quaternion rotation)
        {
            var car = view.Car;
            var lane = traffic.Network.Lanes[car.Lane];
            float target = 0;
            float rise = 0;
            if (!car.InJunction && car.PreviousLane < 0 && lane.Class is RoadClass.Local or RoadClass.Collector &&
                lane.ChicaneCenter < 0 && car.Along > 18 && lane.Length - car.Along > 38 &&
                traffic.Network.OutsideLane[lane.Id] == lane.Id && car.Speed < 8 &&
                (car.BrakeReason.Length != 0 || car.StoppedTicks > 0 || view.Curb > 0))
            {
                var right = rotation * Vector3.right;
                var forward = rotation * Vector3.forward;
                float edge = lane.Width * .5f + traffic.Network.Constraints(lane.Id, car.Along).Shoulder;
                float offset = edge - .53f;
                var wheel = position + right * (edge + .38f);
                if (offset < 2.5f && Physics.Raycast(wheel + Vector3.up, Vector3.down, out var hit, 2.1f,
                    1 << PlayerCar.SidewalkLayer) && Mathf.Abs(hit.point.y - position.y + .54f) < .23f &&
                    ProxySpaceClear(position + right * offset, rotation, view.Body) &&
                    ProxySpaceClear(position + right * offset + forward * 4, rotation, view.Body) &&
                    ProxySpaceClear(position + right * offset + forward * 8, rotation, view.Body))
                {
                    target = offset;
                    rise = Mathf.Max(0, hit.point.y - position.y + .54f);
                }
            }
            view.Curb = Mathf.MoveTowards(view.Curb, target, Traffic.Dt * Mathf.Min(1.2f, car.Speed * .5f));
            if (view.Curb <= 0) return;
            position += rotation * Vector3.right * view.Curb + Vector3.up * rise * .5f;
        }

        private void DressVehicle(GameObject vehicle, Driver car)
        {
            if (car.Kind == VehicleKind.Semi)
            {
                DressSemi(vehicle);
                return;
            }
            if (traffic.Network.IsBreakwater && car.Kind==VehicleKind.Car &&
                car.Character?.Style!=DrivingStyle.Indecisive)
            {
                Part("Left flasher", -.38f,.27f,-.505f,.17f,.15f,.016f,Paint(0xff9914));
                Part("Right flasher", .38f,.27f,-.505f,.17f,.15f,.016f,Paint(0xff9914));
            }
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
                    if (style == DrivingStyle.Indecisive)
                    {
                        Part("Left flasher", -.38f, .27f, -.505f, .17f, .15f, .016f, Paint(0xff9914));
                        Part("Right flasher", .38f, .27f, -.505f, .17f, .15f, .016f, Paint(0xff9914));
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
            // TextMesh reads along local +X when viewed from behind the vehicle (-Z).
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
