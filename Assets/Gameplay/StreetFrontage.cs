using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private bool HasBay(City.Street street) => !street.HasParking &&
            city.StreetWorks?[street] == StreetTreatment.Parking && !street.Elevated && !street.Shared;

        private static float BayWidth(City.Street street, int i) =>
            Mathf.SmoothStep(0, 2.5f, Mathf.Min(i, street.Pavement.Length - 1 - i) / 4f);

        private void BuildStreetWorks(City.Street street)
        {
            if (city.StreetWorks == null) return;
            switch (city.StreetWorks[street])
            {
                case StreetTreatment.Parking:
                    if (!street.Elevated && !street.Shared && !street.HasParkingChicane) CurbParking(street);
                    break;
                case StreetTreatment.Downtown: Downtown(street); break;
                case StreetTreatment.RidgeCut: RockCut(street, .36f, .9f, 12); break;
                case StreetTreatment.CreeksideCut:
                    Underpass(street);
                    RockCut(street, .45f, .84f, 7);
                    break;
                case StreetTreatment.Ditch: FieldEdge(street, false); break;
                case StreetTreatment.FarmFence: FieldEdge(street, true); break;
            }
        }

        // Independent streams keep the parking stable when an unrelated parcel changes.
        private System.Random ParkingSeed(City.Street street, int side, int station) =>
            new(unchecked(city.WorldSeed.Value * 193 + street.From * 3191 + street.To * 1171 + side * 41 + station));

        private void DrivewayVehicle(City.Street street, int i, int side, Vector3 curb, Vector3 end)
        {
            var random = ParkingSeed(street, side, i);
            if (random.Next(4) == 0 || Vector3.Distance(curb, end) < 6.1f) return;
            var heading = (end - curb).normalized;
            var position = end - heading * 3.4f;
            if (!ClearOfRoads(roads, position, 2.5f, 2) || BreakwaterParkingReserved(position, 2.5f)) return;
            ParkVehicle("Driveway car", position, random.Next(2) == 0 ? heading : -heading, random);
        }

        private void CurbParking(City.Street street)
        {
            var points = street.Pavement;
            for (int side = -1; side <= 1; side += 2)
            {
                var random = ParkingSeed(street, side, -1);
                driveways.TryGetValue((street, side), out var entries);
                for (int i = 5 + random.Next(2); i < points.Length - 5; i += 2)
                {
                    var middle = Unity(points[i]);
                    if (street.From == city.Home && Vector3.Distance(middle, Unity(points[0])) < 45) continue;
                    if (entries != null && entries.Exists(entry =>
                        Vector3.Distance(middle, entry.position) < entry.width * .5f + 3.2f)) continue;
                    var heading = Unity(points[i + 1] - points[i - 1]).normalized * side;
                    float rim = street.HalfPavement + (HasBay(street) ? BayWidth(street, i) : 0);
                    if (random.Next(8) == 0)
                    {
                        var hydrant = Unity(City.DeckPoint(street, i, side * (rim + 1.7f))) + Vector3.up * .22f;
                        if (ClearOfRoads(roads, hydrant, .45f, 1) && ReserveFrontage(hydrant, 1))
                            Box("Hydrant", hydrant + Vector3.up * .36f, new Vector3(.37f, .72f, .37f), red);
                        continue;
                    }
                    if (random.Next(4) == 0) continue;
                    var at = Unity(City.DeckPoint(street, i, side * (rim - 1.22f))) + Vector3.up * City.RoadHeight;
                    if (city.Rail != null && city.Rail.Intersects(Numeric(at), 6)) continue;
                    if (!ReserveFrontage(at, 2.4f)) continue;
                    ParkVehicle("Curbside car", at, heading, random);
                }
            }
        }

        private void ParkVehicle(string name, Vector3 position, Vector3 heading, System.Random random)
        {
            var rotation = Quaternion.LookRotation(heading);
            float length = 3.88f + random.Next(6) * .11f;
            var colour = random.Next(6);
            var paint = colour < 4 ? buildings[colour] : colour == 4 ? signBlue : white;
            AddParkedCar(name, position, rotation, paint, length);
        }

        private void Downtown(City.Street street)
        {
            var points = street.Pavement;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 5; i < points.Length - 5; i += 4)
            {
                var outward = Unity(City.Right(points, i)) * side;
                var front = -outward;
                var rotation = Quaternion.LookRotation(front);
                var center = Unity(City.DeckPoint(street, i, side * (street.HalfPavement + 9.25f)));
                float height = 13 + (street.From + i + side) % 12;
                float width = 15.5f;
                if (city.IsBreakwater)
                {
                    // Shared lot boundaries keep whole blocks contiguous. A
                    // reserved court or alley still removes an entire frontage.
                    Vector3 Boundary(int j) => Unity(City.DeckPoint(street, j, side * (street.HalfPavement + 9.25f))) +
                        rotation * Vector3.right * (1.25f * ((street.To + j / 4) % 3 - 1));
                    var a = Boundary(i - 2);
                    var b = Boundary(i + 2);
                    center = (a + b) * .5f;
                    width = Vector3.Distance(a, b) - .05f;
                    height += 3 * ((street.From + i) % 5);
                }
                if (!ClearOfRoads(roads, center, 8.2f, height) ||
                    !ReserveFrontage(center, city.IsBreakwater ? width * .49f : 9.5f)) continue;
                var facade = Box("Streetfront shops", center + Vector3.up * ((height - 2) * .5f),
                    new Vector3(width, height + 2, 14), buildings[(i / 4 + street.To) % 4]);
                facade.transform.rotation = rotation;
                var storefront = center + front * 7.04f;
                var glazing = Box("Display windows", storefront + Vector3.up * 1.75f,
                    new Vector3(width - 1.7f, 2.45f, .12f), Dark);
                glazing.transform.rotation = rotation;
                Object.Destroy(glazing.GetComponent<Collider>());
                var door = Box("Shop entrance", storefront + front * .08f + Vector3.up * 1.4f,
                    new Vector3(2, 2.6f, .12f), Concrete);
                door.transform.rotation = rotation;
                Object.Destroy(door.GetComponent<Collider>());
                if (city.IsBreakwater)
                {
                    // Furniture stays against the facade, leaving a clear
                    // walking strip and keeping both sides of each court open.
                    var near = storefront + front * .42f + rotation * Vector3.right * 4.4f;
                    var feature = (street.From + i / 4 + side + 1) % 9;
                    void Fixture(string name, float y, float w, float h, float depth, Material material) =>
                        Box(name, near + Vector3.up * y, new Vector3(w, h, depth), material).transform.rotation = rotation;
                    switch (feature)
                    {
                        case 0: Fixture("Parking meter", .83f, .18f, 1.67f, .16f, Dark); break;
                        case 1: Fixture("Waste bin", .55f, .55f, 1.1f, .54f, Dark); break;
                        case 2: Fixture("Bench", .38f, 1.96f, .76f, .62f, roof); break;
                        case 3: Fixture("Utility cabinet", .80f, 1.15f, 1.6f, .6f, Concrete); break;
                        case 4: Tree(near, 4.7f); break;
                        case 5: Fixture("Streetlight", 2.8f, .16f, 5.6f, .16f, Dark);
                            Fixture("Lamp", 5.55f, .5f, .52f, .52f, white); break;
                        case 6: Fixture("Cafe counter", .53f, 3.3f, 1.06f, .8f, roof);
                            Fixture("Cafe awning", 3.25f, 5, .17f, 1.42f, Paint); break;
                        default: Fixture("Planter", .50f, 3.15f, 1, .64f, Concrete);
                            Fixture("Hedge", 1.13f, 3.11f, .35f, .59f, Grass); break;
                    }
                    continue;
                }
                var wall = (street.From + i / 4) % 3 == 0;
                var at = storefront + front * 1.02f + rotation * Vector3.right * 4.4f;
                var planter = Box(wall ? "Patio wall" : "Planter", at + Vector3.up * .54f,
                    new Vector3(5, wall ? 1.12f : .8f, .7f), Concrete);
                planter.transform.rotation = rotation;
                if (!wall)
                {
                    var foliage = Box("Hedge", at + Vector3.up * 1.13f, new Vector3(4.85f, .42f, .65f), Grass);
                    foliage.transform.rotation = rotation;
                    Object.Destroy(foliage.GetComponent<Collider>());
                }
            }
        }
    }
}
