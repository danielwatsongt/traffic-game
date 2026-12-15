using System;

namespace Commute.Simulation
{
    public readonly struct LaneObservation
    {
        public float AverageSpeed { get; }
        public int QueuedVehicles { get; }
        public float SignalDelaySeconds { get; }
        public float CostSeconds { get; }
        internal float ObservedCostSeconds { get; }

        internal LaneObservation(float averageSpeed, int queuedVehicles, float signalDelaySeconds, float costSeconds, float observedCostSeconds)
        {
            AverageSpeed = averageSpeed;
            QueuedVehicles = queuedVehicles;
            SignalDelaySeconds = signalDelaySeconds;
            CostSeconds = costSeconds;
            ObservedCostSeconds = observedCostSeconds;
        }
    }

    internal readonly struct RailObservation
    {
        public readonly float Station, RunningSpeed, Close, Release;
        public readonly int Queued;

        public RailObservation(float station, float runningSpeed, int queued, RailGate gate)
        {
            Station = station;
            RunningSpeed = runningSpeed;
            Queued = queued;
            Close = gate.SecondsToClose;
            Release = gate.Closed ? gate.RemainingSeconds : gate.OpenForecastSeconds;
        }
    }

    // Indexed by lane ID. Providers can retain a sample without retaining live simulation state.
    public sealed class TrafficSample
    {
        private readonly object source;
        private readonly RailObservation[] gates;
        internal RailObservation Gate(int lane) => gates == null ? default : gates[lane];
        private readonly LaneObservation[] lanes;
        public int SourceTick { get; }
        public int LaneCount => lanes.Length;
        public LaneObservation this[int lane] => lanes[lane];

        internal TrafficSample(object source, int sourceTick, LaneObservation[] lanes,
            RailObservation[] gateSnapshot = null)
        {
            this.source = source;
            gates = gateSnapshot;
            SourceTick = sourceTick;
            this.lanes = lanes;
        }

        internal bool HasSameSource(TrafficSample other) => source == other.source;

        public TrafficSample WithCosts(Func<int, LaneObservation, float> estimate)
        {
            var adjusted = new LaneObservation[lanes.Length];
            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                float seconds = estimate(i, lane);
                if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0)
                    throw new ArgumentOutOfRangeException(nameof(estimate), "Lane costs must be finite travel seconds.");
                adjusted[i] = new LaneObservation(lane.AverageSpeed, lane.QueuedVehicles,
                    lane.SignalDelaySeconds, seconds, lane.ObservedCostSeconds);
            }
            return new TrafficSample(source, SourceTick, adjusted, gates);
        }
    }

    public interface ITrafficReportingProvider
    {
        string Name { get; }

        // Return the current observation or a report derived from a sample of this commute.
        TrafficSample Report(TrafficSample observation);
    }

    public sealed class ObservedTrafficReporting : ITrafficReportingProvider
    {
        public string Name => "Observed traffic";
        public TrafficSample Report(TrafficSample observation) => observation;
    }
}
