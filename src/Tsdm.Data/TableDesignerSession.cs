using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>SqlClient session that applies Table Designer saves in one transaction (DLG-008 §7 10, §9).</summary>
public sealed class SqlTableDesignerSession(SqlConnection connection) : ITableDesignerSession
{
    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task ExecuteInTransactionAsync(
        IReadOnlyList<string> batches,
        int? commandTimeoutSeconds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        try
        {
            foreach (var batch in batches)
            {
                await using var command = _connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = batch;
                if (commandTimeoutSeconds is { } timeout)
                    command.CommandTimeout = timeout;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or SqlException)
            {
                // The server already rolled the transaction back (e.g. a batch-aborting error).
            }

            throw;
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
