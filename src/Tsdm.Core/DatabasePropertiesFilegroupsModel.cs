using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>Filegroup storage kind from <c>sys.filegroups.type</c> (DLG-004 §4, §9).</summary>
public enum DatabaseFilegroupKind
{
    Rows,
    Filestream,
    MemoryOptimized
}

/// <summary>One existing filegroup loaded from <c>sys.filegroups</c> (DLG-004 §4, §9).</summary>
public sealed record DatabaseFilegroupSnapshot(
    int DataSpaceId,
    string Name,
    DatabaseFilegroupKind Kind,
    int FileCount,
    bool IsReadOnly,
    bool IsDefault,
    bool AutogrowAllFiles,
    bool IsPrimary);

/// <summary>Filegroups page snapshot loaded on first visit (DLG-004 §4, §9).</summary>
public sealed record DatabaseFilegroupsSnapshot(
    string DatabaseName,
    IReadOnlyList<DatabaseFilegroupSnapshot> Filegroups);

/// <summary>Validation error kinds for the Database Properties Filegroups page (DLG-004 §4, §7).</summary>
public enum DatabaseFilegroupsValidationErrorKind
{
    EmptyName,
    NameTooLong,
    ReservedName,
    DuplicateName,
    EmptyFilegroupCannotChangeProperties
}

/// <summary>Structured validation error returned by <see cref="DatabasePropertiesFilegroupsModel.Validate"/>.</summary>
public sealed record DatabaseFilegroupsValidationError(
    DatabaseFilegroupsValidationErrorKind Kind,
    int? RowIndex = null,
    string? Detail = null);

/// <summary>One row in a Database Properties Filegroups grid (DLG-004 §4).</summary>
public sealed class DatabasePropertiesFilegroupRow : INotifyPropertyChanged
{
    private string _name;
    private int _fileCount;
    private bool _isReadOnly;
    private bool _isDefault;
    private bool _autogrowAllFiles;

