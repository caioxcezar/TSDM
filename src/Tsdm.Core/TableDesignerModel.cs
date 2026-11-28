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
    InvalidDataType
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
public sealed class TableDesignerModel : INotifyPropertyChanged
{
    public const int MaxColumnNameLength = 128;
    public const string DefaultSchemaName = "dbo";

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
        _schemaName = schemaName.Trim();
        _tableName = tableName.Trim();
        _isNewTable = isNewTable;

        if (userDefinedTypes != null)
            SetUserDefinedTypes(userDefinedTypes);

        Rows.Add(CreatePlaceholderRow());
        Rows[0].IsSelected = true;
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
        var changed = !string.Equals(row.DataType, formatted, StringComparison.Ordinal);
        row.DataType = formatted;
        row.DataTypeSpec = spec;

        if (!row.IsPlaceholder && changed)
            IsModified = true;

        return TableDesignerEditResult.Ok;
    }

    /// <summary>Updates the <c>Allow Nulls</c> value for <paramref name="rowIndex"/>.</summary>
    public void SetAllowNulls(int rowIndex, bool allowNulls)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
            return;

        var row = Rows[rowIndex];
        if (row.IsPrimaryKey && allowNulls)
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

    private static TableDesignerColumn CreatePlaceholderRow() => new() { IsPlaceholder = true };

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
