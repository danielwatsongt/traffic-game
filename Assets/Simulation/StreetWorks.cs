using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class City
    {
        public StreetWorks StreetWorks { get; internal set; }
    }

    public enum StreetTreatment
    {
        None, Parking, Downtown, RidgeLedge, RidgeCut, CreeksideCut, CreekBridge, Narrows, FarmFence, Ditch
    }

    // Bind after the diamond splits and block midpoints, without influencing travel lanes
    // or junction widths. The same sites survive neighborhood jitter and road reordering.
    public sealed class StreetWorks
    {
        private readonly Dictionary<City.Street, StreetTreatment> sites = new();
        private readonly Vector2 ditchStart, ditchForward;
        private readonly float ditchLength;

        public StreetTreatment this[City.Street street] =>
            sites.TryGetValue(street, out var treatment) ? treatment : StreetTreatment.None;

        internal StreetWorks(Dictionary<City.Street, StreetTreatment> treatments) => sites = treatments;

        internal StreetWorks(City city, Dictionary<string, int> nodes)
        {
            void Mark(StreetTreatment treatment, params string[] route)
            {
                for (int i = 1; i < route.Length; i++)
                {
                    int a = nodes[route[i - 1]], b = nodes[route[i]];
                    var street = city.Streets.Single(s => s.From == a && s.To == b || s.From == b && s.To == a);
                    sites.Add(street, treatment);
                }
            }

            Mark(StreetTreatment.Parking, "Home", "MesaLoop", "MesaGate", "West West block", "West East block");
            Mark(StreetTreatment.Parking, "Creekside", "Creekside West block", "Creekside East block");
            Mark(StreetTreatment.Parking, "SouthWest", "South West block", "South East block");
            Mark(StreetTreatment.Parking, "South Shops West block", "South Shops East block", "SouthShops");
            Mark(StreetTreatment.Parking, "BenchCenterNorth interior", "Work / BenchEastShops");
            Mark(StreetTreatment.Parking, "BenchEastShops", "EastBench West block");
            Mark(StreetTreatment.Downtown, "BenchCenter", "Work / BenchCenter", "Work", "Work / BenchEastShops", "BenchEastShops");
            Mark(StreetTreatment.Downtown, "Work / BenchEastShops", "Work interior", "BenchCenter / BenchEast");
            Mark(StreetTreatment.Downtown, "Work / BenchCenter", "Work interior", "BenchEastShops / BenchEast");
            Mark(StreetTreatment.Downtown, "BenchWestShops / Work", "BenchWestShops interior", "BenchWest / BenchCenter");

            Mark(StreetTreatment.RidgeLedge, "RidgeGate", "RidgeTurn");
            Mark(StreetTreatment.RidgeCut, "RidgeTurn", "RidgeOverlook");
            Mark(StreetTreatment.CreeksideCut, "CreeksideShops", "RavineWest");
            Mark(StreetTreatment.CreekBridge, "WestFarm", "RidgeGate");
            Mark(StreetTreatment.Narrows, "RavineWest", "RavineEast");
            sites.Add(city.Streets.Single(s => s.To == nodes["WestFarm"]), StreetTreatment.FarmFence);
            Mark(StreetTreatment.Ditch, "EastValley", "Foothills");
            var start = city.Nodes[nodes["EastValley"]];
            var finish = city.Nodes[nodes["Foothills"]];
            ditchStart = new Vector2(start.X, start.Z);
            var delta = new Vector2(finish.X, finish.Z) - ditchStart;
            ditchForward = Vector2.Normalize(delta);
            ditchLength = delta.Length();
        }

        public static bool Parapet(StreetTreatment treatment, Vector3 point) => treatment switch
        {
            StreetTreatment.CreekBridge => MathF.Abs(point.Z - 609) < 150,
            StreetTreatment.Narrows => MathF.Abs(point.X + 183) < 133,
            StreetTreatment.RidgeLedge => true,
            _ => false
        };

        // East Valley drains on the west side. Keep a farm entrance at the midpoint.
        public bool NearDrainage(float x, float z, float radius)
        {
            var delta = new Vector2(x, z) - ditchStart;
            float along = Vector2.Dot(delta, ditchForward);
            float across = delta.X * ditchForward.Y - delta.Y * ditchForward.X;
            return along >= 60 - radius && along <= ditchLength - 60 + radius &&
                MathF.Abs(across - 18) <= 9 + radius;
        }

        public float DrainageHeight(float x, float z)
        {
            var delta = new Vector2(x, z) - ditchStart;
            float along = Vector2.Dot(delta, ditchForward);
            float across = delta.X * ditchForward.Y - delta.Y * ditchForward.X;
            float end = Math.Min(along, ditchLength - along) - 60;
            float access = MathF.Abs(along - ditchLength * .5f) - 18;
            float taper = Math.Clamp(Math.Min(end, access) / 18, 0, 1);
            float bed = Math.Clamp((5.5f - MathF.Abs(across - 18)) / 4.5f, 0, 1);
            float bank = Math.Clamp(1 - MathF.Abs(across - 25) / 1.5f, 0, 1);
            return taper * (.40f * bank - 1.16f * bed);
        }
    }
}
