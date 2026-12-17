using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>Validation error produced when committing a Table Designer cell edit (DLG-008 §5, §7).</summary>
public enum TableDesignerEditErrorKind
{
    None,
    EmptyColumnName,
    ColumnNameTooLong,
    DuplicateColumnName,
    InvalidDataType,
    IdentityNotAllowed,
    InvalidIdentityValue,
    RowGuidNotAllowed
}

/// <summary>Outcome of committing a Table Designer cell edit.</summary>
public sealed record TableDesignerEditResult(
    bool Succeeded,
    TableDesignerEditErrorKind ErrorKind = TableDesignerEditErrorKind.None,
    string? ConflictingValue = null)
{
    public static TableDesignerEditResult Ok { get; } = new(true);

    public static TableDesignerEditResult Fail(TableDesignerEditErrorKind kind, string? conflictingValue = null) =>
        new(false, kind, conflictingValue);
}

/// <summary>One row in the Table Designer column grid (DLG-008 §4, §5).</summary>
public sealed class TableDesignerColumn : INotifyPropertyChanged
{
    private string _columnName = string.Empty;
    private string _dataType = string.Empty;
    private bool _allowNulls;
    private bool _isPlaceholder;
    private bool _isPrimaryKey;
    private bool _isSelected;
    private TableDesignerDataTypeSpec? _dataTypeSpec;
    private string _defaultValue = string.Empty;
    private string? _collation;
    private string _computedFormula = string.Empty;
    private bool _isPersisted;
    private string _description = string.Empty;
    private bool _isIdentity;
    private long _identitySeed = TableDesignerModel.DefaultIdentityValue;
    private long _identityIncrement = TableDesignerModel.DefaultIdentityValue;
    private bool _isSparse;
    private bool _isRowGuid;

    public string ColumnName
    {
        get => _columnName;
        internal set => SetField(ref _columnName, value);
    }

    public string DataType
    {
        get => _dataType;
        internal set => SetField(ref _dataType, value);
    }

    public bool AllowNulls
    {
        get => _allowNulls;
        internal set => SetField(ref _allowNulls, value);
    }

    /// <summary>True only for the trailing empty row used to append a new column.</summary>
    public bool IsPlaceholder
    {
        get => _isPlaceholder;
        internal set => SetField(ref _isPlaceholder, value);
    }

