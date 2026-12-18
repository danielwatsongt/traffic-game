using System;
using System.Linq;

namespace Commute.Simulation
{
    public sealed partial class City
    {
        private sealed partial class BreakwaterPlan
        {
            private int Signal(int e, int n, float y) => At(e,n,y,Control.Signal);
            private void Crown()
            {
                int[] rows = {5800,6000,6200,6450,6700,6900,7100};
                string[] cross = {"Dock","Field","Market","Crown","Court","Pine","North"};
                string[] along = {"Gate","Elm","Bee","Ash","Bay","Finch","Oak","East","Pike"};
                for (int j=0; j<rows.Length; j++)
                for (int i=0; i<along.Length; i++)
                {
                    int e = 4400+200*i, n = rows[j];
                    if (e==4600 && n==6000) continue;
                    bool major = i==0 || i==5 || i==7;
                    int id = At(e,n,72+(e-5400)*.005f + Math.Min(0,n-6200)*.016f,
                        major && (j==2 || j==3 || j==5) ? Control.Signal : Control.Yield);
                    if (i>0 && !(j==1 && i==2))
                        Link(cross[j],ports[(e-200,n)],id,j==3 ? 3 : 1,j==3 ? 55 : 30,
                            j==3 ? RoadClass.Arterial : RoadClass.Local,treatment:StreetTreatment.Downtown);
                    if (j==0 || i==1 && j==2) continue;
                    int south = ports[(e,rows[j-1])];
                    Link(along[i],i%2==0?south:id,i%2==0?id:south,i==0 || i==7 ? 2 : 1,
                        30,RoadClass.Collector,true,StreetTreatment.Downtown);
                }
                foreach(var street in city.Streets)
                    if(street.OneWay && street.Lanes==1 && street.Name is "Elm" or "Ash" or "Pike" ||
                       street.Name=="Market") street.CurbBays=true;
                // Southbound on the East one-way, from Pine through Crown to Market.
                city.Trips.EastSignals = new[] { ports[(5800,6900)], ports[(5800,6450)], ports[(5800,6200)] };
                city.Work = Site("job/fin",5400,6450);
                Site("job/civic",5200,6200); Site("job/arena",4400,6000);
                Site("job/east",5800,6700); Site("visit/market",5000,6200);
                Site("visit/arena",4600,5800); Site("visit/court",4800,6700);
                Route("Crown",3,55,At(6000,6450),exits[9],Signal(7450,6450,70),
                    Signal(8800,6450,37),Signal(9450,6950,39),exits[2]);
                Route("Crown",2,50,At(2430,6450,18),At(3450,6450,39),At(4400,6450));
            }

            // Three major arterials pass above the tracks. Grade from the
            // existing approaches to a level bridge table, then ease onto the
            // next junction. Apply after the Layover circle has trimmed its arms.
            private void RailOverpasses()
            {
                Span("Juniper Parkway", 3044, 2987, 23);
                Span("Shore", 3657, 3474, 23);
                Span("Juniper Parkway", 4660, 2816, 25);

                void Span(string name, int east, int north, float deck)
                {
                    var p = RailLayout.Survey(east, north, deck);
                    var street = city.Streets.Where(s => s.Name == name)
                        .OrderBy(s => s.Alignment.Min(v => System.Numerics.Vector3.DistanceSquared(v, p))).First();
                    var path = street.Alignment;
                    street.Structure = true;
                    float Station(System.Numerics.Vector3 q) =>
                        MathF.Sqrt((q.X - p.X)*(q.X - p.X) + (q.Z - p.Z)*(q.Z - p.Z));
                    int middle = Array.IndexOf(path, path.OrderBy(Station).First());
                    for (int i = 1; i < path.Length - 1; i++)
                    {
                        var end = i < middle ? path[0] : path[^1];
                        float u = Math.Clamp((Station(path[i]) - 25) / (Station(end) - 25), 0, 1);
                        path[i].Y = deck + (end.Y - deck) * u * u * (3 - 2 * u);
                    }
                }
            }

