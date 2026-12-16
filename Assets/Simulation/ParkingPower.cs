namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        public ParkingLot Lot;
    }

    // The car naturally loses its lane match in the driveway. This is not
    // permission to keep targeting the last confirmed road.
    public sealed class LotSensor : IDirectorSensor
    {
        private int next;
        public bool Observe(DirectorContext c)
        {
            var lot = c.Traffic.Lot;
            if (lot == null || !lot.Near || lot.Parked || c.Tick < next) return false;
            next = c.Tick + 65;
            return true;
        }
    }

    public sealed class ParkingPower : DirectorPower
    {
        public ParkingPower() : base("parking", "Parking pressure", "lot", 11, 450, .94f, new LotSensor()) { }

        public override Intervention Propose(DirectorContext c, out string blocker)
        {
            blocker = "Outside the workplace approach";
            var lot = c.Traffic.Lot;
            if (lot == null || !lot.Near || lot.Parked) return null;
            var mode = lot.Mode;
            if (mode == ParkingMode.Automatic)
                mode = lot.Available == 0 ? ParkingMode.Reverse : lot.Exposed ? ParkingMode.Slow :
                    lot.Available == 1 ? ParkingMode.Race : c.Severity > .65f ? ParkingMode.Full : ParkingMode.OneFree;
            if ((mode == ParkingMode.OneFree && lot.Available <= 1) ||
                (mode == ParkingMode.Reverse && lot.Cars.Count == 0))
            {
                blocker = "No applicable parking maneuver";
                return null;
            }
            int starts = lot.Starts;
            bool requested = false;
            blocker = null;
            return new Intervention("Employee parking", $"{mode}, {lot.Available} free", 850, _ =>
            {
                if (!lot.Near || lot.Parked) return EffectState.Finished;
                if (!requested)
                {
                    requested = true;
                    lot.Pressure(mode);
                }
                if (lot.Starts == starts) return EffectState.Pending;
                return lot.Active == ParkingMode.Automatic ? EffectState.Finished : EffectState.Active;
            }, () => { if (requested) lot.Release(); })
            {
                Timeout = 380,
                Effective = () => lot.Available <= 1 || lot.Moving != null,
                Exposed = () => lot.Exposed,
                Drained = () => lot.Parked || lot.Moving == null || lot.Phase == LotPhase.Leaving || lot.WaitTicks > 100
            };
        }
    }
}