    internal DatabasePropertiesFilegroupRow(
        bool isExisting,
        bool isPrimary,
        DatabaseFilegroupKind kind,
        string name,
        int fileCount,
        bool isReadOnly,
        bool isDefault,
        bool autogrowAllFiles)
    {
        IsExisting = isExisting;
        IsPrimary = isPrimary;
        Kind = kind;
        _fileCount = Math.Max(0, fileCount);
        OriginalName = name;
        OriginalIsReadOnly = isReadOnly;
        OriginalIsDefault = isDefault;
        OriginalAutogrowAllFiles = autogrowAllFiles;
        _name = name;
        _isReadOnly = isReadOnly;
        _isDefault = isDefault;
        _autogrowAllFiles = autogrowAllFiles;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Stable row identity used to preserve file assignments across renames.</summary>
    public Guid Id { get; } = Guid.NewGuid();

    public bool IsExisting { get; }

    public bool IsPrimary { get; }

    public DatabaseFilegroupKind Kind { get; }

    public int FileCount => _fileCount;

    public void SetFileCount(int fileCount)
    {
        var normalized = Math.Max(0, fileCount);
        if (_fileCount == normalized)
            return;
        _fileCount = normalized;
        OnPropertyChanged(nameof(FileCount));
    }

    public string OriginalName { get; }

    public bool OriginalIsReadOnly { get; }

    public bool OriginalIsDefault { get; }

    public bool OriginalAutogrowAllFiles { get; }

    /// <summary>Only non-PRIMARY Rows filegroups can be renamed.</summary>
    public bool CanEditName => Kind == DatabaseFilegroupKind.Rows && !IsPrimary;

    /// <summary>SQL Server does not allow setting the PRIMARY filegroup read-only.</summary>
    public bool CanEditReadOnly => Kind == DatabaseFilegroupKind.Rows && !IsPrimary;

    public bool CanEditDefault => Kind == DatabaseFilegroupKind.Rows;

    public bool CanEditAutogrowAllFiles => Kind == DatabaseFilegroupKind.Rows;

    /// <summary>Only non-PRIMARY Rows filegroups can be removed.</summary>
    public bool CanRemove => Kind == DatabaseFilegroupKind.Rows && !IsPrimary;

    public string Name
    {
        get => _name;
        set
        {
            if (!CanEditName)
                return;
            var next = value ?? string.Empty;
            if (string.Equals(_name, next, StringComparison.Ordinal))
                return;
            _name = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsRenamed));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (!CanEditReadOnly || _isReadOnly == value)
                return;
            _isReadOnly = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool IsDefault
    {
        get => _isDefault;
        set
        {
            if (!CanEditDefault || _isDefault == value)
                return;
            _isDefault = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool AutogrowAllFiles
    {
        get => _autogrowAllFiles;
        set
        {
            if (!CanEditAutogrowAllFiles || _autogrowAllFiles == value)
                return;
            _autogrowAllFiles = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool IsRenamed =>
        IsExisting && !string.Equals(_name.Trim(), OriginalName, StringComparison.Ordinal);

    public bool HasChanges =>
        Kind == DatabaseFilegroupKind.Rows &&
        (!IsExisting || IsRenamed || _isReadOnly != OriginalIsReadOnly ||
         _isDefault != OriginalIsDefault || _autogrowAllFiles != OriginalAutogrowAllFiles);

    internal void SetDefaultInternal(bool value)
    {
        if (_isDefault == value)
            return;
        _isDefault = value;
        OnPropertyChanged(nameof(IsDefault));
        OnPropertyChanged(nameof(HasChanges));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>State, validation, and T-SQL generator for the Database Properties Filegroups page (DLG-004 §4, §7, §9).</summary>
public sealed class DatabasePropertiesFilegroupsModel : INotifyPropertyChanged
{
    /// <summary>SQL Server maximum identifier length for a filegroup name (128 characters).</summary>
    public const int MaxFilegroupNameLength = 128;

    /// <summary>Filegroup name reserved by SQL Server (error 5051).</summary>
    public const string ReservedDefaultFilegroupName = "DEFAULT";

    /// <summary>Filegroup name reserved by SQL Server in CREATE DATABASE.</summary>
    public const string ReservedPrimaryLogFilegroupName = "PRIMARY_LOG";

    /// <summary>Returns true when <paramref name="name"/> matches a SQL Server reserved filegroup name.
    /// When <paramref name="includeCreateDatabaseReserved"/> is true (New Database), also rejects
    /// <c>PRIMARY_LOG</c>, which SQL Server reserves in <c>CREATE DATABASE</c>.</summary>
    public static bool IsReservedFilegroupName(string? name, bool includeCreateDatabaseReserved = false)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var trimmed = name.Trim();
        if (string.Equals(trimmed, ReservedDefaultFilegroupName, StringComparison.OrdinalIgnoreCase))
            return true;

        return includeCreateDatabaseReserved &&
               string.Equals(trimmed, ReservedPrimaryLogFilegroupName, StringComparison.OrdinalIgnoreCase);
    }

    private readonly List<string> _removedExistingFilegroups = [];
    private string _databaseName = string.Empty;
    private bool _isLoaded;
    private bool _isOffline;
    private bool _updatingDefault;
    private DatabasePropertiesFilegroupRow? _selectedRow;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the list of Rows filegroup names changes so the Files page dropdown can stay in sync.</summary>
    public event EventHandler? FilegroupNamesChanged;

    public string DatabaseName => _databaseName;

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

    public ObservableCollection<DatabasePropertiesFilegroupRow> RowsFilegroups { get; } = [];

    /// <summary>Read-only FILESTREAM filegroups; shown only when present (DLG-004 §4).</summary>
    public ObservableCollection<DatabasePropertiesFilegroupRow> FilestreamFilegroups { get; } = [];

    /// <summary>Read-only memory-optimized data filegroups; shown only when present (DLG-004 §4).</summary>
    public ObservableCollection<DatabasePropertiesFilegroupRow> MemoryOptimizedFilegroups { get; } = [];

    public bool HasFilestreamFilegroups => FilestreamFilegroups.Count > 0;

    public bool HasMemoryOptimizedFilegroups => MemoryOptimizedFilegroups.Count > 0;

    public IReadOnlyList<string> RemovedExistingFilegroups => _removedExistingFilegroups;

    public DatabasePropertiesFilegroupRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            var normalized = value is not null && RowsFilegroups.Contains(value) ? value : null;
            if (ReferenceEquals(_selectedRow, normalized))
                return;
            _selectedRow = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanRemoveSelectedRow));
        }
    }

    public bool CanRemoveSelectedRow => _selectedRow is { CanRemove: true };

    public bool HasChanges =>
        !_isOffline &&
        _isLoaded &&
        (_removedExistingFilegroups.Count > 0 || RowsFilegroups.Any(row => row.HasChanges));

    public void Load(DatabaseFilegroupsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _databaseName = snapshot.DatabaseName;
        _removedExistingFilegroups.Clear();
        RowsFilegroups.Clear();
        FilestreamFilegroups.Clear();
        MemoryOptimizedFilegroups.Clear();

        foreach (var fg in snapshot.Filegroups)
        {
            var row = new DatabasePropertiesFilegroupRow(
                isExisting: true,
                isPrimary: fg.IsPrimary,
                kind: fg.Kind,
                name: fg.Name,
                fileCount: fg.FileCount,
                isReadOnly: fg.IsReadOnly,
                isDefault: fg.IsDefault,
                autogrowAllFiles: fg.AutogrowAllFiles);

            switch (fg.Kind)
            {
                case DatabaseFilegroupKind.Filestream:
                    FilestreamFilegroups.Add(row);
                    break;
                case DatabaseFilegroupKind.MemoryOptimized:
                    MemoryOptimizedFilegroups.Add(row);
                    break;
                default:
                    AttachRow(row);
                    RowsFilegroups.Add(row);
                    break;
            }
        }

        _isLoaded = true;
        SelectedRow = RowsFilegroups.Count > 0 ? RowsFilegroups[0] : null;
        OnPropertyChanged(nameof(DatabaseName));
        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(HasFilestreamFilegroups));
        OnPropertyChanged(nameof(HasMemoryOptimizedFilegroups));
        OnPropertyChanged(nameof(HasChanges));
        FilegroupNamesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Appends a new unsaved Rows filegroup and selects it (DLG-004 §4, DLG-005 §5).</summary>
    public DatabasePropertiesFilegroupRow AddFilegroup(
        string? name = null,
        bool isReadOnly = false,
        bool isDefault = false,
        bool autogrowAllFiles = false)
    {
        var row = new DatabasePropertiesFilegroupRow(
            isExisting: false,
            isPrimary: false,
            kind: DatabaseFilegroupKind.Rows,
            name: name ?? string.Empty,
            fileCount: 0,
            isReadOnly: isReadOnly,
            isDefault: false,
            autogrowAllFiles: autogrowAllFiles);
        AttachRow(row);
        RowsFilegroups.Add(row);
        if (isDefault)
            EnsureSingleDefault(row);
        SelectedRow = row;
        OnPropertyChanged(nameof(HasChanges));
        FilegroupNamesChanged?.Invoke(this, EventArgs.Empty);
        return row;
    }

    /// <summary>Updates the displayed file count on every Rows filegroup (used by New Database).</summary>
    public void UpdateFileCounts(Func<string, int> countForFilegroup)
    {
        ArgumentNullException.ThrowIfNull(countForFilegroup);
        foreach (var row in RowsFilegroups)
        {
            var trimmed = row.Name.Trim();
            row.SetFileCount(trimmed.Length > 0 ? countForFilegroup(trimmed) : 0);
        }
    }

    /// <summary>Updates the displayed file count on every Rows filegroup by row identity (used by New Database).</summary>
    public void UpdateFileCounts(Func<DatabasePropertiesFilegroupRow, int> countForRow)
    {
        ArgumentNullException.ThrowIfNull(countForRow);
        foreach (var row in RowsFilegroups)
            row.SetFileCount(countForRow(row));
    }

    /// <summary>Removes the selected Rows filegroup unless it is PRIMARY (DLG-004 §4).</summary>
    public bool RemoveSelectedFilegroup()
    {
        if (_selectedRow is not { CanRemove: true } target)
            return false;

        var index = RowsFilegroups.IndexOf(target);
        if (index < 0)
            return false;

        var wasDefault = target.IsDefault;
        if (target.IsExisting)
            _removedExistingFilegroups.Add(target.OriginalName);

        RowsFilegroups.RemoveAt(index);

        if (wasDefault)
        {
            var fallback = RowsFilegroups.FirstOrDefault(r => r.IsPrimary) ?? RowsFilegroups.FirstOrDefault();
            if (fallback is not null)
                EnsureSingleDefault(fallback);
        }

        SelectedRow = index < RowsFilegroups.Count
            ? RowsFilegroups[index]
            : (RowsFilegroups.Count > 0 ? RowsFilegroups[^1] : null);
        OnPropertyChanged(nameof(HasChanges));
        FilegroupNamesChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Returns the current non-empty Rows filegroup names for the Files page dropdown.</summary>
    public IReadOnlyList<string> GetRowsFilegroupNames()
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in RowsFilegroups)
        {
            var trimmed = row.Name.Trim();
            if (trimmed.Length > 0 && seen.Add(trimmed))
                names.Add(trimmed);
        }

        return names.Count > 0 ? names : ["PRIMARY"];
    }

    /// <summary>When true (New Database), rejects changing properties that SQL Server forbids on empty filegroups (error 5050).</summary>
    public bool RequireFilesForPropertyChanges { get; set; }

    /// <summary>When true (New Database), also rejects filegroup names reserved only in <c>CREATE DATABASE</c> (such as <c>PRIMARY_LOG</c>).</summary>
    public bool RejectCreateDatabaseReservedNames { get; set; }

    /// <summary>Validates all Rows filegroup names (DLG-004 §4, §7).</summary>
    public DatabaseFilegroupsValidationError? Validate()
    {
        if (!_isLoaded || _isOffline)
            return null;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fg in FilestreamFilegroups.Concat(MemoryOptimizedFilegroups))
        {
            var existingName = fg.Name.Trim();
            if (existingName.Length > 0)
                seen.Add(existingName);
        }

        for (var i = 0; i < RowsFilegroups.Count; i++)
        {
            var row = RowsFilegroups[i];
            var name = row.Name.Trim();
            if (name.Length == 0)
                return new DatabaseFilegroupsValidationError(DatabaseFilegroupsValidationErrorKind.EmptyName, RowIndex: i);

            if (name.Length > MaxFilegroupNameLength)
                return new DatabaseFilegroupsValidationError(DatabaseFilegroupsValidationErrorKind.NameTooLong, RowIndex: i, Detail: name);

            if (!row.IsPrimary && IsReservedFilegroupName(name, includeCreateDatabaseReserved: RejectCreateDatabaseReservedNames))
                return new DatabaseFilegroupsValidationError(DatabaseFilegroupsValidationErrorKind.ReservedName, RowIndex: i, Detail: name);

            if (!seen.Add(name))
                return new DatabaseFilegroupsValidationError(DatabaseFilegroupsValidationErrorKind.DuplicateName, RowIndex: i, Detail: name);

            if (RequireFilesForPropertyChanges &&
                !row.IsPrimary &&
                row.FileCount <= 0 &&
                (row.IsReadOnly || row.IsDefault || row.AutogrowAllFiles))
            {
                return new DatabaseFilegroupsValidationError(
                    DatabaseFilegroupsValidationErrorKind.EmptyFilegroupCannotChangeProperties,
                    RowIndex: i,
                    Detail: name);
            }
        }

        return null;
    }

