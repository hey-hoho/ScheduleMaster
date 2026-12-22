using StackExchange.Redis;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    /// <summary>
    /// A test that needs Redis: skipped when the server in SM_TEST_REDIS (default localhost:6379) does not answer
    /// </summary>
    public sealed class RedisFactAttribute : FactAttribute
    {
        public static string ConnectionString =>
            Environment.GetEnvironmentVariable("SM_TEST_REDIS") is { Length: > 0 } value ? value : "localhost:6379";

        private static readonly Lazy<string> _skipReason = new Lazy<string>(Probe);

        public RedisFactAttribute()
        {
            if (_skipReason.Value != null) Skip = _skipReason.Value;
        }

        private static string Probe()
        {
            try
            {
                var options = ConfigurationOptions.Parse(ConnectionString);
                options.ConnectTimeout = 2000;
                using var redis = ConnectionMultiplexer.Connect(options);
                redis.GetDatabase().Ping();
                return null;
            }
            catch (Exception ex)
            {
                return $"Integration test: needs Redis at {ConnectionString} (set SM_TEST_REDIS): {ex.Message}";
            }
        }
    }
}
