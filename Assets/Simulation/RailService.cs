using System;

namespace Commute.Simulation
{
    // Service policy uses metres and simulated seconds. Changes take effect when a
    // consist is dispatched or a station stop begins, never mid-consist.
    [Serializable]
    public sealed class RailSettings
    {
        public float FreightMinLength = 320, FreightMaxLength = 600;
        public float FreightHeadway = 420, LightHeadway = 340, LightDwell = 12;
    }

    public enum RailGatePhase { Open, Warning, Lowering, Protected, Raising }

    public sealed class RailTrain
    {
        public readonly int Id;
        public readonly bool Light;
        public int Line { get; internal set; }
        public bool Active { get; internal set; }
        public int Direction { get; internal set; }
        public float Center { get; internal set; }
        public float Speed { get; internal set; }
        public float Length { get; internal set; }
        public int Station { get; internal set; } = -1;
        public int Block { get; internal set; } = -1;
        public int ReadyTick { get; internal set; }
        public float Nose => Center + Direction * Length * .5f;
        public float Tail => Center - Direction * Length * .5f;
        internal int Destination;
        internal float Cruise;
        internal double Position;

        internal RailTrain(int id, bool light)
        {
            Id = id;
            Light = light;
        }
    }

    public sealed class RailGate
    {
        public RailGatePhase Phase { get; internal set; }
        public bool Closed => Phase != RailGatePhase.Open;
        public bool Protected => Phase == RailGatePhase.Protected;
        public bool Occupied { get; internal set; }
        public int TrainId { get; internal set; } = -1;
        public int Claims { get; internal set; }
        public bool Protects(int id) => (Claims & (1 << id)) != 0;
        public float Arm { get; internal set; }
        public float RemainingSeconds { get; internal set; }
        public float SecondsToClose { get; internal set; } = float.PositiveInfinity;
        public float OpenForecastSeconds { get; internal set; }
        public int WarningTick { get; internal set; }
        public bool WaitingForRoad { get; internal set; }
        internal int ClearTick;
    }

    // Traffic owns the clock. Timetable, F10 and Director requests use the
    // same service origins and block interlocks.
    public sealed partial class RailService
    {
        private const int PassingStation = 1, NorthEnd = 3;
        private const float OffMap = 1800, LightLength = 32, FollowingGap = 700;
        private const float Dt = Traffic.Dt, LightBrake = 1.45f, FreightBrake = 1.05f;
        private const float Warning = 5, Lower = 3, Raise = 2, TailBuffer = 1;
        private readonly RailLayout layout;
        private readonly Random random;
        private int freightDue, northDue, southDue;
        private int manualFreight;
        private int lastFreightDirection, consecutiveFreights;
        public RailLayout Layout => layout;
        public RailSettings Settings { get; }
        public RailTrain[] Trains { get; }
        public RailGate[] Gates { get; }
        public int Tick { get; private set; }
        public int SouthBlock { get; private set; } = 0;
        public int NorthBlock { get; private set; } = 1;
        public float NorthDueSeconds => Seconds(northDue);
        public float SouthDueSeconds => Seconds(southDue);
        public float FreightDueSeconds => Seconds(freightDue);
        public int PendingFreightDirection => manualFreight;
        private float Seconds(int due) => Math.Max(0, due - Tick) * Dt;
        private static int Ticks(float seconds) => (int)MathF.Ceiling(seconds / Dt);

        private float[] Stops(RailTrain t) => layout.Breakwater ? layout.LineStations(t.Line) : layout.Stations;
        private int Terminal(RailTrain t) => layout.Breakwater ? Stops(t).Length - 1 : NorthEnd;
        private bool Serves(RailTrain t, RailCrossing x) => t.Light == x.Light &&
            (!layout.Breakwater || t.Line == x.Line || x.Id == "L1" && t.Light);

        public RailService(RailLayout layout, int seed, RailSettings settings = null)
        {
            this.layout = layout ?? throw new ArgumentNullException(nameof(layout));
            Settings = settings ?? new RailSettings();
            random = new Random(seed ^ 0x4C5254);
            Trains = new[] { new RailTrain(0, true), new RailTrain(1, true),
                new RailTrain(2, false), new RailTrain(3, false) };
            Gates = new RailGate[layout.Crossings.Length];
            for (int i = 0; i < Gates.Length; i++) Gates[i] = new RailGate();

            for (int i = 0; i <= 1; i++)
            {
                var t = Trains[i];
                t.Line = layout.Breakwater ? i + 1 : 1;
                t.Active = true;
                t.Direction = i == 0 ? 1 : -1;
                t.Block = i;
                t.Station = i == 0 ? 0 : Terminal(t);
                t.Length = LightLength;
                t.Position = t.Center = Stops(t)[t.Station];
                t.Cruise = 18;
            }

            // Stagger departures because the loop is closer to South Gardens.
            southDue = Ticks(8 + random.Next(12));
            northDue = Ticks(52 + random.Next(28));
            Dispatch(Trains[2], 1, true);
        }