    /// <summary>Builds <c>ADD FILEGROUP</c> statements (run before file adds in DLG-004 §7.2).</summary>
    public IReadOnlyList<string> BuildAddBatches()
    {
        if (!HasChanges || string.IsNullOrWhiteSpace(_databaseName))
            return [];

        var dbQuoted = QuoteIdentifier(_databaseName);
        var batches = new List<string>();
        foreach (var row in RowsFilegroups.Where(r => !r.IsExisting))
        {
            var name = row.Name.Trim();
            if (name.Length > 0)
                batches.Add($"ALTER DATABASE {dbQuoted} ADD FILEGROUP {QuoteIdentifier(name)};");
        }

        return batches;
    }

    /// <summary>Builds <c>MODIFY FILEGROUP</c> statements (run after file adds in DLG-004 §7.2).</summary>
    public IReadOnlyList<string> BuildModifyBatches()
    {
        if (!HasChanges || string.IsNullOrWhiteSpace(_databaseName))
            return [];

        var dbQuoted = QuoteIdentifier(_databaseName);
        var batches = new List<string>();

        foreach (var row in RowsFilegroups.Where(r => r.HasChanges))
        {
            var targetName = row.Name.Trim();
            if (targetName.Length == 0)
                continue;

            var originalQuoted = QuoteIdentifier(row.OriginalName);
            var targetQuoted = QuoteIdentifier(targetName);

            // Switch from READ_ONLY to READ_WRITE first so rename/autogrow/default succeed.
            if (row.IsExisting && row.OriginalIsReadOnly && !row.IsReadOnly)
            {
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {originalQuoted} READ_WRITE;");
            }

            if (row.IsRenamed)
            {
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {originalQuoted} NAME = {targetQuoted};");
            }

            var autogrowChanged = row.IsExisting
                ? row.AutogrowAllFiles != row.OriginalAutogrowAllFiles
                : row.AutogrowAllFiles;
            if (autogrowChanged)
            {
                var option = row.AutogrowAllFiles ? "AUTOGROW_ALL_FILES" : "AUTOGROW_SINGLE_FILE";
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {targetQuoted} {option};");
            }

            var setDefault = row.IsDefault && (!row.IsExisting || !row.OriginalIsDefault);
            if (setDefault)
            {
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {targetQuoted} DEFAULT;");
            }

            var setReadOnly = row.IsReadOnly && (!row.IsExisting || !row.OriginalIsReadOnly);
            if (setReadOnly)
            {
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {targetQuoted} READ_ONLY;");
            }
        }

        return batches;
    }

