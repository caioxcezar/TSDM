namespace Tsdm.Core;

public sealed record TableDesignerIndexChange(TableDesignerIndexDefinition? Original, TableDesignerIndexDefinition? Draft);
public sealed record TableDesignerCheckChange(TableDesignerCheckConstraint? Original, TableDesignerCheckConstraint? Draft);

public sealed partial class TableDesignerModel
{
    private sealed record PendingIndex(TableDesignerIndexChange Change, TableDesignerColumn[] Columns);
    private IReadOnlyList<PendingIndex> _indexes = [];
    private TableDesignerColumn[]? _keyBeforeIndexEdits;
    private IReadOnlyList<TableDesignerCheckChange> _checks = [];
    private IReadOnlyList<TableDesignerExtendedProperty> _indexProperties = [];
    private IReadOnlyList<TableDesignerExtendedProperty> _checkProperties = [];

    public IReadOnlyList<TableDesignerIndexChange> IndexChanges => _indexes.Select(index =>
        index.Change.Draft is not { } draft ? index.Change : index.Change with
        {
            Draft = draft with
            {
                Columns = draft.Columns.Zip(index.Columns, (column, row) => column with { Name = row.ColumnName }).ToArray()
            }
        }).ToArray();

    public IReadOnlyList<TableDesignerCheckChange> CheckChanges => _checks;

    internal IEnumerable<TableDesignerExtendedProperty> IndexAndCheckProperties => _indexProperties.Concat(_checkProperties);

    internal bool HasEditedPrimaryKey => _indexes.Any(index => index.Change.Original?.IsPrimaryKey == true ||
        index.Change.Draft?.IsPrimaryKey == true);

    internal TableDesignerIndexDefinition? EditedPrimaryKey =>
        IndexChanges.Select(index => index.Draft).FirstOrDefault(index => index?.IsPrimaryKey == true);

    public bool HasMissingIndexColumns => _indexes.Any(index => index.Columns.Any(column => !Rows.Contains(column)));

    public void SetIndexChanges(IReadOnlyList<TableDesignerIndexChange> changes, IReadOnlyList<TableDesignerExtendedProperty> properties)
    {
        var previousKey = PrimaryKeyColumns.ToArray();
        _indexes = changes.Select(change => new PendingIndex(change, change.Draft?.Columns.Select(column =>
            DefinedColumns.Single(row => row.ColumnName == column.Name)).ToArray() ?? [])).ToArray();
        _indexProperties = properties;

        if (HasEditedPrimaryKey)
        {
            _keyBeforeIndexEdits ??= previousKey;
            var keyColumns = _indexes.FirstOrDefault(index => index.Change.Draft?.IsPrimaryKey == true)?.Columns ?? [];
            SetIndexKeyColumns(keyColumns);
        }
        else if (_keyBeforeIndexEdits is { } previous)
        {
            SetIndexKeyColumns(previous);
            _keyBeforeIndexEdits = null;
        }

        if (changes.Count != 0)
            IsModified = true;
    }

    public void SetCheckChanges(IReadOnlyList<TableDesignerCheckChange> changes, IReadOnlyList<TableDesignerExtendedProperty> properties)
    {
        _checks = changes.ToArray();
        _checkProperties = properties;
        if (changes.Count != 0)
            IsModified = true;
    }

    public TableDesignerIndexDefinition MapLoadedIndex(TableDesignerIndexDefinition index)
    {
        if (Baseline is not { } baseline)
            return index;
        var names = baseline.ColumnOrder.ToDictionary(row => baseline.Columns[row].Name, row => row.ColumnName, StringComparer.Ordinal);
        return index with
        {
            Columns = index.Columns.Select(column => column with
            {
                Name = names.GetValueOrDefault(column.Name, column.Name)
            }).ToArray()
        };
    }

    public bool GridPrimaryKeyChanged => Baseline?.PrimaryKeyChanged ?? PrimaryKeyColumns.Count > 0;

    private void SetIndexKeyColumns(IReadOnlyList<TableDesignerColumn> keyColumns)
    {
        foreach (var row in DefinedColumns)
        {
            row.IsPrimaryKey = keyColumns.Contains(row);
            if (row.IsPrimaryKey)
                row.AllowNulls = false;
        }
        OnPropertyChanged(nameof(ActiveRowIsPrimaryKey));
    }

    private void ClearDraftPrimaryKey()
    {
        _indexes = _indexes.Where(index =>
            index.Change.Draft?.IsPrimaryKey != true && index.Change.Original?.IsPrimaryKey != true).ToArray();
        _keyBeforeIndexEdits = null;
    }

