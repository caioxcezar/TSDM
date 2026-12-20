using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

public sealed partial class ObjectExplorerSession
{
    private const string SearchDatabasesSql = """
        SELECT name FROM sys.databases
        WHERE state = 0 AND HAS_DBACCESS(name) = 1
        ORDER BY name;
        """;

    private const string SearchObjectsSql = """
        SELECT o.name, SCHEMA_NAME(o.schema_id), RTRIM(o.type), o.type_desc,
               o.object_id, o.is_ms_shipped, CAST(NULL AS sysname), CAST(NULL AS varchar(5)), DB_NAME()
        FROM sys.all_objects AS o
        WHERE o.name LIKE @pattern ESCAPE N'\'
        UNION ALL
        SELECT i.name, SCHEMA_NAME(o.schema_id), 'INDEX', o.type_desc,
               o.object_id, o.is_ms_shipped, o.name, RTRIM(o.type), DB_NAME()
        FROM sys.indexes AS i
        JOIN sys.all_objects AS o ON o.object_id = i.object_id
        WHERE i.name LIKE @pattern ESCAPE N'\' AND i.is_hypothetical = 0
        ORDER BY 1;
        """;

    public async Task SearchDetailsAsync(
        string? databaseName,
        string pattern,
        Action<ObjectExplorerSearchResult> onResult,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(onResult);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        var initialDatabase = connection.Database;
        try
        {
            IReadOnlyList<string> databases;
            if (databaseName != null)
            {
                databases = [databaseName];
            }
            else
            {
                await using var list = connection.CreateCommand();
                list.CommandText = SearchDatabasesSql;
                databases = await ReadCatalogEntriesAsync(list, reader => reader.GetString(0), Profile.Server, cancellationToken)
                    .ConfigureAwait(false);
            }

            var sqlPattern = pattern.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("[", "\\[", StringComparison.Ordinal);
            foreach (var database in databases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var command = connection.CreateCommand();
                // Reuse this connection across databases, explicitly setting context on every query.
                command.CommandText = $"USE {QuoteIdentifier(database)};\n{SearchObjectsSql}";
                command.Parameters.Add("@pattern", SqlDbType.NVarChar, -1).Value = sqlPattern;
                try
                {
                    await ReadCatalogEntriesAsync(command, ReadSearchResult, database, cancellationToken, onResult)
                        .ConfigureAwait(false);
                }
                catch (SqlException ex) when (databaseName == null && ex.Number is 911 or 916 or 924 or 926 or 927 or 942 or 4060)
                {
                    // A database can become unavailable after the server-scope enumeration.
                }
            }
        }
        finally
        {
            await RestoreDatabaseContextAsync(connection, initialDatabase).ConfigureAwait(false);
        }
    }

    private static ObjectExplorerSearchResult ReadSearchResult(SqlDataReader reader) => new(
        reader.GetString(0),
        reader.IsDBNull(1) ? null : reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetInt32(4),
        reader.GetBoolean(5),
        reader.IsDBNull(6) ? null : reader.GetString(6),
        reader.IsDBNull(7) ? null : reader.GetString(7),
        reader.GetString(8));
}
