using System;
using System.Linq;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        private int parkingOccupancy = -1;
        private bool doublePark;
        private ParkingMode parkingMode;
        private void ResetLot()
        {
            world.ResetEmployees();
            if (graph.Workplace == null || testing) return;
            bool straddle = doublePark || parkingOccupancy < 0 && (uint)seed % 4 == 1;
            bool kevin = straddle && (parkingOccupancy < 0 || parkingOccupancy > 1) && traffic.AssignKevin(doublePark);
            traffic.Lot = new ParkingLot(graph.Workplace, seed, parkingOccupancy, straddle, kevin) { Mode = parkingMode };
            world.MoveEmployees(traffic.Lot);
        }

        private bool StepLot()
        {
            var lot = traffic.Lot;
            if (lot == null) return (player.Body.position - destination).sqrMagnitude < 21 * 21;
            world.SampleEmployees(lot);
            var p = CityGeometry.Numeric(player.Body.position);
            var h = CityGeometry.Numeric(player.Body.rotation * Vector3.forward);
            var position = lot.Site.Local(p);
            lot.Step(position, lot.Site.Heading(h), player.Body.linearVelocity.magnitude,
                Vector3.Dot(player.transform.up, Vector3.up) > .94f && Mathf.Abs(p.Y - lot.Site.World(position).Y) < .65f);
            world.MoveEmployees(lot);
            if (lot.EntryTick == lot.Tick)
                Debug.Log($"WORK entrance t={run.Elapsed:F2} available={lot.Available}");
            return lot.Parked;
        }

        private string LocalGuidance()
        {
            if (gps?.Destination != null) return null;
            var lot = traffic.Lot;
            if (lot == null || run.Arrival >= 0) return null;
            if (lot.Exposed)
            {
                if (lot.PlayerBay >= 0) return $"Hold still in bay {lot.PlayerBay + 1}   {Math.Max(0, lot.Dwell - lot.Held):F1}s";
                return "Park fully between two lines. Forward or reverse. Stop and hold.";
            }
            var p = lot.Player;
            if (Math.Abs(p.Y) > 18 || p.X < -61 || p.X > 60) return null;
            if (p.X < -42)
            {
                if (lot.Heading.Y > .7f) return "Turn left at Work, then right into employee parking.";
                if (lot.Heading.Y < -.7f) return "Turn right at Work, then right into employee parking.";
                return "Continue east through Work. Enter the signed lot on the right.";
            }
            var side = lot.Heading.X > 0 ? "right" : "left";
            return $"Employee parking   {Math.Abs(p.X):F0} m\nEnter on the {side} when clear.";
        }

        private bool showWalkers;
        private void CrossingPanel()
        {
            if (traffic.Walkers.Count == 0) return;
            if (GUILayout.Button(showWalkers ? "Hide crossings" : "Crossings and farm gates")) showWalkers = !showWalkers;
            if (!showWalkers) return;
            GUILayout.Label($"Crossings {traffic.Walkers.Count}   {traffic.CrossingReport}");
            traffic.FarmRadius = Slider("Cattle radius (m)", traffic.FarmRadius, 25, 800);
            traffic.NaturalWalkers = GUILayout.Toggle(traffic.NaturalWalkers, "Natural crossings");
            int selected = traffic.Walkers.FindIndex(w => w.Site.Road == traffic.FocusRoad);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Previous")) selected = selected <= 0 ? traffic.Walkers.Count - 1 : selected - 1;
            if (GUILayout.Button("Next")) selected = (selected + 1) % traffic.Walkers.Count;
            if (GUILayout.Button("All sites")) selected = -1;
            GUILayout.EndHorizontal();
            traffic.FocusRoad = selected < 0 ? -1 : traffic.Walkers[selected].Site.Road;
            if (selected < 0)
                GUILayout.Label("Director can select any eligible site ahead.");
            else
            {
                var w = traffic.Walkers[selected];
                var site = w.Site;
                string context = w.People ? $"Signal {site.Node}" : $"Gate {site.FarmDistance:F0} m";
                GUILayout.Label($"{site.Kind} x{w.Count}  Road {site.Road}  {context}  {traffic.CrossingStatus(w)}");
                if (GUILayout.Button("Request when on route")) director.Command("Trigger", w.People ? "pedestrians" : "animals");
            }
        }

        private void ParkingPanel()
        {
            var lot = traffic.Lot;
            if (lot == null) return;
            GUILayout.Label($"Work   {lot.Available}/{lot.Site.Capacity} free    {lot.Active}   {lot.Phase}");
            GUILayout.Label("Bays    " + string.Join("   ", lot.Occupants.Select((id, i) =>
                $"{i + 1}={(id == 0 ? "-" : id.ToString())}")) + $"    Intent {(lot.Reservation < 0 ? "-" : (lot.Reservation + 1).ToString())}");
            if (lot.Waiting != null) GUILayout.Label($"Queue    Employee {lot.Waiting.Id} waiting for bay {lot.WaitingFor + 1}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Parking mode   " + lot.Mode))
                lot.Mode = parkingMode = (ParkingMode)(((int)lot.Mode + 1) % Enum.GetValues(typeof(ParkingMode)).Length);
            if (GUILayout.Button("Request parking")) director.Command("Trigger", "parking");
            GUILayout.EndHorizontal();
            parkingOccupancy = Mathf.RoundToInt(Slider("Occupied on restart (-1 auto)", parkingOccupancy, -1, lot.Site.Capacity));
            doublePark = GUILayout.Toggle(doublePark, "Straddle two bays on restart");
            lot.Angle = Slider("Angle tolerance", lot.Angle, 5, 25);
            lot.MaxSpeed = Slider("Stop speed", lot.MaxSpeed, .1f, 1);
            lot.Dwell = Slider("Dwell seconds", lot.Dwell, .5f, 3);
        }
    }
}
