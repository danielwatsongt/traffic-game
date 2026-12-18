using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using N3 = System.Numerics.Vector3;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private Vector3 Site(string key) => Unity(roads.Nodes[roads.Trips.Places[key]]);

        private static bool InGrounds(Vector3 p, float radius, float east, float north, float halfWidth, float halfDepth) =>
            Mathf.Abs(p.x + 6000 - east) < halfWidth + radius && Mathf.Abs(p.z + 5000 - north) < halfDepth + radius;

        // Reserve the built footprints and approaches before procedural frontage.
        private static bool LandmarkParcel(Vector3 p, float r) =>
            InGrounds(p, r, 4790, 575, 1240, 335) ||
            InGrounds(p, r, 4600, 6000, 164, 166) ||
            InGrounds(p, r, 8605, 8875, 158, 155) ||
            InGrounds(p, r, 8080, 2570, 165, 76) ||
            InGrounds(p, r, 7370, 7610, 64, 81);

        private static float AirfieldGrade(float x, float z, float h)
        {
            // Longside transition remains clear of the terminal loop and turns.
            float distance = Mathf.Max(Mathf.Abs(x + 1230) - 1185, Mathf.Abs(z + 4405) - 292);
            return Mathf.Lerp(14, h, Mathf.SmoothStep(0, 1, distance / 35));
        }

        private void BuildBreakwaterLandmarks()
        {
            Airfield();
            foreach (var circle in city.Roundabouts)
                TrafficIsland(Unity(circle.Center), circle.Radius);
            var arena = Site("visit/arena");
            // Put the Arena on a structural transfer slab. The shared metro
            // alignment and its station run diagonally beneath the south stands.
            var plaza = new Vector3(arena.x, arena.y + .25f, arena.z + 200);
            Box("Arena concourse", plaza - Vector3.up * 1.1f, new Vector3(264, 2.2f, 232), Concrete);
            Stadium(plaza, true);
            var bowl = Site("job/bowl");
            Stadium(new Vector3(bowl.x + 325, EarthHeight(bowl.x + 325, bowl.z - 285), bowl.z - 285), false);

            // Three skyline cues can be read from the opposite terrace.
            foreach (var peak in new[] { AtGrade(10950, 8350), AtGrade(11010, 8370) })
            {
                if (!ClearOfRoads(roads, peak, 12, 90) || !ReserveFrontage(peak, 12)) continue;
                for (int j = 0; j < 8; j++)
                    Box("Radio mast", peak + Vector3.up * (j * 10 + 4), new Vector3(1.7f, 10, 1.7f), j % 2 == 0 ? red : white);
                for (int j = 0; j < 3; j++)
                    Box("Antenna", peak + Vector3.up * (58 + j * 8), new Vector3(9, 1, 2), Concrete);
                Box("Peak beacon", peak + Vector3.up * 80, new Vector3(1.8f, 2.2f, 1.8f), red);
            }
            Tower(Site("home/juniper") + new Vector3(66, 0, 95), false);
            Tower(Site("job/fin") + new Vector3(62, 0, 85), true);
            Tower(Site("job/summit") + new Vector3(75, 0, 135), true);
            Campus(Site("job/mercy") + new Vector3(-80, 0, 110), 94, 80, 19, "MERCY HOSPITAL", true);
            var retail = Site("visit/cartwheel") + new Vector3(-20, 0, -140);
            Campus(retail, 192, 80, 11, "CARTWHEEL", false);
            retail.y = EarthHeight(retail.x, retail.z);
            Sign("CARTWHEEL", retail + Vector3.up * 16, Vector3.back, signBlue, 34, roads,
                retail + Vector3.up * 11);
            Sign("CARTWHEEL", retail + Vector3.up * 16, Vector3.forward, signBlue, 34, roads,
                retail + Vector3.up * 11);
        }

        private readonly HashSet<(N3, N3)> islandChords = new();

        private void TrafficIsland(Vector3 center, float radius)
        {
            // Follow every sampled inner edge and the straight chords across
            // each arm. A separate ideal circle misses both the grade and the
            // actual road outline, particularly at long freight approaches.
            var ring = city.Streets.Where(s => s.Class == RoadClass.Circulating &&
                Mathf.Abs(Vector3.Distance(center, Unity(city.Nodes[s.From])) - radius - s.HalfPavement) < .2f)
                .ToDictionary(s => s.From);
            var boundary = new List<Vector3>();
            var street = ring.Values.First();
            for (int j = 0; j < ring.Count; j++)
            {
                N3 Inside(int i) => City.DeckPoint(street, i, -street.HalfPavement);
                for (int i = 0; i < street.Pavement.Length; i++)
                    boundary.Add(Unity(Inside(i)) + Vector3.up * City.RoadHeight);
                var end = Inside(street.Pavement.Length - 1);
                street = ring[street.To];
                islandChords.Add((end, Inside(0)));
            }

            // A flush concrete apron leads to a low bevel, then the raised turf.
            int count = boundary.Count;
            var vertices = new Vector3[3*count + 1];
            var turf = new List<int>();
            var curb = new List<int>();
            vertices[^1] = center + Vector3.up * .8f;
            for (int i = 0; i < count; i++)
            {
                var p = boundary[i];
                var inward = Vector3.ProjectOnPlane(center - p, Vector3.up).normalized;
                int a = 3*i, b = 3*((i+1)%count);
                vertices[a] = p;
                vertices[a+1] = p + inward * .55f;
                vertices[a+2] = p + inward * 1.25f + Vector3.up * .22f;
                Quad(curb, a, a+1, b, b+1);
                Quad(curb, a+1, a+2, b+1, b+2);
                turf.Add(vertices.Length-1); turf.Add(b+2); turf.Add(a+2);
            }
            MakeMesh("Landscaped roundabout", vertices, turf, Grass, true).layer = 8;
            MakeMesh("Island apron", vertices, curb, Concrete, true).layer = PlayerCar.SidewalkLayer;
            if (InGrounds(center, 0, 4080, 2520, 1, 1)) LayoverFountain(center);
            else if (InGrounds(center, 0, 8650, 1020, 1, 1)) RanchGull(vertices[^1]);
            else Tree(vertices[^1], 8);
            for (int i = 0; i < 4; ++i)
            {
                var outward = Quaternion.Euler(0, 90 * i, 0) * Vector3.forward;
                var point = center + outward * (radius - 5.5f);
                Sign("ONE WAY  \u2192", point + Vector3.up * 2.4f, -outward, signBlue, 2.5f, roads,
                    point + Vector3.up * .4f);
            }
        }

        private void Airfield()
        {
            var terminal = Site("visit/terminal");
            Vector3 At(float east, float north, float elevation = 14) =>
                new(terminal.x + east - 4470, elevation, terminal.z + north - 930);
            void Pad(string name, float e, float n, float width, float depth, Material paint, bool baseDeck)
            {
                if (width > 300)
                {
                    Pad(name, e - width * .25f, n, width * .5f, depth, paint, baseDeck);
                    Pad(name, e + width * .25f, n, width * .5f, depth, paint, baseDeck);
                    return;
                }
                var mid = At(e, n, baseDeck ? 14.06f : 14.08f);
                var w = Vector3.right * width * .5f;
                var d = Vector3.forward * depth * .5f;
                Surface(name, new[] { mid - w - d, mid - w + d, mid + w - d, mid + w + d },
                    new System.Collections.Generic.List<int> { 0, 1, 2, 1, 3, 2 }, paint, baseDeck);
            }
            Pad("Runway", 4725, 445, 2250, 54, Road, true);
            Pad("Taxiway", 4725, 564, 2220, 30, Road, true);
            Pad("Apron", 4820, 676, 776, 183, Concrete, true);
            foreach (int e in new[] { 3650, 4520, 4970, 5800 })
                Pad("Taxi crossover", e, 510, 28, 78, Road, true);
            for (int i = 0; i < 34; i++)
                Pad("Runway center", 3735 + 60 * i, 445, 31, 1.4f, white, false);
            foreach (int e in new[] { 3640, 5810 })
            for (int i = -4; i <= 4; i++)
                if (i != 0) Pad("Threshold", e, 445 + 5 * i, 32, 2.5f, white, false);
            foreach (int n in new[] { 420, 470 }) Pad("Runway edge", 4725, n, 2230, 1, white, false);
            Box("Terminal", At(4830, 823, 22), new Vector3(530, 17, 102), buildings[2]);
            Box("Departures", At(4830, 874, 24), new Vector3(522, 9, .5f), Dark);
            Box("Airside concourse", At(4830, 767, 20), new Vector3(630, 12.5f, 17), buildings[2]);
            Box("Terminal canopy", At(4830, 877, 20.5f), new Vector3(548, 1.5f, 17), Concrete);
            for (int i = 0; i < 9; i++)
                Box("Jet bridge", At(4560 + i * 68, 744, 18), new Vector3(4, 4, 30), Concrete);
            Box("Tower shaft", At(5260, 702, 36), new Vector3(12, 45, 12), Concrete);
            Box("Control room", At(5260, 702, 60), new Vector3(18, 7, 18), signBlue);
            Box("Tower roof", At(5260, 702, 64), new Vector3(21, 1, 21), white);
            Sign("BREAKWATER   /   TERMINAL", At(4830, 875, 27), Vector3.back, signBlue, 16, roads, At(4840, 875));
            foreach (int n in new[] { 341, 887 })
                Box("Airfield perimeter", At(4725, n, 15.4f), new Vector3(2290, 3, .3f), Concrete);
            foreach (int e in new[] { 3580, 5870 })
                Box("Airfield perimeter", At(e, 614, 15.4f), new Vector3(.3f, 3, 546), Concrete);
        }

        private void Stadium(Vector3 site, bool enclosed)
        {
            int sections = enclosed ? 24 : 32;
            float high = enclosed ? 29 : 39;
            float rx = enclosed ? 111 : 126, rz = enclosed ? 92 : 119;
            for (int i = 0; i < sections; ++i)
            {
                float angle = 2 * Mathf.PI * i / sections;
                var rib = new Vector3(Mathf.Cos(angle) * rx, 0, Mathf.Sin(angle) * rz);
                var rotation = Quaternion.LookRotation(rib);
                float width = 2 * Mathf.PI * Mathf.Max(rx, rz) / sections + 2;
                var plinth = site + rib;
                float baseDepth = enclosed ? 0 : 28;
                var stand = Box("Grandstand", plinth + Vector3.up * ((high - baseDepth) * .5f),
                    new Vector3(width, high + baseDepth, 21), i % 4 == 0 ? buildings[2] : Concrete);
                stand.transform.rotation = rotation;
                var fascia = Box("Club level", plinth + Vector3.up * (high - 5),
                    new Vector3(width + 1, 4, 22), signBlue);
                fascia.transform.rotation = rotation;
                var canopy = Box("Cantilever roof", site + rib * .95f + Vector3.up * high,
                    new Vector3(width + 1, 2, 35), white);
                canopy.transform.rotation = rotation;
            }
            if (enclosed) Box("Arena roof", site + Vector3.up * (high - 1), new Vector3(190, 3, 157), Dark);
            else Box("Gridiron", site - Vector3.up * 1.5f, new Vector3(55, 3, 112), Grass);
            var door = site - Vector3.forward * (rz + 12);
            Sign(enclosed ? "CROWN ARENA" : "NORTH BOWL", door + Vector3.up * 15,
                Vector3.forward, signBlue, 15, roads, door + Vector3.right * 9);
        }

        private void Tower(Vector3 site, bool office)
        {
            site.y = EarthHeight(site.x, site.z);
            float h = office ? 116 : 39;
            if (!ClearOfRoads(roads, site, 18, h) || !ReserveFrontage(site, 18)) return;
            if (!office)
            {
                for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                    Box("Water tower base", site + new Vector3(5 * i, 13, 5 * j), new Vector3(1.2f, 31, 1.2f), Concrete);
                Box("Water tank", site + Vector3.up * 33, new Vector3(16, 10, 16), signBlue);
                Box("Tank cap", site + Vector3.up * 38, new Vector3(17, .75f, 17), white);
                return;
            }
            Box("Fin offices", site + Vector3.up * 45, new Vector3(21, 99, 25), buildings[2]);
            Box("Fin spire", site + new Vector3(-8, 55, 0), new Vector3(7, 120, 27), white);
            for (int i = 1; i < 25; i++)
                Box("Fin windows", site + Vector3.up * (i * 3.68f), new Vector3(21.2f, 1.6f, 25.2f), signBlue);
        }

        private void Campus(Vector3 center, float width, float depth, float h, string label, bool clinic)
        {
            center.y = EarthHeight(center.x, center.z);
            Box(label, center + Vector3.up * (h * .5f - 3), new Vector3(width, h + 6, depth), clinic ? white : buildings[1]);
            Box("Roof", center + Vector3.up * h, new Vector3(width + 1, 1, depth + 1), Dark);
            var face = center + Vector3.forward * (depth * .5f + .3f);
            Sign(label, face + Vector3.up * (h - 3), Vector3.back, signBlue, 17, roads, face + Vector3.right * 9);
            if (clinic)
            {
                var emblem = face - Vector3.right * 16 + Vector3.up * (h - 5);
                Box("Hospital cross", emblem, new Vector3(7, 2, .4f), red);
                Box("Hospital cross", emblem, new Vector3(2, 7, .4f), red);
            }
        }
    }
}
