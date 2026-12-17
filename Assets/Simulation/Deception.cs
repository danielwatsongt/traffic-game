using System;
using System.Collections.Generic;

namespace Commute.Simulation
{
    // Only the GPS sees these samples. The traffic model and the Director's physical
    // sensor continue to price their routes with unmodified observations.
    public sealed class DirectorReporting : ITrafficReportingProvider
    {
        private enum Mode { Stale, Forecast, Detour }
        private readonly Queue<TrafficSample> history = new();
        private Func<TrafficSample, TrafficSample> filter;
        public string Name => filter == null ? "Observed traffic" : "Director report";

        public DirectorReporting(GodDirector director)
        {
            director.Register(new ReportPower(this, Mode.Stale, "gps.stale", "Delayed traffic", 5, 320, .26f));
            director.Register(new ReportPower(this, Mode.Forecast, "gps.bias", "False ETA", 8, 420, .32f));
            director.Register(new ReportPower(this, Mode.Detour, "gps.offer", "Bad route offer", 11, 560, .24f));
        }

        public TrafficSample Report(TrafficSample observation)
        {
            if (history.Count > 0 && (!history.Peek().HasSameSource(observation) ||
                observation.SourceTick < history.Peek().SourceTick))
            {
                history.Clear();
                filter = null;
            }
            // RefreshReport can reprice the same observation between regular GPS samples.
            if (observation != latest)
            {
                latest = observation;
                history.Enqueue(observation);
                while (history.Count > 6 || observation.SourceTick - history.Peek().SourceTick > 200)
                    history.Dequeue();
            }
            return filter?.Invoke(observation) ?? observation;
        }
        private TrafficSample latest;
        private TrafficSample MostMisleading(Navigation gps)
        {
            float best = -1;
            TrafficSample selected = null;
            var route = gps.ActiveRoute;
            if (route == null) return latest;
            float truth = gps.EstimateRouteSeconds(latest, route);
            foreach (var sample in history)
            {
                if (sample == latest) continue;
                float error = Math.Abs(gps.EstimateRouteSeconds(sample, route) - truth);
                if (error > best) { best = error; selected = sample; }
            }
            return selected ?? latest;
        }

        private sealed class ReportPower : DirectorPower
        {
            private readonly DirectorReporting provider;
            private readonly Mode mode;
            public ReportPower(DirectorReporting provider, Mode mode, string id, string name, int cost,
                int cooldown, float chance) : base(id, name, "gps", cost, cooldown, chance)
            {
                this.provider = provider;
                this.mode = mode;
            }

