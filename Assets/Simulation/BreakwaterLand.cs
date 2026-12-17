using System;
using System.Numerics;

namespace Commute.Simulation
{
    // Datum: centred X/Z in metres, Y relative to the ocean. The shoreline and river
    // vertices are the approved atlas controls, shared by simulation and presentation.
    public static class BreakwaterLand
    {
        public static ReadOnlySpan<Vector2> Coastline => Coast;
        public static ReadOnlySpan<Vector2> Island => Kite;
        private static readonly Vector2[] Coast = {
            new(0,0),new(1050,0),new(940,1200),new(1080,2650),new(900,3520),new(830,4360),
            new(1060,4650),new(1150,4280),new(1220,3720),new(1670,3560),new(2160,3840),
            new(2760,3830),new(3100,4420),new(2790,4890),new(3080,5400),new(2800,5870),
            new(2180,5760),new(2000,5300),new(1640,5600),new(1600,6250),new(1100,6650),
            new(950,5830),new(1200,5150),new(960,5020),new(700,5730),new(620,6700),
            new(980,7140),new(790,7900),new(1000,8450),new(690,9350),new(900,10000),new(0,10000)
        };
        private static readonly Vector2[] Kite = {
            new(1440,4660),new(1670,4180),new(2200,4350),new(2420,4860),new(2090,5100),new(1850,4840)
        };
        private static readonly Vector2[] River = {
            new(-3150,-520),new(-2350,-380),new(-1680,-490),new(-850,-240),new(360,-380),
            new(1500,-260),new(2550,-440),new(3580,-220),new(4550,-400),new(5350,-180),new(6000,-290)
        };

        public static float RiverZ(float x)
        {
            for (int i = 1; i < River.Length; i++)
            {
                if (x > River[i].X) continue;
                var a = River[i - 1]; var b = River[i];
                return a.Y + (b.Y - a.Y) * Math.Max(0, (x - a.X) / (b.X - a.X));
            }
            return River[River.Length - 1].Y;
        }

        public static float RiverLevel(float x) => Math.Max(0, (x + 3000) * .00034f);
        public static bool IsSea(float x, float z)
        {
            if (x >= -2900) return false;
            var p = new Vector2(x + 6000, Math.Clamp(z + 5000, 1, 9999));
            return x < -6000 || Inside(p, Coast) && !Inside(p, Kite);
        }

        private static bool Inside(Vector2 p, Vector2[] path)
        {
            bool odd = false;
            var a = path[path.Length - 1];
            foreach (var b in path)
            {
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X) odd = !odd;
                a = b;
            }
            return odd;
        }

        private static float Ease(float t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }

        public static float Height(float x, float z)
        {
            if (IsSea(x, z)) return -5;
            float Hill(float cx, float cz, float w, float d)
            {
                float u = (x - cx) / w, v = (z - cz) / d;
                return MathF.Exp(-u*u-v*v);
            }
            float h = 9 + (x+6000)/2400 + 36*Hill(3600,-3000,2300,1500)
                + 73*Hill(-100,1950,2800,2100) + 179*Hill(4950,2700,1100,1530)
                + 114*Hill(3940,3900,1160,1250) + 92*Hill(-4200,3980,1380,1750)
                + 119*Hill(5800,-3500,1450,2500) + 19*Hill(1800,3800,2000,2000);
            float coastal = Math.Clamp((x + 5120)/2300, .13f, 1);
            h *= coastal + (1 - coastal) * Ease((z - 1400)/1000);
            if (x < -3150) return h;
            float d = Math.Abs(z - RiverZ(x));
            float bank = RiverLevel(x) - 2 + 7 * Ease((d - 40)/100);
            return bank + (h - bank) * Ease((d - 120)/(z < RiverZ(x) ? 1300 : 1580));
        }

        public static City.District DistrictAt(float x, float z)
        {
            if (x > -1820 && x < 350 && z > 540 && z < 2320) return City.District.Downtown;
            if (x > 2340 && x < 3470 && z > -4810 && z < -4140 ||
                x > 2600 && x < 4350 && z > -3190 && z < -1950 ||
                x > -2200 && x < -480 && z > 1970 && z < 3450 ||
                x < -4000 && z > 2150) return City.District.Residential;
            if (x > -2400 && x < 3200 && z > -2150 && z < -1010 ||
                x > -2500 && x < 350 && z < -3400) return City.District.Industrial;
            if (x > 1420 && x < 2800 && z > -3200 && z < -1900 ||
                x > 2900 && x < 4250 && z > 1200 && z < 2520 ||
                x > -2650 && x < -650 && z > -3300 && z < -2100) return City.District.Commercial;
            if (x < -2850 || z > 3700 && x < 3000) return City.District.Recreation;
            return City.District.Rural;
        }
    }
}
