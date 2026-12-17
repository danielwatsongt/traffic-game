using System;

namespace Commute.Simulation
{
    // A ranking hint for an approach, never a permission to move a vehicle.
    // FastestQueue is the minimum over ALL parallel lanes, including empty
    // lanes, since the human driver can use a turn lane to get around traffic.
    public readonly struct ApproachSurvey
    {
        public readonly int Lanes, PressuredLanes, ClearLanes, SlowestQueue, FastestQueue, OpposingCars;
        public readonly bool ShoulderOpen, OpposingOpen;
        public readonly float Pressure;
        public bool HasFormation => SlowestQueue >= 2 && PressuredLanes == Lanes && !OpposingOpen &&
            !ShoulderOpen;

        internal ApproachSurvey(int lanes, int pressured, int clear, int longest, int shortest,
            int oncoming, bool shoulder, bool opposing)
        {
            Lanes = lanes;
            PressuredLanes = pressured;
            ClearLanes = clear;
            SlowestQueue = longest;
            FastestQueue = shortest;
            OpposingCars = oncoming;
            ShoulderOpen = shoulder;
            OpposingOpen = opposing;

            // An unconstrained alternative matters more than the longest queue.
            float coverage = (float)pressured / Math.Max(1, lanes);
            float weight = clear > 0 ? .3f : 1;
            if (shoulder) weight *= .7f;
            if (opposing) weight *= .65f;
            Pressure = weight * coverage *
                (.45f + .35f * Math.Min(1, shortest / 3f) + .2f * Math.Min(1, longest / 5f));
        }

        public override string ToString() =>
            $"lanes={PressuredLanes}/{Lanes} clear={ClearLanes} queue={FastestQueue}-{SlowestQueue} " +
            $"shoulder={ShoulderOpen} opposite={OpposingOpen} oncoming={OpposingCars}";
    }

    public sealed partial class Traffic
    {
        // Query the occupancy index near a candidate point, not the entire
        // population. Stations are normalized between parallel curves. The
        // estimated escape paths are observations, never artificial barriers.
        public ApproachSurvey SurveyApproach(int laneId, float station)
        {
            if ((uint)laneId >= (uint)Network.Lanes.Length) return default;
            var lane = Network.Lanes[laneId];
            float fraction = Math.Clamp(station / lane.Length, 0, 1);
            int lanes = 0, pressured = 0, clear = 0, longest = 0, shortest = int.MaxValue;
            int oncoming = 0;
            bool insideBlocked = false;
            foreach (int id in Network.Outgoing[lane.From])
            {
                var other = Network.Lanes[id];
                if (other.Road != lane.Road || other.To != lane.To) continue;
                float at = fraction * other.Length;
                int queue = 0, moving = 0;
                bool paired = false;
                float last = float.NegativeInfinity;
                var cars = occupancy[id];
                int first = Ahead(id, at - 120);
                for (int i = first; i < cars.Count && i < first + 32; i++)
                {
                    var car = cars[i];
                    float here = Station(car, id);
                    if (here > at + 15) break;
                    if (car.InJunction || car.Displaced || car.Decision == "Arrived") continue;
                    if (car.Speed < 2) queue++;
                    else moving++;
                    if (here - last < 18) paired = true;
                    last = here;
                }
                foreach (var body in obstructions[id])
                    if (!body.IsPlayer && body.End >= at - 120 && body.Start <= at + 15 &&
                        body.Speed < 2) queue++;
                if (other.Side == 0 && queue >= 2 && paired) insideBlocked = true;
                if (queue == 0 && moving == 0) clear++;
                if (queue > 0 || paired) pressured++;
                longest = Math.Max(longest, queue);
                shortest = Math.Min(shortest, queue);
                lanes++;
            }

            var constraint = Network.Constraints(laneId, station);
            bool opposing = false;
            if (constraint.Opposing)
            {
                foreach (int id in Network.Outgoing[lane.To])
                {
                    var other = Network.Lanes[id];
                    if (other.Road != lane.Road || other.To != lane.From || other.Side != 0) continue;
                    float at = (1 - fraction) * other.Length;
                    var cars = occupancy[id];
                    oncoming = Math.Max(0, Ahead(id, at + 120) - Ahead(id, at - 45));
                    opposing = !insideBlocked && oncoming == 0;
                    break;
                }
            }
            bool shoulder = constraint.Shoulder >= 2.3f && !constraint.Guarded;
            return new ApproachSurvey(lanes, pressured, clear, longest, shortest, oncoming, shoulder, opposing);
        }
    }
}
