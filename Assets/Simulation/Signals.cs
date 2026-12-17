using System;

namespace Commute.Simulation
{
    public sealed class SignalPower : DirectorPower
    {
        public SignalPower() : base("signal", "Signal timing", "signal", 10, 340, .58f) { }
        private int nextReview;

        // Check the phase clock independently of the slower road-change sensor.
        // Only the signal power is eligible on this edge.
        public bool ShouldCheck(DirectorContext c)
        {
            if (c.Tick < nextReview || c.Lane < 0 || !c.Corridor.Confirmed || !c.Corridor.HasPlan)
                return false;
            nextReview = c.Tick + 5;
            if (!c.Traffic.SignalDeadlineNear(c.Corridor)) return false;
            nextReview = c.Tick + 30;
            return true;
        }

        public override Intervention Propose(DirectorContext context, out string blocker) =>
            context.Traffic.ProposeSignal(context, out blocker);
    }

    public sealed partial class Traffic
    {
        internal bool SignalDeadlineNear(Corridor route)
        {
            if (signalRequest != null) return false;
            int seen = 0;
            foreach (var leg in route.Legs)
            {
                var lane = Network.Lanes[leg.DepartureLane];
                int node = lane.To;
                if (Network.Controls[node] != Control.Signal) continue;
                if (SignalCycle(node) - SignalPhase(node) <= 120 &&
                    route.TryArrival(lane.Id, lane.Length, out var band) && band.Fast < 55) return true;
                if (++seen >= 4) break;
            }
            return false;
        }

        private sealed class SignalRequest
        {
            public int Node, Requested, Applied, Baseline, BoundaryTick;
            public string Failure;
            public bool Confirmed;
        }

        private SignalRequest signalRequest;

        // Called at phase zero after computing ordinary demand. There is no second clock
        // for the display, protected turns, approach priority or GPS observation model.
        private void LatchDirectorSignal(int node)
        {
            var request = signalRequest;
            if (request == null || request.Node != node || request.BoundaryTick != Tick) return;
            signalRequest = null;
            request.Baseline = signalShift[node];
            // Traffic advances before this tick's Director step. Only an approach
            // confirmed in the preceding step may affect this boundary.
            if (!request.Confirmed) request.Failure = "unconfirmed approach at latch";
            else if (BlockedJunctions.Contains(node)) request.Failure = "blocked at latch";
            else if (pendingSignalShift[node] != 0) request.Failure = "competing manual shift";
            else
            {
                int combined = SafeSignalShift(node, request.Baseline + request.Requested);
                request.Applied = combined - request.Baseline;
                if (request.Applied == 0) request.Failure = "green minimum reached";
                signalShift[node] = combined;
            }
        }

        // Return the ticks of usable green an approaching vehicle with this
        // movement loses. Accounts for arrows, Ravine slots and amber.
        private (int start, int end) UsableGreen(Lane lane, int exit, int shift)
        {
            var (start, end) = SignalWindow(lane, shift);
            if (lane.To != Network.Trips?.RavineEast &&
                protectedLeftPhase[lane.To, MajorSignalApproach(lane) ? 0 : 1] &&
                (!protectedLeftApproach[lane.Id] || exit < 0 ||
                 !Network.SignalLeftTurn(lane, Network.Lanes[exit]))) start += 50;
            return (start, end - amberTicks[lane.To]);
        }

