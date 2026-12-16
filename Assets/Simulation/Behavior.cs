using System;

namespace Commute.Simulation
{
    public static class DriverPowers
    {
        public static void Register(GodDirector d)
        {
            d.Register(new Preference("pace", "Lane pace", 9, 320, .59f, Mode.Pace));
            d.Register(new Preference("hesitate", "Hesitation", 5, 220, .46f, Mode.Hesitate));
            d.Register(new Preference("gap", "Cautious gap", 6, 240, .38f, Mode.Gap));
            d.Register(new Preference("cut-in", "Cut-in incentive", 8, 400, .46f, Mode.Change));
            d.Register(new Preference("yield", "Merge yielding", 8, 280, .57f, Mode.Yield));
        }

        private enum Mode { Pace, Hesitate, Gap, Change, Yield }

        private sealed class Preference : DirectorPower
        {
            private readonly Mode mode;
            internal Preference(string id, string name, int cost, int cooldown, float chance, Mode behavior)
                : base(id, name, "vehicle", cost, cooldown, chance) => mode = behavior;

            private static bool RecentChange(DirectorContext c) =>
                c.PreviousLane >= 0 && c.Tick - c.ChangedAt < 100;

            public override float Fit(DirectorContext c) =>
                mode == Mode.Pace && RecentChange(c) ? 1.65f : mode == Mode.Yield ? .85f : 1;

            private static bool Valid(Driver car, int lane) =>
                car.Kind == VehicleKind.Car && car.Character == null &&
                car.Lane == lane && car.PreviousLane < 0 && !car.InJunction && !car.Displaced &&
                !car.SurfaceCommitted && car.Decision != "Arrived";

            // The occupancy index also contains cars straddling two lanes. Only target
            // a settled driver with enough road left to react before a junction.
            private static Driver Find(DirectorContext c, int lane, float start, Mode behavior)
            {
                var road = c.Traffic.Network.Lanes[lane];
                var cars = c.Traffic.OnLane(lane);
                for (int i = 0; i < cars.Count; i++)
                {
                    var car = cars[i];
                    if (!Valid(car, lane) || car.Along < start || car.Along > start + 260 ||
                        road.Length - car.Along < Math.Max(14, car.Speed * 1.5f)) continue;
                    if (behavior == Mode.Change && (car.Along <= 20 || road.Length - car.Along < 65 ||
                        c.Traffic.Tick - car.ChangeTick <= 42 || car.Speed < 3)) continue;
                    if (behavior == Mode.Gap && (i + 1 >= cars.Count ||
                        !Valid(cars[i + 1], lane) || cars[i + 1].Along - car.Along > 70)) continue;
                    if (behavior == Mode.Yield && road.Length - car.Along > 200) continue;
                    return car;
                }
                return null;
            }