            private void Basin()
            {
                Route("Juniper Parkway",2,60,exits[1],Signal(9650,3000,39),At(8800,3000,31),
                    At(8100,3000,28,Control.Priority),Signal(7450,3000,27),exits[11],
                    Signal(5070,3000,17),At(4080,2520,16),exits[6],At(2100,3000,7),At(1520,2350,5));
                Route("High",3,60,At(7450,1150,24),exits[8],Signal(7450,2360,28),At(7450,3000));
                int a=At(7450,3000);
                foreach (var next in new[]{At(7450,3620,24),At(7450,4130,21),At(7450,4740,23),At(7450,5350,32)})
                {
                    Link("High",a,next,3,60,RoadClass.Arterial,bridge:true);
                    a=next;
                }
                Link("High",a,At(7450,6450),3,55,RoadClass.Arterial,bridge:true);
                Route("High",3,55,At(7450,6450),Signal(7450,7500,60),exits[3],At(8280,9160,51));
                Route("West",2,50,exits[7],At(4860,2060,15),At(4860,2690,16),At(5070,3000),
                    At(5070,3860,8));
                Link("West",At(5070,3860),exits[10],2,50,RoadClass.Arterial,bridge:true);
                Link("West",exits[10],At(5070,4600,8),2,50,RoadClass.Arterial,bridge:true);
                Link("West",At(5070,4600),At(5200,5260,35),2,50,RoadClass.Arterial,bridge:true);
                city.drawbridgeStreet = city.Streets[^1];
                WestDrawbridge.Grade(city.drawbridgeStreet);
                Route("West",2,50,At(5200,5260),At(5400,5800));
                Route("Mercy",2,50,At(5200,5260),At(6500,5350,32),At(7450,5350));
                // Shore continues around the bend. Only the Yard approach stops.
                Route("Yard",1,40,At(3870,3900,9,Control.Priority),At(4120,3900,11),At(5070,3860),At(6150,3820,13),
                    At(7100,3820,12),At(7890,3820,12),At(7980,3820,12),At(8800,3820,20));
                foreach (var street in city.Streets)
                    if (street.Name == "Yard") street.Width = 4.6f;
                Route("Dock Lane",1,40,exits[6],At(4120,3180,14),At(4120,3900));
                Route("Produce",1,40,At(8100,3000),At(7980,3240,21),At(7980,3820));
                Route("Cold Store",1,40,At(7450,3620),At(7890,3820));
                Route("Foundry",1,35,At(5070,3000),At(5770,3290,15),At(6150,3210,14),exits[11]);
                Route("Milk",1,55,At(8800,3000),At(8800,3820));
                // Extra receiving width for articulated lefts from Parkway.
                // Keep both directions on the same graded freight gate approach.
                city.Streets[^1].Width = 4.4f;
                Link("Milk",At(8800,3820),At(8800,4130,26),bridge:true);
                Link("Milk",At(8800,4130),At(8800,4850,11),bridge:true);
                Route("Milk",1,55,At(8800,4850),At(8640,5320,17));
                Link("Milk",At(8640,5320),At(8950,5880,27),speed:55,treatment:StreetTreatment.FarmFence,bend:24);
                Route("Milk",1,50,At(8950,5880),At(9160,6240,34),At(8800,6450));
                Route("Orchard",1,45,At(9160,6240),At(10270,6240,39),At(10350,6540,50));
                Site("cargo/yard",6150,3820); Site("cargo/dairy",8950,5880);
                Site("cargo/produce",7980,3240); Site("job/foundry",5770,3290);
            }

