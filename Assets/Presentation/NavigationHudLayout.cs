using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("Commute.PlayTests")]

namespace Commute.Presentation
{
    // All rectangles are in IMGUI units with a top-left origin. Apply UiScale once.
    internal readonly struct NavigationHudLayout
    {
        private const float Margin = 16, Gap = 10, Padding = 10, LeftWidth = 360;
        public readonly float UiScale;
        public readonly Rect Status, Tuning, Diagnostics, Panel, Guidance, Map, Preferences, Sizing, Offer;

        public NavigationHudLayout(int pixelWidth, int pixelHeight, float size, bool expanded,
            bool tuning = false, bool diagnostics = false)
        {
            UiScale = Mathf.Min(pixelWidth / 1100f, pixelHeight / 900f, 1.35f);
            float width = pixelWidth / UiScale, height = pixelHeight / UiScale;
            Status = new Rect(Margin, Margin, LeftWidth, 126);
            float toolsY = Status.yMax + Gap;
            float toolsHeight = height - toolsY - Margin;
            float tuningHeight = tuning ? Mathf.Min(660, diagnostics ? (toolsHeight - Gap) / 2 : toolsHeight) : 0;
            Tuning = new Rect(Margin, toolsY, LeftWidth, tuningHeight);
            if (tuning) toolsY = Tuning.yMax + Gap;
            Diagnostics = new Rect(Margin, toolsY, LeftWidth, diagnostics ? height - toolsY - Margin : 0);

            float defaultWidth = width * .27f;
            float baseWidth = expanded ? Mathf.Clamp(width * .60f, 560, 1030) : defaultWidth;
            float panelWidth = Mathf.Clamp(baseWidth * size, 274, width - LeftWidth - 2 * Margin - Gap);
            float x = width - Margin - panelWidth;
            float innerWidth = panelWidth - 2 * Padding;
            float innerX = x + Padding, innerY = Margin + Padding;
            bool wide = expanded || defaultWidth >= 530;
            const float compactGuidanceHeight = 178, footerHeight = 76, offerHeight = 112;
            float maxMapHeight = height - 2 * Margin - Padding - footerHeight - Gap - offerHeight;
            float mapSize = wide
                ? Mathf.Min(innerWidth * .58f, maxMapHeight)
                : Mathf.Min(innerWidth, maxMapHeight - compactGuidanceHeight - Gap);
            if (wide)
            {
                float rowHeight = Mathf.Max(248, mapSize);
                Map = new Rect(innerX + innerWidth - mapSize, innerY, mapSize, mapSize);
                Guidance = new Rect(innerX, innerY, innerWidth - mapSize - Gap, rowHeight);
            }
            else
            {
                Guidance = new Rect(innerX, innerY, innerWidth, compactGuidanceHeight);
                Map = new Rect(innerX + (innerWidth - mapSize) / 2, Guidance.yMax + Gap, mapSize, mapSize);
            }

            float footerY = Mathf.Max(Map.yMax, Guidance.yMax) + Gap;
            Preferences = new Rect(innerX, footerY, innerWidth, 30);
            Sizing = new Rect(innerX, Preferences.yMax + 5, innerWidth, 21);
            Panel = new Rect(x, Margin, panelWidth, Sizing.yMax + Padding - Margin);
            // #40 may draw a non-modal card here while an offer is present.
            Offer = new Rect(x, Panel.yMax + Gap, panelWidth, offerHeight);
        }

        public RectInt MapPixels()
        {
            int size = Mathf.RoundToInt(Map.width * UiScale);
            return new RectInt(Mathf.RoundToInt(Map.x * UiScale), Mathf.RoundToInt(Map.y * UiScale), size, size);
        }
    }
}
