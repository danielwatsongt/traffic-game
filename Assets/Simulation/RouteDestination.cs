using System;
using System.Numerics;

namespace Commute.Simulation
{
    // A navigation preview is independent of the commute goal. It cannot
    // grant an arrival or change any parking reservation.
    public sealed class RouteDestination
    {
        public string Name { get; }
        public Vector3 Position { get; }
        public ParkingFacility Facility { get; }
        internal int Node { get; }

        internal RouteDestination(string name, int node, Vector3 position, ParkingFacility facility = null)
        {
            Name = name;
            Node = node;
            Position = position;
            Facility = facility;
        }

        internal bool CanReachDoor(PlayerRouteLeg leg, float station)
        {
            if (Facility == null) return true;
            if (leg.DepartureLane != Facility.Approach.Id) return false;
            return leg.LaneChanges.Count == 0 ? station <= Facility.EntryAlong + 1 :
                leg.LaneChanges[^1].TargetAlong + 5 <= Facility.EntryAlong;
        }
    }

    public sealed partial class Navigation
    {
        public RouteDestination Destination => routing.Destination;

        public bool SetDestination(ParkingFacility facility)
        {
            if (arrived || facility == null || !graph.IsBreakwater || Array.IndexOf(graph.Facilities,facility)<0)
                return false;
            SelectDestination(new RouteDestination(facility.Name,facility.Approach.To,
                facility.Approach.At(facility.EntryAlong,out _),facility));
            return true;
        }

        public bool SetDestination(string key)
        {
            if (arrived || string.IsNullOrEmpty(key) || !graph.IsBreakwater ||
                !graph.Trips.Places.TryGetValue(key,out int node)) return false;
            SelectDestination(new RouteDestination(key,node,graph.Nodes[node]));
            return true;
        }

        public void ResetDestination()
        {
            if (Destination != null) SelectDestination(null);
        }

        private bool PassedDoor(PlayerRoute route)
        {
            if (Destination?.Facility == null || connectorTarget >= 0 || route.Legs.Count > 2) return false;
            var last = route.Legs[^1];
            if (!SameRoad(currentLane,last.EntryLane)) return false;
            var aligned = AlignLeg(last);
            return aligned == null || !Destination.CanReachDoor(aligned,currentAlong);
        }

        private void SelectDestination(RouteDestination destination)
        {
            routing.Destination = destination;
            RouteRevision++;
            suspendedRoute = null;
            failedSearchTicks.Clear();
            ClearRecovery();
            ClearPlans();
            Publish();
        }
    }
}
