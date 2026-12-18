using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        public bool BreakwaterParkingReserved(Vector3 center, float radius)
        {
            if (!city.IsBreakwater) return false;
            if (roads.Workplace != null)
            {
                var local = roads.Workplace.Local(Numeric(center));
                if (local.X >= 73 - radius && local.X <= 163 + radius &&
                    local.Y >= 5 - radius && local.Y <= 56 + radius) return true;
            }
            foreach (var site in roads.Facilities)
                if (site.Contains(Numeric(center), radius)) return true;
            return false;
        }

        private readonly Dictionary<(int x, int z), (float height, float weight)> parkingGrades = new();

        private void IndexParkingGrades()
        {
            // Sample a graded pad on precisely the same 12 m lattice as Ground.
            // A shoulder of one cell diagonal protects the outer bays from
            // coarse triangles rising through the slab on the mountain side.
            foreach (var site in roads.Facilities)
            {
                if (site.Kind is FacilityKind.Angled or FacilityKind.Parallel) continue;
                bool large = site.Kind is FacilityKind.Garage or FacilityKind.Lot;
                int reach = large ? 17 : 4;
                int cx = Mathf.RoundToInt(site.Origin.X / TerrainStep);
                int cz = Mathf.RoundToInt(site.Origin.Z / TerrainStep);
                for (int i = cx - reach; i <= cx + reach; i++)
                for (int j = cz - reach; j <= cz + reach; j++)
                {
                    var offset = new System.Numerics.Vector3(i * TerrainStep, 0, j * TerrainStep) - site.Origin;
                    float x = System.Numerics.Vector3.Dot(offset, site.Forward);
                    float z = System.Numerics.Vector3.Dot(offset, site.Into);
                    float dz = large ? Mathf.Max(0, z - (site.Floors > 1 ? 109 : 90)) : Mathf.Max(0, z - 30);
                    float dx = large ? Mathf.Max(0, Mathf.Abs(x - 34) - 46) : Mathf.Max(0, Mathf.Abs(x - 2.65f) - 5);
                    float distance = Mathf.Max(Mathf.Max(dx, dz), -z);
                    if (distance > (large ? 44 : 15)) continue;
                    float weight = large ? Mathf.SmoothStep(1, 0, (distance - 17) / 27) :
                        Mathf.SmoothStep(1, 0, (distance - 10) / 5);
                    float level = site.World(x, z).Y - (large ? .32f : .18f);
                    if (!parkingGrades.TryGetValue((i, j), out var old) || weight > old.weight ||
                        weight == old.weight && level < old.height)
                        parkingGrades[(i, j)] = (level, weight);
                }
            }
        }

        private int drivewayHomes;

        private void DrivewayHome(ParkingFacility site, City.Street street)
        {
            // Place the garage on the simulated bay axis before random frontage.
            var house = Unity(site.HouseCenter);
            const float radius = ParkingFacility.HouseRadius;
            if (!ClearOfRoads(roads, house, radius, 7) || !ReserveFrontage(house, radius))
            {
                Debug.LogWarning($"No house parcel for {site.Name} at {house}");
            }
            else
            {
                int id = site.Approach.Id;
                Building(house, -Unity(site.Into), 4 + .3f * (id % 3), false,
                    buildings[id % buildings.Length], false, hasDriveway: true);
                drivewayHomes++;
            }

            // The site origin is in the driving lane. Meet the far edge of
            // the sidewalk beyond any extra curb parking strip.
            int mid = street.Pavement.Length / 2;
            float rim = street.HalfPavement + (HasBay(street) ? BayWidth(street, mid) : 0);
            float start = rim + 2.4f - street.Width * .5f;
            float tilt = street.CrossGrade[mid] * (street.From == site.Approach.From ? 1 : -1);
            Vector3 Lip(float x)
            {
                var point = Unity(site.World(x, start));
                point.y = site.World(x, 0).Y + tilt * start + .02f;
                return point;
            }
            const float half = 1.575f;
            var pad = new[] { Lip(-half), Lip(half), Unity(site.World(-half, 12)), Unity(site.World(half, 12)),
                house - Unity(site.Into) * 5 - Unity(site.Forward) * (2.65f + half),
                house - Unity(site.Into) * 5 - Unity(site.Forward) * (2.65f - half) };
            Surface("Home driveway", pad, new List<int> { 0,1,2,1,3,2, 2,3,4,3,5,4 }, Concrete, true);
        }

        private readonly Dictionary<(City.Street, int), ParkingFacility> garageFronts = new();

        // Downtown garages have straight frontages. Trim each sidewalk strip
        // precisely at both apron edges, including its collision triangles.
        private void GarageSidewalk(ParkingFacility site, Vector3[] rows)
        {
            var v = new List<Vector3>();
            var triangles = new List<int>();
            float Station(Vector3 p) => Vector3.Dot(p - Unity(site.Origin), Unity(site.Forward));
            for (int i = 0; i + 4 < rows.Length; i += 4)
            {
                float a = Station(rows[i]), b = Station(rows[i + 4]);
                void Slice(float from, float to)
                {
                    float start = Mathf.Clamp01((from - a) / (b - a));
                    float end = Mathf.Clamp01((to - a) / (b - a));
                    if (Mathf.Abs(start - end) < .0001f) return;
                    int first = v.Count;
                    for (int j = 0; j < 4; j++)
                    {
                        v.Add(Vector3.Lerp(rows[i+j], rows[i+j+4], start));
                        v.Add(Vector3.Lerp(rows[i+j], rows[i+j+4], end));
                        int n = first + j*2;
                        if (j > 0) Quad(triangles, n, n-2, n+1, n-1);
                    }
                }
                Slice(float.NegativeInfinity, -5);
                Slice(5, 63);
                Slice(73, float.PositiveInfinity);
            }
            Surface("Garage sidewalk", v.ToArray(), triangles, Concrete, true, sidewalk: true);
        }

        private void BuildBreakwaterParking()
        {
            foreach (var site in roads.Facilities)
            {
                var lane = site.Approach;
                var street = city.Streets[lane.Road];
                int side = street.From == lane.From ? 1 : -1;
                var key = (street, side);
                if (!driveways.TryGetValue(key, out var aprons)) driveways[key] = aprons = new();
                void DropCurb(float distance, float width) => aprons.Add((Unity(lane.At(distance, out _)), width));
                if (site.Kind is FacilityKind.Parallel or FacilityKind.Angled)
                {
                    bool angled = site.Kind == FacilityKind.Angled;
                    float x0 = angled ? -4 : -12;
                    float x1 = angled ? 7 : 0;
                    float depth = angled ? 8 : 4.65f;
                    var bay = Unity(site.Bay(0));
                    var forward = Unity(site.Facing(0));
                    var across = Vector3.Cross(Vector3.up, forward);
                    DropCurb(site.EntryAlong + (x0 + x1) * .5f, 18);
                    Vector3 Pad(float x, float z) => Unity(site.World(x, z)) + Vector3.up * .018f;
                    var pavement = new[] { Pad(x0,0), Pad(x1,0), Pad(x0,depth), Pad(x1,depth) };
                    Surface(angled ? "Angled bay" : "Parallel bay", pavement, new List<int> { 0,1,2,1,3,2 }, Road, true);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        if (angled) Mark(bay + across * (1.5f * i) + Vector3.up * .018f, forward, 5.4f, white);
                        else Mark(bay + forward * (3.65f * i) + Vector3.up * .018f, across, 2.4f, white);
                    }
                    if (angled)
                        Mark(bay + forward * 2.7f + Vector3.up * .018f, across, 3, white);
                    continue;
                }
                if (site.Kind == FacilityKind.Driveway)
                {
                    DropCurb(site.EntryAlong, 13);
                    DrivewayHome(site, street);
                    continue;
                }
                bool garage = site.Kind == FacilityKind.Garage;
                float lip = 1.55f;
                if (garage)
                {
                    garageFronts[key] = site;
                    float laneOffset = street.OneWay ? lane.Side - (street.Lanes - 1) * .5f : lane.Side + .5f;
                    lip = street.HalfPavement - street.Width * laneOffset;
                }
                const float width = 10;
                DropCurb(site.EntryAlong, width + 5);
                DropCurb(site.ExitAlong, width + 5);
                Vector3 P(float x, float z, int floor = 0) => Unity(site.World(x, z, floor));

                void Slab(float x0, float x1, float z0, float z1, int floor, bool uphill = false, bool shell = false)
                {
                    int high = floor + (uphill ? 1 : 0);
                    var corners = new[] { P(x0, z0, floor), P(x1, z0, high), P(x0, z1, floor), P(x1, z1, high) };
                    var triangles = new List<int> { 0, 1, 2, 1, 3, 2 };
                    Surface("Garage pavement", corners, triangles, Road, true);
                    if (shell)
                    {
                        // The top surface and driving collider coincide. The soffit
                        // ends below them and leaves the full ramp openings clear.
                        var down = Vector3.down * .25f;
                        var bottom = new[] { corners[0] + down, corners[1] + down, corners[2] + down, corners[3] + down };
                        MakeMesh("Parking soffit", bottom, new List<int> { 0, 2, 1, 1, 2, 3 }, Concrete, true);
                    }
                }

                void Apron(float x)
                {
                    for (int i = 0; i < 2; i++)
                        Slab(x - width / 2, x + width / 2, i == 0 ? lip : 5, i == 0 ? 5 : 21, 0);
                }
                Apron(0);
                Apron(68);

                Vector3 into = Unity(site.Into), along = Unity(site.Forward);
                if (site.Name.StartsWith("Apartment ", System.StringComparison.Ordinal))
                    ApartmentFrontage(site, into, along);
                void SignAt(string name, float x, float z, int floor, Vector3 dir)
                {
                    var at = P(x, z, floor);
                    Sign(name, at + Vector3.up * 2.57f, dir, signBlue, 5.2f, roads,
                        at + Vector3.Cross(Vector3.up, dir) * 3);
                }

                SignAt(site.Name.ToUpperInvariant() + "  ENTRY", 0, 14, 0, into);
                SignAt("EXIT", 68, 14, 0, -into);
                for (int k = 0; k < site.Floors; k++)
                {
                    Slab(-12, 80, 21, 90, k, shell: garage);
                    for (int j = 0; j < site.PerFloor; j++)
                    {
                        var bay = Unity(site.Bay(k * site.PerFloor + j));
                        bool wall = site.Stall(j).wall != 0;
                        var across = wall ? into : along;
                        var depth = wall ? along : into;
                        Mark(bay - across * 1.5f, depth, 5.6f, white);
                        if (wall ? (j+1-ParkingFacility.MiddleBays) % ParkingFacility.WallBays == 0 :
                            j % 17 == 16 || j + 1 == site.PerFloor)
                            Mark(bay + across * 1.5f, depth, 5.6f, white);
                        Mark(bay + Unity(site.Facing(k * site.PerFloor + j)) * 2.8f, across, 3, white);
                    }
                    if (!garage) continue;
                    Slab(-12, 10, 90, 109, k, shell: true);
                    Slab(58, 80, 90, 109, k, shell: true);
                    foreach (float x in new[] { -12, 80 })
                    {
                        BarrierBox(P(x, 21, k), P(x, 109, k), true);
                        for (int j = 0; j < 5; j++) Pier(P(x, 21 + j * 22, k));
                    }
                    for (int j = 0; j < 4; j++) Pier(P(10 + j * 16, 51, k));
                    if (k == 0)
                    {
                        BarrierBox(P(-12, 21), P(-5, 21), true);
                        BarrierBox(P(5, 21), P(63, 21), true);
                        BarrierBox(P(73, 21), P(80, 21), true);
                    }
                    else BarrierBox(P(-12, 21, k), P(80, 21, k), true);
                    BarrierBox(P(10, 90, k), P(58, 90, k), true);
                    BarrierBox(P(-12, 109, k), P(10, 109, k), true);
                    BarrierBox(P(58, 109, k), P(80, 109, k), true);
                    if (k == 0) BarrierBox(P(58, 90), P(58, 109), true);
                    if (k == site.Floors - 1) BarrierBox(P(10, 90, k), P(10, 109, k), true);
                    else
                    {
                        Slab(10, 58, 92.5f, 99.5f, k, true, true);
                        Slab(10, 58, 100.5f, 107.5f, k, true, true);
                        foreach (float z in new[] { 92.5f, 99.5f, 100.5f, 107.5f })
                            BarrierBox(P(10, z, k), P(58, z, k + 1), true);
                        SignAt("UP  /  " + (k + 2), 9, ParkingFacility.UpRamp, k, along);
                    }
                    if (k > 0) SignAt("DOWN  /  " + k, 59, ParkingFacility.DownRamp, k, -along);
                    SignAt("LEVEL " + (k + 1), -1, 72, k, into);
                    SignAt(k == 0 ? "EXIT  ↑" : "DOWN  ↑", k == 0 ? 69 : 67, k == 0 ? 35 : 72, k, k == 0 ? -into : into);

                    void Pier(Vector3 at)
                    {
                        if (k + 1 == site.Floors) return;
                        // Stop inside the 25 cm soffit, below the driving surface.
                        var column = Box("Parking column", at + Vector3.up * 1.72f,
                            new Vector3(.54f, 3.44f, .54f), Concrete);
                        column.transform.rotation = Quaternion.LookRotation(into);
                    }
                }
            }

            void Mark(Vector3 at, Vector3 dir, float length, Material ink)
            {
                var half = dir * (length * .5f);
                Strip(new[] { Numeric(at - half), Numeric(at + half) }, -.055f, .055f, .027f, ink, false);
            }
        }

        private void ApartmentFrontage(ParkingFacility site, Vector3 into, Vector3 along)
        {
            var orientation = Quaternion.LookRotation(into);
            foreach (int z in new[] { 34, 75 })
            {
                var at = Unity(site.World(116, z));
                at.y = TerrainSurface(at);
                if (!ClearOfRoads(roads, at, 18, 28) || !ReserveFrontage(at, 18)) continue;
                int floors = 4 + (site.Approach.Id + z) % 3;
                float height = 3.35f * floors;
                var facade = buildings[(site.Approach.Id + z) % buildings.Length];
                var building = Box("Apartment block", at + Vector3.up * (height * .5f - 2),
                    new Vector3(24, height + 4, 22), facade);
                building.transform.rotation = orientation;
                for (int i = 0; i < floors; i++)
                {
                    var windows = Box("Apartments", at + Vector3.up * (2.2f + i * 3.35f),
                        new Vector3(24.1f, 1.3f, 22.1f), Dark);
                    windows.transform.rotation = orientation;
                    Object.Destroy(windows.GetComponent<Collider>());
                    var balcony = Box("Balconies", at - along * 12.4f + Vector3.up * (1.1f + i * 3.35f),
                        new Vector3(2, .28f, 18), Concrete);
                    balcony.transform.rotation = orientation;
                    Object.Destroy(balcony.GetComponent<Collider>());
                }
                var walk = Unity(site.World(80, z));
                Path("Apartment walk", walk.x + 6000, walk.z + 5000,
                    at.x + 6000 - along.x * 12, at.z + 5000 - along.z * 12, 2.4f, Concrete);
            }
        }
    }
}
