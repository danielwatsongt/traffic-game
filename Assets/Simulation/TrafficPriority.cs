using System;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class RoadNetwork
    {
        public bool RequiresStop(Lane lane) => Controls[lane.To] == Control.Stop ||
            Controls[lane.To] == Control.Priority && !ApproachHasPriority(lane);

        public bool ApproachHasPriority(Lane lane) => Controls[lane.To] == Control.Roundabout
            ? lane.Class == RoadClass.Circulating
            : Controls[lane.To] == Control.Priority &&
                (lane.Class == RoadClass.Arterial || !IsBreakwater && lane.Class == RoadClass.Collector);

        private bool CircleMovement(Lane from, Lane to)
        {
            bool circulating = from.Class == RoadClass.Circulating;
            bool stays = to.Class == RoadClass.Circulating;
            bool outer = OutsideLane[from.Id] == from.Id;
            bool receiver = OutsideLane[to.Id] == to.Id;
            // Enter via the indicated lane. No cut-through movement across
            // the island or the splitter separating an entry from its exit.
            if (!circulating) return stays && (Lanes[OutsideLane[to.Id]].Side == 0 || outer == receiver);
            if (stays) return !outer || receiver; // inner may spiral out one lane
            if (outer) return receiver;
            return to.Class == RoadClass.Arterial && Lanes[OutsideLane[to.Id]].Side == 1 && !receiver;
        }
    }

    public sealed partial class Traffic
    {
        // At a saturated stop-only outlet the legal right and a later turn
        // can beat waiting for two streams to clear for a left. Never grant
        // priority by age or let the recovery immediately turn back.
        private void TryPriorityDetour(Driver car, Lane entry)
        {
            entry.At(entry.Length, out var heading);
            foreach (int id in Network.LegalMovements[entry.Id])
            {
                var exit = Network.Lanes[id];
                if (exit.Class != RoadClass.Arterial || !DownstreamClear(id)) continue;
                exit.At(0, out var direction);
                if (heading.Z * direction.X - heading.X * direction.Z < .25f) continue;
                if (id == car.Next) return;
                var onward = TrafficRoute(exit.To, car.Destination, Cost, entry.To);
                if (onward.Length == 0 && exit.To != car.Destination) continue;
                car.Next = ReplanMissedExit(car, id, onward, car.Destination);
                car.Decision = "Taking a right instead of waiting across traffic";
                return;
            }
        }

        private int RoundaboutNext(Driver car, Lane approach, Lane planned)
        {
            // The legal graph contains a spiral connector onto the outer lane.
            // Move outward one node before a single-lane exit, yielding to cars
            // already in that lane. A missed exit costs another circuit.
            int fallback = -1, preferred = -1;
            bool preparing = car.RouteIndex + 1 < car.Route.Length &&
                Network.Lanes[car.Route[car.RouteIndex + 1]].Class != RoadClass.Circulating;
            foreach (int id in Network.LegalMovements[approach.Id])
            {
                var lane = Network.Lanes[id];
                if (lane.Class == RoadClass.Circulating && lane.Side == approach.Side) fallback = id;
                if (lane.Road != planned.Road || lane.To != planned.To) continue;
                if (preparing && lane.Class == RoadClass.Circulating && Network.OutsideLane[id] == id)
                    return id;
                if (preferred < 0 || lane.Side == approach.Side) preferred = id;
            }
            if (preferred >= 0) return preferred;
            if (fallback < 0) return -1;
            var onward = Network.Lanes[fallback];
            var path = TrafficRoute(onward.To, car.Destination, car.Rig != null ? FreightCost : Cost, approach.To);
            if (path.Length == 0 && onward.To != car.Destination) return -1;
            return ReplanMissedExit(car, fallback, path, car.Destination);
        }

        // Waiting longer never buys an unsafe gap. Check all conflict lanes, even
        // when the approaching driver is too far away to have bound its next lane.
        private bool WaitingForGap(Driver car, Lane entry)
        {
            bool circle = Network.Controls[entry.To] == Control.Roundabout;
            // Lark feeds a nearly continuous stream past the next Ranch entry.
            // Leave an occasional opening before joining, never stop traffic
            // already on the circle or override the normal gap checks.
            if (circle && entry.Name == "Lark" && car.WaitTicks < 20 * 20)
            {
                foreach (int id in Network.Incoming[Network.Lanes[car.Next].To])
                {
                    var queue = occupancy[id];
                    if (HasRightOfWay(Network.Lanes[id]) || queue.Count == 0) continue;
                    var head = queue[queue.Count - 1];
                    if (!head.SurfaceCommitted && head.WaitTicks >= 15 * 20) return true;
                }
            }
            bool priority = HasRightOfWay(entry);
            bool left = !circle && Network.SignalLeftTurn(entry, Network.Lanes[car.Next]);
            if (priority && !left) return false;
            float length = Network.Movement(entry.Id, car.Next).Length + car.Length + StopSetback(entry);
            float startSpeed = Math.Max(0, car.ObservedSpeed);
            float acceleration = car.Kind == VehicleKind.Truck ? 1.5f : 2.5f;
            float seconds = (MathF.Sqrt(startSpeed * startSpeed + 2 * acceleration * length) - startSpeed) / acceleration;
            float horizon = Math.Max(circle ? 2.2f : 3f, seconds + (left ? .9f : .5f));
            foreach (int id in Network.Incoming[entry.To])
            {
                var arm = Network.Lanes[id];
                if (!HasRightOfWay(arm) || entry.Road == arm.Road) continue;
                bool Conflict(int exit) => !(priority && Network.SignalLeftTurn(arm, Network.Lanes[exit])) &&
                    Network.MovementsConflict(entry.Id, car.Next, id, exit);
                foreach (var body in obstructions[id])
                {
                    if (arm.Length - body.End > Math.Max(1, body.Speed * horizon)) continue;
                    foreach (int exit in Network.LegalMovements[id]) if (Conflict(exit)) return true;
                }
                var approaching = occupancy[id];
                for (int i = approaching.Count - 1; i >= 0; i--)
                {
                    var lead = approaching[i];
                    if (lead.InJunction || lead.Displaced || lead.SurfaceCommitted) continue;
                    float distance = arm.Length - Station(lead, id);
                    float speed = lead.ObservedSpeed;
                    // Account for cars accelerating back toward the speed limit.
                    float travel = horizon * (speed + Math.Min(1.1f * horizon, Math.Max(0, arm.Speed - speed)));
                    if (distance > travel + lead.Length * .5f) break;
                    if (lead.Next >= 0 && lead.Lane == id)
                    {
                        if (Conflict(lead.Next) && SurfaceStorageAvailable(lead, entry.To))
                        {
                            // A stop-controlled turn only needs to clear the actual
                            // crossing before the next priority vehicle arrives.
                            if (circle || car.Rig != null || lead.Rig != null || car.Next == lead.Next) return true;
                            float last = Network.LastConflict(entry.Id, car.Next, id, lead.Next);
                            float clear = Math.Max(0, last) + StopSetback(entry) + car.Length;
                            float time = (MathF.Sqrt(startSpeed * startSpeed + 2 * acceleration * clear) - startSpeed) / acceleration;
                            float gap = Math.Max(3, time + (left ? .9f : .5f));
                            if (distance <= gap * (speed + Math.Min(1.1f * gap, Math.Max(0, arm.Speed - speed))) +
                                lead.Length * .5f) return true;
                        }
                    }
                    else foreach (int exit in Network.LegalMovements[id]) if (Conflict(exit)) return true;
                    break;
                }
            }
            return false;
        }
    }
}
