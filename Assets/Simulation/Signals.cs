using System;

namespace Commute.Simulation
{
    public sealed class SignalPower : DirectorPower
    {
        public SignalPower() : base("signal", "Signal timing", "signal", 10, 340, .58f) { }
        public override Intervention Propose(DirectorContext context, out string blocker) =>
            context.Traffic.ProposeSignal(context, out blocker);
    }

    public sealed partial class Traffic
    {
        private sealed class SignalRequest
        {
            public int Node, Requested, Applied, Baseline, BoundaryTick;
            public string Failure;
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
            if (BlockedJunctions.Contains(node)) request.Failure = "blocked at latch";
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
            float seconds = 0, best = float.MaxValue;
            int amount = 20 + (int)(60 * context.Severity);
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
                int baseline = Network.Trips == null ? 0 : DemandSignalShift(node);
                var ordinary = UsableGreen(lane, next, baseline);
                for (int delta = -amount; delta <= amount; delta += amount * 2)
                {
                    var modified = UsableGreen(lane, next, SafeSignalShift(node, baseline + delta));
                    int cut = ordinary.end - modified.end, delay = modified.start - ordinary.start;
                    if (Math.Max(cut, delay) <= 0) continue;
                    float affected = Dt * (wait + .5f * (cut >= delay ?
                        ordinary.end + modified.end : ordinary.start + modified.start));
                    // Hand-authored sensors may expose only Ahead, without a forecast.
                    if (planned && (affected < window.Fast - 4 || affected > window.Late + 5)) continue;
                    float score = Math.Abs(window.Likely - affected) -
                        Network.Constraints(lane.Id, lane.Length).Constraint * 3 -
                        Math.Min(2, Count(lane.Id) * .2f);
                    if (score >= best) continue;
                    best = score;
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
                $"requested {change:+0;-0} at traffic t{request.BoundaryTick} in {ticks * Dt:F1}s";
            var effect = new Intervention($"Junction {target.To}, lane {target.Id}", description, cycle, null, null)
            {
                TargetLane = target.Id, TargetAlong = target.Length - StopSetback(target),
                Timeout = ticks + 1,
                Drained = () => request.Applied == 0 || Tick >= request.BoundaryTick + cycle,
                Effective = () =>
                {
                    if (request.Applied == 0) return false;
                    int phase = SignalPhase(target.To);
                    var ordinary = UsableGreen(target, exit, request.Baseline);
                    var shifted = UsableGreen(target, exit, request.Baseline + request.Applied);
                    return phase >= ordinary.start && phase < ordinary.end &&
                        (phase < shifted.start || phase >= shifted.end);
                }
            };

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
                    if (uncertain)
                    {
                        if (++lost >= 40) return Fail(c, c.Lane < 0 ? "lost road match" : "no route");
                    }
                    else
                    {
                        lost = 0;
                        if (OnApproach(c)) missing = 0;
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
