using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

public static class OperationErrors
{
    /// <summary>Captures provider diagnostics in display order without exposing provider types to the view.</summary>
    public static IReadOnlyList<OperationError> Capture(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var entries = new List<OperationError>();
        Add(exception, 0, entries);
        return entries;
    }

    private static void Add(Exception exception, int depth, List<OperationError> entries)
    {
        if (exception is PasswordChangeRequiredException { InnerException: SqlException provider })
        {
            Add(provider, depth, entries);
            return;
        }
        if (exception is SqlException sql && sql.Errors.Count > 0)
        {
            foreach (SqlError error in sql.Errors)
            {
                entries.Add(new OperationError(error.Message, depth,
                    new ServerError(error.Number, error.Class, error.State, error.Procedure, error.LineNumber),
                    error == sql.Errors[0] ? sql.StackTrace : null));
            }
        }
        else
        {
            entries.Add(new OperationError(exception.Message, depth, StackTrace: exception.StackTrace));
        }

        if (exception is AggregateException aggregate)
        {
            foreach (var child in aggregate.InnerExceptions)
                Add(child, depth + 1, entries);
        }
        else if (exception.InnerException is { } inner)
        {
            Add(inner, depth + 1, entries);
        }
    }
}
