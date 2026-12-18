using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // Keep the walking lane clear of randomly generated frontage. Deer use
        // dense cover on both verges, cattle the existing WestFarm stock lane.
        private void CrossingFrontage()
        {
            if (roads.Crosswalks == null) return;
            foreach (var site in roads.Crosswalks.Sites)
            {
                if (site.Kind == CrossingKind.Pedestrian)
                {
                    for (float x = -site.HalfWidth + .5f; x < site.HalfWidth; x += 1)
                    {
                        var stripe = Box("Zebra crossing", Unity(site.Point(x)) + Vector3.up * .14f,
                            new Vector3(.5f, .018f, 2.1f), white);
                        stripe.transform.rotation = Quaternion.LookRotation(Vector3.Cross(Unity(site.Across), Vector3.up));
                        DisableVisualCollider(stripe);
                    }
                    continue;
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int offset = 9; offset < 38; offset += 6)
                        ReserveFrontage(Unity(site.Point(side * offset)), 3);
                    if (site.Kind != CrossingKind.Deer) continue;
                    DeerCover(site, side);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        var point = Unity(site.Point(side * 19)) +
                            Vector3.Cross(Unity(site.Across), Vector3.up) * (6 * i);
                        point.y = TerrainSurface(point);
                        if (ClearOfRoads(roads, point, 2, 7) && ReserveFrontage(point, 2)) Tree(point, 7);
                    }
                }
            }
        }

        private Material foliage;
        private int coveredBanks;

        private void DeerCover(CrossingSite site, int side)
        {
            var random = new System.Random(unchecked(site.Road * 661 + side * 19));
            var along = Vector3.Cross(Unity(site.Across), Vector3.up);
            bool covered = false;
            for (int i = -4; i <= 4; i++)
            {
                var p = Unity(site.Point(side * (site.HalfWidth + 4.95f + random.Next(7)*.1f))) + along*(i*1.7f);
                p.y = TerrainSurface(p);
                float height = 2.7f + random.Next(9)*.1f;
                if (!ClearOfRoads(roads, p, 1.9f, height)) continue;
                if (i == 0) covered = true;
                ReserveFrontage(p, 2);
                var bush = Box("Deer thicket", p + Vector3.up * (height*.45f),
                    new Vector3(2.9f, height, 3.4f), foliage ??= FieldMaterial("Foliage", new Color(.13f,.36f,.18f)));
                bush.transform.rotation = Quaternion.LookRotation(along) *
                    Quaternion.Euler(random.Next(-9,10),random.Next(-17,18),random.Next(-7,8));
                DisableVisualCollider(bush);
                var crown = Box("Thicket crown", p + Vector3.up * (height-.15f),
                    new Vector3(2.1f, .92f, 2.3f), Grass);
                crown.transform.rotation = bush.transform.rotation;
                DisableVisualCollider(crown);
            }
            if (covered) coveredBanks++;
        }

        // Sidewalks use their own collision layer. Falling back to the terrain
        // alone sends feet through raised concrete at the edge of the road.
        private static float DeerGround(Vector3 point)
        {
            return Physics.Raycast(point + Vector3.up*4, Vector3.down, out var hit, 10,
                PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : point.y + City.RoadHeight;
        }

        private sealed class WalkerView
        {
            public FootTraffic Walk;
            public int Index;
            public Rigidbody Body;
            public Renderer Lamp;
            public Transform[] Legs;
        }

        private readonly List<WalkerView> actors = new();
        private Transform crossingRoot;
        private readonly List<(Rigidbody body, Vector3 home, Quaternion facing)> pasture = new();
        internal readonly List<Rigidbody> Cattle = new();
        private PhysicsMaterial hoofMaterial;

        private Rigidbody CowBody(GameObject model)
        {
            hoofMaterial ??= new PhysicsMaterial("Hooves")
            {
                dynamicFriction = .12f, staticFriction = .15f,
                frictionCombine = PhysicsMaterialCombine.Minimum
            };
            // Rounded lower contact can cross the raised edge of the pavement.
            var feet = model.AddComponent<CapsuleCollider>();
            feet.center = new Vector3(0, .36f, 0);
            feet.direction = 2;
            feet.height = 1.65f;
            feet.radius = .36f;
            feet.sharedMaterial = hoofMaterial;
            var torso = model.AddComponent<BoxCollider>();
            torso.center = new Vector3(0, 1, .12f);
            torso.size = new Vector3(.79f, .94f, 2.04f);
            var body = model.AddComponent<Rigidbody>();
            body.mass = PlayerCar.VehicleMass;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.angularDamping = 2;
            body.maxDepenetrationVelocity = 2.5f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            return body;
        }

        // A finite walking force leaves the collision impulse intact. Even
        // after the herd's scheduled finish the cow walks back under physics.
        private static void SteerCow(Rigidbody body, Vector3 target, Quaternion facing, Vector3 stride)
        {
            var error = Vector3.ProjectOnPlane(target - body.position, Vector3.up);
            if (body.IsSleeping() && error.sqrMagnitude < .01f && stride == Vector3.zero) return;
            var desired = Vector3.ClampMagnitude(stride + error * 3, 2.6f);
            var velocity = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            body.AddForce(Vector3.ClampMagnitude((desired - velocity) * 9, 4.5f), ForceMode.Acceleration);
            if (error.sqrMagnitude > 4) facing = Quaternion.LookRotation(error);
            float yaw = Vector3.SignedAngle(body.rotation * Vector3.forward, facing * Vector3.forward, Vector3.up);
            body.AddTorque(Vector3.up * Mathf.Clamp(yaw * .35f - body.angularVelocity.y * 5, -12, 12),
                ForceMode.Acceleration);
        }

        public void ResetWalkers(Traffic traffic)
        {
            if (crossingRoot != null)
            {
                crossingRoot.gameObject.SetActive(false);
                Object.Destroy(crossingRoot.gameObject);
            }
            actors.Clear();
            Cattle.Clear();
            foreach (var cow in pasture)
            {
                cow.body.position = cow.home;
                cow.body.rotation = cow.facing;
                cow.body.linearVelocity = cow.body.angularVelocity = Vector3.zero;
                cow.body.Sleep();
                Cattle.Add(cow.body);
            }
            crossingRoot = new GameObject("Road crossings").transform;
            crossingRoot.SetParent(root, false);
            foreach (var w in traffic.Walkers)
            {
                for (int i = 0; i < w.Count; i++)
                {
                    bool farmer = w.Site.Kind == CrossingKind.Herd && i == 0;
                    bool person = w.People || farmer;
                    bool cow = !person && w.Site.Kind == CrossingKind.Herd;
                    var actor = new GameObject(farmer ? "Farmer" : w.Regular ? "Pat / morning walk" : w.Site.Kind.ToString());
                    actor.transform.SetParent(crossingRoot);
                    var view = new WalkerView { Walk = w, Index = i };
                    Transform Part(Vector3 local, Vector3 size, Material material)
                    {
                        var obj = Box("Walker", local, size, material);
                        DisableVisualCollider(obj);
                        obj.transform.SetParent(actor.transform, false);
                        return obj.transform;
                    }
                    Part(Vector3.up * 1.02f, person ? new Vector3(.5f, .74f, .31f) :
                        new Vector3(cow ? .78f : .45f, cow ? .81f : .54f, cow ? 1.73f : 1.25f),
                        person ? (farmer ? Paint : Stripe) : cow ? white : roof);
                    Part(new Vector3(0, 1.54f, person ? 0 : cow ? 1.04f : .75f),
                        person ? Vector3.one * .32f : new Vector3(.42f, .56f, .42f), cow ? Dark : roof);
                    if (person)
                    {
                        Part(Vector3.up * 1.73f, new Vector3(.53f, .11f, .54f), farmer ? Stripe : w.Regular ? red : Paint);
                        for (int arm = -1; arm <= 1; arm += 2)
                            Part(new Vector3(.31f * arm, 1.02f, .02f), new Vector3(.12f, .61f, .14f), farmer ? Paint : Stripe);
                        if (w.Regular) Part(new Vector3(.39f, .61f, .04f), new Vector3(.23f, .42f, .32f), red);
                    }
                    else if (cow) Part(Vector3.up * 1.05f, new Vector3(.80f, .60f, .66f), Dark);
                    else
                    {
                        Part(new Vector3(0, 1.23f, .62f), new Vector3(.28f, .56f, .28f), roof);
                        Part(new Vector3(0,1.47f,1), new Vector3(.26f,.2f,.25f), Dark);
                        Part(new Vector3(0,1.16f,-.69f), new Vector3(.23f,.24f,.2f), white);
                        for (int side=-1; side<=1; side+=2)
                            Part(new Vector3(side*.16f,1.87f,.73f),new Vector3(.12f,.29f,.13f),roof)
                                .localRotation = Quaternion.Euler(0,0,-side*28);
                    }
                    view.Legs = new Transform[person ? 2 : 4];
                    for (int j = 0; j < view.Legs.Length; j++)
                        view.Legs[j] = Part(new Vector3((j % 2 == 0 ? -1 : 1) * (person ? .13f : .18f), .36f,
                            person ? 0 : j < 2 ? .47f : -.47f), new Vector3(.15f, .73f, .16f), Dark);

                    if (cow)
                    {
                        view.Body = CowBody(actor);
                        Cattle.Add(view.Body);
                    }
                    else
                    {
                        var shape = actor.AddComponent<BoxCollider>();
                        shape.center = Vector3.up * .85f;
                        shape.size = person ? new Vector3(.5f, 1.7f, .4f) : new Vector3(.7f, 1.52f, 1.45f);
                        view.Body = actor.AddComponent<Rigidbody>();
                        view.Body.isKinematic = true;
                        view.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                        view.Body.interpolation = RigidbodyInterpolation.Interpolate;
                    }
                    if (w.People)
                    {
                        Vector3 corner = Unity(w.Site.Point(-w.Start)) +
                            Vector3.Cross(Unity(w.Site.Across), Vector3.up) * 1.7f;
                        var lamp = Box("Pedestrian signal", corner + Vector3.up * 2.1f, Vector3.one * .45f, red);
                        lamp.transform.SetParent(crossingRoot);
                        DisableVisualCollider(lamp);
                        view.Lamp = lamp.GetComponent<Renderer>();
                        var post = Box("Crosswalk post", corner + Vector3.up, new Vector3(.1f, 2, .1f), Dark);
                        post.transform.SetParent(crossingRoot);
                        DisableVisualCollider(post);
                    }
                    actors.Add(view);
                }
            }
            ResetPromenade();
            MoveWalkers(traffic.Tick, true);
        }

        private readonly List<WalkerView> beachWalkers = new();
        public int LocalBoardwalkWalkers { get; private set; }

        private void ResetPromenade()
        {
            beachWalkers.Clear();
            LocalBoardwalkWalkers = 0;
            if (!city.IsBreakwater) return;
            // Reuse the same pedestrian bodies as the signalized crossings.
            var template = actors.Find(v => v.Walk.People);
            if (template == null) return;
            for (int i = 0; i < 26; i++)
            {
                var body = Object.Instantiate(template.Body, crossingRoot);
                body.name = "Strand walker";
                body.gameObject.SetActive(false);
                beachWalkers.Add(new WalkerView
                {
                    Body = body,
                    Legs = new[] { body.transform.GetChild(template.Legs[0].GetSiblingIndex()),
                        body.transform.GetChild(template.Legs[1].GetSiblingIndex()) }
                });
            }
        }

        // Position depends on simulation time, even when the actor was outside
        // the active area. Never advance this footpath on the render clock.
        public void MovePromenade(Vector3 observer, float tick)
        {
            if (LocalBoardwalkWalkers == 0 && (observer.x > -4440 || observer.z > -2500 || observer.z < -4100)) return;
            LocalBoardwalkWalkers = 0;
            for (int i = 0; i < beachWalkers.Count; i++)
            {
                var actor = beachWalkers[i];
                const float length = 30 * 34;
                float metres = Mathf.Repeat((i + .3f) * (2 * length / beachWalkers.Count) +
                    tick * Traffic.Dt * (1.13f + i % 4 * .12f), 2 * length);
                int direction = metres < length ? 1 : -1;
                float section = Mathf.PingPong(metres, length) / 34;
                int index = Mathf.Min(29, Mathf.FloorToInt(section));
                var a = promenade[index];
                var b = promenade[index + 1];
                var point = Vector3.Lerp(a, b, section - index) + Vector3.right * (direction * 1.1f);
                var body = actor.Body;
                if ((point - observer).sqrMagnitude > 205 * 205)
                {
                    if (body.gameObject.activeSelf) body.gameObject.SetActive(false);
                    continue;
                }
                LocalBoardwalkWalkers++;
                var facing = Quaternion.LookRotation((b - a) * direction);
                if (!body.gameObject.activeSelf)
                {
                    body.transform.SetPositionAndRotation(point, facing);
                    body.gameObject.SetActive(true);
                }
                body.MovePosition(point);
                body.MoveRotation(Quaternion.RotateTowards(body.rotation, facing, 7));
                float swing = Mathf.Sin(metres * 4) * 21;
                actor.Legs[0].localRotation = Quaternion.Euler(swing, 0, 0);
                actor.Legs[1].localRotation = Quaternion.Euler(-swing, 0, 0);
            }
        }

        public void MoveWalkers(float tick, bool reset = false)
        {
            if (!reset)
                foreach (var cow in pasture) SteerCow(cow.body, cow.home, cow.facing, Vector3.zero);
            foreach (var view in actors)
            {
                var w = view.Walk;
                bool spawn = reset;
                if (w.Deer)
                {
                    float run = w.Run(view.Index, tick);
                    if (!w.Walking || run < 0 || run > 2*w.Start)
                    {
                        if (view.Body.gameObject.activeSelf) view.Body.gameObject.SetActive(false);
                        continue;
                    }
                    spawn |= !view.Body.gameObject.activeSelf;
                }
                else if (!reset && view.Body.isKinematic && !w.Walking && tick > w.Started + w.Duration + 80) continue;
                float across = w.Offset(view.Index, tick);
                var point = Unity(w.Site.Point(across));
                var facing = Quaternion.LookRotation(Unity(w.Site.Across) * -w.Side);
                float phase = 0;
                if (w.Deer)
                {
                    var along = Vector3.Cross(Unity(w.Site.Across), Vector3.up);
                    point += along * w.AlongRoad(view.Index);
                    float stride = .72f + .035f * (view.Index % 4);
                    phase = Mathf.Repeat(w.Run(view.Index, tick) / (w.Speed * stride), 1);
                    float flight = Mathf.Clamp01(phase / .88f);
                    float airborne = stride * .88f;
                    float lift = 4.905f * airborne * airborne * flight * (1 - flight);
                    var hoof = Unity(w.Site.Across) * .48f;
                    point.y = Mathf.Max(DeerGround(point), Mathf.Max(DeerGround(point + hoof), DeerGround(point - hoof))) + lift + .02f;
                    facing *= Quaternion.Euler(Mathf.Sin(phase*2*Mathf.PI)*-9,0,0);
                }
                else
                {
                    if (Mathf.Abs(across) > w.Site.HalfWidth)
                        point.y = Mathf.Lerp(point.y, TerrainSurface(point), (Mathf.Abs(across) - w.Site.HalfWidth) * .5f);
                    point.y += City.RoadHeight;
                }
                if (spawn)
                {
                    view.Body.transform.SetPositionAndRotation(point, facing);
                    view.Body.gameObject.SetActive(true);
                    view.Body.position = point;
                    view.Body.rotation = facing;
                }
                else if (!view.Body.isKinematic)
                {
                    var stride = w.Walking ? facing * Vector3.forward * w.Speed : Vector3.zero;
                    SteerCow(view.Body, point, facing, stride);
                }
                else
                {
                    view.Body.MovePosition(point);
                    view.Body.MoveRotation(Quaternion.RotateTowards(view.Body.rotation, facing, 3));
                }
                if (view.Lamp) view.Lamp.sharedMaterial = w.WalkSignal ? green : w.Walking ? Stripe : red;
                float swing = w.Deer ? Mathf.Sin(phase * 2 * Mathf.PI) * 46 :
                    w.Walking ? Mathf.Sin(across * 4) * 21 : 0;
                for (int i = 0; i < view.Legs.Length; i++)
                    view.Legs[i].localRotation = Quaternion.Euler((w.Deer ? i < 2 : i == 0 || i == 3) ? swing : -swing, 0, 0);
            }
        }
    }
}
