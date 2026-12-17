namespace Commute.Simulation
{
    public sealed class DirectorSuite
    {
        public GodDirector Director { get; }
        public ITrafficReportingProvider Reporting { get; }

        public DirectorSuite(int seed)
        {
            Director = new GodDirector(seed, new CommuteSensor());
            Director.Register(new DemandPower());
            Director.Register(new WrongWayPower());
            DriverPowers.Register(Director);
            IncidentPowers.Register(Director);
            Director.Register(new SignalPower());
            FleetPowers.Register(Director);
            Director.Register(new ParkingPower());
            RailPowers.Register(Director);
            Director.Register(new CrossingPower(false));
            Director.Register(new CrossingPower(true));
            Reporting = new DirectorReporting(Director);
        }
    }
}
