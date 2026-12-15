namespace Commute.Simulation
{
    public sealed class DirectorSuite
    {
        public GodDirector Director { get; }
        public ITrafficReportingProvider Reporting { get; }

        public DirectorSuite(int seed)
        {
            Director = new GodDirector(seed, new CommuteSensor());
            Reporting = new ObservedTrafficReporting();
        }
    }
}
