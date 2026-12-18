using System;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    // Render and announce the same lane-specific instruction. Only the legal
    // connector graph may be followed, including on collector-distributors.
    public static class BreakwaterGuides
    {
        public static ManeuverArrow Turn(RoadNetwork network, Lane from, Lane to)
        {
            if (RouteGuidance.IsUTurn(network, from, to)) return ManeuverArrow.UTurn;
            if (network.Continuous[from.To] || RoadNetwork.ForwardContinuation(from, to)) return ManeuverArrow.Straight;
            if (network.SignalLeftTurn(from, to)) return ManeuverArrow.Left;
            from.At(from.Length, out var entry);
            to.At(0, out var exit);
            return entry.Z * exit.X - entry.X * exit.Z > .2f ?
                ManeuverArrow.Right : ManeuverArrow.Straight;
        }

        private static string Direction(Lane lane)
        {
            lane.At(Math.Min(lane.Length, 80), out var forward);
            return lane.Name == "Wash" || Math.Abs(forward.X) > Math.Abs(forward.Z)
                ? forward.X > 0 ? "East" : "West"
                : forward.Z > 0 ? "North" : "South";
        }

        // Return the first ordinary highway beyond the named system ramp.
        // A loop feeds its outer collector lane before joining the mainline.
        private static Lane ReceivingRoad(RoadNetwork network, Lane ramp)
        {
            for (int i = 0; i < 12; ++i)
            {
                var choices = network.LegalMovements[ramp.Id];
                if (choices.Length == 0) break;
                var next = network.Lanes[choices[0]];
                foreach (int id in choices)
                {
                    var option = network.Lanes[id];
                    if (option.Freeway || option.Distributor) { next = option; break; }
                }
                if (!next.Distributor && next.Class != RoadClass.Ramp) return next;
                ramp = next;
            }
            return ramp;
        }

        public static string Destination(RoadNetwork network, Lane from, Lane to)
        {
            if (to.Freeway) return to.Name + " " + Direction(to);
            if (to.Distributor)
                return "C / " + (from.Name == "Wash" ? "Perimeter" : "Wash");
            if (to.Class != RoadClass.Ramp) return to.Name;
            string name = to.Name;
            if (name == "Boundary return") return "City limit / Turn back";
            if (name.StartsWith("Exit 9 Crown", StringComparison.Ordinal))
                return name.StartsWith("Exit 9 Crown West", StringComparison.Ordinal) ? "Crown West" : "Crown East";
            if (name.StartsWith("Exit ", StringComparison.Ordinal) && name.EndsWith(" off", StringComparison.Ordinal))
            {
                var local = network.LegalMovements[to.Id].Select(id => network.Lanes[id])
                    .Where(l => l.Class != RoadClass.Ramp).OrderByDescending(l => l.Width).FirstOrDefault();
                return "Exit " + name.Split(' ')[1] + " / " + (local?.Name ?? "Crown");
            }
            var road = ReceivingRoad(network, to);
            string prefix = name.Length > 1 && name[1] == ' ' ? name[0] + " / " : "";
            return prefix + road.Name + " " + Direction(road);
        }

        public static bool AddedLane(RoadNetwork network, Lane ramp)
        {
            if (network.Controls[ramp.To] != Control.Merge || network.LegalMovements[ramp.Id].Length != 1)
                return false;
            int next = network.LegalMovements[ramp.Id][0];
            return network.Lanes[next].Class == RoadClass.Arterial && network.FeederLanes[next].Length == 1;
        }

        // Keep independent corridor lane assignments through every Narrows
        // taper. A driver can still change lanes before reaching the gore.
        public static string NarrowsExit(RoadNetwork network, Lane lane)
        {
            for (int i = 0; i < 8; i++)
            {
                var choices = network.LegalMovements[lane.Id];
                if (choices.Length == 0) break;
                var successor = network.Lanes[choices[0]];
                if (successor.Name != "Narrows") return successor.Name;
                lane = successor;
            }
            throw new InvalidOperationException("No signed exit from the Narrows");
        }

        public static ManeuverArrow ForkSide(RoadNetwork network, Lane entry, Lane exit)
        {
            entry.At(entry.Length, out var heading);
            var right = Vector3.Cross(Vector3.UnitY, heading);
            foreach (int id in network.Outgoing[entry.To])
            {
                var other = network.Lanes[id];
                if (other.Road == exit.Road) continue;
                float side = Vector3.Dot(exit.At(30, out _) - other.At(30, out _), right);
                if (Math.Abs(side) > .2f)
                    return side > 0 ? ManeuverArrow.SlightRight : ManeuverArrow.SlightLeft;
            }
            return ManeuverArrow.Straight;
        }

        public static string CircleAssignment(RoadNetwork network, Lane lane)
        {
            var next = network.LegalMovements[lane.Id].Select(id => network.Lanes[id])
                .First(l => l.Class == RoadClass.Circulating);
            bool inner = next.Id != network.OutsideLane[next.Id];
            for (int i = 0; i < 8; ++i)
            {
                var exits = network.LegalMovements[next.Id].Select(id => network.Lanes[id]);
                var destination = exits.FirstOrDefault(l => l.Class != RoadClass.Circulating);
                if (next.Name == "Ranch Circle")
                {
                    // One circulating lane, with Ranch on both sides. Count
                    // the exits to the freeway instead of naming the first arm.
                    if (destination?.Name == "Meadowbrook approach")
                        return "Perimeter W / " + (i == 0 ? "1st" : i == 1 ? "2nd" : "3rd");
                }
                else if (destination != null)
                    return (inner ? "Inner" : "Outer") + " / " + destination.Name;
                next = exits.First(l => l.Class == RoadClass.Circulating && l.Side == next.Side);
            }
            throw new InvalidOperationException("No exit on circulating lane");
        }
    }
}
