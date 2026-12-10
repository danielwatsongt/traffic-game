using System;
using System.Numerics;
using System.Linq;

namespace Commute.Simulation
{
    public sealed partial class City
    {
        public const int DefaultWorldSeed = 197;
        private const float Mph = .44704f;

        public enum District { Residential, Commercial, Downtown, Industrial, Rural, Recreation }

        public static readonly (string Name, float X, float Z, float Radius)[] ReservedSites =
        {
            ("Warehouse retail", -1080, 1190, 105), ("Mall", 395, -130, 112),
            ("Grocery", -535, 295, 48), ("Airport", 1030, -1530, 155),
            ("Offices", 1440, 120, 62), ("Homes", -1280, -885, 65)
        };

        public static District DistrictAt(float x, float z)
        {
            if (z > 1260) return District.Industrial;
            if (x > 850 && z > -680) return District.Downtown;
            if (MathF.Abs(x) < 560 && z > -950 && z < 920) return District.Commercial;
            return District.Residential;
        }

        public static City BuildingTheCity(int seed = DefaultWorldSeed, int blocks = 13, float neighborhoodDensity = 1)
        {
            if (blocks < 10 || blocks > 15)
                throw new ArgumentOutOfRangeException(nameof(blocks));

            var city = new City { WorldSeed = seed, FrontageDensity = Math.Clamp(neighborhoodDensity, .25f, 1.5f) };
            var random = new Random(seed);
            var nodes = new int[blocks + 1, blocks + 1];
            int commuteRow = (blocks * 3 + 2) / 4;
            float spacing = 3500f / blocks;
            const float anchorZ = 450;
            const float corridorZ = 710;
            float Row(int z) => z <= commuteRow - 1
                ? -1750 + (anchorZ + 1750) * z / (commuteRow - 1)
                : z == commuteRow ? corridorZ
                : corridorZ + (1750 - corridorZ) * (z - commuteRow) / (blocks - commuteRow);
            for (int z = 0; z <= blocks; z++)
            for (int x = 0; x <= blocks; x++)
            {
                bool arterialX = x % 5 == 0 || x == blocks;
                bool arterialZ = z == commuteRow || z == 3;
                float jitterX = arterialX ? 0 : random.Next(-26, 27);
                float jitterZ = arterialZ || z == commuteRow - 1 ? 0 : random.Next(-22, 23);
                var control = (arterialX && arterialZ) ? Control.Signal
                    : !arterialX && !arterialZ && (x + 2 * z) % 7 == 0 ? Control.Stop
                    : arterialX || arterialZ || z % 3 == 1 ? Control.Priority : Control.Yield;
                nodes[x, z] = city.Junction(-1750 + x * spacing + jitterX,
                    Row(z) + jitterZ, control);
            }

            for (int z = 0; z <= blocks; z++)
            for (int x = 0; x <= blocks; x++)
            {
                if (x < blocks)
                {
                    var roadClass = z == commuteRow || z == 3 ? RoadClass.Arterial
                        : z % 3 == 1 ? RoadClass.Collector : RoadClass.Local;
                    if (roadClass != RoadClass.Local || x % 5 != 2 || z % 4 != 2)
                        AddSurface(nodes[x, z], nodes[x + 1, z], roadClass);
                }
                if (z < blocks)
                {
                    var roadClass = x % 5 == 0 || x == blocks ? RoadClass.Collector : RoadClass.Local;
                    if (roadClass != RoadClass.Local || x % 4 != 1 || z % 5 != 1)
                        AddSurface(nodes[x, z], nodes[x, z + 1], roadClass);
                }
            }

            for (int x = 2; x < blocks - 1; x += 3)
            {
                int baseNode = nodes[x, 0];
                Vector3 origin = city.Nodes[baseNode];
                int court = city.Junction(origin.X + random.Next(-15, 16), origin.Z - 135, Control.Yield);
                AddSurface(baseNode, court, RoadClass.Local);
            }

            foreach (int column in new[] { 5, 10 })
            {
                if (column >= blocks) continue;
                int signal = nodes[column, commuteRow];
                AddTurnPocket(nodes[column - 1, commuteRow], signal);
                AddTurnPocket(nodes[column + 1, commuteRow], signal);
            }

            AddRoundabout(nodes[blocks / 2, commuteRow + 1]);
            AddRoundabout(nodes[blocks / 3, 5]);

            const float commuteZ = corridorZ;
            int west = city.Junction(-1910, commuteZ + 135, Control.Merge, 11);
            int northwest = city.Junction(-1450, 1580, Control.Merge, 15);
            int north = city.Junction(0, 1840, Control.Merge, 17);
            int northeast = city.Junction(1450, 1580, Control.Merge, 15);
            int east = city.Junction(1910, commuteZ + 135, Control.Merge, 11);
            int westTaper = FreewayTaper(west, northwest, .23f);
            int eastTaper = FreewayTaper(northeast, east, .77f);
            int[] mainline = { west, westTaper, northwest, north, northeast, eastTaper, east };
            float[] curvature = { -9, -64, -25, -25, -64, -9 };
            for (int i = 1; i < mainline.Length; i++)
            {
                bool auxiliary = i == 1 || i == mainline.Length - 1;
                city.Road(mainline[i - 1], mainline[i], 65 * Mph, auxiliary ? 3 : 2,
                    bend: curvature[i - 1], freeway: true, roadClass: RoadClass.Freeway, name: "I-5");
            }

            // Put the terminal ramps on opposite sides of each mainline approach.
            // Both exit ramps continue toward the southern surface connections.
            int westSlip = AddSlipJunction(nodes[0, commuteRow - 1], nodes[0, commuteRow]);
            int eastSlip = AddSlipJunction(nodes[blocks, commuteRow - 1], nodes[blocks, commuteRow]);
            city.Road(nodes[0, commuteRow], west, 35 * Mph, bend: -55,
                oneWay: true, roadClass: RoadClass.Ramp, name: "I-5 west entrance");
            city.Road(west, westSlip, 35 * Mph, bend: 55,
                oneWay: true, roadClass: RoadClass.Ramp, name: "I-5 west exit");
            city.Road(nodes[blocks, commuteRow - 1], east, 35 * Mph, bend: 55,
                oneWay: true, roadClass: RoadClass.Ramp, name: "I-5 east entrance");
            city.Road(east, eastSlip, 35 * Mph, bend: -15,
                oneWay: true, roadClass: RoadClass.Ramp, name: "I-5 east exit");

            city.Home = nodes[0, commuteRow - 1];
            city.Work = nodes[blocks, commuteRow - 1];
            return city;

            int FreewayTaper(int from, int to, float fraction)
            {
                var a = city.Nodes[from];
                var b = city.Nodes[to];
                var along = b - a;
                var lateral = Vector3.Normalize(new Vector3(along.Z, 0, -along.X));
                var point = Vector3.Lerp(a, b, fraction) - lateral * (110 * MathF.Sin(MathF.PI * fraction));
                float start = a.Y - Ground(a.X, a.Z);
                float end = b.Y - Ground(b.X, b.Z);
                return city.Junction(point.X, point.Z, Control.Merge, start + (end - start) * fraction);
            }

            int AddSlipJunction(int from, int to)
            {
                var road = city.Streets.First(street => street.From == from && street.To == to);
                Vector3 point = Vector3.Lerp(city.Nodes[from], city.Nodes[to], .55f);
                int slip = city.Junction(point.X, point.Z, Control.Priority);
                road.To = slip;
                city.Road(slip, to, road.Speed, roadClass: road.Class);
                return slip;
            }

            void AddTurnPocket(int block, int signal)
            {
                var road = city.Streets.First(street => street.From == block && street.To == signal ||
                    street.From == signal && street.To == block);
                Vector3 stop = city.Nodes[signal];
                Vector3 start = city.Nodes[block];
                var taper = stop + Vector3.Normalize(start - stop) * 88;
                int transition = city.Junction(taper.X, taper.Z, Control.Yield);
                if (road.From == signal) road.From = transition;
                else road.To = transition;
                city.Road(transition, signal, road.Speed, 3, roadClass: RoadClass.Arterial);
                city.Streets[city.Streets.Count - 1].PocketAt = signal;
            }

            void AddRoundabout(int intersection)
            {
                var approaches = city.Streets.Where(road =>
                    road.From == intersection || road.To == intersection).ToArray();
                if (approaches.Length != 4 || approaches.Any(road => road.Lanes != 1)) return;
                Vector3 center = city.Nodes[intersection];
                var ports = approaches.Select(road =>
                {
                    int neighbor = road.From == intersection ? road.To : road.From;
                    var delta = city.Nodes[neighbor] - center;
                    return (road, angle: MathF.Atan2(delta.Z, delta.X));
                }).OrderBy(item => item.angle).ToArray();
                var ring = new int[ports.Length];
                for (int i = 0; i < ports.Length; i++)
                {
                    float bearing = ports[i].angle;
                    float x = center.X + 52 * MathF.Cos(bearing);
                    float z = center.Z + 52 * MathF.Sin(bearing);
                    if (i == 0)
                    {
                        ring[i] = intersection;
                        city.Nodes[intersection] = new Vector3(x, Ground(x, z), z);
                        city.Controls[intersection] = Control.Roundabout;
                    }
                    else ring[i] = city.Junction(x, z, Control.Roundabout);
                    var road = ports[i].road;
                    if (road.From == intersection) road.From = ring[i];
                    else road.To = ring[i];
                }
                for (int i = 0; i < ring.Length; i++)
                    city.Road(ring[i], ring[(i + 1) % ring.Length], 17 * Mph,
                        bend: 12, oneWay: true, roadClass: RoadClass.Circulating);
            }

            void AddSurface(int from, int to, RoadClass roadClass)
            {
                float speed = roadClass == RoadClass.Arterial ? 45
                    : roadClass == RoadClass.Collector ? 35 : 25;
                int lanes = roadClass == RoadClass.Arterial ? 2 : 1;
                float bend = roadClass == RoadClass.Local && random.Next(5) == 0
                    ? random.Next(-24, 25) : 0;
                city.Road(from, to, speed * Mph, lanes, bend, roadClass: roadClass);
            }
        }
    }
}
