using System;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private readonly int[] amberTicks;

        // One warning length per junction so parallel lanes change together.
        // At lane speed allow perception time plus the time to cover v²/(2a)
        // at v. Configuration is sampled once when the simulation is created.
        private static int[] AmberDurations(RoadNetwork graph, float extra)
        {
            var ticks = new int[graph.Nodes.Length];
            foreach (var lane in graph.Lanes)
            {
                if (graph.Controls[lane.To] != Control.Signal) continue;
                float seconds = Math.Clamp(.8f + lane.Speed / 6 + Math.Clamp(extra, 0, 2), 2.5f, 5);
                ticks[lane.To] = Math.Max(ticks[lane.To], (int)Math.Ceiling(seconds / Dt));
            }
            return ticks;
        }

        private int SafeSignalShift(int node, int requested)
        {
            // Reserve eight seconds of through green even with a 50 tick
            // protected left. At the Ravine each approach has its own slot.
            int available = node == Network.Trips?.RavineEast ? RavineSlot - RavineClear : 429 - 50;
            int limit = Math.Min(140, available - amberTicks[node] - 160);
            return Math.Clamp(requested, -limit, limit);
        }

        public float AmberSeconds(Lane lane) => amberTicks[lane.To] * Dt;
        public float GreenRemaining(Lane lane) => !Green(lane) ? 0 :
            Dt * (SignalWindow(lane, signalShift[lane.To]).end - amberTicks[lane.To] - SignalPhase(lane.To));

        // Decide once on seeing amber. Re-evaluating every tick lets a driver
        // who was braking change their mind and run a late yellow.
        private void ObserveAmber(Driver car, Lane lane)
        {
            if (car.AmberUntil > Tick && Math.Abs(car.AmberLane) == lane.Id + 1) return;
            car.AmberLane = -1;
            if (car.Speed < 1 || lane.Length - car.Along > 100 ||
                SignalFor(lane) != SignalAspect.Amber) return;
            int remaining = SignalWindow(lane, signalShift[lane.To]).end - SignalPhase(lane.To);
            car.AmberUntil = Tick + remaining;
            car.AmberLane = -1 - lane.Id;
            float room = lane.Length - car.Along - StopSetback(lane);
            float reaction = car.Character?.Id == "gary" ? 1.15f : .55f;
            if (room >= car.Speed * (reaction + car.Speed / 6) ||
                room >= car.Speed * remaining * Dt) return;
            car.AmberLane = lane.Id + 1;
        }

        private bool CanClearAmber(Driver car, Lane lane) =>
            car.AmberLane == lane.Id + 1 && car.AmberUntil > Tick && car.ObservedSpeed >= 1;

        private bool RiskyRed(Driver car, Lane lane)
        {
            if (car.Character?.Id != "kevin" || SignalFor(lane) != SignalAspect.Red ||
                (car.Id + lane.To + Tick / SignalCycle(lane.To)) % 4 != 0) return false;
            // Only risk it during a clear cross street green. Never take the
            // clearance interval or a protected turn, even on an empty road.
            bool clearGreen = false;
            foreach (int id in Network.Incoming[lane.To])
            {
                var incoming = Network.Lanes[id];
                if (incoming.From == lane.From) continue;
                if (GreenRemaining(incoming) > 4) clearGreen = true;
                if (occupancy[id].Count > 0)
                {
                    var front = occupancy[id][occupancy[id].Count - 1];
                    if (incoming.Length - Station(front, id) < 10 + front.ObservedSpeed * 4) return false;
                }
                foreach (var body in obstructions[id])
                    if (incoming.Length - body.End < 10 + body.Speed * 4) return false;
            }
            return clearGreen;
        }
    }
}
