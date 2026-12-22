using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.Core.Repository;
using Hos.ScheduleMaster.xUnitTest.Infrastructure;
using Xunit;

namespace Hos.ScheduleMaster.xUnitTest.Utils
{
    public class RepositoryTests : IDisposable
    {
        private readonly TestDatabase _database = new TestDatabase();
        private readonly SmDbContext _db;
        private readonly BaseRepository<ServerNodeEntity> _nodes;

        public RepositoryTests()
        {
            _db = _database.CreateContext();
            _nodes = new BaseRepository<ServerNodeEntity>(_db);
            _database.Seed(Enumerable.Range(1, 5)
                .Select(i => (object)new ServerNodeEntity { NodeName = $"n{i}", NodeType = "worker", AccessProtocol = "http", Host = $"n{i}:1", Status = i % 2, Priority = i })
                .ToArray());
        }

        public void Dispose()
        {
            _db.Dispose();
            _database.Dispose();
        }

        private ServerNodeEntity Saved(string name) => _database.Query(db => db.ServerNodes.Single(x => x.NodeName == name));

        [Fact]
        public void UpdateBy_MemberInit_SetsTheListedPropertiesOfEveryMatch()
        {
            string host = "computed:9";

            _nodes.UpdateBy(x => x.Status == 1, x => new ServerNodeEntity { Priority = 100, Host = host });
            _db.SaveChanges();

            Assert.Equal(100, Saved("n1").Priority);
            Assert.Equal("computed:9", Saved("n3").Host);
            Assert.Equal(2, Saved("n2").Priority);
            Assert.Equal("http", Saved("n1").AccessProtocol);
        }

        [Fact]
        public void UpdateBy_AnonymousObject_SetsMatchingProperties()
        {
            _nodes.UpdateBy(x => x.NodeName == "n2", new { Status = 2, AccessSecret = (string)"abc" });
            _db.SaveChanges();

            Assert.Equal(2, Saved("n2").Status);
            Assert.Equal("abc", Saved("n2").AccessSecret);
        }

        [Fact]
        public void UpdateBy_NamesAndValues_CanSetNull()
        {
            _nodes.UpdateBy(x => x.NodeName == "n1", new[] { "Host" }, new object[] { "x:1" });
            _nodes.UpdateBy(x => x.NodeName == "n1", new[] { "LastUpdateTime" }, new object[] { null });
            _db.SaveChanges();

            Assert.Equal("x:1", Saved("n1").Host);
            Assert.Null(Saved("n1").LastUpdateTime);
        }

        [Fact]
        public void DeleteBy_RemovesEveryMatch()
        {
            _nodes.DeleteBy(x => x.Priority > 3);
            _db.SaveChanges();

            Assert.Equal(new[] { "n1", "n2", "n3" }, _database.Query(db => db.ServerNodes.Select(x => x.NodeName).OrderBy(x => x).ToArray()));
        }

        [Fact]
        public void WherePager_AppliesFiltersOrderAndPaging()
        {
            var pager = new ListPager<ServerNodeEntity>(2, 2);
            pager.AddFilter(x => x.Priority != 5);

            _nodes.WherePager(pager, x => true, x => x.Priority, false);

            Assert.Equal(4, pager.Total);
            Assert.Equal(new[] { "n2", "n1" }, pager.Rows.Select(x => x.NodeName).ToArray());
        }

        [Fact]
        public void WherePager_CanSkipTheCount()
        {
            var pager = new ListPager<ServerNodeEntity>(1, 2) { Total = -1 };

            _nodes.WherePager(pager, x => x.Status == 1, x => x.NodeName, true, queryTotalCount: false);

            Assert.Equal(-1, pager.Total);
            Assert.Equal(new[] { "n1", "n3" }, pager.Rows.Select(x => x.NodeName).ToArray());
        }

        [Fact]
        public void QueryableWherePager_MatchesTheRepository()
        {
            var pager = _db.ServerNodes.WherePager(new ListPager<ServerNodeEntity>(1, 3), x => x.Status == 0, x => x.Priority);

            Assert.Equal(2, pager.Total);
            Assert.Equal(new[] { "n2", "n4" }, pager.Rows.Select(x => x.NodeName).ToArray());
        }

        [Fact]
        public void UnitOfWork_CommitSavesPendingChanges()
        {
            var unitOfWork = new UnitOfWork<SmDbContext>(_db);
            _nodes.UpdateBy(x => x.NodeName == "n1", new { Priority = 9 });

            Assert.True(unitOfWork.Commit() > 0);
            Assert.Equal(9, Saved("n1").Priority);
            Assert.Equal(0, unitOfWork.Commit());
        }
    }
}
