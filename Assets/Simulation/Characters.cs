using System;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class CharacterPower : DirectorPower
    {
        private readonly NamedDriver profile;
        public CharacterPower(NamedDriver driver) :
            base(driver.Id, $"{driver.Name} / {driver.Plate}", "character",
                driver.Cost, driver.Cooldown, driver.Chance) => profile = driver;
        public override Intervention Propose(DirectorContext c, out string blocker) =>
            c.Traffic.ProposeCharacter(profile, c, out blocker);
    }

    public sealed partial class Traffic
    {
        public int CharacterEncounters { get; private set; }
        public string LastEncounter { get; private set; } = "";
        public Action<string> FleetEvent;

        private bool NaturalDriver(Driver driver)
        {
            if (!Fleet.Characters) return false;
            double choice = fleetRandom.NextDouble();
            foreach (var profile in Roster.Ordinary)
            {
                choice -= profile.NaturalChance;
                if (choice >= 0) continue;
                if (!Available(profile)) return false;
                Identify(driver, profile);
                return true;
            }
            return false;
        }

        private bool Challenged(Driver car, Lane lane)
        {
            foreach (int id in Network.LaneChanges[lane.Id])
            {
                foreach (var competitor in occupancy[id])
                {
                    if (competitor == car || competitor.ObservedSpeed < car.Speed - 1) continue;
                    if (Math.Abs(competitor.ObservedAlong - car.Along) < 13) return true;
                }
                foreach (var body in obstructions[id])
                    if (body.IsPlayer && body.End > car.Along - 17 && body.Start < car.Along + 10) return true;
            }
            return false;
        }

        private float Personality(Driver car, Lane lane, float desired)
        {
            var profile = car.Character;
            if (VisibilityCenter is Vector3 eye)
            {
                float distance = Vector3.DistanceSquared(lane.At(car.Along, out _), eye);
                if (distance < 100 * 100 && !car.Encountered)
                {
                    car.Encountered = true;
                    CharacterEncounters++;
                    LastEncounter = $"{profile.Name} / {profile.Plate} on lane {lane.Id}";
                    FleetEvent?.Invoke($"Encounter t={Tick} {LastEncounter}");
                }
                if (distance > 180 * 180) car.Encountered = false;
            }

            float left = lane.Length - car.Along;
            int phase = Tick + 37 * car.Id;
            car.Indicator = 0;
            car.Revving = false;
            if (!car.Splitting) car.Maneuver = "";
            bool signal = Network.Controls[lane.To] == Control.Signal;
            bool stopped = signal && left < StopSetback(lane) + 3 && car.Speed < .3f && !car.SurfaceCommitted;
            switch (profile.Style)
            {
                case DrivingStyle.Competitive:
                    if (Challenged(car, lane)) car.ChallengeUntil = Tick + 55;
                    if (Tick < car.ChallengeUntil)
                    {
                        car.Maneuver = "Contesting overtake";
                        desired *= 1.24f;
                    }
                    break;
                case DrivingStyle.Cautious:
                    if (stopped && !Green(lane)) car.ReactionUntil = Tick + 28;
                    if (Tick < car.ReactionUntil)
                    {
                        car.Maneuver = "Checking both ways";
                        return 0;
                    }
                    if (left < 55 && car.Next >= 0)
                    {
                        lane.At(lane.Length, out var a);
                        Network.Lanes[car.Next].At(0, out var b);
                        if (Vector3.Dot(a, b) < .8f)
                        {
                            car.Maneuver = "Braking early";
                            desired *= .54f;
                        }
                    }
                    break;
                case DrivingStyle.Aggressive:
                    car.Revving = stopped && phase % 55 < 22;
                    car.Maneuver = car.Revving ? "Revving" : "Closing gap";
                    break;
                case DrivingStyle.Indecisive:
                    car.Indicator = phase % 150 < 75 ? 1 : -1;
                    if (car.PreviousLane >= 0)
                        car.Indicator = Math.Sign(Network.Lanes[car.PreviousLane].Side - lane.Side);
                    if (left < 70) desired *= .65f;
                    car.Maneuver = "Second thoughts";
                    break;
                case DrivingStyle.Distracted:
                    if (stopped && SignalFor(lane) == SignalAspect.Red)
                        car.ReactionUntil = Tick + 85;
                    if (stopped && Tick < car.ReactionUntil && Green(lane))
                    {
                        // The late start is deliberate. The ordinary amber
                        // stopping-distance decision still owns admission.
                        if (GreenRemaining(lane) > 1.25f)
                        {
                            car.ReactionUntil = Tick + 20;
                            car.Maneuver = "Missed the green";
                            return 0;
                        }
                        car.ReactionUntil = 0;
                    }
                    desired *= .94f + .19f * MathF.Sin(phase * .026f);
                    break;
                case DrivingStyle.Rider:
                    car.Revving = car.Speed < .4f && phase % 43 < 17;
                    if (!car.Splitting && car.Revving) car.Maneuver = "Revving";
                    break;
            }
            return desired;
        }

        private float PersonalIncentive(Driver car, Lane lane, Lane target)
        {
            switch (car.Character.Style)
            {
                case DrivingStyle.Competitive: return Tick < car.ChallengeUntil ? .7f : .21f;
                case DrivingStyle.Aggressive: return .26f;
                case DrivingStyle.Rider: return .33f;
                case DrivingStyle.Cautious: return -1.8f;
                case DrivingStyle.Indecisive:
                    return Math.Sign(target.Side - lane.Side) == -car.Indicator ? .66f : -.6f;
                default: return 0;
            }
        }

        private bool OutOfSight(Driver actor)
        {
            if (actor == null) return true;
            if (actor.Displaced || actor.Splitting || actor.InJunction || actor.PreviousLane >= 0 ||
                actor.SurfaceCommitted || actor.Decision == "Arrived" || VisibilityCenter is not Vector3 center ||
                RailExclusion(actor.Lane, actor.Along, 25)) return false;
            var lane = Network.Lanes[actor.Lane];
            return lane.Length - actor.Along > 70 &&
                Vector3.DistanceSquared(lane.At(actor.Along, out _), center) > RetirementRange * RetirementRange;
        }

        internal Intervention ProposeCharacter(NamedDriver profile, DirectorContext c, out string blocker)
        {
            blocker = "No unobserved, connected approach";
            if (!Fleet.Enabled || !Fleet.Characters || !profile.Deployable ||
                profile.Kind == VehicleKind.Bike && !Fleet.Motorcycles ||
                profile.Id == "kevin" && Fleet.KevinParked || !c.Corridor.Confirmed) return null;
            var actor = Character(profile.Id);
            if (!OutOfSight(actor)) return Reroute(actor, c, out blocker);

            foreach (var leg in c.Corridor.Legs)
            {
                var lane = Network.Lanes[leg.EntryLane];
                if (lane.Length < 85 || Network.LegalMovements[lane.Id].Length == 0) continue;
                // Start on a feeder rather than materializing directly in the
                // player's lane. Pick a legal turn onto the projected corridor.
                foreach (int incoming in Network.Incoming[lane.From])
                {
                    var feeder = Network.Lanes[incoming];
                    if (feeder.From == lane.To || feeder.Length < 75 || !Network.AllowsMovement(incoming, lane.Id))
                        continue;
                    float along = Math.Max(15, feeder.Length - 190);
                    if (!SpawnClear(feeder, along) || !c.Corridor.TryArrival(lane.Id, 30, out var band) ||
                        band.Likely > 95 || band.Late < (feeder.Length - along) / feeder.Speed) continue;
                    blocker = null;
                    return CharacterAction(profile, actor, feeder, along, lane, true);
                }
            }
            return null;
        }

        private Intervention Reroute(Driver actor, DirectorContext c, out string blocker)
        {
            blocker = "Character already active without a legal intercept";
            if (actor.Displaced || actor.Splitting || actor.InJunction || actor.SurfaceCommitted ||
                actor.PreviousLane >= 0 || actor.Decision == "Arrived") return null;
            var lane = Network.Lanes[actor.Lane];
            float left = lane.Length - actor.Along;
            if (left < 75) return null;
            foreach (var leg in c.Corridor.Legs)
            {
                var target = Network.Lanes[leg.EntryLane];
                if (target.From != lane.To || target.To == lane.From || !Network.AllowsMovement(lane.Id, target.Id) ||
                    !c.Corridor.TryArrival(target.Id, 30, out var arrival) ||
                    arrival.Late < left / lane.Speed || arrival.Likely > left / Math.Max(3, actor.Speed) + 30)
                    continue;
                blocker = null;
                return CharacterAction(actor.Character, actor, lane, actor.Along, target, false);
            }
            return null;
        }

        private Intervention CharacterAction(NamedDriver profile, Driver actor, Lane lane, float along,
            Lane target, bool relocate)
        {
            bool started = false;
            EffectState Send(DirectorContext c)
            {
                if (started)
                {
                    if (actor.Displaced || actor.Decision == "Arrived" ||
                        actor.Lane != lane.Id && actor.Lane != target.Id) return EffectState.Finished;
                    return EffectState.Active;
                }
                if (relocate && (!OutOfSight(actor) || !SpawnClear(lane, along))) return EffectState.Failed;
                var route = new[] { target.Id };
                if (actor == null)
                {
                    if (!Available(profile) || !ReserveSlot()) return EffectState.Failed;
                    actor = NewVehicle(lane, along, target.To, route, profile.Kind);
                    Identify(actor, profile);
                }
                else
                {
                    if (relocate)
                    {
                        actor.Relocations++;
                        actor.Encountered = false;
                        occupancy[actor.Lane].Remove(actor);
                        actor.Lane = lane.Id;
                        actor.Along = actor.ObservedAlong = along;
                        actor.Speed = actor.ObservedSpeed = 0;
                        actor.WaitTicks = actor.StoppedTicks = actor.SurfaceStopTicks = 0;
                        actor.AmberUntil = actor.ReactionUntil = actor.ChallengeUntil = 0;
                        actor.BlockingId = -1;
                        occupancy[lane.Id].Insert(Ahead(lane.Id, along), actor);
                    }
                    actor.Destination = target.To;
                    actor.Route = route;
                    actor.RouteIndex = 0;
                    actor.Next = -1;
                    actor.TripGeneration++;
                }
                FleetEvent?.Invoke($"Deployment t={Tick} {profile.Id} #{actor.Id} to lane {target.Id}");
                started = true;
                return EffectState.Active;
            }
            return new Intervention(profile.Id, $"{(relocate ? "Deploy" : "Reroute")} via lane {lane.Id}",
                1900, Send, () => { })
            {
                TargetLane = target.Id, TargetAlong = 30,
                Effective = () => actor != null && actor.Encountered,
                Exposed = () => actor != null && actor.Encountered
            };
        }
    }
}
