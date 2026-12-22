using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Utils
{
    /// <summary>
    /// Worker startup options from environment variables (the test host passes no --autor / --workerof arguments)
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class AppCommandResolverTests : IDisposable
    {
        private readonly string _autor = Environment.GetEnvironmentVariable("SMCORE_AUTOR");
        private readonly string _workerOf = Environment.GetEnvironmentVariable("SMCORE_WORKEROF");

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("SMCORE_AUTOR", _autor);
            Environment.SetEnvironmentVariable("SMCORE_WORKEROF", _workerOf);
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("true", true)]
        [InlineData("anything", true)]
        [InlineData("false", false)]
        public void IsAutoRegister_IsOnUnlessSetToFalse(string value, bool expected)
        {
            Environment.SetEnvironmentVariable("SMCORE_AUTOR", value);

            Assert.Equal(expected, AppCommandResolver.IsAutoRegister());
        }

        [Fact]
        public void GetTargetMasterName_ComesFromTheEnvironment()
        {
            Environment.SetEnvironmentVariable("SMCORE_WORKEROF", "master-1");
            Assert.Equal("master-1", AppCommandResolver.GetTargetMasterName());

            Environment.SetEnvironmentVariable("SMCORE_WORKEROF", null);
            Assert.Null(AppCommandResolver.GetTargetMasterName());
        }

        [Fact]
        public void GetCommandLineArgsValue_MissingKey_IsEmpty()
        {
            Assert.Equal(string.Empty, AppCommandResolver.GetCommandLineArgsValue("no-such-option"));
        }

        [Fact]
        public void SetNode_FromEntity_SplitsHostIntoIpAndPort()
        {
            ConfigurationCache.SetNode(new ServerNodeEntity { NodeName = "w9", NodeType = "worker", AccessProtocol = "https", Host = "10.0.0.5:30001", Priority = 4, MaxConcurrency = 8 });

            var setting = ConfigurationCache.NodeSetting;
            Assert.Equal("w9", setting.IdentityName);
            Assert.Equal("worker", setting.Role);
            Assert.Equal("https", setting.Protocol);
            Assert.Equal("10.0.0.5", setting.IP);
            Assert.Equal(30001, setting.Port);
        }
    }
}
