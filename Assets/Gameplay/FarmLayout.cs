using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private static int PastureGate(City.Street street) =>
            Mathf.RoundToInt((street.Pavement.Length - 1) * .79f);

        // A through stock lane at WestFarm and a smaller arable farm at
        // East Valley. Both use public road openings already in the layout.
        private void BuildFarms()
        {
            if (city.StreetWorks == null) return;
            foreach (var road in city.Streets)
            {
                bool west = city.StreetWorks[road] == StreetTreatment.FarmFence;
                if (!west && city.StreetWorks[road] != StreetTreatment.Ditch) continue;
                var deck = road.Pavement;
                int gate = west ? PastureGate(road) : deck.Length / 2;
                var origin = Unity(deck[gate]);
                var right = Unity(City.Right(deck, gate));
                var along = Vector3.Cross(right, Vector3.up);
                Vector3 At(float station, float offset)
                {
                    var point = origin + station * along + offset * right;
                    point.y = TerrainSurface(point);
                    return point;
                }

                if (west)
                {
                    // Continue the roadside fence toward D2 with breaks for
                    // equipment. The field beyond the two paddocks stays open.
                    FarmFence(At(-265, 13), At(-252, 13));
                    FarmFence(At(-230, 13), At(-110, 13));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 Pen(float station, float offset) => At(station, offset * side);
                        FarmFence(Pen(-5, 17), Pen(-92, 17), Pen(-92, 68), Pen(-5, 68));
                        FarmFence(Pen(5, 17), Pen(36, 17), Pen(36, 68), Pen(5, 68));

                        var random = new System.Random(unchecked(city.WorldSeed.Value * 977 + side));
                        for (int i = 0; i < 8; i++)
                        {
                            // Loose clusters close enough to see from the road.
                            float x = i < 3 ? 12 + i * 8 : -12 - (i - 3) * 14;
                            float z = 22 + (i % 3) * 9 + random.Next(5);
                            var cow = Pen(x + random.Next(-2, 3), z);
                            if (ClearOfRoads(roads, cow, 2, 2) && ReserveFrontage(cow, 2))
                                FarmCow(cow, Quaternion.Euler(0, random.Next(360), 0), random.Next(12));
                        }
                    }
                    DirtLane(At(0, -16.7f), At(0, -72), At(-8, -89), At(-58, -89));
                    CropPlot(At(-163, 70), Quaternion.LookRotation(right), 110, 88, 0);
                    CropPlot(At(-154, -68), Quaternion.LookRotation(-right), 96, 96, 1);
                }
                else
                {
                    CropPlot(At(-99, -82), Quaternion.LookRotation(along), 94, 114, 2);
                    CropPlot(At(95, -82), Quaternion.LookRotation(along), 94, 112, 0);
                }

                // The farmhouse faces the lane. A spur leads to the barn doors.
                int bank = west ? 1 : -1;
                float yard = west ? 88 : 49;
                var barn = At(-18, bank * (yard + 18));
                var house = At(19, bank * yard);
                if (ClearOfRoads(roads, barn, 13, 13) && ReserveFrontage(barn, 13))
                    FarmBarn(barn, Quaternion.LookRotation(-bank * right));
                if (ClearOfRoads(roads, house, 8, 9) && ReserveFrontage(house, 8))
                    FarmHouse(house, Quaternion.LookRotation(-along));
                DirtLane(At(0, west ? 16.7f : -road.HalfPavement - 2.45f), At(0, bank * yard), At(13, bank * yard));
                DirtLane(At(0, bank * (yard - 5)), At(-18, bank * yard), At(-18, bank * (yard + 8)));
            }
        }

        private void FarmFence(params Vector3[] corners)
        {
            void Post(Vector3 p) =>
                Box("Field fence post", p + Vector3.up * .6f, new Vector3(.22f, 1.5f, .22f), roof);

            var previous = corners[0];
            Post(previous);
            for (int i = 1; i < corners.Length; i++)
            {
                int spans = Mathf.CeilToInt(Vector3.Distance(corners[i - 1], corners[i]) / 7);
                for (int j = 1; j <= spans; j++)
                {
                    var next = Vector3.Lerp(corners[i - 1], corners[i], (float)j / spans);
                    next.y = TerrainSurface(next);
                    var run = next - previous;
                    var middle = (previous + next) * .5f;
                    if (ClearOfRoads(roads, middle, run.magnitude * .5f, 2))
                    {
                        Post(next);
                        for (int rail = 0; rail < 2; rail++)
                        {
                            var bar = Box("Field fence", middle + Vector3.up * (.5f + rail * .55f),
                                new Vector3(.14f, .21f, run.magnitude + .08f), roof);
                            bar.transform.rotation = Quaternion.LookRotation(run);
                        }
                    }
                    previous = next;
                }
            }
        }
    }
}
