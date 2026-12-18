using System;
using System.Numerics;

namespace Commute.Simulation
{
    public static class IncidentPowers
    {
        public static void Register(GodDirector director)
        {
            director.Register(new RoadEvent(false));
            director.Register(new RoadEvent(true));
        }

        private sealed class RoadEvent : DirectorPower
        {
            private readonly bool rolling;
            public RoadEvent(bool rolling) : base(rolling ? "restriction" : "stall",
                rolling ? "Rolling lane restriction" : "Stalled vehicle", "vehicle",
                rolling ? 12 : 16, rolling ? 600 : 800, rolling ? .55f : .42f) => this.rolling = rolling;

            public override float Fit(DirectorContext c) => 1.65f;

            public override Intervention Propose(DirectorContext c, out string blocker) =>
                c.Traffic.ProposeIncident(c, rolling, out blocker);
        }
    }

    public sealed partial class Traffic
    {
        // An existing, fully simulated car anchors the event. Normal occupancy, route
        // costs, speed observations and leader following see the physical slowdown.
        private sealed class RoadHold
        {
            public Driver Car;
            public int Lane, Generation, Bypass;
            public bool Express;
            public float Limit;
            public bool Settled;
            public bool Valid => Car.Lane == Lane && !Car.Displaced && !Car.InJunction &&
                !Car.SurfaceCommitted && Car.PreviousLane < 0 && Car.TripGeneration == Generation &&
                Car.Decision != "Arrived";
        }

        private RoadHold roadHold;
        private const float IncidentBraking = 2.4f;

        private bool IncidentHold(Driver car) =>
            roadHold != null && roadHold.Car == car && roadHold.Valid;

        public bool Stalled(Driver car) => IncidentHold(car) && roadHold.Limit == 0 && car.Speed < .1f;

        public (bool left, bool right) Flashers(Driver car)
        {
            if (Tick % 14 >= 7) return (false, false);
            if (Stalled(car)) return (true, true);
            return (car.Indicator < 0, car.Indicator > 0);
        }

        private bool StallAhead(Driver car, Lane lane)
        {
            if (roadHold == null || !lane.Freeway || roadHold.Lane != lane.Id ||
                roadHold.Car == car || !Stalled(roadHold.Car)) return false;
            float distance = roadHold.Car.Along - car.Along;
            return distance > 0 && distance < Math.Clamp(4 * car.Speed + 30, 55, 135);
        }

        // Prevent voluntary moves into a stall queue or rolling restriction. Committed
        // movements and required exit maneuvers retain their normal gap checks.
        private bool IncidentRestricts(int lane, float along) =>
            roadHold != null && roadHold.Lane == lane && roadHold.Valid &&
            (roadHold.Limit > 0 || Network.Lanes[lane].Freeway && Stalled(roadHold.Car)) &&
            along >= roadHold.Car.Along - 70 && along <= roadHold.Car.Along + 15;

        private float IncidentAcceleration(Driver car, float acceleration)
        {
            if (car == waitingDriver)
            {
                // Only defer positive throttle. Preserve every ordinary brake,
                // clearance and junction decision. Never arrest a moving driver.
                delayedLaunch = launchTicks > 0 && acceleration > 0 && CanDelayLaunch(car, Network.Lanes[car.Lane]);
                if (delayedLaunch) { launchTicks--; return 0; }
            }
            if (!IncidentHold(car)) return acceleration;
            float ceiling = Math.Max(-IncidentBraking, (roadHold.Limit - car.Speed) / Dt);
            if (ceiling >= acceleration) return acceleration;
            car.BrakeReason = roadHold.Limit > 0 ? "Rolling restriction" : "Stall";
            return ceiling;
        }

        private bool BypassOpen(int id)
        {
            var lane = Network.Lanes[id];
            if (lane.Auxiliary || lane.LeftPocket || lane.ChicaneCenter >= 0 ||
                BlockedJunctions.Contains(lane.To) || Count(id) * 10 + 20 > lane.Length) return false;
            foreach (var car in occupancy[id])
                if (car.StoppedTicks > 20 && Station(car, id) < 25) return false;
            foreach (var item in obstructions[id])
                if (!item.IsPlayer && item.Speed < 1) return false;
            return true;
        }

