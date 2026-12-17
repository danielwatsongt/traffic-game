using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;
using static Commute.Gameplay.CityGeometry;

namespace Commute.Gameplay
{
    public sealed partial class Railway
    {
        private sealed class Barrier
        {
            public int Crossing;
            public Transform Pivot;
            public Renderer Left, Right;
            public float Position;
            public float Length;
            public AudioSource Bell;
        }

        private readonly List<List<Rigidbody>> consists = new();
        private AudioClip chime;

        private void BuildCrossing(RoadNetwork graph, int index)
        {
            var crossing = layout.Crossings[index];
            foreach (var group in crossing.Lanes.GroupBy(binding => graph.Lanes[binding.Lane].From))
            {
                // The arm swings across incoming lanes only. Preserve the outbound path.
                var outer = group.OrderByDescending(b => graph.Lanes[b.Lane].Side).First();
                var lane = graph.Lanes[outer.Lane];
                var p = CityGeometry.Unity(lane.At(outer.Stop + 3, out var forward));
                var rotation = Quaternion.LookRotation(CityGeometry.Unity(forward));
                var position = p + rotation * Vector3.right * (lane.Width * .5f + 1.05f);
                position.y += City.RoadHeight;
                var mast = new GameObject(crossing.Id + " crossing").transform;
                mast.SetParent(root, false);
                mast.SetPositionAndRotation(position, rotation);
                Box("Gate post", Vector3.up * 1.52f, new Vector3(.28f, 3.24f, .3f), world.Dark, mast);
                Box("Warning signal", Vector3.up * 2.28f - Vector3.forward * .23f,
                    new Vector3(1.16f, .5f, .14f), glass, mast, false);
                Renderer Lamp(float x) => Box("Warning lamp", new Vector3(x, 2.28f, -.33f),
                    new Vector3(.34f, .34f, .13f), red, mast, false).GetComponent<Renderer>();
                foreach (int side in new[] { -1, 1 })
                    Box("Rail crossbuck", new Vector3(0, 3.04f, -.2f), new Vector3(1.5f, .16f, .11f),
                        steel, mast, false).localRotation = Quaternion.Euler(0, 0, side * 29);
                var pivot = new GameObject("Gate hinge").transform;
                pivot.SetParent(mast, false);
                pivot.localPosition = new Vector3(0, .98f, .24f);
                float length = group.Count() * lane.Width + .9f;
                Box("Gate beam", Vector3.left * (length / 2), new Vector3(length, .18f, .14f), steel, pivot);
                for (float x = .5f; x < length; x += 1)
                    Box("Gate stripe", Vector3.left * x, new Vector3(.43f, .19f, .15f), red, pivot, false);
                var body = pivot.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                if (!chime)
                {
                    const int rate = 22050;
                    var samples = new float[rate];
                    for (int i = 0; i < samples.Length; i++)
                    {
                        float t = i / (float)rate % .5f;
                        samples[i] = .32f * Mathf.Exp(-9 * t) *
                            (Mathf.Sin(2 * Mathf.PI * 812 * t) + .32f * Mathf.Sin(2 * Mathf.PI * 1640 * t));
                    }
                    chime = AudioClip.Create("Level crossing bell", rate, 1, rate, false);
                    chime.SetData(samples, 0);
                }
                var bell = mast.gameObject.AddComponent<AudioSource>();
                bell.clip = chime;
                bell.loop = true;
                bell.playOnAwake = false;
                bell.spatialBlend = 1;
                bell.minDistance = 6;
                bell.maxDistance = 95;
                bell.rolloffMode = AudioRolloffMode.Linear;
                barriers.Add(new Barrier { Crossing = index, Pivot = pivot, Left = Lamp(-.3f),
                    Right = Lamp(.3f), Length = length, Bell = bell });
            }
        }

