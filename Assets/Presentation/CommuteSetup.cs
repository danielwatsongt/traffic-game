using System.Collections;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        internal CommuteSetup Setup { get; private set; }
        private bool configuring, startRequested;
        private int sceneMask;

        private void OpenSetup()
        {
            ready = startRequested = false;
            configuring = true;
            RailClock(false);
            Time.timeScale = 0;
            sceneMask = view.cullingMask;
            view.cullingMask = 0;
            view.backgroundColor = CommuteSetup.Background;
            Setup.ResetTrip(seed, demand, routeChoice);
        }

        private void ReleaseTrip()
        {
            if (player == null) return;
            player.gameObject.SetActive(false);
            Destroy(player.gameObject);
            director.Command("Clear");
            bridge.Dispose();
            player = null;
        }

        private IEnumerator PrepareTraffic()
        {
            ready = false;
            loadingStage = "Preparing traffic";
            do
            {
                // Seed and density edits invalidate only the traffic, not the city.
                // Abandon a stale warmup between batches and debounce typed values.
                while (!Setup.Valid || Time.unscaledTimeAsDouble < Setup.PrepareAfter) yield return null;
                ReleaseTrip();
                seed = int.Parse(Setup.Seed);
                seedEntry = seed.ToString();
                demand = int.Parse(Setup.Population);
                BeginCommute();
                foreach (int active in bridge.WarmUpBatches(600, graph.Trips != null))
                {
                    loadingStage = $"Preparing traffic   {active:N0} / {demand:N0}";
                    yield return null;
                    if (!Setup.Matches(seed, demand)) break;
                }
            } while (!Setup.Matches(seed, demand));

            FinishCommuteSetup();
            navigationMap.InvalidateRoute();
            ready = true;
        }

        internal bool StartCommute()
        {
            if (!configuring || !Ready) return false;
            routeChoice = Setup.Route;
            Setup.Apply(director);
            director.Begin(simulationStartTick);
            pausedSeconds = Time.unscaledTimeAsDouble;
            RefreshNavigation();
            view.cullingMask = sceneMask;
            view.backgroundColor = RenderSettings.fogColor;
            configuring = false;
            Time.timeScale = 1;
            Debug.Log($"COMMUTE start seed={seed} target={demand} route={RouteLabels[routeChoice]} " +
                $"warmup={simulationStartTick} enabled={director.Enabled} intensity={director.Intensity} " +
                $"unlimited={director.Unlimited} ignoreCooldown={director.IgnoreCooldown} ignoreRelief={director.IgnoreRelief}");
            return true;
        }
    }

    // Menu edits are private to this preview. Only the final settings enter the
    // live Director's tick-zero command log, including explicit power percentages.
    internal sealed class CommuteSetup
    {
        internal readonly GodDirector Preview = new DirectorSuite(0).Director;
        internal bool Breakwater;
        internal int Route;
        internal string Seed, Population;
        internal double PrepareAfter;
        internal bool Valid => int.TryParse(Seed, out _) && int.TryParse(Population, out int n) && n >= 0 && n <= 10000;
        internal bool Matches(int seed, int count) => int.TryParse(Seed, out int s) && s == seed &&
            int.TryParse(Population, out int n) && n == count;

        internal void ResetTrip(int seed, int count, int route)
        {
            Seed = seed.ToString();
            Population = count.ToString();
            Route = route;
            PrepareAfter = 0;
            showPowers = false;
        }

        internal void Apply(GodDirector live)
        {
            live.Command("Intensity", value: Preview.Intensity);
            live.Command("Enable", value: Preview.Enabled ? 1 : 0);
            if (Preview.Unlimited) live.Command("Unlimited", value: 1);
            if (Preview.IgnoreCooldown) live.Command("Cooldown", value: 1);
            if (Preview.IgnoreRelief) live.Command("Relief", value: 1);
            if (Preview.Overrides)
                foreach (var power in Preview.Powers) live.Command("Percent", power.Id, power.Percent);
        }

        internal static readonly Color Background = new Color32(12, 25, 34, 255);
        private static readonly Color Card = new Color32(23, 43, 55, 255);
        private static readonly Color Control = new Color32(40, 65, 79, 255);
        private static readonly Color Muted = new Color32(170, 196, 207, 255);
        private static readonly Color Mint = new Color32(110, 236, 198, 255);
        private static readonly Color Green = new Color32(90, 226, 139, 255);
        private static readonly Color Amber = new Color32(255, 196, 104, 255);
        private static readonly int[] Populations = { 1000, 3000, 5000, 10000 };
        private bool showPowers;
        private Vector2 scroll;
        private GUIStyle title, section, label, small, hint, accent, alert, button, chosen, start, field;

        private static GUIStyle Text(int size, Color color, bool bold = false, bool centered = false) => new()
        {
            font = GUI.skin.font, fontSize = size, clipping = TextClipping.Clip,
            fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
            alignment = centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft,
            normal = { textColor = color }, hover = { textColor = color }, active = { textColor = color }
        };

        private void Styles()
        {
            title = Text(38, Color.white, true);
            section = Text(21, Color.white, true);
            label = Text(16, Color.white);
            small = Text(14, Color.white);
            hint = Text(14, Muted);
            accent = Text(14, Mint, true);
            alert = Text(14, Amber, true);
            button = Text(14, Color.white, true, true);
            chosen = Text(14, Background, true, true);
            start = Text(20, Background, true, true);
            field = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 17, alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }, focused = { textColor = Color.white }
            };
        }

        private static void Fill(Rect bounds, Color color, float radius = 5)
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        private bool Press(Rect bounds, string value, bool selected = false)
        {
            var fill = selected ? Mint : Control;
            if (bounds.Contains(Event.current.mousePosition)) fill = Color.Lerp(fill, Color.white, .13f);
            Fill(bounds, fill);
            return GUI.Button(bounds, value, selected ? chosen : button);
        }

        internal bool Draw(bool ready, string stage, string[] routes, float width, float height)
        {
            if (title == null) Styles();
            const float w = 922, h = 606;
            float scale = Mathf.Min(width / (w + 32), height / (h + 32), 1.45f);
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3((width - w * scale) / 2, (height - h * scale) / 2),
                Quaternion.identity, new Vector3(scale, scale, 1));
            try
            {
                GUI.Label(new Rect(0, 0, w, 22), Breakwater ? "BREAKWATER     /     COMMUTE SETUP" : "COMMUTE SETUP", accent);
                GUI.Label(new Rect(-2, 25, w, 48), "Be There in Five", title);
                if (Press(new Rect(w - 100, 33, 100, 35), "Quit")) Application.Quit();

                if (showPowers) Powers();
                else
                {
                    Trip(routes);
                    Director();
                }

                Fill(new Rect(0, 518, w, 2), Control, 0);
                bool valid = Valid;
                bool canStart = ready && valid && !showPowers;
                Fill(new Rect(0, 551, 10, 10), ready && valid ? Green : Muted);
                GUI.Label(new Rect(21, 541, 646, 28), !valid ? "Enter a valid seed and 0 to 10,000 vehicles" :
                    ready ? "Ready to drive" : stage, valid ? label : alert);
                GUI.Label(new Rect(21, 570, 646, 24),
                    $"{routes[Route]}    /    {Population} vehicles    /    Seed {Seed}    /    " +
                    (Preview.Enabled ? $"Intensity {Preview.Intensity}" : "Director off"), hint);
                var rect = new Rect(w - 242, 539, 242, 58);
                if (showPowers)
                {
                    if (Press(rect, "Done", true)) showPowers = false;
                    return false;
                }
                Fill(rect, canStart ? Green : new Color32(84, 105, 116, 255), 7);
                if (canStart) return GUI.Button(rect, "Start", start);
                GUI.Label(rect, "Start", start);
                return false;
            }
            finally { GUI.matrix = previous; }
        }

        private void Trip(string[] routes)
        {
            Fill(new Rect(0, 96, 452, 394), Card, 10);
            GUI.Label(new Rect(24, 115, 305, 32), "Your drive", section);
            GUI.Label(new Rect(24, 168, 280, 24), "GPS route", label);
            for (int i = 0; i < routes.Length; i++)
                if (Press(new Rect(24 + 137 * i, 201, 130, 40), routes[i], Route == i)) Route = i;

            GUI.Label(new Rect(24, 261, 230, 24), "Traffic population", label);
            var population = GUI.TextField(new Rect(330, 256, 98, 32), Population, 5, field);
            for (int i = 0; i < Populations.Length; i++)
                if (Press(new Rect(24 + 103 * i, 298, 95, 38), $"{Populations[i]:N0}", Population == Populations[i].ToString()))
                {
                    GUI.FocusControl(null);
                    population = Populations[i].ToString();
                }
            GUI.Label(new Rect(24, 340, 400, 25), Breakwater ?
                "3,000 light     /     5,000 normal     /     10,000 heavy" : "3,000 normal     /     5,000 heavy", hint);
            GUI.Label(new Rect(24, 388, 219, 37), "Traffic seed", label);
            var seed = GUI.TextField(new Rect(246, 388, 182, 37), Seed, 11, field);
            GUI.Label(new Rect(24, 430, 405, 30), "Keep the seed and population fixed to compare runs.", hint);
            if (seed == Seed && population == Population) return;
            Seed = seed;
            Population = population;
            PrepareAfter = Time.unscaledTimeAsDouble + .35;
        }

        private void Director()
        {
            Fill(new Rect(470, 96, 452, 394), Card, 10);
            GUI.Label(new Rect(494, 115, 282, 32), "Director", section);
            if (Press(new Rect(790, 113, 108, 34), Preview.Enabled ? "Enabled" : "Disabled", Preview.Enabled))
                Preview.Command("Enable", value: Preview.Enabled ? 0 : 1);

            int intensity = Preview.Intensity;
            GUI.Label(new Rect(494, 168, 405, 24), $"Intensity   {intensity}   /   {GodPanel.Preset(intensity)}", label);
            int value = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(494, 200, 404, 22), intensity, 0, 100));
            if (value != intensity) Preview.Command("Intensity", value: value);
            for (int i = 0; i < 5; i++)
                if (Press(new Rect(494 + i * 82, 228, 76, 33), (25 * i).ToString(), Preview.Intensity == 25 * i))
                    Preview.Command("Intensity", value: 25 * i);

            GUI.Label(new Rect(494, 280, 266, 24), "Overrides", label);
            if (Press(new Rect(786, 276, 112, 29), "Reset rules")) Preview.Command("Defaults");
            Rule(494, 133, "Unlimited pts", "Unlimited", Preview.Unlimited);
            Rule(634, 132, "No cooldowns", "Cooldown", Preview.IgnoreCooldown);
            Rule(773, 125, "Ignore relief", "Relief", Preview.IgnoreRelief);
            if (Press(new Rect(494, 371, 404, 40), "Power probabilities", Preview.Overrides)) showPowers = true;
            bool custom = Preview.Overrides || Preview.Unlimited || Preview.IgnoreCooldown || Preview.IgnoreRelief;
            GUI.Label(new Rect(494, 422, 404, 40), !Preview.Enabled || Preview.Intensity == 0 ?
                "Director off. Traffic still runs normally." : custom ? "Custom rules will apply from the first tick." :
                "Standard budget, cooldowns and relief.", custom ? alert : hint);
        }

        private void Rule(float x, float width, string text, string command, bool active)
        {
            if (Press(new Rect(x, 318, width, 36), text, active)) Preview.Command(command, value: active ? 0 : 1);
        }

        private void Powers()
        {
            Fill(new Rect(0, 96, 922, 394), Card, 10);
            GUI.Label(new Rect(24, 111, 310, 34), "Power probabilities", section);
            if (Press(new Rect(486, 111, 140, 34), "Automatic", !Preview.Overrides)) Preview.Command("Override", value: 0);
            if (Press(new Rect(635, 111, 125, 34), "Disable all")) Preview.Command("All");
            if (Press(new Rect(769, 111, 125, 34), "Max all")) Preview.Command("All", value: 100);
            GUI.Label(new Rect(24, 147, 866, 29), Preview.Overrides ?
                "Custom probabilities are fixed. Each power still needs an eligible opportunity." :
                "Automatic probabilities adapt to the drive. Move a slider or select Solo to override.", hint);

            int count = Preview.Powers.Count;
            scroll = GUI.BeginScrollView(new Rect(24, 186, 874, 284), scroll, new Rect(0, 0, 845, count * 42));
            for (int i = 0; i < count; i++)
            {
                var power = Preview.Powers[i];
                int rate = Preview.Effective(power);
                int y = i * 42;
                GUI.Label(new Rect(0, y, 300, 36), power.Name, small);
                int value = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(313, y + 10, 355, 20), rate, 0, 100));
                if (value != rate) Preview.Command("Percent", power.Id, value);
                GUI.Label(new Rect(692, y, 64, 36), $"{rate}%", accent);
                if (Press(new Rect(755, y + 2, 88, 31), "Solo")) Preview.Command("Solo", power.Id);
            }
            GUI.EndScrollView();
        }
    }
}
