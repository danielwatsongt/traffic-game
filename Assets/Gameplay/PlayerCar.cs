
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Commute.Gameplay
{
    [Serializable]
    public sealed class Handling
    {
        public float Steering = 32, FastSteering = 10, Torque = 1250, Brake = 2800;
        public float Grip = 1.1f, Spring = 34000, Damper = 4800, Travel = .30f;
        public float GrassTorque = .42f, GrassGrip = .53f, GrassSpeed = 10;
        public float LooseTorque = .7f, LooseGrip = .77f, LooseSpeed = 18;
        public float SidewalkSpeed = 16.2f, SidewalkTorque = .68f, SidewalkGrip = .88f;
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
        public Action<float, bool> ImpactRecorded;

        private void OnCollisionEnter(Collision collision)
        {
            // The wheel contact surface is not an incident. Track real chassis
            // contacts, not predictive NPC displacement or approach proximity.
            if (ImpactRecorded == null || (GroundLayers & (1 << collision.gameObject.layer)) != 0) return;
            ImpactRecorded(collision.relativeVelocity.magnitude,
                collision.rigidbody != null && collision.rigidbody.TryGetComponent<TrafficCollisionRelay>(out _));
        }
        public int TiresOnGrass { get; private set; }
        public void DriveForSmokeTest(float drive, float stopping, float steering, bool reverse = false)
        {
            direction = reverse ? -1 : 1;
            throttle = drive;
            brake = stopping;
            steer = steering;
        }
        public const float VehicleMass = 1320;
        public const int SidewalkLayer = 11;
        public const int GroundLayers = (1 << 8) | (1 << 9) | (1 << 10) | (1 << SidewalkLayer);
        private readonly float[] sandContact = new float[4];
        private readonly float[] sidewalkContact = new float[4];
        private readonly WheelCollider[] wheels = new WheelCollider[4];
        private readonly float[] looseContact = new float[4], grassContact = new float[4];
        private readonly Transform[] meshes = new Transform[4];
        private float steer, throttle, brake, direction = 1;
        private bool handbrake;
        private BrakeLamps brakeLamps;
        private Renderer brakePair;
        private AudioSource engine, tire, horn, heldHorn;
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
            Body.mass = VehicleMass;
            Body.centerOfMass = new Vector3(0, -.16f, -.12f);
            Body.solverIterations = 12;
            Body.solverVelocityIterations = 5;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var chassis = gameObject.AddComponent<BoxCollider>();
            chassis.center = new Vector3(0, .48f, 0);
            chassis.size = new Vector3(1.78f, .54f, 4.0f);
            Visual("Body", new Vector3(0, .44f, 0), chassis.size, paint);
            brakeLamps = new BrakeLamps(paint);
            brakePair = brakeLamps.Attach(transform, new Vector3(0, .48f, -2.012f), chassis.size.x);
            Visual("Cabin", new Vector3(0, .90f, -.22f), new Vector3(1.52f, .55f, 2.05f), dark);

            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -.81f : .81f;
                float z = i < 2 ? 1.29f : -1.29f;
                var holder = new GameObject("Wheel contact " + i);
                holder.transform.SetParent(transform, false);
                holder.transform.localPosition = new Vector3(x, .24f, z);
                var wheel = holder.AddComponent<WheelCollider>();
                wheel.radius = .36f;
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
                visual.transform.localScale = new Vector3(.72f, .135f, .72f);
                visual.GetComponent<Renderer>().sharedMaterial = dark;
                meshes[i] = pivot;
            }
            engine = MakeAudio("Engine", 48, true);
            tire = MakeAudio("Tires and brakes", 140, true);
            horn = MakeAudio("Horn", 370, false);
            heldHorn = MakeAudio("Held horn", 370, true);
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
            if (Time.timeScale == 0) { heldHorn.volume = 0; return; }
            var keyboard = Keyboard.current;
            heldHorn.volume = !Scripted && keyboard?.spaceKey.isPressed == true ? .6f : 0;
            if (Scripted) return;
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
            handbrake = keyboard?.leftShiftKey.isPressed == true || pad?.buttonSouth.isPressed == true;
            float target = right ? 1 : left ? -1 : pad?.leftStick.x.ReadValue() ?? 0;
            steer = Mathf.MoveTowards(steer, Tuning ? 0 : target, Time.deltaTime * 4.5f);
            engine.pitch = .85f + Speed * .022f + throttle * .30f;
            engine.volume = .15f + throttle * .40f;
            tire.volume = Mathf.Clamp01(Speed / 16) * (handbrake ? .40f : brake * .20f);
        }

        public void PhysicsStep()
        {
            brakeLamps.Set(brakePair, brake > .01f || handbrake);
            Body.linearDamping = .075f;
            float angle = Mathf.Lerp(Settings.Steering, Settings.FastSteering, Mathf.Clamp01(Speed / 28));
            TiresOnGrass = 0;
            for (int i = 0; i < wheels.Length; i++)
            {
                var wheel = wheels[i];
                bool front = i < 2;
                wheel.steerAngle = front ? angle * steer : 0;
                if (wheel.GetGroundHit(out var hit))
                {
                    int layer = hit.collider.gameObject.layer;
                    float blend = 6 * Time.fixedDeltaTime;
                    grassContact[i] = Mathf.MoveTowards(grassContact[i], layer == 8 ? 1 : 0, blend);
                    looseContact[i] = Mathf.MoveTowards(looseContact[i], layer == 10 ? 1 : 0, blend);
                    sidewalkContact[i] = Mathf.MoveTowards(sidewalkContact[i], layer == SidewalkLayer ? 1 : 0, blend);
                    float resistance = layer == 10 && hit.collider.TryGetComponent<BeachSand>(out _)
                        ? Mathf.Lerp(1, .65f, Mathf.Clamp01(hit.point.y)) : 0;
                    sandContact[i] = Mathf.MoveTowards(sandContact[i], resistance, blend);
                    if (layer == 8) TiresOnGrass++;
                }
                float grass = grassContact[i], loose = Mathf.Min(looseContact[i], 1 - grass);
                float sidewalk = Mathf.Min(sidewalkContact[i], 1 - grass - loose);
                float asphalt = 1 - grass - loose - sidewalk;
                float speedLimit = 27 * asphalt + Settings.GrassSpeed * grass +
                    Settings.LooseSpeed * loose + Settings.SidewalkSpeed * sidewalk;
                float torque = asphalt + Settings.GrassTorque * grass + Settings.LooseTorque * loose +
                    Settings.SidewalkTorque * sidewalk;
                float sand = sandContact[i] * loose;
                torque *= 1 - .42f * sand;
                speedLimit *= 1 - .58f * sand;
                float offRoad = grass + loose + sidewalk;
                float overspeed = Mathf.Clamp01((Speed - speedLimit) / 4) * offRoad;
                wheel.motorTorque = (front ? .74f : .37f) * direction * Settings.Torque * throttle *
                    torque * (1 - overspeed) / (1 + Mathf.Pow(Speed / Mathf.Max(2, speedLimit), 3));
                wheel.brakeTorque = Settings.Brake * (brake + (throttle < .01f && Speed < .45f ? .12f : 0)
                    + (!front && handbrake ? 1.4f : 0) + overspeed * .11f);
                float surface = asphalt + Settings.GrassGrip * grass + Settings.LooseGrip * loose + Settings.SidewalkGrip * sidewalk;
                surface *= 1 - .3f * sand;
                var longitudinal = wheel.forwardFriction;
                longitudinal.stiffness = Settings.Grip * surface;
                wheel.forwardFriction = longitudinal;
                var lateral = wheel.sidewaysFriction;
                lateral.stiffness = Settings.Grip * surface * (!front && handbrake ? .48f : 1);
                wheel.sidewaysFriction = lateral;
            }
            AntiRoll(wheels[0], wheels[1]);
            AntiRoll(wheels[2], wheels[3]);
        }

        private void AntiRoll(WheelCollider left, WheelCollider right)
        {
            bool leftGrounded = left.GetGroundHit(out var leftHit);
            bool rightGrounded = right.GetGroundHit(out var rightHit);
            float leftTravel = leftGrounded ? Travel(left, leftHit.point) : 1;
            float rightTravel = rightGrounded ? Travel(right, rightHit.point) : 1;
            float force = Mathf.Clamp((leftTravel - rightTravel) * 4400, -3400, 3400);
            if (leftGrounded) Body.AddForceAtPosition(-left.transform.up * force, left.transform.position);
            if (rightGrounded) Body.AddForceAtPosition(right.transform.up * force, right.transform.position);
        }

        private static float Travel(WheelCollider wheel, Vector3 point) =>
            Mathf.Clamp01((-wheel.transform.InverseTransformPoint(point).y - wheel.radius) /
                Mathf.Max(.01f, wheel.suspensionDistance));

        public void SetCameraForValidation(bool cockpit) => Cockpit = cockpit;

        public bool PlacementClear(Vector3 position, Quaternion rotation)
        {
            Physics.SyncTransforms();
            return !Physics.OverlapBox(position + rotation * (Vector3.up * .41f),
                new Vector3(1.05f, .60f, 2.2f), rotation, ~GroundLayers,
                QueryTriggerInteraction.Ignore).Any(c => c.attachedRigidbody != Body);
        }

        public bool TryRecover(Vector3 surface, Vector3 forward, int surfaces = 1 << 9)
        {
            if (!Physics.Raycast(surface + Vector3.up * 1.5f, Vector3.down, out var ground, 2.6f, surfaces) ||
                Mathf.Abs(ground.point.y - surface.y) > .7f || ground.normal.y < .88f)
                return false;
            var heading = Vector3.ProjectOnPlane(forward, ground.normal);
            if (heading.sqrMagnitude < .1f) return false;
            var rotation = Quaternion.LookRotation(heading, ground.normal);
            var candidate = ground.point + ground.normal * .53f;
            if (!PlacementClear(candidate, rotation) || !HasWheelSupport(candidate, rotation, surfaces))
                return false;

            Teleport(candidate, rotation);
            return true;
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            Body.position = position;
            Body.rotation = rotation;
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            steer = throttle = brake = 0;
            direction = 1;
            handbrake = false;
            brakeLamps.Set(brakePair, false);
            Array.Clear(looseContact, 0, looseContact.Length);
            Array.Clear(sandContact, 0, sandContact.Length);
            Array.Clear(grassContact, 0, grassContact.Length);
            Array.Clear(sidewalkContact, 0, sidewalkContact.Length);
            TiresOnGrass = 0;
            foreach (var wheel in wheels)
            {
                wheel.motorTorque = wheel.brakeTorque = wheel.steerAngle = 0;
            }
            Body.WakeUp();
            Physics.SyncTransforms();
        }

        private static bool HasWheelSupport(Vector3 center, Quaternion rotation, int surfaces)
        {
            for (int i = 0; i < 6; i++)
            {
                var sample = center + rotation * new Vector3(i % 2 == 0 ? -.81f : .81f, .15f,
                    i < 2 ? 1.29f : i < 4 ? -1.29f : 3.3f);
                if (!Physics.Raycast(sample, Vector3.down, out var hit, 1.1f, surfaces) ||
                    Mathf.Abs(hit.point.y - sample.y + .68f) > .25f) return false;
            }
            return true;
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
            brakeLamps?.Dispose();
            if (engine != null) Destroy(engine.clip);
            if (tire != null) Destroy(tire.clip);
            if (horn != null) Destroy(horn.clip);
            if (heldHorn != null) Destroy(heldHorn.clip);
        }

        private void LoadTuning()
        {
            if (!File.Exists(TuningPath)) return;
            try { JsonUtility.FromJsonOverwrite(File.ReadAllText(TuningPath), Settings); }
            catch (Exception error) { Debug.LogWarning("Vehicle tuning: " + error.Message); }
        }
    }
}