            private void Juniper()
            {
                city.Home = At(9650,2600,43);
                places.Add("home/juniper",city.Home);
                Link("Water Tower",city.Home,At(9650,2820,41),speed:30,kind:RoadClass.Local,treatment:StreetTreatment.Parking);
                Route("Tower",1,35,At(9650,2820),At(9650,3000));
                int[] columns = {8800,9020,9230,9430,9650,9850,10000};
                int[] rows = {2140,2360,2580,2820};
                for (int j=0;j<rows.Length;j++)
                for (int i=0;i<columns.Length;i++)
                {
                    int e=columns[i],n=rows[j];
                    if (e==9650 && n==2580) continue;
                    int id=At(e,n,e==9650 && n==2820 ? 41 : 33+(e-8800)*.007f+(3000-n)*.005f);
                    if (i>0 && !(j==2 && i==5))
                        Link("Juniper "+j,ports[(columns[i-1],n)],id,speed:30,kind:RoadClass.Local,treatment:StreetTreatment.Parking);
                    if (j>0 && !(i==4 && j==3))
                        Link("Bench "+i,ports[(e,rows[j-1])],id,speed:30,kind:RoadClass.Local,treatment:StreetTreatment.Parking);
                    if ((i+j)%2==0) places.Add($"home/bench/{i}/{j}",id);
                }
                Route("School",1,35,At(8800,2820),At(8800,3000));
                Route("Outer",1,40,At(10000,2820),exits[1]);
                Route("Cartwheel",1,35,At(7450,2360),At(7690,2360,29),At(8100,2360,30),At(8410,2360,32),At(8800,2360));
                Route("Retail",1,30,At(7690,2360),At(7690,2710,29),At(8100,2710,29,Control.Stop),At(8410,2710,31),At(8410,2360));
                Route("Store exit",1,25,At(8100,2710),At(8100,3000));
                Route("Storage",1,25,At(7690,2360),At(7900,2110,28),At(8290,2110,31),At(8410,2360));
                Route("Dry Creek",1,55,At(10000,2360),At(10430,2060,57));
                Link("Dry Creek",At(10430,2060),At(10960,1300,85),speed:50,treatment:StreetTreatment.FarmFence,bend:68);
                Route("Ranch",1,55,At(10960,1300),At(9980,980,65,Control.Stop),At(8650,1020,34),At(7450,1150));
                Site("visit/cartwheel",8100,2710); Site("visit/wash",8410,2360); Site("visit/storage",8290,2110);
                Site("job/cartwheel",7690,2710); Site("cargo/ranch",10960,1300);
            }

            private void Meadowbrook()
            {
                // The upper street follows Ranch. A short loop on the west
                // and a second outlet to the east keep return trips local.
                int[] east = { 8440, 8650, 8870, 9100, 9340 };
                int[] north = { 310, 525, 745 };
                string[] streets = { "Clover Way", "Meadowbrook", "Paddock" };
                string[] cross = { "Bridle", "Lark", "Foal", "Chestnut", "Sorrel" };
                for (int j = 0; j < north.Length; j++)
                for (int i = 0; i < east.Length; i++)
                {
                    if (i == 0 && j == 0) continue;
                    int e = east[i], n = north[j];
                    // Both apartment driveways need a straight, level frontage.
                    float level = j < 2 && (i == 1 || i == 2) ? 32 + 2 * j :
                        26 + (e - 8440) * .018f + (n - 310) * .011f;
                    int id = At(e, n, level);
                    if (i > 0 && (i > 1 || j > 0))
                        Link(streets[j], At(east[i-1], n), id, speed:30, kind:RoadClass.Local,
                            treatment:StreetTreatment.Parking, bend:j == 0 && i > 2 ? 15 : 0);
                    if (j > 0 && (i > 0 || j > 1) && !(i == 3 && j == 2))
                        Link(cross[i], At(e, north[j-1]), id, speed:30, kind:RoadClass.Local,
                            treatment:StreetTreatment.Parking);
                    if ((i + j) % 2 == 0) places.Add($"home/meadowbrook/{i}/{j}", id);
                }
                Link("Lark", At(8650,745), At(8650,1020), speed:35);
                Link("Paddock", At(9340,745), At(9980,980), speed:45, bend:90);
            }

