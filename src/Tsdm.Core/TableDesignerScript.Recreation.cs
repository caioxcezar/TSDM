using System.Globalization;
using System.Text;

namespace Tsdm.Core;

public static partial class TableDesignerScript
{
    /// <summary>Plans the rebuild of an existing table whose edits cannot be made in place (DLG-008 §7 Save 3, §9
    /// Re-creation). The new table keeps the current column names so that the recreated keys, indexes, constraints,
    /// triggers, permissions and extended properties apply unchanged; renames and description edits follow.</summary>
    public static IReadOnlyList<string> PlanRecreation(TableDesignerModel model, TableDesignerRecreationSource source)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(source);
        if (source.Blocker != TableDesignerRecreationBlocker.None)
            throw new InvalidOperationException($"The table cannot be re-created: {source.Blocker}.");
        var baseline = model.Baseline ?? throw new InvalidOperationException("Missing table designer baseline.");

        var draft = model.DefinedColumns.Where(row => row.ColumnName.Length > 0).ToArray();
        var retained = draft.Where(baseline.Columns.ContainsKey).ToArray();
        var currentNames = retained.Select(row => baseline.Columns[row].Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var deleted = baseline.ColumnOrder.Where(row => !retained.Contains(row))
            .Select(row => baseline.Columns[row].Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var columnNames = draft.ToDictionary(row => row, row => baseline.Columns.TryGetValue(row, out var original)
            ? original.Name
            : currentNames.Contains(row.ColumnName) ? TemporaryColumnName() : row.ColumnName);

        var table = QualifiedName(model);
        var temporaryName = TableDesignerRecreationSource.TemporaryTablePrefix + model.TableName;
        var temporary = $"{Identifier(model.SchemaName)}.{Identifier(temporaryName)}";
        var foreignKeys = source.ForeignKeys ?? [];
        var referencing = foreignKeys.Where(key => !IsTable(model, key.ParentSchema, key.ParentTable)).ToArray();
        var batches = new List<string>();

        foreach (var key in referencing)
            batches.Add($"ALTER TABLE {TableName(key.ParentSchema, key.ParentTable)} DROP CONSTRAINT {Identifier(key.Name)}\n");
        foreach (var row in baseline.ColumnOrder)
        {
            if (baseline.Columns[row].DefaultConstraint is { } constraint)
                batches.Add($"ALTER TABLE {table} DROP CONSTRAINT {Identifier(constraint)}\n");
        }

        batches.Add(CreateTemporaryTable(model, source, temporary, draft, columnNames));
        if (!string.Equals(source.LockEscalation, TableDesignerRecreationSource.DefaultLockEscalation, StringComparison.OrdinalIgnoreCase))
            batches.Add($"ALTER TABLE {temporary} SET (LOCK_ESCALATION = {source.LockEscalation})\n");
        if (CopyData(table, temporary, retained, columnNames) is { } copy)
            batches.Add(copy);
        batches.Add($"DROP TABLE {table}\n");
        batches.Add($"EXECUTE sys.sp_rename {UnicodeLiteral($"{DelimitedIdentifier(model.SchemaName)}.{DelimitedIdentifier(temporaryName)}")}, " +
            $"{UnicodeLiteral(model.TableName)}, N'OBJECT'\n");

        var recreated = new HashSet<string>(StringComparer.Ordinal);
        AddIndexes(model, source, draft, columnNames, deleted, recreated, batches);
        foreach (var check in source.CheckConstraints ?? [])
        {
            batches.Add($"ALTER TABLE {table} WITH {(check.IsNotTrusted ? "NOCHECK" : "CHECK")} ADD CONSTRAINT " +
                $"{Identifier(check.Name)} CHECK{(check.IsNotForReplication ? " NOT FOR REPLICATION" : "")} {check.Definition}\n");
            if (check.IsDisabled)
                batches.Add($"ALTER TABLE {table} NOCHECK CONSTRAINT {Identifier(check.Name)}\n");
            recreated.Add(check.Name);
        }

        foreach (var key in foreignKeys.Except(referencing).Concat(referencing))
        {
            var removed = IsTable(model, key.ParentSchema, key.ParentTable) && key.Columns.Any(deleted.Contains) ||
                IsTable(model, key.ReferencedSchema, key.ReferencedTable) && key.ReferencedColumns.Any(deleted.Contains);
            if (removed)
                continue;
            batches.Add(AddForeignKey(key));
            if (key.IsDisabled)
                batches.Add($"ALTER TABLE {TableName(key.ParentSchema, key.ParentTable)} NOCHECK CONSTRAINT {Identifier(key.Name)}\n");
            recreated.Add(key.Name);
        }

        AddTriggers(model, source, recreated, batches);
        foreach (var permission in source.Permissions ?? [])
        {
            if (permission.Column is { } column && deleted.Contains(column))
                continue;
            var withGrant = permission.State == "GRANT_WITH_GRANT_OPTION";
            var columns = permission.Column is { } name ? $" ({Identifier(name)})" : "";
            batches.Add($"{(withGrant ? "GRANT" : permission.State)} {permission.Permission} ON {table}{columns} " +
                $"TO {Identifier(permission.Grantee)}{(withGrant ? " WITH GRANT OPTION" : "")}\n");
        }

        foreach (var property in source.ExtendedProperties ?? [])
        {
            var kept = property.Level2Type switch
            {
                null => true,
                "COLUMN" => !deleted.Contains(property.Level2Name ?? ""),
                _ => recreated.Contains(property.Level2Name ?? "")
            };
            if (kept)
                batches.Add(AddExtendedProperty(property));
        }

        AddRenames(model, draft.Select(row => (columnNames[row], row.ColumnName)).ToArray(), columnNames.Values, batches);
        AddDescriptionChanges(model, draft, baseline, batches);
        return batches;
    }

    private static string CreateTemporaryTable(TableDesignerModel model, TableDesignerRecreationSource source,
        string temporary, TableDesignerColumn[] draft, Dictionary<TableDesignerColumn, string> columnNames)
    {
        var baseline = model.Baseline!;
        var sb = new StringBuilder("CREATE TABLE ").Append(temporary).Append("\n\t(\n");
        for (var i = 0; i < draft.Length; i++)
        {
            var row = draft[i];
            baseline.Columns.TryGetValue(row, out var original);
            var constraint = original is { DefaultConstraint: { } name } && original.DefaultValue == row.DefaultValue
                ? name : null;
            sb.Append('\t').Append(ColumnDefinitionWithDefault(row, constraint, columnNames[row]))
                .Append(i < draft.Length - 1 ? ",\n" : "\n");
        }

        sb.Append("\t)  ON ").Append(DelimitedIdentifier(source.DataSpace ?? DefaultFilegroup));
        if (!string.Equals(source.Compression, TableDesignerRecreationSource.NoCompression, StringComparison.OrdinalIgnoreCase))
            sb.Append("\n\t WITH (DATA_COMPRESSION = ").Append(source.Compression).Append(')');
        return sb.Append('\n').ToString();
    }

    private static string? CopyData(string table, string temporary, TableDesignerColumn[] retained,
        Dictionary<TableDesignerColumn, string> columnNames)
    {
        var copied = retained.Where(row => !row.IsComputed && !IsRowVersion(row)).ToArray();
        if (copied.Length == 0)
            return null;

        var columns = string.Join(", ", copied.Select(row => Identifier(columnNames[row])));
        var insert = $"INSERT INTO {temporary} ({columns})\n\tSELECT {columns} FROM {table} WITH (HOLDLOCK TABLOCKX)\n";
        return copied.Any(row => row.IsIdentity)
            ? $"SET IDENTITY_INSERT {temporary} ON\n{insert}SET IDENTITY_INSERT {temporary} OFF\n"
            : insert;
    }

    private static bool IsRowVersion(TableDesignerColumn row) =>
        row.DataType.Equals("timestamp", StringComparison.OrdinalIgnoreCase) ||
        row.DataType.Equals("rowversion", StringComparison.OrdinalIgnoreCase);

    private static void AddIndexes(TableDesignerModel model, TableDesignerRecreationSource source,
        TableDesignerColumn[] draft, Dictionary<TableDesignerColumn, string> columnNames, HashSet<string> deleted,
        HashSet<string> recreated, List<string> batches)
    {
        var keyChanged = model.Baseline!.PrimaryKeyChanged;
        var indexes = (source.Indexes ?? [])
            .Where(index => !(index.IsPrimaryKey && keyChanged) && !index.Columns.Any(column => deleted.Contains(column.Name)))
            .ToList();
        if (keyChanged && model.PrimaryKeyColumns.Count > 0)
        {
            var clustered = !indexes.Any(index => index.IsClustered);
            indexes.Add(new(PrimaryKeyConstraintName(model.TableName),
                model.PrimaryKeyColumns.Where(draft.Contains).Select(row => new TableDesignerIndexColumn(columnNames[row])).ToArray(),
                IsPrimaryKey: true, IsUnique: true, IsClustered: clustered, DataSpace: source.DataSpace));
        }

        foreach (var index in indexes.OrderByDescending(index => index.IsClustered))
        {
            batches.Add(CreateIndex(model, index));
            if (index.IsDisabled)
                batches.Add($"ALTER INDEX {Identifier(index.Name)} ON {QualifiedName(model)} DISABLE\n");
            recreated.Add(index.Name);
        }
    }

    private static string CreateIndex(TableDesignerModel model, TableDesignerIndexDefinition index)
    {
        var table = QualifiedName(model);
        var keys = string.Join(", ", index.Columns.Where(column => !column.IsIncluded)
            .Select(column => $"{Identifier(column.Name)} {(column.IsDescending ? "DESC" : "ASC")}"));
        var kind = index.IsClustered ? "CLUSTERED" : "NONCLUSTERED";
        var sb = new StringBuilder();
        if (index.IsPrimaryKey || index.IsUniqueConstraint)
        {
            sb.Append(CultureInfo.InvariantCulture, $"ALTER TABLE {table} ADD CONSTRAINT {Identifier(index.Name)} ")
                .Append(index.IsPrimaryKey ? "PRIMARY KEY " : "UNIQUE ").Append(CultureInfo.InvariantCulture, $"{kind} ({keys})");
        }
        else
        {
            sb.Append("CREATE ").Append(index.IsUnique ? "UNIQUE " : "")
                .Append(CultureInfo.InvariantCulture, $"{kind} INDEX {Identifier(index.Name)} ON {table} ({keys})");
            var included = index.Columns.Where(column => column.IsIncluded).Select(column => Identifier(column.Name)).ToArray();
            if (included.Length > 0)
                sb.Append(CultureInfo.InvariantCulture, $" INCLUDE ({string.Join(", ", included)})");
            if (index.Filter is { Length: > 0 } filter)
                sb.Append(" WHERE ").Append(filter);
        }

        var options = new List<string>();
        if (index.IsPadded)
            options.Add("PAD_INDEX = ON");
        if (index.FillFactor > 0)
            options.Add(string.Create(CultureInfo.InvariantCulture, $"FILLFACTOR = {index.FillFactor}"));
        if (index.IgnoreDuplicateKeys)
            options.Add("IGNORE_DUP_KEY = ON");
        if (!index.AllowRowLocks)
            options.Add("ALLOW_ROW_LOCKS = OFF");
        if (!index.AllowPageLocks)
            options.Add("ALLOW_PAGE_LOCKS = OFF");
        if (!string.Equals(index.Compression, TableDesignerRecreationSource.NoCompression, StringComparison.OrdinalIgnoreCase))
            options.Add($"DATA_COMPRESSION = {index.Compression}");
        if (options.Count > 0)
            sb.Append(CultureInfo.InvariantCulture, $" WITH ({string.Join(", ", options)})");
        if (index.DataSpace is { } dataSpace)
            sb.Append(" ON ").Append(DelimitedIdentifier(dataSpace));
        return sb.Append('\n').ToString();
    }

    private static string AddForeignKey(TableDesignerForeignKey key)
    {
        var sb = new StringBuilder($"ALTER TABLE {TableName(key.ParentSchema, key.ParentTable)} WITH ")
            .Append(key.IsNotTrusted ? "NOCHECK" : "CHECK")
            .Append(CultureInfo.InvariantCulture, $" ADD CONSTRAINT {Identifier(key.Name)} FOREIGN KEY ({string.Join(", ", key.Columns.Select(Identifier))})")
            .Append(CultureInfo.InvariantCulture, $" REFERENCES {TableName(key.ReferencedSchema, key.ReferencedTable)} ")
            .Append(CultureInfo.InvariantCulture, $"({string.Join(", ", key.ReferencedColumns.Select(Identifier))})");
        if (key.DeleteAction != "NO_ACTION")
            sb.Append(" ON DELETE ").Append(key.DeleteAction.Replace('_', ' '));
        if (key.UpdateAction != "NO_ACTION")
            sb.Append(" ON UPDATE ").Append(key.UpdateAction.Replace('_', ' '));
        if (key.IsNotForReplication)
            sb.Append(" NOT FOR REPLICATION");
        return sb.Append('\n').ToString();
    }

    private static void AddTriggers(TableDesignerModel model, TableDesignerRecreationSource source,
        HashSet<string> recreated, List<string> batches)
    {
        foreach (var trigger in source.Triggers ?? [])
        {
            var options = !trigger.UsesAnsiNulls || !trigger.UsesQuotedIdentifier;
            if (options)
            {
                batches.Add($"SET ANSI_NULLS {(trigger.UsesAnsiNulls ? "ON" : "OFF")}\n" +
                    $"SET QUOTED_IDENTIFIER {(trigger.UsesQuotedIdentifier ? "ON" : "OFF")}\n");
            }
            batches.Add(trigger.Definition.EndsWith('\n') ? trigger.Definition : trigger.Definition + "\n");
            if (options)
                batches.Add("SET ANSI_NULLS ON\nSET QUOTED_IDENTIFIER ON\n");

            var name = $"{Identifier(model.SchemaName)}.{Identifier(trigger.Name)}";
            if (trigger.IsDisabled)
                batches.Add($"DISABLE TRIGGER {name} ON {QualifiedName(model)}\n");
            foreach (var order in trigger.Orders ?? [])
            {
                batches.Add($"EXECUTE sys.sp_settriggerorder {UnicodeLiteral(name)}, {UnicodeLiteral(order.Order)}, " +
                    $"{UnicodeLiteral(order.Event)}\n");
            }
            recreated.Add(trigger.Name);
        }
    }

    private static string AddExtendedProperty(TableDesignerExtendedProperty property)
    {
        var value = property.Value is { } text ? UnicodeLiteral(text) : "NULL";
        var sb = new StringBuilder("EXECUTE sys.sp_addextendedproperty ")
            .Append(CultureInfo.InvariantCulture, $"{UnicodeLiteral(property.Name)}, {value}, N'SCHEMA', {UnicodeLiteral(property.Schema)}, ")
            .Append(CultureInfo.InvariantCulture, $"N'TABLE', {UnicodeLiteral(property.Table)}");
        if (property.Level2Type is { } type)
            sb.Append(CultureInfo.InvariantCulture, $", {UnicodeLiteral(type)}, {UnicodeLiteral(property.Level2Name ?? "")}");
        return sb.Append('\n').ToString();
    }

    private static bool IsTable(TableDesignerModel model, string schema, string table) =>
        schema == model.SchemaName && table == model.TableName;

    private static string TableName(string schema, string table) => $"{Identifier(schema)}.{Identifier(table)}";
}