    private void AcceptIndexAndCheckChanges()
    {
        _indexes = [];
        _keyBeforeIndexEdits = null;
        _checks = [];
        _indexProperties = [];
        _checkProperties = [];
    }
}

public static partial class TableDesignerScript
{
    private static void DropEditedIndexesAndChecks(TableDesignerModel model, List<string> batches)
    {
        var table = QualifiedName(model);
        foreach (var change in model.IndexChanges)
        {
            if (change.Original is not { } original ||
                (original.IsPrimaryKey && model.Baseline?.PrimaryKeyName != original.Name))
                continue;
            var drop = original.IsPrimaryKey || original.IsUniqueConstraint
                ? $"ALTER TABLE {table} DROP CONSTRAINT {Identifier(original.Name)}\n"
                : $"DROP INDEX {Identifier(original.Name)} ON {table}\n";
            if (!batches.Contains(drop, StringComparer.Ordinal))
                batches.Add(drop);
        }

        foreach (var change in model.CheckChanges)
        {
            if (change.Original is { } original)
                batches.Add($"ALTER TABLE {table} DROP CONSTRAINT {Identifier(original.Name)}\n");
        }
    }

    private static void AddEditedIndexesAndChecks(TableDesignerModel model, List<string> batches)
    {
        foreach (var index in model.IndexChanges.Select(change => change.Draft).OfType<TableDesignerIndexDefinition>()
                     .OrderByDescending(index => index.IsClustered))
            AddIndex(model, index, batches);
        foreach (var check in model.CheckChanges.Select(change => change.Draft).OfType<TableDesignerCheckConstraint>())
            AddCheck(model, check, batches);
        AddEditedIndexAndCheckProperties(model, batches);
    }

    private static void AddIndex(TableDesignerModel model, TableDesignerIndexDefinition index, List<string> batches)
    {
        batches.Add(CreateIndex(model, index));
        if (index.IsDisabled)
            batches.Add($"ALTER INDEX {Identifier(index.Name)} ON {QualifiedName(model)} DISABLE\n");
    }

    private static void AddCheck(TableDesignerModel model, TableDesignerCheckConstraint check, List<string> batches,
        bool wrapExpression = true)
    {
        var table = QualifiedName(model);
        var definition = wrapExpression ? $"({check.Definition})" : check.Definition;
        batches.Add($"ALTER TABLE {table} WITH {(check.IsNotTrusted ? "NOCHECK" : "CHECK")} ADD CONSTRAINT " +
            $"{Identifier(check.Name)} CHECK{(check.IsNotForReplication ? " NOT FOR REPLICATION" : "")} {definition}\n");
        if (check.IsDisabled)
            batches.Add($"ALTER TABLE {table} NOCHECK CONSTRAINT {Identifier(check.Name)}\n");
    }

    private static bool IsEditedIndexOrCheckProperty(TableDesignerModel model, TableDesignerExtendedProperty property) =>
        model.IndexChanges.Any(change => change.Original is { } index && MatchesIndexProperty(index, property)) ||
        (property.Level2Type == "CONSTRAINT" && model.CheckChanges.Any(change => change.Original?.Name == property.Level2Name));

    public static bool MatchesIndexProperty(TableDesignerIndexDefinition index, TableDesignerExtendedProperty property) =>
        property.Level2Name == index.Name && (property.Level2Type == "INDEX" ||
            (property.Level2Type == "CONSTRAINT" && (index.IsPrimaryKey || index.IsUniqueConstraint)));

    private static void AddEditedIndexAndCheckProperties(TableDesignerModel model, List<string> batches)
    {
        foreach (var change in model.IndexChanges)
        {
            if (change.Draft is not { } index)
                continue;
            var old = change.Original;
            var properties = model.IndexAndCheckProperties.Where(property => old != null && MatchesIndexProperty(old, property));
            AddProperties(index.Name, index.IsPrimaryKey || index.IsUniqueConstraint ? "CONSTRAINT" : "INDEX", index.Description, properties);
        }

        foreach (var change in model.CheckChanges)
        {
            if (change.Draft is not { } check)
                continue;
            var properties = model.IndexAndCheckProperties.Where(property =>
                property.Level2Type == "CONSTRAINT" && property.Level2Name == change.Original?.Name);
            AddProperties(check.Name, "CONSTRAINT", check.Description, properties);
        }

        void AddProperties(string name, string type, string description, IEnumerable<TableDesignerExtendedProperty> properties)
        {
            foreach (var property in properties.Where(property => property.Name != "MS_Description"))
                batches.Add(AddExtendedProperty(property with { Level2Name = name, Level2Type = type }));
            if (description.Length > 0)
                batches.Add(AddExtendedProperty(new(model.SchemaName, model.TableName, "MS_Description", description, type, name)));
        }
    }
}