            private void North()
            {
                int[] cols={3990,4250,4480,4750,5000,5450};
                int[] rows={7190,7500,7750,7980,8160};
                for(int j=0;j<rows.Length;j++)
                for(int i=0;i<cols.Length;i++)
                {
                    int e=cols[i],n=rows[j];
                    // Lower the last two northern blocks to clear the Green viaduct.
                    float cut = n == 8160 && e >= 5000 ? 2.2f : 0;
                    int id=At(e,n,54+(8160-n)*.012f+(e-4750)*.005f-cut);
                    if(i>0 && !(j==2 && i==5))
                        Link("Oaks "+j,ports[(cols[i-1],n)],id,speed:35,kind:RoadClass.Local,
                            treatment:StreetTreatment.Parking, bend:i<3?16:0);
                    if(j>0)
                        Link(i==5?"West":"Grove "+i,ports[(e,rows[j-1])],id,i==5?2:1,35,
                            i==5?RoadClass.Arterial:RoadClass.Local,treatment:StreetTreatment.Parking);
                    if((i+j)%3==1) places.Add($"home/grove/{i}/{j}",id);
                }
                Route("West",2,45,At(5400,7100),At(5450,7190));
                Route("West",2,45,At(5450,8160),exits[4],At(6500,8950,49),At(8280,9160));
                Route("Clinic",2,45,At(5450,7500),At(6500,7500,66),At(7450,7500));
                Route("Golf",1,40,At(3450,6450),At(3490,7330,41),At(3990,7750));
                Route("Marina",2,40,At(2430,6450),At(2830,7120,28),exits[5],At(3570,8850,49),At(4480,8160));
                Route("Saddle",1,50,At(9450,6950),At(9300,7690,59),At(9520,8230,66),
                    At(9460,9540,51),At(8280,9160));
                Route("Radio",1,50,At(9450,6950),At(10350,6540),At(11060,6990,84),
                    At(11540,7750,119),At(11350,8370,144),At(10930,8540,143),
                    At(11140,8910,123),At(10520,9390,86),At(9460,9540));
                Route("Offices",1,35,At(8800,6450),At(8970,7080,46),At(9330,7290,48),At(9450,6950));
                Route("Bowl",1,35,At(8280,9160),At(7620,8800,55),At(7450,7500));
                Site("home/oaks",4480,8160); Site("visit/golf",3490,7330);
                Site("job/bowl",8280,9160); Site("visit/bowl",7620,8800); Site("job/mercy",7450,7500);
                Site("job/summit",9450,6950); Site("job/office",9330,7290); Site("job/terrace",8970,7080);
            }

            private void West()
            {
                // Two skew terminal arms cross the busy two-lane airport approach.
                Route("Airport",2,50,exits[7],Signal(4860,1290,14),At(5950,1290,14),At(6500,1290,16),At(7450,1150));
                Route("Terminal",1,25,At(4860,1290),At(4440,1190,14),At(4470,930,14),At(5180,930,14),At(5310,1190,14),At(4860,1290));
                Route("Hotel",1,35,At(4080,2520),At(4330,2960,15),At(5070,3000));
                Route("Beach Road",1,45,At(1520,2350),At(2150,2020,8),At(3240,2020,15),At(4080,2520));
                Route("Hotels",1,40,At(4080,2520),At(4250,2060,16),At(4860,2060));
                Route("Strand",1,45,At(1380,1100,4),At(1520,2350),At(1060,3620,4),At(1000,4270,4));
                Link("Kite",At(1060,3620),At(1910,4600,8),bridge:true);
                Link("Resort",At(1910,4600),At(2700,4910,8),bridge:true);
                Link("Marina",At(2700,4910),At(3450,5300,14),bridge:true);
                Route("Shore",2,45,exits[6],At(3870,3900),At(3920,4310,4));
                Link("Shore",At(3920,4310),At(3920,4600,11),2,45,RoadClass.Arterial,bridge:true);
                Link("Shore",At(3920,4600),At(3450,5300),2,45,RoadClass.Arterial,bridge:true);
                Route("Shore",2,45,At(3450,5300),At(2610,5820,13),At(2430,6450));
                Route("Cliff",1,40,At(1040,5200,4),At(1040,5440,5),At(1520,6230,11),At(2430,6450));
                Route("Vista",1,45,At(1520,6230),At(1330,7540,42),At(1600,8600,65),At(1080,9600,73),At(2320,9370,62),exits[5]);
                Site("job/terminal",4860,1290); Site("cargo/air",5950,1290); Site("visit/hotel",4330,2960);
                Site("visit/strand",1520,2350); Site("visit/kite",1910,4600); Site("home/cliff",1600,8600);
                Site("visit/marina",2430,6450); Site("visit/terminal",4470,930);
            }
        }
    }
}
