
using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Commute.Gameplay
{
    [Serializable]
    public sealed class Handling
    {
        public float Steering = 32, FastSteering = 10, Torque = 1250, Brake = 2800;
        public float Grip = 1.1f, Spring = 34000, Damper = 4800, Travel = .24f;
        public float ChaseDistance = 6.5f, ChaseHeight = 2.7f, CameraResponse = 7, FieldOfView = 67;
    }

    public sealed class PlayerCar : MonoBehaviour
    {
        public Handling Settings = new();
        public Rigidbody Body { get; private set; }
        public bool Cockpit { get; private set; }
        public bool Tuning { get; private set; }
        public float Speed => Body.linearVelocity.magnitude;
        public bool Scripted { get; set; }
        public void DriveForSmokeTest(float drive, float stopping, float steering)
        {
            direction = 1;
            throttle = drive;
            brake = stopping;
            steer = steering;
        }
        private readonly WheelCollider[] wheels = new WheelCollider[4];
        private readonly Transform[] meshes = new Transform[4];
        private float steer, throttle, brake, direction = 1;
        private bool handbrake;
        private AudioSource engine, tire, horn;
        private string TuningPath => Path.Combine(Application.persistentDataPath, "vehicle-tuning.json");

        public static PlayerCar Create(Vector3 position, Quaternion rotation, Material paint, Material dark)
        {
            var root = new GameObject("Commuter");
            root.transform.SetPositionAndRotation(position, rotation);
            var car = root.AddComponent<PlayerCar>();
            car.Configure(paint, dark);
            return car;
        }

        private void Configure(Material paint, Material dark)
        {
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = 1320;
            Body.centerOfMass = new Vector3(0, .02f, -.13f);
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var chassis = gameObject.AddComponent<BoxCollider>();
            chassis.center = new Vector3(0, .38f, 0);
            chassis.size = new Vector3(1.8f, .58f, 4.15f);
            Visual("Body", new Vector3(0, .38f, 0), chassis.size, paint);
            Visual("Cabin", new Vector3(0, .90f, -.22f), new Vector3(1.52f, .55f, 2.05f), dark);

            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -.81f : .81f;
                float z = i < 2 ? 1.29f : -1.29f;
                var holder = new GameObject("Wheel contact " + i);
                holder.transform.SetParent(transform, false);
                holder.transform.localPosition = new Vector3(x, .24f, z);
                var wheel = holder.AddComponent<WheelCollider>();
                wheel.radius = .34f;
                wheel.mass = 24;
                wheel.wheelDampingRate = .45f;
                wheel.forceAppPointDistance = .12f;
                wheel.ConfigureVehicleSubsteps(10, 5, 3);
                wheels[i] = wheel;

                Transform pivot = new GameObject("Wheel " + i).transform;
                pivot.SetParent(transform, false);
                var visual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(visual.GetComponent<Collider>());
                visual.transform.SetParent(pivot, false);
                visual.transform.localRotation = Quaternion.Euler(0, 0, 90);
                visual.transform.localScale = new Vector3(.68f, .13f, .68f);
                visual.GetComponent<Renderer>().sharedMaterial = dark;
                meshes[i] = pivot;
            }
            engine = MakeAudio("Engine", 48, true);
            tire = MakeAudio("Tires and brakes", 140, true);
            horn = MakeAudio("Horn", 370, false);
            LoadTuning();
            ApplySuspension();
        }

        private void Visual(string label, Vector3 position, Vector3 scale, Material material)
        {
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = label;
            Destroy(visual.GetComponent<Collider>());
            visual.transform.SetParent(transform, false);
            visual.transform.localPosition = position;
            visual.transform.localScale = scale;
            visual.GetComponent<Renderer>().sharedMaterial = material;
        }

        private AudioSource MakeAudio(string label, int frequency, bool loop)
        {
            const int rate = 22050;
            var samples = new float[loop ? rate : rate / 3];
            var noise = new System.Random(frequency);
            for (int i = 0; i < samples.Length; i++)
            {
                float phase = 2 * Mathf.PI * frequency * i / rate;
                float wave = Mathf.Sin(phase) + .28f * Mathf.Sin(phase * 2);
                if (frequency == 140) wave = (float)(noise.NextDouble() * 2 - 1);
                float envelope = loop ? 1 : Mathf.Sin(Mathf.PI * i / samples.Length);
                samples[i] = wave * .25f * envelope;
            }
            var audio = gameObject.AddComponent<AudioSource>();
            audio.clip = AudioClip.Create(label, samples.Length, 1, rate, false);
            audio.clip.SetData(samples, 0);
            audio.loop = loop;
            audio.volume = loop ? 0 : .6f;
            if (loop) audio.Play();
            return audio;
        }

        private void Update()
        {
            if (Scripted) return;
            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
            if (keyboard?.f2Key.wasPressedThisFrame == true) Tuning = !Tuning;
            if (keyboard?.cKey.wasPressedThisFrame == true || pad?.rightStickButton.wasPressedThisFrame == true)
                Cockpit = !Cockpit;
            if (keyboard?.hKey.wasPressedThisFrame == true || pad?.leftStickButton.wasPressedThisFrame == true)
                horn.Play();
            bool left = keyboard?.aKey.isPressed == true || keyboard?.leftArrowKey.isPressed == true;
            bool right = keyboard?.dKey.isPressed == true || keyboard?.rightArrowKey.isPressed == true;
            bool forward = keyboard?.wKey.isPressed == true || keyboard?.upArrowKey.isPressed == true;
            bool back = keyboard?.sKey.isPressed == true || keyboard?.downArrowKey.isPressed == true;
            float drive = forward ? 1 : pad?.rightTrigger.ReadValue() ?? 0;
            float stop = back ? 1 : pad?.leftTrigger.ReadValue() ?? 0;
            if (Tuning) { drive = 0; stop = 1; }
            if (!Tuning && Speed < .65f)
            {
                if (drive > .05f) direction = 1;
                else if (stop > .2f) direction = -1;
            }
            throttle = Tuning ? 0 : direction > 0 ? drive : stop * .55f;
            brake = Tuning ? 1 : direction > 0 ? stop : drive;
            handbrake = keyboard?.spaceKey.isPressed == true || pad?.buttonSouth.isPressed == true;
            float target = right ? 1 : left ? -1 : pad?.leftStick.x.ReadValue() ?? 0;
            steer = Mathf.MoveTowards(steer, Tuning ? 0 : target, Time.deltaTime * 4.5f);
            engine.pitch = .85f + Speed * .022f + throttle * .30f;
            engine.volume = .15f + throttle * .40f;
            tire.volume = Mathf.Clamp01(Speed / 16) * (handbrake ? .40f : brake * .20f);
        }

        private void FixedUpdate()
        {
            Body.linearDamping = .075f;
            float angle = Mathf.Lerp(Settings.Steering, Settings.FastSteering, Mathf.Clamp01(Speed / 28));
            for (int i = 0; i < wheels.Length; i++)
            {
                var wheel = wheels[i];
                bool front = i < 2;
                wheel.steerAngle = front ? angle * steer : 0;
                wheel.motorTorque = front ? direction * Settings.Torque * throttle /
                    (1 + Mathf.Pow(Speed / 25, 3)) : 0;
                wheel.brakeTorque = Settings.Brake * (brake + (throttle < .01f && Speed < .45f ? .12f : 0)
                    + (!front && handbrake ? 1.4f : 0));
                float surface = wheel.GetGroundHit(out var hit) && hit.collider.gameObject.layer == 8 ? .61f : 1;
                var longitudinal = wheel.forwardFriction;
                longitudinal.stiffness = Settings.Grip * surface;
                wheel.forwardFriction = longitudinal;
                var lateral = wheel.sidewaysFriction;
                lateral.stiffness = Settings.Grip * surface * (!front && handbrake ? .48f : 1);
                wheel.sidewaysFriction = lateral;
            }
        }

        private void LateUpdate()
        {
            for (int i = 0; i < wheels.Length; i++)
            {
                wheels[i].GetWorldPose(out var position, out var rotation);
                meshes[i].SetPositionAndRotation(position, rotation);
            }
        }

        public void ApplySuspension()
        {
            foreach (var wheel in wheels)
            {
                var spring = wheel.suspensionSpring;
                spring.spring = Settings.Spring;
                spring.damper = Settings.Damper;
                spring.targetPosition = .5f;
                wheel.suspensionSpring = spring;
                wheel.suspensionDistance = Settings.Travel;
            }
        }

        public string SaveTuning()
        {
            try
            {
                File.WriteAllText(TuningPath, JsonUtility.ToJson(Settings, true));
                return "Saved " + TuningPath;
            }
            catch (IOException error) { return error.Message; }
            catch (UnauthorizedAccessException error) { return error.Message; }
        }

        private void OnDestroy()
        {
            if (engine != null) Destroy(engine.clip);
            if (tire != null) Destroy(tire.clip);
            if (horn != null) Destroy(horn.clip);
        }

        private void LoadTuning()
        {
            if (!File.Exists(TuningPath)) return;
            try { JsonUtility.FromJsonOverwrite(File.ReadAllText(TuningPath), Settings); }
            catch (Exception error) { Debug.LogWarning("Vehicle tuning: " + error.Message); }
        }
    }
}

