using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Worker
{
    /// <summary>
    /// Writing the queued logs to the database
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class LogManagerTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices().UseAsRootProvider();
        private readonly DbProvider _provider = ConfigurationCache.DbConnector.Provider;

        public void Dispose()
        {
            ConfigurationCache.DbConnector.Provider = _provider;
            _m.Database.Dispose();
        }

        [Theory]
        [InlineData(DbProvider.Oracle, 2000)]
        [InlineData(DbProvider.MySQL, 5000)]
        public void Flush_ShortensTextsOnlyWhereTheColumnIsLimited(DbProvider provider, int expected)
        {
            LogManager.Flush();
            ConfigurationCache.DbConnector.Provider = provider;
            var id = Guid.NewGuid();
            LogManager.Queue.Write(new SystemLogEntity { Category = 3, ScheduleId = id, Message = new string('m', 5000), StackTrace = new string('s', 5000) });
            LogManager.Queue.Write(new SystemLogEntity { Category = 1, ScheduleId = id, Message = "short" });

            LogManager.Flush();

            var logs = _m.Database.Query(db => db.SystemLogs.Where(x => x.ScheduleId == id).OrderBy(x => x.Id).ToList());
            Assert.Equal(new[] { expected, "short".Length }, logs.Select(x => x.Message.Length));
            Assert.Equal(expected, logs[0].StackTrace.Length);
            Assert.Null(logs[1].StackTrace);
        }
    }
}
