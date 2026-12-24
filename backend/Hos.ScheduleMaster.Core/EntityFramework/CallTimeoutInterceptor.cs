using System.Collections;
using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hos.ScheduleMaster.Core.EntityFramework
{
    /// <summary>
    /// Makes sure that every database call ends. When a connection hangs, the MySQL driver applies its timeouts only to synchronous calls and the
    /// Oracle driver to none, so the task or loop that waits for the call would stand still until the program is restarted.
    /// All calls are therefore made with the synchronous methods on another thread, and given up when the driver does not end them in time.
    /// </summary>
    public class CallTimeoutInterceptor : DbCommandInterceptor, IDbConnectionInterceptor, IDbTransactionInterceptor
    {
        /// <summary>
        /// Longer than the timeouts that the drivers have by default: 15 seconds for a connection and 30 seconds for a command
        /// </summary>
        private const int MinSeconds = 40;

        /// <summary>
        /// Connections with a call that was given up, and their contexts. The driver may still be using them, and closing them may never end.
        /// </summary>
        private static readonly ConditionalWeakTable<object, object> _abandoned = new();

        private readonly TimeSpan? _limit;
        private readonly bool _limitRows;

        /// <param name="limitRows">Whether to limit reading each row too, for a driver that has no timeout for it</param>
        /// <param name="limit">By default the driver gets 10 seconds more than its own timeout, and at least 40 seconds</param>
        public CallTimeoutInterceptor(bool limitRows, TimeSpan? limit = null)
        {
            _limitRows = limitRows;
            _limit = limit;
        }

        /// <param name="driverTimeout">Seconds after which the driver should end the call; 0 is no limit, which only a connection string can ask for</param>
        private async Task<T> Limit<T>(DbContext context, DbConnection connection, Func<T> call, CancellationToken cancellationToken = default, int driverTimeout = 30)
        {
            var limit = _limit ?? (driverTimeout == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(Math.Max(MinSeconds, driverTimeout + 10)));
            cancellationToken.ThrowIfCancellationRequested();
            if (IsAbandoned(connection)) throw new TimeoutException("The database connection was given up because it did not answer.");
            var running = Task.Run(call, CancellationToken.None);
            try
            {
                return await running.WaitAsync(limit, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!running.IsCompleted)
            {
                _abandoned.AddOrUpdate(connection, true);
                if (context != null) _abandoned.AddOrUpdate(context, true);
                _ = running.ContinueWith(x =>
                {
                    _ = x.Exception;
                    try
                    {
                        connection.Dispose();
                    }
                    catch (Exception)
                    {
                        //It is broken anyway
                    }
                }, TaskScheduler.Default);
                if (ex is TimeoutException) throw new TimeoutException($"The database did not answer within {limit.TotalSeconds:0} seconds.");
                throw;
            }
        }

        /// <summary>
        /// Whether a call of this connection or context was given up
        /// </summary>
        public static bool IsAbandoned(object connectionOrContext) => connectionOrContext != null && _abandoned.TryGetValue(connectionOrContext, out _);

        private T LimitSync<T>(DbContext context, DbConnection connection, Func<T> call, int driverTimeout = 30) => Limit(context, connection, call, default, driverTimeout).GetAwaiter().GetResult();

        /// <summary>
        /// End a transaction, which waits for the database unless it was committed
        /// </summary>
        public void DisposeTransaction(DbContext context, DbTransaction transaction) => LimitSync(context, transaction.Connection, Do(transaction.Dispose));

        private DbDataReader Execute(DbContext context, DbCommand command)
        {
            var connection = command.Connection;
            int timeout = command.CommandTimeout;
            return new LimitedReader(command.ExecuteReader(), connection, _limitRows ? read => LimitSync(context, connection, read, timeout) : read => read());
        }

        #region Commands

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
            InterceptionResult<DbDataReader>.SuppressWithResult(LimitSync(eventData.Context, command.Connection, () => Execute(eventData.Context, command), command.CommandTimeout));

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            InterceptionResult<DbDataReader>.SuppressWithResult(await Limit(eventData.Context, command.Connection, () => Execute(eventData.Context, command), cancellationToken, command.CommandTimeout));

        public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result) =>
            InterceptionResult<object>.SuppressWithResult(LimitSync(eventData.Context, command.Connection, command.ExecuteScalar, command.CommandTimeout));

        public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default) =>
            InterceptionResult<object>.SuppressWithResult(await Limit(eventData.Context, command.Connection, command.ExecuteScalar, cancellationToken, command.CommandTimeout));

        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result) =>
            InterceptionResult<int>.SuppressWithResult(LimitSync(eventData.Context, command.Connection, command.ExecuteNonQuery, command.CommandTimeout));

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            InterceptionResult<int>.SuppressWithResult(await Limit(eventData.Context, command.Connection, command.ExecuteNonQuery, cancellationToken, command.CommandTimeout));

        #endregion

        #region Connections

        public InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        {
            LimitSync(eventData.Context, connection, Do(connection.Open), connection.ConnectionTimeout);
            return InterceptionResult.Suppress();
        }

        public async ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            await Limit(eventData.Context, connection, Do(connection.Open), cancellationToken, connection.ConnectionTimeout);
            return InterceptionResult.Suppress();
        }

        //An abandoned connection is closed when its last call ends; closing it now would wait for that call

        public InterceptionResult ConnectionClosing(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            IsAbandoned(connection) ? InterceptionResult.Suppress() : result;

        public ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            new(ConnectionClosing(connection, eventData, result));

        public InterceptionResult ConnectionDisposing(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            IsAbandoned(connection) ? InterceptionResult.Suppress() : result;

        public ValueTask<InterceptionResult> ConnectionDisposingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            new(ConnectionDisposing(connection, eventData, result));

        #endregion

        #region Transactions

        public InterceptionResult<DbTransaction> TransactionStarting(DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result) =>
            InterceptionResult<DbTransaction>.SuppressWithResult(LimitSync(eventData.Context, connection, () => connection.BeginTransaction(eventData.IsolationLevel)));

        public async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default) =>
            InterceptionResult<DbTransaction>.SuppressWithResult(await Limit(eventData.Context, connection, () => connection.BeginTransaction(eventData.IsolationLevel), cancellationToken));

        public InterceptionResult TransactionCommitting(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result)
        {
            LimitSync(eventData.Context, transaction.Connection, Do(transaction.Commit));
            return InterceptionResult.Suppress();
        }

        public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            await Limit(eventData.Context, transaction.Connection, Do(transaction.Commit), cancellationToken);
            return InterceptionResult.Suppress();
        }

        public InterceptionResult TransactionRollingBack(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result)
        {
            LimitSync(eventData.Context, transaction.Connection, Do(transaction.Rollback));
            return InterceptionResult.Suppress();
        }

        public async ValueTask<InterceptionResult> TransactionRollingBackAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            await Limit(eventData.Context, transaction.Connection, Do(transaction.Rollback), cancellationToken);
            return InterceptionResult.Suppress();
        }

        #endregion

        private static Func<bool> Do(Action action) => () => { action(); return true; };

        /// <summary>
        /// Passes everything on to the reader of the driver, except the asynchronous methods: those of the base class call the synchronous ones
        /// </summary>
        private sealed class LimitedReader : DbDataReader
        {
            private readonly DbDataReader _reader;
            private readonly DbConnection _connection;
            private readonly Func<Func<bool>, bool> _limit;

            public LimitedReader(DbDataReader reader, DbConnection connection, Func<Func<bool>, bool> limit)
            {
                _reader = reader;
                _connection = connection;
                _limit = limit;
            }

            public override bool Read() => _limit(_reader.Read);
            public override bool NextResult() => _limit(_reader.NextResult);
            
            public override void Close()
            {
                //It ends with the connection then
                if (!IsAbandoned(_connection)) _limit(Do(_reader.Close));
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !IsAbandoned(_connection)) _limit(Do(_reader.Dispose));
            }

            public override object this[int ordinal] => _reader[ordinal];
            public override object this[string name] => _reader[name];
            public override int Depth => _reader.Depth;
            public override int FieldCount => _reader.FieldCount;
            public override int VisibleFieldCount => _reader.VisibleFieldCount;
            public override bool HasRows => _reader.HasRows;
            public override bool IsClosed => _reader.IsClosed;
            public override int RecordsAffected => _reader.RecordsAffected;
            public override bool GetBoolean(int ordinal) => _reader.GetBoolean(ordinal);
            public override byte GetByte(int ordinal) => _reader.GetByte(ordinal);
            public override long GetBytes(int ordinal, long dataOffset, byte[] buffer, int bufferOffset, int length) => _reader.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);
            public override char GetChar(int ordinal) => _reader.GetChar(ordinal);
            public override long GetChars(int ordinal, long dataOffset, char[] buffer, int bufferOffset, int length) => _reader.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);
            public override string GetDataTypeName(int ordinal) => _reader.GetDataTypeName(ordinal);
            public override DateTime GetDateTime(int ordinal) => _reader.GetDateTime(ordinal);
            public override decimal GetDecimal(int ordinal) => _reader.GetDecimal(ordinal);
            public override double GetDouble(int ordinal) => _reader.GetDouble(ordinal);
            public override IEnumerator GetEnumerator() => _reader.GetEnumerator();
            public override Type GetFieldType(int ordinal) => _reader.GetFieldType(ordinal);
            public override T GetFieldValue<T>(int ordinal) => _reader.GetFieldValue<T>(ordinal);
            public override float GetFloat(int ordinal) => _reader.GetFloat(ordinal);
            public override Guid GetGuid(int ordinal) => _reader.GetGuid(ordinal);
            public override short GetInt16(int ordinal) => _reader.GetInt16(ordinal);
            public override int GetInt32(int ordinal) => _reader.GetInt32(ordinal);
            public override long GetInt64(int ordinal) => _reader.GetInt64(ordinal);
            public override string GetName(int ordinal) => _reader.GetName(ordinal);
            public override int GetOrdinal(string name) => _reader.GetOrdinal(name);
            public override DataTable GetSchemaTable() => _reader.GetSchemaTable();
            public override string GetString(int ordinal) => _reader.GetString(ordinal);
            public override object GetValue(int ordinal) => _reader.GetValue(ordinal);
            public override int GetValues(object[] values) => _reader.GetValues(values);
            public override bool IsDBNull(int ordinal) => _reader.IsDBNull(ordinal);
        }
    }
}
