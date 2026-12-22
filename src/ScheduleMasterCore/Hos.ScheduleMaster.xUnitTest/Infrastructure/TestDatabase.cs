using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hos.ScheduleMaster.xUnitTest.Infrastructure
{
    /// <summary>
    /// SmDbContext on a SQLite in-memory database instead of the configured provider
    /// </summary>
    public class SqliteSmDbContext : SmDbContext
    {
        private readonly SqliteConnection _connection;

        public SqliteSmDbContext(SqliteConnection connection)
        {
            _connection = connection;
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite(_connection);
        }
    }

    /// <summary>
    /// An isolated in-memory database with the full schema and seed data.
    /// It lives as long as its connection, so every test gets an empty database of its own.
    /// </summary>
    public sealed class TestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection;

        static TestDatabase()
        {
            //The model builder reads the provider to pick column types; SQL Server leaves the defaults, which SQLite accepts
            ConfigurationCache.DbConnector ??= new DbConnector { Provider = DbProvider.SQLServer };
        }

        public TestDatabase()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            using var db = CreateContext();
            db.Database.EnsureCreated();
        }

        /// <summary>
        /// A new context on this database; use a fresh one to check what was really saved
        /// </summary>
        public SmDbContext CreateContext() => new SqliteSmDbContext(_connection);

        /// <summary>
        /// A service provider that resolves SmDbContext on this database, for code that uses ScopeDbContext
        /// </summary>
        public IServiceProvider CreateServiceProvider()
        {
            var services = new ServiceCollection();
            services.AddScoped<SmDbContext>(_ => CreateContext());
            return services.BuildServiceProvider();
        }

        /// <summary>
        /// Insert entities with a separate context so the context under test does not track them
        /// </summary>
        public void Seed(params object[] entities)
        {
            using var db = CreateContext();
            db.AddRange(entities);
            db.SaveChanges();
        }

        /// <summary>
        /// Run a query on a fresh context
        /// </summary>
        public T Query<T>(Func<SmDbContext, T> query)
        {
            using var db = CreateContext();
            return query(db);
        }

        public void Dispose() => _connection.Dispose();
    }
}
