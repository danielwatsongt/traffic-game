using System;
using System.Linq;
using System.Numerics;
using Commute.Simulation;
using NUnit.Framework;

namespace Commute.Tests
{
    public sealed class DeceptionTests
    {
        private sealed class Opportunity : IDirectorSensor
        {
            public bool Observe(DirectorContext c) => c.Tick == 1;
        }

        [TestCase("gps.stale")]
        [TestCase("gps.bias")]
        public void ReportsChangeOnlyGuidanceThenClearImmediately(string id)
        {
            var graph = City.FirstCommute().Bake();
            var control = new Traffic(graph, 197, 100);
            var traffic = new Traffic(graph, 197, 100);
            var director = new GodDirector(197, new Opportunity());
            var gps = new Navigation(graph, new DirectorReporting(director));
            int lane = graph.Route(graph.Home, graph.Work, traffic.Cost)[0];
            float distance = graph.Lanes[lane].Length - 3;
            gps.Update(traffic, lane, distance, 0);
            director.Command("ClearSolo", id);
            for (int i = 1; i <= 120; i++)
            {
                control.Step(Array.Empty<Obstacle>());
                traffic.Step(Array.Empty<Obstacle>());
                gps.Update(traffic, lane, distance, 0);
                if (i < 40) continue;
                director.Step(traffic, lane, 3, 0, 900, gps);
                if (id == "gps.stale")
                    Assert.That(gps.ActualTraffic.SourceTick - gps.ReportedTraffic.SourceTick, Is.InRange(1, 200));
                else Assert.That(gps.Eta, Is.GreaterThan(gps.ActualEta));
                CollectionAssert.AreEqual(control.Drivers.Select(d => (d.Id, d.Lane, d.Along, d.Speed)),
                    traffic.Drivers.Select(d => (d.Id, d.Lane, d.Along, d.Speed)));
            }
            Assert.That(director.Starts, Is.EqualTo(1));
            director.Command("Clear");
            Assert.That(gps.ReportedTraffic, Is.SameAs(gps.ActualTraffic));
            Assert.That(gps.DisplayedEta, Is.EqualTo(gps.ActualEta));
        }

        [TestCase(75, false)]
        [TestCase(100, true)]
        public void LongLegalDetourRequiresHighIntensity(int intensity, bool expected)
        {
            // Ten sections at 6.5 m/s instead of 10 m/s cost about 100 seconds.
            var nodes = Enumerable.Range(0, 12).Select(i => new Vector3(200 * i, 0, 0))
                .Concat(Enumerable.Range(2, 9).Select(i => new Vector3(200 * i, 0, 40))).ToArray();
            Lane Link(int id, int from, int to, float speed)
            {
                var offset = 5 * Vector3.Normalize(nodes[to] - nodes[from]);
                return new Lane(id, from, to, id, -1, 0, new[] { nodes[from] + offset, nodes[to] - offset },
                    4, speed, false, RoadClass.Arterial);
            }
            var lanes = Enumerable.Range(0, 11).Select(i => Link(i, i, i + 1, 10))
                .Concat(Enumerable.Range(11, 10).Select(i => Link(i, i == 11 ? 1 : i,
                    i == 20 ? 11 : i + 1, 6.5f))).ToArray();
            var graph = new RoadNetwork(nodes, lanes, Enumerable.Repeat(Control.Priority, nodes.Length).ToArray(), 0, 11);
            var traffic = new Traffic(graph, 197, 0);
            var director = new GodDirector(197, new Opportunity());
            var gps = new Navigation(graph, new DirectorReporting(director));
            var offers = new RouteOffers(gps);
            director.Command("ClearSolo", "gps.offer");
            director.Command("Intensity", value: intensity);
            traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, 0, 180, 0);
            float original = gps.ActualEta;
            director.Step(traffic, 0, 10, 10, 900, gps, offers);
            Assert.That(offers.Pending != null, Is.EqualTo(expected), director.Export());
            if (!expected) return;
            Assert.That(offers.TryAccept(offers.Pending, 1, 10), Is.True);
            Assert.That(gps.ActualEta - original, Is.InRange(90f, 150f));
        }

        [TestCase("accept")]
        [TestCase("decline")]
        [TestCase("expire")]
        [TestCase("clear")]
        public void MisleadingOfferLeavesChoiceToDriver(string response)
        {
            var nodes = new[] { Vector3.Zero, new Vector3(200, 0, 0), new Vector3(500, 0, 0),
                new Vector3(500, 0, 80), new Vector3(800, 0, 0) };
            Lane Link(int id, int from, int to)
            {
                var offset = 5 * Vector3.Normalize(nodes[to] - nodes[from]);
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
            director.Command("ClearSolo", "gps.offer");
            traffic.Step(Array.Empty<Obstacle>());
            gps.Update(traffic, 0, 180, 0);
            float original = gps.ActualEta;
            director.Step(traffic, 0, 10, 10, 900, gps, offers);
            var card = offers.Pending;
            Assert.That(card, Is.Not.Null, director.Export());
            Assert.That(card.Savings, Is.GreaterThanOrEqualTo(15));
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(1));
            if (response == "accept") Assert.That(offers.TryAccept(card, 1, 10), Is.True);
            if (response == "decline") offers.Decline(card, 1);
            if (response == "expire") offers.Update(15, 10);
            if (response == "clear") director.Command("Clear");
            Assert.That(offers.Pending, Is.Null);
            traffic.Step(Array.Empty<Obstacle>());
            director.Step(traffic, 0, 10, 10, 900, gps, offers);
            Assert.That(gps.ReportedTraffic, Is.SameAs(gps.ActualTraffic));
            Assert.That(gps.Preference, Is.EqualTo(RoutePreference.Arterial));
            Assert.That(gps.ActiveRoute.Legs[1].EntryLane, Is.EqualTo(response == "accept" ? 3 : 1));
            if (response == "accept") Assert.That(gps.ActualEta, Is.GreaterThan(original));
            else Assert.That(gps.ActualEta, Is.EqualTo(original));
        }
    }
}
