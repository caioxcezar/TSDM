using System.Data;
using System.Data.Common;
using System.Runtime.ExceptionServices;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

public enum BatchOutcome { Succeeded, Failed, Canceled, TimedOut, ConnectionLost }

/// <summary>The outcome of a batch or script run. For a session that cannot be reused,
/// <paramref name="Database"/> is the database it last reported while its connection was open, or
/// null when the run did not report one. <paramref name="DatabaseUnknown"/> is true when the run may have changed the
/// database but the connection closed before the change could be confirmed (QE-003 §7). Both are
/// returned rather than published so a canceled run still reports them.</summary>
public sealed record BatchResult(BatchOutcome Outcome, bool CanReuseConnection,
    string? Database = null, bool DatabaseUnknown = false)
{
    public ClientStatistics? Statistics { get; init; }
}

public static class SqlBatchExecutor
{
    /// <summary>The server's "Changed database context to ..." message, sent after each <c>USE</c>.</summary>
    private const int ChangedDatabaseContext = 5701;

    /// <summary>The single column of the result set SQL Server returns for a showplan
    /// (<c>SET SHOWPLAN_XML</c> and <c>SET STATISTICS XML</c>; P2-001 §9).</summary>
    internal const string ShowplanColumn = "Microsoft SQL Server 2005 XML Showplan";

    /// <summary>Runs one verbatim batch on the caller's open, exclusively held connection.
    /// Events are delivered serially off the calling thread. The returned result describes
    /// the outcome and whether the same session can run another batch.</summary>
    public static Task<BatchResult> ExecuteAsync(SqlConnection connection, string sql,
        Action<BatchEvent> receive, CancellationToken cancellationToken = default,
        int? commandTimeoutSeconds = null) =>
        Task.Run(() => Execute(connection, sql, receive, cancellationToken, parseOnly: false, commandTimeoutSeconds));

    /// <summary>Runs one batch like <see cref="ExecuteAsync"/>, but publishes each showplan result set
    /// TSDM requested as <see cref="BatchEvent.Plan"/> events instead of columns and rows (P2-001 §7).
    /// <paramref name="planOnly"/> tells the cancel probe that the session compiles without executing.</summary>
    internal static Task<BatchResult> ExecuteCapturingPlansAsync(SqlConnection connection, string sql,
        Action<BatchEvent> receive, CancellationToken cancellationToken, int? commandTimeoutSeconds, bool planOnly) =>
        Task.Run(() => Execute(connection, sql, receive, cancellationToken, parseOnly: false, commandTimeoutSeconds,
            capturePlans: true, rowlessProbe: planOnly));

    internal static Task<BatchResult> ParseAsync(SqlConnection connection, string sql,
        Action<BatchEvent> receive, CancellationToken cancellationToken,
        int? commandTimeoutSeconds = null) =>
        Task.Run(() => Execute(connection, sql, receive, cancellationToken, parseOnly: true, commandTimeoutSeconds));

