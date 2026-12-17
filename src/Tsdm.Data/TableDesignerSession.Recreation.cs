using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

public sealed partial class SqlTableDesignerSession
{
    private const string RecreationSourceQuery = """
        DECLARE @tableId int = OBJECT_ID(QUOTENAME(@schema) + N'.' + QUOTENAME(@table));

        SELECT CASE
                WHEN EXISTS (SELECT 1 FROM sys.indexes AS i
                    JOIN sys.data_spaces AS ds ON ds.data_space_id = i.data_space_id
                    WHERE i.object_id = @tableId AND ds.type = 'PS') THEN 1
                WHEN EXISTS (SELECT 1 FROM sys.indexes AS i
                    WHERE i.object_id = @tableId AND i.type NOT IN (0, 1, 2)) THEN 2
                WHEN EXISTS (SELECT 1 FROM sys.fulltext_indexes AS fi WHERE fi.object_id = @tableId) THEN 3
                WHEN t.is_tracked_by_cdc = 1
                    OR EXISTS (SELECT 1 FROM sys.change_tracking_tables AS ct WHERE ct.object_id = @tableId) THEN 4
                WHEN t.is_replicated = 1 OR t.is_merge_published = 1 THEN 5
                WHEN EXISTS (SELECT 1 FROM sys.triggers AS tr
                    LEFT JOIN sys.sql_modules AS m ON m.object_id = tr.object_id
                    WHERE tr.parent_id = @tableId AND (tr.type <> 'TR' OR m.definition IS NULL)) THEN 6
                WHEN EXISTS (SELECT 1 FROM sys.columns AS c WHERE c.object_id = @tableId
                    AND (c.rule_object_id <> 0 OR (c.default_object_id <> 0 AND NOT EXISTS (
                        SELECT 1 FROM sys.default_constraints AS dc WHERE dc.object_id = c.default_object_id)))) THEN 7
                WHEN EXISTS (SELECT 1 FROM sys.sql_expression_dependencies AS d
                    WHERE d.referenced_id = @tableId AND d.is_schema_bound_reference = 1
                    AND NOT EXISTS (SELECT 1 FROM sys.objects AS o WHERE o.object_id = d.referencing_id
                        AND (o.object_id = @tableId OR o.parent_object_id = @tableId))) THEN 8
                ELSE 0 END,
            ds.name, p.data_compression_desc, t.lock_escalation_desc
        FROM sys.tables AS t
        JOIN sys.indexes AS hi ON hi.object_id = t.object_id AND hi.index_id IN (0, 1)
        LEFT JOIN sys.data_spaces AS ds ON ds.data_space_id = hi.data_space_id
        LEFT JOIN sys.partitions AS p ON p.object_id = t.object_id AND p.index_id = hi.index_id AND p.partition_number = 1
        WHERE t.object_id = @tableId;

        SELECT i.index_id, i.name, i.is_primary_key, i.is_unique_constraint, i.is_unique,
            CONVERT(bit, CASE WHEN i.type = 1 THEN 1 ELSE 0 END), i.filter_definition, CONVERT(int, i.fill_factor),
            i.is_padded, i.ignore_dup_key, i.allow_row_locks, i.allow_page_locks, i.is_disabled,
            ds.name, p.data_compression_desc, COALESCE(st.no_recompute, CONVERT(bit, 0))
        FROM sys.indexes AS i
        LEFT JOIN sys.stats AS st ON st.object_id = i.object_id AND st.stats_id = i.index_id
        LEFT JOIN sys.data_spaces AS ds ON ds.data_space_id = i.data_space_id
        LEFT JOIN sys.partitions AS p ON p.object_id = i.object_id AND p.index_id = i.index_id AND p.partition_number = 1
        WHERE i.object_id = @tableId AND i.type IN (1, 2) AND i.is_hypothetical = 0
        ORDER BY i.index_id;

        SELECT ic.index_id, c.name, ic.is_descending_key, ic.is_included_column
        FROM sys.index_columns AS ic
        JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE ic.object_id = @tableId AND (ic.key_ordinal > 0 OR ic.is_included_column = 1)
        ORDER BY ic.index_id, ic.is_included_column, ic.key_ordinal, ic.index_column_id;

        SELECT cc.name, cc.definition, cc.is_disabled, cc.is_not_trusted, cc.is_not_for_replication
        FROM sys.check_constraints AS cc
        WHERE cc.parent_object_id = @tableId
        ORDER BY cc.object_id;

        SELECT fk.object_id, fk.name, OBJECT_SCHEMA_NAME(fk.parent_object_id), OBJECT_NAME(fk.parent_object_id),
            OBJECT_SCHEMA_NAME(fk.referenced_object_id), OBJECT_NAME(fk.referenced_object_id),
            fk.delete_referential_action_desc, fk.update_referential_action_desc,
            fk.is_disabled, fk.is_not_trusted, fk.is_not_for_replication
        FROM sys.foreign_keys AS fk
        WHERE fk.parent_object_id = @tableId OR fk.referenced_object_id = @tableId
        ORDER BY fk.object_id;

        SELECT fkc.constraint_object_id, pc.name, rc.name
        FROM sys.foreign_key_columns AS fkc
        JOIN sys.columns AS pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
        JOIN sys.columns AS rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
        WHERE fkc.parent_object_id = @tableId OR fkc.referenced_object_id = @tableId
        ORDER BY fkc.constraint_object_id, fkc.constraint_column_id;

        SELECT tr.object_id, tr.name, m.definition, tr.is_disabled, m.uses_ansi_nulls, m.uses_quoted_identifier
        FROM sys.triggers AS tr
        JOIN sys.sql_modules AS m ON m.object_id = tr.object_id
        WHERE tr.parent_id = @tableId AND tr.type = 'TR'
        ORDER BY tr.object_id;

        SELECT te.object_id, CASE WHEN te.is_first = 1 THEN N'First' ELSE N'Last' END, te.type_desc
        FROM sys.trigger_events AS te
        JOIN sys.triggers AS tr ON tr.object_id = te.object_id
        WHERE tr.parent_id = @tableId AND (te.is_first = 1 OR te.is_last = 1)
        ORDER BY te.object_id, te.type;

        SELECT p.state_desc, p.permission_name, dp.name, c.name
        FROM sys.database_permissions AS p
        JOIN sys.database_principals AS dp ON dp.principal_id = p.grantee_principal_id
        LEFT JOIN sys.columns AS c ON p.minor_id <> 0 AND c.object_id = p.major_id AND c.column_id = p.minor_id
        WHERE p.class = 1 AND p.major_id = @tableId
        ORDER BY p.minor_id, dp.name, p.permission_name;

        SELECT OBJECT_SCHEMA_NAME(COALESCE(NULLIF(o.parent_object_id, 0), o.object_id)),
            OBJECT_NAME(COALESCE(NULLIF(o.parent_object_id, 0), o.object_id)),
            ep.name, TRY_CONVERT(nvarchar(4000), ep.value),
            CASE WHEN ep.major_id = @tableId AND ep.minor_id <> 0 THEN N'COLUMN'
                WHEN ep.major_id = @tableId THEN NULL
                WHEN o.type = 'TR' THEN N'TRIGGER' ELSE N'CONSTRAINT' END,
            CASE WHEN ep.major_id = @tableId THEN c.name ELSE o.name END
        FROM sys.extended_properties AS ep
        JOIN sys.objects AS o ON o.object_id = ep.major_id
        LEFT JOIN sys.columns AS c ON ep.minor_id <> 0 AND c.object_id = ep.major_id AND c.column_id = ep.minor_id
        WHERE ep.class = 1 AND (ep.major_id = @tableId
            OR (o.parent_object_id = @tableId AND o.type IN ('C', 'F', 'PK', 'UQ', 'TR'))
            OR (o.type = 'F' AND EXISTS (SELECT 1 FROM sys.foreign_keys AS fk
                WHERE fk.object_id = o.object_id AND fk.referenced_object_id = @tableId)))
        UNION ALL
        SELECT @schema, @table, ep.name, TRY_CONVERT(nvarchar(4000), ep.value), N'INDEX', i.name
        FROM sys.extended_properties AS ep
        JOIN sys.indexes AS i ON i.object_id = ep.major_id AND i.index_id = ep.minor_id
        WHERE ep.class = 7 AND ep.major_id = @tableId;
        """;

