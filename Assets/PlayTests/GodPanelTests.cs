using System;
using Commute.Presentation;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class GodPanelTests
    {
        private sealed class Probe : DirectorPower, IDirectorSensor
        {
            public Probe(string id) : base(id, id, id, 1, 0, 1) { }
            public bool Observe(DirectorContext context) => true;
            public override Intervention Propose(DirectorContext context, out string blocker)
            {
                blocker = null;
                return new Intervention(Id, "fixture", 40, c => EffectState.Active, () => { });
            }
        }

        [TestCase(800, 600)]
        [TestCase(1280, 720)]
        [TestCase(2564, 990)]
        public void ToolsColumnLeavesNavigationAndOfferClickable(int width, int height)
        {
            var hud = new NavigationHudLayout(width, height, NavigationHud.MaxSize, true);
            var bounds = GodPanel.Bounds(height / hud.UiScale);
            Assert.That(bounds.Overlaps(hud.Status), Is.False);
            Assert.That(bounds.Overlaps(hud.Panel), Is.False);
            Assert.That(bounds.Overlaps(hud.Offer), Is.False);
            Assert.That(bounds.height - 456, Is.GreaterThan(250));
            Assert.That(bounds.yMax * hud.UiScale, Is.LessThan(height));
        }

        [Test]
        public void ReopenOnlyToastsNewEventsAndRetainsAllSimultaneousChanges()
        {
            var panel = new GodPanel();
            var traffic = new Traffic(City.FirstCommute().Bake(), 17, 0);
            var a = new Probe("synthetic-crossing");
            var b = new Probe("synthetic-road");
            var d = new GodDirector(17, a);
            d.Register(b);
            d.Register(a);
            d.Begin(0);
            panel.Open(d);
            d.Command("ClearSolo", a.Id);
            panel.RefreshToast(d);
            Assert.That(panel.Toast, Is.Null);
            void Advance(int ticks)
            {
                for (int i = 0; i < ticks; ++i)
                {
                    traffic.Step(Array.Empty<Obstacle>());
                    d.Step(traffic, 0, 0, 0, 300);
                }
            }
            Advance(1);
            panel.RefreshToast(d);
            Assert.That(panel.Toast.Kind, Is.EqualTo("Started"));
            Assert.That(panel.Toast.Text, Does.Contain(a.Id));
            d.Command("Relief", value: 1);
            d.Command("Solo", b.Id);
            Advance(1);
            Assert.That(d.Active.Count, Is.EqualTo(2));
            panel.Open(d);
            panel.RefreshToast(d);
            Assert.That(panel.Toast, Is.Null);
            int count = d.Events.Count;
            d.Command("ClearSolo", b.Id);
            panel.RefreshToast(d);
            // One command and one outcome/cancellation pair for each active intervention.
            Assert.That(d.Events.Count, Is.EqualTo(count + 5));
            Assert.That(d.Events[count + 1].Kind, Is.EqualTo("Outcome"));
            Assert.That(d.Events[count + 3].Kind, Is.EqualTo("Outcome"));
            Assert.That(panel.Toast.Kind, Is.EqualTo("Cancelled"));
            Assert.That(d.Active.Count, Is.Zero);
            d.Command("Enable", value: 0);
            Advance(120);
            panel.RefreshToast(d);
            Assert.That(panel.Toast, Is.Null);
            Assert.That(d.Export(), Does.Contain(a.Id).And.Contain(b.Id).And.Contain("Cancelled"));
        }
    }
}
