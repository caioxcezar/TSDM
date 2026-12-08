using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>One existing database-level extended property from <c>sys.extended_properties WHERE class = 0</c> (DLG-004 §4, §9).</summary>
public sealed record DatabaseExtendedPropertySnapshot(string Name, string Value);

/// <summary>Extended Properties page snapshot loaded on first visit (DLG-004 §4, §9).</summary>
public sealed record DatabaseExtendedPropertiesSnapshot(
    string DatabaseName,
    string CollationName,
    IReadOnlyList<DatabaseExtendedPropertySnapshot> Properties);

/// <summary>Validation error kinds for the Database Properties Extended Properties page (DLG-004 §4, §7).</summary>
public enum DatabaseExtendedPropertiesValidationErrorKind
{
    EmptyName,
    DuplicateName
}

/// <summary>Structured validation error returned by <see cref="DatabasePropertiesExtendedPropertiesModel.Validate"/>.</summary>
public sealed record DatabaseExtendedPropertiesValidationError(
    DatabaseExtendedPropertiesValidationErrorKind Kind,
    int? RowIndex = null,
    string? Detail = null);

/// <summary>One Name/Value row on the Database Properties Extended Properties page (DLG-004 §4).</summary>
public sealed class DatabasePropertiesExtendedPropertyRow : INotifyPropertyChanged
{
    private string _name;
    private string _value;

