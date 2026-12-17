using System;
using System.Collections.Generic;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        // The facility owns the physical vehicle until it reaches the departure
        // handoff. Requests reference the same Driver and are never extra cars.
        private readonly HashSet<Driver> parked = new();
        private readonly HashSet<Driver> waitingDepartures = new();
        private readonly HashSet<Driver> reservedSlots = new();
        private int waitingForSlot;
        public int ParkedCount => parked.Count;
        public int PendingDepartures => waitingDepartures.Count;
        private int AmbientLimit => Math.Max(0, Target - reservedSlots.Count - waitingForSlot);
        public int CountedRoadActive
        {
            get
            {
                int count = 0;
                foreach (var car in Drivers)
                    if (!car.Displaced && car.Decision != "Arrived") count++;
                return count;
            }
        }

        // Call once for a real, occupied bay during initialization. The facility
        // retains this exact reference through subsequent physical manoeuvres.
        public Driver CreateParkedDriver()
        {
            var car = new Driver { Id = ++nextId, Lane = -1, Destination = -1, Route = Array.Empty<int>(),
                Desired = .85f + .28f * (float)random.NextDouble(),
                Headway = 1.03f + .75f * (float)random.NextDouble(), Courtesy = (float)random.NextDouble(),
                Decision = "Parked" };
            parked.Add(car);
            return car;
        }

        // Between ticks, only when the facility controller takes physical ownership.
        // A parking arrival cannot create an automatic replacement opportunity.
        public bool RetireToParking(Driver car)
        {
            if (car == null || car.Displaced || car.InJunction || car.PreviousLane >= 0 || car.Splitting ||
                car.SurfaceCommitted || car.Kind == VehicleKind.Police || car.Decision == "Arrived" ||
                IncidentHold(car) || !Drivers.Remove(car)) return false;
            occupancy[car.Lane].Remove(car);
            car.Decision = "Parked";
            car.Speed = car.ObservedSpeed = 0;
            car.Next = -1;
            car.Route = Array.Empty<int>();
            car.RouteIndex = 0;
            parked.Add(car);
            reservedSlots.Add(car);
            return true;
        }

        public bool RequestDeparture(Driver car)
        {
            if (!parked.Contains(car) || !waitingDepartures.Add(car)) return false;
            if (!reservedSlots.Contains(car)) waitingForSlot++;
            return true;
        }

        public bool CancelDeparture(Driver car)
        {
            if (!waitingDepartures.Remove(car)) return false;
            if (!reservedSlots.Contains(car)) waitingForSlot--;
            return true;
        }

        // A rejected handoff leaves both the bay and its pending request intact.
        // The caller still owns the driveway sweep and pedestrian conflict checks.
        public bool TryDepartParking(Driver car, int laneId, float along, int destination, float speed = 0)
        {
            if (!waitingDepartures.Contains(car) || car.Displaced || Active >= Target ||
                !reservedSlots.Contains(car) && Active + reservedSlots.Count >= Target ||
                (uint)laneId >= Network.Lanes.Length || (uint)destination >= Network.Nodes.Length ||
                !(along >= 0) || !(speed >= 0)) return false;
            var lane = Network.Lanes[laneId];
            if (lane.Freeway || lane.Distributor || lane.LeftPocket || Network.PlayerOnly(lane) ||
                speed > lane.Speed || along < 6 || along > lane.Length - 12 ||
                RailExclusion(laneId, along, speed * speed / 7) || SplitReserved(laneId, along, 15))
                return false;
            foreach (var obstacle in obstructions[laneId])
                if (obstacle.End > along - 7 && obstacle.Start < along + 7 + speed * speed / 7)
                    return false;
            foreach (var other in occupancy[laneId])
            {
                float delta = Station(other, laneId) - along;
                float closing = Math.Max(0, delta < 0 ? other.Speed - speed : speed - other.Speed);
                if (Math.Abs(delta) < PairLength(car, other) + 2 + closing + closing * closing / 7)
                    return false;
            }

            var path = TrafficRoute(lane.To, destination,
                next => next.From == lane.To && !Network.AllowsMovement(laneId, next.Id)
                    ? float.PositiveInfinity : Cost(next));
            if (path.Length == 0 && lane.To != destination) return false;
            CancelDeparture(car);
            reservedSlots.Remove(car);
            parked.Remove(car);
            car.Lane = laneId;
            car.Along = car.ObservedAlong = along;
            car.Speed = car.ObservedSpeed = speed;
            car.Route = path;
            car.RouteIndex = 0;
            car.Destination = destination;
            car.TripGeneration++;
            car.LastZipperExitTick = car.AmberLane = car.BlockingId = car.Next = -1;
            car.StoppedTicks = car.WaitTicks = car.SurfaceStopTicks = 0;
            car.ConnectorT = car.Evasion = car.EvasionTarget = car.EvasionSlope = 0;
            car.Decision = "Leaving parking";
            car.StopReason = "";
            Drivers.Add(car);
            occupancy[laneId].Insert(Ahead(laneId, along), car);
            return true;
        }
    }
}
