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
                rolling ? 12 : 16, rolling ? 600 : 800, rolling ? .33f : .24f) => this.rolling = rolling;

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

        // Only prevent new voluntary moves into the rolling work zone. Committed
        // movements and required exit maneuvers retain their normal gap checks.
        private bool IncidentRestricts(int lane, float along) =>
            roadHold != null && roadHold.Limit > 0 && roadHold.Lane == lane && roadHold.Valid &&
            along >= roadHold.Car.Along - 70 && along <= roadHold.Car.Along + 15;

        private float IncidentAcceleration(Driver car, float acceleration)
        {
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
                if (bypass < 0) continue;

                foreach (var car in occupancy[id])
                {
                    if (car.Lane != id || car.Speed < 4 || car.Along < 60 ||
                        approach + car.Along < sight || car.Along + approach > 1050) continue;
                    float braking = car.Speed * car.Speed / (2 * IncidentBraking);
                    if (RailExclusion(id, car.Along, braking)) continue;
                    if (lane.Length - car.Along < braking + 45 + (rolling ? 25 : 0)) continue;
                    float at = car.Along - 30;
                    var location = lane.At(at, out var heading);
                    var alternate = Network.Lanes[bypass];
                    float projected = alternate.Project(location, out var parallel);
                    alternate.At(projected, out var otherHeading);
                    if (Vector3.Dot(heading, otherHeading) < .98f ||
                        Vector3.DistanceSquared(location, parallel) > lane.Width * lane.Width * 1.21f) continue;
                    var hold = new RoadHold { Car = car, Lane = id, Generation = car.TripGeneration,
                        Bypass = bypass, Limit = rolling ? 3 - c.Severity : 0 };
                    if (!hold.Valid || Spillback(hold)) continue;
                    blocker = null;
                    return ScheduleHold(hold, c.Severity);
                }
            }
            return null;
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
            int ticks = (int)Math.Ceiling(((car.Speed - hold.Limit) / IncidentBraking + 4 + 4 * severity) / Dt);
            string detail = $"road {lane.Road}, lane {hold.Lane}, bypass {hold.Bypass}";
            Intervention effect = null;
            EffectState Advance(DirectorContext context)
            {
                if (!hold.Valid || !BypassOpen(hold.Bypass) || Spillback(hold) ||
                    lane.Length - car.Along < 40)
                {
                    effect.Detail = detail + ", releasing for clearance";
                    return EffectState.Finished;
                }
                roadHold = hold;
                if (!hold.Settled && car.Speed <= hold.Limit + .05f)
                {
                    hold.Settled = true;
                    effect.Detail = detail + (hold.Limit > 0 ? ", rolling restriction" : ", stalled");
                }
                return EffectState.Active;
            }
            effect = new Intervention($"NPC #{car.Id}", detail + ", slowing", ticks, Advance,
                () => { if (roadHold == hold) roadHold = null; });
            return effect;
        }
    }
}