        internal Intervention ProposeSignal(DirectorContext context, out string blocker)
        {
            blocker = "No upcoming signal with a reachable phase boundary";
            if (signalRequest != null || context.Lane < 0) return null;
            Lane target = null;
            int exit = -1, change = 0;
            float seconds = 0, best = float.MaxValue, priority = 0;
            ApproachSurvey selected = default;
            int amount = 20 + (int)(60 * context.Severity);
            // At the high end ask for up to another 2.5 s. The same
            // per-junction green minima, protected turns and amber apply.
            amount += (int)(50 * Math.Clamp((context.Severity - .8f) / .2f, 0, 1) + .5f);
            var route = context.Corridor;
            bool planned = route.Confirmed && route.HasPlan;
            int count = planned ? route.Legs.Count : context.Ahead.Length;
            for (int i = 0; i < count; i++)
            {
                var lane = Network.Lanes[planned ? route.Legs[i].DepartureLane : context.Ahead[i]];
                int next = i + 1 == count ? -1 : planned ? route.Legs[i + 1].EntryLane : context.Ahead[i + 1];
                seconds += Math.Max(0, lane.Length - (lane.Id == context.Lane ? context.Along : 0)) /
                           Math.Max(4, lane.Speed);
                int node = lane.To;
                if (Network.Controls[node] != Control.Signal || BlockedJunctions.Contains(node) ||
                    pendingSignalShift[node] != 0) continue;
                int wait = SignalCycle(node) - SignalPhase(node);
                var window = new ArrivalBand(seconds, seconds, seconds);
                if (planned && !route.TryArrival(lane.Id, lane.Length, out window)) continue;
                if (wait * Dt > window.Late + 3) continue;
                // Plan near the phase boundary, when the queue is observable
                // and legal options are less likely to change during preparation.
                if (planned && !context.DebugRequest && wait > 240) continue;
                var formation = SurveyApproach(lane.Id, lane.Length);
                int baseline = Network.Trips == null ? 0 : DemandSignalShift(node);
                var ordinary = UsableGreen(lane, next, baseline);
                for (int delta = -amount; delta <= amount; delta += amount * 2)
                {
                    var modified = UsableGreen(lane, next, SafeSignalShift(node, baseline + delta));
                    int cut = ordinary.end - modified.end, delay = modified.start - ordinary.start;
                    if (Math.Max(cut, delay) <= 0) continue;
                    float affected = Dt * (wait + .5f * (cut >= delay ?
                        ordinary.end + modified.end : ordinary.start + modified.start));
                    // A stopped follower can lose the green via the cars in
                    // front. Estimate discharge on the least queued lane, never
                    // add the entire longest queue to the driver's forecast.
                    float queueTime = Math.Min(12, formation.FastestQueue * 1.8f);
                    float open = (wait + ordinary.start) * Dt;
                    float release = open + queueTime;
                    float likely = cut >= delay ? Math.Max(window.Likely, release) : window.Likely;
                    // A shorter green cannot matter when even the fastest
                    // plausible discharge would already miss the normal end.
                    if (planned && cut >= delay && release > (wait + ordinary.end) * Dt) continue;
                    float late = cut >= delay ? Math.Max(window.Late, release) : window.Late;
                    float latest = late + (delay > 0 ? queueTime : 0);
                    // Hand-authored sensors may expose only Ahead, without a forecast.
                    if (planned && (affected < window.Fast - 4 || affected > latest + 5)) continue;
                    // On a delayed opening, a driver already joining the queue
                    // is equally likely to be caught as one arriving at green.
                    float error = delay > 0 && formation.HasFormation && likely < affected
                        ? Math.Max(0, affected - likely - queueTime) : Math.Abs(likely - affected);
                    int companion = context.PriorityApproach;
                    bool shared = (uint)companion < (uint)Network.Lanes.Length &&
                        Network.Lanes[companion].Road == lane.Road && Network.Lanes[companion].From == lane.From;
                    float urgency = Math.Clamp((120 - wait) / 60f, 0, 1);
                    float value = 2 * formation.Pressure + (shared ? .5f : 0) + 2 * urgency;
                    float score = error - value - Network.Constraints(lane.Id, lane.Length).Constraint;
                    if (score >= best) continue;
                    best = score;
                    priority = value;
                    selected = formation;
                    target = lane;
                    exit = next;
                    change = delta;
                }
            }
            if (target == null) return null;
            blocker = null;
            int cycle = SignalCycle(target.To);
            int ticks = cycle - SignalPhase(target.To);
            var request = new SignalRequest { Node = target.To, Requested = change, BoundaryTick = Tick + ticks };
            string description = $"approach {target.From}->{target.To} exit={exit}, " +
                $"requested {change:+0;-0} at traffic t{request.BoundaryTick} in {ticks * Dt:F1}s {selected}";
            int serviceEnd = cycle;
            var effect = new Intervention($"Junction {target.To}, lane {target.Id}", description, cycle, null, null)
            {
                TargetLane = target.Id, TargetAlong = target.Length - StopSetback(target),
                Timeout = ticks + 1, Priority = priority, ObjectiveNode = target.To,
                DeadlineTick = context.Tick + ticks - 1,
                Drained = () => request.Applied == 0 || Tick >= request.BoundaryTick + serviceEnd,
                Effective = () => LostService(target, exit),
                LostGreen = c =>
                {
                    if ((uint)c.Lane >= (uint)Network.Lanes.Length) return false;
                    var actual = Network.Lanes[c.Lane];
                    if (actual.Road != target.Road || actual.From != target.From || actual.To != target.To)
                        return false;
                    float gap = actual.Length - StopSetback(actual) - c.Along;
                    if (gap < -6 || gap > 120) return false;
                    int movement = exit;
                    if (c.Corridor.Confirmed && c.Corridor.Legs.Count > 1 &&
                        c.Corridor.Legs[0].EntryLane == actual.Id) movement = c.Corridor.Legs[1].EntryLane;
                    if (movement < 0)
                    {
                        // If the exit is unknown only a loss for every legal
                        // movement on this lane is an unambiguous observation.
                        var choices = Network.LegalMovements[actual.Id];
                        foreach (int id in choices) if (!LostService(actual, id)) return false;
                        return choices.Length > 0;
                    }
                    if (Network.AllowsMovement(actual.Id, movement))
                        return LostService(actual, movement);

                    // Another through lane can feed the same exit road via its
                    // own connector. Never attribute a prohibited turn to it.
                    var road = Network.Lanes[movement];
                    foreach (int id in Network.LegalMovements[actual.Id])
                        if (Network.Lanes[id].Road == road.Road && Network.Lanes[id].To == road.To)
                            return LostService(actual, id);
                    return false;
                }
            };

            bool LostService(Lane approach, int movement)
            {
                if (request.Applied == 0) return false;
                int phase = SignalPhase(approach.To);
                var ordinary = UsableGreen(approach, movement, request.Baseline);
                var shifted = UsableGreen(approach, movement, request.Baseline + request.Applied);
                return phase >= ordinary.start && phase < ordinary.end &&
                    (phase < shifted.start || phase >= shifted.end);
            }

            bool announced = false;
            int lost = 0, missing = 0, transient = 0;
            bool OnApproach(DirectorContext c)
            {
                if (c.Corridor.Confirmed) return c.Corridor.Contains(target.Id);
                foreach (int id in c.Ahead)
                    if (Network.Lanes[id].From == target.From && Network.Lanes[id].To == target.To) return true;
                return false;
            }
            EffectState Fail(DirectorContext c, string reason)
            {
                effect.Detail = $"{description}, {reason}, lane={c.Lane} gps={c.Gps?.MatchedLane} " +
                    $"recovering={c.Gps?.Recovering} rev={c.Gps?.RouteRevision} ahead={c.Ahead.Length} " +
                    $"absent={missing} lost={lost} baseline={request.Baseline}";
                return EffectState.Failed;
            }
            effect.Advance = c =>
            {
                if (Tick < request.BoundaryTick)
                {
                    if (BlockedJunctions.Contains(request.Node)) return Fail(c, "blocked before latch");
                    bool uncertain = c.Lane < 0 || !c.Corridor.Confirmed && c.Ahead.Length == 0;
                    request.Confirmed = false;
                    if (uncertain)
                    {
                        lost++;
                        bool retaining = c.Corridor.TrackingGap && c.Corridor.Contains(target.Id);
                        if (!retaining && lost >= 40) return Fail(c, c.Lane < 0 ? "lost road match" : "no route");
                    }
                    else
                    {
                        lost = 0;
                        if (OnApproach(c))
                        {
                            missing = 0;
                            request.Confirmed = true;
                        }
                        else if (++missing >= 20) return Fail(c, "departed directed approach");
                    }
                    if (uncertain || missing != 0) transient++;
                    signalRequest = request;
                    return EffectState.Pending;
                }
                if (request.Applied == 0) return Fail(c, request.Failure ?? "missed phase zero");
                if (!announced)
                {
                    announced = true;
                    if (planned && context.Severity >= .88f)
                    {
                        // A latched shift remains in the traffic controller.
                        // Once both clocks agree again for this approach, it
                        // no longer needs to monopolize an intervention slot.
                        var normal = UsableGreen(target, exit, request.Baseline);
                        var changed = UsableGreen(target, exit, request.Baseline + request.Applied);
                        serviceEnd = Math.Max(normal.start != changed.start ? Math.Max(normal.start, changed.start) : 0,
                            normal.end != changed.end ? Math.Max(normal.end, changed.end) : 0);
                        effect.Duration = Math.Clamp(serviceEnd, 1, cycle);
                    }
                    effect.Detail = $"{description}, latched {request.Applied:+0;-0} over demand " +
                        $"{request.Baseline}, transient ticks={transient}";
                }
                return EffectState.Active;
            };
            effect.Cancel = () =>
            {
                if (signalRequest == request) signalRequest = null;
                // Committed timing is overwritten by ordinary demand at the next boundary.
            };
            return effect;
        }
    }
}
