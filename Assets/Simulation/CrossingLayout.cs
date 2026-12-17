using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public enum CrossingKind { Deer, Herd, Pedestrian }

    // Both presentation and the traffic model use these exact pavement samples.
    public sealed class CrossingSite
    {
        public CrossingKind Kind;
        public int Road, Node = -1, WalkSignal = -1;
        public Vector3 Center, Across;
        public float HalfWidth, Grade, FarmDistance;
        public int[] Lanes;
        public float[] Stations;
        public Vector3 Point(float offset) => Center + Across * offset + Vector3.UnitY * (offset * Grade);
        public bool Eligible(float radius) => Kind == CrossingKind.Pedestrian ||
            (Kind == CrossingKind.Herd ? FarmDistance <= radius : FarmDistance > radius);
    }

    public sealed class CrossingLayout
    {
        // WestFarm's two paddocks extend about 92 m along and 68 m across the road.
        public const float DefaultRadius = 120;
        public readonly Vector3[] CattleGates;
        public readonly List<CrossingSite> Sites = new();
        public static int PastureGate(City.Street road) => (int)Math.Round((road.Pavement.Length - 1) * .79f);

        public static bool Rural(City city, City.Street road, Vector3 p) =>
            !road.Freeway && !road.OneWay && !road.Distributor &&
            road.Class is RoadClass.Local or RoadClass.Collector or RoadClass.Arterial &&
            city.LandUse(p.X, p.Z) == City.District.Rural;

        public static float Nearest(Vector3 p, Vector3[] gates)
        {
            float distance = float.PositiveInfinity;
            foreach (var gate in gates)
                distance = Math.Min(distance, new Vector2(gate.X - p.X, gate.Z - p.Z).Length());
            return distance;
        }

        public CrossingLayout(City city, RoadNetwork graph)
        {
            CattleGates = city.Streets.Where(r => city.StreetWorks[r] == StreetTreatment.FarmFence)
                .Select(r => r.Pavement[PastureGate(r)]).ToArray();
            var lanes = graph.Lanes.ToLookup(l => l.Road);
            for (int id = 0; id < city.Streets.Count; id++)
            {
                var r = city.Streets[id];
                if (r.OneWay || r.Freeway || r.Distributor || r.Class == RoadClass.Ramp ||
                    r.Structure && city.StreetWorks[r] != StreetTreatment.FarmFence) continue;
                var deck = r.Pavement;
                CrossingSite Site(int i, CrossingKind kind)
                {
                    var center = deck[i];
                    return new CrossingSite
                    {
                        Road = id, Kind = kind, Center = center, Across = City.Right(deck, i),
                        HalfWidth = r.HalfPavement, Grade = r.CrossGrade[i],
                        Lanes = lanes[id].Select(l => l.Id).ToArray(),
                        Stations = lanes[id].Select(l => l.Project(center, out _)).ToArray(),
                        FarmDistance = Nearest(center, CattleGates)
                    };
                }

                bool cattle = city.StreetWorks[r] == StreetTreatment.FarmFence;
                if ((cattle || city.StreetWorks[r] == StreetTreatment.None && !r.HasParking) &&
                    lanes[id].First().Length > 150)
                {
                    var site = Site(cattle ? PastureGate(r) : deck.Length / 2, cattle ? CrossingKind.Herd : CrossingKind.Deer);
                    bool Clear(Vector3 p) => Rural(city, r, p) &&
                        Math.Abs(city.GroundAt(p.X, p.Z) - p.Y) < 3;
                    if (Rural(city, r, site.Center) && Clear(site.Point(-18)) && Clear(site.Point(18)) &&
                        graph.Rail?.Intersects(site.Center, 30) != true)
                    {
                        Sites.Add(site);
                        continue;
                    }
                }

                // Ordinary signalized corners only. The parallel green authorizes walking.
                if (r.HalfPavement > 9 || city.LandUse(deck[0].X, deck[0].Z) == City.District.Rural) continue;
                foreach (int node in new[] { r.To, r.From })
                {
                    if (graph.Controls[node] != Control.Signal || graph.IsFreewayPort(node) ||
                        graph.Trips.DiamondSignals.ContainsKey(node) || node == graph.Trips.RavineEast) continue;
                    var site = Site(node == r.From ? 0 : deck.Length - 1, CrossingKind.Pedestrian);
                    foreach (int incoming in graph.Incoming[node])
                    {
                        var lane = graph.Lanes[incoming];
                        lane.At(lane.Length, out var direction);
                        if (lane.Road == id || Math.Abs(Vector3.Dot(direction, site.Across)) < .83f) continue;
                        site.Node = node;
                        site.WalkSignal = incoming;
                        Sites.Add(site);
                        break;
                    }
                    if (site.Node >= 0) break;
                }
            }
        }
    }
}
