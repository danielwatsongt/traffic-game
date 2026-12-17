using System;
using System.Collections.Generic;

namespace Commute.Simulation
{
    // One sensor per commute. Never follow Navigation's report-dependent plan or lane-change state.
    public sealed class CommuteSensor : IDirectorSensor
    {
        private const int ConfirmTicks = 4;
        private const int ChoiceWindow = 100;
        private const int WindowTicks = 120;
        private const int SampleTicks = 40;
        private int stable = -1, candidate = -1, candidateSince, lastTick = -1;
        private int choiceAt = -ChoiceWindow, nextWindow, queue, lastSearch;
        private bool nearJunction;
        private RoutePreference? preference;
        private TrafficSample sample;
        private PlayerRouting routing;
        private float cachedEta = float.NaN;
        private int[] cachedAhead = Array.Empty<int>();

        public bool Observe(DirectorContext c)
        {
            c.Corridor.Confirmed = false;
            var network = c.Traffic.Network;
            bool valid = (uint)c.Lane < (uint)network.Lanes.Length;
            bool continuous = c.Tick == lastTick + 1 && c.Gps?.Preference == preference;
            bool reacquired = valid && continuous && c.Corridor.TrackingGap;
            c.Corridor.TrackingGap = false;
            if (!valid && continuous && stable >= 0 && c.Corridor.RetainApproach(c))
            {
                c.Corridor.TrackingGap = true;
                c.Ahead = Array.Empty<int>();
                c.Eta = float.NaN;
                c.Reason = "Reacquiring approach";
                c.Choice = false;
                candidate = -1;
                lastTick = c.Tick;
                return false;
            }
            // A lost approach or a disabled sensor cannot imply a lane switch.
            if (c.Tick != lastTick + 1 || !valid)
            {
                c.Corridor.SetRoute(null);
                stable = candidate = c.PreviousLane = -1;
                c.ChangedAt = choiceAt = -ChoiceWindow;
                preference = null;
                cachedAhead = Array.Empty<int>();
                cachedEta = float.NaN;
            }
            lastTick = c.Tick;
            c.Choice = c.Tick - choiceAt < ChoiceWindow;
            bool entering = c.Lane != stable;
            if (entering || stable < 0)
            {
                c.Ahead = Array.Empty<int>();
                c.Eta = float.NaN;
                if (c.Lane < 0 || c.Lane >= network.Lanes.Length)
                {
                    c.Reason = "Off road";
                    return false;
                }
                if (candidate != c.Lane)
                {
                    candidate = c.Lane;
                    candidateSince = c.Tick;
                }
                if (c.Tick - candidateSince + 1 < ConfirmTicks)
                {
                    if (stable >= 0 && c.Corridor.Contains(c.Lane))
                        c.Corridor.TrackingGap = c.Corridor.RetainApproach(c);
                    c.Reason = "Confirming lane";
                    return false;
                }
            }
            candidate = -1;
            var lane = network.Lanes[c.Lane];
            float station = Math.Clamp(c.Along, 0, lane.Length);
            var intent = c.Gps?.Preference;
            bool switched = preference != intent && stable >= 0;
            preference = intent;
            string reason = switched ? "Route preference changed" :
                reacquired && !entering && c.Tick - c.Corridor.LastConfirmedTick >= 10 ? "Reacquired approach" : null;
            if (switched) choiceAt = c.Tick;
            if (entering)
            {
                if (stable >= 0 && lane.Road == network.Lanes[stable].Road &&
                    Array.IndexOf(network.LaneChanges[stable], c.Lane) >= 0)
                {
                    c.PreviousLane = stable;
                    c.ChangedAt = choiceAt = c.Tick;
                    reason = "Changed lanes";
                }
                else
                {
                    c.PreviousLane = -1;
                    reason ??= "Entered road";
                }
                stable = c.Lane;
                nearJunction = false;
                queue = 0;
            }
            c.Choice = c.Tick - choiceAt < ChoiceWindow;

            // Reuse the immutable physical observation. Headless audits can run without navigation.
            if (c.Gps?.ActualTraffic is { } actual && (sample == null || actual.SourceTick > sample.SourceTick))
                sample = actual;
            if (sample == null || c.Traffic.Tick - sample.SourceTick >= SampleTicks)
                sample = c.Traffic.Observe();

            float approach = Math.Clamp(c.Speed * 6, 45, 180);
            if (!nearJunction && lane.Length - station <= approach)
            {
                nearJunction = true;
                reason ??= network.Controls[lane.To] == Control.Merge ? "Approaching merge" : "Approaching junction";
            }
            else if (lane.Length - station > approach + 25) nearJunction = false;

            int queued = sample[c.Lane].QueuedVehicles;
            if (queued >= queue + 3) reason ??= "Queue growing";
            if (queued < queue || queued >= queue + 3) queue = queued;
            if (reason == null && c.Tick >= nextWindow)
                reason = queued > 0 ? "Queue reassessment" : "Corridor reassessment";

            // Compute once per opportunity or new sample, never once per power. A transient bad
            // match restores the last stable lookahead without publishing another entry edge.
            if (reason != null || sample.SourceTick > lastSearch)
            {
                routing ??= new PlayerRouting(network);
                lastSearch = c.Traffic.Tick;
                var route = routing.Search(sample, c.Lane, station, -1, -1, preference, null);
                cachedEta = route == null ? float.NaN : routing.Estimate(sample, route);
                cachedAhead = Lookahead(route);
                c.Corridor.SetRoute(route);
            }
            c.Corridor.Update(c, sample);
            c.Ahead = cachedAhead;
            c.Eta = cachedEta;
            if (reason == null) return false;
            nextWindow = c.Tick + WindowTicks;
            c.Reason = $"{reason} on road {lane.Road}, lane {lane.Id}, queue {queued}";
            return true;
        }

        private static int[] Lookahead(PlayerRoute path)
        {
            if (path == null) return Array.Empty<int>();
            var ids = new List<int>(12);
            foreach (var leg in path.Legs)
            {
                ids.Add(leg.EntryLane);
                foreach (var change in leg.LaneChanges) ids.Add(change.ToLane);
                if (ids.Count >= 12) break;
            }
            return ids.ToArray();
        }
    }
}
