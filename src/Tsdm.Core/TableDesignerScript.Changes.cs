namespace Tsdm.Core;

/// <summary>The batches for an existing table save, or an indication that the edit needs a rebuild.</summary>
public sealed record TableDesignerChangePlan(IReadOnlyList<string> Batches, bool RequiresRecreation = false);

public static partial class TableDesignerScript
{
    /// <summary>Plans only the edits made since opening or last saving the table (DLG-008 §7, §9).</summary>
    public static TableDesignerChangePlan PlanChanges(TableDesignerModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var baseline = model.Baseline ?? throw new InvalidOperationException("Missing table designer baseline.");
        var draft = model.DefinedColumns.Where(row => row.ColumnName.Length > 0).ToArray();
        var retained = draft.Where(baseline.Columns.ContainsKey).ToArray();
        if (!draft.Take(retained.Length).SequenceEqual(retained) ||
            !baseline.ColumnOrder.Where(retained.Contains).SequenceEqual(retained) ||
            retained.Any(row => NeedsRecreation(row, baseline.Columns[row])))
            return new([], RequiresRecreation: true);

        var table = QualifiedName(model);
        var batches = new List<string>();
        batches.AddRange(model.RelationshipChanges.Where(change => change.Original != null)
            .Select(change => DropForeignKey(change.Original!)));
        if (baseline.PrimaryKeyChanged && baseline.PrimaryKeyName is { } key)
            batches.Add($"ALTER TABLE {table} DROP CONSTRAINT {Identifier(key)}\n");

        DropEditedIndexesAndChecks(model, batches);
        foreach (var row in baseline.ColumnOrder)
        {
            var original = baseline.Columns[row];
            var deleted = !retained.Contains(row);
            if (deleted || original.DefaultValue != row.DefaultValue)
                DropDefault(model, original, batches);
            if (deleted)
                batches.Add($"ALTER TABLE {table} DROP COLUMN {Identifier(original.Name)}\n");
        }

        AddRenames(model, retained, baseline, batches);
        foreach (var row in retained)
        {
            var original = baseline.Columns[row];
            var column = Identifier(row.ColumnName);
            if (original.IsRowGuid && !row.IsRowGuid)
                batches.Add($"ALTER TABLE {table} ALTER COLUMN {column} DROP ROWGUIDCOL\n");
            if (original.IsSparse && !row.IsSparse)
                batches.Add($"ALTER TABLE {table} ALTER COLUMN {column} DROP SPARSE\n");
            if (original.DataType != row.DataType || original.AllowNulls != row.AllowNulls || original.Collation != row.Collation)
            {
                var type = original.Collation != null && row.Collation == null &&
                    TableDesignerDataTypeCatalog.SupportsCollation(row.DataTypeSpec)
                    ? $"{DataTypeText(row)} COLLATE DATABASE_DEFAULT" : TypeAndCollation(row);
                var nullability = row.AllowNulls ? "NULL" : "NOT NULL";
                batches.Add($"ALTER TABLE {table} ALTER COLUMN {column} {type} {nullability}\n");
            }

            if (!original.IsSparse && row.IsSparse)
                batches.Add($"ALTER TABLE {table} ALTER COLUMN {column} ADD SPARSE\n");
            if (!original.IsRowGuid && row.IsRowGuid)
                batches.Add($"ALTER TABLE {table} ALTER COLUMN {column} ADD ROWGUIDCOL\n");
            if (original.DefaultValue != row.DefaultValue && row.DefaultValue.Length > 0)
                batches.Add($"ALTER TABLE {table} ADD DEFAULT {row.DefaultValue} FOR {column}\n");
        }

        var appended = draft.Skip(retained.Length).ToArray();
        foreach (var row in appended)
            batches.Add($"ALTER TABLE {table} ADD {ColumnDefinitionWithDefault(row, defaultConstraint: null)}\n");

        if (!model.HasEditedPrimaryKey && baseline.PrimaryKeyChanged && AddPrimaryKey(model) is { } newKey)
            batches.Add(newKey);

        AddEditedIndexesAndChecks(model, batches);
        AddDescriptionChanges(model, draft, baseline, batches);
        AddRelationshipChanges(model, batches);
        return new(batches);
    }