    /// <summary>Builds <c>REMOVE FILEGROUP</c> statements (run after file removes in DLG-004 §7.2).</summary>
    public IReadOnlyList<string> BuildRemoveBatches()
    {
        if (!HasChanges || string.IsNullOrWhiteSpace(_databaseName))
            return [];

        var dbQuoted = QuoteIdentifier(_databaseName);
        var batches = new List<string>();
        foreach (var removed in _removedExistingFilegroups)
        {
            batches.Add($"ALTER DATABASE {dbQuoted} REMOVE FILEGROUP {QuoteIdentifier(removed)};");
        }

        return batches;
    }

    /// <summary>Builds post-<c>CREATE DATABASE</c> filegroup batches for New Database (DLG-005 §4, §9).
    /// Filegroups already created inline inside <c>CREATE DATABASE</c> are skipped for <c>ADD FILEGROUP</c>.</summary>
    public IReadOnlyList<string> BuildPostCreateBatches(string databaseName, IReadOnlySet<string> createdInCreateDatabase)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(createdInCreateDatabase);

        if (!_isLoaded || _isOffline)
            return [];

        var dbQuoted = QuoteIdentifier(databaseName.Trim());
        var batches = new List<string>();

        foreach (var row in RowsFilegroups)
        {
            var name = row.Name.Trim();
            if (name.Length == 0)
                continue;

            var fgQuoted = QuoteIdentifier(name);
            if (!row.IsPrimary && !createdInCreateDatabase.Contains(name))
                batches.Add($"ALTER DATABASE {dbQuoted} ADD FILEGROUP {fgQuoted};");

            if (row.AutogrowAllFiles)
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {fgQuoted} AUTOGROW_ALL_FILES;");

            if (!row.IsPrimary && row.IsDefault)
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {fgQuoted} DEFAULT;");

            if (!row.IsPrimary && row.IsReadOnly)
                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILEGROUP {fgQuoted} READ_ONLY;");
        }

