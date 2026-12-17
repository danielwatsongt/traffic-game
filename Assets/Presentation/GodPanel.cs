using System;
using System.IO;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    // F9 occupies the left tools column. Only pointer controls, no text focus or pause.
    public sealed class GodPanel
    {
        private static readonly string[] Presets =
            { "God on vacation", "Mild inconvenience", "Typical Tuesday", "God hates you", "Biblical punishment" };
        internal static string Preset(int intensity) => intensity % 25 == 0 ? Presets[intensity / 25] : "Custom";
        private static readonly Color Shell = new(.045f, .073f, .095f, .98f);
        private static readonly Color Surface = new(.075f, .115f, .145f);
        private static readonly Color Mint = new(.39f, .98f, .79f);
        private static readonly Color Amber = new(1f, .75f, .38f);
        private readonly Vector2[] scroll = new Vector2[3];
        private int tab, seen;
        private bool notify = true, follow = true;
        private string exportStatus;
        private int exportUntil;
        private GUIStyle normal, title, alert, button, selected;
        internal DirectorEntry Toast { get; private set; }
        internal static Rect Bounds(float height) => new(16, 152, 360, height - 168);

        public void Open(GodDirector d)
        {
            seen = d.Sequence;
            Toast = null;
            exportStatus = null;
        }

        // The feed is independent of notification rate. Only the newest live toast is pinned.
        internal void RefreshToast(GodDirector d)
        {
            if (!notify || Toast != null && d.Tick - Toast.Tick >= 120) Toast = null;
            for (int i = d.Events.Count - 1; notify && i >= 0; --i)
            {
                var entry = d.Events[i];
                if (entry.Sequence <= seen || d.Tick - entry.Tick >= 120) break;
                if (!entry.Notify) continue;
                Toast = entry;
                break;
            }
            seen = d.Sequence;
        }

        private static GUIStyle Text(int size, Color ink, bool bold = false, bool center = false) => new()
        {
            font = GUI.skin.font, fontSize = size, wordWrap = !center, clipping = TextClipping.Clip,
            fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
            alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft,
            normal = { textColor = ink }, hover = { textColor = ink }, active = { textColor = ink }
        };

        private static void Fill(Rect rect, Color color)
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, 5);
        }

        private bool Press(float x, float y, float width, string label, bool active = false)
        {
            var rect = new Rect(x, y, width, 25);
            Fill(rect, active ? Mint : rect.Contains(Event.current.mousePosition)
                ? new Color(.22f, .34f, .42f) : new Color(.12f, .19f, .24f));
            return GUI.Button(rect, label, active ? selected : button);
        }

        private static string Seconds(float seconds) => float.IsFinite(seconds) ? $"{seconds:F1}s" : "—";

        public void Draw(GodDirector d, Action restart)
        {
            if (normal == null)
            {
                normal = Text(13, Color.white);
                title = Text(14, Mint, true);
                alert = Text(13, Amber);
                button = Text(12, Color.white, true, true);
                selected = Text(12, Shell, true, true);
            }

            var rect = Bounds(Screen.height / GUI.matrix.m11);
            Fill(rect, Shell);
            GUI.BeginGroup(rect);
            GUI.Label(new Rect(10, 6, 154, 25), "F9   GOD  /  DEBUG", title);
            if (Press(164, 6, 90, d.Enabled ? "Enabled" : "Disabled", d.Enabled))
                d.Command("Enable", value: d.Enabled ? 0 : 1);
            if (Press(260, 6, 90, notify ? "Toasts on" : "Toasts off", notify)) notify = !notify;
            var c = d.Context;
            GUI.Label(new Rect(10, 35, 340, 20),
                $"Seed {d.Seed}   Tick {d.Tick}    NPCs {c.Traffic?.Active}/{c.Traffic?.Target}", normal);
            GUI.Label(new Rect(10, 55, 340, 20),
                $"{d.Balance:F1}/{d.Capacity} pts    {d.Reserved} reserved    +{d.Regeneration:F2}/s", normal);
            GUI.Label(new Rect(10, 75, 340, 20), c.Gps?.HasEta == true
                ? $"ETA   True {Seconds(c.Gps.ActualEta)}    Reported {Seconds(c.Gps.Eta)}"
                : "ETA unavailable", normal);
            GUI.Label(new Rect(10, 95, 340, 20), $"Target ETA {Seconds(c.Eta)}    Slack {Seconds(c.Slack)}", normal);
            GUI.Label(new Rect(10, 117, 340, 20),
                $"Intensity {d.Intensity}   /   {Preset(d.Intensity)}", title);
            int intensity = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(10, 141, 340, 18), d.Intensity, 0, 100));
            if (intensity != d.Intensity) d.Command("Intensity", value: intensity);
            for (int i = 0; i < Presets.Length; ++i)
                if (Press(10 + i * 69, 161, 64, (i * 25).ToString(), d.Intensity == i * 25))
                    d.Command("Intensity", value: i * 25);

            if (Press(10, 191, 106, "Unlimited pts", d.Unlimited)) d.Command("Unlimited", value: d.Unlimited ? 0 : 1);
            if (Press(120, 191, 120, "Ignore cooldown", d.IgnoreCooldown)) d.Command("Cooldown", value: d.IgnoreCooldown ? 0 : 1);
            if (Press(244, 191, 106, "Ignore relief", d.IgnoreRelief)) d.Command("Relief", value: d.IgnoreRelief ? 0 : 1);
            if (Press(10, 221, 83, "Override %", d.Overrides)) d.Command("Override", value: d.Overrides ? 0 : 1);
            if (Press(97, 221, 74, "Disable All")) d.Command("All");
            if (Press(175, 221, 58, "Max All")) d.Command("All", value: 100);
            if (Press(237, 221, 113, "Restore Defaults")) d.Command("Defaults");
            if (Press(10, 251, 106, "Clear active")) d.Command("Clear");
            if (Press(120, 251, 120, "Export log")) Export(d);
            bool reset = Press(244, 251, 106, "Restart");

            RefreshToast(d);
            if (d.Tick >= exportUntil) exportStatus = null;
            Fill(new Rect(10, 282, 340, 98), Surface);
            string state = !d.Enabled || d.Intensity == 0 ? "Starts blocked — Director off or intensity zero"
                : $"Opportunities {d.Opportunities}   /   Started {d.Starts}\n{c.Reason}\n{d.LastReason}";
            GUI.Label(new Rect(16, 284, 328, 94), Toast?.ToString() ?? exportStatus ?? state, Toast != null ? alert : normal);
            if (Press(10, 386, 106, $"Powers {d.Powers.Count}", tab == 0)) tab = 0;
            if (Press(120, 386, 120, $"Effects {d.Active.Count}", tab == 1)) tab = 1;
            if (Press(244, 386, 106, $"Feed {d.Events.Count}", tab == 2)) tab = 2;
            if (tab == 2)
            {
                GUI.Label(new Rect(10, 416, 230, 25), $"Earlier entries dropped: {d.Sequence - d.Events.Count}", normal);
                if (Press(244, 416, 106, "Follow latest", follow)) follow = !follow;
            }
            else
            {
                string hint = tab == 1 ? $"Tick {d.Tick}   /   Pending, active and draining"
                    : d.Overrides ? "Override active   /   Changes apply to future rolls" : "Move a slider to enable probability overrides";
                GUI.Label(new Rect(10, 416, 340, 25), hint, d.Overrides ? alert : normal);
            }

            DrawRows(d, new Rect(10, 446, 340, rect.height - 456));
            GUI.EndGroup();
            if (reset) restart();
        }

        private void DrawRows(GodDirector d, Rect area)
        {
            const int width = 316;
            int count = tab == 0 ? d.Powers.Count : tab == 1 ? d.Active.Count : d.Events.Count;
            int height = tab == 0 ? 150 : tab == 1 ? 132 : 144;
            int bottom = Mathf.Max(0, Mathf.CeilToInt(count * height - area.height));
            if (tab == 2 && follow) scroll[tab].y = bottom;
            scroll[tab] = GUI.BeginScrollView(area, scroll[tab], new Rect(0, 0, width, count * height));
            if (tab == 2 && scroll[tab].y < bottom - 1) follow = false;
            if (count == 0) GUI.Label(new Rect(6, 0, 300, 24), "No entries", normal);

            // Feed history can grow to 1024 entries. Only format visible rows.
            for (int i = 0; i < count; ++i)
            {
                int y = i * height;
                if (tab == 2 && (y + height < scroll[tab].y || y > scroll[tab].y + area.height)) continue;
                Fill(new Rect(0, y, width, height - 4), Surface);
                if (tab == 0)
                {
                    var p = d.Powers[i];
                    int rate = d.Effective(p);
                    GUI.Label(new Rect(6, y + 2, 304, 20), $"{p.Name}   /   {rate}%", title);
                    GUI.Label(new Rect(6, y + 22, 304, 20),
                        $"Normal {d.Normal(p)}%   Base {p.Cost} pts   Cooldown {Seconds(Math.Max(0, p.ReadyAt - d.Tick) * Traffic.Dt)}", normal);
                    GUI.Label(new Rect(6, y + 42, 304, 32),
                        d.Trigger == p.Id ? $"Queued: {p.Status}" : p.Status, d.Trigger == p.Id ? alert : normal);
                    int value = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(6, y + 75, 304, 17), rate, 0, 100));
                    if (value != rate) d.Command("Percent", p.Id, value);
                    if (Press(6, y + 94, 54, "Solo")) d.Command("Solo", p.Id);
                    if (Press(64, y + 94, 130, "Clear and Solo")) d.Command("ClearSolo", p.Id);
                    if (Press(198, y + 94, 112, "Trigger Now")) d.Command("Trigger", p.Id);
                    GUI.Label(new Rect(6, y + 121, 304, 22),
                        $"Held {p.Holds}/{p.Starts}   Seen {p.Encounters}   Missed {p.Misses}", normal);
                }
                else if (tab == 1)
                {
                    var r = d.Active[i];
                    string phase = r.Phase;
                    GUI.Label(new Rect(6, y + 2, 304, 22), $"{phase}   /   {r.Power.Name}", title);
                    GUI.Label(new Rect(6, y + 26, 304, 96),
                        $"{r.Charge}/{r.Cost} pts   {Seconds(Math.Max(0, r.Until - d.Tick) * Traffic.Dt)} left\n{r.Effect.Target}\n{r.Effect.Detail}", normal);
                }
                else
                {
                    var entry = d.Events[i];
                    GUI.Label(new Rect(6, y + 2, 304, height - 8), entry.ToString(), entry.Notify ? alert : normal);
                }
            }
            GUI.EndScrollView();
        }

        private void Export(GodDirector d)
        {
            exportUntil = d.Tick + 160;
            try
            {
                string path = Path.Combine(Application.persistentDataPath, $"Director-{d.Seed}-{d.Tick}-{d.Sequence}.txt");
                File.WriteAllText(path, d.Export());
                exportStatus = "Exported " + path;
                Debug.Log(exportStatus);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                exportStatus = "Export failed: " + e.Message;
            }
        }
    }
}
