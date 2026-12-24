using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Oracle.EntityFrameworkCore.Storage.Internal;

#pragma warning disable EF1001 //The classes of the provider are the only place to do this

namespace Hos.ScheduleMaster.Core.EntityFramework
{
    /// <summary>
    /// Entity Framework does not ask the interceptors when it disposes a transaction, and the Oracle driver waits for ever if the connection hangs then
    /// </summary>
    public class OracleTransactionWithTimeout : OracleTransaction
    {
        private readonly DbTransaction _transaction;
        private readonly DbConnection _connection;
        private readonly DbContext _context;
        private readonly CallTimeoutInterceptor _limit;
        private bool _disposed;

        public OracleTransactionWithTimeout(IRelationalConnection connection, DbTransaction transaction, Guid transactionId, IDiagnosticsLogger<DbLoggerCategory.Database.Transaction> logger, bool transactionOwned, ISqlGenerationHelper sqlGenerationHelper, CallTimeoutInterceptor limit)
            : base(connection, transaction, transactionId, logger, transactionOwned, sqlGenerationHelper)
        {
            _transaction = transaction;
            _connection = connection.DbConnection;
            _context = connection.Context;
            _limit = limit;
        }

        public override void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (!CallTimeoutInterceptor.IsAbandoned(_connection))
            {
                try
                {
                    _limit.DisposeTransaction(_context, _transaction);
                }
                catch (TimeoutException)
                {
                }
            }
            //The transaction ends with the connection
            if (CallTimeoutInterceptor.IsAbandoned(_connection)) ClearTransaction();
            else base.Dispose();
        }

        public override ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    public class OracleTransactionFactoryWithTimeout : OracleTransactionFactory
    {
        public OracleTransactionFactoryWithTimeout(RelationalTransactionFactoryDependencies dependencies) : base(dependencies) { }

        public override RelationalTransaction Create(IRelationalConnection connection, DbTransaction transaction, Guid transactionId, IDiagnosticsLogger<DbLoggerCategory.Database.Transaction> logger, bool transactionOwned) =>
            new OracleTransactionWithTimeout(connection, transaction, transactionId, logger, transactionOwned, Dependencies.SqlGenerationHelper, ModelBuilderExtensions.OracleTimeout);
    }
}
