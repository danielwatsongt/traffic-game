using System;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    // The navigator and Director can use a new route immediately. Only the
    // driver-facing guidance waits, using the same real-time clock as offers.
    internal sealed class RecalculationNotice
    {
        private readonly RoadNetwork graph;
        private int revision;
        private RoutePreference preference;
        private bool recovering;
        private double until;
        private PlayerRoute expected;
        private int leg;

        public RecalculationNotice(RoadNetwork graph) => this.graph = graph;
        public bool Visible(double now) => now < until;

        public bool Observe(Navigation gps, double now, bool manual = false)
        {
            bool reset = manual || gps.Preference != preference || gps.Status == NavigationStatus.Arrived;
            bool changed = expected != null && gps.RouteRevision != revision && !(recovering && gps.Recovering);
            bool tracking = false;
            if (reset) until = 0;
            else if (expected != null && !recovering && !gps.Recovering &&
                gps.ActiveRoute != null && gps.MatchedLane >= 0 && graph.Lanes[ExpectedLane(leg)].Freeway)
            {
                // Legal guidance can switch to an exit-only lane's destination
                // before the driver actually takes it. Confirm the directed road
                // after the split, even if the navigator already replanned.
                if (!OnRoad(leg) && leg + 1 < expected.Legs.Count && OnRoad(leg + 1)) leg++;
                tracking = OnRoad(leg);
                changed = !tracking;
            }

            bool started = !reset && changed && !Visible(now);
            if (started) until = now + 1.5;
            if (!tracking)
            {
                expected = gps.ActiveRoute;
                leg = 0;
            }
            revision = gps.RouteRevision;
            preference = gps.Preference;
            recovering = gps.Recovering;
            return started;

            int ExpectedLane(int index) => expected.Legs[index].EntryLane;
            bool OnRoad(int index)
            {
                var planned = graph.Lanes[ExpectedLane(index)];
                var actual = graph.Lanes[gps.MatchedLane];
                return actual.Road == planned.Road && actual.From == planned.From && actual.To == planned.To;
            }
        }
    }

    internal sealed class NavigationHud
    {
        internal const string SizeKey = "Commute.NavigationHud.Scale";
        internal const float MinSize = .8f, MaxSize = 1.3f;
        private static readonly Color Shell = new(.045f, .073f, .095f, .98f);
        private static readonly Color Surface = new(.075f, .115f, .145f);
        private static readonly Color Button = new(.12f, .18f, .22f);
        private static readonly Color Hover = new(.19f, .26f, .30f);
        private static readonly Color Accent = new(.39f, .98f, .79f);
        private static readonly Color Ink = new(.93f, .97f, .99f);
        private static readonly Color Muted = new(.66f, .75f, .80f);

        private GUIStyle caption, distance, road, next, metric, button, selected, centered, offerTitle;
        private readonly Texture2D[] arrows = new Texture2D[Enum.GetValues(typeof(ManeuverArrow)).Length];
        public float Size { get; private set; } = ClampSize(PlayerPrefs.GetFloat(SizeKey, 1));

        public void SetSize(float value)
        {
            Size = ClampSize(value);
            PlayerPrefs.SetFloat(SizeKey, Size);
            PlayerPrefs.Save();
        }

        public void Dispose()
        {
            foreach (var arrow in arrows)
                if (arrow != null) UnityEngine.Object.Destroy(arrow);
        }

        private static float ClampSize(float size) => float.IsFinite(size) ? Mathf.Clamp(size, MinSize, MaxSize) : 1;

        private void EnsureStyles()
        {
            if (caption != null) return;
            caption = Text(12, Muted, FontStyle.Bold);
            distance = Text(27, Accent, FontStyle.Bold);
            road = Text(16, Ink, FontStyle.Bold, true);
            next = Text(13, Muted, FontStyle.Normal, true);
            metric = Text(21, Ink, FontStyle.Bold);
            button = Text(14, Ink, FontStyle.Bold, align: TextAnchor.MiddleCenter);
            selected = Text(14, Shell, FontStyle.Bold, align: TextAnchor.MiddleCenter);
            centered = Text(12, Muted, FontStyle.Bold, align: TextAnchor.MiddleCenter);
            offerTitle = Text(16, Accent, FontStyle.Bold);
        }

        public void Draw(NavigationHudLayout layout, Navigation navigation, bool testing,
            string[] routeLabels, int choice, Action<int> select, bool recalculating, string local = null)
        {
            EnsureStyles();
            Fill(layout.Panel, Shell, 12);
            if (local != null)
            {
                Fill(layout.Guidance, Surface, 8);
                var area = layout.Guidance;
                GUI.Label(new Rect(area.x + 14, area.y + 12, area.width - 28, 20), "WORK   /   EMPLOYEE PARKING", caption);
                GUI.Label(new Rect(area.x + 14, area.y + 42, area.width - 28, area.height - 48), local, road);
            }
            else if (recalculating)
            {
                Fill(layout.Guidance, Surface, 8);
                GUI.Label(layout.Guidance, "RECALCULATING", button);
            }
            else DrawGuidance(layout.Guidance, navigation, testing);
            var row = layout.Preferences;
            float buttonWidth = (row.width - 12) / routeLabels.Length;
            for (int i = 0; i < routeLabels.Length; i++)
            {
                var bounds = new Rect(row.x + i * (buttonWidth + 6), row.y, buttonWidth, row.height);
                if (Press(bounds, $"{i + 1} {routeLabels[i]}", i == choice) && choice != i) select(i);
            }

            row = layout.Sizing;
            float center = row.center.x;
            GUI.Label(new Rect(center - 54, row.y, 108, row.height), $"HUD size {Size:P0}", centered);
            if (Press(new Rect(center - 82, row.y, 28, row.height), "−", enabled: Size > MinSize))
                SetSize(Mathf.Round((Size - .1f) * 10) / 10);
            if (Press(new Rect(center + 54, row.y, 28, row.height), "+", enabled: Size < MaxSize))
                SetSize(Mathf.Round((Size + .1f) * 10) / 10);
        }

        public bool? DrawOffer(Rect bounds, RouteOffer offer)
        {
            EnsureStyles();
            Fill(bounds, Shell, 12);
            float x = bounds.x + 12, y = bounds.y, width = bounds.width - 24;
            string savings = offer.Savings < 6 ? "<0.1 min" : $"{offer.Savings / 60:0.0} min";
            GUI.Label(new Rect(x, y + 7, width, 22), $"Faster route · Save ~{savings}", offerTitle);
            GUI.Label(new Rect(x, y + 30, width, 18),
                $"ETA  {Duration(offer.CurrentEta)} current   /   {Duration(offer.AlternativeEta)} alternative", caption);
            GUI.Label(new Rect(x, y + 48, width, 30), offer.Description, next);
            float buttonWidth = (width - 8) / 2;
            if (Press(new Rect(x, y + 79, buttonWidth, 25), "Accept (F7)", active: true)) return true;
            if (Press(new Rect(x + buttonWidth + 8, y + 79, buttonWidth, 25), "Decline (F8)")) return false;
            return null;
        }

        private void DrawGuidance(Rect bounds, Navigation navigation, bool testing)
        {
            float x = bounds.x + 10, y = bounds.y, w = bounds.width - 20;
            var primary = new Rect(bounds.x, y, bounds.width, 85);
            Fill(primary, Surface, 8);
            if (!testing && navigation.Recovering)
            {
                GUI.Label(new Rect(x, y + 5, w, 16), navigation.RecoveryTarget.HasValue ?
                    "APPROXIMATE ROAD ACCESS" : "LAST KNOWN ROUTE", caption);
                if (navigation.RecoveryTarget.HasValue)
                    GUI.Label(new Rect(x, y + 19, w, 31), "~" + Distance(navigation.RecoveryMeters), distance);
                GUI.Label(new Rect(x, y + 48, w, 36), navigation.RecoveryLabel, road);
            }
            else if (!testing && navigation.UpcomingManeuver is { } upcoming)
            {
                DrawArrow(new Rect(x, y + 22, 38, 38), upcoming.Arrow, Accent);
                GUI.Label(new Rect(x + 48, y + 5, w - 48, 16), ActionLabel(upcoming.Kind), caption);
                GUI.Label(new Rect(x + 48, y + 19, w - 48, 31),
                    upcoming.InProgress || upcoming.DistanceMeters < 5 ? "Now" : Distance(upcoming.DistanceMeters), distance);
                GUI.Label(new Rect(x + 48, y + 48, w - 48, 36), upcoming.RoadName, road);
            }
            else
            {
                string status = testing ? "Test track" : navigation.Status switch
                {
                    NavigationStatus.Arrived => "Arrived at work",
                    NavigationStatus.NoRoadMatch => "Return to a road",
                    _ => "Finding a route"
                };
                GUI.Label(new Rect(x, y + 10, w, 20), "NAVIGATION", caption);
                GUI.Label(new Rect(x, y + 33, w, 36), status, road);
            }

            if (!testing && navigation.FollowingManeuver is { } following)
            {
                y = primary.yMax + 4;
                DrawArrow(new Rect(x, y + 5, 22, 22), following.Arrow, Muted);
                GUI.Label(new Rect(x + 30, y, w - 30, 34), $"Then {following.RoadName}", next);
            }

            y = bounds.yMax - 49;
            Fill(new Rect(bounds.x, y, bounds.width, 49), Surface, 8);
            GUI.Label(new Rect(x, y + 3, w / 2, 16), "EST. TIME", caption);
            GUI.Label(new Rect(x + w / 2, y + 3, w / 2, 16), "TRIP LEFT", caption);
            string eta = !testing && navigation.DisplayedEta is float seconds ? Duration(seconds) : "—";
            string remaining = !testing && navigation.RemainingTripMeters is float meters ? Distance(meters) : "—";
            if (navigation.Recovering && navigation.HasEta)
            {
                eta = "~" + eta;
                remaining = "~" + remaining;
            }
            GUI.Label(new Rect(x, y + 20, w / 2, 26), eta, metric);
            GUI.Label(new Rect(x + w / 2, y + 20, w / 2, 26), remaining, metric);
        }

        private static string ActionLabel(ManeuverKind kind) => kind switch
        {
            ManeuverKind.EnterRamp => "TAKE RAMP",
            ManeuverKind.Exit => "TAKE EXIT",
            ManeuverKind.Merge => "MERGE",
            ManeuverKind.Fork => "KEEP",
            ManeuverKind.Turn => "TURN",
            ManeuverKind.UTurn => "U-TURN",
            ManeuverKind.Arrival => "DESTINATION",
            _ => "CONTINUE"
        };

        private static string Distance(float meters) => meters < 1000
            ? $"{Mathf.RoundToInt(meters)} m"
            : $"{meters / 1000:0.0} km";

        private static string Duration(float seconds)
        {
            int total = Mathf.CeilToInt(seconds);
            return $"{total / 60}:{total % 60:00}";
        }

        private bool Press(Rect bounds, string label, bool active = false, bool enabled = true)
        {
            Fill(bounds, active ? Accent : enabled && bounds.Contains(Event.current.mousePosition) ? Hover : Button, 6);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && enabled;
            bool pressed = GUI.Button(bounds, label, active ? selected : enabled ? button : centered);
            GUI.enabled = wasEnabled;
            return pressed;
        }

        private static GUIStyle Text(int size, Color color, FontStyle weight, bool wrap = false,
            TextAnchor align = TextAnchor.UpperLeft) => new()
        {
            font = GUI.skin.font, fontSize = size, fontStyle = weight, wordWrap = wrap,
            clipping = TextClipping.Clip, alignment = align,
            normal = { textColor = color }, hover = { textColor = color }, active = { textColor = color }
        };

        private static void Fill(Rect rect, Color color, float radius)
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        private void DrawArrow(Rect rect, ManeuverArrow arrow, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var texture = arrows[(int)arrow] ??= CreateArrow(arrow);
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true, 0, color, 0, 0);
        }

        private static Texture2D CreateArrow(ManeuverArrow arrow)
        {
            const int resolution = 48;
            var pixels = new Color32[resolution * resolution];
            if (arrow == ManeuverArrow.Destination)
            {
                Segment(.26f, .88f, .26f, .14f);
                Segment(.26f, .16f, .78f, .16f);
                Segment(.78f, .16f, .67f, .36f);
                Segment(.67f, .36f, .78f, .54f);
                Segment(.78f, .54f, .26f, .54f);
            }
            else
            {
                bool mirror = arrow is ManeuverArrow.Left or ManeuverArrow.SlightLeft;
                switch (arrow)
                {
                    case ManeuverArrow.Left:
                    case ManeuverArrow.Right:
                        Segment(.27f, .88f, .27f, .40f, mirror);
                        Segment(.27f, .40f, .84f, .40f, mirror);
                        Head(.84f, .40f, Vector2.right, mirror);
                        break;
                    case ManeuverArrow.SlightLeft:
                    case ManeuverArrow.SlightRight:
                        Segment(.30f, .88f, .30f, .64f, mirror);
                        Segment(.30f, .64f, .77f, .17f, mirror);
                        Head(.77f, .17f, new Vector2(.707f, -.707f), mirror);
                        break;
                    case ManeuverArrow.UTurn:
                        Segment(.22f, .87f, .22f, .27f);
                        Segment(.22f, .27f, .38f, .13f);
                        Segment(.38f, .13f, .64f, .13f);
                        Segment(.64f, .13f, .78f, .27f);
                        Segment(.78f, .27f, .78f, .71f);
                        Head(.78f, .71f, Vector2.up);
                        break;
                    default:
                        Segment(.50f, .88f, .50f, .17f);
                        Head(.50f, .17f, Vector2.down);
                        break;
                }
            }

            var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;

            void Head(float x, float y, Vector2 forward, bool reflect = false)
            {
                var back = new Vector2(x, y) - forward * .23f;
                var across = new Vector2(-forward.y, forward.x) * .21f;
                Segment(back.x + across.x, back.y + across.y, x, y, reflect);
                Segment(back.x - across.x, back.y - across.y, x, y, reflect);
            }

            void Segment(float ax, float ay, float bx, float by, bool reflect = false)
            {
                var a = new Vector2(reflect ? 1 - ax : ax, ay);
                var b = new Vector2(reflect ? 1 - bx : bx, by);
                var delta = b - a;
                for (int y = 0; y < resolution; y++)
                for (int x = 0; x < resolution; x++)
                {
                    var point = new Vector2((x + .5f) / resolution, 1 - (y + .5f) / resolution);
                    float along = Mathf.Clamp01(Vector2.Dot(point - a, delta) / delta.sqrMagnitude);
                    float distance = Vector2.Distance(point, a + delta * along);
                    byte alpha = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01((.05f - distance) * resolution + .5f));
                    int index = y * resolution + x;
                    pixels[index] = new Color32(255, 255, 255, Math.Max(pixels[index].a, alpha));
                }
            }
        }
    }
}
