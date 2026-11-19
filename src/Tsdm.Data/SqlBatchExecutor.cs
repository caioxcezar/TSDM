using System.Data;
using System.Data.Common;
using System.Runtime.ExceptionServices;
using Microsoft.Data.SqlClient;

namespace Tsdm.Data;

public static class SqlBatchExecutor
{
    /// <summary>Runs one verbatim batch on the caller's open, exclusively held connection.
    /// Events are delivered serially on a worker thread. Returning from the callback allows
    /// reading to continue. A server failure is reported through diagnostics and BatchEnd.</summary>
    public static Task ExecuteAsync(SqlConnection connection, string sql, Action<BatchEvent> receive) =>
        Task.Run(() => Execute(connection, sql, receive));

    private static void Execute(SqlConnection connection, string sql, Action<BatchEvent> receive)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        int statement = 0;
        bool success = true;
        List<BatchEvent> readAhead = [];
        bool reading = false;
        ExceptionDispatchInfo? callbackFailure = null;

        void Publish(BatchEvent item)
        {
            callbackFailure?.Throw();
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
            Observe(new BatchEvent.Diagnostic(error.Number, error.Class, error.State, error.LineNumber,
                string.IsNullOrEmpty(error.Procedure) ? null : error.Procedure, error.Message));
        }

        void OnInfo(object sender, SqlInfoMessageEventArgs args)
        {
            foreach (SqlError error in args.Errors) Report(error);
        }

        command.StatementCompleted += (_, args) => Observe(new BatchEvent.RowCount(statement++, args.RecordCount));
        connection.InfoMessage += OnInfo;
        try
        {
            using var reader = command.ExecuteReader(CommandBehavior.SequentialAccess);
            int set = 0;
            do
            {
                if (reader.FieldCount == 0) continue;
                var columns = reader.GetColumnSchema().Select(c =>
                    new ResultColumn(c.ColumnName, c.DataTypeName!, c.AllowDBNull)).ToArray();
                // SqlClient qualifies built-in UDTs with the database and sys schema.
                var displayTypes = columns.Select(c => SqlDisplayValue.TypeName(c.SqlType)).ToArray();
                Publish(new BatchEvent.Columns(set, columns));
                while (true)
                {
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
                        cells[i] = SqlDisplayValue.Read(reader, i, displayTypes[i]);
                    Publish(new BatchEvent.Row(set, cells));
                }
                set++;
            } while (reader.NextResult());
        }
        catch (SqlException ex) when (callbackFailure is null)
        {
            foreach (SqlError error in ex.Errors) Report(error);
            success = false;
        }
        finally
        {
            connection.InfoMessage -= OnInfo;
        }
        Publish(new BatchEvent.BatchEnd(success));
    }
}
