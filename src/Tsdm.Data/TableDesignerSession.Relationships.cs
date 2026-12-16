using Tsdm.Core;

namespace Tsdm.Data;

public sealed partial class SqlTableDesignerSession
{
    public async Task<IReadOnlyList<TableDesignerRelationshipTable>> LoadRelationshipTablesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT s.name, t.name, c.name
            FROM sys.tables AS t
            JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            JOIN sys.columns AS c ON c.object_id = t.object_id
            WHERE t.is_ms_shipped = 0 AND c.is_hidden = 0
            ORDER BY s.name, t.name, c.column_id;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var tables = new Dictionary<(string Schema, string Name), List<string>>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var table = (reader.GetString(0), reader.GetString(1));
            if (!tables.TryGetValue(table, out var columns))
                tables.Add(table, columns = []);
            columns.Add(reader.GetString(2));
        }

        return tables.Select(entry => new TableDesignerRelationshipTable(
            entry.Key.Schema, entry.Key.Name, entry.Value)).ToArray();
    }
}
