using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Commute.Simulation
{
    // One context per commute. Sensors see physical state before any proposal is applied.
    public sealed class DirectorContext
    {
        public Traffic Traffic { get; internal set; }
        public Navigation Gps { get; internal set; }
        public RouteOffers Offers { get; internal set; }
        public int Tick, Lane = -1, PreviousLane = -1, ChangedAt = -1000, Opportunity;
        public float Along, Speed, Remaining, Eta = float.NaN, Severity;
        public float Slack => Remaining - Eta;
        public int[] Ahead = Array.Empty<int>();
        public readonly Corridor Corridor = new();
        public string Reason = "waiting for a road";
        public bool Choice;
        public bool DebugRequest { get; internal set; }
    }

    public interface IDirectorSensor
    {
        // Return true only on an edge. Populate the sensor's own typed payload before returning.
        bool Observe(DirectorContext context);
    }

    public enum EffectState { Pending, Active, Finished, Failed }

    public sealed class Intervention
    {
        public string Target, Detail;
        public int Duration, Timeout = 80;
        public int TargetLane = -1;
        public float TargetAlong;
        public Func<bool> Effective;
        public Func<bool> Exposed;
        public Func<DirectorContext, EffectState> Advance;
        public Action Cancel;
        public Func<bool> Drained;
        public Intervention(string target, string detail, int duration,
            Func<DirectorContext, EffectState> advance, Action cancel)
        {
            Target = target; Detail = detail; Duration = duration; Advance = advance; Cancel = cancel;
        }
    }

    public abstract class DirectorPower
    {
        public readonly string Id, Name, Group;
        public readonly int Cost, Cooldown;
        public readonly float Chance;
        public readonly IDirectorSensor Sensor;
        public int Percent { get; internal set; }
        public int ReadyAt { get; internal set; }
        public string Status { get; internal set; } = "Awaiting opportunity";
        public int Starts { get; internal set; }
        public int Reservations, Holds, Encounters, Misses, Cancelled;
        public float EncounterSeconds, SpeedDeficitMeters;
        protected DirectorPower(string id, string name, string group, int cost, int cooldown,
            float chance, IDirectorSensor sensor = null)
        {
            Id = id; Name = name; Group = group; Cost = cost; Cooldown = cooldown;
            Chance = chance; Sensor = sensor;
        }
        // Must be side-effect free. Mutations belong in Advance after arbitration.
        public abstract Intervention Propose(DirectorContext context, out string blocker);
        public virtual float Fit(DirectorContext context) => 1;
    }

    public sealed class DirectorEntry
    {
        public readonly int Sequence, Tick;
        public readonly string Kind, Text;
        public readonly bool Notify;
        public DirectorEntry(int sequence, int tick, string kind, string text, bool notify)
        { Sequence = sequence; Tick = tick; Kind = kind; Text = text; Notify = notify; }
        public override string ToString() => $"#{Sequence} {Tick * Traffic.Dt:F2}s t{Tick} {Kind}  {Text}";
    }

    public sealed class RunningPower
    {
        public DirectorPower Power;
        public Intervention Effect;
        public int Until, Cost, Charge;
        public string Reason;
        public bool Pending = true, Releasing;
        public int EffectiveTicks, ExposureTicks, InitialQueue, PeakQueue;
        public float SpeedDeficit, InitialSpeed;
        public bool Passed, Bypassed, LostGreen;
        public float PeakEtaError;
    }

    public sealed class GodDirector
    {
        public readonly int Seed;
        public readonly DirectorContext Context = new();
        private readonly List<DirectorPower> powers = new();
        private readonly List<RunningPower> active = new();
        private readonly List<DirectorEntry> events = new();
        private readonly List<IDirectorSensor> sensors = new();
        private readonly HashSet<IDirectorSensor> edges = new();
        private readonly Dictionary<string, int> protectedUntil = new();
        public IReadOnlyList<DirectorPower> Powers => powers;
        public IReadOnlyList<RunningPower> Active => active;
        public IReadOnlyList<DirectorEntry> Events => events;
        public int Tick => Context.Tick;
        public int Intensity { get; private set; } = 50;
        public bool Enabled { get; private set; } = true;
        public bool Overrides { get; private set; }
        public bool Unlimited { get; private set; }
        public bool IgnoreCooldown { get; private set; }
        public bool IgnoreRelief { get; private set; }
        public int Capacity => 30 + Intensity;
        public int RegenUnits => 10 + Intensity * 3;
        public float Regeneration => RegenUnits / 100f;
        public float Balance => units / 2000f;
        public int Reserved { get; private set; }
        public int Starts { get; private set; }
        public int Opportunities { get; private set; }
        public int Sequence { get; private set; }
        public int StartTick { get; private set; }
        public string Trigger { get; private set; }
        public string LastReason { get; private set; } = "Waiting";
        private int units, quietUntil, triggerUntil, lastTick = -1;
        private bool frozen, stopped;
        private readonly IDirectorSensor primary;

        public GodDirector(int seed, IDirectorSensor sensor)
        {
            Seed = seed;
            primary = sensor ?? throw new ArgumentNullException(nameof(sensor));
            sensors.Add(primary);
            units = Capacity * 1500;
        }

        public void Register(DirectorPower power)
        {
            if (frozen || power == null || string.IsNullOrWhiteSpace(power.Id) ||
                power.Id.IndexOfAny(new[] { '|', '\r', '\n' }) >= 0 || string.IsNullOrWhiteSpace(power.Group) || power.Cost <= 0 || power.Cooldown < 0 ||
                !(power.Chance >= 0 && power.Chance <= 1) || powers.Exists(p => p.Id == power.Id))
                throw new ArgumentException("Invalid, duplicate or late Director power");
            powers.Add(power);
            powers.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        }

        public void Begin(int trafficTick)
        {
            if (frozen) throw new InvalidOperationException("Create a fresh Director on restart");
            StartTick = trafficTick;
            foreach (var p in powers)
                if (p.Sensor != null && !sensors.Contains(p.Sensor)) sensors.Add(p.Sensor);
            frozen = true;
            Log("Begin", $"seed={Seed} origin={StartTick} intensity={Intensity}");
        }

        private void Log(string kind, string text, bool notify = false)
        {
            if (events.Count == 1024) events.RemoveRange(0, 128);
            events.Add(new DirectorEntry(++Sequence, Tick, kind, text, notify));
        }

        public int Effective(DirectorPower p) => Overrides ? p.Percent : Normal(p);
        public int Normal(DirectorPower p)
        {
            float relief = IgnoreRelief || float.IsNaN(Context.Slack) ? 1 :
                Context.Slack < 0 ? .45f : Context.Slack > 60 ? 1.15f : 1;
            return Math.Clamp((int)Math.Round(p.Chance * Intensity * (.16f + .0084f * Intensity) * p.Fit(Context) * relief), 0, 100);
        }

        // Apply commands between simulation ticks. Sequence numbers disambiguate same-tick commands.
        public void Command(string action, string id = "", int value = 0)
        {
            var selected = powers.Find(p => p.Id == id);
            Log("Command", $"{action}|{id}|{value}");
            switch (action)
            {
                case "Enable": Enabled = value != 0; if (!Enabled) Clear(); break;
                case "Intensity":
                    Intensity = Math.Clamp(value, 0, 100);
                    units = Math.Min(units, Capacity * 2000);
                    if (Intensity == 0 || Reserved * 2000 > units) Clear();
                    break;
                case "Unlimited": Unlimited = value != 0; break;
                case "Cooldown": IgnoreCooldown = value != 0; break;
                case "Relief": IgnoreRelief = value != 0; break;
                case "Override":
                    if (!Overrides) foreach (var p in powers) p.Percent = Effective(p);
                    Overrides = value != 0;
                    break;
                case "Percent":
                    if (selected == null) return;
                    if (!Overrides) foreach (var p in powers) p.Percent = Effective(p);
                    Overrides = true;
                    selected.Percent = Math.Clamp(value, 0, 100);
                    break;
                case "All": case "Solo": case "ClearSolo":
                    if (action != "All" && selected == null) return;
                    if (action == "ClearSolo") Clear();
                    Overrides = true;
                    foreach (var p in powers)
                        p.Percent = action == "All" ? Math.Clamp(value, 0, 100) : p == selected ? 100 : 0;
                    break;
                case "Defaults": Overrides = Unlimited = IgnoreCooldown = IgnoreRelief = false; Trigger = null; break;
                case "Clear": Clear(); break;
                case "Trigger":
                    if (!Enabled || Intensity == 0 || stopped || (selected == null && id != "*"))
                    { Log("Blocked", LastReason = "Disabled, finished or unknown power"); break; }
                    Trigger = id; triggerUntil = Tick + 600;
                    LastReason = "Waiting for eligible opportunity: " + id;
                    break;
                default: throw new ArgumentException(action);
            }
        }

        private void Clear()
        {
            Trigger = null;
            for (int i = active.Count - 1; i >= 0; i--) Release(active[i], "Cancelled");
        }

        private void Release(RunningPower run, string reason)
        {
            if (!run.Releasing)
            {
                run.Releasing = true;
                if (run.Pending) run.Power.Cancelled++;
                else
                {
                    if (run.ExposureTicks == 0) run.Power.Misses++;
                    Log("Outcome", $"{run.Power.Id} hold={run.EffectiveTicks * Traffic.Dt:F2}s " +
                        $"exposure={run.ExposureTicks * Traffic.Dt:F2}s peakQueueDelta={run.PeakQueue - run.InitialQueue} " +
                        $"speedDeficit={run.SpeedDeficit:F1}m bypass={run.Bypassed} " +
                        $"stoppedDuringLostGreen={run.LostGreen} peakEtaError={run.PeakEtaError:F1}s");
                }
                if (run.Pending) Reserved -= run.Charge;
                run.Effect.Cancel();
                if (run.Pending) run.Charge = 0;
                LastReason = reason + " " + run.Power.Name;
                Log(reason, Describe(run), true);
            }
            if (run.Effect.Drained != null && !run.Effect.Drained()) return;
            if (reason == "Released") Log("Released", Describe(run), true);
            active.Remove(run);
            run.Power.ReadyAt = Tick + (run.Pending ? 0 : run.Power.Cooldown);
            run.Power.Status = reason;
            if (!run.Pending) protectedUntil[run.Effect.Target] = Tick + 240;
        }

        private static string Describe(RunningPower r) =>
            $"{r.Power.Name} • {r.Effect.Target} • {r.Effect.Detail} • {r.Charge}/{r.Cost} pts • {r.Effect.Duration * Traffic.Dt:F1}s";

        private int Queue(int lane)
        {
            if (lane < 0) return 0;
            int count = 0;
            foreach (var car in Context.Traffic.OnLane(lane))
                if (car.Speed < 1) count++;
            return count;
        }

        // Exposure describes proximity to a live effect. Only paired drives can attribute delay.
        private void Measure(RunningPower run)
        {
            var e = run.Effect;
            var c = Context;
            int queued = Queue(e.TargetLane);
            run.PeakQueue = Math.Max(run.PeakQueue, queued);
            if (!(e.Effective?.Invoke() ?? true)) return;
            if (++run.EffectiveTicks == 1)
            {
                run.Power.Holds++;
                Log("Effective", run.Power.Id + " " + e.Target);
            }
            bool exposed = e.Exposed?.Invoke() ?? false;
            if (e.TargetLane >= 0 && c.Lane >= 0)
            {
                var target = c.Traffic.Network.Lanes[e.TargetLane];
                var lane = c.Traffic.Network.Lanes[c.Lane];
                if (target.Road == lane.Road && target.From == lane.From)
                {
                    float gap = e.TargetAlong - c.Along * target.Length / lane.Length;
                    if (!run.Passed && gap < -6)
                    {
                        run.Passed = true;
                        run.Bypassed = c.Lane != target.Id;
                    }
                    exposed |= gap >= -6 && gap <= 20 + Math.Min(140, queued * 7) + c.Speed * 1.5f;
                }
            }
            if (!exposed) return;
            if (run.Power.Id == "signal" && c.Speed < 1 && c.Lane == e.TargetLane)
                run.LostGreen = true;
            if (run.Power.Group == "gps" && c.Gps is { HasEta: true } gps)
                run.PeakEtaError = Math.Max(run.PeakEtaError, Math.Abs(gps.ActualEta - gps.Eta));
            if (++run.ExposureTicks == 1)
            {
                run.Power.Encounters++;
                Log("Exposed", $"{run.Power.Id} lane={c.Lane} speed={c.Speed:F1}");
            }
            run.Power.EncounterSeconds += Traffic.Dt;
            float deficit = Math.Max(0, run.InitialSpeed - c.Speed) * Traffic.Dt;
            run.SpeedDeficit += deficit;
            run.Power.SpeedDeficitMeters += deficit;
        }

        private void Advance(RunningPower run)
        {
            if (run.Releasing) { Release(run, "Released"); return; }
            if (Tick >= run.Until) { Release(run, run.Pending ? "Failed" : "Expired"); return; }
            var effect = run.Effect;
            string before = effect.Detail;
            var state = effect.Advance(Context);
            if (state == EffectState.Failed || state == EffectState.Finished)
            {
                Release(run, run.Pending || state == EffectState.Failed ? "Failed" : "Completed");
                return;
            }
            if (run.Pending && state == EffectState.Active)
            {
                Reserved -= run.Charge;
                units = Math.Max(0, units - run.Charge * 2000);
                run.Pending = false;
                run.Until = Tick + effect.Duration;
                run.Power.Status = "Active";
                LastReason = "Started " + run.Power.Name;
                run.Power.Starts++; Starts++;
                quietUntil = Tick + 40 + (100 - Intensity) * 2;
                Log("Started", Describe(run) + " • " + run.Reason, true);
            }
            else if (!run.Pending && before != effect.Detail) Log("Changed", Describe(run), true);
            if (!run.Pending) Measure(run);
        }

        private uint Draw(string id, int salt)
        {
            unchecked
            {
                uint x = (uint)(Seed ^ salt) ^ 2166136261u;
                foreach (char c in id) x = (x ^ c) * 16777619;
                x = (x ^ (uint)Tick) * 16777619;
                x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b;
                return x ^ (x >> 16);
            }
        }

        public void Step(Traffic traffic, int lane, float along, float speed, float remaining,
            Navigation gps = null, RouteOffers offers = null, bool arrived = false)
        {
            if (!frozen) Begin(traffic.Tick - 1);
            if (traffic.Tick == lastTick) return;
            lastTick = traffic.Tick;
            var c = Context;
            c.Tick = traffic.Tick - StartTick;
            c.Traffic = traffic; c.Gps = gps; c.Offers = offers;
            c.Lane = lane; c.Along = along; c.Speed = speed; c.Remaining = remaining;
            if (arrived && !stopped) { stopped = true; Clear(); }
            edges.Clear();
            if (!stopped && Enabled && Intensity != 0)
            {
                foreach (var sensor in sensors) if (sensor.Observe(c)) edges.Add(sensor);
                if (primary is not CommuteSensor && !c.Corridor.HasPlan)
                {
                    if (c.Ahead.Length > 0) c.Corridor.FromLaneSequence(c);
                    else c.Corridor.Confirmed = false;
                }
            }
            for (int i = active.Count - 1; i >= 0; i--) Advance(active[i]);
            if (stopped || !Enabled || Intensity == 0) return;
            units = Math.Min(Capacity * 2000, units + RegenUnits);
            if (Trigger != null && Tick >= triggerUntil)
            { Log("Timeout", Trigger + " " + LastReason); Trigger = null; }
            if (edges.Count == 0) return;
            Opportunities++;
            c.Opportunity = Opportunities;
            c.Severity = .2f + Intensity * .008f;
            if (protectedUntil.Count > 64)
                foreach (var key in new List<string>(protectedUntil.Keys))
                    if (protectedUntil[key] <= Tick) protectedUntil.Remove(key);
            RunningPower winner = null;
            float best = -1;
            foreach (var p in powers)
            {
                if (!edges.Contains(p.Sensor ?? primary)) continue;
                bool manual = Trigger == p.Id || Trigger == "*";
                c.DebugRequest = manual || Overrides && p.Percent == 100;
                string block = null;
                if (active.Count >= 3) block = "Concurrency cap";
                else if (active.Exists(r => r.Power.Group == p.Group)) block = "Group busy";
                else if (!IgnoreCooldown && Tick < p.ReadyAt) block = "Cooldown";
                else if (!IgnoreRelief && (Tick < quietUntil || c.Slack < -90)) block = "Gameplay relief";
                var proposal = block == null ? p.Propose(c, out block) : null;
                if (proposal == null) block ??= "No valid target";
                else if (proposal.Duration <= 0 || proposal.Timeout <= 0 || string.IsNullOrEmpty(proposal.Target))
                    block = "Invalid proposal";
                else if (active.Exists(r => r.Effect.Target == proposal.Target)) block = "Target busy";
                else if (proposal.TargetLane >= 0 && active.Exists(r =>
                    r.Effect.TargetLane == proposal.TargetLane &&
                    Math.Abs(r.Effect.TargetAlong - proposal.TargetAlong) < 45 &&
                    p.Id != "demand" && r.Power.Id != "demand")) block = "Overlapping restriction";
                else if (!IgnoreRelief && protectedUntil.TryGetValue(proposal.Target, out int until) && Tick < until)
                    block = "Recent target";
                int cost = p.Cost + (int)(p.Cost * c.Severity / 2) + (proposal?.Duration ?? 0) / 240;
                if (block == null && !Unlimited && units < (Reserved + cost) * 2000) block = "Budget";
                if (block == null && !manual && Draw(p.Id, 1) % 100 >= Effective(p)) block = "Probability";
                if (block != null)
                {
                    if (manual) Log("Blocked", LastReason = p.Name + ": " + block);
                    p.Status = active.Exists(r => r.Power == p) ? "In progress" : block;
                    continue;
                }
                p.Status = "Outranked";
                float score = (manual ? 100 : 0) + Math.Clamp(p.Fit(c), 0, 3) + Draw(p.Id, 2) % 1000 / 1000f;
                if (proposal.TargetLane >= 0)
                    score += traffic.Network.Constraints(proposal.TargetLane, proposal.TargetAlong).Constraint;
                if (score <= best) continue;
                best = score;
                winner = new RunningPower { Power = p, Effect = proposal, Reason = c.Reason, Charge = Unlimited ? 0 : cost,
                    Cost = cost, Until = Tick + proposal.Timeout };
            }
            Log("Opportunity", $"{c.Reason} • pos={c.Lane},{c.Along:R} speed={c.Speed:R} remaining={c.Remaining:R} ETA={c.Eta:R} • {winner?.Power.Id ?? "none"}");
            if (winner == null) return;
            if (Trigger == winner.Power.Id || Trigger == "*") Trigger = null;
            active.Add(winner);
            winner.Power.Reservations++;
            winner.InitialQueue = winner.PeakQueue = Queue(winner.Effect.TargetLane);
            winner.InitialSpeed = c.Speed;
            Reserved += winner.Charge;
            LastReason = winner.Power.Status = "Pending " + winner.Power.Name;
            Log("Reserved", Describe(winner));
            Advance(winner);
        }

        public void Replay(DirectorEntry entry)
        {
            if (entry.Tick != Tick || entry.Kind != "Command") throw new ArgumentException("Replay at the recorded tick");
            var parts = entry.Text.Split('|');
            Command(parts[0], parts[1], int.Parse(parts[2], CultureInfo.InvariantCulture));
        }

        // Replay commands on the matching seeded simulation fixture. Do not silently
        // reconstruct a partial history after the bounded log has wrapped.
        public IEnumerable<DirectorEntry> ReadCommands(string trace)
        {
            using var reader = new System.IO.StringReader(trace);
            string header = reader.ReadLine();
            if (header == null || !header.StartsWith($"Director v1 seed={Seed} start={StartTick} ", StringComparison.Ordinal)
                || !header.EndsWith(" dropped=0", StringComparison.Ordinal))
                throw new ArgumentException("Partial trace or different seed or warmup");
            foreach (var p in powers)
                if (reader.ReadLine() != Definition(p)) throw new ArgumentException("Different power registry");
            while (reader.ReadLine() is string line)
            {
                var fields = line.Split(new[] { ' ' }, 5, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length != 5 || fields[3] != "Command") continue;
                yield return new DirectorEntry(int.Parse(fields[0].Substring(1), CultureInfo.InvariantCulture),
                    int.Parse(fields[2].Substring(1), CultureInfo.InvariantCulture), "Command", fields[4], false);
            }
        }

        private static string Definition(DirectorPower p) =>
            $"{p.Id}|{p.Cost}|{p.Cooldown}|{p.Chance.ToString(CultureInfo.InvariantCulture)}";

        public string Export()
        {
            var output = new StringBuilder();
            output.AppendLine($"Director v1 seed={Seed} start={StartTick} tick={Tick} dropped={Sequence-events.Count}");
            foreach (var p in powers) output.AppendLine(Definition(p));
            foreach (var e in events) output.AppendLine(e.ToString());
            return output.ToString();
        }
    }
}
