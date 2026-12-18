using System;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    // The fixed approaches, moving leaves, gates and stop reservations use
    // the same two sampled hinge stations on the baked West alignment.
    public sealed class WestDrawbridge
    {
        public readonly City.Street Street;
        public readonly Vector3 Center, Forward;
        public readonly int South, North;
        public readonly float HalfSpan;
        public float GateDistance => HalfSpan + 8;
        public readonly RailBinding[] Approaches;

        internal static void Grade(City.Street street)
        {
            var path = street.Alignment;
            int center = Array.FindIndex(path, p => p.Z >= BreakwaterLand.RiverZ(p.X));
            float deck = BreakwaterLand.RiverLevel(path[center].X) + 5;
            for (int i = 0; i < path.Length; i++)
            {
                int end = i < center ? 0 : path.Length - 1;
                float run = Math.Max(0, Math.Abs(i - center) - 10);
                float t = run / (Math.Abs(end - center) - 10);
                // Ease both grade changes over the first and last fifth.
                float height = t < .2f ? t*t*2.5f : t > .8f ? .8f - (1-t)*(1-t)*2.5f : t - .1f;
                path[i].Y = deck + (path[end].Y - deck) * height / .8f;
            }
        }

        internal WestDrawbridge(City.Street street, RoadNetwork graph, int road)
        {
            Street = street;
            var points = street.Pavement;
            int mid = Array.FindIndex(points, p => p.Z >= BreakwaterLand.RiverZ(p.X));
            South = mid - 5;
            North = mid + 5;
            Center = (points[South] + points[North]) * .5f;
            Forward = Vector3.Normalize(points[North] - points[South]);
            HalfSpan = Vector3.Distance(points[South], points[North]) * .5f;
            Approaches = graph.Lanes.Where(l => l.Road == road).Select(l =>
            {
                float at = l.Project(Center, out _);
                return new RailBinding(l.Id, at - GateDistance, at + GateDistance,
                    at - GateDistance - Traffic.CarLength * .5f - 3);
            }).ToArray();
        }

        public bool Inside(Vector3 point, float margin)
        {
            var d = point - Center;
            return Math.Abs(Vector3.Dot(d, Forward)) < GateDistance + margin &&
                Math.Abs(d.X * Forward.Z - d.Z * Forward.X) < Street.HalfPavement + margin;
        }
    }

    public sealed partial class RoadNetwork
    {
        public WestDrawbridge Drawbridge { get; internal set; }
    }

    public enum BridgePhase { OpenRoad, Warning, ClosingGates, Locked, Raising, Passage, Lowering, OpeningGates }

    public sealed class FerryService
    {
        public readonly WestDrawbridge Layout;
        public BridgePhase Phase { get; private set; }
        public bool Closed => Phase != BridgePhase.OpenRoad;
        public bool PhysicalOccupancy { get; set; }
        public int Passages { get; private set; }
        public int Direction => Passages % 2 == 0 ? 1 : -1;
        public int Heading => Phase == BridgePhase.OpenRoad && elapsed < SailAway ? -Direction : Direction;
        private int elapsed;
        private const int Warning = 140, Gate = 60, Lock = 30, Lift = 120, Transit = 240;
        private const int Approach = 1500, SailAway = 1500, Dock = 1050;
        private const float Landing = 520, Waiting = 38;

        public FerryService(WestDrawbridge layout) { Layout = layout; elapsed = SailAway + Dock; }

        private static float Ease(int time, int duration)
        {
            float t = (float)time / duration;
            return t * t * (3 - 2 * t);
        }

        public float GateFraction => Phase switch
        {
            BridgePhase.OpenRoad or BridgePhase.Warning => 0,
            BridgePhase.ClosingGates => Ease(elapsed, Gate),
            BridgePhase.OpeningGates => 1 - Ease(elapsed, Gate),
            _ => 1
        };

        public float LiftFraction => Phase switch
        {
            BridgePhase.Raising => Ease(elapsed, Lift),
            BridgePhase.Passage => 1,
            BridgePhase.Lowering => 1 - Ease(elapsed, Lift),
            _ => 0
        };

        // A shuttle approaches from one bank of the reach, holds offshore
        // until both leaves are up, and continues clear before reversing.
        public float FerryOffset
        {
            get
            {
                float distance = Phase switch
                {
                    BridgePhase.OpenRoad => Landing - (Landing - Waiting) *
                        Math.Clamp(Math.Max(1f - (float)elapsed / SailAway,
                            (elapsed - SailAway - Dock) / (float)Approach), 0, 1),
                    BridgePhase.Passage => Waiting * (1 - 2f * elapsed / Transit),
                    BridgePhase.Lowering or BridgePhase.OpeningGates => -Waiting,
                    _ => Waiting
                };
                return -Direction * distance;
            }
        }

        internal void Step(bool occupied)
        {
            occupied |= PhysicalOccupancy;
            elapsed++;
            void Next(BridgePhase phase) { Phase = phase; elapsed = 0; }
            switch (Phase)
            {
                case BridgePhase.OpenRoad:
                    if (elapsed >= SailAway + Dock + Approach) Next(BridgePhase.Warning);
                    break;
                case BridgePhase.Warning:
                    if (elapsed >= Warning && !occupied) Next(BridgePhase.ClosingGates);
                    break;
                case BridgePhase.ClosingGates:
                    if (occupied) { Phase = BridgePhase.Warning; elapsed = Warning; }
                    else if (elapsed >= Gate) Next(BridgePhase.Locked);
                    break;
                case BridgePhase.Locked:
                    if (occupied) { Phase = BridgePhase.Warning; elapsed = Warning; }
                    else if (elapsed >= Lock) Next(BridgePhase.Raising);
                    break;
                case BridgePhase.Raising:
                    if (elapsed >= Lift) Next(BridgePhase.Passage);
                    break;
                case BridgePhase.Passage:
                    if (elapsed >= Transit) Next(BridgePhase.Lowering);
                    break;
                case BridgePhase.Lowering:
                    if (elapsed >= Lift) Next(BridgePhase.OpeningGates);
                    break;
                case BridgePhase.OpeningGates:
                    if (elapsed >= Gate) { Passages++; Next(BridgePhase.OpenRoad); }
                    break;
            }
        }
    }
}
