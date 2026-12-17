using System.Linq;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        private Railway railway;
        private bool showRail;
        private string railMessage = "";
        private Vector2 railScroll;
        private bool fastRail;
        private bool[] railClosed;
        private readonly System.Collections.Generic.Queue<string> railEvents = new();

        private void RailClock(bool held)
        {
            bool accelerate = held && showRail && !paused && !diagnosticsHeld && Application.isFocused;
            if (fastRail == accelerate) return;
            fastRail = accelerate;
            if (!diagnosticsHeld) Time.timeScale = accelerate ? 6 : 1;
        }

        private void RecordRailEvents()
        {
            var service = traffic.Rail;
            if (service == null) return;
            railClosed ??= new bool[service.Gates.Length];
            for (int i = 0; i < railClosed.Length; i++)
            {
                var gate = service.Gates[i];
                if (railClosed[i] == gate.Closed) continue;
                railClosed[i] = gate.Closed;
                var crossing = graph.Rail.Crossings[i];
                string status = gate.Closed
                    ? $"#{gate.TrainId} warning, est. {gate.RemainingSeconds:0}s"
                    : $"open after {(traffic.Tick - gate.WarningTick) * Traffic.Dt:0.0}s";
                if (railEvents.Count == 6) railEvents.Dequeue();
                railEvents.Enqueue($"{Clock(traffic.Tick * Traffic.Dt)}  {crossing.Id}  {status}");
            }
        }

        // Debug placement is explicit and never submits a dispatch request.
        private bool VisitRail(bool light, float at, int direction, int line = -1)
        {
            var layout = graph.Rail;
            if (line < 0 || !layout.Breakwater) line = light ? 1 : 0;
            var point = CityGeometry.Unity(layout.LinePoint(line, at, direction));
            var forward = CityGeometry.Unity(layout.LinePoint(line, at + direction, direction)) - point;
            if (!bridge.RecoverySpaceClear(point) || traffic.Rail.Trains.Any(t =>
                t.Active && t.Light == light && Mathf.Abs(t.Center - at) < t.Length / 2 + 20)) return false;
            if (!player.TryRecover(point + Vector3.up * City.RoadHeight, forward, (1 << 9) | (1 << 10))) return false;
            RefreshNavigationAfterPlacement();
            PositionCamera(true);
            return true;
        }

        private void DrawRailPanel(Rect bounds)
        {
            var service = traffic.Rail;
            if (service == null) return;
            var layout = graph.Rail;
            GUI.Box(bounds, "");
            GUILayout.BeginArea(new Rect(bounds.x + 10, bounds.y + 6, bounds.width - 20, bounds.height - 12));
            GUILayout.Label($"F10   RAIL CONTROL     tick {traffic.Tick}     blocks S {Owner(service.SouthBlock)}   N {Owner(service.NorthBlock)}");
            railScroll = GUILayout.BeginScrollView(railScroll);
            GUILayout.Label("Next safe dispatch    /    Hold F11 for 6x simulation");
            Buttons(false);
            Buttons(true);
            if (service.PendingFreightDirection != 0)
                GUILayout.Label(service.PendingFreightDirection > 0 ? "Freight north pending" : "Freight south pending");
            if (railMessage.Length != 0) GUILayout.Label(railMessage);
            GUILayout.Label($"Due   freight {service.FreightDueSeconds:0}s    tram N {service.NorthDueSeconds:0}s   S {service.SouthDueSeconds:0}s");
            foreach (var train in service.Trains)
                if (train.Active)
                    GUILayout.Label($"#{train.Id} {(train.Light ? layout.Breakwater ? train.Line == 1 ? "Green" : "Blue" : "Tram" : "Freight")} {(train.Direction > 0 ? "N" : "S")}  {train.Center:0}m  {train.Speed:0.0}m/s  {train.Length:0}m  " +
                        (train.Station >= 0 ? $"station {train.Station + 1}" : $"block {train.Block}"));
            GUILayout.Space(5);
            GUILayout.Label("Visit track near a gate    /    state, time left, queue, oldest");
            for (int i = 0; i < layout.Crossings.Length; i++)
            {
                var gate = service.Gates[i];
                var crossing = layout.Crossings[i];
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(crossing.Id, GUILayout.Width(44))) Visit(crossing.Light, crossing.Along + 26, 1, crossing.Line);
                string status = gate.WaitingForRoad ? "Draining" : gate.Phase.ToString();
                string time = gate.Closed ? $"~{gate.RemainingSeconds:0}s" :
                    float.IsInfinity(gate.SecondsToClose) ? "" : $"warn in {gate.SecondsToClose:0}s";
                GUILayout.Label($"{status} {time}   Q {traffic.RailQueue(i)}   {traffic.RailOldestSeconds(i):0}s   {Owner(gate.TrainId)}");
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (layout.Breakwater)
            {
                if (GUILayout.Button("Freight")) Visit(false, layout.LineLength(0) * .6f, 1, 0);
                if (GUILayout.Button("Green / Oaks")) Visit(true, layout.LineStations(1)[4], 1, 1);
                if (GUILayout.Button("Blue / Milk")) Visit(true, layout.LineStations(2)[5], -1, 2);
            }
            else
            {
                if (GUILayout.Button("Freight span N")) Visit(false, layout.DistanceAtZ(false, 755), 1);
                if (GUILayout.Button("Tram span N")) Visit(true, layout.DistanceAtZ(true, 58), 1);
                if (GUILayout.Button("Tram span S")) Visit(true, layout.DistanceAtZ(true, 725), -1);
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("Schedule settings    /    next dispatch or dwell");
            var settings = service.Settings;
            settings.FreightMinLength = Tune("Freight min m", settings.FreightMinLength, 100, settings.FreightMaxLength);
            settings.FreightMaxLength = Tune("Freight max m", settings.FreightMaxLength, settings.FreightMinLength, 900);
            settings.FreightHeadway = Tune("Freight interval s", settings.FreightHeadway, 60, 900);
            settings.LightHeadway = Tune("Tram interval s", settings.LightHeadway, 90, 600);
            settings.LightDwell = Tune("Tram dwell s", settings.LightDwell, 4, 45);
            GUILayout.Label("Recent crossings   /   service clock");
            foreach (string message in railEvents) GUILayout.Label(message);
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            string Owner(int id) => id < 0 ? "free" : $"#{id}";
            void Buttons(bool light)
            {
                GUILayout.BeginHorizontal();
                string line = light ? "Tram" : "Freight";
                if (GUILayout.Button(line + " north")) Request(1);
                if (GUILayout.Button(line + " south")) Request(-1);
                GUILayout.EndHorizontal();
                void Request(int direction)
                {
                    railMessage = service.Request(light, direction)
                        ? $"{line} requested. Safe slot required." : "Request already pending or unavailable.";
                }
            }

            void Visit(bool light, float s, int sign, int line = -1) =>
                railMessage = VisitRail(light, s, sign, line) ? "Placed on clear track." : "Occupied or unsupported. Try again later.";

            float Tune(string label, float value, float min, float max)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{label}   {value:0}", GUILayout.Width(175));
                float result = GUILayout.HorizontalSlider(value, min, max);
                GUILayout.EndHorizontal();
                return Mathf.Round(result);
            }
        }
    }
}
