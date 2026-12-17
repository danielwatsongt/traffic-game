using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed class Workplace
    {
        public readonly Lane Approach;
        public readonly float Along;
        public readonly Vector3 Origin, Forward, Into;
        public const float Width = 4.2f, Depth = 7, Row = 35, Aisle = 26;
        public readonly int Capacity;
        public float BayX(int index) => 12 + Width * index;
        public Vector2 Bay(int index) => new(BayX(index), Row);

        public Workplace(Lane approach, int capacity = 10)
        {
            Approach = approach;
            Capacity = Math.Clamp(capacity, 5, 12);
            Along = approach.Length * .32f;
            Origin = approach.At(Along, out var heading);
            Forward = Vector3.Normalize(new Vector3(heading.X, 0, heading.Z));
            Into = Vector3.Cross(Vector3.UnitY, Forward);
        }

        public static Workplace Find(City city, RoadNetwork graph, int capacity = 10)
        {
            if (city.IsBreakwater)
            {
                var lane = graph.Outgoing[graph.Work].Select(id => graph.Lanes[id]).Single(l => l.Name == "Finch" && l.Side == 0);
                return new Workplace(lane, capacity);
            }
            if (city.StreetWorks == null) return null;
            foreach (int id in graph.Outgoing[graph.Work])
            {
                var lane = graph.Lanes[id];
                if (lane.Class == RoadClass.Collector && lane.Length > 110 &&
                    city.StreetWorks[city.Streets[lane.Road]] == StreetTreatment.Downtown)
                    return new Workplace(lane, capacity);
            }
            return null;
        }

        public Vector2 Local(Vector3 p) => new(Vector3.Dot(p - Origin, Forward), Vector3.Dot(p - Origin, Into));
        public Vector3 World(float x, float y) => Origin + Forward * x + Into * y +
            Vector3.UnitY * (City.RoadHeight + Math.Clamp((y - 4.6f) / 13, 0, 1) * .75f);
        public Vector3 World(Vector2 p) => World(p.X, p.Y);
        public Vector2 Heading(Vector3 h) => new(Vector3.Dot(h, Forward), Vector3.Dot(h, Into));
        public bool Inside(Vector2 p) => p.X > -18 && p.X < 80 && p.Y > 5 && p.Y < 43;
        public bool Reserved(Vector3 point, float radius)
        {
            var p = Local(point);
            return p.X > -23 - radius && p.X < 80 + radius && p.Y > 4 - radius && p.Y < 61 + radius;
        }
    }

    public sealed class ParkingCar
    {
        public Vector2 Position, Heading = Vector2.UnitY;
        public bool Displaced, Kevin;
        public int Bay = -1;
        public int Id;
        public bool Intersects(Vector2 p, Vector2 axis, float width = 1.92f, float length = 4.6f)
        {
            var delta = Position - p;
            if (delta.LengthSquared() > 70) return false;
            var right = new Vector2(axis.Y, -axis.X);
            var across = new Vector2(Heading.Y, -Heading.X);
            bool Apart(Vector2 normal) => Math.Abs(Vector2.Dot(delta, normal)) >
                .5f * (length * Math.Abs(Vector2.Dot(axis, normal)) + width * Math.Abs(Vector2.Dot(right, normal)) +
                4.4f * Math.Abs(Vector2.Dot(Heading, normal)) + 1.8f * Math.Abs(Vector2.Dot(across, normal)));
            return !Apart(axis) && !Apart(right) && !Apart(Heading) && !Apart(across);
        }
    }

    public enum ParkingMode { Automatic, OneFree, Full, Race, Slow, Reverse }
    public enum LotPhase { Rest, Searching, Parking, Reversing, Leaving, Circling, Retreating }

    public sealed class ParkingLot
    {
        public readonly Workplace Site;
        public readonly List<ParkingCar> Cars = new();
        public float MaxSpeed = .65f, Angle = 16, Dwell = 1.2f, Lateral = 1.05f, Longitudinal = 1.15f;
        public float Held { get; private set; }
        public int PlayerBay { get; private set; } = -1;
        public bool Parked => Held >= Dwell;
        public int Available { get; private set; }
        public int Reservation { get; private set; } = -1;
        public int EntryTick { get; private set; } = -1;
        public readonly int[] Occupants;
        public int Tick { get; private set; }
        public Vector2 Player, Heading;
        public ParkingMode Mode, Active;
        public ParkingCar Moving { get; private set; }
        public ParkingCar Waiting { get; private set; }
        public int WaitingFor { get; private set; } = -1;
        private bool sendRival;
        public LotPhase Phase { get; private set; }
        public bool Near => Player.LengthSquared() < 280 * 280;
        public bool Exposed => Site.Inside(Player);
        public int Starts, Departures, Arrivals;
        private readonly Random random;
        private int next, serial, forcedUntil, lastFree, failed, rounds, fullSince = -1;
        private bool slow;
        private LotPhase retreatFrom;
        private readonly ParkingCar trial = new();
        public int WaitTicks => failed;
        private readonly List<(Vector2 p, Vector2 h)> path = new();
        private int cursor;
        private float distance;

        public ParkingLot(Workplace site, int seed, int occupied = -1, bool straddle = false, bool kevin = false)
        {
            Site = site;
            Occupants = new int[site.Capacity];
            random = new Random(seed ^ 0x418d);
            if (occupied < 0) occupied = site.Capacity - random.Next(1, 3);
            occupied = Math.Clamp(occupied, 0, site.Capacity);
            int start = random.Next(site.Capacity);
            for (int i = 0; i < occupied; i++)
            {
                int bay = (i + start) % site.Capacity;
                bool doublePark = straddle && bay < site.Capacity - 1 && i + 1 < occupied;
                Cars.Add(new ParkingCar { Position = Site.Bay(bay) + (doublePark ? Vector2.UnitX * Workplace.Width * .5f : default),
                    Bay = bay, Id = ++serial, Kevin = kevin && doublePark });
                if (doublePark) { straddle = false; i++; }
            }
            Measure();
            next = random.Next(300, 750);
            Player = new Vector2(-1000, 0);
        }

        public void Measure()
        {
            Available = 0;
            for (int i = 0; i < Occupants.Length; i++)
            {
                Occupants[i] = 0;
                foreach (var car in Cars)
                    if (car.Intersects(Site.Bay(i), Vector2.UnitY, Workplace.Width, Workplace.Depth))
                    {
                        Occupants[i] = car.Id;
                        break;
                    }
                if (Occupants[i] == 0) Available++;
            }
        }

        public int FreeBay(int start = 0)
        {
            for (int i = 0; i < Site.Capacity; i++)
            {
                int b = (i + start) % Site.Capacity;
                if (Occupants[b] == 0) return b;
            }
            return -1;
        }

        private int Qualify(Vector2 p, Vector2 h, float speed, bool upright)
        {
            if (!upright || speed > MaxSpeed || Math.Abs(h.Y) < MathF.Cos(Angle * MathF.PI / 180)) return -1;
            for (int i = 0; i < Occupants.Length; i++)
            {
                var d = Vector2.Abs(p - Site.Bay(i));
                if (Occupants[i] == 0 && d.X <= Lateral && d.Y <= Longitudinal &&
                    d.X + .94f * Math.Abs(h.Y) + 2.22f * Math.Abs(h.X) <= Workplace.Width * .5f &&
                    d.Y + .94f * Math.Abs(h.X) + 2.22f * Math.Abs(h.Y) <= Workplace.Depth * .5f) return i;
            }
            return -1;
        }

        public void Step(Vector2 player, Vector2 heading, float speed, bool upright = true)
        {
            Tick++;
            Player = player; Heading = heading;
            if (Exposed && EntryTick < 0) EntryTick = Tick;
            if (Tick >= forcedUntil && Active != ParkingMode.Automatic) Release();
            if (Moving != null) Drive();
            QueueArrival();
            Measure();
            int bay = Qualify(player, heading, speed, upright);
            Held = bay < 0 ? 0 : (bay == PlayerBay ? Held : 0) + Traffic.Dt;
            PlayerBay = bay;
            if (Available == 0 && fullSince < 0) fullSince = Tick;
            else if (Available > 0) fullSince = -1;
            if (Moving != null || Parked) return;
            bool full = fullSince >= 0 && Tick - fullSince >= 240;
            if (!full && Tick < next) return;
            bool release = full || Active == ParkingMode.Reverse || Available == 0 ||
                Active == ParkingMode.Automatic && (Available == 1 || Available == 2 && random.Next(4) == 0);
            if (release && (Waiting == null || Available == 0) && Depart()) return;
            if (Waiting != null)
            {
                // A real opening stays uncontested by the second arrival for
                // twelve seconds after a departure. No bay is held for an NPC.
                if (Available == 0 || Tick - lastFree < 240) { next = Tick + 20; return; }
                Moving = Waiting;
                Waiting = null;
                WaitingFor = -1;
                Begin(LotPhase.Searching);
                Line(1, Workplace.Aisle);
                return;
            }
            if (Available > 0 && (Available > 1 || Active is ParkingMode.Full or ParkingMode.Race or ParkingMode.Slow)
                && (lastFree == 0 || Tick - lastFree >= 240))
                Arrive();
            else next = Tick + 80;
        }

        public void Pressure(ParkingMode mode)
        {
            Active = mode;
            sendRival = mode == ParkingMode.Race;
            forcedUntil = Tick + 850;
            next = Tick + 1;
        }

        public void Release()
        {
            Active = ParkingMode.Automatic;
            slow = sendRival = false;
            forcedUntil = Tick;
        }

        private bool Depart()
        {
            int index = random.Next(Cars.Count + 1);
            for (int i = 0; i < Cars.Count; i++)
            {
                var car = Cars[(i + index) % Cars.Count];
                if (car.Displaced || car.Bay < 0 || car.Kevin || Vector2.DistanceSquared(Player, car.Position) < 65) continue;
                if (Player.X > car.Position.X - 10 && Player.X < car.Position.X + 4 &&
                    Player.Y > 21 && Player.Y < 34) continue;
                Moving = car;
                Begin(LotPhase.Reversing);
                float x = car.Position.X;
                Line(x, 32, -1);
                Turn(new Vector2(x - 6, 32), 1, 0, 0, -1, -1);
                return true;
            }
            return false;
        }

        // The garage feeds the aisle in single file. A second driver can
        // see the last free space, but must yield to the car already turning.
        private void QueueArrival()
        {
            if (sendRival && Waiting == null && Phase == LotPhase.Parking && Reservation >= 0 &&
                Moving.Position.X > 0)
            {
                var portal = new Vector2(-18, Workplace.Aisle);
                if (PlayerBlocks(portal, Vector2.UnitX) || Obstructed(portal, Vector2.UnitX)) return;
                Waiting = new ParkingCar { Position = portal, Heading = Vector2.UnitX, Id = ++serial };
                Cars.Add(Waiting);
                WaitingFor = Reservation;
                sendRival = false;
            }
            if (Waiting == null) return;
            if (Waiting.Displaced)
            {
                Waiting = null;
                WaitingFor = -1;
                return;
            }
            if (Waiting.Position.X >= -5) return;
            var candidate = Waiting.Position + Vector2.UnitX * (Traffic.Dt * 3.1f);
            if (PlayerBlocks(candidate, Vector2.UnitX)) return;
            foreach (var car in Cars)
                if (car != Waiting && car.Intersects(candidate, Vector2.UnitX, 2.2f, 5.4f)) return;
            Waiting.Position = candidate;
        }

        private void Arrive()
        {
            var portal = new Vector2(-18, Workplace.Aisle);
            if (PlayerBlocks(portal, Vector2.UnitX) || Obstructed(portal, Vector2.UnitX))
            {
                next = Tick + 20;
                return;
            }
            Moving = new ParkingCar { Position = portal, Heading = Vector2.UnitX, Id = ++serial };
            Cars.Add(Moving);
            Begin(LotPhase.Searching);
            Line(1, Workplace.Aisle);
        }

        private void Begin(LotPhase phase)
        {
            Phase = phase;
            path.Clear(); cursor = 0; distance = 0; failed = 0;
            path.Add((Moving.Position, Moving.Heading));
            if (phase is LotPhase.Reversing or LotPhase.Searching)
            {
                Starts++; rounds = 0;
                slow = Active is ParkingMode.Slow or ParkingMode.Reverse;
            }
        }

        private void Line(float x, float y, int gear = 1)
        {
            var p = new Vector2(x, y);
            var delta = p - path[^1].p;
            if (delta.LengthSquared() > .001f) path.Add((p, Vector2.Normalize(delta) * gear));
        }

        private void Turn(Vector2 center, int x, int y, int endX, int endY, int gear = 1)
        {
            var a = new Vector2(x, y);
            var b = new Vector2(endX, endY);
            for (int i = 1; i <= 16; i++)
            {
                float t = (MathF.PI * .5f) * i / 16;
                path.Add((center + 6 * (a * MathF.Cos(t) + b * MathF.Sin(t)),
                    gear * (b * MathF.Cos(t) - a * MathF.Sin(t))));
            }
        }

        private void Exit()
        {
            Begin(LotPhase.Leaving);
            Line(76, Workplace.Aisle);
        }

        private void Search()
        {
            Reservation = FreeBay(random.Next(Site.Capacity));
            if (Reservation < 0)
            {
                if (++rounds > 1) { Exit(); return; }
                Begin(LotPhase.Circling);
                Line(62, 26);
                Turn(new Vector2(62, 20), 0, 1, 1, 0);
                Turn(new Vector2(62, 20), 1, 0, 0, -1);
                Line(6, 14);
                Turn(new Vector2(6, 20), 0, -1, -1, 0);
                Turn(new Vector2(6, 20), -1, 0, 0, 1);
                return;
            }
            Begin(LotPhase.Parking);
            float x = Site.BayX(Reservation);
            Line(x - 6, 26);
            Turn(new Vector2(x - 6, 32), 0, -1, 1, 0);
            Line(x, Workplace.Row);
        }

        private void Drive()
        {
            if (Moving.Displaced) { Finish(); return; }
            float budget = Traffic.Dt * (slow ? 1.55f : Phase is LotPhase.Searching or LotPhase.Leaving or LotPhase.Circling ? 4.5f : 3.25f);
            while (cursor < path.Count - 1 && budget > 0)
            {
                var a = path[cursor]; var b = path[cursor + 1];
                float length = Vector2.Distance(a.p, b.p);
                float step = Math.Min(budget, length - distance);
                float u = (distance + step) / length;
                var p = Vector2.Lerp(a.p, b.p, u);
                var h = Vector2.Normalize(Vector2.Lerp(a.h, b.h, u));
                if (PlayerBlocks(p, h) || Obstructed(p, h))
                {
                    failed++;
                    // Withdraw the same way we came if a bay is taken or
                    // someone blocks a reversing car. Keep yielding in retreat.
                    if (failed > 36 && Phase is LotPhase.Parking or LotPhase.Reversing)
                    {
                        Reservation = -1;
                        retreatFrom = Phase;
                        path.RemoveRange(cursor + 1, path.Count - cursor - 1);
                        path.Reverse();
                        if (Vector2.DistanceSquared(path[0].p, Moving.Position) > .000001f)
                            path.Insert(0, (Moving.Position, Moving.Heading));
                        cursor = failed = 0;
                        distance = 0;
                        Phase = LotPhase.Retreating;
                    }
                    return;
                }
                failed = 0;
                Moving.Position = p; Moving.Heading = h;
                distance += step; budget -= step;
                if (distance + .0001f >= length) { cursor++; distance = 0; }
            }
            if (cursor != path.Count - 1) return;
            switch (Phase)
            {
                case LotPhase.Retreating:
                    if (retreatFrom == LotPhase.Parking) Exit();
                    else Finish();
                    break;
                case LotPhase.Searching:
                case LotPhase.Circling: Search(); break;
                case LotPhase.Reversing:
                    Moving.Bay = -1;
                    Departures++;
                    lastFree = Tick;
                    Exit();
                    break;
                case LotPhase.Parking:
                    Moving.Bay = Reservation;
                    Arrivals++;
                    Finish();
                    break;
                case LotPhase.Leaving:
                    Cars.Remove(Moving);
                    Finish();
                    break;
            }
        }

        private bool PlayerBlocks(Vector2 p, Vector2 h)
        {
            if (Vector2.DistanceSquared(p, Player) > 64) return false;
            trial.Position = p; trial.Heading = h;
            return trial.Intersects(Player, Heading, 2.25f, 5.2f);
        }

        private bool Obstructed(Vector2 p, Vector2 h)
        {
            foreach (var car in Cars)
                if (car != Moving && car.Intersects(p, h, 2, 4.55f)) return true;
            return false;
        }

        private void Finish()
        {
            Phase = LotPhase.Rest;
            Moving = null; Reservation = -1;
            next = Tick + (Active == ParkingMode.Automatic ? random.Next(350, 890) : 30);
        }
    }
}
