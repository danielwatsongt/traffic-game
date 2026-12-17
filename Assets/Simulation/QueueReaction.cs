using System;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private int nextOpeningCheck;
        private Driver waitingDriver;
        private bool delayedLaunch;
        private int launchTicks;

        // The first positive throttle normally commits the lead vehicle at
        // the stop line. Reserve only in the last few ticks before the opening,
        // then decide from the actual signal and clearance on the launch tick.
        private bool AboutToOpen(Lane lane)
        {
            var green = UsableGreen(lane, -1, signalShift[lane.To]);
            int wait = green.start - SignalPhase(lane.To);
            if (wait < 0) wait += SignalCycle(lane.To);
            return wait > 0 && wait <= 7;
        }

        // A bounded extra edge for a stationary player waiting in a real queue.
        // It only checks their own lane. Other powers do not get another roll.
        public bool QueueOpening(DirectorContext c)
        {
            if (Tick < nextOpeningCheck || !c.Corridor.Confirmed || c.Lane < 0) return false;
            nextOpeningCheck = Tick + 5;
            if (OpeningDriver(c, out _) == null) return false;
            nextOpeningCheck = Tick + 100;
            return true;
        }

        private Driver OpeningDriver(DirectorContext c, out ApproachSurvey formation)
        {
            formation = default;
            if (waitingDriver != null || roadHold != null || !c.Corridor.Confirmed || c.Lane < 0) return null;
            var lane = Network.Lanes[c.Lane];
            float left = lane.Length - c.Along;
            if (left > 135 || Network.Controls[lane.To] != Control.Signal ||
                !IsSurfaceJunction(lane) || BreakLane(lane.Id) || Count(lane.Id) < 2) return null;
            float green = GreenRemaining(lane);
            if (green < 1.5f)
            {
                if (!AboutToOpen(lane)) return null;
                var upcoming = UsableGreen(lane, -1, signalShift[lane.To]);
                green = (upcoming.end - upcoming.start) * Dt;
            }
            if (Station(occupancy[lane.Id][0], lane.Id) < 18) return null;

            formation = SurveyApproach(lane.Id, lane.Length);
            if (!formation.HasFormation) return null;
            // Target only the discharge near the last usable green. A queue
            // which clears well inside the phase absorbs a brief reaction.
            float traverse = left / Math.Max(5, Math.Max(c.Speed, lane.Speed * .75f));
            float depart = Math.Max(traverse, formation.FastestQueue * 1.8f);
            if (green > depart + 5 || green < traverse - 2) return null;

            float margin = 5 + c.Speed * 1.5f + c.Speed * c.Speed / 8;
            var cars = occupancy[lane.Id];
            for (int i = cars.Count - 1; i >= 0; i--)
            {
                var car = cars[i];
                float along = Station(car, lane.Id);
                if (along < c.Along + margin || lane.Length - along > 55) break;
                if (car.StoppedTicks < 4 || !CanDelayLaunch(car, lane, true)) continue;
                // A moving leader that opens space offers a short reaction
                // window. A still-blocked follower is not an intervention.
                Leader(car, lane.Id, out float gap, out float speed);
                if (gap >= 6 || gap >= 1.8f && speed >= 1) return car;
            }
            return null;
        }

        private bool CanDelayLaunch(Driver car, Lane lane, bool preparing = false) =>
            car.Lane == lane.Id && car.Kind == VehicleKind.Car && car.Character == null &&
            !car.Displaced && !car.InJunction && !car.SurfaceCommitted && car.PreviousLane < 0 &&
            car.Decision != "Arrived" && car.Next >= 0 && car.Speed < .25f &&
            car.Along >= 25 && lane.Length - car.Along >= StopSetback(lane) - .01f &&
            !BlockedJunctions.Contains(lane.To) && DownstreamClear(car.Next) &&
            !RailExclusion(lane.Id, car.Along, 12) && !SplitReserved(lane.Id, car.Along, 10) &&
            (Green(lane) ? CanEnter(car, lane) : preparing && AboutToOpen(lane));

        internal Intervention ProposeQueueReaction(DirectorContext c)
        {
            var car = OpeningDriver(c, out var formation);
            if (car == null) return null;
            var lane = Network.Lanes[car.Lane];
            int generation = car.TripGeneration;
            int ticks = 8 + (int)(12 * c.Severity);
            var effect = new Intervention($"NPC #{car.Id}", $"Late launch at {lane.To} {formation}", ticks,
                frame =>
                {
                    if (frame.Lane != lane.Id || frame.Along >= car.Along ||
                        car.TripGeneration != generation || !CanDelayLaunch(car, lane, !delayedLaunch))
                        return EffectState.Finished;
                    if (waitingDriver == null) launchTicks = ticks;
                    waitingDriver = car;
                    return delayedLaunch ? EffectState.Active : EffectState.Pending;
                },
                () => { waitingDriver = null; delayedLaunch = false; launchTicks = 0; })
            {
                TargetLane = lane.Id, TargetAlong = car.Along, ObjectiveNode = lane.To,
                Timeout = 10, Priority = 2 + formation.Pressure, QueueReaction = true,
                Effective = () => delayedLaunch
            };
            return effect;
        }
    }
}
