
using System.Collections;
using Commute.Gameplay;
using Commute.Simulation;
using Commute.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Commute.Tests
{
    public sealed class PlayerTests
    {
        [UnityTest]
        public IEnumerator BakedRoadsAndJunctionsHavePhysicalSupportAtLaneMouths()
        {
            yield return SceneManager.LoadSceneAsync(0);
            yield return new WaitForFixedUpdate();
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var graph = (RoadNetwork)typeof(CommuteGame)
                .GetField("graph", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(game);
            foreach (var lane in graph.Lanes)
            {
                AssertSupport(lane.At(0, out _), $"lane {lane.Id} start");
                AssertSupport(lane.At(lane.Length - .4f, out _), $"lane {lane.Id} end");
                for (float along = 3; along < lane.Length; along += 13)
                {
                    var point = lane.At(along, out var roadHeading);
                    string label = $"lane {lane.Id} at {along}";
                    AssertClearance(point, roadHeading, label);
                    AssertSupport(point, label);
                }
                foreach (int outgoing in graph.Outgoing[lane.To])
                {
                    if (graph.Lanes[outgoing].To == lane.From) continue;
                    var movement = graph.Movement(lane.Id, outgoing);
                    for (int fraction = 1; fraction < 8; fraction++)
                    {
                        var point = movement.At(movement.Length * fraction / 8, out var forward);
                        AssertSupport(point, $"movement {lane.Id}->{outgoing}");
                        AssertClearance(point, forward, $"movement {lane.Id}->{outgoing}");
                    }
                }
            }
        }

        private static void AssertSupport(System.Numerics.Vector3 point, string name)
        {
            var start = CityGeometry.Unity(point) + Vector3.up * 1.6f;
            Assert.That(Physics.Raycast(start, Vector3.down, out var hit, 3.2f, (1 << 8) | (1 << 9)), Is.True, name);
            Assert.That(hit.collider.gameObject.layer, Is.EqualTo(9), name + " has terrain above the pavement");
            Assert.That(Mathf.Abs(hit.point.y - point.Y - City.RoadHeight), Is.LessThan(.85f), name);
        }

        private static readonly Collider[] Nearby = new Collider[24];

        private static void AssertClearance(System.Numerics.Vector3 point, System.Numerics.Vector3 forward, string name)
        {
            var position = CityGeometry.Unity(point) + Vector3.up * 1.10f;
            var direction = CityGeometry.Unity(forward);
            int hit = Physics.OverlapBoxNonAlloc(position, new Vector3(.8f, .45f, .65f), Nearby,
                Quaternion.LookRotation(direction), ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hit; i++)
                Assert.That(Nearby[i].attachedRigidbody, Is.Not.Null, name + " obstructed by " + Nearby[i].name);
        }

        [UnityTest]
        public IEnumerator FullThrottleCoversLessGroundOnGrassAndSidewalks()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var paint = new Material(shader);
            var asphalt = MakeSurface(0, 9);
            var grass = MakeSurface(30, 8);
            var sidewalk = MakeSurface(60, PlayerCar.SidewalkLayer);
            var pavedCar = PlayerCar.Create(new Vector3(0, 200.7f, -120), Quaternion.identity, paint, paint);
            var grassCar = PlayerCar.Create(new Vector3(30, 200.7f, -120), Quaternion.identity, paint, paint);
            var sidewalkCar = PlayerCar.Create(new Vector3(60, 200.7f, -120), Quaternion.identity, paint, paint);
            try
            {
                foreach (var car in new[] { pavedCar, grassCar, sidewalkCar })
                {
                    car.Settings = new Handling();
                    car.ApplySuspension();
                    car.Scripted = true;
                    car.DriveForSmokeTest(1, 0, 0);
                }
                for (int i = 0; i < 650; i++)
                {
                    pavedCar.PhysicsStep();
                    grassCar.PhysicsStep();
                    sidewalkCar.PhysicsStep();
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(grassCar.TiresOnGrass, Is.EqualTo(4));
                Assert.That(pavedCar.TiresOnGrass, Is.Zero);
                Assert.That(sidewalkCar.Speed, Is.LessThan(pavedCar.Speed * .82f));
                Assert.That(sidewalkCar.Speed, Is.GreaterThan(grassCar.Speed));
                Assert.That(grassCar.Speed, Is.LessThan(pavedCar.Speed * .6f));
                Assert.That(grassCar.Body.position.z + 120, Is.LessThan((pavedCar.Body.position.z + 120) * .65f));
            }
            finally
            {
                Object.Destroy(pavedCar.gameObject);
                Object.Destroy(grassCar.gameObject);
                Object.Destroy(sidewalkCar.gameObject);
                Object.Destroy(sidewalk);
                Object.Destroy(asphalt);
                Object.Destroy(grass);
                Object.Destroy(paint);
            }

            static GameObject MakeSurface(float x, int layer)
            {
                var surface = new GameObject("Surface handling fixture") { layer = layer };
                surface.transform.position = new Vector3(x, 199.5f, 0);
                surface.AddComponent<BoxCollider>().size = new Vector3(14, 1, 600);
                return surface;
            }
        }

        [UnityTest]
        public IEnumerator HeavyCommutesRestartAndRecoverWithOccupiedPreferredPose()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.NonPublic;
            var demand = typeof(CommuteGame).GetField("nextDemand", flags);
            var seed = typeof(CommuteGame).GetField("nextSeed", flags);
            var previousDemand = demand.GetValue(null);
            var previousSeed = seed.GetValue(null);
            try
            {
                foreach (int target in new[] { 3300, 5000 })
                foreach (int trafficSeed in new[] { 23, 197, 812 })
                {
                    demand.SetValue(null, target);
                    seed.SetValue(null, trafficSeed);
                    yield return SceneManager.LoadSceneAsync(0);
                    var car = Object.FindAnyObjectByType<PlayerCar>();
                    var game = Object.FindAnyObjectByType<CommuteGame>();
                    var traffic = (Traffic)typeof(CommuteGame).GetField("traffic",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(game);
                    string label = $"target={target} seed={trafficSeed} active={traffic.Active}";
                    Assert.That(traffic.Target, Is.EqualTo(target), label);
                    Assert.That(traffic.Active, Is.GreaterThan(2800), label);
                    for (int i = 0; i < 5; i++)
                    {
                        Assert.That(car.PlacementClear(car.Body.position, car.Body.rotation), Is.True, label);
                        yield return new WaitForFixedUpdate();
                    }

                    var occupied = car.Body.position;
                    var blocker = new GameObject("Occupied recovery pose");
                    try
                    {
                        blocker.transform.SetPositionAndRotation(occupied + Vector3.up * .4f, car.Body.rotation);
                        blocker.AddComponent<BoxCollider>().size = new Vector3(1.85f, 1.08f, Traffic.CarLength);
                        blocker.AddComponent<Rigidbody>().isKinematic = true;
                        Assert.That(car.PlacementClear(occupied, car.Body.rotation), Is.False, label);
                        Assert.That(car.RecoverToGround(), Is.True, label);
                        Assert.That(Vector3.Distance(occupied, car.Body.position), Is.GreaterThan(1.8f), label);
                        Assert.That(car.PlacementClear(car.Body.position, car.Body.rotation), Is.True, label);
                        for (int i = 0; i < 5; i++)
                        {
                            yield return new WaitForFixedUpdate();
                            Assert.That(car.PlacementClear(car.Body.position, car.Body.rotation), Is.True, label);
                        }
                    }
                    finally { Object.Destroy(blocker); }
                }
            }
            finally
            {
                demand.SetValue(null, previousDemand);
                seed.SetValue(null, previousSeed);
            }
        }

        [UnityTest]
        public IEnumerator SceneRestartsAndPlayerRespondsToThrottle()
        {
            yield return SceneManager.LoadSceneAsync(0);
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var car = Object.FindAnyObjectByType<PlayerCar>();
            Assert.That(game, Is.Not.Null);
            Assert.That(car, Is.Not.Null);
            car.Scripted = true;
            car.DriveForSmokeTest(.7f, 0, .18f);
            Vector3 initial = car.Body.position;
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Distance(initial, car.Body.position), Is.GreaterThan(4));
            Assert.That(Mathf.Abs(car.Body.position.y - initial.y), Is.LessThan(6));

            yield return SceneManager.LoadSceneAsync(0);
            var restarted = Object.FindAnyObjectByType<PlayerCar>();
            Assert.That(restarted, Is.Not.Null);
            Assert.That(restarted.Scripted, Is.False);
            Assert.That(Vector3.Distance(initial, restarted.Body.position), Is.LessThan(2));
        }
    }
}

