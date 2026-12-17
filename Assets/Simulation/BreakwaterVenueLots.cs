using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class RoadNetwork
    {
        // Select the outer receiving lane by its authored endpoint, independent
        // of dense IDs and the order in which neighboring districts are baked.
        internal void AddVenueFacilities(List<ParkingFacility> result)
        {
            void Row(string name, string road, int fromE, int fromN, int toE, int toN, int number,
                     float start = 35, int stalls = 60)
            {
                static bool Near(Vector3 p, int e, int n) =>
                    Math.Abs(p.X + 6000 - e) < 1 && Math.Abs(p.Z + 5000 - n) < 1;
                var approach = Lanes.Where(l => l.Name == road &&
                    Near(Nodes[l.From], fromE, fromN) && Near(Nodes[l.To], toE, toN))
                    .OrderByDescending(l => l.Side).First();
                for (int i = 0; i < number; ++i)
                {
                    float at = start + i * 106;
                    if (at + 88 > approach.Length)
                        throw new InvalidOperationException($"Insufficient {name} frontage on {road}");
                    result.Add(new ParkingFacility($"{name} {i + 1}", approach, 1, stalls, FacilityKind.Lot, at));
                }
            }

            // A pair of courts faces opposite collectors. Do not retain the
            // household curb or driveway assigned to that same frontage.
            void Courts(string name, int west, int east, int south, int north, string lower, string upper)
            {
                Row($"Apartment {name} A", lower, east, south, west, south, 1, 32);
                Row($"Apartment {name} B", upper, west, north, east, north, 1, 32);
            }
            Courts("Juniper",8800,9020,2140,2360,"Juniper 0","Juniper 1");
            Courts("Terrace",9020,9230,2140,2360,"Juniper 0","Juniper 1");
            Courts("Tower",9230,9430,2140,2360,"Juniper 0","Juniper 1");
            Courts("Orchard",9430,9650,2140,2360,"Juniper 0","Juniper 1");
            Courts("Meadowbrook",8650,8870,310,525,"Clover Way","Meadowbrook");
            Courts("Oaks",4750,5000,7190,7500,"Oaks 0","Oaks 1");
            Courts("Grove",4750,5000,7500,7750,"Oaks 1","Oaks 2");
            var apartmentFronts = result.Where(site => site.Name.StartsWith("Apartment ",StringComparison.Ordinal))
                .Select(site => site.Approach.Id).ToHashSet();
            result.RemoveAll(site => site.Name.StartsWith("Home ",StringComparison.Ordinal) &&
                apartmentFronts.Contains(site.Approach.Id));

            // Airport short stay lies inside the terminal loop. Longer stays and
            // staff have separate approaches on the north side of the cargo road.
            Row("Terminal short", "Terminal", 5180,930,4470,930,3,48);
            Row("Airport long", "Airport",5950,1290,4860,1290,7,72);
            Row("Airport staff", "Airport",6500,1290,5950,1290,3,140,54);
            Row("Cartwheel north", "Retail",8100,2710,7690,2710,3);
            Row("Cartwheel east", "Retail",8410,2710,8100,2710,2);
            Row("Cartwheel west", "Retail",7690,2360,7690,2710,2);
            Row("Cartwheel south", "Cartwheel",8100,2360,7690,2360,1,149);
            Row("Strand", "Strand",1380,1100,1520,2350,4,340,55);
            Row("Marina", "Shore",2610,5820,2430,6450,2,256,40);
            Row("Cliff", "Vista",1080,9600,2320,9370,1,512,28);
            Row("Cemetery", "Vista",2320,9370,1080,9600,1,118,32);
            Row("Golf", "Golf",3490,7330,3450,6450,1,168,60);
            Row("Clinic", "Clinic",7450,7500,6500,7500,2,192,60);
            Row("Field", "Ranch",8650,1020,7450,1150,2,615,52);
            Row("Bowl east", "Saddle",8280,9160,9460,9540,6,172);
            Row("Bowl ridge", "Saddle",9460,9540,8280,9160,5,452);
            Row("Bowl west", "Bowl",8280,9160,7620,8800,3,295);
            Row("Bowl south", "Bowl",7620,8800,7450,7500,2,95);
            Row("Bowl field", "Bowl",7620,8800,8280,9160,4,59);
        }
    }
}
