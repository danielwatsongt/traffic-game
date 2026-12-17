using System;
using System.Collections.Generic;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private const float ResponseSpeed = 150 / 3.6f;
        private Driver respondingOfficer;

        // Plan in the adjacent lane. The bike needs room to accelerate,
        // build a lead, ease back to traffic speed and still perform the
        // complete sweep. Do not rely on a lane change by the player.
        private Intervention PatrolPass(DirectorContext c)
        {
            var player = Network.Lanes[c.Lane];
            if (!player.Freeway || player.Auxiliary || player.Distributor || player.Speed < 22 ||
                c.Speed < 16 || c.Speed > ResponseSpeed - 6 || WrongWayLane >= 0 ||
                InitialFill || VisibilityCenter == null || OutsideCamera == null) return null;
            foreach (int id in Network.LaneChanges[player.Id])
            {
                var source = Network.Lanes[id];
                if (!source.Freeway || !SplitStreet(source) || source.Speed < 22) continue;
                float at = source.Project(player.At(c.Along, out _), out _);
                const float cruise = 22;
                for (float behind = 58; behind <= 100; behind += 14)
                {
                    float station = at - behind;
                    if (station < 10) break;
                    // Shorter links need a slower entry. Re-run the very same
                    // stopping-distance test at each speed, then budget the
                    // extra acceleration time before choosing a sweep.
                    float launch = 32;
                    while (launch >= 20 && Candidate(source, station, launch, VehicleKind.Police) == null)
                        launch -= 4;
                    if (launch < 20) continue;
                    float loss = (ResponseSpeed - launch) * (ResponseSpeed - launch) / 5;
                    float pass = (behind + 58 + loss) / (ResponseSpeed - c.Speed);
                    if (pass > 19) continue;
                    float setup = pass * ResponseSpeed + (ResponseSpeed * ResponseSpeed - cruise * cruise) / 9;
                    var link = source;
                    var path = new List<int>();
                    float start = -station;
                    while (path.Count <= 10 && start < setup + 1150)
                    {
                        float point = Math.Max(96, setup - start);
                        float end = point + AdvanceDistance(cruise);
                        if (link.Length > end + 135 && (Fleet.PoliceRoad < 0 || link.Road == Fleet.PoliceRoad) &&
                            SweepRoad(link) && c.Corridor.TryArrival(link.Id, end, out var eta) &&
                            eta.Late >= pass + 5 && eta.Fast < 55 && ReserveSlot(false))
                        {
                            var approach = new Approach { Source = source, Station = station, Speed = launch,
                                Route = path.ToArray(), Overtake = true,
                                Seconds = pass + 5 + Math.Max(0, start + point - setup) / link.Speed };
                            return StagePatrol(link, end, null, approach, cruise / link.Speed);
                        }
                        var next = ThroughLane(c, link);
                        if (next == null || next.Speed < 22 || BlockedJunctions.Contains(link.To)) break;
                        start += link.Length + Network.Movement(link.Id, next.Id).Length;
                        path.Add(next.Id);
                        link = next;
                    }
                }
            }
            return null;
        }

        private bool SweepRoad(Lane road)
        {
            int width = 0;
            foreach (int id in Network.Outgoing[road.From])
            {
                var lane = Network.Lanes[id];
                if (lane.Road != road.Road || lane.To != road.To || lane.Auxiliary) continue;
                if (!lane.Freeway || !SplitStreet(lane) || lane.Class == RoadClass.Ramp) return false;
                width++;
            }
            return width == 2;
        }

        private Lane ThroughLane(DirectorContext c, Lane lane)
        {
            foreach (int id in Network.LegalMovements[lane.Id])
            {
                var road = Network.Lanes[id];
                if (road.Freeway && !road.Distributor && !road.Auxiliary && road.Side == lane.Side &&
                    road.From == lane.To && road.To != lane.From && road.Class != RoadClass.Ramp &&
                    !Network.PlayerOnly(road) && c.Corridor.Contains(id)) return road;
            }
            return null;
        }

        // A temporary speed ceiling only. Following, merge checks and physical
        // obstacles continue to bound movement every tick. Ease out of response
        // speed even on cancellation instead of clipping velocity in one tick.
        private float PatrolCeiling(Driver car, float ordinary)
        {
            if (car == respondingOfficer) return ResponseSpeed;
            return car.Kind == VehicleKind.Police && car.Speed > ordinary ?
                car.Speed : ordinary;
        }
    }
}