        private Rigidbody Car(bool electric, float length, int number)
        {
            var vehicle = new GameObject(electric ? "Light rail unit" : "Freight wagon").transform;
            vehicle.SetParent(root, false);
            var body = vehicle.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            float height = electric ? 3.25f : 4.18f;
            float width = electric ? 2.8f : 3.08f;
            var hull = vehicle.gameObject.AddComponent<BoxCollider>();
            hull.center = Vector3.up * (height * .5f + .14f);
            hull.size = new Vector3(width, height, length + .12f);
            Box("Underframe", Vector3.up * .42f, new Vector3(width - .18f, .66f, length - .1f), glass, vehicle, false);
            Box("Body", Vector3.up * (height * .5f + .4f), new Vector3(width, height - .62f, length - .22f),
                electric ? world.Paint : number % 3 == 0 ? orange : number % 3 == 1 ? ballast : world.Dark, vehicle, false);
            if (electric || number == 0)
            {
                Box("Windows", Vector3.up * 2.24f, new Vector3(width + .04f, .87f, length - .18f), glass, vehicle, false);
                Box("Roof", Vector3.up * (height + .11f), new Vector3(width, .18f, length - .4f), steel, vehicle, false);
            }
            else
                for (int i = -2; i <= 2; i++)
                    Box("Rib", new Vector3(0, 2.4f, i * length * .19f), new Vector3(width + .05f, 3.24f, .1f),
                        world.Dark, vehicle, false);
            return body;
        }

        private RailService previous;
        public void PhysicsStep(Traffic traffic, PlayerCar player, float residual, bool silent)
        {
            var service = traffic.Rail;
            bool reset = service != previous;
            previous = service;
            foreach (var barrier in barriers)
            {
                var state = service.Gates[barrier.Crossing];
                bool flash = state.Closed && (traffic.Tick / 8) % 2 == 0;
                barrier.Left.sharedMaterial = flash ? red : world.Dark;
                barrier.Right.sharedMaterial = state.Closed && !flash ? red : world.Dark;
                if (state.Closed && !silent && !Application.isBatchMode)
                {
                    if (!barrier.Bell.isPlaying) barrier.Bell.Play();
                }
                else if (barrier.Bell.isPlaying) barrier.Bell.Stop();
                float target = state.Arm;
                if (!silent && target > barrier.Position)
                {
                    var relative = barrier.Pivot.parent.InverseTransformPoint(player.Body.position);
                    if (relative.x < 1.5f && relative.x > -barrier.Length - 1.5f &&
                        Mathf.Abs(relative.z) < 3 && Mathf.Abs(relative.y) < 2)
                        target = barrier.Position;
                }
                barrier.Position = reset ? target : Mathf.MoveTowards(barrier.Position, target, .03f);
                barrier.Pivot.localRotation = Quaternion.Euler(0, 0, -88 * (1 - barrier.Position));
            }
            for (int i = 0; i < service.Trains.Length; i++)
            {
                var train = service.Trains[i];
                if (consists.Count <= i) consists.Add(new List<Rigidbody>());
                var cars = consists[i];
                int count = train.Active ? Mathf.CeilToInt(train.Length / (train.Light ? 8f : 14f)) : 0;
                float length = count == 0 ? 0 : train.Length / count;
                if (count > 0 && cars.Count > 0 && (cars.Count != count ||
                    Mathf.Abs(cars[0].GetComponent<BoxCollider>().size.z - .12f - length) > .001f))
                {
                    foreach (var old in cars)
                    {
                        old.gameObject.SetActive(false);
                        Object.Destroy(old.gameObject);
                    }
                    cars.Clear();
                }
                for (int j = 0; j < cars.Count; j++)
                    if (j >= count && cars[j].gameObject.activeSelf) cars[j].gameObject.SetActive(false);
                for (int j = 0; j < count; j++)
                {
                    bool created = cars.Count <= j;
                    if (created) cars.Add(Car(train.Light, length, j));
                    var body = cars[j];
                    // A bidirectional tram reverses traction at the terminal. Each
                    // physical carriage keeps its place and orientation in the consist.
                    int facing = train.Light ? 1 : train.Direction;
                    float center = train.Center + train.Direction * train.Speed * residual +
                        facing * (train.Length * .5f - (j + .5f) * length);
                    int line = layout.Breakwater ? train.Line : train.Light ? 1 : 0;
                    var start = OnLine(line, center - length / 2, train.Direction);
                    var end = OnLine(line, center + length / 2, train.Direction);
                    var position = (start + end) * .5f;
                    var rotation = Quaternion.LookRotation((end - start) * facing);
                    if (created || reset || !body.gameObject.activeSelf)
                    {
                        body.gameObject.SetActive(true);
                        body.position = position;
                        body.rotation = rotation;
                    }
                    else
                    {
                        body.MovePosition(position);
                        body.MoveRotation(rotation);
                    }
                }
            }
        }
    }
}
