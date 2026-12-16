using System;
using System.Collections.Generic;

namespace Commute.Simulation
{
    public sealed class CollectionPower : DirectorPower
    {
        public CollectionPower() : base("collection", "One more bin", "vehicle", 7, 420, .9f) { }
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ProposeCollection(c, out blocker);
    }

    public sealed partial class Traffic
    {
        // A service itinerary is distinct from the car's onward trip. Service ends
        // without deleting the driver, even when the last stop is in full view.
        private sealed class ServiceRoute
        {
            public Driver Vehicle;
            public int[] Streets;
            public int Index, Stop, Release, Extra;
            public float Station;
        }

        private readonly List<ServiceRoute> service = new();
        public int TrucksDispatched { get; private set; }
        public int StopsServiced { get; private set; }
        public int RoutesServiced { get; private set; }
        public int MissedCollections { get; private set; }

        private bool CollectionStreet(Lane lane) =>
            (lane.Class == RoadClass.Local || lane.Class == RoadClass.Collector) &&
            lane.Length >= 130 && lane.Width >= 3.25f && lane.ChicaneCenter < 0 &&
            !lane.LeftPocket && Network.OutsideLane[lane.Id] == lane.Id &&
            (Rail == null || railApproach[lane.Id] == null) &&
            Network.Constraints(lane.Id, lane.Length * .5f).District == City.District.Residential;

        private void DispatchService()
        {
            if (!Fleet.CollectionDay || Network.Trips == null || Target <= 0) return;
            var streets = new List<Lane>();
            foreach (var lane in Network.Lanes)
                if (CollectionStreet(lane)) streets.Add(lane);
            if (streets.Count == 0) return;

            // Start one district near the morning commute. Stagger later pickups
            // by distance to first stop rather than parking trucks at the origin.
            var first = streets.FindIndex(l => l.From == Network.Home);
            if (first >= 0)
            {
                var start = streets[first];
                int second = streets.FindIndex(l => l.From == start.To && l.To != start.From);
                if (second >= 0) first = second;
            }
            if (first < 0) first = fleetRandom.Next(streets.Count);
            var assigned = new HashSet<int>();
            int size = Math.Min(Math.Clamp(Fleet.FleetSize, 0, 32), Target - Active);
            for (int tries = 0; tries < streets.Count * 2 && service.Count < size; ++tries)
            {
                var road = streets[tries == 0 ? first : fleetRandom.Next(streets.Count)];
                if (assigned.Contains(road.Road) || !InitialFill && !SpawnClear(road, 12)) continue;
                if (occupancy[road.Id].Count > 0 || obstructions[road.Id].Count > 0) continue;
                if (SpawnExclusion is { } player && System.Numerics.Vector3.DistanceSquared(
                    player, road.At(12, out _)) < 45 * 45) continue;
                var route = new List<int> { road.Id };
                var current = road;
                while (route.Count < 4)
                {
                    int next = -1, choices = 0;
                    foreach (int id in Network.LegalMovements[current.Id])
                    {
                        var candidate = Network.Lanes[id];
                        if (!CollectionStreet(candidate) || candidate.To == road.From ||
                            candidate.To == current.From || assigned.Contains(candidate.Road) ||
                            route.Contains(id)) continue;
                        if (fleetRandom.Next(++choices) == 0) next = id;
                    }
                    if (next < 0) break;
                    route.Add(next);
                    current = Network.Lanes[next];
                }
                foreach (int id in route) assigned.Add(Network.Lanes[id].Road);
                var car = NewVehicle(road, 12, current.To, route.ToArray(), VehicleKind.Truck);
                car.RouteIndex = 1;
                car.Desired = .78f;
                car.LaneOffset = .38f;
                service.Add(new ServiceRoute { Vehicle = car, Streets = car.Route,
                    Station = Math.Min(road.Length - 64, 44 + 9 * service.Count + fleetRandom.Next(6)) });
                TrucksDispatched++;
            }
        }