        internal Intervention ProposeIncident(DirectorContext c, bool rolling, out string blocker)
        {
            blocker = "Need a moving vehicle, braking room and a legal bypass";
            if (roadHold != null || (uint)c.Lane >= (uint)Network.Lanes.Length) return null;
            float sight = 25 + 1.5f * c.Speed + c.Speed * c.Speed / 8;
            float distance = -c.Along;
            int lastRoad = -1;
            RoadHold best = null;
            Driver staged = null;
            float bestScore = float.NegativeInfinity;
            ApproachSurvey selected = default;
            foreach (int id in c.Ahead)
            {
                var lane = Network.Lanes[id];
                if (lane.Road == lastRoad) continue;
                lastRoad = lane.Road;
                float approach = distance;
                distance += lane.Length;
                if (approach > 900) break;
                if (lane.Auxiliary || lane.LeftPocket || lane.ChicaneCenter >= 0 ||
                    lane.Class == RoadClass.Ramp || BlockedJunctions.Contains(lane.To)) continue;
                int bypass = -1;
                foreach (int other in Network.LaneChanges[id])
                    if (BypassOpen(other)) { bypass = other; break; }
                bool express = Network.IsBreakwater && lane.Road == Network.Trips.ExpressRoad;
                // A barrier is never a bypass. Only an existing moving car
                // ahead of a committed player can hold the one-lane road.
                if (express && (id != c.Lane || !c.Corridor.Confirmed || c.Along < 80)) continue;
                if (bypass < 0 && !express) continue;

                // Evaluate a provisional car through the same bypass, rail,
                // spillback, braking and arrival tests. Live drivers win ties.
                var cars = occupancy[id];
                float first = Math.Max(60, sight - approach);
                int samples = express || VisibilityCenter == null || best != null ? 0 :
                    Math.Max(0, (int)((Math.Min(lane.Length - 55, 1050 - approach) - first) / 25) + 1);
                for (int i = 0; i < cars.Count + samples; i++)
                {
                    bool proposed = i >= cars.Count;
                    if (proposed && best != null) break;
                    var car = proposed ? Candidate(lane, first + 25 * (i - cars.Count), Math.Min(16, lane.Speed * .72f)) : cars[i];
                    if (car == null || car.Lane != id || car.Speed < 4 || car.Along < 60 || car.Kind != VehicleKind.Car ||
                        car.Character != null ||
                        approach + car.Along < sight || car.Along + approach > 1050) continue;
                    float braking = car.Speed * car.Speed / (2 * IncidentBraking);
                    if (RailExclusion(id, car.Along, braking + (rolling ? 65 : 0))) continue;
                    if (lane.Length - car.Along < braking + 45 + (rolling ? 25 : 0)) continue;
                    float at = car.Along - 30;
                    var location = lane.At(at, out var heading);
                    if (!express)
                    {
                        var alternate = Network.Lanes[bypass];
                        float projected = alternate.Project(location, out var parallel);
                        alternate.At(projected, out var otherHeading);
                        if (Vector3.Dot(heading, otherHeading) < .98f ||
                            Vector3.DistanceSquared(location, parallel) > lane.Width * lane.Width * 1.21f) continue;
                    }
                    var hold = new RoadHold { Car = car, Lane = id, Generation = car.TripGeneration,
                        Express = express, Bypass = bypass, Limit = rolling ? 3 - c.Severity : 0 };
                    if (!hold.Valid || Spillback(hold)) continue;
                    // Price arrival at the stopped position, including the traffic already
                    // ahead. A nearer slow player may be a worse target than a fast approach.
                    if (!c.Corridor.TryArrival(id, car.Along + braking, out var eta)) continue;
                    float brakingTime = (car.Speed - hold.Limit) / IncidentBraking;
                    float lead = eta.Likely - brakingTime;
                    // Leave enough useful hold after the driver actually gets
                    // there. A slow approach or a queue can consume most of a
                    // short restriction before the driver reaches this lane.
                    float holdSeconds = 4 + 14 * c.Severity * c.Severity;
                    if (express) holdSeconds = Math.Min(holdSeconds,8);
                    if (lead < -2 || lead > (Network.Trips == null ? 9 + 10 * c.Severity : holdSeconds * .58f)) continue;
                    float constraint = Network.Constraints(id, car.Along + braking).Constraint;
                    // Prefer the player's line and a moving flow alongside it.
                    // A passing gap is still a legitimate way out.
                    float stop = car.Along + braking;
                    int passing = 0;
                    if (!express) foreach (var other in occupancy[bypass])
                    {
                        float predicted = Station(other, bypass) + other.Speed * eta.Likely;
                        if (other.Speed > 3 && Math.Abs(predicted - stop) < 75) ++passing;
                    }
                    var formation = SurveyApproach(id, stop);
                    float score = 6 * constraint + Math.Min(3, passing) + (id == c.Lane ? 3 : 0)
                        + 4 * formation.Pressure - (formation.ClearLanes > 0 ? 2 : 0)
                        - Math.Abs(lead - 4) - .2f * Math.Max(0, eta.Late - eta.Likely);
                    if (staged == null && score <= bestScore) continue;
                    staged = proposed ? car : null;
                    bestScore = score;
                    selected = formation;
                    best = hold;
                }
            }
            if (best == null) return null;
            var action = ScheduleHold(best, c.Severity);
            // An open passing lane is legal and remains open. Discount the
            // likely bypass when comparing this with an upcoming signal.
            action.Priority = selected.Pressure - (selected.ClearLanes > 0 ? 1 : 0) - (staged != null ? .6f : 0);
            action.ObjectiveNode = Network.Lanes[best.Lane].To;
            if (staged != null) action = Deploy(staged, action);
            blocker = action == null ? "No hidden population slot" : null;
            return action;
        }