        return batches;
    }

    /// <summary>Builds all filegroup T-SQL batches in add → modify → remove order.</summary>
    public IReadOnlyList<string> BuildBatches() =>
        [.. BuildAddBatches(), .. BuildModifyBatches(), .. BuildRemoveBatches()];

    /// <summary>Builds the runnable T-SQL script separated by <c>GO</c>.</summary>
    public string? BuildScript() => DatabasePropertiesModel.FormatScript(BuildBatches());

    private void AttachRow(DatabasePropertiesFilegroupRow row)
    {
        row.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DatabasePropertiesFilegroupRow.IsDefault) && !_updatingDefault)
            {
                if (row.IsDefault)
                {
                    EnsureSingleDefault(row);
                }
                else if (RowsFilegroups.All(r => !r.IsDefault))
                {
                    var fallback = row.IsPrimary
                        ? row
                        : (RowsFilegroups.FirstOrDefault(r => r.IsPrimary) ?? row);
                    EnsureSingleDefault(fallback);
                }
            }

            if (args.PropertyName == nameof(DatabasePropertiesFilegroupRow.Name))
                FilegroupNamesChanged?.Invoke(this, EventArgs.Empty);

            OnPropertyChanged(nameof(HasChanges));
        };
    }

    private void EnsureSingleDefault(DatabasePropertiesFilegroupRow defaultRow)
    {
        _updatingDefault = true;
        try
        {
            foreach (var row in RowsFilegroups)
                row.SetDefaultInternal(ReferenceEquals(row, defaultRow));
        }
        finally
        {
            _updatingDefault = false;
        }
    }

    private static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
