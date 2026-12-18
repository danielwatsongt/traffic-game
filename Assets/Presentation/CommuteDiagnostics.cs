using System;
using System.Globalization;
using System.Linq;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        private bool diagnostics, diagnosticsHeld;
        private Vector2 diagnosticsScroll;
        private int simulationStartTick, inspectedNpc = -1;
        private string debugWorldSeed;
        private int[] debugJunctions;
        private (string name, int node)[] visitPlaces;
        private int visitIndex;
        private int junctionCursor = -1;
        private bool junctionJumpBlocked;
        private static readonly float[] JunctionApproachDistances = { 32, 44, 22, 56, 14, 70, 86, 105, 130 };

        private bool ReproduceStartup(string[] args)
        {
            string[] pose = Argument(args, "-commute-teleport")?.Split(',');
            var values = new float[4];
            double tickDuration = Math.Round((double)Traffic.Dt, 6);
            if (!double.TryParse(Argument(args, "-commute-repro-at"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double seconds) || !double.IsFinite(seconds) ||
                seconds < 0 || seconds / tickDuration >= int.MaxValue - simulationStartTick ||
                (args.Contains("-commute-teleport") && (pose == null || pose.Length != values.Length ||
                    !pose.Select((part, i) => float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture,
                        out values[i]) && float.IsFinite(values[i])).All(valid => valid))))
            {
                Debug.LogError("Use -commute-repro-at SECONDS and optionally -commute-teleport X,Y,Z,HEADING.");
                Application.Quit(2);
                return false;
            }

            // Replay one crossing at a known pose without waiting for its
            // random clock. The ordinary clearance and braking checks still run.
            if (int.TryParse(Argument(args, "-commute-repro-deer"), out int deerRoad))
            {
                var pack = traffic.Walkers.FirstOrDefault(w => w.Deer && w.Site.Road == deerRoad);
                if (pack == null)
                {
                    Debug.LogError($"No deer crossing on road {deerRoad}");
                    Application.Quit(2);
                    return false;
                }
                pack.Next = traffic.Tick + 1;
                Debug.Log($"COMMUTE deer replay road={deerRoad} count={pack.Count}");
            }
            int targetTick = simulationStartTick + (int)Math.Round(seconds / tickDuration, MidpointRounding.AwayFromZero);
            var mode = Physics.simulationMode;
            view.enabled = false;
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            try
            {
                float dt = Time.fixedDeltaTime;
                while (traffic.Tick < targetTick)
                {
                    StepSimulation(dt);
                    Physics.Simulate(dt);
                }
            }
            finally
            {
                Physics.simulationMode = mode;
                view.enabled = true;
            }

            if (pose != null)
            {
                player.Teleport(new Vector3(values[0], values[1], values[2]),
                    Quaternion.Euler(0, values[3], 0));
                bridge.RefreshAfterTeleport();
                RefreshNavigationAfterPlacement();
            }
            else RefreshNavigation();
            var position = player.Body.position;
            PositionCamera(true);
            if (int.TryParse(Argument(args, "-commute-inspect-npc"), out int id)) inspectedNpc = id;
            diagnostics = true;
            if (args.Contains("-commute-repro-hold")) ToggleDiagnosticsHold();
            Debug.Log(FormattableString.Invariant(
                $"COMMUTE REPRO tick={traffic.Tick} elapsed={(traffic.Tick - simulationStartTick) * tickDuration:F2} xyz={position.x:F3},{position.y:F3},{position.z:F3} heading={player.Body.rotation.eulerAngles.y:F2} lane={gps.MatchedLane} world={debugWorldSeed} seed={seed} density={traffic.Target} active={traffic.Active}"));
            return true;
        }

        private void ToggleDiagnosticsHold()
        {
            diagnosticsHeld = !diagnosticsHeld;
            Time.timeScale = diagnosticsHeld ? 0 : 1;
        }

        private int NearestDebugJunction()
        {
            var position = CityGeometry.Numeric(player.Body.position);
            int nearest = -1;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < debugJunctions.Length; i++)
            {
                float distance = System.Numerics.Vector3.DistanceSquared(position, graph.Nodes[debugJunctions[i]]);
                if (distance >= closest) continue;
                closest = distance;
                nearest = i;
            }
            return nearest;
        }

        private void JumpToJunction(int direction)
        {
            int count = debugJunctions.Length;
            if (testing || count == 0) return;
            int current = junctionCursor >= 0 ? junctionCursor : NearestDebugJunction();
            junctionCursor = (current + direction + count) % count;
            VisitNode(debugJunctions[junctionCursor]);
        }

        private void VisitNode(int node)
        {
            junctionJumpBlocked = !TryJunctionApproach(graph.Incoming[node], incoming: true) &&
                !TryJunctionApproach(graph.Outgoing[node], incoming: false);
            if (junctionJumpBlocked) return;

            inspectedNpc = -1;
            bridge.RefreshAfterTeleport();
            RefreshNavigationAfterPlacement();
            PositionCamera(true);
        }

        private bool TryJunctionApproach(int[] lanes, bool incoming)
        {
            foreach (float distance in JunctionApproachDistances)
            foreach (int id in lanes)
            {
                var lane = graph.Lanes[id];
                if (lane.Length < 10) continue;
                float inset = Mathf.Min(distance, lane.Length - 5);
                float station = incoming ? lane.Length - inset : inset;
                var pavement = CityGeometry.Unity(lane.At(station, out var heading)) + Vector3.up * City.RoadHeight;
                if (bridge.RecoverySpaceClear(pavement) && player.TryRecover(pavement, CityGeometry.Unity(heading)))
                    return true;
            }
            return false;
        }

        private void DrawDiagnostics(Rect bounds)
        {
            var p = player.Body.position;
            int nearest = NearestDebugJunction();
            int junction = nearest < 0 ? -1 : debugJunctions[nearest];
            int lane = gps.MatchedLane;
            int road = lane < 0 ? -1 : graph.Lanes[lane].Road;

            GUI.Box(bounds, "");
            GUILayout.BeginArea(new Rect(bounds.x + 10, bounds.y + 6, bounds.width - 20, bounds.height - 12));
            diagnosticsScroll = GUILayout.BeginScrollView(diagnosticsScroll);
            GUILayout.Label(diagnosticsHeld ? "SIMULATION HELD   F5 resume" : "DEBUG OVERLAY   F5 hold simulation");
            GUILayout.Label(FormattableString.Invariant($"X {p.x:F3}   Y {p.y:F3}   Z {p.z:F3}   Heading {player.Body.rotation.eulerAngles.y:F2}°"));
            GUILayout.Label(FormattableString.Invariant(
                $"World seed {debugWorldSeed}   Traffic seed {seed}   Sim {(traffic.Tick - simulationStartTick) * (double)Traffic.Dt:F2}s"));
            GUILayout.Label($"Density {traffic.Target} target / {traffic.Active} active   Tick {traffic.Tick}");
            if (graph.IsBreakwater)
                GUILayout.Label($"Active road {traffic.CountedRoadActive}   Parked {traffic.ParkedCount}   Pending {traffic.PendingDepartures}");
            GUILayout.Label($"Road {Id(road)}   Lane {Id(lane)}   Nearest junction {Id(junction)}");
            GUILayout.Label($"Offer provenance   {routeOffers.Provenance}");
            GUILayout.Space(6);

            var npc = inspectedNpc < 0 ? bridge.DebugNearest() : traffic.Drivers.Find(car => car.Id == inspectedNpc);
            if (npc == null)
                GUILayout.Label(inspectedNpc < 0 ? "No rendered NPC within 100 m" : $"NPC {inspectedNpc} has left traffic");
            else
            {
                var (speed, stationaryTicks) = bridge.DebugMotion(npc);
                string reason = npc.Displaced ? "Incident" : string.IsNullOrEmpty(npc.StopReason) ? "—" : npc.StopReason;
                float target = npc.Displaced ? 0 : npc.TargetSpeed;
                GUILayout.Label($"NPC {npc.Id} ({(inspectedNpc < 0 ? "nearest" : "pinned")})   Lane {npc.Lane}   Next {Id(npc.Next)}");
                GUILayout.Label(FormattableString.Invariant($"Speed {speed * 3.6f:F1}   Target {target * 3.6f:F1} km/h"));
                GUILayout.Label(FormattableString.Invariant($"Stop {reason}   Stationary {stationaryTicks * Traffic.Dt:F2}s"));
            }
            GUILayout.Label("F6 pin NPC under cursor / return to nearest");
            GUILayout.Space(6);
            DrawDestinationPicker();

            if (!testing && nearest >= 0)
            {
                int selected = junctionCursor < 0 ? nearest : junctionCursor;
                string status = junctionJumpBlocked ? " ? No clear landing" : "";
                GUILayout.Label($"Junction {debugJunctions[selected]} ({selected + 1}/{debugJunctions.Length}){status}");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Previous junction")) JumpToJunction(-1);
                if (GUILayout.Button("Next junction")) JumpToJunction(1);
                GUILayout.EndHorizontal();
            }
            if (!testing && visitPlaces is { Length: > 0 })
            {
                GUILayout.Label($"Visit {visitPlaces[visitIndex].name}  •  junction {visitPlaces[visitIndex].node}");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Previous site"))
                    visitIndex = (visitIndex + visitPlaces.Length - 1) % visitPlaces.Length;
                if (GUILayout.Button("Next site")) visitIndex = (visitIndex + 1) % visitPlaces.Length;
                if (GUILayout.Button("Go"))
                {
                    int at = visitPlaces[visitIndex].node;
                    junctionCursor = Array.IndexOf(debugJunctions, at);
                    VisitNode(at);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static string Id(int id) => id < 0 ? "—" : id.ToString(CultureInfo.InvariantCulture);
    }
}