    public async Task<TableDesignerRecreationSource?> LoadRecreationSourceAsync(
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = RecreationSourceQuery;
        command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = schemaName;
        command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = tableName;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        var blocker = (TableDesignerRecreationBlocker)reader.GetInt32(0);
        var dataSpace = Optional(reader, 1);
        var compression = Optional(reader, 2) ?? TableDesignerRecreationSource.NoCompression;
        var lockEscalation = Optional(reader, 3) ?? TableDesignerRecreationSource.DefaultLockEscalation;

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var indexes = new List<(int Id, TableDesignerIndexDefinition Index)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            indexes.Add((reader.GetInt32(0), new(reader.GetString(1), [], reader.GetBoolean(2), reader.GetBoolean(3),
                reader.GetBoolean(4), reader.GetBoolean(5), Optional(reader, 6), reader.GetInt32(7),
                reader.GetBoolean(8), reader.GetBoolean(9), reader.GetBoolean(10), reader.GetBoolean(11),
                reader.GetBoolean(12), Optional(reader, 13), Optional(reader, 14) ?? TableDesignerRecreationSource.NoCompression, reader.GetBoolean(15))));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var indexColumns = new List<(int Id, TableDesignerIndexColumn Column)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            indexColumns.Add((reader.GetInt32(0), new(reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3))));

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var checks = new List<TableDesignerCheckConstraint>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            checks.Add(new(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3),
                reader.GetBoolean(4)));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var keys = new List<(int Id, TableDesignerForeignKey Key)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            keys.Add((reader.GetInt32(0), new(reader.GetString(1), reader.GetString(2), reader.GetString(3), [],
                reader.GetString(4), reader.GetString(5), [], reader.GetString(6), reader.GetString(7),
                reader.GetBoolean(8), reader.GetBoolean(9), reader.GetBoolean(10))));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var keyColumns = new List<(int Id, string Column, string Referenced)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            keyColumns.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var triggers = new List<(int Id, TableDesignerTrigger Trigger)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            triggers.Add((reader.GetInt32(0), new(reader.GetString(1), reader.GetString(2), reader.GetBoolean(3),
                reader.GetBoolean(4), reader.GetBoolean(5))));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var orders = new List<(int Id, TableDesignerTriggerOrder Order)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            orders.Add((reader.GetInt32(0), new(reader.GetString(1), reader.GetString(2))));

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var permissions = new List<TableDesignerPermission>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            permissions.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), Optional(reader, 3)));

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var properties = new List<TableDesignerExtendedProperty>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            properties.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), Optional(reader, 3),
                Optional(reader, 4), Optional(reader, 5)));
        }

        return new(blocker, dataSpace, compression, lockEscalation,
            indexes.Select(index => index.Index with
            {
                Columns = indexColumns.Where(column => column.Id == index.Id).Select(column => column.Column).ToArray()
            }).ToArray(),
            checks,
            keys.Select(key => key.Key with
            {
                Columns = keyColumns.Where(column => column.Id == key.Id).Select(column => column.Column).ToArray(),
                ReferencedColumns = keyColumns.Where(column => column.Id == key.Id).Select(column => column.Referenced).ToArray()
            }).ToArray(),
            triggers.Select(trigger => trigger.Trigger with
            {
                Orders = orders.Where(order => order.Id == trigger.Id).Select(order => order.Order).ToArray()
            }).ToArray(),
            permissions,
            properties);
    }

    private static string? Optional(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
