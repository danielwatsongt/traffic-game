using System;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Commute.Presentation
{
    internal sealed class NavigationMap
    {
        private const int Size = 512;
        private const float RefreshSeconds = 1f / 15;
        private static readonly Color32 Background = new Color(.055f, .085f, .11f);
        private static readonly Color32 Casing = new Color(.025f, .045f, .065f);
        private static readonly Color32 Route = new Color(.26f, 1f, .77f);
        private static readonly Color32 Destination = new Color(1f, .79f, .35f);
        private static readonly Color32 Slow = new Color(1f, .59f, .25f);
        private static readonly Color32 Heavy = new Color(.98f, .34f, .32f);
        private static readonly Color32[] RoadColors =
        {
            new Color(.33f, .41f, .46f), new Color(.63f, .70f, .73f),
            new Color(.44f, .66f, .83f), new Color(.53f, .76f, .97f)
        };
        private static readonly int[] RoadWidths = { 1, 2, 2, 3 };
        private static readonly float[] ManualSpans = { 450, 750, 1200, 1850, 2700 };
        private static readonly Vector2 MapCenter = new((Size - 1) * .5f, (Size - 1) * .5f);
        private readonly Texture2D texture = new(Size, Size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        private readonly Color32[] basePixels = new Color32[Size * Size];
        private readonly Color32[] pixels = new Color32[Size * Size];
        private readonly float[] bridgeHeights = new float[Size * Size];
        private readonly NavigationMapGeometry geometry;
        private readonly RoadNetwork graph;
        private readonly N3[][] tracks;
        private readonly Vector2 cityCenter;
        private readonly float citySpan;
        private readonly float[] roadPace;
        private TrafficSample report;
        private PlayerRoute renderedRoute;
        private int renderedRouteRevision;
        private bool renderedRecalculation;
        private MapView renderedView;
        private Vector2 renderedPlayer, renderedHeading, renderedWork, workMarker;
        private bool baseReady, frameReady, renderedFullCity, upload, headingUp = true;
        private int manualZoom = -1;
        private float autoSpan = AutoSpan(0), nextRefresh;

        internal readonly struct OverlayLayout
        {
            public readonly Rect ZoomOut, ZoomIn, Auto, Orientation, Mode;
            public readonly Rect Legend, Traffic, AwaitingReport, SlowSwatch, SlowLabel,
                HeavySwatch, HeavyLabel, NorthLabel, Compass;

            public OverlayLayout(Rect map, bool fullCity)
            {
                float legendY = map.height - 22;
                Legend = new Rect(0, legendY, map.width, 22);
                Traffic = new Rect(6, legendY, 45, 22);
                AwaitingReport = new Rect(51, legendY, 100, 22);
                SlowSwatch = new Rect(51, legendY + 9, 10, 3);
                SlowLabel = new Rect(64, legendY, 43, 22);
                HeavySwatch = new Rect(107, legendY + 9, 10, 3);
                HeavyLabel = new Rect(120, legendY, 48, 22);
                NorthLabel = new Rect(map.width - 37, legendY, 15, 22);
                Compass = new Rect(map.width - 21, legendY + 4, 14, 14);

                ZoomOut = new Rect(5, 5, 26, 25);
                ZoomIn = new Rect(34, 5, 26, 25);
                Auto = new Rect(63, 5, 65, 25);
                Orientation = new Rect(map.width - 85, 5, 80, 25);
                // Put City above the legend when its usual slot would crowd the Heavy label.
                float cityX = map.width - 108;
                float cityY = cityX < HeavyLabel.xMax + 4 ? legendY - 24 : legendY + 1;
                Mode = fullCity ? new Rect(5, 5, 108, 25) : new Rect(cityX, cityY, 66, 20);
            }

            public Rect WorkLabel(Vector2 marker)
            {
                const float height = 20;
                float y = marker.y > Legend.yMin - 23 ? marker.y - height : marker.y + 3;
                var label = new Rect(Mathf.Clamp(marker.x - 19, 2, Legend.width - 44),
                    Mathf.Clamp(y, ZoomOut.yMax, Legend.yMin - height), 44, height);
                if (label.Overlaps(Mode)) label.y = Mode.yMin - height;
                return label;
            }
        }

        private readonly struct MapView
        {
            public readonly Vector2 Center, Up;
            public readonly float Span;

            public MapView(Vector2 center, Vector2 up, float span) => (Center, Up, Span) = (center, up, span);

            public float Scale => (Size - 1) / Span;
            public Vector2 Right => new(Up.y, -Up.x);
            public Vector2 Direction(Vector2 v) => new(Vector2.Dot(v, Right), Vector2.Dot(v, Up));
            public Vector2 Project(Vector2 point) => MapCenter + Direction(point - Center) * Scale;
        }

        public NavigationMap(City city, RoadNetwork graph)
        {
            geometry = new NavigationMapGeometry(city);
            this.graph = graph;
            if (graph.Rail != null)
            {
                tracks = new N3[graph.Rail.Lines][];
                // Separate display geometry. Railway alignments never enter the route graph.
                for (int i = 0; i < tracks.Length; i++)
                {
                    float length = graph.Rail.LineLength(i);
                    int segments = Mathf.CeilToInt(length / 22);
                    var track = tracks[i] = new N3[segments + 1];
                    for (int j = 0; j <= segments; j++)
                        track[j] = graph.Rail.LinePoint(i, length * j / segments, 0);
                }
            }
            if (city.IsBreakwater)
            {
                // Hidden gateway staging tails are not part of the player map.
                cityCenter = Vector2.zero;
                citySpan = 12000 * 1.08f;
                roadPace = new float[geometry.Roads.Length];
                return;
            }
            var max = Vector2.one * city.WorldHalfSize;
            var min = -max;
            foreach (var road in geometry.Roads)
            {
                min = Vector2.Min(min, road.Bounds.min);
                max = Vector2.Max(max, road.Bounds.max);
            }
            cityCenter = (min + max) * .5f;
            citySpan = Mathf.Max(max.x - min.x, max.y - min.y) * 1.08f;
            roadPace = new float[geometry.Roads.Length];
        }

        public void Dispose() => Object.Destroy(texture);

        public void InvalidateRoute() => frameReady = false;

        internal static float AutoSpan(float speed) => Mathf.Lerp(750, 2050, Mathf.InverseLerp(2, 37, speed));

        public void UpdateSpeed(float speed, float deltaTime) =>
            autoSpan = Mathf.Lerp(autoSpan, AutoSpan(speed), 1 - Mathf.Exp(-3 * deltaTime));

        public bool Draw(Rect map, Navigation navigation, bool fullCity, Vector3 position,
            Vector3 forward, Vector3 destination, bool recalculating)
        {
            GUI.BeginGroup(map);
            var local = new Rect(0, 0, map.width, map.height);
            var overlay = new OverlayLayout(local, fullCity);
            if (Event.current.type == EventType.Repaint)
            {
                Prepare(navigation, fullCity, position, forward, destination, recalculating, capture: false);
                if (upload)
                {
                    texture.SetPixels32(pixels);
                    texture.Apply(false);
                    upload = false;
                }
                GUI.DrawTexture(local, texture);
                var p = workMarker / (Size - 1);
                GUI.Label(overlay.WorkLabel(new Vector2(p.x * local.width, (1 - p.y) * local.height)),
                    navigation.Destination == null ? "Work" : "Stop");
                DrawLegend(overlay);
            }
            bool toggleCity = DrawControls(overlay, fullCity);
            GUI.EndGroup();
            return toggleCity;
        }

        private bool DrawControls(OverlayLayout overlay, bool fullCity)
        {
            if (fullCity)
                return GUI.Button(overlay.Mode, "Local view [M]");

            bool enabled = GUI.enabled;
            GUI.enabled = enabled && manualZoom != 0;
            if (GUI.Button(overlay.ZoomOut, "−")) ChangeZoom(-1);
            GUI.enabled = enabled && manualZoom != ManualSpans.Length - 1;
            if (GUI.Button(overlay.ZoomIn, "+")) ChangeZoom(1);
            GUI.enabled = enabled;
            if (GUI.Button(overlay.Auto, manualZoom < 0 ? "Auto on" : "Auto off"))
            {
                manualZoom = -1;
                frameReady = false;
            }
            if (GUI.Button(overlay.Orientation, headingUp ? "Heading up" : "North up"))
            {
                headingUp = !headingUp;
                frameReady = false;
            }
            return GUI.Button(overlay.Mode, "City [M]");
        }

        private void ChangeZoom(int direction)
        {
            if (manualZoom < 0)
            {
                manualZoom = Array.BinarySearch(ManualSpans, autoSpan);
                if (manualZoom < 0) manualZoom = direction > 0 ? ~manualZoom - 1 : ~manualZoom;
                else manualZoom -= direction;
            }
            else manualZoom -= direction;
            manualZoom = Mathf.Clamp(manualZoom, 0, ManualSpans.Length - 1);
            frameReady = false;
        }

        private void DrawLegend(OverlayLayout overlay)
        {
            GUI.Box(overlay.Legend, "");
            GUI.Label(overlay.Traffic, "Traffic");
            if (report == null)
            {
                GUI.Label(overlay.AwaitingReport, "Awaiting report");
            }
            else
            {
                Swatch(overlay.SlowSwatch, overlay.SlowLabel, Slow, "Slow");
                Swatch(overlay.HeavySwatch, overlay.HeavyLabel, Heavy, "Heavy");
            }
            var north = renderedView.Direction(Vector2.up);
            north.y = -north.y;
            var across = new Vector2(north.y, -north.x);
            var origin = overlay.Compass.center;
            GUI.Label(overlay.NorthLabel, "N");
            for (int i = -5; i <= 5; i++) CompassPixel(origin + north * i);
            for (int i = 1; i <= 4; i++)
            {
                CompassPixel(origin + north * (5 - i) + across * i);
                CompassPixel(origin + north * (5 - i) - across * i);
            }

            static void CompassPixel(Vector2 p) =>
                GUI.DrawTexture(new Rect(p.x - .75f, p.y - .75f, 1.5f, 1.5f), Texture2D.whiteTexture);

            static void Swatch(Rect swatch, Rect bounds, Color color, string label)
            {
                GUI.DrawTexture(swatch, Texture2D.whiteTexture, ScaleMode.StretchToFill,
                    true, 0, color, 0, 0);
                GUI.Label(bounds, label);
            }
        }

        public void Composite(Color32[] frame, int width, int height, RectInt map, Navigation navigation,
            bool fullCity, Vector3 position, Vector3 heading, Vector3 destination, bool recalculating = false)
        {
            if (map.width < 20 || map.height < 20) return;
            Prepare(navigation, fullCity, position, heading, destination, recalculating, capture: true);
            int bottom = height - map.yMax;
            for (int y = Mathf.Max(0, bottom); y < Mathf.Min(height, bottom + map.height); y++)
            {
                float ty = TextureCoordinate(y - bottom, map.height);
                int row = (int)ty * Size;
                int next = Mathf.Min(row + Size, pixels.Length - Size);
                for (int x = Mathf.Max(0, map.x); x < Mathf.Min(width, map.xMax); x++)
                {
                    float tx = TextureCoordinate(x - map.x, map.width);
                    int col = (int)tx;
                    int right = Mathf.Min(col + 1, Size - 1);
                    var low = Color32.Lerp(pixels[row + col], pixels[row + right], tx - col);
                    var high = Color32.Lerp(pixels[next + col], pixels[next + right], tx - col);
                    frame[y * width + x] = Color32.Lerp(low, high, ty - (int)ty);
                }
            }

            static float TextureCoordinate(int index, int span) => Mathf.Clamp((index + .5f) * Size / span - .5f, 0, Size - 1);
        }

        private void Prepare(Navigation navigation, bool fullCity, Vector3 position, Vector3 forward,
            Vector3 destination, bool recalculating, bool capture)
        {
            var player = new Vector2(position.x, position.z);
            var heading = new Vector2(forward.x, forward.z).normalized;
            if (heading == Vector2.zero) heading = Vector2.up;
            var work = navigation.Destination is { } stop ? new Vector2(stop.Position.X,stop.Position.Z) :
                new Vector2(destination.x, destination.z);
            var up = !fullCity && headingUp ? heading : Vector2.up;
            float span = fullCity ? citySpan : manualZoom < 0 ? autoSpan : ManualSpans[manualZoom];
            var center = fullCity ? cityCenter : player + (headingUp ? up * (span * .12f) : Vector2.zero);
            var view = new MapView(center, up, span);
            if (renderedRecalculation != recalculating) frameReady = false;
            renderedRecalculation = recalculating;
            // The road graph ends at Work. On the signed final block,
            // never draw a loop back to that node or off-road recovery
            // toward it. The driveway and actual lot perimeter take over.
            var site = navigation.Destination == null ? graph.Workplace : null;
            var p = site?.Local(new N3(position.x, position.y, position.z)) ?? default;
            bool inLot = site != null && site.Inside(p);
            bool onApproach = site != null && navigation.MatchedLane == site.Approach.Id &&
                p.X <= 1 && p.X >= -site.Along - 3;
            var route = recalculating || inLot || onApproach ? null : navigation.ActiveRoute;
            bool newReport = report != navigation.ReportedTraffic;
            bool newSelection = renderedRouteRevision != navigation.RouteRevision || (renderedRoute == null) != (route == null);
            float now = Time.unscaledTime;
            if (!capture && frameReady && !newReport && !newSelection && renderedFullCity == fullCity && now < nextRefresh) return;

            bool newView = view.Center != renderedView.Center || view.Up != renderedView.Up || view.Span != renderedView.Span;
            if (newReport || !baseReady) UpdatePace(navigation);
            if (newReport || newView || !baseReady)
            {
                renderedView = view;
                DrawRoads();
                baseReady = true;
            }
            if (!frameReady || newReport || newView || route != renderedRoute || player != renderedPlayer ||
                heading != renderedHeading || work != renderedWork)
            {
                Array.Copy(basePixels, pixels, pixels.Length);
                DrawRoute(route, casing: true);
                DrawRoute(route, casing: false);
                if (inLot || onApproach)
                {
                    void Edge(int a, int b, int c, int d) =>
                        Line(site.World(a, b), site.World(c, d), 2, Casing, pixels);
                    Edge(-9, 5, -9, 40);
                    Edge(-9, 40, 66, 40);
                    Edge(66, 40, 66, 5);
                    Edge(66, 5, 7, 5);
                    if (onApproach)
                    {
                        Line(site.World(p.X, 0), site.Origin, 4, Route, pixels);
                        Line(site.Origin, site.World(0, 8), 4, Route, pixels);
                    }
                }
                else if (!recalculating) DrawRecovery(navigation, position);
                DrawMarkers(player, heading, work);
                upload = frameReady = true;
                renderedRoute = route;
                renderedPlayer = player;
                renderedHeading = heading;
                renderedWork = work;
            }
            renderedRouteRevision = navigation.RouteRevision;
            renderedFullCity = fullCity;
            // An audit frame can use a different viewport from the live HUD.
            nextRefresh = capture ? now : now + RefreshSeconds;
        }

        private void UpdatePace(Navigation navigation)
        {
            report = navigation.ReportedTraffic;
            Array.Clear(roadPace, 0, roadPace.Length);
            if (report == null) return;
            foreach (var lane in graph.Lanes)
            {
                // Remove recurring signal wait, retaining queueing, low speeds and provider cost changes.
                float seconds = navigation.Cost(lane.Id) - report[lane.Id].SignalDelaySeconds;
                roadPace[lane.Road] = Mathf.Max(roadPace[lane.Road], seconds * lane.Speed / lane.Length);
            }
        }

        private Color32 RoadColor(int road)
        {
            float pace = roadPace[road];
            return pace >= 1.65f ? Heavy : pace >= 1.22f ? Slow : RoadColors[geometry.Roads[road].Class];
        }

        private void DrawWater()
        {
            Color32 water = new Color32(21, 72, 94, 255);
            if (renderedView.Center.x - renderedView.Span * .72f < -2900)
            {
                Survey(BreakwaterLand.Coastline, water);
                Survey(BreakwaterLand.Island, Background);
            }
            if (Mathf.Abs(renderedView.Center.y + 300) <= renderedView.Span * .72f + 350)
            {
                Span<Vector2> banks = stackalloc Vector2[124];
                for (int i = 0; i < 62; i++)
                {
                    float x = -3150 + i * 150, z = BreakwaterLand.RiverZ(x);
                    banks[i] = renderedView.Project(new Vector2(x, z - 60));
                    banks[banks.Length - 1 - i] = renderedView.Project(new Vector2(x, z + 60));
                }
                FillPolygon(banks, water);
            }

            void Survey(ReadOnlySpan<System.Numerics.Vector2> survey, Color32 ink)
            {
                Span<Vector2> points = stackalloc Vector2[survey.Length];
                for (int i = 0; i < points.Length; i++)
                    points[i] = renderedView.Project(new Vector2(survey[i].X - 6000, survey[i].Y - 5000));
                FillPolygon(points, ink);
            }
        }

        private void FillPolygon(ReadOnlySpan<Vector2> points, Color32 color)
        {
            Span<int> edges = stackalloc int[points.Length];
            float low = Size, high = -1;
            foreach (var p in points)
            {
                low = Mathf.Min(low, p.y);
                high = Mathf.Max(high, p.y);
            }
            int last = Mathf.Min(Size - 1, Mathf.FloorToInt(high));
            for (int y = Mathf.Max(0, Mathf.CeilToInt(low)); y <= last; y++)
            {
                var a = points[^1];
                int count = 0;
                foreach (var b in points)
                {
                    if ((a.y <= y) != (b.y <= y))
                    {
                        int x = Mathf.Clamp(Mathf.CeilToInt(a.x + (y - a.y) * (b.x - a.x) / (b.y - a.y)), 0, Size);
                        int k = count++;
                        while (k > 0 && edges[k - 1] > x)
                        {
                            edges[k] = edges[k - 1];
                            k--;
                        }
                        edges[k] = x;
                    }
                    a = b;
                }
                for (int i = 1; i < count; i += 2)
                    for (int x = edges[i - 1]; x < edges[i]; x++) basePixels[y * Size + x] = color;
            }
        }

        private void DrawRoads()
        {
            Array.Fill(basePixels, Background);
            Array.Fill(bridgeHeights, float.NegativeInfinity);
            if (graph.IsBreakwater) DrawWater();
            if (graph.Rail != null)
            {
                for (int i = 0; i < tracks.Length; i++)
                {
                    var track = tracks[i];
                    Color32 color = i == 0 ? new Color32(181, 131, 99, 255) : new Color32(162, 154, 206, 255);
                    for (int j = 1; j < track.Length; j++)
                        Line(track[j - 1], track[j], j % 2, color, basePixels);
                }
                for (int line = 1; line < tracks.Length; line++)
                foreach (float station in graph.Rail.LineStations(line))
                    Dot(renderedView.Project(NavigationMapGeometry.Horizontal(graph.Rail.LinePoint(line, station, 0))),
                        4, new Color32(202, 188, 255, 255), basePixels);
            }
            float reach = renderedView.Span * .74f;
            var center = renderedView.Center;
            for (int category = 0; category < RoadColors.Length; category++)
            for (int i = 0; i < geometry.Roads.Length; i++)
            {
                var road = geometry.Roads[i];
                if (road.Class != category || road.Bounds.xMin > center.x + reach || road.Bounds.xMax < center.x - reach ||
                    road.Bounds.yMin > center.y + reach || road.Bounds.yMax < center.y - reach) continue;
                var color = RoadColor(i);
                for (int j = 1; j < road.Points.Length; j++)
                    Line(road.Points[j - 1], road.Points[j], RoadWidths[category], color, basePixels);
            }
            foreach (var bridge in geometry.Bridges)
            {
                var p = renderedView.Project(NavigationMapGeometry.Horizontal(bridge.Point));
                if (p.x < -16 || p.x > Size + 16 || p.y < -16 || p.y > Size + 16) continue;
                DrawBridge(bridge, casing: true);
                DrawBridge(bridge, casing: false);
            }
        }

        private void DrawBridge(NavigationMapGeometry.Bridge bridge, bool casing)
        {
            var road = geometry.Roads[bridge.Road];
            int width = RoadWidths[road.Class] + (casing ? 2 : 0);
            var color = casing ? Casing : RoadColor(bridge.Road);
            float clearance = casing ? (bridge.Point.Y - bridge.LowerHeight) * .5f : float.PositiveInfinity;
            // Keep the casing close to the crossing so it doesn't cut adjacent ramps in the overview.
            float length = Mathf.Lerp(8, 4, bridge.Angle) / renderedView.Scale;
            Half(bridge.Segment, 1);
            Half(bridge.Segment - 1, -1);

            void Half(int index, int direction)
            {
                float left = length;
                var from = bridge.Point;
                for (; index >= 0 && index < road.Points.Length && left > 0; index += direction)
                {
                    var to = road.Points[index];
                    float length = NavigationMapGeometry.Horizontal(to - from).magnitude;
                    if (length <= .001f) continue;
                    Line(from, N3.Lerp(from, to, Mathf.Min(left / length, 1)), width, color, basePixels, clearance);
                    left -= length;
                    from = to;
                }
            }
        }

        private void DrawRoute(PlayerRoute route, bool casing)
        {
            if (route == null) return;
            int radius = casing ? 6 : 4;
            var color = casing ? Casing : Route;
            for (int i = 0; i < route.Legs.Count; i++)
            {
                var leg = route.Legs[i];
                if (i > 0)
                {
                    var connector = graph.Movement(route.Legs[i - 1].DepartureLane, leg.EntryLane);
                    float start = i == 1 && route.FirstConnectorRemaining >= 0
                        ? connector.Length - route.FirstConnectorRemaining : 0;
                    LanePath(connector, start, connector.Length);
                }
                if (i == 0 && route.FirstConnectorRemaining >= 0) continue;
                int lane = leg.EntryLane;
                float along = i == 0 ? route.StartAlong : 0;
                foreach (var change in leg.LaneChanges)
                {
                    var from = graph.Lanes[lane];
                    LanePath(from, along, change.StartAlong);
                    var end = graph.Lanes[change.ToLane].At(change.TargetAlong, out _);
                    var start = from.At(change.StartAlong, out _);
                    Segment(N3.Lerp(start, end, change.FractionAt(along)), end);
                    lane = change.ToLane;
                    along = change.TargetAlong;
                }
                if (route.Destination?.Facility is { } facility && i == route.Legs.Count - 1)
                {
                    LanePath(graph.Lanes[lane], along, facility.EntryAlong);
                    continue;
                }
                var workplace = route.Destination == null ? graph.Workplace : null;
                if (workplace != null && i == route.Legs.Count - 1 && graph.Lanes[lane].To == graph.Work)
                {
                    if (graph.Lanes[lane].Road == workplace.Approach.Road)
                    {
                        float entry = graph.Lanes[lane].Project(workplace.Origin, out var turn);
                        if (entry > along)
                        {
                            LanePath(graph.Lanes[lane], along, entry);
                            Segment(turn, workplace.World(0, 9));
                            continue;
                        }
                    }
                    LanePath(graph.Lanes[lane], along, graph.Lanes[lane].Length);
                    var link = graph.Movement(lane, workplace.Approach.Id);
                    LanePath(link, 0, link.Length);
                    LanePath(workplace.Approach, 0, workplace.Along);
                    Segment(workplace.Origin, workplace.World(0, 9));
                }
                else LanePath(graph.Lanes[lane], along, graph.Lanes[lane].Length);
            }

            void Segment(N3 from, N3 to) => Line(from, to, radius, color, pixels);

            void LanePath(Lane lane, float start, float end)
            {
                if (end <= start) return;
                var previous = lane.At(start, out _);
                for (int i = 1; i < lane.Points.Length && lane.Distances[i] < end; i++)
                {
                    if (lane.Distances[i] <= start) continue;
                    Segment(previous, lane.Points[i]);
                    previous = lane.Points[i];
                }
                Segment(previous, lane.At(end, out _));
            }
        }

        private void DrawRecovery(Navigation navigation, Vector3 player)
        {
            if (navigation.RecoveryTarget is not { } target) return;
            var from = new N3(player.x, player.y, player.z);
            float length = navigation.RecoveryMeters;
            float dash = Mathf.Max(5, 8 / renderedView.Scale);
            var crossing = navigation.RecoveryCrossing;
            int line = crossing == null ? 0 : graph.IsBreakwater ? crossing.Line : crossing.Light ? 1 : 0;
            float start = crossing == null ? 0 : graph.Rail.Project(line, from);
            for (float d = 0; d < length; d += 2 * dash)
                Line(At(d), At(Mathf.Min(length, d + dash)), 2, Destination, pixels);
            Dot(renderedView.Project(NavigationMapGeometry.Horizontal(target)), 5, Destination, pixels);

            N3 At(float d) => crossing == null ? N3.Lerp(from, target, d / length) :
                graph.Rail.LinePoint(line, Mathf.Lerp(start, crossing.Along, d / length), 0);
        }

        private void DrawMarkers(Vector2 player, Vector2 heading, Vector2 work)
        {
            var at = renderedView.Project(player);
            var bounds = new Rect(17, 48, Size - 34, Size - 96);
            var destination = renderedView.Project(work);
            if (new Rect(0, 0, Size, Size).Contains(destination))
            {
                workMarker = destination;
                Dot(workMarker, 10, Casing, pixels);
                Dot(workMarker, 7, Destination, pixels);
            }
            else
            {
                // Only the arrow needs clearance from map controls.
                var anchor = Vector2.Min(Vector2.Max(at, bounds.min), bounds.max);
                float enter = 0, exit = 1;
                Clip(anchor, destination - anchor, bounds, ref enter, ref exit);
                workMarker = Vector2.Lerp(anchor, destination, exit);
                Arrow(workMarker, (destination - at).normalized, .8f, Destination);
            }
            Arrow(at, renderedView.Direction(heading), 1, Color.white);

            void Arrow(Vector2 center, Vector2 direction, float scale, Color32 color)
            {
                var cross = new Vector2(direction.y, -direction.x);
                Fill(3, Casing);
                Fill(1, color);

                void Fill(int radius, Color32 ink)
                {
                    for (int i = -8; i <= 13; i++)
                    {
                        int half = Mathf.RoundToInt(Mathf.Lerp(8, 0, (i + 8) / 21f));
                        for (int j = -half; j <= half; j++)
                            Dot(center + (direction * i + cross * j) * scale, radius, ink, pixels);
                    }
                }
            }
        }

        private void Line(N3 from, N3 to, int radius, Color32 color, Color32[] target,
            float bridgeClearance = float.PositiveInfinity)
        {
            var a = renderedView.Project(NavigationMapGeometry.Horizontal(from));
            var delta = renderedView.Project(NavigationMapGeometry.Horizontal(to)) - a;
            float enter = 0, exit = 1;
            if (!Clip(a, delta, new Rect(-radius, -radius, Size + 2 * radius, Size + 2 * radius), ref enter, ref exit)) return;
            int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude * (exit - enter)));
            for (int i = 0; i <= steps; i++)
            {
                float t = Mathf.Lerp(enter, exit, (float)i / steps);
                float elevation = Mathf.Lerp(from.Y, to.Y, t);
                Dot(a + delta * t, radius, color, target,
                    target == pixels ? elevation : float.PositiveInfinity, elevation - bridgeClearance);
            }
        }

        private static bool Clip(Vector2 a, Vector2 delta, Rect bounds, ref float enter, ref float exit) =>
            ClipAxis(a.x, delta.x, bounds.xMin, bounds.xMax, ref enter, ref exit) &&
            ClipAxis(a.y, delta.y, bounds.yMin, bounds.yMax, ref enter, ref exit);

        private static bool ClipAxis(float origin, float delta, float min, float max, ref float enter, ref float exit)
        {
            if (Mathf.Abs(delta) < .0001f) return origin >= min && origin <= max;
            float a = (min - origin) / delta, b = (max - origin) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
            return enter <= exit;
        }

        private void Dot(Vector2 p, int radius, Color32 color, Color32[] target,
            float height = float.PositiveInfinity, float bridgeHeight = float.NegativeInfinity)
        {
            int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
            for (int row = Mathf.Max(0, y - radius); row <= Mathf.Min(Size - 1, y + radius); row++)
            for (int col = Mathf.Max(0, x - radius); col <= Mathf.Min(Size - 1, x + radius); col++)
            {
                int dx = col - x, dy = row - y;
                if (dx * dx + dy * dy > radius * radius + radius / 2) continue;
                int index = row * Size + col;
                if (height < bridgeHeights[index]) continue;
                target[index] = color;
                if (bridgeHeight > bridgeHeights[index]) bridgeHeights[index] = bridgeHeight;
            }
        }
    }
}
