namespace Tsdm.Core;

/// <summary>A table available for use in a relationship and its visible columns.</summary>
public sealed record TableDesignerRelationshipTable(string Schema, string Name, IReadOnlyList<string> Columns)
{
    public override string ToString() => $"{TableDesignerScript.Identifier(Schema)}.{TableDesignerScript.Identifier(Name)}";
}

/// <summary>A pending designer change and the definition originally loaded from SQL Server.</summary>
public sealed record TableDesignerRelationshipChange(
    TableDesignerForeignKey? Original, TableDesignerForeignKey? Draft);

public sealed partial class TableDesignerModel
{
    private sealed record PendingRelationship(
        TableDesignerRelationshipChange Change,
        bool LocalParent, bool LocalReferenced,
        IReadOnlyList<TableDesignerColumn> ParentColumns, IReadOnlyList<TableDesignerColumn> ReferencedColumns);

    private IReadOnlyList<PendingRelationship> _relationships = [];
    internal IReadOnlyList<TableDesignerExtendedProperty> RelationshipProperties { get; private set; } = [];

    public IReadOnlyList<TableDesignerRelationshipChange> RelationshipChanges =>
        _relationships.Select(change => change.Change with { Draft = ResolveRelationship(change) }).ToArray();

    /// <summary>Records edits made in the dialog and follows subsequent renames of local columns.</summary>
    public void SetRelationshipChanges(IEnumerable<TableDesignerRelationshipChange> changes,
        IReadOnlyList<TableDesignerExtendedProperty> properties)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(properties);
        var pending = changes.Select(change =>
        {
            var draft = change.Draft;
            var localParent = draft != null && TableDesignerScript.IsTable(this, draft.ParentSchema, draft.ParentTable);
            var localReferenced = draft != null && TableDesignerScript.IsTable(this, draft.ReferencedSchema, draft.ReferencedTable);
            return new PendingRelationship(change, localParent, localReferenced,
                localParent ? FindColumns(draft!.Columns) : [], localReferenced ? FindColumns(draft!.ReferencedColumns) : []);
        }).ToArray();

        _relationships = pending;
        RelationshipProperties = properties;
        if (pending.Length > 0)
            IsModified = true;
    }

    private TableDesignerColumn[] FindColumns(IReadOnlyList<string> names) =>
        names.Select(name => DefinedColumns.Single(row => string.Equals(row.ColumnName, name, StringComparison.Ordinal))).ToArray();

    private TableDesignerForeignKey? ResolveRelationship(PendingRelationship pending)
    {
        if (pending.Change.Draft is not { } draft)
            return null;
        return draft with
        {
            ParentSchema = pending.LocalParent ? SchemaName : draft.ParentSchema,
            ParentTable = pending.LocalParent ? TableName : draft.ParentTable,
            Columns = pending.LocalParent ? pending.ParentColumns.Select(row => row.ColumnName).ToArray() : draft.Columns,
            ReferencedSchema = pending.LocalReferenced ? SchemaName : draft.ReferencedSchema,
            ReferencedTable = pending.LocalReferenced ? TableName : draft.ReferencedTable,
            ReferencedColumns = pending.LocalReferenced ? pending.ReferencedColumns.Select(row => row.ColumnName).ToArray() : draft.ReferencedColumns
        };
    }

    public TableDesignerForeignKey MapLoadedRelationship(TableDesignerForeignKey key)
    {
        if (Baseline is not { } baseline)
            return key;
        var names = baseline.ColumnOrder.ToDictionary(row => baseline.Columns[row].Name,
            row => row.ColumnName, StringComparer.Ordinal);
        return key with
        {
            Columns = TableDesignerScript.IsTable(this, key.ParentSchema, key.ParentTable)
                ? key.Columns.Select(name => names.GetValueOrDefault(name, name)).ToArray() : key.Columns,
            ReferencedColumns = TableDesignerScript.IsTable(this, key.ReferencedSchema, key.ReferencedTable)
                ? key.ReferencedColumns.Select(name => names.GetValueOrDefault(name, name)).ToArray() : key.ReferencedColumns
        };
    }

    public bool HasMissingRelationshipColumns => _relationships.Any(change =>
        change.ParentColumns.Concat(change.ReferencedColumns).Any(row => !Rows.Contains(row)));

    private void AcceptRelationshipChanges()
    {
        _relationships = [];
        RelationshipProperties = [];
    }
}

public static partial class TableDesignerScript
{
    public static bool SameForeignKey(TableDesignerForeignKey left, TableDesignerForeignKey right) =>
        string.Equals(left.Name, right.Name, StringComparison.Ordinal) &&
        string.Equals(left.ParentSchema, right.ParentSchema, StringComparison.Ordinal) &&
        string.Equals(left.ParentTable, right.ParentTable, StringComparison.Ordinal);

    public static bool IsForeignKeyProperty(TableDesignerForeignKey key, TableDesignerExtendedProperty property) =>
        property.Level2Type == "CONSTRAINT" && property.Level2Name == key.Name &&
        property.Schema == key.ParentSchema && property.Table == key.ParentTable;

    private static string DropForeignKey(TableDesignerForeignKey key) =>
        $"ALTER TABLE {TableName(key.ParentSchema, key.ParentTable)} DROP CONSTRAINT {Identifier(key.Name)}\n";

    private static void AddRelationshipChanges(TableDesignerModel model, List<string> batches)
    {
        foreach (var change in model.RelationshipChanges)
        {
            if (change.Draft is not { } key)
                continue;
            batches.Add(AddForeignKey(key));
            if (key.IsDisabled)
                batches.Add($"ALTER TABLE {TableName(key.ParentSchema, key.ParentTable)} NOCHECK CONSTRAINT {Identifier(key.Name)}\n");

            if (change.Original is { } original)
            {
                foreach (var property in model.RelationshipProperties.Where(property =>
                    IsForeignKeyProperty(original, property) && property.Name != "MS_Description"))
                {
                    batches.Add(AddExtendedProperty(property with
                    {
                        Schema = key.ParentSchema,
                        Table = key.ParentTable,
                        Level2Name = key.Name
                    }));
                }
            }

            if (key.Description.Length > 0)
                batches.Add(AddExtendedProperty(new(key.ParentSchema, key.ParentTable, "MS_Description", key.Description,
                    "CONSTRAINT", key.Name)));
        }
    }
}