            public override Intervention Propose(DirectorContext c, out string blocker)
            {
                var gps = c.Gps;
                var offers = c.Offers;
                blocker = "No active guidance";
                if (gps?.ActiveRoute == null || !gps.HasEta || gps.ActualTraffic != provider.latest) return null;
                blocker = "Waiting for existing offer";
                if (offers?.Pending != null || mode == Mode.Detour && offers?.CanOffer != true) return null;
                blocker = "Need an older observation";
                if (mode == Mode.Stale && provider.history.Count < 2) return null;
                if (mode == Mode.Stale)
                {
                    float old = gps.EstimateRouteSeconds(provider.MostMisleading(gps), gps.ActiveRoute);
                    float live = gps.EstimateRouteSeconds(gps.ActualTraffic, gps.ActiveRoute);
                    blocker = "Stale sample changes ETA by less than 3 seconds";
                    if (Math.Abs(old - live) < 3 && !c.DebugRequest) return null;
                }
                blocker = null;

                int revision = gps.RouteRevision;
                float severity = c.Severity;
                int duration = mode == Mode.Detour ? 600 : 120 + (int)(severity * 160);
                var effect = new Intervention($"GPS at lane {c.Lane}", Name, duration, null, null);
                // Give an early opportunity to evaluate a fork before the
                // approach is committed. Leave physical power scoring intact.
                bool intenseDetour = mode == Mode.Detour && severity >= .88f;
                if (intenseDetour) effect.Priority = 3;
                RouteOffer card = null;
                TrafficSample published = null;
                string detour = "";
                bool applied = false;
                effect.Effective = () => mode == Mode.Detour ? card != null && offers.Pending == card :
                    gps.HasEta && Math.Abs(gps.Eta - gps.ActualEta) >= 3;
                effect.Exposed = () => gps.HasEta && !gps.Recovering;

                effect.Advance = context =>
                {
                    if (gps.RouteRevision != revision || gps.ActiveRoute == null ||
                        applied && mode == Mode.Detour && offers.Pending != card)
                        return EffectState.Finished;
                    if (!applied)
                    {
                        applied = true;
                        if (mode == Mode.Stale) provider.filter = _ => provider.MostMisleading(gps);
                        else
                        {
                            // Adjust only the forecast component. Preserve actual lane speed,
                            // observed queue and signal measurements for the map and diagnostics.
                            var road = new HashSet<int>();
                            var graph = context.Traffic.Network;
                            foreach (var leg in gps.ActiveRoute.Legs)
                            {
                                road.Add(graph.Lanes[leg.DepartureLane].Road);
                                if (road.Count == (mode == Mode.Detour ? 12 : 6)) break;
                            }
                            float factor = mode == Mode.Detour ? .52f + .52f * severity : .18f + .32f * severity;
                            // Leave a small margin for sample drift above the normal
                            // savings threshold. Revalidate both costs every update.
                            int forecastCap = intenseDetour ? 20 : 16;
                            provider.filter = source => source.WithCosts((id, lane) =>
                                road.Contains(graph.Lanes[id].Road)
                                ? lane.CostSeconds + Math.Min(forecastCap, factor * lane.CostSeconds)
                                : lane.CostSeconds);
                        }
                        gps.RefreshReport();
                        if (mode == Mode.Detour)
                        {
                            // An offer must actually be worse at the moment of issue. Only the
                            // normal offer controller can authorize, show or accept a detour.
                            int plans = 0, alignedCount = 0, worse = 0;
                            int limit = intenseDetour ? 150 : 90;
                            string rejection = $"no slower legal route within {limit}s";
                            void TryCandidate(PlayerRoute candidate)
                            {
                                if (offers.Pending != null || candidate == null) return;
                                plans++;
                                var aligned = gps.RevalidateRoute(candidate);
                                if (aligned == null) return;
                                alignedCount++;
                                float truth = gps.EstimateRouteSeconds(gps.ActualTraffic, aligned);
                                if (truth <= gps.ActualEta || truth > gps.ActualEta + limit) return;
                                worse++;
                                offers.Propose(aligned, offers.LastNow, context.Speed);
                                rejection = offers.Rejection;
                                if (offers.Pending != null)
                                    detour = $"{offers.Pending.Description} true {truth:F0}s vs shown {offers.Pending.AlternativeEta:F0}s. ";
                            }
                            foreach (var plan in gps.Plans) TryCandidate(plan);
                            if (offers.Pending == null) TryCandidate(gps.FindFastestRoute());
                            if (intenseDetour)
                                for (int prefix = 1; prefix <= 4 && offers.Pending == null; prefix *= 2)
                                    TryCandidate(gps.FindLaterAlternative(prefix));
                            card = offers.Pending;
                            if (card == null)
                            {
                                effect.Detail = $"plans={plans} aligned={alignedCount} worse={worse} rejected={rejection}";
                                return EffectState.Failed;
                            }
                        }
                    }
                    if (published != gps.ReportedTraffic)
                    {
                        published = gps.ReportedTraffic;
                        effect.Detail = $"{detour}ETA true {gps.ActualEta:F0}s vs shown {gps.Eta:F0}s" +
                            (mode == Mode.Stale ? $", sample {(gps.ActualTraffic.SourceTick - published.SourceTick) * Traffic.Dt:F0}s old" : "");
                    }
                    return EffectState.Active;
                };
                effect.Cancel = () =>
                {
                    if (!applied) return;
                    applied = false;
                    provider.filter = null;
                    if (offers?.Pending != null && (mode != Mode.Detour || offers.Pending == card)) offers.Withdraw();
                    gps.RefreshReport();
                };
                return effect;
            }
        }
    }
}
