using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private readonly List<Vector3> marketApproach = new();
        public IReadOnlyList<Vector3> MarketApproach => marketApproach;

        private void MarketWorkAccess(Workplace site)
        {
            // Leave the south service garage alone. Enter the front court to
            // its east and meet the original aisle at the opening in the curb.
            const float start = 80, finish = 48;
            var market = roads.Lanes.First(l => l.Name == "Market" && l.Side == 0 &&
                l.Points[0].X < site.Origin.X && l.Points[0].X > site.Origin.X - 20 &&
                l.Points[0].Z < site.Origin.Z && l.Points[0].Z > site.Origin.Z - 185);
            var road = city.Streets[market.Road];
            float station = market.Project(site.World(163, finish), out var exit);
            var entry = Unity(exit) + Vector3.up * City.RoadHeight;
            int side = road.From == market.From ? 1 : -1;
            driveways[(road, side)] = new List<(Vector3, float)> { (entry, 18) };
            float end = site.Local(exit).X;
            Vector3 Point(float t, float lateral)
            {
                float x = Mathf.Lerp(start, end, t);
                float z = Mathf.SmoothStep(11.5f, finish, t) + lateral;
                var point = Unity(site.World(x, z));
                var corner = Unity(site.World(start, 11.5f + lateral));
                float roadHeight = market.At(station + lateral, out _).Y + City.RoadHeight;
                // Keep the apron above the flush sidewalk through the cut.
                // Ease back onto the traffic lane before the centreline.
                float pad = Mathf.SmoothStep(0, .03f, Mathf.Min((1 - t) * 28, t * 3));
                point.y = Mathf.Lerp(corner.y, roadHeight, Mathf.SmoothStep(0, 1, t * 1.2f)) + pad;
                return point;
            }
            const int count = 42;
            var vertices = new Vector3[(count + 1) * 2];
            var triangles = new List<int>();
            for (int i = 0; i <= count; i++)
            {
                float t = i / (float)count;
                vertices[i * 2] = Point(t, -4.5f);
                vertices[i * 2 + 1] = Point(t, 4.5f);
                if (i > 0) Quad(triangles, i * 2 - 2, i * 2, i * 2 - 1, i * 2 + 1);
                marketApproach.Add(Point(t, 0));
            }
            Surface("Market work entrance", vertices, triangles, Road, true);
            var along = Unity(site.Forward);
            var into = Unity(site.Into);
            var mouth = Point(.89f, 0);
            Sign("WORK / MARKET ENTRY", mouth + Vector3.up * 4.6f, -along, signBlue, 8, roads, mouth + into * 5.1f);
            Sign("MARKET  /  EXIT", Point(.61f, 0) + Vector3.up * 4, along, signBlue, 6, roads, Point(.61f, 5.2f));
            Sign("WORK  →", mouth - into * 12 + Vector3.up * 2.9f, into, signBlue, 4, roads, mouth - into * 12);
            Sign("←  WORK", mouth + into * 12 + Vector3.up * 2.9f, -into, signBlue, 4, roads, mouth + into * 12);
        }

        private void BuildWorkplace()
        {
            var site = roads.Workplace;
            if (site == null) return;
            var street = city.Streets[site.Approach.Road];
            driveways[(street, street.From == site.Approach.From ? 1 : -1)] =
                new List<(Vector3, float)> { (Unity(site.Origin), 15) };
            var toward = Unity(site.Into);
            var along = Unity(site.Forward);
            Vector3 At(float x, float z) => Unity(site.World(x, z));
            GameObject Block(string name, float x, float z, float y, float width, float depth, float height, Material mat)
            {
                var box = Box(name, At(x, z) + Vector3.up * y, new Vector3(width, height, depth), mat);
                box.transform.rotation = Quaternion.LookRotation(toward);
                return box;
            }
            void Slab(float x1, float x2, float z1, float z2)
            {
                var vertices = new[] { At(x1, z1), At(x2, z1), At(x1, z2), At(x2, z2) };
                Surface("Workplace lot", vertices, new List<int> { 0, 1, 2, 1, 3, 2 }, Road, true);
            }
            Slab(-7, 7, 2.8f, 5);
            Slab(-22, 80, 5, 17.6f);
            Slab(-22, 80, 17.6f, 43);
            if (city.IsBreakwater) MarketWorkAccess(site);
            Block("Curb", -15, 5, .17f, 15, .45f, .34f, Concrete);
            Block("Curb", 44, 5, .17f, 73, .45f, .34f, Concrete);
            Block("Office", 29, 51, 8, 85, 18, 18, buildings[2]);
            for (int i = 0; i < 4; i++)
                Block("Office glazing", 29, 41.92f, 3 + i * 4, 83, .12f, 1.85f, Dark);
            Block("Office doors", 25, 41.75f, 1.5f, 5, .4f, 3, signBlue);
            Block("Rear curb", 30, 40, .17f, 67, .35f, .34f, Concrete);
            Sign("WORK / PARKING", At(0, 6) + Vector3.up * 4.1f, toward, signBlue, 7, roads, At(7.8f, 6));
            foreach (int side in new[] { -1, 1 })
                Sign("P  /  WORK", At(8 * side, 6) + Vector3.up * 3.1f, -side * along, signBlue, 4, roads, At(8 * side, 7));
            for (int i = 0; i <= site.Capacity; i++)
            {
                var line = Block("Employee bay", site.BayX(i) - Workplace.Width * .5f, Workplace.Row,
                    .014f, .13f, Workplace.Depth, .02f, white);
                DisableVisualCollider(line);
            }
            for (int i = 0; i < site.Capacity; i++)
                Block("Wheel stop", site.BayX(i), Workplace.Row + 3.22f, .07f, 2.48f, .24f, .14f, Concrete);
            // Covered employee garage connections. Vehicles enter and retire
            // out of sight, never by appearing in an open bay.
            foreach (int x in new[] { -15, 73 })
            {
                Block("Garage", x, 26, 4.5f, 13, 10, 2.4f, Concrete);
                Block("Garage", x, 21, 1.5f, 13, .6f, 4, Dark);
                Block("Garage", x, 31, 1.5f, 13, .6f, 4, Dark);
                Block("Garage", x < 0 ? -21.5f : 79.5f, 26, 1.5f, .5f, 10, 4, Dark);
            }
        }

        private readonly Dictionary<ParkingCar, Rigidbody> employees = new();
        private Transform incomingShutter, outgoingShutter;
        private void GarageShutters(ParkingLot lot)
        {
            // Close the service garage sightlines before a vehicle retires.
            // A shutter yields to any body underneath it, including the player.
            void Door(ref Transform door, float x, bool approaching)
            {
                var basePoint = Unity(lot.Site.World(x, Workplace.Aisle));
                if (door == null)
                {
                    door = Box("Employee garage shutter", basePoint + Vector3.up * 1.65f,
                        new Vector3(.18f, 3.3f, 9.4f), buildings[1]).transform;
                    door.rotation = Quaternion.LookRotation(Unity(lot.Site.Into));
                    var body = door.gameObject.AddComponent<Rigidbody>();
                    body.isKinematic = true;
                }
                bool near = Mathf.Abs(lot.Player.X - x) < 6 && Mathf.Abs(lot.Player.Y - Workplace.Aisle) < 8;
                foreach (var car in lot.Cars)
                    if (Mathf.Abs(car.Position.X - x) < 3 && Mathf.Abs(car.Position.Y - Workplace.Aisle) < 6)
                        near = true;
                var target = basePoint + Vector3.up * (approaching || near ? 4.3f : 1.65f);
                door.GetComponent<Rigidbody>().MovePosition(Vector3.MoveTowards(door.position, target, Traffic.Dt * 4));
            }
            Door(ref incomingShutter, -8.5f, lot.Moving is { Position: { X: < -8 } } || lot.Waiting?.Position.X < -8);
            Door(ref outgoingShutter, 66.5f, lot.Moving is { Position: { X: > 58 and < 68 } });
        }
        private readonly List<ParkingCar> retiredEmployees = new();

        public void ResetEmployees()
        {
            foreach (var body in employees.Values)
            {
                DisplacedParking.Remove(body);
                body.gameObject.SetActive(false);
                Object.Destroy(body.gameObject);
            }
            employees.Clear();
            foreach (var shutter in new[] { incomingShutter, outgoingShutter })
                if (shutter)
                {
                    shutter.gameObject.SetActive(false);
                    Object.Destroy(shutter.gameObject);
                }
            incomingShutter = outgoingShutter = null;
        }

        public void SampleEmployees(ParkingLot lot)
        {
            foreach (var entry in employees)
            {
                if (!entry.Key.Displaced) continue;
                entry.Key.Position = lot.Site.Local(Numeric(entry.Value.position));
                entry.Key.Heading = lot.Site.Heading(Numeric(entry.Value.rotation * Vector3.forward));
            }
        }

        public void MoveEmployees(ParkingLot lot)
        {
            GarageShutters(lot);
            retiredEmployees.Clear();
            foreach (var entry in employees)
                if (!lot.Cars.Contains(entry.Key)) retiredEmployees.Add(entry.Key);
            foreach (var car in retiredEmployees)
            {
                var obj = employees[car].gameObject;
                obj.SetActive(false);
                Object.Destroy(obj);
                employees.Remove(car);
            }
            foreach (var car in lot.Cars)
            {
                if (car.Displaced) continue;
                Vector3 p = Unity(lot.Site.World(car.Position)) + Vector3.up * .55f;
                var rotation = Quaternion.LookRotation(Unity(lot.Site.Forward * car.Heading.X + lot.Site.Into * car.Heading.Y));
                if (employees.TryGetValue(car, out var body))
                {
                    body.MovePosition(p);
                    body.MoveRotation(rotation);
                    continue;
                }
                var obj = Box(car.Kevin ? "Kevin / KEVIN" : "Employee " + car.Id, p, new Vector3(1.8f, 1.08f, 4.4f),
                    car.Kevin ? red : buildings[car.Id % buildings.Length]);
                obj.transform.rotation = rotation;
                AddVehicleTrim(obj, true);
                if (car.Kevin)
                {
                    obj.transform.Find("Stationary cabin").localScale = new Vector3(.82f, .12f, .44f);
                    var windshield = Box("Windshield", new Vector3(0, .65f, .15f), new Vector3(.78f, .3f, .04f), Dark);
                    DisableVisualCollider(windshield);
                    windshield.transform.SetParent(obj.transform, false);
                    var plate = new GameObject("KEVIN plate").AddComponent<TextMesh>();
                    plate.transform.SetParent(obj.transform, false);
                    plate.transform.localPosition = new Vector3(0, 0, -.51f);
                    plate.anchor = TextAnchor.MiddleCenter;
                    plate.fontSize = 38;
                    plate.characterSize = .019f;
                    plate.text = "KEVIN";
                }
                body = obj.AddComponent<Rigidbody>();
                body.mass = 1350;
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                employees.Add(car, body);
                obj.AddComponent<TrafficCollisionRelay>().OnContact = other =>
                {
                    if (!other || car.Displaced) return;
                    car.Displaced = true;
                    body.isKinematic = false;
                    body.centerOfMass = new Vector3(0, -.12f, 0);
                    body.linearDamping = .47f;
                    body.angularDamping = 1.8f;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                    DisplacedParking.Add(body);
                };
            }
        }
    }
}
