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
                // Guide the front axle along the connector. A tangent at the
                // midpoint alone sends the cab across an adjoining lane.
                var lane = Network.Lanes[driver.Lane];
                if (driver.InJunction)
                {
                    var link = Network.Movement(driver.Lane,driver.Next);
                    float station = driver.ConnectorT + 7;
                    var target = station <= link.Length ? link.At(station,out _)
                        : Network.Lanes[driver.Next].At(station - link.Length,out _);
                    forward = Vector3.Normalize(target - center);
                }
                else if (driver.PreviousLane >= 0)
                {
                    lane.At(driver.Along, out var parallel);
                    forward = Vector3.Normalize(Vector3.Lerp(parallel,forward,.42f));
                }
                else if (driver.Next >= 0 && lane.Length - driver.Along < 7)
                {
                    var link = Network.Movement(driver.Lane,driver.Next);
                    forward = Vector3.Normalize(link.At(driver.Along + 7 - lane.Length,out _) - center);
                }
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

        // The cab may have finished a lane change while the trailer is
        // still in the old lane, especially if the new queue slows down.
        private bool TrailerStillAcross(Driver car)
        {
            if (car.Rig == null || !Network.IsBreakwater) return false;
            var lane = Network.Lanes[car.Lane];
            if (lane.Length - car.Along < TailClearance) return false;
            var tail = car.Rig.TrailerCenter - car.Rig.TrailerForward * (FreightRig.TrailerLength * .5f);
            lane.Project(tail, out var nearest);
            return Vector3.DistanceSquared(tail, nearest) > .65f * .65f;
        }

        private bool FreightTurnAllowed(Lane lane, Lane exit)
        {
            if (float.IsInfinity(FreightCost(exit))) return false;
            lane.At(lane.Length, out var a);
            exit.At(0, out var b);
            // A near reversal cuts the trailer across the opposing hold line.
            return Vector3.Dot(a, b) > -.8f;
        }

        private bool RigTurning(Driver car)
        {
            if (car.Rig == null || car.Next < 0) return false;
            var lane = Network.Lanes[car.Lane];
            lane.At(lane.Length,out var heading);
            Network.Lanes[car.Next].At(0,out var departure);
            return Vector3.Dot(heading,departure) < .985f || Network.Lanes[car.Next].Class == RoadClass.Collector;
        }

        private const float TailClearance = 13;
        private bool FreightTailInBox(int node)
        {
            foreach (int id in Network.Outgoing[node])
            {
                var cars = occupancy[id];
                if (cars.Count == 0) continue;
                var first = cars[0];
                if (first.Rig != null && Station(first,id) < TailClearance) return true;
            }
            return false;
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
