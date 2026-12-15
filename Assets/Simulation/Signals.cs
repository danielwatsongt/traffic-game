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
            if (BlockedJunctions.Contains(node) || pendingSignalShift[node] != 0) return;
            // Major green >= 320 ticks, minor >= 289. Even after a 50-tick left phase
            // at least 239 ticks remain. Preserve both all-red windows (31 and 40 ticks).
            int combined = Math.Clamp(request.Baseline + request.Requested, -140, 140);
            request.Applied = combined - request.Baseline;
            signalShift[node] = combined;
        }

        internal Intervention ProposeSignal(DirectorContext context, out string blocker)
        {
            blocker = "No upcoming signal with time to schedule";
            if (signalRequest != null) return null;
            Lane target = null;
            float seconds = 0, best = float.MaxValue;
            int previousRoad = -1;
            foreach (int id in context.Ahead)
            {
                var lane = Network.Lanes[id];
                if (lane.Road == previousRoad) continue;
                previousRoad = lane.Road;
                float distance = Math.Max(0, lane.Length - (id == context.Lane ? context.Along : 0));
                seconds += distance / Math.Max(4, lane.Speed);
                int node = lane.To;
                if (Network.Controls[node] != Control.Signal || BlockedJunctions.Contains(node) ||
                    pendingSignalShift[node] != 0) continue;
                int wait = SignalCycle(node) - SignalPhase(node);
                // Prefer a junction likely to be reached near the moving phase boundary.
                // Allow extra approach time when the next green is already queued.
                if (wait * Dt > seconds + 12) continue;
                float error = Math.Abs(seconds - (wait + 460) * Dt);
                if (error >= best) continue;
                best = error;
                target = lane;
            }
            if (target == null) return null;
            blocker = null;
            bool major = MajorSignalApproach(target);
            int offset = 20 + (int)(60 * context.Severity);
            int cycle = SignalCycle(target.To);
            int ticks = cycle - SignalPhase(target.To);
            var request = new SignalRequest { Node = target.To, Requested = major ? -offset : offset,
                BoundaryTick = Tick + ticks };
            var effect = new Intervention($"Junction {target.To}, lane {target.Id}",
                $"Requested {request.Requested:+0;-0} ticks in {ticks * Dt:F1}s", cycle, null, null)
            {
                Timeout = ticks + 1,
                Drained = () => request.Applied == 0 || Tick >= request.BoundaryTick + cycle
            };
            bool announced = false;
            effect.Advance = c =>
            {
                if (Tick < request.BoundaryTick)
                {
                    if (c.Lane < 0 || BlockedJunctions.Contains(request.Node) ||
                        c.Ahead.Length != 0 && Array.IndexOf(c.Ahead, target.Id) < 0)
                        return EffectState.Failed;
                    signalRequest = request;
                    return EffectState.Pending;
                }
                if (request.Applied == 0)
                {
                    effect.Detail = "Skipped unsafe or competing signal change";
                    return EffectState.Failed;
                }
                if (!announced)
                {
                    announced = true;
                    string action = major ? "Shortened green" : "Extended red";
                    effect.Detail = $"{action} by {Math.Abs(request.Applied) * Dt:F1}s. " +
                        $"Requested {request.Requested:+0;-0}, applied {request.Applied:+0;-0} ticks " +
                        $"over demand {request.Baseline}";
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
