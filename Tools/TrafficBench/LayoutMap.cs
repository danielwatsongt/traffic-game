using System.Globalization;
using System.Numerics;
using System.Xml;
using Commute.Simulation;

internal static class LayoutMap
{
    public static void Write(string destination, City city, RoadNetwork graph)
    {
        const int edge = 780;
        const int resolution = 65;
        using var svg = XmlWriter.Create(destination, new XmlWriterSettings { Indent = true });
        svg.WriteStartElement("svg", "http://www.w3.org/2000/svg");
        Attribute("viewBox", "0 0 1070 876");
        Rectangle(0, 0, 1070, 876, "#f8f5ec");
        Label(26, 39, "The Freeway Revolution", 28);
        Label(26, 63, $"Generated world / seed {city.WorldSeed} / 6 km square", 15);
        svg.WriteStartElement("svg");
        Attribute("x", "26"); Attribute("y", "78"); Attribute("width", "780"); Attribute("height", "780");
        Attribute("viewBox", "0 0 780 780");

        for (int z = 0; z < resolution; z++)
        for (int x = 0; x < resolution; x++)
        {
            float east = ((x + .5f) / resolution * 2 - 1) * city.WorldHalfSize;
            float north = (1 - (z + .5f) / resolution * 2) * city.WorldHalfSize;
            int shade = (int)Math.Clamp((city.Terrain.NaturalHeight(east, north) - 18) * .4f, 0, 48);
            Rectangle(12 * x, 12 * z, 12.08f, 12.08f, Color(city.LandUse(east, north), shade));
        }
        foreach (var road in city.Streets.OrderBy(r => r.Freeway ? 4 : r.Class == RoadClass.Ramp ? 3 : r.Lanes))
        {
            string color = road.Freeway ? "#233955" : road.Class == RoadClass.Ramp ? "#225f65"
                : road.Lanes > 2 ? "#ae5b2d" : road.Lanes == 2 ? "#9d774f" : "#585950";
            svg.WriteStartElement("polyline"); Attribute("fill", "none"); Attribute("stroke", color);
            Attribute("stroke-width", road.Freeway ? "3.8" : road.Class == RoadClass.Ramp || road.Lanes > 2 ? "2" : "1");
            Attribute("points", string.Join(" ", road.Center.Where((_, i) => i % 4 == 0 || i == road.Center.Length - 1)
                .Select(point => $"{Number(X(point))},{Number(Y(point))}")));
            svg.WriteEndElement();
        }
        Mark(graph.Nodes[graph.Home], "Home");
        Mark(graph.Nodes[graph.Work], "Work");
        foreach (var site in graph.Trips.Movements.Where(movement => movement.Via == null && !movement.Name.StartsWith("Gateway", StringComparison.Ordinal))
                     .GroupBy(movement => movement.Name.Split(' ')[0]))
        {
            var points = site.SelectMany(item => new[] { graph.Nodes[item.From], graph.Nodes[item.To] }).ToArray();
            Mark(points.Aggregate(Vector3.Zero, (sum, p) => sum + p) / points.Length, site.Key);
        }

        for (int i = 0; i < graph.Trips.Gateways.Length; i++)
        {
            int node = graph.Trips.Gateways[i].Outbound;
            var approach = graph.Lanes[graph.Incoming[node][0]];
            var gate = approach.Points.Reverse().First(p => Math.Abs(p.X) < city.WorldHalfSize - 160 &&
                Math.Abs(p.Z) < city.WorldHalfSize - 160);
            Mark(gate, $"Gateway {i + 1}");
        }
        Label(18, 33, "N", 17);
        Rectangle(18, 749, 130, 2, "#192e37");
        Label(18, 770, "1 km", 13);
        svg.WriteEndElement();

        Label(829, 109, "Land use and terrain", 18);
        int row = 135;
        foreach (City.District land in Enum.GetValues<City.District>())
        {
            Rectangle(830, row - 12, 18, 14, Color(land));
            Label(858, row, land.ToString(), 14);
            row += 24;
        }
        Label(829, row + 6, "Darker areas sit higher.", 13);
        Label(829, row + 28, "About 120 m of natural relief.", 13);
        row += 66;
        foreach (var (name, color) in new[] { ("Freeway", "#233955"), ("Ramp / distributor", "#225f65"),
                     ("Major arterial", "#ae5b2d"), ("Secondary arterial", "#9d774f"), ("Collector / local", "#585950") })
        {
            Rectangle(830, row - 6, 20, 3, color);
            Label(858, row, name, 14);
            row += 24;
        }
        svg.WriteEndElement();

        float X(Vector3 p) => (p.X / city.WorldHalfSize + 1) * edge * .5f;
        float Y(Vector3 p) => (1 - p.Z / city.WorldHalfSize) * edge * .5f;

        void Mark(Vector3 point, string name)
        {
            svg.WriteStartElement("circle"); Attribute("cx", Number(X(point))); Attribute("cy", Number(Y(point)));
            Attribute("r", "4"); Attribute("fill", "#663751"); Attribute("stroke", "#fff"); svg.WriteEndElement();
            Label(Math.Min(X(point) + 7, 702), Y(point) - 6, name, 13);
        }

        void Rectangle(float x, float y, float width, float height, string color)
        {
            svg.WriteStartElement("rect"); Attribute("x", Number(x)); Attribute("y", Number(y));
            Attribute("width", Number(width)); Attribute("height", Number(height)); Attribute("fill", color);
            svg.WriteEndElement();
        }

        void Label(float x, float y, string value, int size)
        {
            svg.WriteStartElement("text"); Attribute("x", Number(x)); Attribute("y", Number(y));
            Attribute("font-family", "Segoe UI, sans-serif"); Attribute("font-size", size.ToString());
            Attribute("fill", "#192e37");
            svg.WriteString(value); svg.WriteEndElement();
        }

        void Attribute(string name, string value) => svg.WriteAttributeString(name, value);
    }

    private static string Number(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Color(City.District land, int shade = 0)
    {
        var (r, g, b) = land switch
        {
            City.District.Residential => (239, 211, 162),
            City.District.Commercial => (239, 171, 144),
            City.District.Downtown => (205, 185, 224),
            City.District.Industrial => (175, 197, 214),
            City.District.Recreation => (158, 192, 158),
            _ => (231, 225, 197)
        };
        return $"#{r - shade:X2}{g - shade:X2}{b - shade:X2}";
    }
}
