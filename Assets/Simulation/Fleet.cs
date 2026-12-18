using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public enum VehicleKind { Car, Truck, Bike, Police, Semi }
    public enum DrivingStyle { Ordinary, Competitive, Cautious, Aggressive, Indecisive, Distracted, Rider, Pursuit }

    public sealed class NamedDriver
    {
        public string Id, Name, Model, Plate;
        public uint Color;
        public DrivingStyle Style;
        public VehicleKind Kind;
        public float Pace, Headway, Courtesy, NaturalChance = .002f, Chance = .1f;
        public int Cost = 9, Cooldown = 900;
        public bool Deployable = true;

        public NamedDriver(string id, string name, string model, uint color, string plate,
            DrivingStyle style, float pace, float headway, float courtesy)
        {
            Id = id; Name = name; Model = model; Plate = plate; Color = color;
            Style = style; Pace = pace; Headway = headway; Courtesy = courtesy;
        }
    }

    public static class Roster
    {
        public static readonly NamedDriver Zach = new("zach", "Road Rage Zach", "Muscle sedan", 0x151516, "U MAD",
            DrivingStyle.Pursuit, 1.16f, .84f, 0) { NaturalChance = 0, Deployable = false };
        public static readonly NamedDriver Kevin = new("kevin", "Kevin", "Convertible", 0xff2323,
            "KEVIN", DrivingStyle.Competitive, 1.06f, .84f, .05f);
        public static readonly NamedDriver[] Ordinary =
        {
            Kevin,
            new("barbara", "Barbara", "Sedan", 0xeac68b, "B SAFE", DrivingStyle.Cautious, .75f, 2.2f, 1),
            new("chad", "Chad", "Lifted pickup", 0x171820, "BIGDAWG", DrivingStyle.Aggressive, 1.17f, .81f, .04f),
            new("linda", "Linda", "Luxury SUV", 0xffffff, "LIVLAF", DrivingStyle.Indecisive, .95f, 1.44f, .28f),
            new("gary", "Gary", "Minivan", 0x4983bf, "GARY", DrivingStyle.Distracted, .88f, 2.05f, .7f),
            new("derek", "Derek", "Sport bike", 0x5dff26, "SENDIT", DrivingStyle.Rider, 1.2f, .9f, .08f)
                { Kind = VehicleKind.Bike }
        };
    }

    public sealed class FleetSettings
    {
        public bool Enabled, Motorcycles = true, Characters = true, KevinParked, CollectionDay;
        public int FleetSize = 5, StopTicks = 115;
        public float MotorcycleShare = .035f, FilteringSpeed = 6, RiderCaution = 1;
        public float HeavyShare = .07f, LoadedShare = .65f;
        public bool Police = true;
        public int PoliceRoad = -1, PoliceHoldTicks = 140, PoliceCooldown = 2400;
        public float PoliceChance = .18f, PoliceIntensity = .7f;
    }

    public sealed partial class Traffic
    {
        public readonly FleetSettings Fleet = new();
        public string FleetSummary => $"Bikes {Bikes} ({Filtering} filtering, {FilterPasses} passes) | trucks {TrucksDispatched} | stops {StopsServiced} | routes {RoutesServiced} | missed {MissedCollections} | {PoliceSummary} | {CharacterEncounters} encounters {LastEncounter}";
        private Random fleetRandom;
        private readonly Dictionary<string, Driver> named = new();
        public Driver Character(string id) => named.TryGetValue(id, out var car) ? car : null;

        public void ConfigureFleet(int seed)
        {
            if (Fleet.Enabled) return;
            Fleet.Enabled = true;
            fleetRandom = new Random(seed ^ 0x31c748);
            freightRandom = new Random(seed ^ 0x5ade2);
            Fleet.CollectionDay = (uint)seed % 3 == 2;
        }

        public bool TryParkKevin()
        {
            if (!Fleet.Enabled || !Fleet.Characters || Fleet.KevinParked || named.ContainsKey("kevin")) return false;
            Fleet.KevinParked = true;
            return true;
        }

        private static float PairLength(Driver a, Driver b) => (a.Length + b.Length) * .5f;

        private bool Available(NamedDriver profile) =>
            !named.ContainsKey(profile.Id) && (profile.Id != "kevin" || !Fleet.KevinParked) &&
            (profile.Kind != VehicleKind.Bike || Fleet.Motorcycles);

        private void Identify(Driver car, NamedDriver profile)
        {
            named.Add(profile.Id, car);
            car.Character = profile;
            car.Kind = profile.Kind;
            car.Desired = profile.Pace;
            car.Headway = profile.Headway;
            car.Courtesy = profile.Courtesy;
            car.LaneOffset = 0;
        }

        // The presentation layer can certify a position outside the padded camera view.
        // Missing camera data leaves the conservative fog envelope in force.
        public Func<Vector3, bool> OutsideCamera;
        public Func<Vector3, Vector3, bool> CarOccluded;
        private bool Hidden(Vector3 point)
        {
            if (VisibilityCenter is not Vector3 center) return false;
            float distance = Vector3.DistanceSquared(point, center);
            return distance > RetirementRange * RetirementRange ||
                distance > 55 * 55 && OutsideCamera?.Invoke(point) == true;
        }

        private bool SpawnClear(Lane lane, float along, bool debugPursuit = false, bool allowOcclusion = false)
        {
            if (along < 7 || along > lane.Length - 40 || lane.Auxiliary || lane.LeftPocket ||
                RailExclusion(lane.Id, along, 12) || SplitReserved(lane.Id, along, 15) || lane.ChicaneCenter >= 0) return false;
            var point = lane.At(along, out var forward);
            if (SpawnExclusion is Vector3 player && Vector3.DistanceSquared(player, point) < 45 * 45)
                return false;
            if (!debugPursuit && VisibilityCenter is Vector3 eye && !Hidden(point) &&
                !(allowOcclusion && Vector3.DistanceSquared(eye, point) > 65 * 65 &&
                    CarOccluded?.Invoke(point, forward) == true)) return false;
            foreach (var other in occupancy[lane.Id])
            {
                float delta = along - Station(other, lane.Id);
                if (delta > -15 && delta < Math.Max(20, 5 + other.Speed * other.Speed / 7)) return false;
            }
            foreach (var item in obstructions[lane.Id])
                if (item.End > along - 15 && item.Start < along + 20) return false;
            return true;
        }

        public Driver TryDeploy(NamedDriver profile, int lane, float along, int destination, bool debugPursuit = false)
        {
            if (!Fleet.Enabled || profile == null || !Available(profile) || Active - ScheduledOnRoad > Target ||
                (uint)lane >= (uint)Network.Lanes.Length || (uint)destination >= (uint)Network.Nodes.Length)
                return null;
            var road = Network.Lanes[lane];
            if (!SpawnClear(road, along, profile == Roster.Zach && debugPursuit)) return null;
            var path = TrafficRoute(road.To, destination, Cost, road.From);
            if (path.Length == 0 || Array.IndexOf(Network.LegalMovements[lane], path[0]) < 0) return null;
            if (!ReserveSlot()) return null;
            var car = NewVehicle(road, along, destination, path, profile.Kind);
            Identify(car, profile);
            return car;
        }

        // Retire only a regular trip outside the activation and visibility envelope.
        private bool ReserveSlot(bool commit = true, int count = 1, Driver keep = null)
        {
            int ambient = Active - ScheduledOnRoad;
            if (ambient + count <= Target) return true;
            if (count > Target || ambient > Target || VisibilityCenter is not Vector3 eye) return false;
            // Prove enough hidden replacements exist before retiring either trip.
            if (commit && count > 1 && !ReserveSlot(false, count, keep)) return false;
            int needed = ambient + count - Target;
            for (int i = Drivers.Count - 1; i >= 0; --i)
            {
                var other = Drivers[i];
                if (other.ScheduledTrip || other == keep || other.PairSpeed > 0 || other.Kind != VehicleKind.Car ||
                    other.Character != null || other.InJunction ||
                    other.SurfaceCommitted || other.Displaced || other.PreviousLane >= 0 || IncidentHold(other) ||
                    other.Pace != 1 || other.ExtraHeadway != 0 || other.IncentiveLane >= 0) continue;
                var lane = Network.Lanes[other.Lane];
                if (other.Along < 15 || lane.Length - other.Along < 75 || RailExclusion(other.Lane, other.Along, 30) ||
                    Vector3.DistanceSquared(eye, lane.At(other.Along, out _)) <= RetirementRange * RetirementRange)
                    continue;
                if (commit)
                {
                    other.Decision = "Arrived";
                    occupancy[other.Lane].Remove(other);
                    Drivers.RemoveAt(i);
                }
                if (--needed == 0) return true;
            }
            return false;
        }

        private Driver NewVehicle(Lane lane, float along, int destination, int[] path, VehicleKind kind)
        {
            var car = new Driver { Id = ++nextId, Lane = lane.Id, Destination = destination, ObservedAlong = along,
                Route = path, Along = along, Desired = 1, Headway = 1.4f, Courtesy = .5f, Kind = kind };
            Drivers.Add(car);
            var cars = occupancy[lane.Id];
            cars.Insert(Ahead(lane.Id, along), car);
            return car;
        }
    }

    public static class FleetPowers
    {
        public static void Register(GodDirector director)
        {
            director.Register(new CollectionPower());
            director.Register(new FilteringPower());
            director.Register(new TrafficBreakPower());
            foreach (var driver in Roster.Ordinary)
                if (driver.Deployable) director.Register(new CharacterPower(driver));
        }
    }
}
