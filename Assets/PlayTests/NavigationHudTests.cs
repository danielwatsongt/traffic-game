using Commute.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Commute.Tests
{
    public sealed class NavigationHudTests
    {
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

        private static void AssertInside(Rect outer, Rect inner)
        {
            Assert.That(inner.xMin, Is.GreaterThanOrEqualTo(outer.xMin));
            Assert.That(inner.yMin, Is.GreaterThanOrEqualTo(outer.yMin));
            Assert.That(inner.xMax, Is.LessThanOrEqualTo(outer.xMax + .01f));
            Assert.That(inner.yMax, Is.LessThanOrEqualTo(outer.yMax + .01f));
        }
    }
}
