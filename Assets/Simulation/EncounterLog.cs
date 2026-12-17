using System;
using System.Collections.Generic;
using System.Text;

namespace Commute.Simulation
{
    // Passive, per-commute observations. No outcome or collision is used
    // for scoring or credited as seconds caused by the Director.
    public sealed partial class DirectorDiagnostics
    {
        private sealed class Encounter
        {
            public RunningPower Run;
            public int Near = -1, End = -1, EndLane = -1, Count, Stopped, Slow, Recovered = -1;
            public int FirstSlow = -1, ClearTicks, Impacts, Recoveries, Exit = -1;
            public float Reference, Minimum = float.PositiveInfinity, EntryAlong;
            public int FirstImpact = -1, BeforeImpactTicks, BeforeImpactStopped;
            public float BeforeImpactMinimum = float.PositiveInfinity, PriorMinimum;
            public bool LastStopped;
            public int EntryLane = -1, CrossedAt = -1, CrossedLane = -1;
            public float TargetStation = -1;
            public string Reason = "live";
            public float Penalty;

            public string Describe()
            {
                var r = Run;
                return FormattableString.Invariant(
                    $"ENCOUNTER id={r.ReservationId} objective={r.ObjectiveId} node={r.Effect.ObjectiveNode} power={r.Power.Id} lane={r.Effect.TargetLane} reserved={r.ReservedAt} started={r.StartedAt} near={Near} exposed={r.FirstExposure} exposureTicks={r.ExposureTicks} end={End} result={Reason} passed={r.Passed} bypass={r.Bypassed} lostGreen={r.LostGreen} entryLane={EntryLane} entryAlong={EntryAlong:F1} targetStation={TargetStation:F1} crossedAt={CrossedAt} crossedLane={CrossedLane} lastLane={EndLane} exit={Exit} observedTicks={Count} approachSpeed={Reference:F2} minSpeed={(Count == 0 ? -1 : Minimum):F2} slowTicks={Slow} stoppedTicks={Stopped} slowAt={FirstSlow} recovered={Recovered} impacts={Impacts} recoveries={Recoveries} penalty={Penalty:F2} firstImpact={FirstImpact} preContactTicks={BeforeImpactTicks} preContactMin={(BeforeImpactTicks == 0 ? -1 : BeforeImpactMinimum):F2} preContactStopped={BeforeImpactStopped}");
            }
        }

        private const int DetailLimit = 2400;
        private readonly List<Encounter> watching = new();
        private readonly Queue<string> summaries = new(), details = new();
        private readonly Queue<(int tick, string line)> history = new();
        private readonly float[] approachSpeeds = new float[60];
        private int lastDetail = -1, detailUntil = -1, summaryDrops, detailDrops;
        private int collisionCount, recoveryCount, impactAt = -1, resumedTicks, lastTick;
        private float impactReference, totalPenalty;
        private string initial;

        internal void BeginSample(GodDirector d)
        {
            if (initial != null) return;
            initial = FormattableString.Invariant(
                $"START tick={d.Tick} enabled={d.Enabled} intensity={d.Intensity} override={d.Overrides} unlimited={d.Unlimited} ignoreCooldown={d.IgnoreCooldown} ignoreRelief={d.IgnoreRelief} shortMissCooldown={d.ShortMissCooldown} deadlineRetry={d.DeadlineRetry} balance={d.Balance:F2} route={d.Context.Gps?.Preference}");
        }

        internal void Reserved(RunningPower run)
        {
            watching.Add(new Encounter { Run = run });
        }

        internal void Released(RunningPower run, int tick, string reason)
        {
            foreach (var item in watching)
                if (item.Run == run)
                {
                    item.End = tick;
                    item.Reason = reason;
                    return;
                }
        }

        internal void SignalWindow(DirectorContext c, Intervention proposal, string block, int readyAt, int quietUntil)
        {
            Save($"SIGNAL_CHECK tick={c.Tick} lane={c.Lane} node={proposal?.ObjectiveNode ?? -1} deadline={proposal?.DeadlineTick ?? -1} readyAt={readyAt} quietUntil={quietUntil} result={block?.Replace(' ', '_') ?? "ranked"}");
        }

        private void Save(string line)
        {
            if (summaries.Count == 512) { summaries.Dequeue(); summaryDrops++; }
            summaries.Enqueue(line);
        }

        private float ApproachSpeed(float current)
        {
            foreach (float v in approachSpeeds) current = Math.Max(current, v);
            return current;
        }

