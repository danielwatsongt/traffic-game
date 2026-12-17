using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private readonly Dictionary<(int,int), (int tick, int[] path)> freightPaths = new();
        private Random freightRandom;
        private float freightSupply = 1;
        public int MovingFreewayVehicles { get; private set; }
        public int MovingHeavyVehicles { get; private set; }
        public int FreightDepartures { get; private set; }
        public int FreightArrivals { get; private set; }
        public int LoadedDepartures { get; private set; }

        private void StepFreight()
        {
            int trucks = 0, moving = 0;
            bool sample = Tick % 20 == 0;
            foreach (var driver in Drivers)
            {
                if (driver.Displaced) continue;
                if (sample && Network.Lanes[driver.Lane].Freeway && driver.Speed > .5f)
                {
                    moving++;
                    if (driver.Rig != null) trucks++;
                }
                if (driver.Rig == null) continue;
                Pose(driver,out var center,out var forward);
                driver.Rig.Advance(center,forward);
            }
            if (!sample) return;
            MovingFreewayVehicles = moving;
            MovingHeavyVehicles = trucks;
            // Adjust only future freight requests. Never remove vehicles to
            // satisfy a percentage or promote a passing car into a tractor.
            if (moving > 100 && Fleet.HeavyShare > 0)
                freightSupply = Math.Clamp(1 + (Fleet.HeavyShare - trucks/(float)moving) * 9,.2f,2.5f);
        }

        private float FreightCost(Lane lane)
        {
            if (lane.Class == RoadClass.Local || lane.ChicaneCenter >= 0 || lane.Width < 3.2f ||
                lane.Name is "Terminal" or "Storage" or "Vista" or "Radio" or "Saddle" or "Orchard" ||
                lane.Name?.StartsWith("Spine Express",StringComparison.Ordinal) == true)
                return float.PositiveInfinity;
            return Cost(lane) + (lane.Class == RoadClass.Collector ? 4 : 0);
        }

        private int[] FreightPath(int source, int destination)
        {
            if (!freightPaths.TryGetValue((source,destination),out var cached) || Tick - cached.tick >= 600)
            {
                int[] route = TrafficRoute(source,destination,FreightCost);
                for (int i = 0; i < route.Length; i++)
                {
                    var lane = Network.Lanes[route[i]];
                    if (float.IsPositiveInfinity(FreightCost(lane)) || i > 0 && Network.Lanes[route[i-1]].From == lane.To)
                    {
                        route = Array.Empty<int>();
                        break;
                    }
                }
                cached = (Tick,route);
                freightPaths[(source,destination)] = cached;
            }
            return cached.path;
        }

        private void SpawnFreight()
        {
            var trips = Network.Trips;
            bool inbound = freightRandom.Next(2) == 0;
            var gate = trips.Gateways[freightRandom.Next(trips.Gateways.Length)];
            int site = trips.Freight[freightRandom.Next(trips.Freight.Length)];
            int source = inbound ? gate.Inbound : site;
            int destination = inbound ? site : gate.Outbound;
            if (freightRandom.Next(5) == 0)
            {
                if (inbound)
                    destination = trips.Gateways[freightRandom.Next(trips.Gateways.Length)].Outbound;
                else destination = trips.Freight[freightRandom.Next(trips.Freight.Length)];
            }
            if (source != destination) SpawnTrip(source,destination,true);
        }

        private bool RequestFreight()
        {
            if (!Network.IsBreakwater || !Fleet.Enabled || Fleet.HeavyShare <= 0 || Network.Trips.Freight.Length == 0)
                return false;
            return freightRandom.NextDouble() < Math.Min(.5f,Fleet.HeavyShare * freightSupply * .74f);
        }

        private void AssignFreight(int source, Driver car, Lane lane)
        {
            bool loaded = freightRandom.NextDouble() < Fleet.LoadedShare;
            var center = lane.At(car.Along,out var forward);
            car.Kind = VehicleKind.Semi;
            car.Rig = new FreightRig(source,loaded,.88f + (float)freightRandom.NextDouble()*.24f,center,forward);
            car.LaneOffset = 0;
            car.Desired = .87f + (float)freightRandom.NextDouble()*.12f;
            car.Headway = 1.9f + (float)freightRandom.NextDouble()*.45f;
            FreightDepartures++;
            if (loaded) LoadedDepartures++;
        }
    }
}
