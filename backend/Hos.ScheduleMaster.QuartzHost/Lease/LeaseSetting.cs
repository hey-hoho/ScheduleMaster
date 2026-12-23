namespace Hos.ScheduleMaster.QuartzHost.Lease
{
    /// <summary>
    /// The NodeLease section of appsettings.json: how long the worker keeps its node name without a heartbeat
    /// </summary>
    public class LeaseSetting
    {
        public const string SectionName = "NodeLease";

        public const int MinSeconds = 9;

        /// <summary>
        /// Seconds without a heartbeat after which the master shows the worker as offline and another process may take its name
        /// </summary>
        public int LeaseSeconds { get; set; } = 30;

        /// <summary>
        /// Time between two heartbeats
        /// </summary>
        public TimeSpan RenewInterval => TimeSpan.FromSeconds(LeaseSeconds / 3.0);

        /// <summary>
        /// The worker stops running tasks this long after its last heartbeat. It is shorter than the lease,
        /// so that it has stopped before another process may take over.
        /// </summary>
        public TimeSpan FenceAfter => TimeSpan.FromSeconds(LeaseSeconds * 2 / 3.0);

        /// <summary>
        /// Check the settings when the worker starts, so a mistake stops it at once
        /// </summary>
        public void Validate()
        {
            if (LeaseSeconds < MinSeconds)
            {
                throw new InvalidOperationException($"{SectionName}:LeaseSeconds must be at least {MinSeconds}.");
            }
        }
    }
}