        public void RecordImpact(int tick, float relativeSpeed, bool npc)
        {
            if (firstArrival >= 0 || initial == null) return;
            collisionCount++;
            if (impactAt < 0)
            {
                impactAt = tick;
                impactReference = Math.Max(3, ApproachSpeed(0) * .8f);
            }
            resumedTicks = 0;
            Save(FormattableString.Invariant($"CONTACT tick={tick} npc={npc} relativeSpeed={relativeSpeed:F2}"));
            foreach (var item in watching)
                if (item.Near >= 0)
                {
                    if (item.FirstImpact < 0)
                    {
                        item.FirstImpact = tick;
                        // Physics may report contact after this tick's sample.
                        if (tick == lastTick && item.BeforeImpactTicks > 0)
                        {
                            item.BeforeImpactTicks--;
                            if (item.LastStopped) item.BeforeImpactStopped--;
                            item.BeforeImpactMinimum = item.PriorMinimum;
                        }
                    }
                    item.Impacts++;
                }
            detailUntil = Math.Max(detailUntil, tick + 160);
        }

        public void RecordRecovery(int tick, float penalty)
        {
            if (firstArrival >= 0 || initial == null) return;
            recoveryCount++;
            totalPenalty += penalty;
            Save(FormattableString.Invariant($"RECOVERY tick={tick} manual=True penalty={penalty:F2}"));
            foreach (var item in watching)
                if (item.Near >= 0) { item.Recoveries++; item.Penalty += penalty; }
            detailUntil = Math.Max(detailUntil, tick + 160);
        }

        private void SampleEncounters(GodDirector d, bool arrived)
        {
            var c = d.Context;
            lastTick = c.Tick;
            var graph = c.Traffic.Network;
            if (impactAt >= 0)
            {
                resumedTicks = c.Speed >= impactReference ? resumedTicks + 1 : 0;
                if (resumedTicks >= 20 || arrived)
                {
                    Save($"CONTACT_END tick={c.Tick} since={impactAt} resumed={resumedTicks >= 20}");
                    impactAt = -1;
                }
            }
            for (int i = watching.Count - 1; i >= 0; i--)
            {
                var item = watching[i];
                var r = item.Run;
                int target = r.Effect.TargetLane;
                bool beside = false;
                if ((uint)target < graph.Lanes.Length && (uint)c.Lane < graph.Lanes.Length)
                {
                    var a = graph.Lanes[target];
                    var b = graph.Lanes[c.Lane];
                    float gap = r.Effect.TargetAlong - c.Along * a.Length / b.Length;
                    beside = a.Road == b.Road && a.From == b.From && gap >= -6 && gap <= 120;
                }
                if (item.Near < 0 && r.StartedAt >= 0 && (beside || r.FirstExposure >= 0))
                {
                    item.Near = c.Tick;
                    item.Reference = ApproachSpeed(c.Speed);
                    item.EntryLane = c.Lane;
                    item.EntryAlong = c.Along;
                    if (beside) item.TargetStation = r.Effect.TargetAlong;
                    detailUntil = Math.Max(detailUntil, c.Tick + 160);
                }
                if (item.Near >= 0)
                {
                    if (r.FirstExposure == c.Tick) detailUntil = Math.Max(detailUntil, c.Tick + 160);
                    item.Count++;
                    // An encounter starting during recovery is already
                    // contaminated. Keep the full sample, label the overlap.
                    if (item.FirstImpact < 0 && impactAt >= 0) item.FirstImpact = impactAt;
                    if (item.FirstImpact < 0)
                    {
                        item.PriorMinimum = item.BeforeImpactMinimum;
                        item.LastStopped = c.Speed < 1;
                        item.BeforeImpactTicks++;
                        if (c.Speed < 1) item.BeforeImpactStopped++;
                        item.BeforeImpactMinimum = Math.Min(item.BeforeImpactMinimum, c.Speed);
                    }
                    item.Minimum = Math.Min(item.Minimum, c.Speed);
                    if (c.Speed < 1) item.Stopped++;
                    if (item.Reference >= 5 && c.Speed < .5f * item.Reference)
                    {
                        item.Slow++;
                        if (item.FirstSlow < 0) item.FirstSlow = c.Tick;
                    }
                    if (item.FirstSlow >= 0 && item.Recovered < 0)
                    {
                        item.ClearTicks = c.Speed >= .8f * item.Reference ? item.ClearTicks + 1 : 0;
                        if (item.ClearTicks >= 20) item.Recovered = c.Tick;
                    }
                    item.EndLane = c.Lane;
                    // Crossing the original target station in a parallel lane
                    // is useful context even after release. It does not prove
                    // the driver bypassed an actor that has since moved.
                    if (item.CrossedAt < 0 && item.TargetStation >= 0 &&
                        (uint)c.Lane < graph.Lanes.Length && (uint)target < graph.Lanes.Length)
                    {
                        var road = graph.Lanes[c.Lane];
                        var planned = graph.Lanes[target];
                        if (road.Road == planned.Road && road.From == planned.From &&
                            c.Along * planned.Length / road.Length > item.TargetStation + 6)
                        {
                            item.CrossedAt = c.Tick;
                            item.CrossedLane = c.Lane;
                        }
                    }
                    if (item.Exit < 0 && (uint)c.Lane < graph.Lanes.Length &&
                        (uint)item.EntryLane < graph.Lanes.Length &&
                        graph.Lanes[c.Lane].From == graph.Lanes[item.EntryLane].To &&
                        graph.Lanes[c.Lane].Road != graph.Lanes[item.EntryLane].Road)
                        item.Exit = c.Tick;
                }
                // Allow a short tail for getting free after a miss or a
                // collision. A command or a finished trip closes the window.
                if (!arrived && (item.End < 0 || item.Near >= 0 && item.Reason != "Cancelled" &&
                    c.Tick - item.End < 240 && item.Recovered < 0 && (item.Exit < 0 || item.FirstSlow >= 0))) continue;
                Save(item.Describe());
                watching.RemoveAt(i);
            }
            approachSpeeds[c.Tick % approachSpeeds.Length] = c.Speed;
            if (c.Tick % 5 == 0) RecordRoad(c);
            if (c.Tick <= detailUntil)
                foreach (var entry in history)
                {
                    if (entry.tick <= lastDetail) continue;
                    if (details.Count == DetailLimit) { details.Dequeue(); detailDrops++; }
                    details.Enqueue(entry.line);
                    lastDetail = entry.tick;
                }
        }

