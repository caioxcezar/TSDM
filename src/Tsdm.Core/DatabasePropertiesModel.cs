using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Tsdm.Core;

/// <summary>Read-only summary facts shown on the Database Properties General page (DLG-004 §4, §9).</summary>
public sealed record DatabaseGeneralProperties(
    string Name,
    string Status,
    string Owner,
    DateTime? DateCreated,
    decimal? SizeMb,
    decimal? SpaceAvailableMb,
    int? NumberOfUsers,
    string CollationName,
    DateTime? LastDatabaseBackup,
    DateTime? LastDatabaseLogBackup,
    bool IsOffline,
    bool IsSystemDatabase = false);

/// <summary>One existing database file loaded from <c>sys.database_files</c> (DLG-004 §4, §9).</summary>
public sealed record DatabaseFileSnapshot(
    int FileId,
    string LogicalName,
    DatabaseFileType FileType,
    string? Filegroup,
    int SizeMb,
    DatabaseFileAutogrowth Autogrowth,
    string Path,
    string FileName,
    bool IsPrimaryData,
    bool IsPrimaryLog);

/// <summary>Files page snapshot loaded when visiting the Files page (DLG-004 §4, §5, §9).</summary>
public sealed record DatabaseFilesSnapshot(
    string DatabaseName,
    string Owner,
    IReadOnlyList<DatabaseFileSnapshot> Files,
    IReadOnlyList<string> Filegroups,
    string DefaultDataPath,
    string DefaultLogPath,
    int DefaultNewDataSizeMb,
    DatabaseFileAutogrowth DefaultNewDataAutogrowth,
    int DefaultNewLogSizeMb,
    DatabaseFileAutogrowth DefaultNewLogAutogrowth,
    bool IsOwnerReadOnly = false);

/// <summary>Dedicated database session for the Database Properties task dialog (DLG-004 §7, §9).</summary>
public interface IDatabasePropertiesSession : IAsyncDisposable, IObjectPermissionsSession
{
    Task<DatabaseGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default);

    Task<DatabaseFilesSnapshot> LoadFilesAsync(CancellationToken cancellationToken = default);

    Task<DatabaseFilegroupsSnapshot> LoadFilegroupsAsync(CancellationToken cancellationToken = default);

    Task<DatabaseOptionsSnapshot> LoadOptionsAsync(CancellationToken cancellationToken = default);

    Task<DatabaseExtendedPropertiesSnapshot> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default);

    /// <summary>Query Store page (DLG-004 §4; P2-015 §6).</summary>
    Task<DatabaseQueryStoreSnapshot> LoadQueryStoreAsync(CancellationToken cancellationToken = default);

    Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default);
}

/// <summary>Validation error kinds for the Database Properties Files page (DLG-004 §5, §7).</summary>
public enum DatabasePropertiesValidationErrorKind
{
    EmptyOwner,
    EmptyLogicalName,
    DuplicateLogicalName,
    SizeSmallerThanCurrent,
    InvalidSize,
    EmptyPath
}

/// <summary>Structured validation error returned by <see cref="DatabasePropertiesFilesModel.Validate"/>.</summary>
public sealed record DatabasePropertiesValidationError(
    DatabasePropertiesValidationErrorKind Kind,
    int? RowIndex = null,
    string? Detail = null,
    int? MinSizeMb = null);

/// <summary>One row in the Database files grid on the Database Properties Files page (DLG-004 §4, §5).</summary>
public sealed class DatabasePropertiesFileRow : INotifyPropertyChanged
{
    private readonly string _defaultDataPath;
    private readonly string _defaultLogPath;
    private string _logicalName;
    private DatabaseFileType _fileType;
    private string? _filegroup;
    private int _sizeMb;
    private DatabaseFileAutogrowth _autogrowth;
    private string _path;
    private string _fileName;

