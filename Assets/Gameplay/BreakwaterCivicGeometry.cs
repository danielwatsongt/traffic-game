using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // Footprints in the same SW survey frame as the district ports.
        private static readonly (int e, int n, int w, int h)[] civicParcels =
        {
            (9330,2700,84,94), (4620,7640,93,94), (4370,7360,78,100),
            (7670,960,134,106), (2130,9140,190,112), (3120,7070,174,212),
            (1205,2310,66,74), (6100,6920,65,110), (5095,6100,75,75),
            (8520,2540,85,128), (8070,1960,187,86), (8340,2210,48,60),
            (4440,2410,92,108), (5790,3370,182,102), (9060,6860,78,90),
            (1720,8490,108,84), (4080,7260,43,45), (9590,2450,42,42),
            (3200,2910,55,52), (1260,1690,130,568), (1970,4490,157,70)
        };

        private static bool CivicParcel(Vector3 p, float radius)
        {
            foreach (var (e, n, w, h) in civicParcels)
                if (InGrounds(p, radius, e, n, w, h)) return true;
            return false;
        }

        private void CivicSites()
        {
            School(9330, 2700, 2820, "JUNIPER SCHOOL");
            School(4620, 7640, 7500, "OAKS SCHOOL");
            var park = AtGrade(4370, 7360);
            for (int i = -1; i <= 1; i += 2)
            {
                var rail = park + (i * 3.2f) * Vector3.forward + Vector3.up * 1.7f;
                Box("Play frame", rail, new Vector3(.22f, 3.8f, .22f), Paint);
                for (int j = 0; j < 3; j++)
                    Box("Swing", rail + new Vector3(j * 1.4f, -1, 0), new Vector3(.9f, .18f, .7f), roof);
            }
            for (int i = 0; i < 12; i++)
            {
                int e = 4320 + 24 * (i % 4);
                int n = 7295 + 39 * (i / 4);
                Tree(AtGrade(e, n), 7.5f);
                Box("Picnic table", AtGrade(e + 5, n + 3) + Vector3.up * .44f, new Vector3(2, .88f, .82f), roof);
            }
            Path("Park path", 4250, 7430, 4450, 7430, 3, Concrete);
            // Keep the hospital's immediate south frontage open for a
            // pull-through. The larger visitor lots use separate driveways.
            Path("Emergency access", 7330, 7500, 7330, 7560, 8, Road);
            Path("Emergency court", 7330, 7560, 7410, 7560, 10, Road);
            Path("Emergency access", 7410, 7560, 7410, 7500, 8, Road);
            var emergency = AtGrade(7365, 7567);
            Sign("MERCY  /  EMERGENCY", emergency + Vector3.up * 5.1f, Vector3.forward,
                red, 12, roads, emergency + Vector3.right * 7);
            SportsGrounds();
            SkateBowl();
            Cemetery();
            GolfLinks();
            CliffVillas();
            Construction();
            for (int i = 0; i < 8; ++i)
            {
                var stall = AtGrade(5040 + (i % 4) * 32, 6130 - i / 4 * 33);
                Box("Market stall", stall + Vector3.up * .49f, new Vector3(5.2f, 1, 1.6f), Concrete);
                Box("Market canopy", stall + Vector3.up * 2.8f, new Vector3(6, .25f, 4), i % 2 == 0 ? roof : Paint);
                for (int side = -1; side <= 1; side += 2)
                    Box("Market post", stall + new Vector3(side * 2.5f, 1.39f, 0), new Vector3(.12f, 2.8f, .12f), Dark);
            }
            Path("Market walk", 5080, 6200, 5080, 6060, 4, Concrete);
            foreach (var (e, n) in new[] { (4065, 7260), (9590, 2450), (3200, 2910) })
            {
                var site = AtGrade(e, n);
                if (!ClearOfRoads(roads, site, 24, 10) || BreakwaterParkingReserved(site, 22)) continue;
                Campus(site, 34, 18, 7, "FIRE", false);
                for (int j = -1; j <= 1; j++)
                    Box("Apparatus door", site + new Vector3(7 * j, 2.5f, 9.1f), new Vector3(5.5f, 5, .22f), red);
            }
            Campus(AtGrade(4440, 2410), 72, 94, 31, "LAYOVER INN", false);
            Campus(AtGrade(5790, 3370), 224, 94, 13, "FOUNDRY LOGISTICS", false);
            Campus(AtGrade(9060, 6860), 66, 94, 22, "SUMMIT", false);
            for (int i = 0; i < 6; ++i)
            {
                var dock = AtGrade(5700 + i * 30, 3419);
                Box("Freight dock", dock + Vector3.up * 1.3f, new Vector3(9, 2.65f, 12), Concrete);
                Box("Truck shutter", dock + Vector3.up * 5, new Vector3(8, 6, .5f), Dark);
            }
            for (int j = 0; j < 4; j++)
                for (int i = 0; i < 5; i++)
                {
                    var car = AtGrade(8485 + i * 7, 2530 + j * 12);
                    Box("Showroom stock", car + Vector3.up * .51f, new Vector3(1.92f, 1.05f, 4.5f), buildings[(i + j) % 4]);
                    Box("Cabin", car + Vector3.up * 1.3f, new Vector3(1.74f, .61f, 2.4f), Dark);
                }
            Campus(AtGrade(8530, 2620), 73, 30, 8, "USED CARS", false);
            for (int i = 0; i < 4; i++)
                Campus(AtGrade(7990 + 51 * i, 1960), 32, 103, 4, "STORAGE", false);
            Path("Storage access", 7990, 2070, 8230, 2070, 8, Road);
            Path("Storage entrance", 8230, 2070, 8230, 2110, 8, Road);
            for (int i = 0; i < 3; i++)
                Path("Storage aisle", 8015 + 51 * i, 2070, 8015 + 51 * i, 1910, 7, Road);
            Path("Wash queue", 8290, 2110, 8310, 2145, 6, Road);
            Path("Wash queue", 8310, 2145, 8310, 2255, 6, Road);
            Path("Wash exit", 8310, 2255, 8360, 2255, 6, Road);
            var wash = AtGrade(8310, 2210);
            for (int side = -1; side <= 1; side += 2)
                Box("Car wash wall", wash + new Vector3(side * 3, 2, 0), new Vector3(.4f, 6, 16), signBlue);
            Box("Car wash roof", wash + Vector3.up * 5, new Vector3(7, .6f, 17), white);
        }

        private void School(int e, int n, int roadN, string label)
        {
            int dir = roadN > n ? 1 : -1;
            Campus(AtGrade(e, n - dir * 15), 85, 57, 10, label, false);
            Path("Pickup lane", e - 55, roadN, e - 55, n + dir * 54, 7, Road);
            Path("Pickup lane", e - 55, n + dir * 54, e + 55, n + dir * 54, 7, Road);
            Path("Pickup lane", e + 55, n + dir * 54, e + 55, roadN, 7, Road);
            Path("Bus lane", e - 55, n + dir * 73, e + 55, n + dir * 73, 7, Road);
            Path("School crossing", e, n + dir * 14, e, roadN, 4, Concrete);
            for (int i = -3; i <= 3; ++i)
            {
                var p = AtGrade(e + i * 3, n + dir * 33);
                Box("School bollard", p + Vector3.up * .46f, new Vector3(.19f, 1, .19f), Stripe);
            }
        }

        private void SportsGrounds()
        {
            const int e = 7650, n = 960;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var goal = AtGrade(e + sign * 48, n);
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    Box("Goal post", goal + new Vector3(0, 1.14f, edge * 3.65f), new Vector3(.18f, 2.7f, .18f), white);
                    Path("Touchline", e - 48, n + edge * 29, e + 48, n + edge * 29, .25f, white);
                }
                Box("Crossbar", goal + Vector3.up * 2.4f, new Vector3(.18f, .18f, 7.48f), white);
                for (int i = -3; i <= 3; i++)
                    Box("Net", goal + new Vector3(sign * 1.26f, 1, i), new Vector3(.07f, 2.14f, .07f), Concrete);
                Path("Endline", e + sign * 48, n - 29, e + sign * 48, n + 29, .25f, white);
            }
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI / 2;
                var at = AtGrade(7750 + Mathf.Cos(angle) * 18, n + Mathf.Sin(angle) * 18);
                Box("Base", at, new Vector3(1, .25f, 1), white);
            }
            Box("Backstop", AtGrade(7750, 933) + Vector3.up * 2, new Vector3(15, 5, .14f), Concrete);
            Path("Sports path", 7780, 1100, 7780, 890, 4, Concrete);
        }

        private void SkateBowl()
        {
            var center = AtGrade(1205, 2310);
            const int rings = 10, count = 48;
            var vertices = new Vector3[(rings + 1) * count];
            var triangles = new List<int>();
            for (int j = 0; j <= rings; j++)
            for (int i = 0; i < count; i++)
            {
                float angle = Mathf.PI * 2 * i / count;
                var direction = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
                var rim = center + direction * (j * 4);
                float depth = j <= 6 ? Mathf.Pow(j / 6f, 3) * 4 : 10 - j;
                int a = j * count + i;
                vertices[a] = rim + Vector3.up * (.15f + depth);
                if (j == rings) vertices[a].y = TerrainSurface(rim);
                if (j == 0) continue;
                int b = j * count + (i + 1) % count;
                if (j == 1) triangles.AddRange(new[] { a - count, a, b });
                else Quad(triangles, a - count, a, b - count, b);
            }
            MakeMesh("Skate bowl", vertices, triangles, Concrete, true).layer = 9;
            Box("Grind rail", AtGrade(1260, 2310) + Vector3.up * .5f, new Vector3(.18f, 1, 12), Dark);
        }

        private void Cemetery()
        {
            for (int j = 0; j < 6; j++)
            for (int i = 0; i < 12; i++)
            {
                var at = AtGrade(2060 + 12 * i, 9220 - j * 11);
                var marker = Box("Headstone", at + Vector3.up * .53f, new Vector3(.88f, 1.03f, .38f), Concrete);
                sceneryBoxes.Remove(marker);
                var body = marker.AddComponent<Rigidbody>();
                body.mass = 265;
                body.linearDamping = 1.8f;
                body.angularDamping = 1.7f;
                body.Sleep();
            }
            for (int i = 0; i < 15; i++) Tree(AtGrade(2042 + 13 * i, 9100), 8);
            Path("Memorial drive", 2220, 9360, 2290, 9170, 6, Concrete);
            Path("Memorial drive", 2290, 9170, 2225, 9120, 6, Concrete);
            Path("Memorial drive", 2225, 9120, 2020, 9130, 6, Concrete);
            Path("Memorial drive", 2020, 9130, 1990, 9220, 6, Concrete);
            Path("Memorial drive", 1990, 9220, 2100, 9280, 6, Concrete);
        }

        private static float PondLevel => BreakwaterLand.Height(-2860, 2140) - 2;

        private static float CivicGrade(float x, float z, float h)
        {
            float pond = (x + 2860) * (x + 2860) / (44 * 44) + (z - 2140) * (z - 2140) / (35 * 35);
            if (pond < 3)
            {
                float rim = PondLevel + .63f;
                float cut = Mathf.SmoothStep(rim - 3.4f, rim, Mathf.InverseLerp(.38f, 1, pond));
                return Mathf.Lerp(cut, h, Mathf.SmoothStep(0, 1, (pond - 1.55f) / 1.45f));
            }
            float site = Mathf.Max(Mathf.Abs(x - 79) - 10, Mathf.Abs(z - 1851) - 5);
            if (site < 12) return h - 2.6f * Mathf.SmoothStep(1, 0, site / 12);
            return h;
        }

        public static bool InPond(Vector3 p) => Mathf.Abs(p.x + 2860) < 44 && Mathf.Abs(p.z - 2140) < 35 &&
            p.y < PondLevel - .2f;

        private void CliffVillas()
        {
            foreach (var street in city.Streets)
            {
                if (street.Name != "Vista" || city.Nodes[street.From].Z != 3600) continue;
                var deck = street.Pavement;
                for (int k = 22; k < deck.Length - 28; k += 32)
                {
                    var side = Unity(City.Right(deck, k));
                    var curb = Unity(City.DeckPoint(street, k, street.HalfPavement));
                    var home = curb + side * 79;
                    home.y = TerrainSurface(home);
                    if (!ClearOfRoads(roads, home, 18, 15) || !ReserveFrontage(home, 18)) continue;
                    var facing = Quaternion.LookRotation(-side);
                    Box("Cliff villa", home + Vector3.up, new Vector3(23, 10, 14), white).transform.rotation = facing;
                    Box("Ocean windows", home - side * 7.1f + Vector3.up * 3.2f,
                        new Vector3(20, 3.5f, .25f), signBlue).transform.rotation = facing;
                    Box("Lookout terrace", home - side * 9 + Vector3.up * 1.5f,
                        new Vector3(22, .25f, 4), Concrete).transform.rotation = facing;
                    var end = home - side * 11;
                    Path("Villa driveway", curb.x + 6000, curb.z + 5000, end.x + 6000, end.z + 5000, 4.3f, Concrete);
                    var retaining = home + side * 11;
                    Box("Retaining wall", retaining + Vector3.up * 2, new Vector3(36, 13, 1.3f), CutStone())
                        .transform.rotation = facing;
                }
            }
        }

        private void GolfLinks()
        {
            for (int i = 0; i < 8; i++)
            {
                var pin = AtGrade(3000 + 38 * i, 6940 + 135 * (i % 3));
                Box("Flagstick", pin + Vector3.up * 1.28f, new Vector3(.09f, 2.6f, .09f), white);
                Box("Golf flag", pin + new Vector3(.38f, 2.46f, 0), new Vector3(.76f, .35f, .09f), red);
                Tree(AtGrade(2980 + 38 * i, 6890), 8);
            }
            var pond = new Vector3(-2860, PondLevel, 2140);
            var shore = new Vector3[33];
            var faces = new List<int>();
            shore[0] = pond;
            for (int i = 0; i < 32; ++i)
            {
                float angle = Mathf.PI * i / 16;
                shore[i + 1] = pond + new Vector3(Mathf.Sin(angle) * 43, 0, Mathf.Cos(angle) * 34);
                faces.Add(0); faces.Add(i + 1); faces.Add((i + 1) % 32 + 1);
            }
            MakeMesh("Water hazard", shore, faces, creek, false);
            var cart = Box("Cart bridge", pond + Vector3.up * .53f, new Vector3(100, .38f, 3.6f), Concrete);
            cart.layer = PlayerCar.SidewalkLayer;
            for (int i = -2; i <= 2; i++)
                Box("Cart bridge pier", pond + new Vector3(15 * i, -1.4f, 0), new Vector3(1, 4, 2), Concrete);
            Path("Cart path", 3320, 7130, 3190, 7140, 3, Concrete);
            Path("Cart path", 3090, 7140, 3100, 7240, 3, Concrete);
            Path("Cart path", 3100, 7240, 2920, 7075, 3, Concrete);
            Path("Sand bunker", 3140, 6960, 3185, 6960, 19, beach);
        }

        private void Construction()
        {
            for (int j = 0; j < 3; j++)
            for (int i = 0; i < 4; i++)
            {
                var at = AtGrade(6060 + 25 * i, 6900 + 29 * j);
                Box("Scaffold", at + Vector3.up * 6, new Vector3(.38f, 15, .38f), Dark);
                Box("Scaffold deck", at + Vector3.up * 9, new Vector3(25, .29f, 3.7f), Concrete);
            }
            Box("Work zone fence", AtGrade(6090, 6825) + Vector3.up, new Vector3(104, 2.6f, .22f), Dark);
            Path("Gravel access", 6000, 6870, 6145, 6870, 9, CutStone());
        }
    }
}
