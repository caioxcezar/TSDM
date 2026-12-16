namespace Tsdm.Core;

/// <summary>Editable properties of an existing column and the name of its default constraint.</summary>
public sealed record TableDesignerColumnDefinition(
    string Name,
    string DataType,
    bool AllowNulls = true,
    string DefaultValue = "",
    string? DefaultConstraint = null,
    string? Collation = null,
    string ComputedFormula = "",
    bool IsPersisted = false,
    string Description = "",
    bool IsIdentity = false,
    long IdentitySeed = TableDesignerModel.DefaultIdentityValue,
    long IdentityIncrement = TableDesignerModel.DefaultIdentityValue,
    bool IsSparse = false,
    bool IsRowGuid = false,
    bool HasBoundDefault = false,
    bool HasDescription = false);

/// <summary>Schema information needed by the in-place designer.</summary>
public sealed record TableDesignerTable(
    IReadOnlyList<TableDesignerColumnDefinition> Columns,
    IReadOnlyList<string> UserDefinedTypes,
    string? PrimaryKeyName = null,
    IReadOnlyList<string>? PrimaryKeyColumns = null,
    bool IsReadOnly = false);

internal sealed class TableDesignerBaseline(TableDesignerModel model)
{
    internal Dictionary<TableDesignerColumn, TableDesignerColumnDefinition> Columns { get; } = [];
    internal IReadOnlyList<TableDesignerColumn> ColumnOrder { get; private set; } = [];
    internal string? PrimaryKeyName { get; private set; }
    private HashSet<TableDesignerColumn> _keyColumns = [];

    internal bool PrimaryKeyChanged => !_keyColumns.SetEquals(model.PrimaryKeyColumns);

    internal void Load(TableDesignerTable table, IEnumerable<TableDesignerColumn> rows)
    {
        ColumnOrder = rows.ToArray();
        foreach (var (row, column) in ColumnOrder.Zip(table.Columns))
            Columns.Add(row, column with
            {
                DataType = row.DataType,
                HasDescription = column.HasDescription || column.Description.Length > 0
            });
        PrimaryKeyName = table.PrimaryKeyName;
        _keyColumns = model.PrimaryKeyColumns.ToHashSet();
    }

    internal void AcceptChanges(IReadOnlyDictionary<string, string>? defaultConstraints)
    {
        if (PrimaryKeyChanged || model.HasEditedPrimaryKey)
        {
            PrimaryKeyName = model.PrimaryKeyColumns.Count == 0
                ? null
                : model.EditedPrimaryKey?.Name ?? TableDesignerScript.PrimaryKeyConstraintName(model.TableName);
            _keyColumns = model.PrimaryKeyColumns.ToHashSet();
        }

        ColumnOrder = model.DefinedColumns.Where(row => row.ColumnName.Length > 0).ToArray();
        foreach (var row in Columns.Keys.Except(ColumnOrder).ToArray())
            Columns.Remove(row);
        foreach (var row in ColumnOrder)
        {
            Columns.TryGetValue(row, out var original);
            var sameDefault = original?.DefaultValue == row.DefaultValue;
            var constraint = defaultConstraints?.GetValueOrDefault(row.ColumnName);
            if (defaultConstraints is null)
            {
                constraint = sameDefault ? original?.DefaultConstraint
                    : model.IsNewTable && row.DefaultValue.Length > 0
                        ? TableDesignerScript.DefaultConstraintName(model.TableName, row.ColumnName) : null;
            }
            Columns[row] = new(row.ColumnName, row.DataType, row.AllowNulls, row.DefaultValue, constraint,
                row.Collation, row.ComputedFormula, row.IsPersisted, row.Description, row.IsIdentity,
                row.IdentitySeed, row.IdentityIncrement, row.IsSparse, row.IsRowGuid,
                sameDefault && original?.HasBoundDefault == true,
                row.Description.Length > 0 || original is { HasDescription: true, Description.Length: 0 });
        }
    }
}
