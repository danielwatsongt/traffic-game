using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // Keep the walking lane clear of randomly generated frontage. Deer use
        // a pair of tree stands, cattle the existing WestFarm stock lane.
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

        public void ResetWalkers(Traffic traffic)
        {
            if (crossingRoot != null)
            {
                crossingRoot.gameObject.SetActive(false);
                Object.Destroy(crossingRoot.gameObject);
            }
            actors.Clear();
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
                    else Part(new Vector3(0, 1.23f, .62f), new Vector3(.28f, .56f, .28f), roof);
                    view.Legs = new Transform[person ? 2 : 4];
                    for (int j = 0; j < view.Legs.Length; j++)
                        view.Legs[j] = Part(new Vector3((j % 2 == 0 ? -1 : 1) * (person ? .13f : .18f), .36f,
                            person ? 0 : j < 2 ? .47f : -.47f), new Vector3(.15f, .73f, .16f), Dark);

                    var shape = actor.AddComponent<BoxCollider>();
                    shape.center = Vector3.up * .85f;
                    shape.size = person ? new Vector3(.5f, 1.7f, .4f) : new Vector3(.7f, 1.52f, cow ? 2 : 1.45f);
                    view.Body = actor.AddComponent<Rigidbody>();
                    view.Body.isKinematic = true;
                    view.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    view.Body.interpolation = RigidbodyInterpolation.Interpolate;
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
            MoveWalkers(traffic.Tick, true);
        }

        public void MoveWalkers(float tick, bool reset = false)
        {
            foreach (var view in actors)
            {
                var w = view.Walk;
                if (!reset && !w.Walking && tick > w.Started + w.Duration + 80) continue;
                float across = w.Offset(view.Index, tick);
                var point = Unity(w.Site.Point(across));
                if (Mathf.Abs(across) > w.Site.HalfWidth)
                    point.y = Mathf.Lerp(point.y, TerrainSurface(point), (Mathf.Abs(across) - w.Site.HalfWidth) * .5f);
                point.y += City.RoadHeight;
                var facing = Quaternion.LookRotation(Unity(w.Site.Across) * -w.Side);
                if (reset)
                {
                    view.Body.position = point;
                    view.Body.rotation = facing;
                }
                else
                {
                    view.Body.MovePosition(point);
                    view.Body.MoveRotation(Quaternion.RotateTowards(view.Body.rotation, facing, 3));
                }
                if (view.Lamp) view.Lamp.sharedMaterial = w.WalkSignal ? green : w.Walking ? Stripe : red;
                float swing = w.Walking ? Mathf.Sin(across * 4) * 21 : 0;
                for (int i = 0; i < view.Legs.Length; i++)
                    view.Legs[i].localRotation = Quaternion.Euler(i == 0 || i == 3 ? swing : -swing, 0, 0);
            }
        }
    }
}
