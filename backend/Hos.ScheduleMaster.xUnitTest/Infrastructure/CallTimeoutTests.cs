using System.Data.Common;
using System.Diagnostics;
using Hos.ScheduleMaster.Core.EntityFramework;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.HosLock;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    /// <summary>
    /// A database that stops answering must not hold up the caller for ever
    /// </summary>
    [Collection(GlobalStateCollection.Name)]
    public class CallTimeoutTests : IDisposable
    {
        private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(500);

        /// <summary>Longer than the limit and much shorter than the call hangs</summary>
        private static readonly TimeSpan Soon = TimeSpan.FromSeconds(5);

        private readonly TestDatabase _database = new TestDatabase();

        /// <summary>The SQL function hang() waits for this</summary>
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim();

        private readonly CallTimeoutInterceptor _rowsToo = new CallTimeoutInterceptor(true, Limit);
        private readonly CallTimeoutInterceptor _callsOnly = new CallTimeoutInterceptor(false, Limit);

        public void Dispose()
        {
            _answer.Set();
            _database.Dispose();
        }

        private sealed class LimitedContext : SmDbContext
        {
            private readonly string _connectionString;
            private readonly IInterceptor[] _interceptors;

            public LimitedContext(string connectionString, params IInterceptor[] interceptors)
            {
                _connectionString = connectionString;
                _interceptors = interceptors;
            }

            protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseSqlite(_connectionString).AddInterceptors(_interceptors);
        }

        private SmDbContext Context(params IInterceptor[] interceptors)
        {
            var db = new LimitedContext(_database.CreateContext().Database.GetConnectionString(), interceptors.Length > 0 ? interceptors : [_callsOnly]);
            db.Database.OpenConnection();
            ((SqliteConnection)db.Database.GetDbConnection()).CreateFunction("hang", (long x) => { _answer.Wait(TimeSpan.FromSeconds(30)); return x; });
            return db;
        }

        private static async Task<T> EndsSoon<T>(Func<Task<T>> work)
        {
            var watch = Stopwatch.StartNew();
            var result = await Task.Run(work).WaitAsync(TimeSpan.FromSeconds(20));
            Assert.InRange(watch.Elapsed, TimeSpan.Zero, Soon);
            return result;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Calls_WorkAsUsual(bool limitRows)
        {
            using var db = Context(limitRows ? _rowsToo : _callsOnly);
            var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToList();

            using (var transaction = await db.Database.BeginTransactionAsync())
            {
                db.ScheduleLocks.AddRange(ids.Select(x => new ScheduleLockEntity { ScheduleId = x, Status = 0 }));
                Assert.Equal(5, await db.SaveChangesAsync());
                await transaction.CommitAsync();
            }
            using (await db.Database.BeginTransactionAsync())
            {
                //Not committed
                await db.ScheduleLocks.ExecuteDeleteAsync();
            }

            Assert.Equal(5, await db.ScheduleLocks.CountAsync(x => ids.Contains(x.ScheduleId)));
            Assert.Equal(ids.Order(), (await db.ScheduleLocks.AsNoTracking().ToListAsync()).Select(x => x.ScheduleId).Order());
            Assert.Equal(1, db.ScheduleLocks.Where(x => x.ScheduleId == ids[0]).ExecuteUpdate(s => s.SetProperty(x => x.Status, 1)));
            Assert.Equal(1, db.ScheduleLocks.AsNoTracking().Single(x => x.ScheduleId == ids[0]).Status);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ACallWithoutAnswer_IsGivenUp(bool asynchronous)
        {
            var db = Context();

            var error = await EndsSoon(() => Record.ExceptionAsync(async () =>
            {
                if (asynchronous) await db.Database.ExecuteSqlRawAsync("SELECT hang(1)");
                else db.Database.ExecuteSqlRaw("SELECT hang(1)");
            }));

            Assert.IsType<TimeoutException>(error);
            //The driver is still busy with the connection, so neither another call nor the end of the scope may wait for it
            Assert.IsType<TimeoutException>(await EndsSoon(() => Record.ExceptionAsync(() => db.ScheduleLocks.CountAsync())));
            await EndsSoon(async () => { db.Dispose(); await db.DisposeAsync(); return true; });
            using var next = Context();
            Assert.Equal(0, await next.ScheduleLocks.CountAsync());
        }

        [Fact]
        public async Task ARowWithoutAnswer_IsGivenUp()
        {
            var capture = new CaptureReader();
            var db = Context(_rowsToo, capture);
            //SQLite computes a row when it is read. The first one comes with the call, the second one does not.
            var rows = db.Database.SqlQueryRaw<long>("SELECT 1 AS Value UNION ALL SELECT hang(2)").AsEnumerable().GetEnumerator();
            Assert.True(rows.MoveNext());

            Assert.IsType<TimeoutException>(await EndsSoon(async () => { await Task.Yield(); return Record.Exception(() => { capture.Reader.Read(); }); }));

            await EndsSoon(async () => { await capture.Reader.DisposeAsync(); return true; });
        }

        private sealed class CaptureReader : DbCommandInterceptor
        {
            public DbDataReader Reader { get; private set; }

            public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result) => Reader = result;
        }

        [Fact]
        public async Task ACancelledCall_EndsAtOnce()
        {
            var db = Context(new CallTimeoutInterceptor(false, TimeSpan.FromMinutes(1)));
            using var cancel = new CancellationTokenSource(Limit);

            var error = await EndsSoon(() => Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync("SELECT hang(1)", cancel.Token)));

            Assert.IsAssignableFrom<OperationCanceledException>(error);
            await EndsSoon(async () => { await db.DisposeAsync(); return true; });
        }

        [Fact]
        public async Task TheConnection_IsClosedWhenTheDriverIsDoneWithIt()
        {
            var db = Context();
            var connection = db.Database.GetDbConnection();
            await Assert.ThrowsAsync<TimeoutException>(() => db.Database.ExecuteSqlRawAsync("SELECT hang(1)"));
            db.Dispose();
            Assert.Equal(System.Data.ConnectionState.Open, connection.State);

            _answer.Set();

            for (int i = 0; i < 100 && connection.State != System.Data.ConnectionState.Closed; i++) await Task.Delay(50);
            Assert.Equal(System.Data.ConnectionState.Closed, connection.State);
        }

        [Fact]
        public async Task ALockThatCannotBeReleased_DoesNotFailTheRun()
        {
            var sid = Guid.NewGuid();
            _database.Seed(new ScheduleLockEntity { ScheduleId = sid, Status = 0 });
            var leases = new TestLeases(_database);
            leases.ActAs("worker-a");
            var db = Context();
            var locker = new DatabaseLock(db, leases.Current);
            Assert.True(locker.TryGetLock(sid.ToString()));
            await Assert.ThrowsAsync<TimeoutException>(() => db.Database.ExecuteSqlRawAsync("SELECT hang(1)"));

            locker.Dispose();

            //This process can take it again
            using var again = new DatabaseLock(_database.CreateContext(), leases.Current);
            Assert.True(again.TryGetLock(sid.ToString()));
        }
    }
}