        // Debug controls request the next safe route. A single freight queue
        // prevents repeats of a held key from starving the natural timetable.
        public bool Request(bool light, int direction)
        {
            if (direction != -1 && direction != 1) return false;
            if (light)
            {
                if (direction > 0) northDue = Tick;
                else southDue = Tick;
                return true;
            }
            if (manualFreight != 0) return false;
            manualFreight = direction;
            return true;
        }

        public void Step(int tick, bool[] occupied = null)
        {
            Tick = tick;
            UpdateOrders();
            if (manualFreight != 0 || tick >= freightDue) TryDispatch();
            for (int i = 0; i < 2; i++) TryDepart(Trains[i]);
            for (int i = 0; i < Gates.Length; i++)
                UpdateGate(i, occupied != null && occupied[i]);
            foreach (var train in Trains)
                if (train.Active && train.Station < 0) Move(train);
            // Publish overlap at the same tick as the new poses. Warning and
            // release already cover the swept distance of the entire step.
            for (int i = 0; i < Gates.Length; i++)
            {
                var crossing = layout.Crossings[i];
                bool overlaps = false;
                foreach (var t in Trains)
                    if (t.Active && Serves(t, crossing) &&
                        Math.Abs(t.Center - crossing.Along) <= t.Length * .5f + crossing.HalfWidth)
                        overlaps = true;
                Gates[i].Occupied = overlaps;
            }
        }

        private void TryDispatch()
        {
            int direction = manualFreight != 0 ? manualFreight : -lastFreightDirection;
            // At short requested headways, route two trains through in the
            // same direction before reversing the line. Leave enough time for
            // queues to discharge between trains even at maximum line speed.
            if (manualFreight == 0 && Settings.FreightHeadway < 300 && consecutiveFreights == 1)
                direction = lastFreightDirection;
            var free = FreightSlot(direction);
            if (free == null) return;
            Dispatch(free, direction, false);
            manualFreight = 0;
        }

        private RailTrain FreightSlot(int direction)
        {
            RailTrain free = null;
            for (int i = 2; i < Trains.Length; i++)
            {
                var t = Trains[i];
                if (!t.Active) free = t;
                else
                {
                    // Opposing authority is not transferable until the tail has
                    // left the far portal. Followers reserve a moving block.
                    if (t.Direction != direction)
                    {
                        if (layout.Breakwater) continue;
                        return null;
                    }
                    float travel = direction > 0 ? t.Tail : layout.FreightLength - t.Tail;
                    if (travel < -OffMap + FollowingGap + 500) return null;
                }
            }
            return free;
        }

        private void Dispatch(RailTrain t, int direction, bool initial, float length = 0)
        {
            float min = Math.Clamp(Settings.FreightMinLength, 100, 900);
            float max = Math.Clamp(Settings.FreightMaxLength, min, 900);
            t.Length = min + (float)random.NextDouble() * (max - min);
            t.Cruise = 16 + 5 * (float)random.NextDouble();
            if (length > 0)
            {
                t.Length = length;
                t.Cruise = DispatchSpeed;
            }
            t.Speed = initial ? t.Cruise : 30;
            consecutiveFreights = lastFreightDirection == direction ? consecutiveFreights + 1 : 1;
            t.Direction = lastFreightDirection = direction;
            t.Block = 2;
            t.Active = true;
            float margin = initial ? random.Next(100, 500) : OffMap;
            t.Position = t.Center = (direction > 0 ? 0 : layout.FreightLength)
                - direction * (margin + t.Length * .5f);
            float interval = Math.Clamp(Settings.FreightHeadway, 60, 900);
            freightDue = Tick + Ticks(interval * (.9f + .2f * (float)random.NextDouble()));
        }

