using System;
using System.Collections.Generic;
using System.Text;

namespace Commute.Simulation
{
    public sealed class RouteOffer
    {
        internal PlayerRoute Route { get; set; }
        internal int Revision { get; }
        internal double ExpiresAt { get; }
        public string Description { get; }
        public int OfferedSourceTick { get; }
        public int SourceTick { get; private set; }
        public float CurrentEta { get; private set; }
        public float AlternativeEta { get; private set; }
        public float Savings => CurrentEta - AlternativeEta;

        internal RouteOffer(PlayerRoute route, int revision, double expiresAt, string description, int sourceTick)
        {
            Route = route;
            Revision = revision;
            ExpiresAt = expiresAt;
            Description = description;
            OfferedSourceTick = sourceTick;
        }

        internal void Refresh(PlayerRoute aligned, TrafficSample report, float currentEta, float alternativeEta)
        {
            Route = aligned;
            SourceTick = report.SourceTick;
            CurrentEta = currentEta;
            AlternativeEta = alternativeEta;
        }
    }

    public sealed class RouteOffers
    {
        private readonly Navigation navigation;
        private readonly float minimumSavings, cooldown, expiry, leadTime;
        private readonly HashSet<string> shownCorridors = new();
        private TrafficSample searchedReport;
        private double nextOfferAt;
        private RouteOffer lastOffer;
        private string outcome;
        private int decisionSourceTick;

        public RouteOffer Pending { get; private set; }
        internal string Rejection { get; private set; }
        public string Provenance => lastOffer == null ? "None" :
            $"{outcome} · {navigation.ReportingProviderName} · {lastOffer.Description}\n" +
            $"Report tick {lastOffer.OfferedSourceTick} at offer, {decisionSourceTick} latest";

        public RouteOffers(Navigation navigation, float minimumSavings = 15, float cooldown = 30,
            float expiry = 12, float leadTime = 5)
        {
            this.navigation = navigation;
            this.minimumSavings = Math.Max(0, minimumSavings);
            this.cooldown = Math.Max(0, cooldown);
            this.expiry = Math.Max(0, expiry);
            this.leadTime = Math.Max(0, leadTime);
        }

        internal double LastNow { get; private set; }

        internal bool CanOffer => Pending == null && LastNow >= nextOfferAt && expiry > 0;

        internal void Withdraw()
        {
            if (Pending != null) Close(LastNow, "Withdrawn");
        }

        public void Update(double now, float speed)
        {
            LastNow = now;
            if (Pending != null)
            {
                Revalidate(now, speed, "Withdrawn");
                return;
            }

            var report = navigation.ReportedTraffic;
            if (report == null || report == searchedReport || now < nextOfferAt || expiry <= 0 ||
                navigation.Status != NavigationStatus.EnRoute) return;
            searchedReport = report;

            Propose(navigation.FindFastestRoute(), now, speed);
        }

        internal void Propose(PlayerRoute route, double now, float speed)
        {
            Rejection = "cooldown, pending card or inactive guidance";
            if (Pending != null || now < nextOfferAt || expiry <= 0 || navigation.Status != NavigationStatus.EnRoute) return;
            var report = navigation.ReportedTraffic;
            if (report == null) return;
            // Allow time to respond before the lead-time guard starts withdrawing the card.
            float openingLead = leadTime + Math.Min(2, expiry);
            if (!Compare(route, speed, openingLead, out int divergence, out float currentEta, out float alternativeEta))
                return;
            Rejection = "already offered";
            if (!shownCorridors.Add(Corridor(route, divergence))) return;
            Rejection = null;

            string road = RouteGuidance.Label(route.Network.Lanes[route.Legs[divergence].EntryLane]);
            Pending = new RouteOffer(route, navigation.RouteRevision, now + expiry, $"Via {road}", report.SourceTick);
            Pending.Refresh(route, report, currentEta, alternativeEta);
            lastOffer = Pending;
            outcome = "Offered";
            decisionSourceTick = report.SourceTick;
        }

        // The caller matches and updates navigation from the latest vehicle pose before accepting.
        public bool TryAccept(RouteOffer offer, double now, float speed)
        {
            if (offer == null || offer != Pending || !Revalidate(now, speed, "Rejected")) return false;

            var active = navigation.ActiveRoute;
            int divergence = Divergence(active, offer.Route);
            if (!navigation.TryActivateAlternative(offer.Route))
            {
                Close(now, "Rejected");
                return false;
            }

            // Suppress a later offer to switch back at this same divergence.
            shownCorridors.Add(Corridor(active, divergence));
            Close(now, "Accepted");
            return true;
        }

        public void Decline(RouteOffer offer, double now)
        {
            if (offer != null && offer == Pending)
                Close(now, now >= offer.ExpiresAt ? "Expired" : "Declined");
        }

        public void ClearInvalidOffer(double now)
        {
            if (Pending != null && Pending.Revision != navigation.RouteRevision)
                Close(now, "Withdrawn");
        }

        private bool Revalidate(double now, float speed, string invalidOutcome)
        {
            var offer = Pending;
            if (now >= offer.ExpiresAt)
            {
                Close(now, "Expired");
                return false;
            }
            var aligned = offer.Revision == navigation.RouteRevision ? navigation.RevalidateRoute(offer.Route) : null;
            if (!Compare(aligned, speed, leadTime, out _, out float currentEta, out float alternativeEta))
            {
                Close(now, invalidOutcome);
                return false;
            }
            offer.Refresh(aligned, navigation.ReportedTraffic, currentEta, alternativeEta);
            decisionSourceTick = offer.SourceTick;
            return true;
        }

        private bool Compare(PlayerRoute route, float speed, float requiredLead, out int divergence,
            out float currentEta, out float alternativeEta)
        {
            divergence = -1;
            currentEta = alternativeEta = 0;
            var active = navigation.ActiveRoute;
            var report = navigation.ReportedTraffic;
            Rejection = "no legal onward alternative";
            if (active == null || report == null || !navigation.CanOfferForward(route)) return false;

            divergence = Divergence(active, route);
            Rejection = "same corridor";
            if (divergence < 1) return false;

            currentEta = navigation.EstimateRouteSeconds(report, active);
            alternativeEta = navigation.EstimateRouteSeconds(report, route);
            Rejection = "insufficient savings";
            if (!(currentEta > alternativeEta && currentEta - alternativeEta >= minimumSavings)) return false;
            Rejection = "insufficient decision lead";
            if (!navigation.HasOfferLead(active, route, divergence, requiredLead, speed)) return false;
            Rejection = null;
            return true;
        }

        private int Divergence(PlayerRoute active, PlayerRoute alternative)
        {
            int count = Math.Min(active.Legs.Count, alternative.Legs.Count);
            for (int i = 0; i < count; i++)
                if (!navigation.SameRoad(active.Legs[i].EntryLane, alternative.Legs[i].EntryLane)) return i;
            return -1;
        }

        private static string Corridor(PlayerRoute route, int divergence)
        {
            var key = new StringBuilder();
            for (int i = divergence; i < route.Legs.Count; i++)
            {
                var lane = route.Network.Lanes[route.Legs[i].EntryLane];
                key.Append(lane.Road).Append('/').Append(lane.From).Append('/').Append(lane.To).Append(';');
            }
            return key.ToString();
        }

        private void Close(double now, string reason)
        {
            outcome = reason;
            decisionSourceTick = navigation.ReportedTraffic?.SourceTick ?? Pending.SourceTick;
            Pending = null;
            nextOfferAt = now + cooldown;
        }
    }
}