        private void StepService()
        {
            for (int i = service.Count - 1; i >= 0; --i)
            {
                var run = service[i];
                var car = run.Vehicle;
                car.FleetLimit = float.PositiveInfinity;
                car.Maneuver = "";
                if (car.Decision == "Arrived" || car.Displaced)
                {
                    service.RemoveAt(i);
                    MissedCollections++;
                    continue;
                }
                if (car.InJunction) continue;
                var lane = Network.Lanes[car.Lane];
                if (car.Lane != run.Streets[run.Index])
                {
                    if (++run.Index >= run.Streets.Length || car.Lane != run.Streets[run.Index])
                    {
                        service.RemoveAt(i);
                        MissedCollections++;
                        continue;
                    }
                    run.Stop = run.Release = run.Extra = 0;
                    run.Station = 42;
                }
                if (run.Station > lane.Length - 42) continue;
                bool interrupted = false;
                int queued = 0;
                foreach (var other in occupancy[car.Lane])
                {
                    if (other == car || other.Along >= car.Along || other.Speed > 1) continue;
                    if (++queued >= 6 || other.Along < 14) interrupted = true;
                }
                foreach (var o in obstructions[car.Lane])
                    if (o.End >= run.Station - 6 && o.Start <= run.Station + 6) interrupted = true;
                if (run.Station < car.Along || RailExclusion(car.Lane, run.Station, 5)) interrupted = true;
                if (interrupted || run.Release > 0 && Tick >= run.Release + run.Extra)
                {
                    if (interrupted) MissedCollections++;
                    else StopsServiced++;
                    run.Release = run.Extra = 0;
                    run.Station += 42 + fleetRandom.Next(12);
                    if (++run.Stop >= 6) run.Station = lane.Length;
                    if (run.Station > lane.Length - 42 && run.Index == run.Streets.Length - 1)
                    {
                        RoutesServiced++;
                        service.RemoveAt(i);
                    }
                    continue;
                }
                car.FleetLimit = run.Station;
                car.Maneuver = "Curb approach";
                if (run.Station - car.Along > .1f || car.Speed > .15f) continue;
                if (run.Release == 0)
                    run.Release = Tick + Math.Clamp(Fleet.StopTicks, 10, 300) + fleetRandom.Next(18);
                car.Maneuver = "Collecting";
            }
        }

        internal Intervention ProposeCollection(DirectorContext c, out string blocker)
        {
            blocker = Fleet.CollectionDay ? "No collection in arrival window" : "Ordinary day";
            foreach (var stop in service)
            {
                var truck = stop.Vehicle;
                int lane = truck.Lane;
                float station = stop.Station;
                if (truck.Displaced || truck.InJunction || truck.FleetLimit != station || stop.Extra != 0 ||
                    !c.Corridor.TryArrival(lane, station, out var band)) continue;
                float wait = stop.Release > 0 ? (stop.Release - Tick) * Dt :
                    (station - truck.Along) / Math.Max(3, truck.Speed) + Fleet.StopTicks * Dt;
                if (band.Likely > wait + 6 || band.Late < wait - Fleet.StopTicks * Dt - 1) continue;
                blocker = null;
                int extra = 45 + (int)(c.Severity * 95);
                EffectState Extend(DirectorContext frame)
                {
                    if (truck.Displaced || truck.InJunction || truck.Lane != lane || stop.Station != station ||
                        truck.FleetLimit != station || !frame.Corridor.TryArrival(lane, station, out var arrival))
                        return EffectState.Finished;
                    if (stop.Release == 0 || arrival.Likely > (stop.Release + extra - Tick) * Dt)
                        return EffectState.Pending;
                    stop.Extra = extra;
                    return EffectState.Active;
                }
                return new Intervention($"NPC #{truck.Id}", $"Curb pickup on lane {lane}", extra + 320,
                    Extend, () => stop.Extra = 0)
                {
                    TargetLane = lane, TargetAlong = station, Timeout = 260,
                    Effective = () => truck.Maneuver == "Collecting" && stop.Release > 0 && Tick >= stop.Release
                };
            }
            return null;
        }
    }
}