        private void TryDepart(RailTrain t, bool priority = false)
        {
            if (t.Station < 0 || Tick < t.ReadyTick) return;
            if (OrderFor(t) is { } order && Tick < order.Resume) return;
            if (layout.Breakwater && t.Direction < 0 && t.Station > 0)
            {
                // Do not enter the shared trunk behind an opposing branch movement
                // until the next station block (including terminal crossover) clears.
                var peer = Trains[1 - t.Id];
                if (t.Station == 4 && peer.Direction < 0 && peer.Center > Stops(t)[2] &&
                    peer.Center < Stops(t)[3] + 150) return;
                if (t.Station == 1 && peer.Center < Stops(t)[0] + 170) return;
            }
            if (t.Station == 0 || t.Station == Terminal(t))
            {
                bool north = t.Station == 0;
                if (!priority && Tick < (north ? northDue : southDue)) return;
                t.Direction = north ? 1 : -1;
                int next = Tick + Ticks(Math.Clamp(Settings.LightHeadway, 90, 600));
                if (north) northDue = next;
                else southDue = next;
            }
            else if (!layout.Breakwater && t.Station == PassingStation)
            {
                // Each direction has its own berth. Arrival has already
                // released the inbound block, so neither train can hold a
                // resource required by its peer while waiting at the loop.
                if (t.Direction > 0)
                {
                    if (NorthBlock != -1) return;
                    NorthBlock = t.Id;
                    t.Block = 1;
                }
                else
                {
                    if (SouthBlock != -1) return;
                    SouthBlock = t.Id;
                    t.Block = 0;
                }
            }
            t.Destination = t.Station + t.Direction;
            t.Station = -1;
        }

        private void Arrive(RailTrain t)
        {
            t.Position = t.Center = Stops(t)[t.Destination];
            t.Speed = 0;
            t.Station = t.Destination;
            t.ReadyTick = Tick + Ticks(Math.Clamp(Settings.LightDwell, 4, 45));
            if (layout.Breakwater || t.Station != PassingStation) return;
            // The entire consist fits on the parallel portion before the
            // interlocking transfers the token for either single-track block.
            if (t.Block == 0) SouthBlock = -1;
            else NorthBlock = -1;
            t.Block = -1;
        }

        private static float Acceleration(RailTrain t) => t.Light ? 1.35f : .65f;

        private float ArrivalTime(RailTrain t, float distance)
        {
            if (distance <= 0) return 0;
            var order = OrderFor(t);
            if (order != null && order.Kind == RailAction.Stall)
                return ViaStop(t, distance, order);
            if (order == null && t.Speed > t.Cruise) return distance / t.Cruise;
            return RunningTime(t, distance, t.Speed, order?.Limit ?? t.Cruise);
        }

        private void UpdateGate(int index, bool roadOccupied)
        {
            var gate = Gates[index];
            var x = layout.Crossings[index];
            float warning = x.Light ? 10 : 14;
            float due = float.PositiveInfinity;
            gate.OpenForecastSeconds = 0;
            float tailTime = 0;
            int train = -1, claims = 0;
            foreach (var t in Trains)
            {
                if (!t.Active || !Serves(t, x) || t.Station >= 0) continue;
                // A dwelling train never reserves a gate beyond the station.
                if (t.Light && (Stops(t)[t.Destination] - x.Along) * t.Direction < 0) continue;
                float clear = (x.Along - t.Tail) * t.Direction + x.HalfWidth;
                if (clear < 0) continue;
                float enter = (x.Along - t.Nose) * t.Direction - x.HalfWidth;
                float eta = ArrivalTime(t, enter);
                if (eta - warning < due)
                {
                    due = eta - warning;
                    // Price only an approaching service within a short horizon.
                    // Longer forecasts depend on intervening crossing holds.
                    if (due <= 60)
                        gate.OpenForecastSeconds = ArrivalTime(t, clear) + TailBuffer + Raise;
                }
                if (eta > warning && gate.TrainId != t.Id && !(layout.Breakwater &&
                    (gate.Protects(t.Id) || gate.Closed && eta <= warning + TailBuffer + Raise))) continue;
                claims |= 1 << t.Id;
                train = t.Id;
                tailTime = Math.Max(tailTime, ArrivalTime(t, clear));
            }

            gate.Claims = claims;
            if (train >= 0)
            {
                if (gate.Phase == RailGatePhase.Open || gate.Phase == RailGatePhase.Raising)
                {
                    gate.WarningTick = Tick;
                    gate.Phase = RailGatePhase.Warning;
                }
                gate.TrainId = train;
                gate.ClearTick = Tick + Ticks(TailBuffer);
                if (Tick - gate.WarningTick >= Ticks(Warning) && !roadOccupied)
                {
                    gate.Arm = Math.Min(1, gate.Arm + Dt / Lower);
                    gate.Phase = gate.Arm >= 1 ? RailGatePhase.Protected : RailGatePhase.Lowering;
                }
                gate.RemainingSeconds = tailTime + TailBuffer + Raise;
                if (layout.Breakwater) gate.OpenForecastSeconds = gate.RemainingSeconds;
            }
            else if (gate.Closed)
            {
                if (Tick >= gate.ClearTick)
                {
                    gate.Arm = Math.Max(0, gate.Arm - Dt / Raise);
                    gate.Phase = gate.Arm > 0 ? RailGatePhase.Raising : RailGatePhase.Open;
                    if (!gate.Closed) gate.TrainId = -1;
                }
                gate.RemainingSeconds = Seconds(gate.ClearTick) + gate.Arm * Raise;
            }
            gate.WaitingForRoad = gate.Closed && roadOccupied;
            gate.SecondsToClose = gate.Closed ? 0 : due;
        }

