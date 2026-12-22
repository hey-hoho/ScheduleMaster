using Hos.ScheduleMaster.QuartzHost.HosLock;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// Choosing the task lock with LockSetting in appsettings.json
    /// </summary>
    public class LockSettingTests
    {
        private static IConfiguration Config(params (string Key, string Value)[] values) =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(values.Select(x => new KeyValuePair<string, string>(x.Key, x.Value)))
                .Build();

        private static ServiceDescriptor LockRegistration(IServiceCollection services) =>
            services.Single(x => x.ServiceType == typeof(IHosLock));

        [Fact]
        public void NoSection_UsesTheDatabaseLock()
        {
            var services = new ServiceCollection();

            var setting = services.AddHosLock(Config());

            Assert.Equal(LockProvider.Default, setting.GetProvider());
            Assert.Equal(typeof(DatabaseLock), LockRegistration(services).ImplementationType);
            Assert.DoesNotContain(services, x => x.ServiceType == typeof(IConnectionMultiplexer));
        }

        [Theory]
        [InlineData("default")]
        [InlineData("Default")]
        [InlineData("")]
        public void DefaultProvider_UsesTheDatabaseLock(string provider)
        {
            var services = new ServiceCollection();

            services.AddHosLock(Config(("LockSetting:Provider", provider)));

            Assert.Equal(typeof(DatabaseLock), LockRegistration(services).ImplementationType);
        }

        [Theory]
        [InlineData("redis")]
        [InlineData("Redis")]
        [InlineData(" REDIS ")]
        public void RedisProvider_UsesTheRedisLock(string provider)
        {
            var services = new ServiceCollection();

            var setting = services.AddHosLock(Config(
                ("LockSetting:Provider", provider),
                ("LockSetting:Redis:ConnectionString", "redis:6379,password=x"),
                ("LockSetting:Redis:KeyPrefix", "sm:"),
                ("LockSetting:Redis:ExpirySeconds", "10")));

            Assert.Equal(LockProvider.Redis, setting.GetProvider());
            Assert.Equal(typeof(RedisLock), LockRegistration(services).ImplementationType);
            Assert.Equal(ServiceLifetime.Transient, LockRegistration(services).Lifetime);
            Assert.Contains(services, x => x.ServiceType == typeof(IConnectionMultiplexer) && x.Lifetime == ServiceLifetime.Singleton);
            Assert.Equal("sm:", setting.Redis.KeyPrefix);
            Assert.Equal(10, setting.Redis.ExpirySeconds);
        }

        [Fact]
        public void RedisProvider_KeepsTheDefaultsItIsNotGiven()
        {
            var setting = new ServiceCollection().AddHosLock(Config(
                ("LockSetting:Provider", "redis"),
                ("LockSetting:Redis:ConnectionString", "localhost:6379")));

            Assert.Equal("schedulemaster:lock:", setting.Redis.KeyPrefix);
            Assert.Equal(30, setting.Redis.ExpirySeconds);
        }

        [Fact]
        public void RedisProvider_WithoutConnectionString_StopsTheWorker()
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddHosLock(Config(("LockSetting:Provider", "redis"))));

            Assert.Contains("ConnectionString", ex.Message);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-5")]
        public void RedisProvider_WithBadExpiry_StopsTheWorker(string expiry)
        {
            Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddHosLock(Config(
                    ("LockSetting:Provider", "redis"),
                    ("LockSetting:Redis:ConnectionString", "localhost:6379"),
                    ("LockSetting:Redis:ExpirySeconds", expiry))));
        }

        [Fact]
        public void DefaultProvider_IgnoresTheRedisSettings()
        {
            //The sample appsettings.json carries a Redis section even when the database lock is used
            var services = new ServiceCollection();

            services.AddHosLock(Config(("LockSetting:Provider", "default"), ("LockSetting:Redis:ExpirySeconds", "0")));

            Assert.Equal(typeof(DatabaseLock), LockRegistration(services).ImplementationType);
        }

        [Fact]
        public void UnknownProvider_StopsTheWorker()
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddHosLock(Config(("LockSetting:Provider", "zookeeper"))));

            Assert.Contains("zookeeper", ex.Message);
        }
    }
}
