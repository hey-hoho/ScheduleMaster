namespace Hos.ScheduleMaster.QuartzHost.HosLock
{
    public enum LockProvider
    {
        /// <summary>
        /// Lock rows in the database (table schedulelocks)
        /// </summary>
        Default,

        /// <summary>
        /// Keys in Redis
        /// </summary>
        Redis
    }

    /// <summary>
    /// The LockSetting section of appsettings.json: how workers agree on which one runs a task.
    /// Every worker of a master must use the same provider.
    /// </summary>
    public class LockSetting
    {
        public const string SectionName = "LockSetting";

        /// <summary>
        /// default (database) or redis
        /// </summary>
        public string Provider { get; set; } = "default";

        public RedisLockSetting Redis { get; set; } = new RedisLockSetting();

        public LockProvider GetProvider()
        {
            if (string.IsNullOrWhiteSpace(Provider) || Provider.Trim().Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                return LockProvider.Default;
            }
            if (Provider.Trim().Equals("redis", StringComparison.OrdinalIgnoreCase))
            {
                return LockProvider.Redis;
            }
            throw new InvalidOperationException($"Unknown {SectionName}:Provider '{Provider}', use default or redis.");
        }

        /// <summary>
        /// Check the settings when the worker starts, so a mistake stops it instead of failing every run
        /// </summary>
        public void Validate()
        {
            if (GetProvider() != LockProvider.Redis) return;
            if (string.IsNullOrWhiteSpace(Redis?.ConnectionString))
            {
                throw new InvalidOperationException($"{SectionName}:Redis:ConnectionString is required when {SectionName}:Provider is redis.");
            }
            if (Redis.ExpirySeconds < 1)
            {
                throw new InvalidOperationException($"{SectionName}:Redis:ExpirySeconds must be at least 1.");
            }
        }
    }

    public class RedisLockSetting
    {
        /// <summary>
        /// StackExchange.Redis configuration string, such as localhost:6379 or redis:6379,password=xxx
        /// </summary>
        public string ConnectionString { get; set; }

        /// <summary>
        /// Prefix of the lock keys; the task id follows it
        /// </summary>
        public string KeyPrefix { get; set; } = "schedulemaster:lock:";

        /// <summary>
        /// How long a lock lives without renewal. A running task renews it every third of this time,
        /// so a worker that crashes frees its locks after at most this long.
        /// </summary>
        public int ExpirySeconds { get; set; } = 30;
    }
}
