using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.EntityFramework;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Services
{
    public class SystemServiceTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices();

        public void Dispose() => _m.Dispose();

        private void AddLogs(int count, Guid? sid = null, int category = 1, DateTime? from = null)
        {
            var start = from ?? DateTime.Now.AddHours(-1);
            _m.Database.Seed(Enumerable.Range(0, count)
                .Select(i => (object)new SystemLogEntity { Category = category, Message = $"log{i}", ScheduleId = sid, CreateTime = start.AddSeconds(i) })
                .ToArray());
        }

        [Fact]
        public void SaveConfig_UpdatesValuesAndWhoChangedThem()
        {
            var ok = _m.System.SaveConfig(new Dictionary<string, string> { ["Email_SmtpServer"] = "smtp.example.com", ["Http_RequestTimeout"] = "30" }, "tom");

            Assert.True(ok);
            var configs = _m.Database.Query(db => db.SystemConfigs.ToDictionary(x => x.Key));
            Assert.Equal("smtp.example.com", configs["Email_SmtpServer"].Value);
            Assert.Equal("30", configs["Http_RequestTimeout"].Value);
            Assert.Equal("tom", configs["Http_RequestTimeout"].UpdateUserName);
            Assert.NotNull(configs["Http_RequestTimeout"].UpdateTime);
            Assert.Null(configs["Email_SmtpPort"].UpdateUserName);
            Assert.True(_m.System.SaveConfig(new Dictionary<string, string>(), "tom"));
        }

        [Fact]
        public void GetConfigList_ContainsEveryDefaultConfig()
        {
            var keys = _m.System.GetConfigList().Select(x => x.Key).ToList();

            Assert.All(ModelBuilderExtensions.DefaultSystemConfigs(), c => Assert.Contains(c.Key, keys));
        }

        [Fact]
        public void QueryLogPager_ReportsANextPageOnlyWhenThereIsOne()
        {
            AddLogs(7);

            var first = _m.System.QueryLogPager(new ListPager<SystemLogEntity>(1, 3));
            var last = _m.System.QueryLogPager(new ListPager<SystemLogEntity>(3, 3));
            var beyond = _m.System.QueryLogPager(new ListPager<SystemLogEntity>(4, 3));

            //Newest first
            Assert.Equal(new[] { "log6", "log5", "log4" }, first.Rows.Select(x => x.Message).ToArray());
            Assert.Equal(4, first.Total);
            Assert.Equal(new[] { "log0" }, last.Rows.Select(x => x.Message).ToArray());
            Assert.Equal(7, last.Total);
            Assert.Empty(beyond.Rows);
        }

        [Fact]
        public void QueryLogPager_ExactlyFullLastPage_HasNoNextPage()
        {
            AddLogs(6);

            var second = _m.System.QueryLogPager(new ListPager<SystemLogEntity>(2, 3));

            Assert.Equal(3, second.Rows.Count());
            Assert.Equal(6, second.Total);
        }

        [Fact]
        public void QueryLogPager_AppliesFilters_AndBreaksTimeTiesById()
        {
            var sid = Guid.NewGuid();
            var same = DateTime.Now.AddMinutes(-5);
            _m.Database.Seed(
                new SystemLogEntity { Category = 1, Message = "first", ScheduleId = sid, CreateTime = same },
                new SystemLogEntity { Category = 1, Message = "second", ScheduleId = sid, CreateTime = same },
                new SystemLogEntity { Category = 1, Message = "other", ScheduleId = Guid.NewGuid(), CreateTime = same });
            var pager = new ListPager<SystemLogEntity>(1, 10);
            pager.AddFilter(x => x.ScheduleId == sid);

            var page = _m.System.QueryLogPager(pager);

            Assert.Equal(new[] { "second", "first" }, page.Rows.Select(x => x.Message).ToArray());
        }
    }

    /// <summary>
    /// Deleting and cleaning logs work on their own ScopeDbContext and read the config cache
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class SystemServiceCleanupTests : IDisposable
    {
        private readonly MasterServices _m = new MasterServices().UseAsRootProvider();

        public void Dispose() => _m.Dispose();

        private void SetRetention(int logDays, int traceDays)
        {
            _m.Database.Query(db =>
            {
                db.SystemConfigs.Single(x => x.Key == "System_LogRetentionDays").Value = logDays.ToString();
                db.SystemConfigs.Single(x => x.Key == "System_TraceRetentionDays").Value = traceDays.ToString();
                return db.SaveChanges();
            });
            ConfigurationCache.Reload();
        }

        private void AddLogs(int count, DateTime time, string message)
        {
            _m.Database.Seed(Enumerable.Range(0, count)
                .Select(i => (object)new SystemLogEntity { Category = 1, Message = message, CreateTime = time.AddSeconds(i) })
                .ToArray());
        }

        private void AddTraces(int count, DateTime time)
        {
            _m.Database.Seed(Enumerable.Range(0, count)
                .Select(i => (object)new ScheduleTraceEntity { TraceId = Guid.NewGuid(), ScheduleId = Guid.NewGuid(), Node = "w1", StartTime = time.AddSeconds(i), EndTime = time.AddSeconds(i + 1), Result = 1 })
                .ToArray());
        }

        private int Count(string message) => _m.Database.Query(db => db.SystemLogs.Count(x => x.Message == message));

        [Fact]
        public void CleanExpiredData_RetentionZero_KeepsEverything()
        {
            SetRetention(0, 0);
            AddLogs(3, DateTime.Now.AddYears(-1), "old");
            AddTraces(3, DateTime.Now.AddYears(-1));

            Assert.Equal((0, 0), _m.System.CleanExpiredData());
            Assert.Equal(3, Count("old"));
        }

        [Fact]
        public void CleanExpiredData_DeletesOnlyRowsOlderThanTheRetention()
        {
            SetRetention(7, 30);
            AddLogs(4, DateTime.Now.AddDays(-8), "old");
            AddLogs(2, DateTime.Now.AddDays(-6), "recent");
            AddTraces(5, DateTime.Now.AddDays(-31));
            AddTraces(3, DateTime.Now.AddDays(-8));

            var (logs, traces) = _m.System.CleanExpiredData();

            Assert.Equal(4, logs);
            Assert.Equal(5, traces);
            Assert.Equal(0, Count("old"));
            Assert.Equal(2, Count("recent"));
            Assert.Equal(3, _m.Database.Query(db => db.ScheduleTraces.Count()));
        }

        [Fact]
        public void CleanExpiredData_NewDatabase_KeepsLogsFor90DaysAndAllTraces()
        {
            ConfigurationCache.Reload();
            AddLogs(2, DateTime.Now.AddDays(-91), "old");
            AddLogs(2, DateTime.Now.AddDays(-89), "recent");
            AddTraces(2, DateTime.Now.AddDays(-91));

            Assert.Equal((2, 0), _m.System.CleanExpiredData());
            Assert.Equal((0, 2), (Count("old"), Count("recent")));
        }

        [Fact]
        public void CleanExpiredData_DeletesMoreThanOneBatch()
        {
            SetRetention(1, 0);
            AddLogs(1234, DateTime.Now.AddDays(-3), "old");

            Assert.Equal(1234, _m.System.CleanExpiredData().logs);
            Assert.Equal(0, Count("old"));
        }

        [Fact]
        public async Task DeleteLog_ReturnsMatchingCountAndDeletesInTheBackground()
        {
            var sid = Guid.NewGuid();
            var now = DateTime.Now;
            _m.Database.Seed(
                new SystemLogEntity { Category = 1, Message = "match", ScheduleId = sid, CreateTime = now.AddHours(-2) },
                new SystemLogEntity { Category = 1, Message = "match", ScheduleId = sid, CreateTime = now.AddHours(-1) },
                new SystemLogEntity { Category = 3, Message = "other category", ScheduleId = sid, CreateTime = now.AddHours(-1) },
                new SystemLogEntity { Category = 1, Message = "too new", ScheduleId = sid, CreateTime = now.AddMinutes(10) },
                new SystemLogEntity { Category = 1, Message = "other task", ScheduleId = Guid.NewGuid(), CreateTime = now.AddHours(-1) });

            int rows = await _m.System.DeleteLog(sid, 1, now.AddDays(-1), now);

            Assert.Equal(2, rows);
            for (int i = 0; i < 50 && Count("match") > 0; i++) await Task.Delay(100);
            Assert.Equal(0, Count("match"));
            Assert.Equal(3, _m.Database.Query(db => db.SystemLogs.Count()));
        }

        [Fact]
        public void EnsureSystemConfigs_AddsOnlyMissingConfigs()
        {
            _m.Database.Query(db =>
            {
                db.SystemConfigs.RemoveRange(db.SystemConfigs.Where(x => x.Key == "System_LogRetentionDays" || x.Key == "System_TraceRetentionDays"));
                db.SystemConfigs.Single(x => x.Key == "Http_RequestTimeout").Value = "99";
                return db.SaveChanges();
            });

            Assert.Equal(2, _m.Database.Query(db => ModelBuilderExtensions.EnsureSystemConfigs(db)));
            Assert.Equal(0, _m.Database.Query(db => ModelBuilderExtensions.EnsureSystemConfigs(db)));
            //Existing values are not reset
            Assert.Equal("99", _m.Database.Query(db => db.SystemConfigs.Single(x => x.Key == "Http_RequestTimeout").Value));
            //An upgraded database keeps its logs
            Assert.Equal("0", _m.Database.Query(db => db.SystemConfigs.Single(x => x.Key == "System_LogRetentionDays").Value));
        }

        [Fact]
        public void ConfigurationCache_GetField_ConvertsAndFallsBack()
        {
            _m.Database.Query(db =>
            {
                db.SystemConfigs.Single(x => x.Key == "Http_RequestTimeout").Value = "25";
                db.SystemConfigs.Single(x => x.Key == "Email_SmtpServer").Value = "not a number";
                return db.SaveChanges();
            });
            ConfigurationCache.Reload();

            Assert.Equal(25, ConfigurationCache.GetField<int>("Http_RequestTimeout"));
            Assert.Equal("25", ConfigurationCache.GetField<string>("Http_RequestTimeout"));
            Assert.Equal(0, ConfigurationCache.GetField<int>("Email_SmtpServer"));
            Assert.Equal(0, ConfigurationCache.GetField<int>("No_Such_Key"));
            Assert.Null(ConfigurationCache.GetField<string>("No_Such_Key"));
        }
    }
}