        // Four observations a second, only logged around approaches or impacts.
        private void RecordRoad(DirectorContext c)
        {
            var t = c.Traffic;
            var graph = t.Network;
            var row = new StringBuilder(FormattableString.Invariant(
                $"ROAD tick={c.Tick} lane={c.Lane} station={c.Along:F1} speed={c.Speed:F2} confirmed={c.Corridor.Confirmed && c.Corridor.LastConfirmedTick == c.Tick} retained={c.Corridor.TrackingGap && c.Tick - c.Corridor.LastConfirmedTick <= 100} opposite={t.WrongWayLane}"));
            if ((uint)c.Lane < graph.Lanes.Length)
            {
                var lane = graph.Lanes[c.Lane];
                float at = Math.Min(lane.Length, c.Along + 120);
                row.Append(" ").Append(t.SurveyApproach(lane.Id, at));
                if (graph.Controls[lane.To] == Control.Signal)
                    row.Append(" aspect=").Append(t.SignalFor(lane));
                t.AppendLaneGaps(row, lane, c.Along);
            }
            if (history.Count == 13) history.Dequeue();
            history.Enqueue((c.Tick, row.ToString()));
        }

        private void AppendEncounters(StringBuilder output)
        {
            output.AppendLine(initial);
            output.AppendLine(FormattableString.Invariant(
                $"OBSERVATIONS tick={lastTick} contacts={collisionCount} recoveringSince={impactAt} recoveries={recoveryCount} penalty={totalPenalty:F2} droppedRecords={summaryDrops} droppedRoad={detailDrops}"));
            foreach (var line in summaries) output.AppendLine(line);
            foreach (var item in watching) output.AppendLine(item.Describe());
            foreach (var line in details) output.AppendLine(line);
        }
    }

    public sealed partial class Traffic
    {
        internal void AppendLaneGaps(StringBuilder output, Lane lane, float station)
        {
            foreach (int id in Network.Outgoing[lane.From])
            {
                var other = Network.Lanes[id];
                if (other.Road != lane.Road || other.To != lane.To) continue;
                var cars = occupancy[id];
                float at = station * other.Length / lane.Length;
                int first = Ahead(id, at);
                float nearest = -1;
                int slow = 0;
                for (int i = first; i < cars.Count && i < first + 32; ++i)
                {
                    var car = cars[i];
                    float gap = Station(car, id) - at;
                    if (gap > 120) break;
                    if (car.Displaced || car.InJunction || car.Decision == "Arrived") continue;
                    if (nearest < 0) nearest = gap;
                    if (car.Speed < 2) slow++;
                }
                output.Append(FormattableString.Invariant($" L{id}={slow},{nearest:F1}"));
            }
        }
    }
}