        private void Move(RailTrain t)
        {
            float brake = t.Light ? LightBrake : FreightBrake;
            float station = t.Light ? (Stops(t)[t.Destination] - t.Center) * t.Direction : float.PositiveInfinity;
            float stop = station;
            float limit = t.Cruise;
            var order = OrderFor(t);
            if (order != null && order.Kind == RailAction.Stall)
                stop = Math.Min(stop, order.ToStop);
            for (int i = 0; i < Gates.Length; i++)
            {
                var x = layout.Crossings[i];
                if (!Serves(t, x) || Gates[i].Protected) continue;
                float beyond = (x.Along - t.Nose) * t.Direction - x.HalfWidth;
                if (beyond < 0 || beyond > station) continue;
                var g = Gates[i];
                // Once the box is empty, lower during approach if protection
                // will be complete even under full train acceleration.
                float remaining = Seconds(g.WarningTick + Ticks(Warning)) + (1 - g.Arm) * Lower + 2 * Dt;
                if (g.WaitingForRoad || g.Closed && ArrivalTime(t, beyond) < remaining)
                    stop = Math.Min(stop, Math.Max(0, beyond - 4));
            }
            if (!t.Light)
            {
                // Faster running on the approaches. Reach line speed before
                // the boundary and accelerate again only after tail clearance.
                float approach = t.Direction > 0 ? -t.Nose : t.Nose - layout.FreightLength;
                float departed = t.Direction > 0 ? t.Tail - layout.FreightLength : -t.Tail;
                if (approach > 0)
                    limit = Math.Min(30, MathF.Sqrt(t.Cruise * t.Cruise + 1.6f * approach));
                if (departed > 0) limit = 30;
                var other = Trains[t.Id == 2 ? 3 : 2];
                if (other.Active && other.Direction == t.Direction && (other.Center - t.Center) * t.Direction > 0)
                    stop = Math.Min(stop, Math.Max(0, (other.Tail - t.Nose) * t.Direction - FollowingGap));
            }

            if (layout.Breakwater && t.Light)
            {
                var other = Trains[1 - t.Id];
                if (t.Direction == other.Direction && t.Center <= Stops(t)[3]+200 &&
                    other.Center <= Stops(other)[3]+200 && (other.Center-t.Center)*t.Direction > 0)
                    stop = Math.Min(stop, Math.Max(0, (other.Tail-t.Nose)*t.Direction-100));
            }

            // Trapezoidal integration. Solve for the largest next speed that
            // still leaves a full service-braking stop after this tick.
            if (order?.Limit != null) limit = order.Limit.Value;
            // A slower order or release from express never steps the speed.
            limit = Math.Max(limit, t.Speed - brake * Dt);
            float half = .5f * brake * Dt;
            float safe = MathF.Sqrt(Math.Max(0, half * half + 2 * brake * (stop - .5f * t.Speed * Dt))) - half;
            float speed = Math.Max(0, Math.Min(safe, Math.Min(limit, t.Speed + Acceleration(t) * Dt)));
            float travel = Math.Min(stop, (speed + t.Speed) * .5f * Dt);
            t.Speed = speed;
            t.Position += t.Direction * travel;
            t.Center = (float)t.Position;
            if (t.Light)
            {
                if (station <= travel + .001f && speed <= .005f) Arrive(t);
            }
            else if (t.Direction > 0 ? t.Tail > layout.FreightLength + OffMap : t.Tail < -OffMap)
            {
                t.Active = false;
                t.Block = -1;
            }
        }
    }
}
