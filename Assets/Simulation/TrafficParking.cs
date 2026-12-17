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
        private readonly HashSet<int> reservedMouths = new();
        private readonly Dictionary<Driver, int> reservedMouthByCar = new();
        private int waitingForSlot;
        public int ParkedCount => parked.Count;
        public int PendingDepartures => waitingDepartures.Count;
        // Scheduled visits form a separate, finite cohort. Their physically
        // occupied bays supply the only extra drivers above the ambient target.
        // A departure raises the road limit and road count together. A return
        // or off-map retirement lowers both, leaving no replacement slot.
        public int ScheduledOnRoad { get; private set; }
        public int CountedScheduledActive
        {
            get
            {
                int count = 0;
                foreach (var car in Drivers)
                    if (car.ScheduledTrip && !car.Displaced && car.Decision != "Arrived") count++;
                return count;
            }
        }
        public int CountedAmbientActive => CountedRoadActive - CountedScheduledActive;
        private int AmbientLimit => ScheduledOnRoad + Math.Max(0, Target - reservedSlots.Count - waitingForSlot);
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
                ScheduledTrip = spaces.Count != 0, Decision = "Parked" };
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
            if (car.ScheduledTrip) ScheduledOnRoad--;
            else reservedSlots.Add(car);
            return true;
        }

        public bool RequestDeparture(Driver car, int approach = -1)
        {
            // Only one physical exit manoeuvre can own the road gap. A following
            // car must recheck the gap after its predecessor hands off to traffic.
            if (!parked.Contains(car) || waitingDepartures.Contains(car) ||
                approach >= Network.Lanes.Length || approach < -1) return false;
            if (approach >= 0)
            {
                if (!reservedMouths.Add(approach)) return false;
                reservedMouthByCar.Add(car, approach);
            }
            waitingDepartures.Add(car);
            if (!car.ScheduledTrip && !reservedSlots.Contains(car)) waitingForSlot++;
            return true;
        }

        public bool CancelDeparture(Driver car)
        {
            if (!waitingDepartures.Remove(car)) return false;
            if (reservedMouthByCar.TryGetValue(car, out int approach))
            {
                reservedMouthByCar.Remove(car);
                reservedMouths.Remove(approach);
            }
            if (!car.ScheduledTrip && !reservedSlots.Contains(car)) waitingForSlot--;
            return true;
        }

        // Admit only a gap that can still fit the final handoff. A fixed car-size
        // gap allowed an exiting car to trap a stationary tractor behind it:
        // the nose then waited for the car while the car waited for the nose.
        internal static bool DepartureSpace(Driver car, Driver other, float delta)
        {
            float space = PairLength(car, other) + 2;
            if (delta >= 0) return delta >= Math.Max(7, space);
            // Include two seconds of approach and braking plus launch room
            // while the car crosses from the driveway to the edge of the lane.
            return -delta >= space + 3 + other.Speed * 2 + other.Speed * other.Speed / 7;
        }

        // A rejected handoff leaves both the bay and its pending request intact.
        // The caller still owns the driveway sweep and pedestrian conflict checks.
        public bool TryDepartParking(Driver car, int laneId, float along, int destination, float speed = 0, Lane finalApproach = null)
        {
            int ambient = Active - ScheduledOnRoad;
            // A demand drain disables new trips at the schedule, but a visit
            // already backing into the roadway must finish its handoff.
            if (!waitingDepartures.Contains(car) || car.Displaced ||
                reservedMouthByCar.TryGetValue(car, out int approach) && approach != laneId ||
                !car.ScheduledTrip && (ambient >= Target || !reservedSlots.Contains(car) && ambient + reservedSlots.Count >= Target) ||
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

            if (finalApproach != null && (finalApproach.To != destination ||
                Network.PlayerOnly(finalApproach) || Network.Lanes[finalApproach.Id] != finalApproach)) return false;
            int goal = finalApproach?.From ?? destination;
            var path = TrafficRoute(lane.To, goal,
                next => next.From == lane.To && !Network.AllowsMovement(laneId, next.Id) ||
                    finalApproach != null && next.To == goal && !Network.AllowsMovement(next.Id, finalApproach.Id)
                    ? float.PositiveInfinity : Cost(next));
            if (path.Length == 0 && lane.To != goal) return false;
            if (finalApproach != null)
            {
                if (path.Length == 0 && !Network.AllowsMovement(laneId, finalApproach.Id)) return false;
                Array.Resize(ref path, path.Length + 1);
                path[^1] = finalApproach.Id;
            }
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
            if (car.ScheduledTrip) ScheduledOnRoad++;
            car.StopReason = "";
            Drivers.Add(car);
            occupancy[laneId].Insert(Ahead(laneId, along), car);
            return true;
        }
    }
}
