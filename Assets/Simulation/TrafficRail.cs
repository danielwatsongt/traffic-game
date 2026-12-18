using System;
using System.Collections.Generic;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        // One midblock crossing per affected lane in the regional bake.
        private sealed class RailApproach
        {
            public RailBinding Binding;
            public int Gate;
            public Driver Committed;
            public bool Closed, Hold;
            public float RunningSpeed, QueueTail = float.PositiveInfinity;
            public float Clear => Binding.End + CarLength * .5f + 1;
            public bool Bridge;
            public string Reason => Bridge ? (Closed ? "Drawbridge" : "Drawbridge exit blocked") :
                Closed ? "Rail crossing" : "Rail exit blocked";
            public float StopFor(Driver car) => Binding.Stop - (car.Rig == null ? 0 : (car.Length - CarLength) * .5f);
            public bool MustStop(Driver car) => Hold && Committed != car && car.Along <= StopFor(car);
        }

        private RailApproach[] railApproach;
        private readonly List<RailApproach> railLanes = new();
        private bool[] railOccupied;
        private int[] railQueue, railOldest;
        public RailService Rail { get; private set; }
        public FerryService Ferry { get; private set; }
        public int RailQueue(int gate) => railQueue[gate];
        public float RailOldestSeconds(int gate) => railOldest[gate] * Dt;

        private void InitializeRail(int seed)
        {
            var layout = Network.Rail;
            if (layout == null) return;
            Rail = new RailService(layout, seed);
            railApproach = new RailApproach[Network.Lanes.Length];
            // The ferry shares lane admission and storage checks with rail,
            // but has its own service clock and never counts as a train gate.
            railOccupied = new bool[layout.Crossings.Length + (Network.Drawbridge != null ? 1 : 0)];
            railQueue = new int[layout.Crossings.Length];
            railOldest = new int[layout.Crossings.Length];
            if (Network.Drawbridge != null) Ferry = new FerryService(Network.Drawbridge);
            for (int gate = 0; gate < railOccupied.Length; gate++)
            foreach (var binding in gate == layout.Crossings.Length ? Ferry.Layout.Approaches : layout.Crossings[gate].Lanes)
            {
                if (railApproach[binding.Lane] != null)
                    throw new InvalidOperationException("Multiple crossings require distinct road segments.");
                var approach = new RailApproach
                {
                    Binding = binding, Gate = gate, Bridge = gate == layout.Crossings.Length, RunningSpeed = Network.Lanes[binding.Lane].Speed
                };
                railApproach[binding.Lane] = approach;
                railLanes.Add(approach);
            }
        }

        // Keep the stop line, track and first reserved discharge space clear of new
        // lane changes, spawns, simulated breakdowns and physics recoveries.
        private bool RailExclusion(int lane, float along, float advance) =>
            CrossingExclusion(lane, along, advance) ||
            Rail != null && railApproach[lane] is { } approach &&
            along + advance >= approach.Binding.Stop - 3 && along <= approach.Clear + 8;

        private void StepRail()
        {
            Array.Clear(railOccupied, 0, railOccupied.Length);
            Array.Clear(railQueue, 0, railQueue.Length);
            Array.Clear(railOldest, 0, railOldest.Length);
            foreach (var approach in railLanes)
            {
                int lane = approach.Binding.Lane;
                var committed = approach.Committed;
                if (committed != null && (committed.Displaced || committed.Lane != lane ||
                    committed.InJunction || committed.Along > approach.StopFor(committed) ||
                    committed.Speed < .25f))
                    approach.Committed = null;

                // Only simulated NPC movements interlock with train dispatch. A car
                // under player control cannot request a train or reserve the line.
                int head = Ahead(lane, approach.Binding.Stop);
                var cars = occupancy[lane];
                bool cabOverLine = head > 0 && cars[head-1].Rig != null &&
                    Station(cars[head-1],lane) > approach.StopFor(cars[head-1]);
                if (cabOverLine || approach.Committed != null ||
                    head < cars.Count && Station(cars[head], lane) <= approach.Clear + Math.Max(0, (cars[head].Length - CarLength) * .5f))
                    railOccupied[approach.Gate] = true;
            }

            Rail.Step(Tick, railOccupied);
            Ferry?.Step(railOccupied[^1]);
            foreach (var approach in railLanes)
            {
                int lane = approach.Binding.Lane;
                int gate = approach.Gate;
                bool closed = approach.Bridge ? Ferry.Closed : Rail.Gates[gate].Closed;
                bool warning = closed && !approach.Closed;
                approach.Closed = closed;
                var cars = occupancy[lane];
                int head = Ahead(lane, approach.Binding.Stop) - 1;
                bool space = RailExitAvailable(approach, head + 1);
                approach.Hold = closed || !space;
                if (!closed) approach.Committed = null;
                bool draining = approach.Hold || !float.IsPositiveInfinity(approach.QueueTail);
                approach.QueueTail = float.PositiveInfinity;
                if (!approach.Bridge && head >= 0 && draining)
                    TrackRailQueue(approach, head);
                if (Tick % 20 == 0)
                {
                    // Independently smooth traffic outside the standing rail queue.
                    // The NPC routing speed still includes every car on the lane.
                    float sum = Network.Lanes[lane].Speed;
                    int count = 1;
                    foreach (var car in cars)
                    {
                        if (InRailQueue(approach, Station(car, lane))) continue;
                        sum += car.Speed;
                        count++;
                    }
                    approach.RunningSpeed += (sum / count - approach.RunningSpeed) * .3f;
                }
                if (head < 0) continue;

                // At the onset of warning, let the leading car clear if it can
                // no longer brake normally. The service holds the arm for it.
                var lead = cars[head];
                float left = approach.StopFor(lead) - Station(lead, lane);
                if (warning && space && lead.Lane == lane && lead.Speed > 1 &&
                    left < lead.Speed * lead.Speed / 8)
                    approach.Committed = lead;

            }
        }

        private static bool InRailQueue(RailApproach approach, float along) =>
            along >= approach.QueueTail && along <= approach.Binding.Stop;

        // Track only the contiguous queue, including discharge after reopening.
        private void TrackRailQueue(RailApproach approach, int head)
        {
            int lane = approach.Binding.Lane;
            float rear = approach.Binding.Stop;
            for (int i = head; i >= 0; i--)
            {
                var car = occupancy[lane][i];
                float along = Station(car, lane);
                if (rear - along > 12) break;
                rear = along;
                if (car.Lane != lane || car.StoppedTicks == 0) continue;
                approach.QueueTail = along;
                railQueue[approach.Gate]++;
                railOldest[approach.Gate] = Math.Max(railOldest[approach.Gate], car.StoppedTicks);
            }
        }

        private RailObservation[] ObserveRail()
        {
            if (Rail == null) return null;
            var result = new RailObservation[Network.Lanes.Length];
            foreach (var approach in railLanes)
            {
                int lane = approach.Binding.Lane;
                if (approach.Bridge) continue;
                int queued = 0;
                foreach (var car in occupancy[lane])
                    if (car.Lane == lane && !car.Displaced && !car.InJunction &&
                        car.StoppedTicks > 20 && InRailQueue(approach, car.Along))
                        queued++;
                result[lane] = new RailObservation(approach.Binding.Stop, approach.RunningSpeed,
                    queued, Rail.Gates[approach.Gate]);
            }
            return result;
        }

        private bool RailExitAvailable(RailApproach approach, int first)
        {
            // Reserve enough discharge room for all moving cars beyond the
            // stop line, even if the queue ahead comes to a complete halt.
            int lane = approach.Binding.Lane;
            var cars = occupancy[lane];
            float margin = first > 0 ? Math.Max(0, cars[first - 1].Length - CarLength) : 0;
            var road = Network.Lanes[lane];
            float end = Math.Min(road.Length - StopSetback(road), approach.Clear + 100);
            foreach (var obstacle in obstructions[lane])
                if (obstacle.End >= approach.Binding.Stop)
                    end = Math.Min(end, obstacle.Start - CarLength * .5f - 2);
            float required = approach.Clear + margin;
            for (int i = first; i < cars.Count; i++)
            {
                var car = cars[i];
                float station = Station(car, lane);
                if (station >= end) break;
                float spacing = Math.Max(CarLength, car.Length) + 2.6f;
                if (car.ObservedSpeed < 1) return station >= required + spacing;
                required += spacing;
            }
            return end >= required;
        }
    }
}