    /// <summary>True when this column is part of the table's primary key.</summary>
    public bool IsPrimaryKey
    {
        get => _isPrimaryKey;
        internal set => SetField(ref _isPrimaryKey, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetField(ref _isSelected, value);
    }

    public TableDesignerDataTypeSpec? DataTypeSpec
    {
        get => _dataTypeSpec;
        internal set => SetField(ref _dataTypeSpec, value);
    }

    /// <summary>Default Value or Binding expression, e.g. <c>(getdate())</c> (DLG-008 §5).</summary>
    public string DefaultValue
    {
        get => _defaultValue;
        internal set => SetField(ref _defaultValue, value);
    }

    /// <summary>Column collation; null means the database default (DLG-008 §5).</summary>
    public string? Collation
    {
        get => _collation;
        internal set => SetField(ref _collation, value);
    }

    /// <summary>Computed Column Specification (Formula); empty for a regular column (DLG-008 §5).</summary>
    public string ComputedFormula
    {
        get => _computedFormula;
        internal set
        {
            if (!string.Equals(_computedFormula, value, StringComparison.Ordinal))
            {
                SetField(ref _computedFormula, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsComputed)));
            }
        }
    }

    public bool IsComputed => _computedFormula.Length > 0;

    public bool IsPersisted
    {
        get => _isPersisted;
        internal set => SetField(ref _isPersisted, value);
    }

    /// <summary>Column description, stored as the <c>MS_Description</c> extended property (DLG-008 §5).</summary>
    public string Description
    {
        get => _description;
        internal set => SetField(ref _description, value);
    }

    public bool IsIdentity
    {
        get => _isIdentity;
        internal set => SetField(ref _isIdentity, value);
    }

    public long IdentitySeed
    {
        get => _identitySeed;
        internal set => SetField(ref _identitySeed, value);
    }

    public long IdentityIncrement
    {
        get => _identityIncrement;
        internal set => SetField(ref _identityIncrement, value);
    }

    public bool IsSparse
    {
        get => _isSparse;
        internal set => SetField(ref _isSparse, value);
    }

    public bool IsRowGuid
    {
        get => _isRowGuid;
        internal set => SetField(ref _isRowGuid, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

/// <summary>UI-independent state and editing logic for the Table Designer document (DLG-008 §4, §5, §7).</summary>
public sealed partial class TableDesignerModel : INotifyPropertyChanged
{
    public const int MaxColumnNameLength = 128;
    public const string DefaultSchemaName = "dbo";

    /// <summary>Identity seed and increment used when the value is blank (DLG-008 §5, documented).</summary>
    public const long DefaultIdentityValue = 1;

    private readonly List<string> _userDefinedTypes = [];
    private string _schemaName;
    private string _tableName;
    private bool _isNewTable;
    private bool _isModified;
    private int _activeRowIndex;
    private IReadOnlyList<string> _availableDataTypes = TableDesignerDataTypeCatalog.StandardTypes;

    public TableDesignerModel(
        string serverName,
        string databaseName,
        string tableName,
        string schemaName = DefaultSchemaName,
        bool isNewTable = true,
        IEnumerable<string>? userDefinedTypes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverName);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);

        ServerName = serverName.Trim();
        DatabaseName = databaseName.Trim();
        _schemaName = isNewTable ? schemaName.Trim() : schemaName;
        _tableName = isNewTable ? tableName.Trim() : tableName;
        _isNewTable = isNewTable;

        if (userDefinedTypes != null)
            SetUserDefinedTypes(userDefinedTypes);

        Rows.Add(CreatePlaceholderRow());
        Rows[0].IsSelected = true;
    }

    internal TableDesignerBaseline? Baseline { get; private set; }

    public bool IsReadOnly { get; private init; }

    public static TableDesignerModel OpenExisting(
        string serverName, string databaseName, string schemaName, string tableName, TableDesignerTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var model = new TableDesignerModel(serverName, databaseName, tableName, schemaName,
            isNewTable: false, table.UserDefinedTypes)
        { IsReadOnly = table.IsReadOnly };
        var keyColumns = (table.PrimaryKeyColumns ?? []).ToHashSet(StringComparer.Ordinal);
        foreach (var column in table.Columns)
        {
            TableDesignerDataTypeCatalog.TryParse(column.DataType, out var type, model._userDefinedTypes);
            model.Rows.Insert(model.Rows.Count - 1, new TableDesignerColumn
            {
                ColumnName = column.Name,
                DataType = type?.FormattedText ?? column.DataType,
                DataTypeSpec = type,
                AllowNulls = column.AllowNulls,
                DefaultValue = column.DefaultValue,
                Collation = column.Collation,
                ComputedFormula = column.ComputedFormula,
                IsPersisted = column.IsPersisted,
                Description = column.Description,
                IsIdentity = column.IsIdentity,
                IdentitySeed = column.IdentitySeed,
                IdentityIncrement = column.IdentityIncrement,
                IsSparse = column.IsSparse,
                IsRowGuid = column.IsRowGuid,
                IsPrimaryKey = keyColumns.Contains(column.Name)
            });
        }

        model.SelectRow(0);
        model.Baseline = new TableDesignerBaseline(model);
        model.Baseline.Load(table, model.DefinedColumns);
        return model;
    }

    public static string DefaultNewTableName(int sessionNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"Table_{Math.Max(1, sessionNumber)}");

    public string ServerName { get; }
    public string DatabaseName { get; }

    public string SchemaName
    {
        get => _schemaName;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            var trimmed = value.Trim();
            if (string.Equals(_schemaName, trimmed, StringComparison.Ordinal))
                return;
            _schemaName = trimmed;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Title));
        }
    }

    public string TableName
    {
        get => _tableName;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            var trimmed = value.Trim();
            if (string.Equals(_tableName, trimmed, StringComparison.Ordinal))
                return;
            _tableName = trimmed;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Title));
        }
    }

    public bool IsNewTable
    {
        get => _isNewTable;
        set
        {
            if (_isNewTable == value)
                return;
            _isNewTable = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Document tab title formatted as <c>&lt;server&gt;.&lt;database&gt; - &lt;schema&gt;.&lt;table&gt;</c>
    /// (DLG-008 §4, §11 #1).</summary>
    public string Title => $"{ServerName}.{DatabaseName} - {SchemaName}.{TableName}";

    public bool IsModified
    {
        get => _isModified;
        private set
        {
            if (_isModified == value)
                return;
            _isModified = value;
            OnPropertyChanged();
            ModifiedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public int ActiveRowIndex
    {
        get => _activeRowIndex;
        private set
        {
            if (_activeRowIndex == value)
                return;
            _activeRowIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveRow));
            OnPropertyChanged(nameof(ActiveRowIsPrimaryKey));
        }
    }

    public TableDesignerColumn? ActiveRow =>
        _activeRowIndex >= 0 && _activeRowIndex < Rows.Count ? Rows[_activeRowIndex] : null;

    /// <summary>All visible grid rows including the trailing empty placeholder row.</summary>
    public ObservableCollection<TableDesignerColumn> Rows { get; } = [];

    /// <summary>Defined (non-placeholder) columns.</summary>
    public IEnumerable<TableDesignerColumn> DefinedColumns => Rows.Where(row => !row.IsPlaceholder);

    /// <summary>Standard SQL Server data types plus any loaded database user-defined types.</summary>
    public IReadOnlyList<string> AvailableDataTypes => _availableDataTypes;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? ModifiedChanged;

    public void SetUserDefinedTypes(IEnumerable<string> userDefinedTypes)
    {
        ArgumentNullException.ThrowIfNull(userDefinedTypes);
        _userDefinedTypes.Clear();
        foreach (var udt in userDefinedTypes)
        {
            var trimmed = udt?.Trim();
            if (!string.IsNullOrEmpty(trimmed))
                _userDefinedTypes.Add(trimmed);
        }

        _availableDataTypes = TableDesignerDataTypeCatalog.BuildTypeList(_userDefinedTypes);
        OnPropertyChanged(nameof(AvailableDataTypes));
    }

    /// <summary>Selects a row as the current active row. Supports single, Ctrl-toggle, and Shift-range
    /// selection (DLG-008 §5).</summary>
    public void SelectRow(int rowIndex, bool toggle = false, bool extendRange = false)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
            return;

        if (extendRange && _activeRowIndex >= 0 && _activeRowIndex < Rows.Count)
        {
            var start = Math.Min(_activeRowIndex, rowIndex);
            var end = Math.Max(_activeRowIndex, rowIndex);
            for (var i = 0; i < Rows.Count; i++)
                Rows[i].IsSelected = i >= start && i <= end;
        }
        else if (toggle)
        {
            Rows[rowIndex].IsSelected = !Rows[rowIndex].IsSelected;
            if (!Rows.Any(r => r.IsSelected))
                Rows[rowIndex].IsSelected = true;
        }
        else
        {
            for (var i = 0; i < Rows.Count; i++)
                Rows[i].IsSelected = i == rowIndex;
        }

        ActiveRowIndex = rowIndex;
    }

    /// <summary>Commits an edited column name for <paramref name="rowIndex"/>. When committing a name on
    /// a new row whose Data Type is empty, populates Data Type with <c>nchar(10)</c> and checks
    /// <c>Allow Nulls</c> (DLG-008 §5, §7, §11 #2).</summary>
    public TableDesignerEditResult CommitColumnName(int rowIndex, string? newName)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
            return TableDesignerEditResult.Ok;

        var row = Rows[rowIndex];
        var candidate = newName ?? string.Empty;

        if (string.IsNullOrWhiteSpace(candidate))
        {
            if (row.IsPlaceholder)
                return TableDesignerEditResult.Ok;

            if (string.IsNullOrEmpty(row.ColumnName) && string.IsNullOrEmpty(row.DataType))
                return TableDesignerEditResult.Ok;

            return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.EmptyColumnName);
        }

        if (candidate.Length > MaxColumnNameLength)
            return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.ColumnNameTooLong, candidate);

        for (var i = 0; i < Rows.Count; i++)
        {
            if (i == rowIndex)
                continue;
            var other = Rows[i];
            if (!other.IsPlaceholder &&
                !string.IsNullOrEmpty(other.ColumnName) &&
                string.Equals(other.ColumnName, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.DuplicateColumnName, candidate);
            }
        }

        var wasPlaceholder = row.IsPlaceholder;
        var hadEmptyName = string.IsNullOrEmpty(row.ColumnName);
        var changed = !string.Equals(row.ColumnName, candidate, StringComparison.Ordinal);

        row.ColumnName = candidate;

        if (wasPlaceholder || (hadEmptyName && string.IsNullOrEmpty(row.DataType)))
        {
            if (string.IsNullOrEmpty(row.DataType))
            {
                TableDesignerDataTypeCatalog.TryParse(
                    TableDesignerDataTypeCatalog.DefaultDataType,
                    out var defaultSpec,
                    _userDefinedTypes);
                row.DataType = defaultSpec.FormattedText;
                row.DataTypeSpec = defaultSpec;
                row.AllowNulls = !row.IsPrimaryKey;
            }
            else if (wasPlaceholder)
            {
                row.AllowNulls = !row.IsPrimaryKey;
            }
        }

        if (wasPlaceholder)
        {
            row.IsPlaceholder = false;
            Rows.Add(CreatePlaceholderRow());
            IsModified = true;
        }
        else if (changed)
        {
            IsModified = true;
        }

        return TableDesignerEditResult.Ok;
    }

    /// <summary>Commits an edited or selected data type for <paramref name="rowIndex"/> (DLG-008 §5, §7, §11 #3).</summary>
    public TableDesignerEditResult CommitDataType(int rowIndex, string? newDataType)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
            return TableDesignerEditResult.Ok;

        var row = Rows[rowIndex];
        if (string.IsNullOrWhiteSpace(newDataType))
        {
            if (row.IsPlaceholder && string.IsNullOrEmpty(row.DataType))
                return TableDesignerEditResult.Ok;
            return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.InvalidDataType, newDataType);
        }

        if (!TableDesignerDataTypeCatalog.TryParse(newDataType, out var spec, _userDefinedTypes))
            return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.InvalidDataType, newDataType);

        var formatted = spec.FormattedText;
        if (string.Equals(row.DataType, formatted, StringComparison.Ordinal))
            return TableDesignerEditResult.Ok;

        row.DataType = formatted;
        row.DataTypeSpec = spec;
        if (!TableDesignerDataTypeCatalog.SupportsIdentity(spec))
            row.IsIdentity = false;
        if (!TableDesignerDataTypeCatalog.SupportsRowGuid(spec))
            row.IsRowGuid = false;
        if (!TableDesignerDataTypeCatalog.SupportsCollation(spec))
            row.Collation = null;

        if (!row.IsPlaceholder)
            IsModified = true;

        return TableDesignerEditResult.Ok;
    }

    /// <summary>Updates the <c>Allow Nulls</c> value for <paramref name="rowIndex"/>.</summary>
    public void SetAllowNulls(int rowIndex, bool allowNulls)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
            return;

        var row = Rows[rowIndex];
        if ((row.IsPrimaryKey || row.IsIdentity) && allowNulls)
            return;

        if (row.AllowNulls == allowNulls)
            return;

        row.AllowNulls = allowNulls;
        if (!row.IsPlaceholder)
            IsModified = true;
    }

    /// <summary>Inserts a blank column row above <paramref name="rowIndex"/> (DLG-008 §6, §8).</summary>
    public int InsertColumnAbove(int rowIndex)
    {
        var target = Math.Clamp(rowIndex, 0, Math.Max(0, Rows.Count - 1));
        var inserted = new TableDesignerColumn { IsPlaceholder = false };
        Rows.Insert(target, inserted);
        SelectRow(target);
        IsModified = true;
        return target;
    }

    /// <summary>Deletes the specified non-placeholder rows (DLG-008 §6, §8). The trailing empty row is
    /// never removed.</summary>
    public int DeleteColumns(IEnumerable<int> rowIndices)
    {
        ArgumentNullException.ThrowIfNull(rowIndices);
        var toDelete = rowIndices
            .Where(i => i >= 0 && i < Rows.Count && !Rows[i].IsPlaceholder)
            .Distinct()
            .OrderByDescending(i => i)
            .ToArray();

        if (toDelete.Length == 0)
            return 0;

        foreach (var index in toDelete)
            Rows.RemoveAt(index);

        var nextActive = Math.Clamp(toDelete[^1], 0, Rows.Count - 1);
        SelectRow(nextActive);
        IsModified = true;
        return toDelete.Length;
    }

    /// <summary>Deletes all currently selected non-placeholder rows.</summary>
    public int DeleteSelectedColumns()
    {
        var selected = new List<int>();
        for (var i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].IsSelected && !Rows[i].IsPlaceholder)
                selected.Add(i);
        }

        if (selected.Count == 0 && ActiveRowIndex >= 0 && ActiveRowIndex < Rows.Count && !Rows[ActiveRowIndex].IsPlaceholder)
            selected.Add(ActiveRowIndex);

        return DeleteColumns(selected);
    }

    /// <summary>Returns true when at least one non-placeholder row is selected or active.</summary>
    public bool CanDeleteSelectedColumns()
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            if ((Rows[i].IsSelected || i == ActiveRowIndex) && !Rows[i].IsPlaceholder)
                return true;
        }

        return false;
    }

    /// <summary>True when the active row is part of the primary key, so the command reads
    /// <c>Remove Primary Key</c> (DLG-008 §6 item 1).</summary>
    public bool ActiveRowIsPrimaryKey => ActiveRow is { IsPlaceholder: false, IsPrimaryKey: true };

    /// <summary>True when Set/Remove Primary Key applies: at least one named, non-computed column is selected
    /// or active (DLG-008 §6 item 1).</summary>
    public bool CanTogglePrimaryKey() => ActiveRowIsPrimaryKey || PrimaryKeyCandidates().Any();

    /// <summary>Selected defined columns that would join the key and still allow nulls (DLG-008 §7 Save
    /// option 6, Warn on null primary keys).</summary>
    public IReadOnlyList<TableDesignerColumn> NullablePrimaryKeyCandidates() =>
        ActiveRowIsPrimaryKey ? [] : PrimaryKeyCandidates().Where(row => row.AllowNulls).ToArray();

    /// <summary>Set Primary Key / Remove Primary Key (DLG-008 §6 item 1, §11 #5). When the active row is part of
    /// the key, the whole key is removed; otherwise the selected columns become the key, replacing any previous key,
    /// and their Allow Nulls is cleared.</summary>
    public bool TogglePrimaryKey()
    {
        if (ActiveRowIsPrimaryKey)
        {
            ClearDraftPrimaryKey();
            foreach (var row in DefinedColumns)
                row.IsPrimaryKey = false;
            IsModified = true;
            OnPropertyChanged(nameof(ActiveRowIsPrimaryKey));
            return true;
        }

        var candidates = PrimaryKeyCandidates().ToHashSet();
        if (candidates.Count == 0)
            return false;

        ClearDraftPrimaryKey();
        foreach (var row in DefinedColumns)
        {
            var inKey = candidates.Contains(row);
            row.IsPrimaryKey = inKey;
            if (inKey)
                row.AllowNulls = false;
        }

        IsModified = true;
        OnPropertyChanged(nameof(ActiveRowIsPrimaryKey));
        return true;
    }

    /// <summary>Primary key columns in grid order.</summary>
    public IReadOnlyList<TableDesignerColumn> PrimaryKeyColumns =>
        DefinedColumns.Where(row => row.IsPrimaryKey && row.ColumnName.Length > 0).ToArray();

    /// <summary>True when the designer has something to create: at least one named column (DLG-008 §7 New table).</summary>
    public bool HasNamedColumns => DefinedColumns.Any(row => row.ColumnName.Length > 0);

    /// <summary>Applies a successful save: the table takes <paramref name="tableName"/>, becomes an existing table
    /// and is no longer modified (DLG-008 §7 New table 4, §11 #7).</summary>
    public void CompleteSave(string tableName, IReadOnlyDictionary<string, string>? defaultConstraints = null)
    {
        if (IsNewTable)
            TableName = tableName;
        Baseline ??= new TableDesignerBaseline(this);
        Baseline.AcceptChanges(defaultConstraints);
        AcceptRelationshipChanges();
        IsNewTable = false;
        AcceptIndexAndCheckChanges();
        IsModified = false;
    }

    private IEnumerable<TableDesignerColumn> PrimaryKeyCandidates()
    {
        var any = false;
        for (var i = 0; i < Rows.Count; i++)
        {
            var row = Rows[i];
            if (row.IsSelected && IsKeyable(row))
            {
                any = true;
                yield return row;
            }
        }

        if (!any && ActiveRow is { } active && IsKeyable(active))
            yield return active;

        static bool IsKeyable(TableDesignerColumn row) =>
            !row.IsPlaceholder && row.ColumnName.Length > 0 && !row.IsComputed;
    }

    /// <summary>Sets Default Value or Binding (DLG-008 §5).</summary>
    public TableDesignerEditResult SetDefaultValue(int rowIndex, string? value) =>
        Update(rowIndex, row => row.DefaultValue, (row, v) => row.DefaultValue = v, (value ?? string.Empty).Trim());

    /// <summary>Sets the collation; blank or the database-default marker clears it (DLG-008 §5).</summary>
    public TableDesignerEditResult SetCollation(int rowIndex, string? collation)
    {
        var trimmed = collation?.Trim();
        var normalized = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        if (normalized != null && GetDefinedRow(rowIndex) is { DataTypeSpec: var spec } &&
            !TableDesignerDataTypeCatalog.SupportsCollation(spec))
            return TableDesignerEditResult.Ok;
        return Update(rowIndex, row => row.Collation, (row, v) => row.Collation = v, normalized);
    }

    /// <summary>Sets the Computed Column Specification (Formula) (DLG-008 §5).</summary>
    public TableDesignerEditResult SetComputedFormula(int rowIndex, string? formula)
    {
        var result = Update(rowIndex, row => row.ComputedFormula, (row, v) => row.ComputedFormula = v,
            (formula ?? string.Empty).Trim());
        if (GetDefinedRow(rowIndex) is { IsComputed: false } row && row.IsPersisted)
            row.IsPersisted = false;
        return result;
    }

    public TableDesignerEditResult SetIsPersisted(int rowIndex, bool persisted)
    {
        if (persisted && GetDefinedRow(rowIndex) is { IsComputed: false })
            return TableDesignerEditResult.Ok;
        return Update(rowIndex, row => row.IsPersisted, (row, v) => row.IsPersisted = v, persisted);
    }

    /// <summary>Sets the column Description (<c>MS_Description</c>) (DLG-008 §5).</summary>
    public TableDesignerEditResult SetDescription(int rowIndex, string? description) =>
        Update(rowIndex, row => row.Description, (row, v) => row.Description = v, description ?? string.Empty);

    /// <summary>Sets (Is Identity). Only integer and zero-scale decimal/numeric columns qualify; one
    /// identity column per table, so another identity column is cleared; identity unchecks Allow Nulls
    /// (DLG-008 §5).</summary>
    public TableDesignerEditResult SetIsIdentity(int rowIndex, bool isIdentity)
    {
        if (GetDefinedRow(rowIndex) is not { } row)
            return TableDesignerEditResult.Ok;
        if (row.IsIdentity == isIdentity)
            return TableDesignerEditResult.Ok;
        if (isIdentity && !TableDesignerDataTypeCatalog.SupportsIdentity(row.DataTypeSpec))
            return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.IdentityNotAllowed, row.DataType);

        if (isIdentity)
        {
            foreach (var other in DefinedColumns)
                other.IsIdentity = false;
            row.AllowNulls = false;
        }

        row.IsIdentity = isIdentity;
        IsModified = true;
        return TableDesignerEditResult.Ok;
    }

    /// <summary>Sets Identity Seed; blank means 1 (DLG-008 §5, documented).</summary>
    public TableDesignerEditResult SetIdentitySeed(int rowIndex, string? value) =>
        SetIdentityValue(rowIndex, value, row => row.IdentitySeed, (row, v) => row.IdentitySeed = v, allowZero: true);

    /// <summary>Sets Identity Increment; blank means 1 (DLG-008 §5, documented).</summary>
    public TableDesignerEditResult SetIdentityIncrement(int rowIndex, string? value) =>
        SetIdentityValue(rowIndex, value, row => row.IdentityIncrement, (row, v) => row.IdentityIncrement = v, allowZero: false);

    public TableDesignerEditResult SetIsSparse(int rowIndex, bool sparse) =>
        Update(rowIndex, row => row.IsSparse, (row, v) => row.IsSparse = v, sparse);

    /// <summary>Sets RowGuid; uniqueidentifier columns only (DLG-008 §5).</summary>
    public TableDesignerEditResult SetIsRowGuid(int rowIndex, bool rowGuid)
    {
        if (rowGuid && GetDefinedRow(rowIndex) is { } row && !TableDesignerDataTypeCatalog.SupportsRowGuid(row.DataTypeSpec))
            return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.RowGuidNotAllowed, row.DataType);
        return Update(rowIndex, r => r.IsRowGuid, (r, v) => r.IsRowGuid = v, rowGuid);
    }

    /// <summary>Applies a Length, Precision or Scale edit from Column Properties by rebuilding the type text
    /// and committing it like a grid edit (DLG-008 §5).</summary>
    public TableDesignerEditResult SetTypeArgument(int rowIndex, TableDesignerTypeArgument argument, string? value)
    {
        if (GetDefinedRow(rowIndex) is not { DataTypeSpec: { } spec })
            return TableDesignerEditResult.Ok;
        var text = TableDesignerDataTypeCatalog.WithArgument(spec, argument, value);
        return text == null
            ? TableDesignerEditResult.Fail(TableDesignerEditErrorKind.InvalidDataType, value)
            : CommitDataType(rowIndex, text);
    }

    private TableDesignerEditResult SetIdentityValue(
        int rowIndex, string? value, Func<TableDesignerColumn, long> get, Action<TableDesignerColumn, long> set, bool allowZero)
    {
        var trimmed = value?.Trim();
        long parsed;
        if (string.IsNullOrEmpty(trimmed))
            parsed = DefaultIdentityValue;
        else if (!long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out parsed) ||
                 (!allowZero && parsed == 0))
            return TableDesignerEditResult.Fail(TableDesignerEditErrorKind.InvalidIdentityValue, trimmed);
        return Update(rowIndex, get, set, parsed);
    }

    private TableDesignerColumn? GetDefinedRow(int rowIndex) =>
        rowIndex >= 0 && rowIndex < Rows.Count && !Rows[rowIndex].IsPlaceholder ? Rows[rowIndex] : null;

    private TableDesignerEditResult Update<T>(
        int rowIndex, Func<TableDesignerColumn, T> get, Action<TableDesignerColumn, T> set, T value)
    {
        if (GetDefinedRow(rowIndex) is not { } row || EqualityComparer<T>.Default.Equals(get(row), value))
            return TableDesignerEditResult.Ok;
        set(row, value);
        IsModified = true;
        return TableDesignerEditResult.Ok;
    }

    private static TableDesignerColumn CreatePlaceholderRow() => new() { IsPlaceholder = true };

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
