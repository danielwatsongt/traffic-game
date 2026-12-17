using System;
using System.Collections.Generic;
using System.Text;

namespace Commute.Simulation
{
    // One per commute. Observe the decisions actually taken, without a second
    // proposal pass, additional random draws, or consuming the replay log.
    public sealed partial class DirectorDiagnostics
    {
        private sealed class Counts
        {
            public int Checks, Evaluated, Proposed, Ranked, Manual;
            public int Preparing, WaitingForSlot, Live;
            public readonly Dictionary<string, int> Reasons = new();
        }

        private readonly Dictionary<string, Counts> counts = new();
        private readonly int[] live = new int[4], staging = new int[3];
        private readonly Queue<string> samples = new();
        private int ticks, stopped, unmatched, queueTicks, queuedChecks, checks, lastCheck = -1;
        private int queueWithDischarge, firstArrival = -1, sampleDrops;
        private const int MaxSamples = 3600;
        private readonly Queue<string> navigation = new();
        private int notices, navigationDrops;

        public void RecordNavigation(int tick, Navigation gps, bool notice)
        {
            if (firstArrival >= 0) return;
            if (notice) notices++;
            if (navigation.Count == 512) { navigation.Dequeue(); navigationDrops++; }
            navigation.Enqueue($"GPS tick={tick} revision={gps.RouteRevision} lane={gps.MatchedLane} recovering={gps.Recovering} notice={notice} preference={gps.Preference} next={gps.UpcomingManeuver?.ToLane ?? -1}");
        }

        private Counts For(DirectorPower p)
        {
            if (!counts.TryGetValue(p.Id, out var row)) counts.Add(p.Id, row = new Counts());
            return row;
        }

        internal void Assessment(DirectorContext c, DirectorPower p, bool evaluated, bool proposed, string reason)
        {
            if (lastCheck != c.Tick)
            {
                lastCheck = c.Tick;
                ++checks;
            }
            var row = For(p);
            ++row.Checks;
            if (c.ManualRequest) ++row.Manual;
            if (evaluated) ++row.Evaluated;
            if (proposed) ++row.Proposed;
            if (reason == null) { ++row.Ranked; return; }
            if (reason == "Gameplay relief")
                reason = c.Slack < -90 ? "More than 90s late in forecast" : "Post-start relief";
            // Some powers put exact stations and timing in the rejection.
            // Keep long drives bounded even with changing forecasts.
            if (row.Reasons.Count >= 32 && !row.Reasons.ContainsKey(reason)) reason = "Other";
            row.Reasons.TryGetValue(reason, out int n);
            row.Reasons[reason] = n + 1;
        }

        internal void Sample(GodDirector d, bool arrived)
        {
            if (firstArrival >= 0) return;
            var c = d.Context;
            SampleEncounters(d, arrived);
            if (arrived) firstArrival = c.Tick;
            ++ticks;
            if (c.Speed < 1) ++stopped;
            int prep = 0, occupied = 0;
            foreach (var r in d.Active)
            {
                var row = For(r.Power);
                if (r.Preparing)
                {
                    ++prep;
                    ++row.Preparing;
                    if (!r.Effect.CanActivate) ++row.WaitingForSlot;
                }
                else
                {
                    ++occupied;
                    if (!r.Pending && !r.Releasing) ++row.Live;
                }
            }
            ++staging[Math.Min(prep, staging.Length - 1)];
            ++live[Math.Min(occupied, live.Length - 1)];

            // Only cars in front on this lane count. Distinguish a moving head
            // from a solid queue. Neither is proof the player has to wait.
            int queued = 0, road = -1;
            float front = -1, moving = -1;
            if ((uint)c.Lane < (uint)c.Traffic.Network.Lanes.Length)
            {
                road = c.Traffic.Network.Lanes[c.Lane].Road;
                foreach (var car in c.Traffic.OnLane(c.Lane))
                {
                    if (car.Lane != c.Lane || car.InJunction || car.Displaced ||
                        car.Along <= c.Along || car.Along > c.Along + 120) continue;
                    if (car.Speed < 2) { ++queued; front = Math.Max(front, car.Along); }
                    else moving = Math.Max(moving, car.Along);
                }
                if (queued >= 2)
                {
                    ++queueTicks;
                    if (moving > front) ++queueWithDischarge;
                    if (lastCheck == c.Tick) ++queuedChecks;
                }
            }
            else ++unmatched;

            if (c.Tick != 1 && c.Tick % 20 != 0 && !arrived) return;
            if (samples.Count == MaxSamples) { samples.Dequeue(); ++sampleDrops; }
            samples.Enqueue(FormattableString.Invariant(
                $"POSE {c.Tick} {c.Gps?.Preference} {road} {c.Lane} {c.Along:F1} {c.Speed:F2} {queued} {c.Traffic.Active} {c.Remaining:F2} {(d.Enabled ? d.Intensity : 0)} {prep} {occupied}"));
        }

        public void AppendTo(StringBuilder output, GodDirector d)
        {
            var t = d.Context.Traffic;
            if (t == null) return;
            output.AppendLine($"DENSITY v1 seed={d.Seed} target={t.Target} ticks={ticks} arrivedTick={firstArrival} stopped={stopped} unmatched={unmatched} queued={queueTicks} movingAhead={queueWithDischarge} checks={checks} queuedChecks={queuedChecks} occupied={string.Join(",", live)} preparing={string.Join(",", staging)} droppedSamples={sampleDrops}");
            foreach (var p in d.Powers)
            {
                if (!counts.TryGetValue(p.Id, out var r)) continue;
                output.AppendLine(FormattableString.Invariant(
                    $"DECISIONS {p.Id} group={p.Group} checks={r.Checks} manual={r.Manual} evaluated={r.Evaluated} proposed={r.Proposed} ranked={r.Ranked} reserved={p.Reservations} started={p.Starts} cancelled={p.Cancelled} held={p.Holds} exposed={p.Encounters} exposure={p.EncounterSeconds:F2} stageTicks={r.Preparing} blockedTicks={r.WaitingForSlot} liveTicks={r.Live}"));
                foreach (var reason in r.Reasons)
                    output.AppendLine($"REJECT {p.Id} {reason.Value} {reason.Key}");
            }
            output.AppendLine("POSE tick preference road lane along_m speed_mps slowAhead population remaining_s intensity preparing occupied");
            foreach (var line in samples) output.AppendLine(line);
            output.AppendLine($"ONCOMING reactions={t.HeadOnReactions} pullOvers={t.PullOvers}");
            output.AppendLine($"GPS_SUMMARY notices={notices} dropped={navigationDrops}");
            foreach (var line in navigation) output.AppendLine(line);
            AppendEncounters(output);
        }
    }
}