        private bool Spillback(RoadHold hold)
        {
            int queued = 0;
            foreach (var car in occupancy[hold.Lane])
            {
                float at = Station(car, hold.Lane);
                if (car == hold.Car || at >= hold.Car.Along || car.Speed >= 1) continue;
                if (at < 25 || ++queued >= 7) return true;
            }
            return false;
        }

        private Intervention ScheduleHold(RoadHold hold, float severity)
        {
            var lane = Network.Lanes[hold.Lane];
            var car = hold.Car;
            int holdTicks = (int)((4 + 14 * severity * severity) / Dt);
            if (hold.Express) holdTicks = Math.Min(holdTicks,(int)(8 / Dt));
            int ticks = (int)Math.Ceiling((car.Speed - hold.Limit) / IncidentBraking / Dt) + holdTicks + 20;
            int settledAt = -1, lost = 0;
            string detail = hold.Express ? $"Spine Express lane {hold.Lane}, bounded hold" :
                $"road {lane.Road}, lane {hold.Lane}, bypass {hold.Bypass}";
            Intervention effect = null;
            EffectState Advance(DirectorContext context)
            {
                string reason = !hold.Valid ? "actor changed" : !hold.Express && !BypassOpen(hold.Bypass) ? "bypass blocked" :
                    hold.Express && (BlockedJunctions.Contains(lane.To) || lane.Length - car.Along < 100) ? "express discharge" :
                    Spillback(hold) ? "spillback" : lane.Length - car.Along < 40 ? "junction clearance" :
                    RailExclusion(hold.Lane, car.Along, 12) ? "rail clearance" : null;
                if (reason != null)
                {
                    effect.Detail = detail + ", releasing for " + reason;
                    return EffectState.Finished;
                }
                bool relevant = context.Corridor.Confirmed && context.Corridor.Contains(hold.Lane);
                lost = relevant ? 0 : lost + 1;
                if (lost > (context.Corridor.Confirmed ? 20 : 60))
                {
                    effect.Detail = detail + ", left predicted corridor";
                    return EffectState.Finished;
                }
                if (relevant && !context.Corridor.TryArrival(hold.Lane, Math.Min(lane.Length, car.Along + 20), out _))
                {
                    effect.Detail = detail + ", player passed";
                    return EffectState.Finished;
                }
                if (hold.Settled && Tick - settledAt >= holdTicks)
                {
                    effect.Detail = detail + ", hold elapsed";
                    return EffectState.Finished;
                }
                roadHold = hold;
                effect.TargetAlong = car.Along;
                if (!hold.Settled && car.Speed <= hold.Limit + .05f)
                {
                    hold.Settled = true;
                    settledAt = Tick;
                    effect.Detail = detail + (hold.Limit > 0 ? ", rolling restriction" : ", stalled");
                }
                return EffectState.Active;
            }
            effect = new Intervention($"NPC #{car.Id}", detail + ", slowing", ticks, Advance,
                () => { if (roadHold == hold) roadHold = null; })
            {
                TargetLane = hold.Lane, TargetAlong = car.Along, Effective = () => hold.Settled
            };
            return effect;
        }
    }
}
