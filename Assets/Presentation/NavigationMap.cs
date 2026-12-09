
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Presentation
{
    internal sealed class NavigationMap
    {
        private const int Size = 768;
        private readonly Texture2D texture = new(Size, Size, TextureFormat.RGBA32, true);
        private readonly Color32[] pixels = new Color32[Size * Size];
        private readonly City city;
        private readonly RoadNetwork graph;
        private int[] route;
        private PlayerRoute plan;
        private int incoming = -2, sampled = -1;
        private TrafficSample reported;
        private bool diagnostics;
        private static readonly Color Background = new(.055f, .095f, .119f);

        public NavigationMap(City city, RoadNetwork graph)
        {
            this.city = city;
            this.graph = graph;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
        }

        public void Dispose() => Object.Destroy(texture);

        public void InvalidateRoute() => incoming = -2;

        public void Draw(Rect map, Navigation navigation, Traffic traffic, int selected, bool debug,
            Vector3 position, Vector3 forward, Vector3 destination)
        {
            if (Event.current.type != EventType.Repaint) return;
            Prepare(navigation, traffic, selected, debug);
            GUI.BeginGroup(map);
            var local = new Rect(0, 0, map.width, map.height);
            GUI.DrawTexture(local, texture);
            Vector2 work = ScreenPoint(destination, local);
            GUI.color = new Color(1f, .71f, .27f);
            GUI.DrawTexture(new Rect(work.x - 5, work.y - 5, 10, 10), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(work.x - 34, work.y + 5, 63, 20), "WORK");
            var at = ScreenPoint(position, local);
            var bearing = new Vector2(forward.x, -forward.z).normalized;
            if (bearing == Vector2.zero) bearing = Vector2.up;
            // Local group clipping is kept intact. No IMGUI matrix changes for map primitives.
            for (int i = -5; i <= 8; i++)
            {
                float width = Mathf.Lerp(5, 0, (i + 5) / 13f);
                var across = new Vector2(bearing.y, -bearing.x);
                for (int j = -Mathf.CeilToInt(width); j <= Mathf.CeilToInt(width); j++)
                {
                    var p = at + bearing * i + across * j;
                    GUI.DrawTexture(new Rect(p.x, p.y, 1.65f, 1.65f), Texture2D.whiteTexture);
                }
            }
            GUI.Label(new Rect(9, 4, 54, 22), "N ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â€šÂ¬Ã‚Â ÃƒÂ¢Ã¢â€šÂ¬Ã‹Å“");
            GUI.Label(new Rect(9, map.height - 24, map.width - 18, 22),
                debug ? "Traffic density" : city.IsFreewayRevolution ? "Freeway  /  Arterial  /  Local" : "I-5  /  Arterial  /  Local");
            GUI.EndGroup();
        }

        private void Prepare(Navigation navigation, Traffic traffic, int selected, bool debug)
        {
            int[] active = navigation.Routes.Length > selected ? navigation.Routes[selected] : null;
            var activePlan = navigation.Plans[selected];
            int sample = traffic.Tick / 40;
            if (active != route || activePlan?.Legs[0].DepartureLane != plan?.Legs[0].DepartureLane ||
                (activePlan?.FirstConnectorRemaining >= 0) != (plan?.FirstConnectorRemaining >= 0) ||
                incoming != navigation.MatchedLane || diagnostics != debug ||
                (debug ? sampled != sample : reported != navigation.ReportedTraffic))
            {
                route = active;
                plan = activePlan;
                incoming = navigation.MatchedLane;
                diagnostics = debug;
                sampled = sample;
                reported = navigation.ReportedTraffic;
                Raster(navigation, traffic);
            }
        }

        public void Composite(Color32[] frame, int width, int height, bool expanded, Navigation navigation,
            Traffic traffic, int choice, Vector3 position, Vector3 heading, Vector3 destination)
        {
            Prepare(navigation, traffic, choice, false);
            float scale = Mathf.Clamp(height / 900f, .68f, 1.35f);
            int size = Mathf.RoundToInt((expanded ? Mathf.Min(600, height / scale - 125) : 242) * scale);
            int left = width - size - Mathf.RoundToInt(20 * scale);
            int bottom = height - size - Mathf.RoundToInt(18 * scale);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                frame[(bottom + y) * width + left + x] = pixels[(y * Size / size) * Size + x * Size / size];
            var work = Pixel(CityGeometry.Numeric(destination)) * size / Size;
            Stamp(work, new Color(1f, .71f, .27f), 5);
            var at = Pixel(CityGeometry.Numeric(position)) * size / Size;
            var bearing = new Vector2(heading.x, heading.z).normalized;
            if (bearing == Vector2.zero) bearing = Vector2.up;
            var across = new Vector2(bearing.y, -bearing.x);
            for (int i = -5; i <= 8; i++)
            for (int j = -5; j <= 5; j++)
                if (Mathf.Abs(j) <= Mathf.Lerp(5, 0, (i + 5) / 13f))
                    Stamp(at + bearing * i + across * j, Color.white, 1);

            void Stamp(Vector2 point, Color32 color, int radius)
            {
                int x = Mathf.Clamp(Mathf.RoundToInt(point.x), 9, size - 10);
                int y = Mathf.Clamp(Mathf.RoundToInt(point.y), 9, size - 10);
                for (int dx = -radius; dx <= radius; dx++)
                for (int dy = -radius; dy <= radius; dy++)
                    frame[(bottom + y + dy) * width + left + x + dx] = color;
            }
        }

        private void Raster(Navigation navigation, Traffic traffic)
        {
            System.Array.Fill(pixels, (Color32)Background);
            for (int kind = 0; kind < 3; kind++)
            for (int i = 0; i < city.Streets.Count; i++)
            {
                var street = city.Streets[i];
                int category = street.Freeway || street.Elevated ? 2 : street.Class == RoadClass.Arterial ||
                    street.Class == RoadClass.Unclassified && street.Speed >= 17 ? 1 : 0;
                if (category != kind) continue;
                Color color = kind == 2 ? new(.35f, .68f, .94f) : kind == 1 ?
                    new(.72f, .76f, .72f) : new(.42f, .51f, .52f);
                float load = 0;
                if (diagnostics || kind > 0)
                {
                    foreach (int laneId in graph.Outgoing[street.From])
                    {
                        var lane = graph.Lanes[laneId];
                        if (lane.Road != i) continue;
                        load = Mathf.Max(load, diagnostics
                            ? traffic.Count(laneId) * 30 / lane.Length
                            : (navigation.Cost(laneId) * lane.Speed / lane.Length - 1.3f) / 2.7f);
                    }
                }
                if (kind == 2) Path(street.Center, 6, new Color(.15f, .30f, .51f));
                Path(street.Center, kind + 2, Color.Lerp(color, new Color(.93f, .40f, .28f), Mathf.Clamp01(load)));
            }
            if (plan != null)
            {
                var color = new Color(.26f, .98f, .76f);
                for (int i = 0; i < plan.Legs.Count; i++)
                {
                    var leg = plan.Legs[i];
                    int previous = i == 0 ? -1 : plan.Legs[i - 1].DepartureLane;
                    if (previous >= 0)
                    {
                        var connector = graph.Movement(previous, leg.EntryLane);
                        float start = i == 1 && plan.FirstConnectorRemaining >= 0
                            ? connector.Length - plan.FirstConnectorRemaining : 0;
                        LanePath(connector, start, connector.Length, color);
                    }
                    if (i == 0 && plan.FirstConnectorRemaining >= 0) continue;
                    int lane = leg.EntryLane;
                    float along = i == 0 ? plan.StartAlong : 0;
                    foreach (var change in leg.LaneChanges)
                    {
                        var from = graph.Lanes[lane];
                        LanePath(from, along, change.StartAlong, color);
                        Segment(from.At(change.StartAlong, out _), graph.Lanes[change.ToLane].At(change.TargetAlong, out _), 4, color);
                        lane = change.ToLane;
                        along = change.TargetAlong;
                    }
                    LanePath(graph.Lanes[lane], along, graph.Lanes[lane].Length, color);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(true);
        }

        private void LanePath(Lane lane, float start, float end, Color color)
        {
            if (end <= start) return;
            var previous = lane.At(start, out _);
            for (int i = 1; i < lane.Points.Length && lane.Distances[i] < end; i++)
            {
                if (lane.Distances[i] <= start) continue;
                Segment(previous, lane.Points[i], 4, color);
                previous = lane.Points[i];
            }
            Segment(previous, lane.At(end, out _), 4, color);
        }

        private void Path(N3[] points, int radius, Color32 color)
        {
            for (int i = 1; i < points.Length; i++) Segment(points[i - 1], points[i], radius, color);
        }

        private void Segment(N3 start, N3 end, int radius, Color32 color)
        {
            var a = Pixel(start);
            var b = Pixel(end);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b)));
            for (int j = 0; j <= steps; j++)
            {
                var p = Vector2.Lerp(a, b, (float)j / steps);
                for (int x = -radius; x <= radius; x++)
                for (int y = -radius; y <= radius; y++)
                {
                    int px = (int)p.x + x, py = (int)p.y + y;
                    if ((uint)px < Size && (uint)py < Size) pixels[py * Size + px] = color;
                }
            }
        }

        private Vector2 Pixel(N3 p) => new(
            (p.X + city.WorldHalfSize) / (city.WorldHalfSize * 2) * (Size - 1),
            (p.Z + city.WorldHalfSize) / (city.WorldHalfSize * 2) * (Size - 1));

        private Vector2 ScreenPoint(Vector3 p, Rect bounds) => new(
            Mathf.Clamp(((p.x / city.WorldHalfSize) + 1) * .5f * bounds.width, 10, bounds.width - 10),
            Mathf.Clamp((1 - (p.z / city.WorldHalfSize + 1) * .5f) * bounds.height, 10, bounds.height - 10));
    }
}