    private static void AddDescriptionChanges(TableDesignerModel model, IEnumerable<TableDesignerColumn> draft,
        TableDesignerBaseline baseline, List<string> batches)
    {
        foreach (var row in draft)
        {
            baseline.Columns.TryGetValue(row, out var original);
            if ((original?.Description ?? string.Empty) != row.Description)
                batches.Add(ChangeColumnDescription(model, row, original?.HasDescription == true));
        }
    }

    private static bool NeedsRecreation(TableDesignerColumn row, TableDesignerColumnDefinition original) =>
        original.ComputedFormula != row.ComputedFormula || original.IsPersisted != row.IsPersisted ||
        original.IsIdentity != row.IsIdentity ||
        (row.IsIdentity && (original.IdentitySeed != row.IdentitySeed || original.IdentityIncrement != row.IdentityIncrement));

    private static void DropDefault(
        TableDesignerModel model, TableDesignerColumnDefinition original, List<string> batches)
    {
        if (original.DefaultConstraint is { } constraint)
            batches.Add($"ALTER TABLE {QualifiedName(model)} DROP CONSTRAINT {Identifier(constraint)}\n");
        else if (original.HasBoundDefault)
            batches.Add($"EXECUTE sys.sp_unbindefault {UnicodeLiteral(ColumnPath(model, original.Name))}\n");
    }

    private static void AddRenames(TableDesignerModel model, TableDesignerColumn[] retained,
        TableDesignerBaseline baseline, List<string> batches)
    {
        var originalNames = retained.Select(row => baseline.Columns[row].Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var renames = retained.Select(row => (OldName: baseline.Columns[row].Name, NewName: row.ColumnName))
            .Where(rename => rename.OldName != rename.NewName).ToArray();
        if (renames.Any(rename => !string.Equals(rename.OldName, rename.NewName, StringComparison.OrdinalIgnoreCase)
            && originalNames.Contains(rename.NewName)))
        {
            for (var index = 0; index < renames.Length; index++)
            {
                var (oldName, newName) = renames[index];
                var temporaryName = $"Tsdm_{Guid.NewGuid():N}";
                batches.Add(RenameColumn(model, oldName, temporaryName));
                renames[index] = (temporaryName, newName);
            }
        }

        foreach (var (oldName, newName) in renames)
            batches.Add(RenameColumn(model, oldName, newName));
    }

    private static string RenameColumn(TableDesignerModel model, string oldName, string newName) =>
        $"EXECUTE sys.sp_rename {UnicodeLiteral(ColumnPath(model, oldName))}, {UnicodeLiteral(newName)}, N'COLUMN'\n";

    private static string ColumnPath(TableDesignerModel model, string columnName) =>
        $"{DelimitedIdentifier(model.SchemaName)}.{DelimitedIdentifier(model.TableName)}.{DelimitedIdentifier(columnName)}";

    private static string ChangeColumnDescription(
        TableDesignerModel model, TableDesignerColumn row, bool hasDescription)
    {
        if (!hasDescription)
            return AddColumnDescription(model, row);

        var location = $"N'SCHEMA', {UnicodeLiteral(model.SchemaName)}, N'TABLE', {UnicodeLiteral(model.TableName)}, " +
            $"N'COLUMN', {UnicodeLiteral(row.ColumnName)}";
        return row.Description.Length == 0
            ? $"EXECUTE sys.sp_dropextendedproperty N'MS_Description', {location}\n"
            : $"EXECUTE sys.sp_updateextendedproperty N'MS_Description', {UnicodeLiteral(row.Description)}, {location}\n";
    }
}