    internal DatabasePropertiesFileRow(
        bool isExisting,
        bool isPrimaryData,
        bool isPrimaryLog,
        string logicalName,
        DatabaseFileType fileType,
        string? filegroup,
        int sizeMb,
        DatabaseFileAutogrowth autogrowth,
        string path,
        string fileName,
        string defaultDataPath,
        string defaultLogPath)
    {
        IsExisting = isExisting;
        IsPrimaryData = isPrimaryData;
        IsPrimaryLog = isPrimaryLog;
        OriginalLogicalName = logicalName;
        OriginalSizeMb = sizeMb;
        OriginalAutogrowth = autogrowth;
        _logicalName = logicalName;
        _fileType = fileType;
        _filegroup = fileType == DatabaseFileType.Log ? null : (filegroup ?? "PRIMARY");
        _sizeMb = sizeMb;
        _autogrowth = autogrowth;
        _path = path;
        _fileName = fileName;
        _defaultDataPath = defaultDataPath;
        _defaultLogPath = defaultLogPath;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsExisting { get; }

    public bool IsPrimaryData { get; }

    public bool IsPrimaryLog { get; }

    /// <summary>DLG-004 §5: Primary data file and primary log file cannot be removed.</summary>
    public bool CanRemove => !IsPrimaryData && !IsPrimaryLog;

    public bool CanEditFileType => !IsExisting;

    public bool CanEditFilegroup => !IsExisting && _fileType != DatabaseFileType.Log;

    /// <summary>DLG-004 §5: The path and file name of an existing file cannot be changed.</summary>
    public bool CanEditPathAndFileName => !IsExisting;

    public string OriginalLogicalName { get; }

    public int OriginalSizeMb { get; }

    public DatabaseFileAutogrowth OriginalAutogrowth { get; }

    public string LogicalName
    {
        get => _logicalName;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_logicalName, next, StringComparison.Ordinal))
                return;
            _logicalName = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveFileName));
            OnPropertyChanged(nameof(PlaceholderFileName));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public DatabaseFileType FileType
    {
        get => _fileType;
        set
        {
            if (IsExisting || _fileType == value)
                return;

            var wasLog = _fileType == DatabaseFileType.Log;
            var isLog = value == DatabaseFileType.Log;
            _fileType = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanEditFilegroup));
            OnPropertyChanged(nameof(DefaultExtension));
            OnPropertyChanged(nameof(EffectiveFileName));
            OnPropertyChanged(nameof(PlaceholderFileName));
            OnPropertyChanged(nameof(HasChanges));

            if (isLog)
            {
                Filegroup = null;
                if (string.Equals(_path, _defaultDataPath, StringComparison.Ordinal))
                    Path = _defaultLogPath;
            }
            else if (wasLog)
            {
                Filegroup = "PRIMARY";
                if (string.Equals(_path, _defaultLogPath, StringComparison.Ordinal))
                    Path = _defaultDataPath;
            }
        }
    }

    public string? Filegroup
    {
        get => _filegroup;
        set
        {
            if (IsExisting)
                return;

            var next = _fileType == DatabaseFileType.Log
                ? null
                : (string.IsNullOrWhiteSpace(value) ? "PRIMARY" : value);
            if (string.Equals(_filegroup, next, StringComparison.Ordinal))
                return;
            _filegroup = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public int SizeMb
    {
        get => _sizeMb;
        set
        {
            if (_sizeMb == value)
                return;
            _sizeMb = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public DatabaseFileAutogrowth Autogrowth
    {
        get => _autogrowth;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Equals(_autogrowth, value))
                return;
            _autogrowth = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AutogrowthDisplay));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public string AutogrowthDisplay => _autogrowth.FormatDisplay();

    public string Path
    {
        get => _path;
        set
        {
            if (IsExisting)
                return;

            var next = value ?? string.Empty;
            if (string.Equals(_path, next, StringComparison.Ordinal))
                return;
            _path = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public string FileName
    {
        get => _fileName;
        set
        {
            if (IsExisting)
                return;

            var next = value ?? string.Empty;
            if (string.Equals(_fileName, next, StringComparison.Ordinal))
                return;
            _fileName = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveFileName));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public string DefaultExtension => _fileType switch
    {
        DatabaseFileType.Data => ".ndf",
        DatabaseFileType.Log => ".ldf",
        DatabaseFileType.FilestreamData => string.Empty,
        _ => ".ndf"
    };

    public string PlaceholderFileName =>
        string.IsNullOrWhiteSpace(_logicalName)
            ? DefaultExtension
            : _logicalName.Trim() + DefaultExtension;

    public string EffectiveFileName =>
        !string.IsNullOrWhiteSpace(_fileName)
            ? _fileName.Trim()
            : PlaceholderFileName;

    public bool IsRenamed =>
        IsExisting && !string.Equals(_logicalName.Trim(), OriginalLogicalName, StringComparison.Ordinal);

    public bool IsSizeChanged => IsExisting && _sizeMb != OriginalSizeMb;

    public bool IsAutogrowthChanged => IsExisting && !Equals(_autogrowth, OriginalAutogrowth);

    public bool HasChanges => !IsExisting || IsRenamed || IsSizeChanged || IsAutogrowthChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>State, validation, and T-SQL generator for the Database Properties Files page (DLG-004 §4, §5, §7, §9).</summary>
public sealed class DatabasePropertiesFilesModel : INotifyPropertyChanged
{
    private readonly List<string> _removedExistingFiles = [];
    private string _databaseName = string.Empty;
    private string _originalOwner = string.Empty;
    private string _owner = string.Empty;
    private bool _isOwnerReadOnly;
    private bool _isLoaded;
    private bool _isOffline;
    private string _defaultDataPath = NewDatabaseDefaults.FallbackPath;
    private string _defaultLogPath = NewDatabaseDefaults.FallbackPath;
    private int _defaultNewDataSizeMb = 8;
    private DatabaseFileAutogrowth _defaultNewDataAutogrowth = DatabaseFileAutogrowth.DefaultData;
    private IReadOnlyList<string> _filegroups = ["PRIMARY"];
    private DatabasePropertiesFileRow? _selectedFile;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string DatabaseName => _databaseName;

    public string OriginalOwner => _originalOwner;

    public bool IsOwnerReadOnly => _isOwnerReadOnly;

    public bool UseFullTextIndexing => true;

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

    public string Owner
    {
        get => _owner;
        set
        {
            if (_isOwnerReadOnly)
                return;
            var next = value ?? string.Empty;
            if (string.Equals(_owner, next, StringComparison.Ordinal))
                return;
            _owner = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(OwnerChanged));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool OwnerChanged =>
        _isLoaded && !_isOwnerReadOnly && !string.Equals(_owner.Trim(), _originalOwner, StringComparison.Ordinal);

    public ObservableCollection<DatabasePropertiesFileRow> Files { get; } = [];

    public IReadOnlyList<string> Filegroups => _filegroups;

    public IReadOnlyList<string> RemovedExistingFiles => _removedExistingFiles;

    public DatabasePropertiesFileRow? SelectedFile
    {
        get => _selectedFile;
        set
        {
            var normalized = value is not null && Files.Contains(value) ? value : null;
            if (ReferenceEquals(_selectedFile, normalized))
                return;
            _selectedFile = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanRemoveSelectedFile));
        }
    }

    public bool CanRemoveSelectedFile => _selectedFile is { CanRemove: true };

    public bool HasChanges =>
        !_isOffline &&
        _isLoaded &&
        (OwnerChanged || _removedExistingFiles.Count > 0 || Files.Any(file => file.HasChanges));

    public void Load(DatabaseFilesSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _databaseName = snapshot.DatabaseName;
        _originalOwner = snapshot.Owner;
        _owner = snapshot.Owner;
        _isOwnerReadOnly = snapshot.IsOwnerReadOnly;
        _defaultDataPath = string.IsNullOrWhiteSpace(snapshot.DefaultDataPath)
            ? NewDatabaseDefaults.FallbackPath
            : snapshot.DefaultDataPath;
        _defaultLogPath = string.IsNullOrWhiteSpace(snapshot.DefaultLogPath)
            ? _defaultDataPath
            : snapshot.DefaultLogPath;
        _defaultNewDataSizeMb = Math.Max(1, snapshot.DefaultNewDataSizeMb);
        _defaultNewDataAutogrowth = snapshot.DefaultNewDataAutogrowth;
        _filegroups = snapshot.Filegroups.Count > 0 ? snapshot.Filegroups : ["PRIMARY"];

        _removedExistingFiles.Clear();
        Files.Clear();

        foreach (var file in snapshot.Files)
        {
            var row = new DatabasePropertiesFileRow(
                isExisting: true,
                isPrimaryData: file.IsPrimaryData,
                isPrimaryLog: file.IsPrimaryLog,
                logicalName: file.LogicalName,
                fileType: file.FileType,
                filegroup: file.Filegroup,
                sizeMb: Math.Max(1, file.SizeMb),
                autogrowth: file.Autogrowth,
                path: file.Path,
                fileName: file.FileName,
                defaultDataPath: _defaultDataPath,
                defaultLogPath: _defaultLogPath);
            AttachRow(row);
            Files.Add(row);
        }

        _isLoaded = true;
        SelectedFile = Files.Count > 0 ? Files[0] : null;
        OnPropertyChanged(nameof(DatabaseName));
        OnPropertyChanged(nameof(OriginalOwner));
        OnPropertyChanged(nameof(Owner));
        OnPropertyChanged(nameof(IsOwnerReadOnly));
        OnPropertyChanged(nameof(Filegroups));
        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(OwnerChanged));
        OnPropertyChanged(nameof(HasChanges));
    }

    /// <summary>Refreshes available Rows filegroups when the Filegroups page adds, renames, or removes one.</summary>
    public void UpdateFilegroups(IReadOnlyList<string> filegroups)
    {
        ArgumentNullException.ThrowIfNull(filegroups);
        var next = filegroups.Where(fg => !string.IsNullOrWhiteSpace(fg)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _filegroups = next.Length > 0 ? next : ["PRIMARY"];

        var fallback = _filegroups.FirstOrDefault(fg => string.Equals(fg, "PRIMARY", StringComparison.OrdinalIgnoreCase))
            ?? _filegroups[0];
        foreach (var row in Files.Where(file => file.CanEditFilegroup))
        {
            if (string.IsNullOrWhiteSpace(row.Filegroup) ||
                !_filegroups.Contains(row.Filegroup, StringComparer.OrdinalIgnoreCase))
            {
                row.Filegroup = fallback;
            }
        }

        OnPropertyChanged(nameof(Filegroups));
    }

    /// <summary>Appends a new unsaved Data file row and selects it (DLG-004 §5).</summary>
    public DatabasePropertiesFileRow AddFile()
    {
        var defaultFg = _filegroups.FirstOrDefault(fg => string.Equals(fg, "PRIMARY", StringComparison.OrdinalIgnoreCase))
            ?? (_filegroups.Count > 0 ? _filegroups[0] : "PRIMARY");
        var row = new DatabasePropertiesFileRow(
            isExisting: false,
            isPrimaryData: false,
            isPrimaryLog: false,
            logicalName: string.Empty,
            fileType: DatabaseFileType.Data,
            filegroup: defaultFg,
            sizeMb: _defaultNewDataSizeMb,
            autogrowth: _defaultNewDataAutogrowth,
            path: _defaultDataPath,
            fileName: string.Empty,
            defaultDataPath: _defaultDataPath,
            defaultLogPath: _defaultLogPath);

        AttachRow(row);
        Files.Add(row);
        SelectedFile = row;
        OnPropertyChanged(nameof(HasChanges));
        return row;
    }

    /// <summary>Removes the selected row unless it is the primary data or primary log file (DLG-004 §5).</summary>
    public bool RemoveSelectedFile()
    {
        if (_selectedFile is not { CanRemove: true } target)
            return false;

        var index = Files.IndexOf(target);
        if (index < 0)
            return false;

        if (target.IsExisting)
            _removedExistingFiles.Add(target.OriginalLogicalName);

        Files.RemoveAt(index);
        SelectedFile = index < Files.Count
            ? Files[index]
            : (Files.Count > 0 ? Files[^1] : null);
        OnPropertyChanged(nameof(HasChanges));
        return true;
    }

    /// <summary>Validates owner and all file rows (DLG-004 §5, §7).</summary>
    public DatabasePropertiesValidationError? Validate()
    {
        if (!_isLoaded || _isOffline)
            return null;

        if (OwnerChanged && string.IsNullOrWhiteSpace(_owner))
            return new DatabasePropertiesValidationError(DatabasePropertiesValidationErrorKind.EmptyOwner);

        var seenLogicalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < Files.Count; i++)
        {
            var row = Files[i];
            var logical = row.LogicalName.Trim();
            if (logical.Length == 0)
                return new DatabasePropertiesValidationError(DatabasePropertiesValidationErrorKind.EmptyLogicalName, RowIndex: i);

            if (!seenLogicalNames.Add(logical))
                return new DatabasePropertiesValidationError(DatabasePropertiesValidationErrorKind.DuplicateLogicalName, RowIndex: i, Detail: logical);

            if (row.IsExisting)
            {
                if (row.SizeMb < row.OriginalSizeMb)
                {
                    return new DatabasePropertiesValidationError(
                        DatabasePropertiesValidationErrorKind.SizeSmallerThanCurrent,
                        RowIndex: i,
                        Detail: logical,
                        MinSizeMb: row.OriginalSizeMb);
                }
            }
            else
            {
                if (row.SizeMb < 1)
                    return new DatabasePropertiesValidationError(DatabasePropertiesValidationErrorKind.InvalidSize, RowIndex: i, MinSizeMb: 1);

                if (string.IsNullOrWhiteSpace(row.Path))
                    return new DatabasePropertiesValidationError(DatabasePropertiesValidationErrorKind.EmptyPath, RowIndex: i);
            }
        }

        return null;
    }

    /// <summary>Builds ordered T-SQL batches for only the changed values (DLG-004 §7.2, §9).</summary>
    public IReadOnlyList<string> BuildBatches() =>
        [.. BuildOwnerBatches(), .. BuildFileAddAndModifyBatches(), .. BuildFileRemoveBatches()];

    /// <summary>Builds owner change batch (DLG-004 §7.2 step 1).</summary>
    public IReadOnlyList<string> BuildOwnerBatches()
    {
        if (!HasChanges || !OwnerChanged || string.IsNullOrWhiteSpace(_databaseName))
            return [];

        var dbQuoted = QuoteIdentifier(_databaseName);
        return [$"ALTER AUTHORIZATION ON DATABASE::{dbQuoted} TO {QuoteIdentifier(_owner.Trim())};"];
    }

    /// <summary>Builds file add and modify batches (DLG-004 §7.2 step 2).</summary>
    public IReadOnlyList<string> BuildFileAddAndModifyBatches()
    {
        if (!HasChanges || string.IsNullOrWhiteSpace(_databaseName))
            return [];

        var dbQuoted = QuoteIdentifier(_databaseName);
        var batches = new List<string>();

        foreach (var row in Files.Where(file => !file.IsExisting))
        {
            batches.Add(BuildAddFileStatement(dbQuoted, row));
        }

        foreach (var row in Files.Where(file => file.IsExisting && file.HasChanges))
        {
            var effectiveName = row.OriginalLogicalName;
            if (row.IsRenamed)
            {
                var newName = row.LogicalName.Trim();
                batches.Add(
                    $"ALTER DATABASE {dbQuoted} MODIFY FILE ( NAME = N{QuoteString(row.OriginalLogicalName)}, NEWNAME = N{QuoteString(newName)} );");
                effectiveName = newName;
            }

            if (row.IsSizeChanged || row.IsAutogrowthChanged)
            {
                var parts = new List<string>
                {
                    $"NAME = N{QuoteString(effectiveName)}"
                };

                if (row.IsSizeChanged)
                {
                    var sizeKb = (long)row.SizeMb * 1024L;
                    parts.Add(FormattableString.Invariant($"SIZE = {sizeKb}KB"));
                }

                if (row.IsAutogrowthChanged)
                {
                    if (row.Autogrowth.MaxSizeMb != row.OriginalAutogrowth.MaxSizeMb)
                        parts.Add($"MAXSIZE = {FormatMaxSize(row.Autogrowth.MaxSizeMb)}");

                    if (row.Autogrowth.Enabled != row.OriginalAutogrowth.Enabled ||
                        row.Autogrowth.IsPercent != row.OriginalAutogrowth.IsPercent ||
                        row.Autogrowth.GrowthValue != row.OriginalAutogrowth.GrowthValue)
                    {
                        parts.Add($"FILEGROWTH = {FormatFileGrowth(row.Autogrowth)}");
                    }
                }

                batches.Add($"ALTER DATABASE {dbQuoted} MODIFY FILE ( {string.Join(", ", parts)} );");
            }
        }

        return batches;
    }

    /// <summary>Builds file remove batches (DLG-004 §7.2 step 3, before filegroup removes).</summary>
    public IReadOnlyList<string> BuildFileRemoveBatches()
    {
        if (!HasChanges || _removedExistingFiles.Count == 0 || string.IsNullOrWhiteSpace(_databaseName))
            return [];

        var dbQuoted = QuoteIdentifier(_databaseName);
        var batches = new List<string>(_removedExistingFiles.Count);
        foreach (var removedName in _removedExistingFiles)
        {
            batches.Add($"ALTER DATABASE {dbQuoted} REMOVE FILE {QuoteIdentifier(removedName)};");
        }

        return batches;
    }

    /// <summary>Builds the runnable T-SQL script separated by <c>GO</c> (DLG-004 §7.2, §9).</summary>
    public string? BuildScript() => DatabasePropertiesModel.FormatScript(BuildBatches());

    private string BuildAddFileStatement(string dbQuoted, DatabasePropertiesFileRow row)
    {
        var logical = row.LogicalName.Trim();
        var fullPath = row.FileType == DatabaseFileType.FilestreamData
            ? row.Path.Trim()
            : NewDatabaseModel.ComposeServerFilePath(row.Path, row.EffectiveFileName, _defaultDataPath);

        if (row.FileType == DatabaseFileType.Log)
        {
            var sizeKb = (long)row.SizeMb * 1024L;
            return FormattableString.Invariant(
                $"ALTER DATABASE {dbQuoted} ADD LOG FILE ( NAME = N{QuoteString(logical)}, FILENAME = N{QuoteString(fullPath)}, SIZE = {sizeKb}KB, MAXSIZE = {FormatMaxSize(row.Autogrowth.MaxSizeMb)}, FILEGROWTH = {FormatFileGrowth(row.Autogrowth)} );");
        }

        var fg = string.IsNullOrWhiteSpace(row.Filegroup) ? "PRIMARY" : row.Filegroup.Trim();
        if (row.FileType == DatabaseFileType.FilestreamData)
        {
            return $"ALTER DATABASE {dbQuoted} ADD FILE ( NAME = N{QuoteString(logical)}, FILENAME = N{QuoteString(fullPath)} ) TO FILEGROUP {QuoteIdentifier(fg)};";
        }

        var dataSizeKb = (long)row.SizeMb * 1024L;
        return FormattableString.Invariant(
            $"ALTER DATABASE {dbQuoted} ADD FILE ( NAME = N{QuoteString(logical)}, FILENAME = N{QuoteString(fullPath)}, SIZE = {dataSizeKb}KB, MAXSIZE = {FormatMaxSize(row.Autogrowth.MaxSizeMb)}, FILEGROWTH = {FormatFileGrowth(row.Autogrowth)} ) TO FILEGROUP {QuoteIdentifier(fg)};");
    }

    private static string FormatMaxSize(int? maxSizeMb)
    {
        if (maxSizeMb is null)
            return "UNLIMITED";
        if (maxSizeMb.Value >= 1024 && maxSizeMb.Value % 1024 == 0)
            return FormattableString.Invariant($"{maxSizeMb.Value / 1024}GB");
        return FormattableString.Invariant($"{maxSizeMb.Value}MB");
    }

    private static string FormatFileGrowth(DatabaseFileAutogrowth autogrowth)
    {
        if (!autogrowth.Enabled || autogrowth.GrowthValue <= 0)
            return "0";
        if (autogrowth.IsPercent)
            return FormattableString.Invariant($"{autogrowth.GrowthValue}%");
        return FormattableString.Invariant($"{(long)autogrowth.GrowthValue * 1024L}KB");
    }

    private static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static string QuoteString(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private void AttachRow(DatabasePropertiesFileRow row)
    {
        row.PropertyChanged += (_, _) => OnPropertyChanged(nameof(HasChanges));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Formatting and property-grid construction for the Database Properties dialog (DLG-004 §4, §7).</summary>
public static class DatabasePropertiesModel
{
    /// <summary>Phase 1 page title resource keys in the exact DLG-004 §4 order (no Mirroring, Log Shipping, or Azure).</summary>
    public static readonly IReadOnlyList<string> PageResourceKeys =
    [
        "DatabasePropertiesPageGeneral",
        "DatabasePropertiesPageFiles",
        "DatabasePropertiesPageFilegroups",
        "DatabasePropertiesPageOptions",
        "DatabasePropertiesPageChangeTracking",
        "DatabasePropertiesPagePermissions",
        "DatabasePropertiesPageExtendedProperties",
        "DatabasePropertiesPageQueryStore"
    ];

    /// <summary>
    /// Combines changed batches across all Database Properties pages in DLG-004 §7.2 order:
    /// owner → filegroup adds → file adds/modifications → filegroup modifications →
    /// file removes → filegroup removes → options/collation/scoped configurations → extended properties →
    /// Query Store options.
    /// </summary>
    public static IReadOnlyList<string> BuildAllBatches(
        DatabasePropertiesFilesModel? files,
        DatabasePropertiesFilegroupsModel? filegroups,
        DatabasePropertiesOptionsModel? options,
        DatabasePropertiesExtendedPropertiesModel? extendedProperties,
        DatabasePropertiesQueryStoreModel? queryStore = null)
    {
        var batches = new List<string>();
        if (files is not null)
            batches.AddRange(files.BuildOwnerBatches());
        if (filegroups is not null)
            batches.AddRange(filegroups.BuildAddBatches());
        if (files is not null)
            batches.AddRange(files.BuildFileAddAndModifyBatches());
        if (filegroups is not null)
            batches.AddRange(filegroups.BuildModifyBatches());
        if (files is not null)
            batches.AddRange(files.BuildFileRemoveBatches());
        if (filegroups is not null)
            batches.AddRange(filegroups.BuildRemoveBatches());
        if (options is not null)
            batches.AddRange(options.BuildBatches());
        if (extendedProperties is not null)
            batches.AddRange(extendedProperties.BuildBatches());
        if (queryStore is not null)
            batches.AddRange(queryStore.BuildBatches());
        return batches;
    }

    /// <summary>Joins batches into a runnable script separated by <c>GO</c>; null when there is nothing to run (DLG-004 §7.2).</summary>
    public static string? FormatScript(IReadOnlyList<string> batches)
    {
        ArgumentNullException.ThrowIfNull(batches);
        if (batches.Count == 0)
            return null;

        var sb = new StringBuilder();
        for (var i = 0; i < batches.Count; i++)
        {
            if (i > 0)
                sb.AppendLine();
            sb.AppendLine(batches[i]);
            sb.AppendLine("GO");
        }

        return sb.ToString();
    }

    public static bool IsSystemDatabaseWithLockedOwner(string? databaseName) =>
        string.Equals(databaseName, "master", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(databaseName, "model", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(databaseName, "tempdb", StringComparison.OrdinalIgnoreCase);

    public static string FormatStatus(string? stateDescription, bool isReadOnly, string? userAccessDescription)
    {
        var state = (stateDescription ?? string.Empty).Trim().ToUpperInvariant();
        var baseStatus = state switch
        {
            "ONLINE" or "" => "Normal",
            "OFFLINE" => "Offline",
            "OFFLINE_SECONDARY" => "Offline Secondary",
            "RESTORING" => "Restoring",
            "RECOVERING" => "Recovering",
            "RECOVERY_PENDING" => "Recovery Pending",
            "SUSPECT" => "Suspect",
            "EMERGENCY" => "Emergency",
            "COPYING" => "Copying",
            _ => stateDescription?.Trim() ?? "Normal"
        };

        if (!string.Equals(state, "ONLINE", StringComparison.Ordinal) && state.Length > 0)
            return baseStatus;

        var parts = new List<string> { baseStatus };
        if (isReadOnly)
            parts.Add("Read-Only");

        var access = (userAccessDescription ?? string.Empty).Trim().ToUpperInvariant();
        if (string.Equals(access, "SINGLE_USER", StringComparison.Ordinal))
            parts.Add("Single User");
        else if (string.Equals(access, "RESTRICTED_USER", StringComparison.Ordinal))
            parts.Add("Restricted User");

        return string.Join(", ", parts);
    }

    public static string FormatSizeMb(decimal? sizeMb, string unavailable = "") =>
        sizeMb is { } mb and >= 0m
            ? FormattableString.Invariant($"{mb:F2} MB")
            : unavailable;

    public static string FormatBackupDate(DateTime? backupDate, string noneText, CultureInfo? culture = null) =>
        backupDate is { } date
            ? date.ToString("G", culture ?? CultureInfo.CurrentCulture)
            : noneText;

    public static string FormatDateCreated(DateTime? dateCreated, string unavailable = "", CultureInfo? culture = null) =>
        dateCreated is { } date
            ? date.ToString("G", culture ?? CultureInfo.CurrentCulture)
            : unavailable;

    public static string FormatNumberOfUsers(int? numberOfUsers, string unavailable = "") =>
        numberOfUsers is { } count and >= 0
            ? count.ToString(CultureInfo.InvariantCulture)
            : unavailable;

    /// <summary>Splits a server-side physical path (Linux or Windows) into directory and file name.</summary>
    public static (string Directory, string FileName) SplitServerFilePath(string? physicalName)
    {
        var trimmed = (physicalName ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return (string.Empty, string.Empty);

        var lastSep = trimmed.LastIndexOfAny(['/', '\\']);
        if (lastSep < 0)
            return (string.Empty, trimmed);
        if (lastSep == 0)
            return (trimmed[..1], trimmed[1..]);

        var directory = trimmed[..lastSep];
        if (directory.Length == 2 && directory[1] == ':')
            directory += trimmed[lastSep];

        return (directory, trimmed[(lastSep + 1)..]);
    }

    /// <summary>Builds the documented read-only General page property-grid entries (DLG-004 §4, AC #1).</summary>
    public static IReadOnlyList<PropertyGridEntry> BuildGeneralEntries(
        DatabaseGeneralProperties properties,
        Func<string, string> localize,
        CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(localize);

        var backupCategory = new PropertyCategory("Backup", localize("DatabasePropertiesCategoryBackup"));
        var databaseCategory = new PropertyCategory("Database", localize("DatabasePropertiesCategoryDatabase"));
        var maintenanceCategory = new PropertyCategory("Maintenance", localize("DatabasePropertiesCategoryMaintenance"));
        var noneText = localize("DatabasePropertiesBackupNone");
        var unavailable = localize("TaskDetailUnavailable");

        return
        [
            Entry("LastDatabaseBackup", backupCategory, "DatabasePropertiesGeneralLastBackup", "DatabasePropertiesGeneralLastBackupDescription",
                FormatBackupDate(properties.LastDatabaseBackup, noneText, culture)),
            Entry("LastDatabaseLogBackup", backupCategory, "DatabasePropertiesGeneralLastLogBackup", "DatabasePropertiesGeneralLastLogBackupDescription",
                FormatBackupDate(properties.LastDatabaseLogBackup, noneText, culture)),
            Entry("Name", databaseCategory, "DatabasePropertiesGeneralName", "DatabasePropertiesGeneralNameDescription",
                properties.Name),
            Entry("Status", databaseCategory, "DatabasePropertiesGeneralStatus", "DatabasePropertiesGeneralStatusDescription",
                string.IsNullOrWhiteSpace(properties.Status) ? unavailable : properties.Status),
            Entry("Owner", databaseCategory, "DatabasePropertiesGeneralOwner", "DatabasePropertiesGeneralOwnerDescription",
                string.IsNullOrWhiteSpace(properties.Owner) ? unavailable : properties.Owner),
            Entry("DateCreated", databaseCategory, "DatabasePropertiesGeneralDateCreated", "DatabasePropertiesGeneralDateCreatedDescription",
                FormatDateCreated(properties.DateCreated, unavailable, culture)),
            Entry("Size", databaseCategory, "DatabasePropertiesGeneralSize", "DatabasePropertiesGeneralSizeDescription",
                FormatSizeMb(properties.SizeMb, unavailable)),
            Entry("SpaceAvailable", databaseCategory, "DatabasePropertiesGeneralSpaceAvailable", "DatabasePropertiesGeneralSpaceAvailableDescription",
                FormatSizeMb(properties.SpaceAvailableMb, unavailable)),
            Entry("NumberOfUsers", databaseCategory, "DatabasePropertiesGeneralNumberOfUsers", "DatabasePropertiesGeneralNumberOfUsersDescription",
                FormatNumberOfUsers(properties.NumberOfUsers, unavailable)),
            Entry("CollationName", maintenanceCategory, "DatabasePropertiesGeneralCollationName", "DatabasePropertiesGeneralCollationNameDescription",
                string.IsNullOrWhiteSpace(properties.CollationName) ? unavailable : properties.CollationName)
        ];

        PropertyGridEntry Entry(string id, PropertyCategory category, string labelKey, string descriptionKey, string value) =>
            new(id, localize(labelKey), category, localize(descriptionKey), value, PropertyEditorKind.ReadOnly);
    }
}
