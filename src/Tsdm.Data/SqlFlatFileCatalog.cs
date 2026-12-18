using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

internal sealed class SqlFlatFileCatalog(
    string database, Func<CancellationToken, Task<SqlConnection>> openConnection) : IFlatFileCatalog
{
    public async Task<IReadOnlyList<string>> ReadSchemasAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sys.schemas ORDER BY name;";
        var schemas = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            schemas.Add(reader.GetString(0));

        return schemas;
    }

    public async Task<bool> IsTableNameAvailableAsync(string schema, string table, CancellationToken cancellationToken)
    {
        if (!FlatFileImport.IsValidTableName(table) || !FlatFileImport.IsValidTableName(schema))
            return false;

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT CONVERT(bit, CASE
                WHEN SCHEMA_ID(@schema) IS NULL OR EXISTS (
                    SELECT 1 FROM sys.tables WHERE schema_id = SCHEMA_ID(@schema) AND name = @table
                ) THEN 0 ELSE 1 END);
            """;
        command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = schema;
        command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = table;
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = await openConnection(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!string.Equals(database, connection.Database, StringComparison.Ordinal))
                await connection.ChangeDatabaseAsync(database, cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
