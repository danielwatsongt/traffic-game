using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class City
    {
        public static bool PastureOpening(Street street, int segment)
        {
            float fraction = (float)segment / (street.Pavement.Length - 1);
            return fraction > .76f && fraction < .81f;
        }

        public bool TunnelRange(Street street, out int first, out int last)
        {
            first = last = -1;
            if (!IsBreakwater || street.Pavement == null) return false;
            // Shared authoring ports from the saddle terrace and cliff face.
            var a = Nodes[street.From];
            var b = Nodes[street.To];
            bool saddle = street.Name == "Saddle" && a.Z == 3230 && b.Z == 4540;
            bool vista = street.Name == "Vista" && a.Z == 2540 && b.Z == 3600;
            if (!saddle && !vista) return false;
            first = saddle ? 10 : 20;
            last = saddle ? street.Pavement.Length - 11 : Math.Min(street.Pavement.Length - 10, first + 122);
            return last > first;
        }

        // One source for generated side rails and the physical targeting survey.
        public bool SideBarrier(Street street, int segment)
        {
            if (!street.Elevated && !(IsFreewayRevolution &&
                (street.Freeway || street.Class == RoadClass.Ramp))) return false;
            if (StreetWorks?[street] == StreetTreatment.FarmFence && PastureOpening(street, segment)) return false;
            var a = street.Pavement[segment];
            var b = street.Pavement[segment + 1];
            if (IsFreewayRevolution && street.Class == RoadClass.Ramp &&
                a.Y - GroundAt(a.X, a.Z) < GuardrailDrop && b.Y - GroundAt(b.X, b.Z) < GuardrailDrop) return false;
            if (Rail != null)
                foreach (var x in Rail.Crossings)
                    if (Streets[x.Road] == street &&
                        System.Numerics.Vector3.Distance((a + b) * .5f, x.Position) < x.HalfWidth + 6) return false;
            return true;
        }
    }

    // A roadside treatment is evidence about likely escapes, never an exclusion zone.
    public readonly struct RoadConstraint
    {
        public readonly StreetTreatment Treatment;
        public readonly City.District District;
        public readonly int Lanes, Storage, Exits;
        public readonly float Shoulder, Grade;
        public readonly bool Guarded, Opposing;
        internal RoadConstraint(City city, RoadNetwork graph, Lane lane, float at)
        {
            var road = city.Streets[lane.Road];
            var point = lane.At(at, out var forward);
            Grade = forward.Y;
            District = city.LandUse(point.X, point.Z);
            Treatment = city.StreetWorks?[road] ?? StreetTreatment.None;
            int i = Array.BinarySearch(lane.Distances, at);
            int segment = Math.Clamp(i < 0 ? ~i - 1 : i, 0, road.Pavement.Length - 2);
            if (lane.From != road.From) segment = road.Pavement.Length - 2 - segment;
            Guarded = city.SideBarrier(road, segment) ||
                city.TunnelRange(road, out int first, out int last) && segment >= first && segment < last;
            Shoulder = road.HasParking ? 2.75f : road.Shoulder;
            Opposing = !road.OneWay && !road.Shared && road.Class != RoadClass.Freeway;
            Lanes = road.Lanes;
            Storage = (int)(lane.Length / 7);
            Exits = 0;
            foreach (var id in graph.Outgoing[lane.To])
                if (graph.Lanes[id].To != lane.From && graph.Lanes[id].Side == 0) Exits++;
        }

        public float Constraint
        {
            get
            {
                float edge = Guarded || Treatment is StreetTreatment.Narrows or StreetTreatment.CreekBridge ? 1 :
                    Treatment is StreetTreatment.RidgeCut or StreetTreatment.RidgeLedge or
                    StreetTreatment.CreeksideCut or StreetTreatment.Downtown ? .85f :
                    Treatment != StreetTreatment.None ? .62f : District == City.District.Rural ? .05f : .28f;
                return Math.Clamp(edge + (Lanes == 1 ? .16f : 0) - (Opposing ? .1f : 0) -
                    (Shoulder > 2 ? .18f : 0) - Math.Max(0, Exits - 1) * .04f, 0, 1);
            }
        }
    }

    public sealed partial class RoadNetwork
    {
        private RoadConstraint[][] roadside;
        internal void BindConstraints(City city)
        {
            roadside = new RoadConstraint[Lanes.Length][];
            foreach (var lane in Lanes)
            {
                int count = Math.Max(1, (int)Math.Ceiling(lane.Length / 5));
                var sections = roadside[lane.Id] = new RoadConstraint[count];
                for (int j = 0; j < count; j++)
                    sections[j] = new RoadConstraint(city, this, lane, lane.Length * (j + .5f) / count);
            }
        }

        public RoadConstraint Constraints(int lane, float station)
        {
            if (roadside == null) return default;
            var sections = roadside[lane];
            return sections[Math.Clamp((int)(station * sections.Length / Math.Max(.1f, Lanes[lane].Length)),
                0, sections.Length - 1)];
        }
    }

    public readonly struct ArrivalBand
    {
        public readonly float Fast, Likely, Late;
        internal ArrivalBand(float fast, float likely, float late)
        {
            Fast = fast; Likely = Math.Max(fast, likely); Late = Math.Max(Likely, late);
        }
    }

    // Kept separate from reported GPS costs. Rebase remaining distance every tick,
    // but only replace the route when the underlying sensor recomputes its plan.
    public sealed class Corridor
    {
        private RoadNetwork graph;
        private TrafficSample sample;
        private readonly List<PlayerRouteLeg> legs = new(32);
        public IReadOnlyList<PlayerRouteLeg> Legs => legs;
        public bool Confirmed { get; internal set; }
        // Pending work may wait for the same directed approach. A predicted
        // lane must never become a physical observation or an activation.
        public bool TrackingGap { get; internal set; }
        public int LastConfirmedTick { get; private set; }
        public float ApproachSpeed { get; private set; }
        private float observedTravel;

        internal bool RetainApproach(DirectorContext c)
        {
            int ticks = c.Tick - LastConfirmedTick;
            if (graph == null || legs.Count == 0 || ticks <= 0 || ticks > 160 ||
                c.Traffic.WrongWayLane >= 0) return false;
            observedTravel += c.Speed * Traffic.Dt;
            // A long legal connector can occupy several seconds on an
            // interchange. Only bridge it when the last match was at its mouth.
            Lane connector = null;
            if (legs.Count > 1 && graph.Lanes[legs[0].EntryLane].Length - along < 8)
                connector = graph.Movement(legs[0].DepartureLane, legs[1].EntryLane);
            bool crossing = connector != null && observedTravel <= connector.Length + 12 && c.Speed > 2;
            foreach (var player in c.Traffic.PhysicalFootprints)
            {
                if (!player.IsPlayer) continue;
                // A different deck or a turn away invalidates the prediction.
                var direction = player.Velocity.LengthSquared() > 4 ?
                    Vector3.Normalize(player.Velocity) : player.Heading;
                if (crossing)
                {
                    float progress = connector.Project(player.Position, out var nearest);
                    connector.At(progress, out var tangent);
                    if (Math.Abs(player.Position.Y - nearest.Y) <= 2.4f &&
                        Vector3.DistanceSquared(player.Position, nearest) < 64 &&
                        Math.Abs(progress - observedTravel) < 16 && Vector3.Dot(tangent, direction) > .55f)
                        return true;
                }
                if (ticks > 100) return false;
                float origin = -along;
                for (int i = 0; i < legs.Count; ++i)
                {
                    var leg = legs[i];
                    var lane = graph.Lanes[leg.EntryLane];
                    float station = lane.Project(player.Position, out var point);
                    lane.At(station, out var heading);
                    var offset = player.Position - point;
                    float reach = lane.Width * (graph.Lanes[graph.OutsideLane[lane.Id]].Side + 1) + 3;
                    if (Math.Abs(offset.Y) < 2.4f && offset.LengthSquared() <= reach * reach &&
                        Math.Abs(origin + station - observedTravel) <= 20 + .25f * observedTravel &&
                        Vector3.Dot(heading, direction) > .55f) return true;
                    origin += lane.Length;
                    if (origin > observedTravel + 20 || i + 1 >= legs.Count) break;
                    origin += graph.Movement(leg.DepartureLane, legs[i + 1].EntryLane).Length;
                }
                return false;
            }
            // Sparse recorded observers have no body. Bound their grace period.
            return ticks <= 60 || crossing;
        }
        internal bool HasPlan { get; private set; }
        private float along, speed;
        // Site fixtures and authored sensors may publish only a sequence of lane IDs.
        internal void FromLaneSequence(DirectorContext c)
        {
            legs.Clear();
            foreach (int id in c.Ahead)
            {
                if ((uint)id >= c.Traffic.Network.Lanes.Length || legs.Count == 32) break;
                if (legs.Count > 0 && !c.Traffic.Network.AllowsMovement(legs[^1].DepartureLane, id)) break;
                legs.Add(new PlayerRouteLeg(id, id, PlayerRouteLeg.NoChanges));
            }
            Update(c, c.Traffic.Observe());
        }
        internal void SetRoute(PlayerRoute route)
        {
            HasPlan = route != null;
            legs.Clear();
            if (route == null) return;
            foreach (var leg in route.Legs)
            {
                legs.Add(leg);
                if (legs.Count == 32) break;
            }
        }
        internal void Update(DirectorContext context, TrafficSample truth)
        {
            graph = context.Traffic.Network;
            sample = truth;
            along = context.Along;
            speed = Math.Max(0, context.Speed);
            Confirmed = legs.Count > 0 && legs[0].EntryLane == context.Lane;
            TrackingGap = false;
            if (Confirmed)
            {
                int elapsed = context.Tick - LastConfirmedTick;
                ApproachSpeed = elapsed > 100 ? speed : Math.Max(speed, ApproachSpeed - elapsed * Traffic.Dt * 1.8f);
                LastConfirmedTick = context.Tick;
                observedTravel = 0;
            }
        }
        public bool Contains(int laneId)
        {
            if (graph == null || (uint)laneId >= graph.Lanes.Length) return false;
            var target = graph.Lanes[laneId];
            foreach (var leg in legs)
            {
                var lane = graph.Lanes[leg.EntryLane];
                if (lane.Road == target.Road && lane.From == target.From) return true;
            }
            return false;
        }

        public bool TryArrival(int laneId, float station, out ArrivalBand band)
        {
            band = default;
            if (!Confirmed || (uint)laneId >= graph.Lanes.Length) return false;
            var target = graph.Lanes[laneId];
            float fast = 0, expected = 0, margin = 1;
            // Observe pace on surface links as well as freeways. Preserve it
            // through brief braking episodes, then fade it with distance.
            float recent = Math.Max(speed, ApproachSpeed);
            float pace = Math.Clamp(recent / Math.Max(5, graph.Lanes[legs[0].EntryLane].Speed), 1, 1.65f);
            for (int i = 0; i < legs.Count; i++)
            {
                var leg = legs[i];
                var lane = graph.Lanes[leg.DepartureLane];
                bool match = lane.Road == target.Road && lane.From == target.From;
                float start = i == 0 ? along / Math.Max(.1f, graph.Lanes[leg.EntryLane].Length) : 0;
                float end = match ? Math.Clamp(station / target.Length, 0, 1) : 1;
                if (end + .002f < start) return false;
                float length = lane.Length * Math.Max(0, end - start);
                var observation = sample[lane.Id];
                float cruise = Math.Max(5, lane.Speed);
                float rolling = Math.Clamp(observation.AverageSpeed, .55f * cruise, cruise);
                float confidence = Math.Clamp((pace - 1) / .35f, 0, 1) * Math.Max(0, 1 - fast / 60);
                if (confidence > 0)
                    rolling = Math.Max(rolling, cruise + (Math.Min(recent, cruise * 1.65f) - cruise) * confidence);
                float entry = i == 0 ? speed : Math.Max(rolling, cruise);
                float rush = Math.Max(Math.Max(cruise * 1.35f, rolling), entry);
                float fastLeg = length / rush;
                float local = Math.Min(length, 90);
                float attainable = MathF.Sqrt(entry * entry + 5 * local);
                float lead = Math.Max(3, Math.Min((entry + attainable) * .5f, Math.Max(entry, rolling)));
                fast += fastLeg;
                expected += local / lead + (length - local) / rolling;
                margin += .15f * fastLeg;
                if (match)
                {
                    band = new ArrivalBand(fast, expected, expected + margin);
                    return true;
                }
                float wait = Math.Min(40, observation.SignalDelaySeconds + observation.QueuedVehicles * 1.4f);
                float discount = confidence * .4f;
                expected += wait * (.55f - discount);
                margin += wait * (.6f + discount);
                if (i + 1 < legs.Count)
                {
                    float gap = graph.Movement(lane.Id, legs[i + 1].EntryLane).Length;
                    fast += gap / rush;
                    var exit = graph.Lanes[legs[i + 1].EntryLane];
                    lane.At(lane.Length, out var from);
                    exit.At(0, out var to);
                    bool through = Vector3.Dot(from, to) > .9f;
                    float turnSpeed = Math.Min(15, cruise);
                    if (through) turnSpeed += confidence * (rolling - turnSpeed);
                    expected += gap / turnSpeed;
                }
            }
            return false;
        }
    }
}
