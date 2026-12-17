using System;

namespace Commute.Simulation
{
    internal enum RailAction { Timing, Long, Double, Stall, Slow, Dwell, Express }

    public sealed partial class RailService
    {
        private const float DispatchSpeed = 21;
        private const int MaxAddedHold = 12 * 20;
        private sealed class Order
        {
            internal RailAction Kind;
            internal RailTrain Train;
            internal int Gate, Direction, Resume, Until, Wait;
            internal float Length, Travel, StopNose;
            internal float? Limit;
            internal bool Committed, Restored;
            internal float ToStop => Math.Max(0, (StopNose - Train.Nose) * Direction);
        }

        private Order freightOrder, lightOrder;
        private int freightRecovery, lightRecovery;

        private Order OrderFor(RailTrain train)
        {
            var order = train.Light ? lightOrder : freightOrder;
            return order?.Train == train && order.Committed && !order.Restored ? order : null;
        }

        private void ReleaseOrder(Order order)
        {
            bool light = layout.Crossings[order.Gate].Light;
            if ((light ? lightOrder : freightOrder) != order) return;
            if (light) lightOrder = null;
            else freightOrder = null;
            if (!order.Committed) return;
            // A cancelled train already on the line completes its run normally.
            if (light) lightRecovery = Tick + Ticks(18);
            else freightRecovery = Tick + Ticks(35);
        }

        private void UpdateOrders()
        {
            if (freightOrder != null) UpdateOrder(freightOrder);
            if (lightOrder != null) UpdateOrder(lightOrder);
        }

        private void UpdateOrder(Order order)
        {
            if (!order.Committed || order.Restored) return;
            var t = order.Train;
            if (Tick >= order.Until || !t.Active || t.Direction != order.Direction)
            {
                order.Restored = true;
                return;
            }
            if (order.Kind == RailAction.Stall && order.Resume == 0 &&
                order.ToStop < .02f && t.Speed < .05f)
                order.Resume = Tick + MaxAddedHold;
            if (order.Resume != 0 && Tick >= order.Resume) order.Restored = true;
            // Limit the added delay on *every* crossing under the consist.
            // Interlocks always take precedence over the service target.
            foreach (var gate in Gates)
                if (gate.Closed && (layout.Breakwater ? gate.Protects(t.Id) : gate.TrainId == t.Id) && Tick - gate.WarningTick >= Ticks(t.Light ? 30 : 65))
                    order.Restored = true;
            if (order.Restored) order.Resume = 0;
        }

        private static float Brake(RailTrain t) => t.Light ? LightBrake : FreightBrake;

        private static float RunningTime(RailTrain t, float distance, float speed, float cruise)
        {
            float a = speed > cruise ? -Brake(t) : Acceleration(t);
            float ramp = (cruise - speed) / a;
            float run = ramp * (cruise + speed) * .5f;
            return distance < run
                ? (MathF.Sqrt(Math.Max(0, speed * speed + 2 * a * distance)) - speed) / a
                : ramp + (distance - run) / cruise;
        }

        // Distance measured along the line. Include planned deceleration,
        // bounded dwell and restart in the gate release forecast used by GPS.
        private float ViaStop(RailTrain t, float distance, Order order)
        {
            float stop = order.ToStop;
            float brake = Brake(t), a = Acceleration(t);
            float peak = Math.Min(t.Cruise, MathF.Sqrt((t.Speed * t.Speed + 2 * a * stop) * brake / (a + brake)));
            float run = Math.Max(0, stop - peak * peak / (2 * brake));
            if (distance <= run) return RunningTime(t, distance, t.Speed, t.Cruise);
            float arrival = RunningTime(t, run, t.Speed, t.Cruise) + peak / brake;
            if (distance <= stop) return arrival - MathF.Sqrt(2 * (stop - distance) / brake);
            return arrival + (order.Resume == 0 ? MaxAddedHold * Dt : Seconds(order.Resume)) +
                RunningTime(t, distance - stop, 0, t.Cruise);
        }
    }
}
