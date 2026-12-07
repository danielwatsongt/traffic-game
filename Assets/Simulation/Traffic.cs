
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public readonly struct Obstacle
    {
        public readonly int Lane;
        public readonly float Start, End, Speed;
        public Obstacle(int lane, float start, float end, float speed)
        {
            Lane = lane; Start = start; End = end; Speed = speed;
        }
    }

    public sealed class Driver
    {
        public int Id, Lane, Destination, PreviousLane = -1, Next = -1, WaitTicks, ChangeTick;
        public float Along, Speed, Desired, Headway, Courtesy, ConnectorT, LastAcceleration;
        internal float ObservedAlong, ObservedSpeed;
        public bool InJunction, Displaced;
        public int[] Route;
        public int RouteIndex;
        public string Decision = "Spawn";
    }

    public sealed class Traffic
    {
        public const float Dt = .05f;
        public const float CarLength = 4.4f;
        private readonly Random random;
        private readonly List<Driver>[] occupancy;
        private readonly List<Obstacle>[] obstructions;
        private readonly int[] reserved, signalShift, pendingSignalShift;
        private readonly Driver[] priority;
        private readonly float[] speeds;
        private readonly Dictionary<(int, int), int[]> routes = new();
        private int nextId;
        public int Tick { get; private set; }
        public int Target { get; set; }
        public int Active => Drivers.Count;
        public readonly RoadNetwork Network;
        public readonly List<Driver> Drivers = new();
        public readonly HashSet<int> BlockedJunctions = new();
        public int BoostNode = -1;
        public Vector3? SpawnExclusion;
        public int SlowDriver = -1, FastDriver = -1;

        public Traffic(RoadNetwork network, int seed, int target)
        {
            Network = network; Target = target;
            random = new Random(seed);
            occupancy = network.Lanes.Select(_ => new List<Driver>()).ToArray();
            obstructions = network.Lanes.Select(_ => new List<Obstacle>()).ToArray();
            reserved = new int[network.Nodes.Length];
            signalShift = new int[network.Nodes.Length];
            pendingSignalShift = new int[network.Nodes.Length];
            priority = new Driver[network.Nodes.Length];
            speeds = network.Lanes.Select(l => l.Speed).ToArray();
        }

        public float Cost(Lane lane) => lane.Length / Math.Max(lane.Speed * .15f, speeds[lane.Id])
            + (Network.Controls[lane.To] == Control.Signal ? 9 : 0);
        public int Count(int lane) => occupancy[lane].Count;
        public void RequestSignalDelay(int node)
        {
            if (Network.Controls[node] != Control.Signal) return;
            // Timing changes are latched at the next cycle boundary.
            pendingSignalShift[node] = 80;
        }

        public void Step(IReadOnlyList<Obstacle> obstacles)
        {
            Tick++;
            for (int node = 0; node < signalShift.Length; node++)
            {
                if ((Tick + node * 137) % 960 != 0) continue;
                signalShift[node] = pendingSignalShift[node];
                pendingSignalShift[node] = 0;
            }
            Array.Clear(priority, 0, priority.Length);
            foreach (var lane in occupancy) lane.Clear();
            foreach (var lane in obstructions) lane.Clear();
            foreach (var obstacle in obstacles) obstructions[obstacle.Lane].Add(obstacle);
            foreach (var car in Drivers)
            {
                if (car.Displaced || car.InJunction) continue;
                car.ObservedAlong = car.Along;
                car.ObservedSpeed = car.Speed;
                occupancy[car.Lane].Add(car);
                if (car.PreviousLane >= 0)
                    occupancy[car.PreviousLane].Add(car);
            }
            for (int id = 0; id < occupancy.Length; id++)
            {
                occupancy[id].Sort(CompareAlong);
                if (Tick % 20 != 0) continue;
                float sum = 0;
                foreach (var driver in occupancy[id]) sum += driver.Speed;
                var lane = Network.Lanes[id];
                float observed = occupancy[id].Count == 0 ? lane.Speed :
                    (sum + lane.Speed) / (occupancy[id].Count + 1);
                speeds[id] += (observed - speeds[id]) * .3f;
            }
            if (Tick % 200 == 0) routes.Clear();

            foreach (var car in Drivers)
            {
                if (car.Displaced || car.InJunction) continue;
                var lane = Network.Lanes[car.Lane];
                if (lane.Length - car.Along > 65) continue;
                if (car.Next < 0 || (lane.Freeway && !Network.Lanes[car.Next].Freeway &&
                    lane.Length - car.Along < 42))
                    car.Next = NextLane(car, lane);
                if (car.Next < 0 || lane.Length - car.Along > 9 || !MovementAllowed(car, lane)) continue;
                var incumbent = priority[lane.To];
                if (incumbent == null || PriorityScore(car, lane) >
                    PriorityScore(incumbent, Network.Lanes[incumbent.Lane]))
                    priority[lane.To] = car;
            }
            foreach (var car in Drivers)
            {
                if (car.Displaced || car.InJunction) continue;
                if (car.PreviousLane >= 0 && Tick - car.ChangeTick >= 36) car.PreviousLane = -1;
                var lane = Network.Lanes[car.Lane];
                float desired = lane.Speed * car.Desired;
                if (car.Id == SlowDriver) desired *= .65f;
                if (car.Id == FastDriver) desired *= 1.12f;
                float acceleration = Acceleration(car, lane.Id, desired);
                float remaining = lane.Length - car.Along;

                if (remaining < 65 && car.Next >= 0 && !CanEnter(car, lane))
                    acceleration = Math.Min(acceleration, Follow(car, desired, Math.Max(.2f, remaining), 0));

                bool exiting = lane.Freeway && car.RouteIndex < car.Route.Length &&
                    !Network.Lanes[car.Route[car.RouteIndex]].Freeway;
                if (remaining > 40 && car.Along > 20 && Tick - car.ChangeTick > 42 &&
                    (Tick + car.Id) % 11 == 0)
                    TryLaneChange(car, lane, desired, acceleration, exiting && remaining < 235);

                car.LastAcceleration = acceleration;
            }

            foreach (var car in Drivers)
            {
                if (car.Displaced || car.Decision == "Arrived") continue;
                if (car.InJunction)
                {
                    AdvanceConnector(car);
                    continue;
                }
                var lane = Network.Lanes[car.Lane];
                car.Speed = Math.Clamp(car.Speed + car.LastAcceleration * Dt, 0, lane.Speed * 1.2f);
                float limit = lane.Length;
                Leader(car, car.Lane, out float gap, out _);
                if (car.PreviousLane >= 0)
                {
                    Leader(car, car.PreviousLane, out float oldGap, out _);
                    gap = Math.Min(gap, oldGap);
                }
                limit = Math.Min(limit, car.Along + Math.Max(0, gap));
                float next = Math.Min(limit, car.Along + car.Speed * Dt);
                if (next - car.Along < .002f) car.WaitTicks++; else if (next < lane.Length - 4) car.WaitTicks = 0;
                car.Along = next;
                if (car.Along < lane.Length - .18f) continue;
                if (car.Next < 0)
                {
                    car.Decision = "Arrived";
                    continue;
                }
                if (!CanEnter(car, lane))
                {
                    car.Speed = 0;
                    continue;
                }
                car.InJunction = true;
                car.PreviousLane = -1;
                car.ConnectorT = 0;
                reserved[lane.To] = car.Id;
                car.Decision = "Crossing";
            }
            Drivers.RemoveAll(car => car.Decision == "Arrived");
            if (Active < Target)
                for (int count = 0; count < Math.Min(8, Target - Active); count++) Spawn();
        }

        private static readonly Comparer<Driver> AlongOrder = Comparer<Driver>.Create(CompareAlong);
        private static int CompareAlong(Driver a, Driver b)
        {
            int position = a.ObservedAlong.CompareTo(b.ObservedAlong);
            return position == 0 ? a.Id.CompareTo(b.Id) : position;
        }

        private void Leader(Driver car, int lane, out float gap, out float speed)
        {
            gap = float.PositiveInfinity; speed = 0;
            var cars = occupancy[lane];
            int at = cars.BinarySearch(car, AlongOrder);
            int next = at < 0 ? ~at : at + 1;
            if (next < cars.Count)
            {
                var leader = cars[next];
                gap = leader.ObservedAlong - car.ObservedAlong - CarLength;
                speed = leader.ObservedSpeed;
            }
            foreach (var obstacle in obstructions[lane])
            {
                if (obstacle.End < car.Along - CarLength * .5f) continue;
                float distance = obstacle.Start - car.Along - CarLength * .5f;
                if (distance >= gap) continue;
                gap = distance; speed = obstacle.Speed;
            }
        }

        private float Acceleration(Driver car, int lane, float desired)
        {
            Leader(car, lane, out float gap, out float speed);
            return Follow(car, desired, gap, speed);
        }

        private static float Follow(Driver car, float desired, float gap, float leaderSpeed)
        {
            float closing = car.Speed - leaderSpeed;
            float targetGap = 2 + Math.Max(0, car.Speed * car.Headway + car.Speed * closing / 5.5f);
            float ratio = car.Speed / Math.Max(1, desired);
            float proximity = targetGap / Math.Max(.25f, gap);
            return Math.Clamp(2 * (1 - ratio * ratio * ratio * ratio - proximity * proximity), -8, 2);
        }

        private void TryLaneChange(Driver car, Lane lane, float desired, float current, bool mandatory)
        {
            for (int id = Math.Max(0, lane.Id - 1); id <= Math.Min(Network.Lanes.Length - 1, lane.Id + 1); id++)
            {
                var other = Network.Lanes[id];
                if (other.From != lane.From || other.To != lane.To || other.Road != lane.Road ||
                    id == lane.Id || mandatory && other.Side < lane.Side)
                    continue;
                var cars = occupancy[id];
                int index = cars.BinarySearch(car, AlongOrder);
                index = index < 0 ? ~index : index + 1;
                float followerLoss = 0;
                if (index > 0)
                {
                    var follower = cars[index - 1];
                    float gap = car.Along - follower.Along - CarLength;
                    float future = Follow(follower, other.Speed * follower.Desired, gap, car.Speed);
                    if (gap < 4 || future < -3) continue;
                    followerLoss = Math.Max(0, Acceleration(follower, id, other.Speed * follower.Desired) - future);
                }
                Leader(car, id, out float frontGap, out _);
                if (frontGap < 8 + car.Speed * .35f) continue;
                if (!mandatory && Acceleration(car, id, desired) - current < .35f + car.Courtesy * followerLoss)
                    continue;
                car.PreviousLane = car.Lane;
                car.ChangeTick = Tick;
                car.Lane = id;
                car.Next = -1;
                cars.Insert(index, car);
                car.Decision = mandatory ? "Preparing exit" : "Overtaking";
                break;
            }
        }

        private int NextLane(Driver car, Lane lane)
        {
            if (lane.To == car.Destination || car.RouteIndex >= car.Route.Length) return -1;
            var candidate = Network.Lanes[car.Route[car.RouteIndex]];
            if (candidate.From != lane.To) return -1;
            if (lane.Freeway && !candidate.Freeway && lane.Id + 1 < Network.Lanes.Length &&
                Network.Lanes[lane.Id + 1].Road == lane.Road &&
                Network.Lanes[lane.Id + 1].From == lane.From && lane.Length - car.Along < 42)
            {
                foreach (int id in Network.Outgoing[lane.To])
                {
                    var continuation = Network.Lanes[id];
                    if (!continuation.Freeway || continuation.To == lane.From || continuation.Side != lane.Side)
                        continue;
                    var plan = GetRoute(continuation.To, car.Destination);
                    if (plan.Length == 0 && continuation.To != car.Destination) continue;
                    car.Route = new[] { id }.Concat(plan).ToArray();
                    car.RouteIndex = 0;
                    car.Decision = "Missed exit, rerouting";
                    return id;
                }
            }
            foreach (int id in Network.Outgoing[candidate.From])
            {
                var parallel = Network.Lanes[id];
                if (parallel.Road == candidate.Road && parallel.To == candidate.To &&
                    parallel.Side == lane.Side)
                    return id;
            }
            return candidate.Id;
        }

        public bool Green(Lane lane)
        {
            var direction = Network.Nodes[lane.To] - Network.Nodes[lane.From];
            int phase = (Tick + lane.To * 137) % 960;
            int boundary = 460 + signalShift[lane.To];
            return Math.Abs(direction.X) > Math.Abs(direction.Z)
                ? phase < boundary : phase > boundary + 30 && phase < 920;
        }

        private static float PriorityScore(Driver car, Lane lane) =>
            car.WaitTicks + lane.Speed * 1.4f + car.Along - lane.Length;

        private bool CanEnter(Driver car, Lane lane) =>
            (priority[lane.To] == null || priority[lane.To] == car) && MovementAllowed(car, lane);

        private bool MovementAllowed(Driver car, Lane lane)
        {
            if (reserved[lane.To] != 0 || BlockedJunctions.Contains(lane.To)) return false;
            var control = Network.Controls[lane.To];
            if (control == Control.Signal)
            {
                if (!Green(lane)) return false;
                var next = Network.Lanes[car.Next];
                var approach = Network.Nodes[lane.To] - Network.Nodes[lane.From];
                var exit = Network.Nodes[next.To] - Network.Nodes[next.From];
                bool eastWest = Math.Abs(approach.X) > Math.Abs(approach.Z);
                int greenAge = (Tick + lane.To * 137) % 960 -
                    (eastWest ? 0 : 491 + signalShift[lane.To]);
                bool left = approach.Z * exit.X - approach.X * exit.Z < -0.2f * approach.Length() * exit.Length();
                if (greenAge < 24 && !left) return false;
                if (left && greenAge >= 24)
                {
                    foreach (int id in Network.Incoming[lane.To])
                    {
                        var opposing = Network.Lanes[id];
                        var heading = Network.Nodes[opposing.To] - Network.Nodes[opposing.From];
                        if (Vector3.Dot(Vector3.Normalize(heading), Vector3.Normalize(approach)) > -.64f)
                            continue;
                        var queue = occupancy[id];
                        if (queue.Count > 0 && opposing.Length - queue[queue.Count - 1].ObservedAlong < 16
                            && car.WaitTicks < 150)
                            return false;
                    }
                }
            }
            if (control == Control.Stop && car.WaitTicks < 16) return false;
            var target = occupancy[car.Next];
            return (target.Count == 0 || target[0].Along > CarLength + 6) &&
                !obstructions[car.Next].Any(item => item.Start < CarLength + 8);
        }

        private void AdvanceConnector(Driver car)
        {
            var lane = Network.Lanes[car.Lane];
            Vector3 from = lane.Points[lane.Points.Length - 1];
            Vector3 to = Network.Lanes[car.Next].Points[0];
            float travelSpeed = Network.Controls[lane.To] == Control.Merge ? 15 : 8;
            if (BlockedJunctions.Contains(lane.To))
            {
                car.Speed = Math.Max(0, car.Speed - Dt * 7);
                return;
            }
            car.Speed = car.Speed + Math.Clamp(travelSpeed - car.Speed, -Dt * 3, Dt * 3);
            car.ConnectorT += car.Speed * Dt / Math.Max(8, Vector3.Distance(from, to) * 1.1f);
            if (car.ConnectorT < 1) return;
            reserved[lane.To] = 0;
            car.InJunction = false;
            car.Lane = car.Next;
            car.RouteIndex++;
            car.Next = -1;
            car.Along = 0;
            car.WaitTicks = 0;
            car.Decision = "Following";
        }

        public void Pose(Driver car, out Vector3 position, out Vector3 forward)
        {
            var lane = Network.Lanes[car.Lane];
            position = lane.At(car.Along, out forward);
            if (car.InJunction)
            {
                var end = Network.Lanes[car.Next].At(0, out var endForward);
                var control = Network.Nodes[lane.To];
                float t = Math.Clamp(car.ConnectorT, 0, 1), u = 1 - t;
                position = position * (u * u) + control * (2 * t * u) + end * (t * t);
                forward = Vector3.Normalize(Vector3.Lerp(control - lane.Points[lane.Points.Length - 1],
                    end - control, t));
                if (forward.LengthSquared() < .01f || float.IsNaN(forward.X)) forward = endForward;
            }
            else if (car.PreviousLane >= 0)
            {
                var old = Network.Lanes[car.PreviousLane].At(car.Along, out _);
                float t = Math.Clamp((Tick - car.ChangeTick) / 36f, 0, 1);
                position = Vector3.Lerp(old, position, t * t * (3 - 2 * t));
            }
        }

        public void Displace(Driver car)
        {
            if (car.InJunction) reserved[Network.Lanes[car.Lane].To] = 0;
            car.Displaced = true;
            car.Decision = "Incident";
        }

        public bool Rejoin(Driver car, int laneId, float along, float speed, IReadOnlyList<Obstacle> currentObstacles)
        {
            var lane = Network.Lanes[laneId];
            if (currentObstacles.Any(item => item.Lane == laneId && item.End > along - 7 && item.Start < along + 7) ||
                occupancy[laneId].Any(other => Math.Abs(other.Along - along) < 10) ||
                along > lane.Length - 22) return false;
            var path = GetRoute(lane.To, car.Destination);
            if (path.Length == 0) return false;
            car.Lane = laneId; car.Along = along; car.Speed = speed;
            car.Route = path; car.RouteIndex = 0; car.Next = -1;
            car.Displaced = false; car.InJunction = false; car.PreviousLane = -1;
            car.WaitTicks = 0; car.Decision = "Recovered";
            return true;
        }

        private int[] GetRoute(int from, int to)
        {
            if (!routes.TryGetValue((from, to), out var route))
                routes[(from, to)] = route = Network.Route(from, to, Cost);
            return route;
        }

        private void Spawn()
        {
            int source = BoostNode >= 0 && random.Next(4) == 0 ? BoostNode : random.Next(Network.Nodes.Length);
            int destination = random.Next(Network.Nodes.Length);
            var route = GetRoute(source, destination);
            if (route.Length == 0) return;
            float along = 6;
            if (Tick < 1800)
                along = 6 + (float)random.NextDouble() * Math.Max(0, Network.Lanes[route[0]].Length - 70);
            if (SpawnExclusion is Vector3 exclusive &&
                Vector3.DistanceSquared(exclusive, Network.Lanes[route[0]].At(along, out _)) < 710 * 710)
                return;
            if (occupancy[route[0]].Any(car => Math.Abs(car.Along - along) < 14) ||
                obstructions[route[0]].Any(item => item.Start < along + 20 && item.End > along - 10))
                return;
            var car = new Driver { Id = ++nextId, Lane = route[0], Destination = destination, ObservedAlong = along,
                Route = route, RouteIndex = 1, Along = along, Desired = .85f + (float)random.NextDouble() * .28f,
                Headway = 1.03f + (float)random.NextDouble() * .75f, Courtesy = (float)random.NextDouble() };
            Drivers.Add(car);
            var cars = occupancy[car.Lane];
            int insert = cars.BinarySearch(car, AlongOrder);
            cars.Insert(~insert, car);
        }
    }
}


