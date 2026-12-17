using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class FilteringPower : DirectorPower
    {
        public FilteringPower() : base("filter", "Right down the middle", "vehicle", 4, 280, .64f) { }
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ProposeFilter(c, out blocker);
    }

    public sealed partial class Traffic
    {
        private const int PullTicks = 31;
        private readonly Dictionary<int, Driver> splitLanes = new();
        public int Bikes { get; private set; }
        public int Filtering => splitLanes.Count / 2;
        public int FilterStarts { get; private set; }
        public int FilterPasses { get; private set; }

        private void AssignVehicle(Driver car)
        {
            var lane = Network.Lanes[car.Lane];
            if (Fleet.Police && lane.Freeway && !lane.Auxiliary && !lane.Distributor &&
                (Fleet.PoliceRoad < 0 || Fleet.PoliceRoad == lane.Road) && fleetRandom.NextDouble() < .018)
            {
                car.Kind = VehicleKind.Police;
                car.LaneOffset = 0;
                return;
            }
            if (!Fleet.Motorcycles || fleetRandom.NextDouble() >= Fleet.MotorcycleShare) return;
            car.Kind = VehicleKind.Bike;
            car.LaneOffset = 0;
            car.Headway *= .86f;
            car.Desired = Math.Min(1.2f, car.Desired + .1f);
        }

        private bool SplitStreet(Lane lane) =>
            lane.Width >= 3.35f && !lane.LeftPocket && !lane.Auxiliary && !lane.Distributor &&
            lane.ChicaneCenter < 0 && lane.Class != RoadClass.Ramp && lane.Class != RoadClass.Circulating &&
            (Rail == null || railApproach[lane.Id] == null) && !splitLanes.ContainsKey(lane.Id);

        // Swept corridor on the original deck. Leave enough straight road to
        // merge back before any turn reservation or mandatory exit movement.
        private int CanFilter(Driver bike, bool encourage)
        {
            if (bike.Kind != VehicleKind.Bike || bike.Splitting || bike.Displaced || bike.InJunction ||
                bike.PreviousLane >= 0 || bike.Along < 15 || bike.Speed > 10 || bike.SurfaceCommitted ||
                bike.ChangeTick > 0 && Tick - bike.ChangeTick < 100) return -1;
            var lane = Network.Lanes[bike.Lane];
            float end = lane.Length - 24;
            if (end - bike.Along < 35 || BreakLane(lane.Id) || !SplitStreet(lane)) return -1;
            int index = Ahead(bike.Lane, bike.Along);
            if (index >= occupancy[bike.Lane].Count) return -1;
            var leader = occupancy[bike.Lane][index];
            float distance = leader.ObservedAlong - bike.Along;
            if (distance < PairLength(bike, leader) + .5f || distance > (encourage ? 48 : 32) ||
                leader.ObservedSpeed > (encourage ? 8 : 5) || leader.ObservedAlong > end - 9 ||
                distance < 3 + Math.Max(0, bike.Speed - leader.ObservedSpeed) * .7f) return -1;
            foreach (int id in Network.LaneChanges[bike.Lane])
            {
                var other = Network.Lanes[id];
                if (!SplitStreet(other) || !RoomBetween(lane, other, bike.Along, end)) continue;
                return id;
            }
            return -1;
        }

        private bool RoomBetween(Lane lane, Lane other, float start, float end)
        {
            float to = Math.Min(end, start + 100);
            for (float at = start; at <= to + 4; at += 4)
            {
                var a = lane.At(Math.Min(at, to), out var heading);
                float station = other.Project(a, out var b);
                other.At(station, out var tangent);
                float width = Vector3.DistanceSquared(a, b);
                if (width < 3.4f * 3.4f || width > 4.2f * 4.2f || Math.Abs(a.Y - b.Y) > .55f ||
                    Vector3.Dot(heading, tangent) < .995f) return false;
            }
            return Open(lane, start, to) && Open(other, start * other.Length / lane.Length, to * other.Length / lane.Length);

            bool Open(Lane road, float from, float until)
            {
                foreach (var car in occupancy[road.Id])
                {
                    float at = Station(car, road.Id);
                    if (at > until + 20) break;
                    if (at >= from - Math.Max(18, 2 * car.ObservedSpeed) &&
                        (car.PreviousLane >= 0 || car.PairSpeed > 0 || car.Width * .5f + Math.Abs(car.LaneOffset + car.Evasion + car.PairTrim) > 1.18f))
                        return false;
                }
                return true;
            }
        }

        private void EndSplit(Driver car)
        {
            splitLanes.Remove(car.Lane);
            splitLanes.Remove(car.SplitLane);
            car.SplitLead = car.MergeYield = null;
            car.SplitLane = -1;
            car.SplitTick = car.SplitReturn = 0;
            car.FleetLimit = float.PositiveInfinity;
            car.Maneuver = "";
            car.ChangeTick = Tick;
        }

        private bool ClearOfPlayer(Driver bike)
        {
            var lane = Network.Lanes[bike.Lane];
            var adjacent = Network.Lanes[bike.SplitLane];
            foreach (var body in PhysicalFootprints)
            {
                if (!body.IsPlayer) continue;
                float at = lane.Project(body.Position, out var center);
                lane.At(at, out var heading);
                if (Vector3.Dot(body.Heading, heading) < .997f) return false;
                adjacent.Project(center, out var other);
                var side = Vector3.Normalize(other - center);
                float width = .98f + Math.Abs(Vector3.Dot(body.Heading, side)) * 2.15f;
                return Math.Abs(Vector3.Dot(body.Position - (center + other) * .5f, side)) > width + .56f;
            }
            return false;
        }

        private bool CanReturn(Driver bike)
        {
            foreach (var body in obstructions[bike.Lane])
                if (body.Start < bike.Along + 5 + bike.Speed && body.End > bike.Along - 5 - body.Speed) return false;
            foreach (var car in occupancy[bike.Lane])
            {
                if (car == bike) continue;
                float delta = car.ObservedAlong - bike.Along;
                if (delta > 50) break;
                float closing = delta > 0 ? bike.Speed - car.ObservedSpeed : car.ObservedSpeed - bike.Speed;
                if (Math.Abs(delta) < PairLength(car, bike) + 1 + Math.Max(0, closing) * 1.6f) return false;
            }
            return true;
        }

        // Ask one follower with braking room to leave a merging slot. A rider
        // waiting between two saturated queues might otherwise miss every
        // discharge wave. Cars already abreast continue past normally.
        private void RequestReentry(Driver bike)
        {
            var waiting = bike.MergeYield;
            if (waiting != null && waiting.Lane == bike.Lane && !waiting.Displaced &&
                !waiting.InJunction && waiting.Along < bike.Along && waiting.Decision != "Arrived") return;
            bike.MergeYield = null;
            var cars = occupancy[bike.Lane];
            for (int i = Ahead(bike.Lane, bike.Along) - 1; i >= 0; i--)
            {
                var other = cars[i];
                if (other == bike || other.Lane != bike.Lane || other.PreviousLane >= 0) continue;
                float room = bike.Along - other.ObservedAlong - PairLength(other, bike);
                if (room < 1.5f + other.ObservedSpeed * (.75f + other.ObservedSpeed / 6)) continue;
                bike.MergeYield = other;
                return;
            }
        }

        private void StepRiders()
        {
            Bikes = 0;
            foreach (var bike in Drivers)
            {
                if (bike.Kind != VehicleKind.Bike) continue;
                Bikes++;
                if (!bike.Splitting)
                {
                    bool queued = (Tick + bike.Id) % 12 == 0;
                    if (!Fleet.Motorcycles || !queued && !bike.Encouraged) continue;
                    int id = CanFilter(bike, bike.Encouraged);
                    if (id < 0) continue;
                    bike.SplitLane = id;
                    bike.SplitEnd = float.PositiveInfinity;
                    bike.SplitTick = Tick;
                    bike.SplitLead = occupancy[bike.Lane][Ahead(bike.Lane, bike.Along)];
                    splitLanes.Add(id, bike);
                    splitLanes.Add(bike.Lane, bike);
                    FilterStarts++;
                }
                if (bike.SplitReturn != 0)
                {
                    if (Tick - bike.SplitReturn >= PullTicks) EndSplit(bike);
                    continue;
                }
                var lane = Network.Lanes[bike.Lane];
                var other = Network.Lanes[bike.SplitLane];
                bike.Maneuver = "Pulling out";
                bike.FleetLimit = lane.Length - 24;
                if (Tick - bike.SplitTick < PullTicks) continue;
                bike.Maneuver = "Filtering";
                bool passed = bike.SplitLead == null || bike.SplitLead.Lane != bike.Lane ||
                    bike.SplitLead.InJunction || bike.Along > bike.SplitLead.ObservedAlong + 5;
                if (passed && bike.SplitLead != null)
                {
                    if (bike.SplitLead.Lane == bike.Lane && !bike.SplitLead.InJunction) FilterPasses++;
                    bike.SplitLead = null;
                }
                if ((Tick - bike.SplitTick) % 20 == 0 &&
                    !RoomBetween(lane, other, bike.Along, bike.FleetLimit))
                    bike.SplitEnd = Math.Min(bike.SplitEnd, bike.Along + 18);
                bike.FleetLimit = Math.Min(bike.FleetLimit, bike.SplitEnd);
                foreach (var obstacle in obstructions[other.Id])
                {
                    float scale = lane.Length / other.Length;
                    if (obstacle.End * scale < bike.Along - 2 || obstacle.IsPlayer && ClearOfPlayer(bike)) continue;
                    bike.FleetLimit = Math.Min(bike.FleetLimit, Math.Max(bike.Along, obstacle.Start * scale - 2));
                }
                bool returnSoon = bike.FleetLimit - bike.Along < 22 || Tick - bike.SplitTick > 320;
                if (passed || returnSoon)
                {
                    if (CanReturn(bike))
                    {
                        bike.SplitReturn = Tick;
                        bike.Maneuver = "Merging back";
                        bike.FleetLimit = float.PositiveInfinity;
                    }
                    else if (returnSoon)
                    {
                        bike.Maneuver = "Waiting for re-entry";
                        if (bike.StoppedTicks > 10) RequestReentry(bike);
                    }
                }
            }
        }

        private float RiderSpeed(Driver bike)
        {
            float caution = Math.Clamp(Fleet.RiderCaution * (.8f + .4f * bike.Courtesy), .65f, 2);
            float relative = Fleet.FilteringSpeed / caution + (bike.Encouraged ? 1.5f : 0);
            float adjacent = 7;
            foreach (var car in occupancy[bike.Lane])
                if (car != bike && Math.Abs(car.ObservedAlong - bike.Along) < 25)
                    adjacent = Math.Min(adjacent, car.ObservedSpeed);
            float station = bike.Along * Network.Lanes[bike.SplitLane].Length / Network.Lanes[bike.Lane].Length;
            foreach (var car in occupancy[bike.SplitLane])
                if (Math.Abs(car.ObservedAlong - station) < 25) adjacent = Math.Min(adjacent, car.ObservedSpeed);
            return Math.Clamp(adjacent + relative, 2, 11);
        }

        private bool IsFiltering(Driver bike) => bike.Splitting && bike.SplitReturn == 0 &&
            Tick - bike.SplitTick >= PullTicks;

        private void SplitPose(Driver bike, ref Vector3 position, ref Vector3 heading)
        {
            var adjacent = Network.Lanes[bike.SplitLane];
            adjacent.Project(position, out var point);
            int elapsed = bike.SplitReturn > 0 ? Tick - bike.SplitReturn : Tick - bike.SplitTick;
            float t = Math.Clamp(elapsed / (float)PullTicks, 0, 1);
            float ease = t * t * (3 - 2 * t);
            var offset = (point - position) * .5f;
            float sign = bike.SplitReturn > 0 ? -1 : 1;
            position += offset * (sign < 0 ? 1 - ease : ease);
            heading = Vector3.Normalize(heading * Math.Max(6, bike.Speed) +
                offset * (sign * 6 * t * (1 - t) / (PullTicks * Dt)));
        }

        private bool SplitReserved(int lane, float at, float distance)
        {
            if (BreakLane(lane)) return true;
            if (!splitLanes.TryGetValue(lane, out var bike)) return false;
            float along = bike.Along * Network.Lanes[lane].Length / Network.Lanes[bike.Lane].Length;
            return at + distance >= along - 14 && at <= along + 100;
        }

        internal Intervention ProposeFilter(DirectorContext c, out string blocker)
        {
            blocker = "No rider with a clear lane seam";
            if (!Fleet.Motorcycles || (uint)c.Lane >= (uint)Network.Lanes.Length) return null;
            var here = Network.Lanes[c.Lane];
            Driver staged = null;
            foreach (int id in Network.Outgoing[here.From])
            {
                var lane = Network.Lanes[id];
                if (lane.Road != here.Road || lane.To != here.To) continue;
                foreach (var bike in occupancy[id])
                {
                    if (bike.Along < c.Along - 70 || bike.Along > c.Along + 75 || CanFilter(bike, true) < 0) continue;
                    blocker = null;
                    return EncourageBike(bike);
                }
                if (staged != null || !Fleet.Enabled || !SplitStreet(lane)) continue;
                // Send a rider up behind a real queue, never into the seam.
                foreach (var leader in occupancy[id])
                {
                    if (leader.Speed > 8 || leader.Lane != id) continue;
                    float at = leader.Along - 24;
                    if (at < c.Along - 70 || at > c.Along + 75) continue;
                    var rider = Candidate(lane, at, 4, VehicleKind.Bike);
                    if (rider == null || CanFilter(rider, true) < 0) continue;
                    staged = rider;
                    break;
                }
            }
            if (staged == null) return null;
            var action = Deploy(staged, EncourageBike(staged));
            blocker = action == null ? "No hidden population slot" : null;
            return action;
        }

        private Intervention EncourageBike(Driver bike)
        {
            int id = bike.Lane;
            EffectState Encourage(DirectorContext frame)
            {
                if (bike.Displaced || bike.Lane != id || bike.InJunction || bike.Encouraged && !bike.Splitting) return EffectState.Finished;
                bike.Encouraged = true;
                return bike.Splitting ? EffectState.Active : EffectState.Pending;
            }
            return new Intervention($"NPC #{bike.Id}", $"Filter beside lane {id}", 160, Encourage,
                () => bike.Encouraged = false)
                { TargetLane = id, TargetAlong = bike.Along, Effective = () => IsFiltering(bike), Timeout = 30 };
        }
    }
}
