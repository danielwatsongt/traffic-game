using System;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private sealed class Approach
        {
            public Lane Source;
            public int[] Route;
            public float Station, Seconds, Speed;
            public bool Overtake;
        }

        // Proposals must never add or retire a vehicle before arbitration. The
        // candidate can be evaluated by the same rules as a real moving driver.
        internal Driver Candidate(Lane lane, float along, float speed, VehicleKind kind = VehicleKind.Car, bool allowOcclusion = false)
        {
            if (VisibilityCenter == null || Network.PlayerOnly(lane) || !SpawnClear(lane, along, allowOcclusion: allowOcclusion)) return null;
            float clearance = 8 + speed + speed * speed / 7;
            if (lane.Length - along < clearance + 15 || RailExclusion(lane.Id, along, clearance)) return null;
            foreach (var other in occupancy[lane.Id])
            {
                float gap = Station(other, lane.Id) - along;
                if (gap > 0 && gap < clearance) return null;
            }
            foreach (var body in obstructions[lane.Id])
                if (body.End > along && body.Start < along + clearance) return null;
            foreach (int next in Network.LegalMovements[lane.Id])
            {
                var exit = Network.Lanes[next];
                if (exit.To == lane.From || Network.PlayerOnly(exit)) continue;
                return new Driver { Lane = lane.Id, Along = along, ObservedAlong = along, Kind = kind,
                    Speed = speed, ObservedSpeed = speed, Desired = 1, Headway = 1.4f, Courtesy = .5f,
                    Route = new[] { next }, Destination = exit.To };
            }
            return null;
        }

        internal Intervention Deploy(Driver candidate, Intervention effect)
        {
            if (!ReserveSlot(false)) return null;
            var advance = effect.Advance;
            effect.Target = $"Approach lane {candidate.Lane}";
            effect.Advance = frame =>
            {
                var lane = Network.Lanes[candidate.Lane];
                if (VisibilityCenter == null || !SpawnClear(lane, candidate.Along) || !ReserveSlot())
                    return EffectState.Failed;
                candidate.Id = ++nextId;
                Drivers.Add(candidate);
                occupancy[lane.Id].Insert(Ahead(lane.Id, candidate.Along), candidate);
                effect.Target = $"NPC #{candidate.Id}";
                effect.Advance = advance;
                return advance(frame);
            };
            return effect;
        }

        // Optimistic time to a physical contact point along the driver's
        // remaining legal route. Ignore future queues, but include acceleration
        // from the ACTUAL speed, connector lengths and an in-progress crossing.
        // If even this misses the window, the dispatch is no longer viable.
        private float EarliestArrival(Driver car, Lane target, float station)
        {
            var road = Network.Lanes[car.Lane];
            int index = car.RouteIndex;
            float time = 0;
            float velocity = car.Speed;
            float at = car.Along;
            float acceleration = car.Motorcycle ? 4.1f : 3;
            bool crossing = car.InJunction;
            for (int depth = 0; depth <= 16; depth++)
            {
                bool reached = road.Road == target.Road && road.From == target.From;
                if (reached && crossing) return float.PositiveInfinity;
                float length = (reached ? station * road.Length / target.Length : road.Length) - at;
                float top = Math.Max(velocity, road.Speed * 1.2f);
                float accelerating = Math.Min(Math.Max(0, length),
                    (top * top - velocity * velocity) / (2 * acceleration));
                float peak = MathF.Sqrt(velocity * velocity + 2 * accelerating * acceleration);
                time += (peak - velocity) / acceleration + Math.Max(0, length - accelerating) / top;
                if (reached) return time;
                if (car.Route == null || index >= car.Route.Length) break;
                int id = car.Route[index++];
                if (depth == 0 && car.Next >= 0) id = car.Next;
                var next = Network.Lanes[id];
                if (next.From != road.To) break;
                // The actor can still make a lane change before the turn.
                if (!Network.AllowsMovement(road.Id, id)) return time;
                var movement = Network.Movement(road.Id, id);
                velocity = Math.Min(peak, next.Speed * 1.2f);
                float turnSpeed = Network.IsFreewayPort(road.To) ? top :
                    IsSurfaceJunction(road) ? SurfaceConnectorSpeed(road, next) : RegionalConnectorSpeed(road, next);
                time += Math.Max(0, movement.Length - (crossing ? car.ConnectorT : 0)) / turnSpeed;
                velocity = Math.Min(turnSpeed, Math.Max(velocity, 5));
                crossing = false;
                at = 0;
                road = next;
            }
            return float.PositiveInfinity;
        }

        // Search backwards from the encounter, through legal turns. The hidden
        // spawn needs enough driving to fill the lead time imposed by visibility.
        private Approach Intercept(Lane target, float seconds, float pace, float setup = 0)
        {
            if (seconds < 4 || seconds > 105 || VisibilityCenter == null) return null;
            // A long link can itself provide the hidden upstream approach.
            // Travel from rest includes the acceleration loss before cruising.
            float cruise = Math.Max(3, Math.Min(target.Speed * pace, speeds[target.Id]));
            if (setup > 0)
            {
                float station = Math.Max(14, setup - (seconds - cruise / 6) * cruise);
                float travel = (setup - station) / cruise + cruise / 6;
                if (setup - station >= Math.Max(55, cruise * cruise / 6) &&
                    Math.Abs(travel - seconds) <= 3 && SpawnClear(target, station, allowOcclusion: true))
                    return new Approach { Source = target, Station = station, Route = Array.Empty<int>(), Seconds = travel };
            }
            int budget = 80;
            var reverse = new int[14];
            return Search(target, 0, seconds - setup / cruise);

            Approach Search(Lane exit, int depth, float remaining)
            {
                if (depth >= reverse.Length || --budget < 0) return null;
                reverse[depth] = exit.Id;
                foreach (int incoming in Network.Incoming[exit.From])
                {
                    var lane = Network.Lanes[incoming];
                    if (lane.From == exit.To || lane.From == target.To ||
                        Network.PlayerOnly(lane) || !Network.AllowsMovement(lane.Id, exit.Id)) continue;
                    bool repeats = false;
                    for (int i = 0; i < depth; ++i)
                        if (Network.Lanes[reverse[i]].From == lane.From) repeats = true;
                    if (repeats) continue;
                    float speed = Math.Max(3, Math.Min(lane.Speed * pace, speeds[incoming]));
                    if (BlockedJunctions.Contains(lane.To) || !DownstreamClear(exit.Id)) continue;
                    float turn = ObservedSignalDelay(lane) +
                        Network.Movement(incoming, exit.Id).Length / Math.Min(speed, lane.Freeway ? 23 : 8);
                    float launch = speed / 5;
                    if (lane.Length > 72 && remaining > turn)
                    {
                        float station = Math.Clamp(lane.Length - (remaining - turn - launch) * speed, 14, lane.Length - 48);
                        float arrival = (lane.Length - station) / speed + turn + launch;
                        if (Math.Abs(arrival - remaining) <= (setup > 0 ? 3 : 6) &&
                            SpawnClear(lane, station, allowOcclusion: setup > 0))
                        {
                            var path = new int[depth + 1];
                            for (int i = 0; i <= depth; ++i) path[i] = reverse[depth - i];
                            return new Approach { Source = lane, Station = station, Route = path, Seconds = seconds - remaining + arrival };
                        }
                    }
                    float earlier = remaining - lane.Length / speed - turn;
                    if (earlier < 4) continue;
                    var candidate = Search(lane, depth + 1, earlier);
                    if (candidate != null) return candidate;
                }
                return null;
            }
        }
    }
}
