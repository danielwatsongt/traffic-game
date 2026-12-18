using System.Collections;
using System.Linq;
using N3 = System.Numerics.Vector3;
using UnityEngine.TestTools;
using Commute.Gameplay;
using Commute.Presentation;
using Commute.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace Commute.Tests
{
    public sealed class OfferHudProbe : MonoBehaviour
    {
        public RouteOffer Card;
        public bool Painted;
        private NavigationHud hud;

        private void Awake() => hud = new NavigationHud();

        private void OnGUI()
        {
            if (Card == null) return;
            var layout = new NavigationHudLayout(Screen.width, Screen.height, 1, false);
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(layout.UiScale, layout.UiScale, 1));
            hud.DrawOffer(layout.Offer, Card);
            GUI.matrix = matrix;
            Painted |= Event.current.type == EventType.Repaint;
        }
    }

    public sealed class NavigationHudTests
    {
        private sealed class Opportunity : IDirectorSensor
        {
            public bool Observe(DirectorContext c) => c.Tick == 1;
        }

        [UnityTest]
        public IEnumerator DirectorDetourRepaintsAndRemainsActionable()
        {
            var nodes = new[] { N3.Zero, new N3(200, 0, 0), new N3(500, 0, 0),
                new N3(500, 0, 80), new N3(800, 0, 0) };
            Lane Link(int id, int from, int to)
            {
                var offset = 5 * N3.Normalize(nodes[to] - nodes[from]);
                return new Lane(id, from, to, id, -1, 0, new[] { nodes[from] + offset, nodes[to] - offset },
                    4, 10, false, RoadClass.Arterial);
            }
            var graph = new RoadNetwork(nodes,
                new[] { Link(0, 0, 1), Link(1, 1, 2), Link(2, 2, 4), Link(3, 1, 3), Link(4, 3, 4) },
                Enumerable.Repeat(Control.Priority, nodes.Length).ToArray(), 0, 4);
            var traffic = new Traffic(graph, 197, 0);
            var director = new GodDirector(197, new Opportunity());
            var gps = new Navigation(graph, new DirectorReporting(director));
            var offers = new RouteOffers(gps);
            director.Command("Intensity", value: 100);
            director.Command("ClearSolo", "gps.offer");
            traffic.Step(System.Array.Empty<Obstacle>());
            gps.Update(traffic, 0, 180, 0);
            float original = gps.ActualEta;
            director.Step(traffic, 0, 10, 10, 900, gps, offers);
            var card = offers.Pending;
            offers.Update(.05, 10);
            Assert.That(card, Is.Not.Null, director.Export());
            Assert.That(offers.Pending, Is.SameAs(card));
            var host = new GameObject("Offer HUD test");
            try
            {
                // Unity batch tests do not render the Game view.
                // Exercise the real card and acceptance on every backend.
                var layout = new NavigationHudLayout(2564, 990, 1, false);
                Assert.That(layout.Offer.height, Is.GreaterThanOrEqualTo(104));
                if (!Application.isBatchMode && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var probe = host.AddComponent<OfferHudProbe>();
                    probe.Card = card;
                    for (int frame = 0; frame < 60 && !probe.Painted; frame++) yield return null;
                    Assert.That(probe.Painted, Is.True);
                }
                Assert.That(offers.TryAccept(card, 2, 10), Is.True);
                Assert.That(gps.ActualEta, Is.GreaterThan(original));
                Assert.That(offers.Pending, Is.Null);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [TestCase(2564, 990)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 720)]
        [TestCase(1024, 576)]
        [TestCase(800, 600)]
        public void HudAndToolsFitWithRoomForOffers(int width, int height)
        {
            var normal = new NavigationHudLayout(width, height, 1, false);
            Assert.That(normal.Panel.width * normal.UiScale / width, Is.InRange(.25f, .30f));
            var small = new NavigationHudLayout(width, height, NavigationHud.MinSize, false);
            var large = new NavigationHudLayout(width, height, NavigationHud.MaxSize, false);
            Assert.That(small.Panel.width, Is.LessThan(normal.Panel.width));
            Assert.That(large.Panel.width, Is.GreaterThan(normal.Panel.width));
            var expandedSmall = new NavigationHudLayout(width, height, NavigationHud.MinSize, true);
            var expandedLarge = new NavigationHudLayout(width, height, NavigationHud.MaxSize, true);
            Assert.That(expandedLarge.Panel.width, Is.GreaterThan(expandedSmall.Panel.width));

            foreach (float size in new[] { NavigationHud.MinSize, 1, NavigationHud.MaxSize })
            foreach (bool expanded in new[] { false, true })
            {
                var layout = new NavigationHudLayout(width, height, size, expanded, tuning: true, diagnostics: true);
                var viewport = new Rect(0, 0, width / layout.UiScale, height / layout.UiScale);
                Rect[] panels = { layout.Status, layout.Tuning, layout.Diagnostics, layout.Panel, layout.Offer };
                for (int i = 0; i < panels.Length; i++)
                {
                    AssertInside(viewport, panels[i]);
                    for (int j = 0; j < i; j++)
                        Assert.That(panels[i].Overlaps(panels[j]), Is.False, $"Panels {j} and {i}");
                }

                Rect[] hud = { layout.Map, layout.Guidance, layout.Preferences, layout.Sizing };
                for (int i = 0; i < hud.Length; i++)
                {
                    AssertInside(layout.Panel, hud[i]);
                    for (int j = 0; j < i; j++)
                        Assert.That(hud[i].Overlaps(hud[j]), Is.False, $"GPS regions {j} and {i}");
                }

                var map = layout.MapPixels();
                Assert.That(map.width, Is.EqualTo(map.height));
                Assert.That(map.xMin, Is.GreaterThan(0));
                Assert.That(map.xMax, Is.LessThan(width));
                Assert.That(map.yMin, Is.GreaterThan(0));
                Assert.That(map.yMax, Is.LessThan(height));
                if (!expanded)
                    Assert.That(layout.Panel.xMin, Is.GreaterThan(viewport.center.x));
            }
        }

        [Test]
        public void MapOverlaysFitInBothModesAtCompactHudSizes()
        {
            foreach (var (width, height) in new[] { (800, 600), (1280, 720), (2564, 990) })
            foreach (bool fullCity in new[] { false, true })
            {
                float size = width == 2564 ? 1 : NavigationHud.MinSize;
                var hud = new NavigationHudLayout(width, height, size, fullCity);
                var map = new Rect(0, 0, hud.Map.width, hud.Map.height);
                var overlay = new NavigationMap.OverlayLayout(map, fullCity);
                foreach (bool hasReport in new[] { false, true })
                {
                    var items = new System.Collections.Generic.List<(string name, Rect rect)>
                    {
                        ("Mode", overlay.Mode), ("Traffic", overlay.Traffic),
                        ("North", overlay.NorthLabel), ("Compass", overlay.Compass)
                    };
                    if (!fullCity)
                    {
                        items.AddRange(new[] { ("Zoom out", overlay.ZoomOut), ("Zoom in", overlay.ZoomIn),
                            ("Auto", overlay.Auto), ("Orientation", overlay.Orientation) });
                    }
                    if (hasReport)
                    {
                        items.AddRange(new[] { ("Slow swatch", overlay.SlowSwatch), ("Slow", overlay.SlowLabel),
                            ("Heavy swatch", overlay.HeavySwatch), ("Heavy", overlay.HeavyLabel) });
                    }
                    else items.Add(("Awaiting report", overlay.AwaitingReport));

                    for (int i = 0; i < items.Count; i++)
                    {
                        AssertInside(map, items[i].rect);
                        for (int j = 0; j < i; j++)
                            Assert.That(items[i].rect.Overlaps(items[j].rect), Is.False,
                                $"{width}x{height}, city={fullCity}: {items[i].name} and {items[j].name}");
                    }

                    foreach (var marker in new[] { overlay.Mode.center, map.center,
                        new Vector2(map.width, 0), new Vector2(map.width, map.height) })
                    {
                        var work = overlay.WorkLabel(marker);
                        AssertInside(map, work);
                        foreach (var (name, rect) in items)
                            Assert.That(work.Overlaps(rect), Is.False, $"Work and {name} at {marker}");
                    }
                }
            }
        }

        [Test]
        public void NewHudRestoresSavedSizeAndBoundsIt()
        {
            const string key = NavigationHud.SizeKey;
            bool existed = PlayerPrefs.HasKey(key);
            float original = PlayerPrefs.GetFloat(key);
            try
            {
                PlayerPrefs.DeleteKey(key);
                Assert.That(new NavigationHud().Size, Is.EqualTo(1));
                new NavigationHud().SetSize(1.2f);
                Assert.That(new NavigationHud().Size, Is.EqualTo(1.2f));
                new NavigationHud().SetSize(5);
                Assert.That(new NavigationHud().Size, Is.EqualTo(NavigationHud.MaxSize));
            }
            finally
            {
                if (existed) PlayerPrefs.SetFloat(key, original);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FreewayNoticeWaitsForTheRoadActuallyTaken(bool takeExit)
        {
            var graph = City.FreewayRevolution().Bake();
            var traffic = new Traffic(graph, 197, 0);
            var gps = new Navigation(graph);
            var notice = new RecalculationNotice(graph);
            bool Move(int lane, float remaining, double time)
            {
                gps.Update(traffic, lane, remaining, (int)RoutePreference.Freeway);
                return notice.Observe(gps, time);
            }

            Assert.That(Move(520, graph.Lanes[520].Length, 0), Is.False);
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(376));
            Assert.That(Move(520, 20, 1), Is.False);
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(524));
            Assert.That(notice.Visible(1), Is.False);
            if (takeExit) Assert.That(Move(521, 5, 2), Is.False);
            int actual = takeExit ? 376 : 524;
            Assert.That(Move(actual, graph.Lanes[actual].Length - 3, 3), Is.EqualTo(!takeExit));
            Assert.That(notice.Visible(3), Is.EqualTo(!takeExit));
            Assert.That(Move(actual, graph.Lanes[actual].Length - 15, 4), Is.False);
            Assert.That(notice.Visible(4.5), Is.False);
        }

        [Test]
        public void AutomaticReplanHidesGuidanceForOneAndAHalfSecondsWithoutStallingGps()
        {
            var city = new City();
            city.Home = city.Junction(-400, 0, Control.Priority);
            city.Work = city.Junction(0, 0, Control.Priority);
            int south = city.Junction(0, -400, Control.Priority);
            city.Road(city.Home, city.Work, 16, oneWay: true);
            city.Road(south, city.Work, 16, oneWay: true);
            var graph = city.Bake();
            var traffic = new Traffic(graph, 37, 0);
            var gps = new Navigation(graph);
            var notice = new RecalculationNotice(graph);

            void Move(int lane, double time, int choice = 0)
            {
                gps.Update(traffic, lane, 150, choice);
                notice.Observe(gps, time);
            }

            Move(0, 1);
            Assert.That(notice.Visible(1), Is.False);
            Move(0, 3);
            Assert.That(notice.Visible(3), Is.False);
            Move(1, 4);
            Assert.That(gps.ActiveRoute.Legs[0].EntryLane, Is.EqualTo(1));
            Assert.That(notice.Visible(4), Is.True);
            Move(1, 5);
            Assert.That(notice.Visible(5.499), Is.True);
            Assert.That(notice.Visible(5.5), Is.False);
            Move(0, 6);
            Assert.That(notice.Visible(6), Is.True);
            Move(0, 6.1, 1);
            Assert.That(notice.Visible(6.1), Is.False, "An explicit route choice is immediate");
            Move(1, 7, 1);
            notice.Observe(gps, 7, manual: true);
            Assert.That(notice.Visible(7), Is.False);
        }

        [Test]
        public void FullCityCompositeShowsReportedTrafficAndKeepsTheLowerRouteUnderTheBridge()
        {
            var city = new City();
            city.Home = city.Junction(-1200, 0, Control.Priority);
            int bend = city.Junction(700, 0, Control.Priority);
            city.Work = city.Junction(700, 1200, Control.Priority);
            int south = city.Junction(0, -1200, Control.Priority, 12);
            int north = city.Junction(0, 1200, Control.Priority, 12);
            city.Road(city.Home, bend, 16, oneWay: true, roadClass: RoadClass.Arterial);
            city.Road(bend, city.Work, 16, oneWay: true);
            city.Road(south, north, 30, oneWay: true, freeway: true);
            var graph = city.Bake();
            var geometry = new NavigationMapGeometry(city);
            Assert.That(geometry.Bridges, Is.Not.Empty);
            foreach (var bridge in geometry.Bridges) Assert.That(bridge.Road, Is.EqualTo(2));
            Assert.That(graph.Movement(0, 1), Is.Not.Null);
            Assert.That(graph.AllowsMovement(0, 2), Is.False);

            var map = new NavigationMap(city, graph);
            try
            {
                var traffic = new Traffic(graph, 37, 0);
                var gps = new Navigation(graph, new BridgePenalty());
                var frame = new Color32[600 * 560];
                var viewport = new RectInt(52, 19, 512, 512);
                var start = graph.Lanes[0].At(360, out _);
                for (int choice = 0; choice < 3; choice++)
                {
                    gps.Update(traffic, 0, graph.Lanes[0].Length - 360, choice);
                    Assert.That(gps.ActiveRoute.Legs.Count, Is.EqualTo(2));
                    map.Composite(frame, 600, 560, viewport, gps, true, CityGeometry.Unity(start),
                        Vector3.right, CityGeometry.Unity(graph.Nodes[city.Work]));
                    var route = At(-350, 0);
                    Assert.That(route.g, Is.GreaterThan(route.r));
                    Assert.That(route.g, Is.GreaterThan(230));
                    Assert.That(At(-1060, 0).g, Is.LessThan(200), "The completed part of the lane is unhighlighted");
                    var cross = At(0, 0);
                    Assert.That(cross.r, Is.GreaterThan(225), "The upper road shows the reported slowdown");
                    Assert.That(cross.g, Is.LessThan(120), "The lower route passes beneath the freeway");
                    map.Composite(frame, 600, 560, viewport, gps, true, CityGeometry.Unity(start),
                        Vector3.right, CityGeometry.Unity(graph.Nodes[city.Work]), recalculating: true);
                    Assert.That(At(-350, 0).g, Is.LessThan(200), "Recalculating hides the route");
                    Assert.That(At(0, 0).r, Is.GreaterThan(225), "Traffic remains visible");
                    map.Composite(frame, 600, 560, viewport, gps, true, CityGeometry.Unity(start),
                        Vector3.right, CityGeometry.Unity(graph.Nodes[city.Work]));
                    Assert.That(At(-350, 0).g, Is.GreaterThan(230), "The route returns at rest");
                }
                Assert.That(frame[0].a, Is.Zero, "Composite remains within the top-left viewport");

                gps.Update(traffic, -1, 0, 0);
                map.Composite(frame, 600, 560, viewport, gps, true, Vector3.zero, Vector3.right,
                    CityGeometry.Unity(graph.Nodes[city.Work]));
                Assert.That(At(-350, 0).g, Is.LessThan(200), "An unreliable match clears the route");

                Color32 At(float x, float z)
                {
                    float scale = 511 / (city.WorldHalfSize * 2 * 1.08f);
                    int px = viewport.x + Mathf.RoundToInt(255.5f + x * scale);
                    int py = 560 - viewport.yMax + Mathf.RoundToInt(255.5f + z * scale);
                    return frame[py * 600 + px];
                }
            }
            finally
            {
                map.Dispose();
            }
        }

        [Test]
        public void DestinationIsRoundOnBothMapsAndPointsOutwardBeyondTheGpsEdge()
        {
            var city = City.FirstCommute();
            var graph = city.Bake();
            var gps = new Navigation(graph, new BridgePenalty());
            var map = new NavigationMap(city, graph);
            try
            {
                var frame = new Color32[512 * 512];
                int[] Marker(bool fullCity, float east)
                {
                    map.Composite(frame, 512, 512, new RectInt(0, 0, 512, 512), gps,
                        fullCity, Vector3.zero, Vector3.forward, Vector3.right * east);
                    return Enumerable.Range(0, frame.Length).Where(i => frame[i].r == 255 &&
                        frame[i].g > 195 && frame[i].g < 210 && frame[i].b < 100).ToArray();
                }
                foreach (bool full in new[] { false, true })
                {
                    var dot = Marker(full, 260);
                    Assert.That(dot.Length, Is.GreaterThan(100));
                    Assert.That(dot.Max(i => i % 512) - dot.Min(i => i % 512), Is.EqualTo(14));
                    Assert.That(dot.Max(i => i / 512) - dot.Min(i => i / 512), Is.EqualTo(14));
                }
                var arrow = Marker(false, 1500);
                int tip = arrow.Max(i => i % 512);
                Assert.That(tip, Is.GreaterThan(500));
                Assert.That(arrow.Count(i => i % 512 == tip), Is.LessThan(arrow.Count(i => i % 512 == tip - 12)));
            }
            finally { map.Dispose(); }
        }

        [Test]
        public void AutoZoomWidensWithSpeedAndHasAnUpperLimit()
        {
            Assert.That(NavigationMap.AutoSpan(0), Is.EqualTo(750));
            Assert.That(NavigationMap.AutoSpan(18), Is.GreaterThan(NavigationMap.AutoSpan(0)));
            Assert.That(NavigationMap.AutoSpan(37), Is.GreaterThan(NavigationMap.AutoSpan(18)));
            Assert.That(NavigationMap.AutoSpan(90), Is.EqualTo(NavigationMap.AutoSpan(37)));
        }

        private sealed class BridgePenalty : ITrafficReportingProvider
        {
            public string Name => "Bridge slowdown";
            public TrafficSample Report(TrafficSample sample) =>
                sample.WithCosts((lane, observation) => observation.CostSeconds + (lane == 2 ? 120 : 0));
        }

        private static void AssertInside(Rect outer, Rect inner)
        {
            Assert.That(inner.xMin, Is.GreaterThanOrEqualTo(outer.xMin));
            Assert.That(inner.yMin, Is.GreaterThanOrEqualTo(outer.yMin));
            Assert.That(inner.xMax, Is.LessThanOrEqualTo(outer.xMax + .01f));
            Assert.That(inner.yMax, Is.LessThanOrEqualTo(outer.yMax + .01f));
        }
    }
}
