using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using N2 = System.Numerics.Vector2;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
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
                    var plate = new GameObject("KEVIN plate").AddComponent<TextMesh>();
                    plate.transform.SetParent(obj.transform, false);
                    plate.transform.localPosition = new Vector3(0, 0, -.51f);
                    plate.anchor = TextAnchor.MiddleCenter;
                    plate.fontSize = 38;
                    plate.characterSize = .005f;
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
