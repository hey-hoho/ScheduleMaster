using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    public class SchemaCheckTests : IDisposable
    {
        private readonly TestDatabase _database = new TestDatabase();

        public void Dispose() => _database.Dispose();

        [Fact]
        public void CheckSchema_CurrentTables_Passes()
        {
            using var db = _database.CreateContext();
            db.CheckSchema();
        }

        [Theory]
        [InlineData("servernodes", "desiredstate")]
        [InlineData("servernodes", "instanceid")]
        [InlineData("servernodes", "heartbeatseq")]
        [InlineData("servernodes", "leaseseconds")]
        [InlineData("schedules", "generation")]
        [InlineData("schedulelocks", "lastfire")]
        [InlineData("scheduledelayeds", "duetime")]
        [InlineData("systemusers", "apisecret")]
        [InlineData("scheduletraces", "triggertype")]
        [InlineData("scheduletraces", "triggerid")]
        [InlineData("scheduletraces", "triggername")]
        public void CreateDatabase_ColumnMissing_NamesTheUpgradeScript(string table, string column)
        {
            using var db = _database.CreateContext();
            if (column == "duetime") db.Database.ExecuteSqlRaw("DROP INDEX scheduledelayeds_due_index");
            DropColumn(db, table, column);

            var ex = Assert.Throws<SchemaOutOfDateException>(() => db.CreateDatabase());

            Assert.Contains("db/upgrade/3.0.0-", ex.Message);
            Assert.NotNull(ex.InnerException);
        }

        [Fact]
        public void CheckSchema_OtherDatabaseError_IsNotReportedAsAnOldSchema()
        {
            using var db = _database.CreateContext();
            db.Database.ExecuteSqlRaw("DROP TABLE servernodes");

            var ex = Record.Exception(() => db.CheckSchema());

            Assert.IsAssignableFrom<System.Data.Common.DbException>(ex);
        }

        [Fact]
        public void NewNode_IsMeantToRunAndHeldByNobody()
        {
            _database.Seed(new ServerNodeEntity { NodeName = "w", NodeType = "worker", AccessProtocol = "http", Host = "h:1" });

            var node = _database.Query(db => db.ServerNodes.Single(x => x.NodeName == "w"));

            Assert.Equal(2, node.DesiredState);
            Assert.Null(node.InstanceId);
            Assert.Equal(0, node.HeartbeatSeq);
            Assert.Equal(30, node.LeaseSeconds);
        }

        private static void DropColumn(SmDbContext db, string table, string column)
        {
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"ALTER TABLE {table} DROP COLUMN {column}";
            db.Database.OpenConnection();
            command.ExecuteNonQuery();
        }
    }
}