    private static async Task<BatchResult> Execute(SqlConnection connection, string sql,
        Action<BatchEvent> receive, CancellationToken cancellationToken, bool parseOnly,
        int? commandTimeoutSeconds, bool capturePlans = false, bool rowlessProbe = false)
    {
        rowlessProbe |= parseOnly;
        var sessionId = connection.ClientConnectionId;
        // A closed connection reports its initial catalog, not the session's last database, so a
        // batch that starts on a closed connection reports no database and sends nothing (QE-003 §7).
        bool startedOpen = connection.State == ConnectionState.Open;
        var initialDatabase = startedOpen ? connection.Database : null;
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (commandTimeoutSeconds.HasValue)
            command.CommandTimeout = Math.Max(0, commandTimeoutSeconds.Value);
        int statement = 0;
        bool success = true;
        var outcome = BatchOutcome.Succeeded;
        List<BatchEvent> readAhead = [];
        bool reading = false;
        ExceptionDispatchInfo? callbackFailure = null;
        // The database this batch last switched to while the connection was open. A closed
        // connection reports its initial catalog, so a change seen only after a drop is unknown.
        string? liveDatabase = initialDatabase;
        bool databaseUnknown = false;
        int confirmedDatabaseChanges = 0;

        void Publish(BatchEvent item)
        {
            callbackFailure?.Throw();
            if (cancellationToken.IsCancellationRequested) return;
            try { receive(item); }
            catch (Exception ex)
            {
                // SqlClient can swallow subscriber exceptions raised inside its callbacks.
                callbackFailure = ExceptionDispatchInfo.Capture(ex);
                throw;
            }
        }

        void Observe(BatchEvent item)
        {
            if (reading) readAhead.Add(item);
            else Publish(item);
        }

        void Report(SqlError error)
        {
            success &= error.Class < 11;
            if (error.Number == ChangedDatabaseContext)
            {
                confirmedDatabaseChanges++;
                if (connection.State == ConnectionState.Open)
                {
                    liveDatabase = connection.Database;
                    databaseUnknown = false;
                }
                else
                {
                    databaseUnknown = true;
                }
            }
            Observe(new BatchEvent.Diagnostic(error.Number, error.Class, error.State, error.LineNumber,
                string.IsNullOrEmpty(error.Procedure) ? null : error.Procedure, error.Message));
        }

        void OnInfo(object sender, SqlInfoMessageEventArgs args)
        {
            foreach (SqlError error in args.Errors) Report(error);
        }

        // The DONE token of a showplan result set reports its own row count, which is not a user
        // statement; it is the first count raised while that result set is read (P2-001 §7).
        int? planRows = null;
        command.StatementCompleted += (_, args) =>
        {
            if (planRows is { } rows && args.RecordCount == rows)
            {
                planRows = null;
                return;
            }
            Observe(new BatchEvent.RowCount(statement++, args.RecordCount));
        };
        connection.InfoMessage += OnInfo;
        try
        {
            // Cancellation must reach SqlClient while it waits for the reader or rows.
            using var cancelCommand = cancellationToken.Register(command.Cancel);
            cancellationToken.ThrowIfCancellationRequested();
            using var reader = command.ExecuteReader(CommandBehavior.SequentialAccess);
            int set = 0;
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.FieldCount == 0) continue;
                if (capturePlans && reader.FieldCount == 1 &&
                    string.Equals(reader.GetName(0), ShowplanColumn, StringComparison.Ordinal))
                {
                    ReadPlans(reader);
                    continue;
                }
                var schema = reader.GetColumnSchema();
                var columns = schema.Select(c => new ResultColumn(
                    c.ColumnName,
                    c.DataTypeName!,
                    c.AllowDBNull,
                    c.IsLong == true ? null : c.ColumnSize,
                    c.NumericPrecision,
                    c.NumericScale,
                    c.IsLong == true)).ToArray();
                var timeScales = schema.Select(c => SqlDisplayValue.TimeScale(c.NumericScale)).ToArray();
                // SqlClient qualifies built-in UDTs with the database and sys schema.
                var displayTypes = columns.Select(c => SqlDisplayValue.TypeName(c.SqlType)).ToArray();
                Publish(new BatchEvent.Columns(set, columns));
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Read can consume this SELECT's count and subsequent DML while finding EOF.
                    reading = true;
                    bool hasRow;
                    try
                    {
                        hasRow = reader.Read();
                        if (!hasRow) Publish(new BatchEvent.SetEnd(set));
                    }
                    finally
                    {
                        reading = false;
                        foreach (var item in readAhead) Publish(item);
                        readAhead.Clear();
                    }
                    if (!hasRow) break;
                    var cells = new string?[columns.Length];
                    for (int i = 0; i < cells.Length; i++)
                        cells[i] = SqlDisplayValue.Read(reader, i, displayTypes[i], timeScales[i]);
                    Publish(new BatchEvent.Row(set, cells));
                }
                set++;
                cancellationToken.ThrowIfCancellationRequested();
            } while (reader.NextResult());
        }
        catch (OperationCanceledException) when (callbackFailure is null && cancellationToken.IsCancellationRequested)
        {
            outcome = BatchOutcome.Canceled;
        }
        catch (SqlException ex) when (callbackFailure is null)
        {
            foreach (SqlError error in ex.Errors) Report(error);
            if (ex.Errors.Cast<SqlError>().Any(error => error.Number == -2))
                outcome = BatchOutcome.TimedOut;
            else if (connection.State != ConnectionState.Open || ex.Class >= 20)
                outcome = BatchOutcome.ConnectionLost;
            else
                outcome = BatchOutcome.Failed;
        }
        catch (InvalidOperationException) when (callbackFailure is null &&
            (cancellationToken.IsCancellationRequested || connection.State != ConnectionState.Open))
        {
            outcome = cancellationToken.IsCancellationRequested ? BatchOutcome.Canceled : BatchOutcome.ConnectionLost;
        }
        finally
        {
            connection.InfoMessage -= OnInfo;
        }
        callbackFailure?.Throw();
        if (cancellationToken.IsCancellationRequested) outcome = BatchOutcome.Canceled;
        if (!success && outcome == BatchOutcome.Succeeded) outcome = BatchOutcome.Failed;

        bool canReuse = outcome switch
        {
            BatchOutcome.Canceled or BatchOutcome.TimedOut =>
                await VerifySessionAsync(connection, sessionId, rowlessProbe).ConfigureAwait(false),
            BatchOutcome.ConnectionLost => false,
            _ => connection.State == ConnectionState.Open && connection.ClientConnectionId == sessionId
        };
        // An open connection reports its current database; read it before closing an unusable one.
        if (connection.State == ConnectionState.Open)
            liveDatabase = connection.Database;
        // A transport break can lose a USE response before it reaches SqlClient. When the session
        // is lost, the last change is confirmed only if the batch runs each USE in its text at most
        // once and every one of them was confirmed. Otherwise the session may have switched to a
        // database TSDM never saw.
        if (!canReuse && !parseOnly && startedOpen && LastDatabaseChangeUnconfirmed(sql, confirmedDatabaseChanges))
            databaseUnknown = true;
        if (!canReuse)
        {
            await connection.CloseAsync().ConfigureAwait(false);
            if (outcome is BatchOutcome.Succeeded or BatchOutcome.Failed) outcome = BatchOutcome.ConnectionLost;
        }
        if (databaseUnknown)
            Publish(new BatchEvent.DatabaseUnknown());
        else if (!string.IsNullOrEmpty(liveDatabase) &&
            !string.Equals(liveDatabase, initialDatabase, StringComparison.Ordinal))
            Publish(new BatchEvent.DatabaseChanged(liveDatabase));
        Publish(new BatchEvent.BatchEnd(outcome == BatchOutcome.Succeeded));
        // A reusable session reports its own database; a lost one needs the result to carry it.
        return new BatchResult(outcome, canReuse,
            canReuse || databaseUnknown || string.IsNullOrEmpty(liveDatabase) ? null : liveDatabase, databaseUnknown);

        // A showplan result set holds one XML document per row; it is not a user result set.
        void ReadPlans(SqlDataReader reader)
        {
            planRows = 0;
            try
            {
                ReadPlanRows(reader);
            }
            finally
            {
                planRows = null;
            }
        }

        void ReadPlanRows(SqlDataReader reader)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                reading = true;
                bool hasRow;
                try
                {
                    hasRow = reader.Read();
                }
                finally
                {
                    reading = false;
                    foreach (var item in readAhead) Publish(item);
                    readAhead.Clear();
                }
                if (!hasRow) break;
                planRows++;
                if (!reader.IsDBNull(0))
                    Publish(new BatchEvent.Plan(reader.GetString(0)));
            }
        }
    }

    /// <summary>True when a lost batch may have changed the database after its last confirmed
    /// change. A loop, dynamic SQL or a procedure call can send more notifications than the text
    /// has <c>USE</c> statements, so a matching count proves nothing for such a batch.</summary>
    private static bool LastDatabaseChangeUnconfirmed(string sql, int confirmedDatabaseChanges)
    {
        var (count, mayRunUnlisted) = SqlUseStatements.Analyze(sql);
        if (count == 0 && confirmedDatabaseChanges == 0)
            return false;
        return mayRunUnlisted || confirmedDatabaseChanges != count;
    }

    private static async Task<bool> VerifySessionAsync(SqlConnection connection, Guid sessionId, bool rowlessProbe)
    {
        if (connection.State != ConnectionState.Open || connection.ClientConnectionId != sessionId) return false;
        using var probe = connection.CreateCommand();
        probe.CommandText = "SELECT 1";
        probe.CommandTimeout = 5;
        // The connection-reuse probe is infrastructure, outside the user's measured script.
        var collecting = connection.StatisticsEnabled;
        if (collecting)
            connection.StatisticsEnabled = false;
        try
        {
            if (rowlessProbe)
            {
                // The same probe can be parsed (or only compiled) but will not return a row until cleanup.
                await probe.ExecuteNonQueryAsync().ConfigureAwait(false);
                return connection.ClientConnectionId == sessionId;
            }
            return await probe.ExecuteScalarAsync().ConfigureAwait(false) is 1
                && connection.ClientConnectionId == sessionId;
        }
        catch (SqlException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        finally
        {
            if (collecting)
                connection.StatisticsEnabled = true;
        }
    }
}