            public override Intervention Propose(DirectorContext c, out string blocker)
            {
                var net = c.Traffic.Network;
                blocker = "No settled driver ahead";
                if ((uint)c.Lane >= (uint)net.Lanes.Length) return null;
                var here = net.Lanes[c.Lane];
                float margin = Math.Max(18, c.Speed * 1.8f);
                Driver driver = null, former = null;
                int destination = -1;
                if (mode == Mode.Change)
                {
                    blocker = "No adjacent driver with room to change";
                    if (here.Auxiliary) return null;
                    destination = c.Lane;
                    var position = here.At(c.Along, out _);
                    foreach (int adjacent in net.LaneChanges[c.Lane])
                    {
                        float start = net.Lanes[adjacent].Project(position, out _) + Math.Max(35, c.Speed * 2.5f);
                        driver = Find(c, adjacent, start, mode);
                        if (driver != null) break;
                    }
                }
                else
                {
                    if (mode == Mode.Yield) blocker = "No occupied merge approach";
                    float distance = -c.Along;
                    int lastRoad = -1;
                    for (int i = 0; i <= Math.Min(6, c.Ahead.Length); i++)
                    {
                        int id = i == 0 ? c.Lane : c.Ahead[i - 1];
                        var lane = net.Lanes[id];
                        if (lane.Road == lastRoad) continue;
                        lastRoad = lane.Road;
                        if (distance > (mode == Mode.Yield ? 650 : 300)) break;
                        if (mode != Mode.Yield || net.Controls[lane.To] == Control.Merge && !net.FreewayDiverge[lane.To])
                            driver = Find(c, id, Math.Max(0, margin - distance), mode);
                        if (driver != null) break;
                        distance += lane.Length;
                    }
                    if (mode == Mode.Pace && driver?.Lane == c.Lane && RecentChange(c))
                    {
                        var previous = net.Lanes[c.PreviousLane];
                        float start = previous.Project(here.At(c.Along, out _), out _) + margin;
                        former = Find(c, previous.Id, start, mode);
                    }
                }
                if (driver == null) return null;
                if (c.Corridor.TryArrival(driver.Lane, driver.Along, out var band))
                {
                    // Reject distant preferences which cannot affect the approaching driver.
                    float reach = mode == Mode.Hesitate ? 4 : 9 + c.Severity * 5;
                    if (band.Fast > reach || band.Likely > reach * 1.8f)
                    {
                        blocker = "Driver will leave before encounter";
                        return null;
                    }
                }
                blocker = null;
                return Modify(c, driver, former, destination);
            }

            private Intervention Modify(DirectorContext c, Driver car, Driver former, int destination)
            {
                int lane = car.Lane, generation = car.TripGeneration, start = c.Tick;
                int previous = former?.Lane ?? -1, formerTrip = former?.TripGeneration ?? -1;
                float severity = c.Severity;
                int duration = mode == Mode.Hesitate ? 80 : mode == Mode.Change
                    ? 90 + (int)(severity * 95) : 105 + (int)(severity * 165);
                string detail = $"road {c.Traffic.Network.Lanes[lane].Road}, lane {lane}";
                if (former != null) detail += $", old lane {previous} NPC #{former.Id} recovers";
                if (destination >= 0) detail += $" toward lane {destination} if clear";

                void Restore()
                {
                    car.Pace = 1;
                    car.ExtraHeadway = car.LaneIncentive = 0;
                    car.IncentiveLane = -1;
                    if (former != null) former.Pace = 1;
                }

                EffectState Advance(DirectorContext frame)
                {
                    if (!Valid(car, lane) || car.TripGeneration != generation) return EffectState.Finished;
                    int age = frame.Tick - start;
                    float ramp = Math.Min(1, Math.Min(age + 1, duration - age) / 20f);
                    float weight = severity * ramp;
                    switch (mode)
                    {
                        case Mode.Pace:
                            car.Pace = 1 - .22f * weight;
                            if (former != null)
                                former.Pace = Valid(former, previous) && former.TripGeneration == formerTrip
                                    ? 1 + .08f * weight : 1;
                            break;
                        case Mode.Hesitate:
                            car.Pace = 1 - .27f * weight;
                            car.ExtraHeadway = .25f * weight;
                            break;
                        case Mode.Gap:
                            car.ExtraHeadway = .65f * weight;
                            break;
                        case Mode.Change:
                            if (frame.Lane != destination) return EffectState.Finished;
                            // Only the optional preference threshold changes. Traffic still owns
                            // all front/rear gap checks, mandatory exit choice and trajectories.
                            car.IncentiveLane = destination;
                            car.LaneIncentive = .65f * weight;
                            break;
                        case Mode.Yield:
                            car.Pace = 1 - .17f * weight;
                            car.ExtraHeadway = .48f * weight;
                            break;
                    }
                    return EffectState.Active;
                }

                var effect = new Intervention($"NPC #{car.Id}", detail, duration, Advance, Restore)
                    { TargetLane = lane, TargetAlong = car.Along };
                effect.Advance = frame =>
                {
                    effect.TargetAlong = car.Along;
                    return Advance(frame);
                };
                return effect;
            }
        }
    }
}