    internal DatabasePropertiesExtendedPropertyRow(bool isExisting, string name, string value)
    {
        IsExisting = isExisting;
        OriginalName = name;
        OriginalValue = value;
        _name = name;
        _value = value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsExisting { get; }

    public string OriginalName { get; }

    public string OriginalValue { get; }

    public string Name
    {
        get => _name;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_name, next, StringComparison.Ordinal))
                return;
            _name = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsRenamed));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public string Value
    {
        get => _value;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_value, next, StringComparison.Ordinal))
                return;
            _value = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsValueChanged));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool IsEmpty => _name.Length == 0 && _value.Length == 0;

    public bool IsRenamed =>
        IsExisting && !string.Equals(_name.Trim(), OriginalName, StringComparison.Ordinal);

    public bool IsValueChanged =>
        IsExisting && !string.Equals(_value, OriginalValue, StringComparison.Ordinal);

    public bool HasChanges =>
        (!IsExisting && !IsEmpty) || IsRenamed || IsValueChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>State, validation, and T-SQL generator for the Database Properties Extended Properties page (DLG-004 §4, §7, §9, #8).</summary>
public sealed class DatabasePropertiesExtendedPropertiesModel : INotifyPropertyChanged
{
    private readonly List<string> _deletedExistingProperties = [];
    private string _databaseName = string.Empty;
    private string _collationName = string.Empty;
    private bool _isLoaded;
    private bool _isOffline;
    private DatabasePropertiesExtendedPropertyRow? _selectedProperty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string DatabaseName => _databaseName;

    public string CollationName => _collationName;

    public bool IsLoaded => _isLoaded;

    public bool IsOffline
    {
        get => _isOffline;
        set
        {
            if (_isOffline == value)
                return;
            _isOffline = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    /// <summary>Properties shown in the grid; always ends with a trailing empty row for inline entry (DLG-004 §4).</summary>
    public ObservableCollection<DatabasePropertiesExtendedPropertyRow> Properties { get; } = [];

    public IReadOnlyList<string> DeletedExistingProperties => _deletedExistingProperties;

    public DatabasePropertiesExtendedPropertyRow? SelectedProperty
    {
        get => _selectedProperty;
        set
        {
            var normalized = value is not null && Properties.Contains(value) ? value : null;
            if (ReferenceEquals(_selectedProperty, normalized))
                return;
            _selectedProperty = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanDeleteSelectedProperty));
        }
    }

    public bool CanDeleteSelectedProperty =>
        _selectedProperty is not null && !IsTrailingPlaceholder(_selectedProperty);

    public bool IsTrailingPlaceholder(DatabasePropertiesExtendedPropertyRow row) =>
        Properties.Count > 0 && ReferenceEquals(row, Properties[^1]) && !row.IsExisting && row.IsEmpty;

    public bool HasChanges =>
        !_isOffline &&
        _isLoaded &&
        (_deletedExistingProperties.Count > 0 ||
         Properties.Any(row => !IsTrailingPlaceholder(row) && row.HasChanges));

    public void Load(DatabaseExtendedPropertiesSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _databaseName = snapshot.DatabaseName;
        _collationName = snapshot.CollationName;
        _deletedExistingProperties.Clear();
        Properties.Clear();

        foreach (var prop in snapshot.Properties)
        {
            var row = new DatabasePropertiesExtendedPropertyRow(
                isExisting: true,
                name: prop.Name,
                value: prop.Value);
            AttachRow(row);
            Properties.Add(row);
        }

        EnsureTrailingPlaceholder();
        _isLoaded = true;
        SelectedProperty = Properties.Count > 0 ? Properties[0] : null;
        OnPropertyChanged(nameof(DatabaseName));
        OnPropertyChanged(nameof(CollationName));
        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanDeleteSelectedProperty));
    }

    /// <summary>Populates the trailing new row with a property name and value and appends a fresh trailing row.</summary>
    public DatabasePropertiesExtendedPropertyRow AddProperty(string name, string value = "")
    {
        EnsureTrailingPlaceholder();
        var row = Properties[^1];
        row.Name = name ?? string.Empty;
        row.Value = value ?? string.Empty;
        SelectedProperty = row;
        return row;
    }

    /// <summary>Deletes the selected property row unless it is the empty trailing new-row placeholder.</summary>
    public bool DeleteSelectedProperty()
    {
        if (_selectedProperty is null || IsTrailingPlaceholder(_selectedProperty))
            return false;

        var target = _selectedProperty;
        var index = Properties.IndexOf(target);
        if (index < 0)
            return false;

        if (target.IsExisting)
            _deletedExistingProperties.Add(target.OriginalName);

        Properties.RemoveAt(index);
        EnsureTrailingPlaceholder();
        SelectedProperty = index < Properties.Count
            ? Properties[index]
            : (Properties.Count > 0 ? Properties[^1] : null);
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanDeleteSelectedProperty));
        return true;
    }

    /// <summary>Validates all active (non-placeholder) extended property rows (DLG-004 §4, §7).</summary>
    public DatabaseExtendedPropertiesValidationError? Validate()
    {
        if (!_isLoaded || _isOffline)
            return null;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < Properties.Count; i++)
        {
            var row = Properties[i];
            if (IsTrailingPlaceholder(row))
                continue;

            var name = row.Name.Trim();
            if (name.Length == 0)
                return new DatabaseExtendedPropertiesValidationError(DatabaseExtendedPropertiesValidationErrorKind.EmptyName, RowIndex: i);

            if (!seen.Add(name))
                return new DatabaseExtendedPropertiesValidationError(DatabaseExtendedPropertiesValidationErrorKind.DuplicateName, RowIndex: i, Detail: name);
        }

        return null;
    }

    /// <summary>Builds <c>USE [db]; EXEC sys.sp_{drop,update,add}extendedproperty</c> batches (DLG-004 §7.2, §9).</summary>
    public IReadOnlyList<string> BuildBatches()
    {
        if (!HasChanges || string.IsNullOrWhiteSpace(_databaseName))
            return [];

        var dbQuoted = QuoteIdentifier(_databaseName);
        var batches = new List<string>();

        // 1. Drop deleted existing properties first so re-adding or swapping names never collides.
        foreach (var deletedName in _deletedExistingProperties)
        {
            batches.Add($"USE {dbQuoted}; EXEC sys.sp_dropextendedproperty @name = N{QuoteString(deletedName)};");
        }

        // 2. Drop the old names of renamed existing properties before adding their replacements.
        foreach (var row in Properties.Where(r => !IsTrailingPlaceholder(r) && r.IsRenamed))
        {
            batches.Add($"USE {dbQuoted}; EXEC sys.sp_dropextendedproperty @name = N{QuoteString(row.OriginalName)};");
        }

        // 3. Update value-changed existing properties and add new or renamed properties.
        foreach (var row in Properties)
        {
            if (IsTrailingPlaceholder(row) || !row.HasChanges)
                continue;

            var name = row.Name.Trim();
            if (name.Length == 0)
                continue;

            if (row.IsExisting && !row.IsRenamed)
            {
                batches.Add(
                    $"USE {dbQuoted}; EXEC sys.sp_updateextendedproperty @name = N{QuoteString(name)}, @value = N{QuoteString(row.Value)};");
            }
            else
            {
                batches.Add(
                    $"USE {dbQuoted}; EXEC sys.sp_addextendedproperty @name = N{QuoteString(name)}, @value = N{QuoteString(row.Value)};");
            }
        }

        return batches;
    }

    /// <summary>Builds the runnable T-SQL script separated by <c>GO</c>.</summary>
    public string? BuildScript() => DatabasePropertiesModel.FormatScript(BuildBatches());

    private void EnsureTrailingPlaceholder()
    {
        if (Properties.Count > 0 && !Properties[^1].IsExisting && Properties[^1].IsEmpty)
            return;

        var placeholder = new DatabasePropertiesExtendedPropertyRow(isExisting: false, name: string.Empty, value: string.Empty);
        AttachRow(placeholder);
        Properties.Add(placeholder);
    }

    private void AttachRow(DatabasePropertiesExtendedPropertyRow row)
    {
        row.PropertyChanged += (_, _) =>
        {
            if (!row.IsExisting && !row.IsEmpty && Properties.Count > 0 && ReferenceEquals(row, Properties[^1]))
                EnsureTrailingPlaceholder();

            OnPropertyChanged(nameof(HasChanges));
            OnPropertyChanged(nameof(CanDeleteSelectedProperty));
        };
    }

    private static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static string QuoteString(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
