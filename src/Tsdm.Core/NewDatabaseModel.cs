using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Tsdm.Core;

/// <summary>File type options on the New Database General page (DLG-005 §5).</summary>
public enum DatabaseFileType
{
    Data,
    Log,
    FilestreamData
}

/// <summary>Validation error kinds for a file's autogrowth and maximum size settings (DLG-005 §4, §5).</summary>
public enum DatabaseFileAutogrowthValidationErrorKind
{
    MaxSizeLessThanInitialSize,
    MaxSizeExceedsFileTypeLimit,
    GrowthPercentOutOfRange,
    GrowthLessThanMinimum,
    GrowthExceedsMaxSize,
    GrowthExceedsFileTypeLimit
}

/// <summary>Structured validation error returned by <see cref="DatabaseFileAutogrowth.Validate"/>.</summary>
public sealed record DatabaseFileAutogrowthValidationError(
    DatabaseFileAutogrowthValidationErrorKind Kind,
    int Limit);

/// <summary>Autogrowth and maximum size configuration for a database file (DLG-005 §4, §5).</summary>
public sealed record DatabaseFileAutogrowth(
    bool Enabled,
    bool IsPercent,
    int GrowthValue,
    int? MaxSizeMb)
{
    /// <summary>Largest whole-MB size for a single SQL Server data file that fits within the
    /// 2,147,483,647 8 KB page limit (16,777,215 MB = 2,147,483,520 pages; 16,777,216 MB triggers error 1842).</summary>
    public const int MaxDataFileSizeMb = int.MaxValue / 128;

    /// <summary>SQL Server maximum size for a single transaction log file (2 TB in MB).</summary>
    public const int MaxLogFileSizeMb = 2_097_152;

    /// <summary>Minimum percentage growth accepted by Change Autogrowth.</summary>
    public const int MinGrowthPercent = 1;

    /// <summary>Maximum percentage growth accepted by Change Autogrowth.</summary>
    public const int MaxGrowthPercent = 1000;

    public static readonly DatabaseFileAutogrowth DefaultData = new(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: null);

    public static readonly DatabaseFileAutogrowth DefaultLog = new(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: MaxLogFileSizeMb);

    /// <summary>Returns the SQL Server maximum file size in MB for the given file type (16 TB data, 2 TB log).</summary>
    public static int GetMaxFileSizeMb(DatabaseFileType fileType) =>
        fileType == DatabaseFileType.Log ? MaxLogFileSizeMb : MaxDataFileSizeMb;

    /// <summary>Validates this autogrowth configuration against SQL Server limits for <paramref name="fileType"/> and <paramref name="initialSizeMb"/>.</summary>
    public DatabaseFileAutogrowthValidationError? Validate(DatabaseFileType fileType, int initialSizeMb)
    {
        if (Enabled && IsPercent && (GrowthValue < MinGrowthPercent || GrowthValue > MaxGrowthPercent))
        {
            return new DatabaseFileAutogrowthValidationError(
                DatabaseFileAutogrowthValidationErrorKind.GrowthPercentOutOfRange,
                MaxGrowthPercent);
        }

        if (Enabled && !IsPercent && GrowthValue < 1)
        {
            return new DatabaseFileAutogrowthValidationError(
                DatabaseFileAutogrowthValidationErrorKind.GrowthLessThanMinimum,
                1);
        }

        var fileTypeLimitMb = GetMaxFileSizeMb(fileType);
        if (MaxSizeMb is { } maxSizeMb)
        {
            if (maxSizeMb < initialSizeMb)
            {
                return new DatabaseFileAutogrowthValidationError(
                    DatabaseFileAutogrowthValidationErrorKind.MaxSizeLessThanInitialSize,
                    initialSizeMb);
            }

            if (maxSizeMb > fileTypeLimitMb)
            {
                return new DatabaseFileAutogrowthValidationError(
                    DatabaseFileAutogrowthValidationErrorKind.MaxSizeExceedsFileTypeLimit,
                    fileTypeLimitMb);
            }

            if (Enabled && !IsPercent && GrowthValue > maxSizeMb)
            {
                return new DatabaseFileAutogrowthValidationError(
                    DatabaseFileAutogrowthValidationErrorKind.GrowthExceedsMaxSize,
                    maxSizeMb);
            }
        }

        if (Enabled && !IsPercent && GrowthValue > fileTypeLimitMb)
        {
            return new DatabaseFileAutogrowthValidationError(
                DatabaseFileAutogrowthValidationErrorKind.GrowthExceedsFileTypeLimit,
                fileTypeLimitMb);
        }

        return null;
    }

    /// <summary>Formats the cell summary string per DLG-005 §5 (e.g., <c>By 64 MB, Unlimited</c>).</summary>
    public string FormatDisplay(Func<string, string>? localize = null)
    {
        if (!Enabled || GrowthValue <= 0)
            return Resolve(localize, "NewDatabaseAutogrowthNone", "None");

        var growthPart = IsPercent
            ? string.Format(
                CultureInfo.CurrentCulture,
                Resolve(localize, "NewDatabaseAutogrowthByPercent", "By {0} percent"),
                GrowthValue)
            : string.Format(
                CultureInfo.CurrentCulture,
                Resolve(localize, "NewDatabaseAutogrowthByMb", "By {0} MB"),
                GrowthValue);

        var maxPart = MaxSizeMb is { } maxMb
            ? string.Format(
                CultureInfo.CurrentCulture,
                Resolve(localize, "NewDatabaseAutogrowthLimited", "Limited to {0} MB"),
                maxMb)
            : Resolve(localize, "NewDatabaseAutogrowthUnlimited", "Unlimited");

        return $"{growthPart}, {maxPart}";
    }

    private static string Resolve(Func<string, string>? localize, string key, string fallback)
    {
        if (localize is null)
            return fallback;
        var text = localize(key);
        return string.IsNullOrEmpty(text) || string.Equals(text, key, StringComparison.Ordinal)
            ? fallback
            : text;
    }
}

/// <summary>Server default file metrics read from <c>model</c> and instance properties (DLG-005 §9).</summary>
public sealed record NewDatabaseFileDefaults(
    int InitialSizeMb,
    DatabaseFileAutogrowth Autogrowth,
    string DefaultPath);

/// <summary>All server defaults read when opening the New Database dialog (DLG-005 §9).</summary>
public sealed record NewDatabaseDefaults(
    NewDatabaseFileDefaults PrimaryData,
    NewDatabaseFileDefaults Log,
    string DefaultDataPath,
    string DefaultLogPath,
    string ModelRecoveryModel,
    int ModelCompatibilityLevel,
    string ModelCollation)
{
    public const string FallbackPath = "/var/opt/mssql/data";

    public static readonly NewDatabaseDefaults Fallback = new(
        PrimaryData: new NewDatabaseFileDefaults(8, DatabaseFileAutogrowth.DefaultData, FallbackPath),
        Log: new NewDatabaseFileDefaults(8, DatabaseFileAutogrowth.DefaultLog, FallbackPath),
        DefaultDataPath: FallbackPath,
        DefaultLogPath: FallbackPath,
        ModelRecoveryModel: "FULL",
        ModelCompatibilityLevel: 150,
        ModelCollation: "SQL_Latin1_General_CP1_CI_AS");
}

/// <summary>Dedicated server session owned by a New Database dialog (DLG-002 §7.1, DLG-005 §9).</summary>
public interface INewDatabaseSession : IAsyncDisposable
{
    Task<NewDatabaseDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default);

    /// <summary>Loads <c>model</c> database options, server collations, compatibility levels and languages for the Options page (DLG-005 §4, §9).</summary>
    Task<DatabaseOptionsSnapshot> LoadOptionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists immediate entries on the server, or returns null when browsing is unavailable.</summary>
    Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default);

    Task<DatabaseFilegroupsValidationError?> ValidateFilegroupNamesAsync(
        string? collation, bool isContained, IReadOnlyList<string> names, int firstIndexToValidate,
        CancellationToken cancellationToken = default);

    Task<bool> CanSetReadOnlyAfterOwnerChangeAsync(string owner, CancellationToken cancellationToken = default);

    Task CreateDatabaseAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default);
}

/// <summary>Thrown when <c>CREATE DATABASE</c> succeeded but a subsequent <c>ALTER DATABASE</c> or
/// <c>ALTER AUTHORIZATION</c> batch failed (DLG-005 §7.4).</summary>
public sealed class NewDatabasePartialCreateException(Exception innerException)
    : Exception(innerException?.Message ?? "The database was created, but some options could not be applied.", innerException);

/// <summary>Validation error kinds for the New Database General page (DLG-005 §7.3).</summary>
public enum NewDatabaseValidationErrorKind
{
    EmptyDatabaseName,
    DatabaseNameTooLong,
    EmptyLogicalName,
    DuplicateLogicalName,
    InvalidInitialSize,
    InitialSizeExceedsFileTypeLimit,
    MaxSizeLessThanInitialSize,
    MaxSizeExceedsFileTypeLimit,
    GrowthPercentOutOfRange,
    GrowthLessThanMinimum,
    GrowthExceedsMaxSize,
    GrowthExceedsFileTypeLimit,
    EmptyPath,
    UnsupportedFileType
}

/// <summary>Structured validation error returned by <see cref="NewDatabaseModel.Validate"/>.</summary>
public sealed record NewDatabaseValidationError(
    NewDatabaseValidationErrorKind Kind,
    int? RowIndex = null,
    string? Detail = null,
    int? MinSizeMb = null,
    int? MaxSizeMb = null);

/// <summary>One row in the Database files grid on the New Database General page (DLG-005 §4, §5).</summary>
public sealed class DatabaseFileRow : INotifyPropertyChanged
{
    private readonly string _defaultDataPath;
    private readonly string _defaultLogPath;
    private string _logicalName;
    private DatabaseFileType _fileType;
    private string? _filegroup;
    private int _initialSizeMb;
    private DatabaseFileAutogrowth _autogrowth;
    private string _path;
    private string _fileName;
    private bool _isLogicalNameManuallyEdited;

    internal DatabaseFileRow(
        bool isInitialRow,
        bool isPrimaryDataRow,
        bool isInitialLogRow,
        string logicalName,
        DatabaseFileType fileType,
        string? filegroup,
        int initialSizeMb,
        int minInitialSizeMb,
        DatabaseFileAutogrowth autogrowth,
        string path,
        string defaultDataPath,
        string defaultLogPath)
    {
        IsInitialRow = isInitialRow;
        IsPrimaryDataRow = isPrimaryDataRow;
        IsInitialLogRow = isInitialLogRow;
        _logicalName = logicalName;
        _fileType = fileType;
        _filegroup = fileType == DatabaseFileType.Data ? (filegroup ?? "PRIMARY") : null;
        _initialSizeMb = initialSizeMb;
        MinInitialSizeMb = Math.Max(1, minInitialSizeMb);
        _autogrowth = autogrowth;
        _path = path;
        _fileName = string.Empty;
        _defaultDataPath = defaultDataPath;
        _defaultLogPath = defaultLogPath;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsInitialRow { get; }

    public bool IsPrimaryDataRow { get; }

    public bool IsInitialLogRow { get; }

    public bool CanEditFileType => !IsInitialRow;

    public bool HasFilegroup => _fileType == DatabaseFileType.Data;

    public bool CanEditFilegroup => _fileType == DatabaseFileType.Data && !IsPrimaryDataRow;

    public bool CanEditInitialSize => _fileType != DatabaseFileType.FilestreamData;

    public bool CanEditAutogrowth => _fileType != DatabaseFileType.FilestreamData;

    internal Guid? FilegroupId { get; set; }

    public int MinInitialSizeMb { get; }

    public bool IsLogicalNameManuallyEdited => _isLogicalNameManuallyEdited;

    public string LogicalName
    {
        get => _logicalName;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_logicalName, next, StringComparison.Ordinal))
                return;
            _logicalName = next;
            _isLogicalNameManuallyEdited = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveFileName));
            OnPropertyChanged(nameof(PlaceholderFileName));
        }
    }

    public DatabaseFileType FileType
    {
        get => _fileType;
        set
        {
            if (IsInitialRow || _fileType == value)
                return;

            var hadFilegroup = _fileType == DatabaseFileType.Data;
            var hasFilegroup = value == DatabaseFileType.Data;
            var wasLog = _fileType == DatabaseFileType.Log;
            var isLog = value == DatabaseFileType.Log;
            _fileType = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasFilegroup));
            OnPropertyChanged(nameof(CanEditFilegroup));
            OnPropertyChanged(nameof(CanEditInitialSize));
            OnPropertyChanged(nameof(CanEditAutogrowth));
            OnPropertyChanged(nameof(DefaultExtension));
            OnPropertyChanged(nameof(EffectiveFileName));
            OnPropertyChanged(nameof(PlaceholderFileName));

            if (!hasFilegroup)
            {
                Filegroup = null;
            }
            else if (!hadFilegroup)
            {
                Filegroup = "PRIMARY";
            }

            if (isLog)
            {
                if (string.Equals(_path, _defaultDataPath, StringComparison.Ordinal))
                    Path = _defaultLogPath;
            }
            else if (wasLog)
            {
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
            var next = _fileType != DatabaseFileType.Data
                ? null
                : IsPrimaryDataRow
                    ? "PRIMARY"
                    : (string.IsNullOrWhiteSpace(value) ? "PRIMARY" : value);
            if (string.Equals(_filegroup, next, StringComparison.Ordinal))
                return;
            _filegroup = next;
            OnPropertyChanged();
        }
    }

    public int InitialSizeMb
    {
        get => _initialSizeMb;
        set
        {
            if (_initialSizeMb == value)
                return;
            _initialSizeMb = value;
            OnPropertyChanged();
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
        }
    }

    public string AutogrowthDisplay => _autogrowth.FormatDisplay();

    public string Path
    {
        get => _path;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_path, next, StringComparison.Ordinal))
                return;
            _path = next;
            OnPropertyChanged();
        }
    }

    public string FileName
    {
        get => _fileName;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_fileName, next, StringComparison.Ordinal))
                return;
            _fileName = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveFileName));
        }
    }

    public string DefaultExtension => _fileType switch
    {
        DatabaseFileType.Data => IsPrimaryDataRow ? ".mdf" : ".ndf",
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

    internal void SetAutoLogicalName(string value)
    {
        if (_isLogicalNameManuallyEdited)
            return;
        var next = value ?? string.Empty;
        if (string.Equals(_logicalName, next, StringComparison.Ordinal))
            return;
        _logicalName = next;
        OnPropertyChanged(nameof(LogicalName));
        OnPropertyChanged(nameof(EffectiveFileName));
        OnPropertyChanged(nameof(PlaceholderFileName));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>State, validation, and T-SQL generator for the New Database dialog (DLG-005).</summary>
public sealed class NewDatabaseModel : INotifyPropertyChanged
{
    public const int MaxDatabaseNameLength = 128;
    public const string DefaultOwnerToken = "<default>";
    public const string DefaultCollationToken = "<default>";

    private NewDatabaseDefaults _defaults = NewDatabaseDefaults.Fallback;
    private string _databaseName = string.Empty;
    private string _owner = DefaultOwnerToken;
    private IReadOnlyList<string> _filegroups = ["PRIMARY"];
    private DatabasePropertiesFilegroupsModel? _boundFilegroups;
    private bool _syncingFilegroups;
    private DatabaseFileRow? _selectedFile;
    private bool _hasEdits;

    public NewDatabaseModel()
    {
        ApplyDefaults(NewDatabaseDefaults.Fallback);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when file rows are added, removed, or reassigned to a different filegroup/type.</summary>
    public event EventHandler? FileAssignmentsChanged;

    public NewDatabaseDefaults Defaults => _defaults;

    public IReadOnlyList<string> Filegroups => _filegroups;

    /// <summary>Where the server folder picker starts for a row: its typed path when it is absolute,
    /// otherwise the server's default path for the file type.</summary>
    public ServerPath BrowseLocation(DatabaseFileRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var defaultPath = row.FileType == DatabaseFileType.Log ? _defaults.DefaultLogPath : _defaults.DefaultDataPath;
        return ServerPath.Parse(row.Path.Trim()) ?? ServerPath.Parse(defaultPath) ?? ServerPath.Parse(NewDatabaseDefaults.FallbackPath)!;
    }

    public ObservableCollection<DatabaseFileRow> Files { get; } = [];

    public bool UseFullTextIndexing => true;

    public string DatabaseName
    {
        get => _databaseName;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_databaseName, next, StringComparison.Ordinal))
                return;
            _databaseName = next;
            _hasEdits = true;
            SyncAutoLogicalNames();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public string Owner
    {
        get => _owner;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_owner, next, StringComparison.Ordinal))
                return;
            _owner = next;
            _hasEdits = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public DatabaseFileRow? SelectedFile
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

    public bool CanRemoveSelectedFile => _selectedFile is { IsInitialRow: false };

    public bool HasChanges =>
        !string.IsNullOrWhiteSpace(_databaseName) ||
        !IsDefaultOwner ||
        Files.Count > 2 ||
        _hasEdits;

    public bool IsDefaultOwner =>
        string.IsNullOrWhiteSpace(_owner) ||
        string.Equals(_owner.Trim(), DefaultOwnerToken, StringComparison.OrdinalIgnoreCase);

    /// <summary>Populates the two initial rows (primary Data + Log) from server defaults (DLG-005 §4, §9).</summary>
    public void ApplyDefaults(NewDatabaseDefaults defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        _defaults = defaults;
        Files.Clear();

        var primaryRow = new DatabaseFileRow(
            isInitialRow: true,
            isPrimaryDataRow: true,
            isInitialLogRow: false,
            logicalName: _databaseName,
            fileType: DatabaseFileType.Data,
            filegroup: "PRIMARY",
            initialSizeMb: Math.Max(1, defaults.PrimaryData.InitialSizeMb),
            minInitialSizeMb: Math.Max(1, defaults.PrimaryData.InitialSizeMb),
            autogrowth: defaults.PrimaryData.Autogrowth,
            path: defaults.PrimaryData.DefaultPath,
            defaultDataPath: defaults.DefaultDataPath,
            defaultLogPath: defaults.DefaultLogPath);

        var logRow = new DatabaseFileRow(
            isInitialRow: true,
            isPrimaryDataRow: false,
            isInitialLogRow: true,
            logicalName: _databaseName + "_log",
            fileType: DatabaseFileType.Log,
            filegroup: null,
            initialSizeMb: Math.Max(1, defaults.Log.InitialSizeMb),
            minInitialSizeMb: 1,
            autogrowth: defaults.Log.Autogrowth,
            path: defaults.Log.DefaultPath,
            defaultDataPath: defaults.DefaultDataPath,
            defaultLogPath: defaults.DefaultLogPath);

        AttachRow(primaryRow);
        AttachRow(logRow);
        Files.Add(primaryRow);
        Files.Add(logRow);
        SelectedFile = primaryRow;
        if (_boundFilegroups is not null)
        {
            primaryRow.FilegroupId = ResolveFilegroupId("PRIMARY");
            UpdateBoundFileCounts();
        }
        _hasEdits = !string.IsNullOrWhiteSpace(_databaseName) || !IsDefaultOwner;
        OnPropertyChanged(nameof(Defaults));
        OnPropertyChanged(nameof(HasChanges));
        FileAssignmentsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Binds this model to the Filegroups page model so file assignments track filegroup row identity
    /// across renames, temporary blanks, duplicates, swaps, and removals.</summary>
    public void BindFilegroups(DatabasePropertiesFilegroupsModel filegroups)
    {
        ArgumentNullException.ThrowIfNull(filegroups);
        if (_boundFilegroups is not null)
            _boundFilegroups.FilegroupNamesChanged -= OnBoundFilegroupsChanged;

        _boundFilegroups = filegroups;
        _boundFilegroups.IsNewDatabase = true;
        _boundFilegroups.FilegroupNamesChanged += OnBoundFilegroupsChanged;

        foreach (var file in Files)
        {
            file.FilegroupId = file.HasFilegroup
                ? ResolveFilegroupId(file.Filegroup)
                : null;
        }

        SyncFromBoundFilegroups();
    }

    /// <summary>Refreshes available Rows filegroups when the Filegroups page adds, renames, or removes one.</summary>
    public void UpdateFilegroups(IReadOnlyList<string> filegroups)
    {
        ArgumentNullException.ThrowIfNull(filegroups);
        var next = filegroups.Where(fg => !string.IsNullOrWhiteSpace(fg)).Distinct(StringComparer.Ordinal).ToArray();
        _filegroups = next.Length > 0 ? next : ["PRIMARY"];

        var fallback = _filegroups.FirstOrDefault(fg => string.Equals(fg, "PRIMARY", StringComparison.Ordinal))
            ?? _filegroups[0];
        foreach (var row in Files.Where(file => file.CanEditFilegroup))
        {
            if (string.IsNullOrWhiteSpace(row.Filegroup) ||
                !_filegroups.Contains(row.Filegroup, StringComparer.Ordinal))
            {
                row.Filegroup = fallback;
            }
        }

        OnPropertyChanged(nameof(Filegroups));
        FileAssignmentsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Counts how many non-log files are currently assigned to the given filegroup.</summary>
    public int CountFilesInFilegroup(string filegroup)
    {
        if (string.IsNullOrWhiteSpace(filegroup))
            return 0;
        var target = filegroup.Trim();
        return Files.Count(row =>
            row.HasFilegroup &&
            string.Equals((row.Filegroup ?? "PRIMARY").Trim(), target, StringComparison.Ordinal));
    }

    /// <summary>Normalizes a <c>model</c> options snapshot to New Database defaults (DLG-005 §4):
    /// Collation = <c>&lt;default&gt;</c>, Recovery model = model's, Compatibility level = server's highest,
    /// Containment = <c>NONE</c>, and Broker Enabled = <c>True</c> (SQL Server enables Service Broker on new
    /// user databases even though <c>model</c> has <c>is_broker_enabled = 0</c>).</summary>
    public static DatabaseOptionsSnapshot CreateInitialOptionsSnapshot(DatabaseOptionsSnapshot modelSnapshot)
    {
        ArgumentNullException.ThrowIfNull(modelSnapshot);

        var collations = new List<string>(modelSnapshot.Collations.Count + 1) { DefaultCollationToken };
        foreach (var collation in modelSnapshot.Collations)
        {
            if (!string.IsNullOrWhiteSpace(collation) &&
                !string.Equals(collation, DefaultCollationToken, StringComparison.Ordinal))
            {
                collations.Add(collation);
            }
        }

        var highestCompatibility = modelSnapshot.CompatibilityLevels.Count > 0
            ? modelSnapshot.CompatibilityLevels.Max()
            : modelSnapshot.CompatibilityLevel;
        var inheritedCompatibility = modelSnapshot.InheritedCompatibilityLevel
            ?? (modelSnapshot.CompatibilityLevel > 0 ? modelSnapshot.CompatibilityLevel : highestCompatibility);

        var options = new Dictionary<string, string>(modelSnapshot.Options, StringComparer.Ordinal)
        {
            [DatabaseOptionIds.BrokerEnabled] = "True",
            [DatabaseOptionIds.EncryptionEnabled] = "False"
        };

        return modelSnapshot with
        {
            Collation = DefaultCollationToken,
            Collations = collations,
            CompatibilityLevel = highestCompatibility,
            ContainmentType = DatabasePropertiesOptionsModel.ContainmentNone,
            Options = options,
            InheritedCompatibilityLevel = inheritedCompatibility,
            IsNewDatabase = true
        };
    }

    /// <summary>Creates the initial Filegroups snapshot containing only PRIMARY (DLG-005 §4).</summary>
    public DatabaseFilegroupsSnapshot CreateInitialFilegroupsSnapshot() =>
        new(
            DatabaseName: _databaseName,
            Filegroups:
            [
                new DatabaseFilegroupSnapshot(
                    DataSpaceId: 1,
                    Name: "PRIMARY",
                    Kind: DatabaseFilegroupKind.Rows,
                    FileCount: CountFilesInFilegroup("PRIMARY"),
                    IsReadOnly: false,
                    IsDefault: true,
                    AutogrowAllFiles: false,
                    IsPrimary: true)
            ]);

    /// <summary>Appends a user-added Data file row with server defaults and selects it (DLG-005 §5).</summary>
    public DatabaseFileRow AddFile()
    {
        var row = new DatabaseFileRow(
            isInitialRow: false,
            isPrimaryDataRow: false,
            isInitialLogRow: false,
            logicalName: string.Empty,
            fileType: DatabaseFileType.Data,
            filegroup: "PRIMARY",
            initialSizeMb: Math.Max(1, _defaults.PrimaryData.InitialSizeMb),
            minInitialSizeMb: 1,
            autogrowth: _defaults.PrimaryData.Autogrowth,
            path: _defaults.DefaultDataPath,
            defaultDataPath: _defaults.DefaultDataPath,
            defaultLogPath: _defaults.DefaultLogPath);

        AttachRow(row);
        Files.Add(row);
        SelectedFile = row;
        if (_boundFilegroups is not null)
        {
            row.FilegroupId = ResolveFilegroupId(row.Filegroup);
            UpdateBoundFileCounts();
        }
        _hasEdits = true;
        OnPropertyChanged(nameof(HasChanges));
        FileAssignmentsChanged?.Invoke(this, EventArgs.Empty);
        return row;
    }

    /// <summary>Removes the selected row only if it is user-added; initial rows cannot be removed (DLG-005 §5).</summary>
    public bool RemoveSelectedFile()
    {
        if (_selectedFile is not { IsInitialRow: false } target)
            return false;

        var index = Files.IndexOf(target);
        if (index < 0)
            return false;

        Files.RemoveAt(index);
        SelectedFile = index < Files.Count
            ? Files[index]
            : (Files.Count > 0 ? Files[^1] : null);
        UpdateBoundFileCounts();
        _hasEdits = true;
        OnPropertyChanged(nameof(HasChanges));
        FileAssignmentsChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Validates database name and all file rows (DLG-005 §7.3).</summary>
    public NewDatabaseValidationError? Validate()
    {
        var trimmedName = _databaseName.Trim();
        if (trimmedName.Length == 0)
            return new NewDatabaseValidationError(NewDatabaseValidationErrorKind.EmptyDatabaseName);

        if (trimmedName.Length > MaxDatabaseNameLength)
            return new NewDatabaseValidationError(NewDatabaseValidationErrorKind.DatabaseNameTooLong);

        var seenLogicalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < Files.Count; i++)
        {
            var row = Files[i];
            var logical = row.LogicalName.Trim();
            if (row.FileType == DatabaseFileType.FilestreamData)
            {
                return new NewDatabaseValidationError(
                    NewDatabaseValidationErrorKind.UnsupportedFileType,
                    RowIndex: i,
                    Detail: logical.Length > 0 ? logical : null);
            }

            if (logical.Length == 0)
                return new NewDatabaseValidationError(NewDatabaseValidationErrorKind.EmptyLogicalName, RowIndex: i);

            if (!seenLogicalNames.Add(logical))
                return new NewDatabaseValidationError(NewDatabaseValidationErrorKind.DuplicateLogicalName, RowIndex: i, Detail: logical);

            if (row.InitialSizeMb < row.MinInitialSizeMb)
                return new NewDatabaseValidationError(NewDatabaseValidationErrorKind.InvalidInitialSize, RowIndex: i, MinSizeMb: row.MinInitialSizeMb);

            var maxFileSizeMb = DatabaseFileAutogrowth.GetMaxFileSizeMb(row.FileType);
            if (row.InitialSizeMb > maxFileSizeMb)
            {
                return new NewDatabaseValidationError(
                    NewDatabaseValidationErrorKind.InitialSizeExceedsFileTypeLimit,
                    RowIndex: i,
                    Detail: logical,
                    MaxSizeMb: maxFileSizeMb);
            }

            if (row.Autogrowth.Validate(row.FileType, row.InitialSizeMb) is { } autogrowthError)
            {
                return autogrowthError.Kind switch
                {
                    DatabaseFileAutogrowthValidationErrorKind.MaxSizeLessThanInitialSize =>
                        new NewDatabaseValidationError(
                            NewDatabaseValidationErrorKind.MaxSizeLessThanInitialSize,
                            RowIndex: i,
                            Detail: logical,
                            MinSizeMb: autogrowthError.Limit),
                    DatabaseFileAutogrowthValidationErrorKind.MaxSizeExceedsFileTypeLimit =>
                        new NewDatabaseValidationError(
                            NewDatabaseValidationErrorKind.MaxSizeExceedsFileTypeLimit,
                            RowIndex: i,
                            Detail: logical,
                            MaxSizeMb: autogrowthError.Limit),
                    DatabaseFileAutogrowthValidationErrorKind.GrowthPercentOutOfRange =>
                        new NewDatabaseValidationError(
                            NewDatabaseValidationErrorKind.GrowthPercentOutOfRange,
                            RowIndex: i,
                            Detail: logical,
                            MinSizeMb: DatabaseFileAutogrowth.MinGrowthPercent,
                            MaxSizeMb: autogrowthError.Limit),
                    DatabaseFileAutogrowthValidationErrorKind.GrowthLessThanMinimum =>
                        new NewDatabaseValidationError(
                            NewDatabaseValidationErrorKind.GrowthLessThanMinimum,
                            RowIndex: i,
                            Detail: logical,
                            MinSizeMb: autogrowthError.Limit),
                    DatabaseFileAutogrowthValidationErrorKind.GrowthExceedsMaxSize =>
                        new NewDatabaseValidationError(
                            NewDatabaseValidationErrorKind.GrowthExceedsMaxSize,
                            RowIndex: i,
                            Detail: logical,
                            MaxSizeMb: autogrowthError.Limit),
                    DatabaseFileAutogrowthValidationErrorKind.GrowthExceedsFileTypeLimit =>
                        new NewDatabaseValidationError(
                            NewDatabaseValidationErrorKind.GrowthExceedsFileTypeLimit,
                            RowIndex: i,
                            Detail: logical,
                            MaxSizeMb: autogrowthError.Limit),
                    _ => throw new InvalidOperationException($"Unexpected autogrowth validation error: {autogrowthError.Kind}.")
                };
            }

            if (string.IsNullOrWhiteSpace(row.Path))
                return new NewDatabaseValidationError(NewDatabaseValidationErrorKind.EmptyPath, RowIndex: i);
        }

        return null;
    }

    /// <summary>Builds the ordered T-SQL batches to execute on OK (DLG-005 §7.4, §9).</summary>
    public IReadOnlyList<string> BuildBatches(
        DatabasePropertiesOptionsModel? options = null,
        DatabasePropertiesFilegroupsModel? filegroups = null)
    {
        var dbName = _databaseName.Trim();
        if (dbName.Length == 0)
            throw new InvalidOperationException("Database name is required.");

        var (createBatch, inlineFilegroups) = BuildCreateDatabaseBatch(dbName, options);
        var batches = new List<string> { createBatch };

        if (filegroups is { IsLoaded: true })
            batches.AddRange(filegroups.BuildPostCreateBatches(dbName, inlineFilegroups));

        if (options is { IsLoaded: true })
            batches.AddRange(options.BuildPostCreateBatches(dbName, emitDeferredReadOnly: false));

        if (!IsDefaultOwner)
        {
            var ownerName = _owner.Trim();
            batches.Add($"ALTER AUTHORIZATION ON DATABASE::{QuoteIdentifier(dbName)} TO {QuoteIdentifier(ownerName)};");
        }

        if (options is { IsLoaded: true } && options.BuildDeferredReadOnlyBatch(dbName) is { } readOnlyBatch)
            batches.Add(readOnlyBatch);

        return batches;
    }

    /// <summary>Builds the runnable T-SQL script separated by <c>GO</c> (DLG-005 §7.6, §9).</summary>
    public string BuildScript(
        DatabasePropertiesOptionsModel? options = null,
        DatabasePropertiesFilegroupsModel? filegroups = null)
    {
        var batches = BuildBatches(options, filegroups);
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

    /// <summary>Composes a server-side file path using the separator from the path or server default (DLG-005 §10).</summary>
    public static string ComposeServerFilePath(string directory, string fileName, string? fallbackReferencePath = null)
    {
        var dir = (directory ?? string.Empty).Trim();
        var file = (fileName ?? string.Empty).Trim();
        var separator = dir.Contains('\\', StringComparison.Ordinal) ||
                        (!dir.Contains('/', StringComparison.Ordinal) &&
                         (fallbackReferencePath?.Contains('\\', StringComparison.Ordinal) == true))
            ? '\\'
            : '/';

        if (dir.Length == 0)
            return file;

        if (dir.EndsWith('/') || dir.EndsWith('\\'))
            return dir + file;

        return dir + separator + file;
    }

    private (string Batch, HashSet<string> InlineFilegroups) BuildCreateDatabaseBatch(
        string dbName,
        DatabasePropertiesOptionsModel? options)
    {
        if (Files.Any(row => row.FileType == DatabaseFileType.FilestreamData))
            throw new NotSupportedException("Creating FILESTREAM files is not supported in New Database.");

        var containment = options is { IsLoaded: true } && !string.IsNullOrWhiteSpace(options.ContainmentType)
            ? options.ContainmentType
            : DatabasePropertiesOptionsModel.ContainmentNone;

        var sb = new StringBuilder();
        sb.Append("CREATE DATABASE ");
        sb.AppendLine(QuoteIdentifier(dbName));
        sb.Append(" CONTAINMENT = ");
        sb.AppendLine(containment);

        var dataRows = Files.Where(row => row.FileType == DatabaseFileType.Data).ToList();
        var logRows = Files.Where(row => row.FileType == DatabaseFileType.Log).ToList();
        var inlineFilegroups = new HashSet<string>(StringComparer.Ordinal);

        var primaryRows = dataRows
            .Where(row => string.Equals(row.Filegroup ?? "PRIMARY", "PRIMARY", StringComparison.Ordinal))
            .ToList();
        var otherGroups = dataRows
            .Where(row => !string.Equals(row.Filegroup ?? "PRIMARY", "PRIMARY", StringComparison.Ordinal))
            .GroupBy(row => row.Filegroup!.Trim(), StringComparer.Ordinal)
            .ToList();

        if (primaryRows.Count > 0)
        {
            inlineFilegroups.Add("PRIMARY");
            sb.AppendLine(" ON  PRIMARY");
            AppendFileSpecs(sb, primaryRows);
        }

        foreach (var group in otherGroups)
        {
            inlineFilegroups.Add(group.Key);
            sb.Append(", FILEGROUP ");
            sb.AppendLine(QuoteIdentifier(group.Key));
            AppendFileSpecs(sb, group.ToList());
        }

        if (logRows.Count > 0)
        {
            sb.AppendLine(" LOG ON");
            AppendFileSpecs(sb, logRows);
        }

        if (options is { IsLoaded: true, CollationChanged: true } &&
            !string.IsNullOrWhiteSpace(options.Collation) &&
            !string.Equals(options.Collation, DefaultCollationToken, StringComparison.Ordinal))
        {
            sb.Append(" COLLATE ");
            sb.Append(options.Collation);
        }

        sb.Append(';');
        return (sb.ToString(), inlineFilegroups);
    }

    private void AppendFileSpecs(StringBuilder sb, IReadOnlyList<DatabaseFileRow> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var logical = row.LogicalName.Trim();
            var fullPath = ComposeServerFilePath(row.Path, row.EffectiveFileName, _defaults.DefaultDataPath);

            sb.Append("( NAME = N");
            sb.Append(QuoteString(logical));
            sb.Append(", FILENAME = N");
            sb.Append(QuoteString(fullPath));

            sb.Append(" , SIZE = ");
            sb.Append(FormatSizeInExactSqlUnit(row.InitialSizeMb));
            sb.Append(" , MAXSIZE = ");
            sb.Append(FormatMaxSize(row.Autogrowth.MaxSizeMb));
            sb.Append(", FILEGROWTH = ");
            sb.Append(FormatFileGrowth(row.Autogrowth));

            sb.Append(" )");
            if (i < rows.Count - 1)
                sb.Append(',');
            sb.AppendLine();
        }
    }

    /// <summary>Largest whole-MB value whose KB representation fits in SQL Server's 32-bit signed integer limit (2,147,483,647 KB).</summary>
    private const int MaxSizeInKbUnitMb = int.MaxValue / 1024;

    private static string FormatSizeInExactSqlUnit(int sizeMb)
    {
        if (sizeMb <= MaxSizeInKbUnitMb)
            return FormattableString.Invariant($"{(long)sizeMb * 1024L}KB");
        if (sizeMb % 1024 == 0)
            return FormattableString.Invariant($"{sizeMb / 1024}GB");
        return FormattableString.Invariant($"{sizeMb}MB");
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
        return FormatSizeInExactSqlUnit(autogrowth.GrowthValue);
    }

    private static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static string QuoteString(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private void SyncAutoLogicalNames()
    {
        foreach (var row in Files)
        {
            if (row.IsPrimaryDataRow)
                row.SetAutoLogicalName(_databaseName);
            else if (row.IsInitialLogRow)
                row.SetAutoLogicalName(_databaseName + "_log");
        }
    }

    private void OnBoundFilegroupsChanged(object? sender, EventArgs e) => SyncFromBoundFilegroups();

    private Guid? ResolveFilegroupId(string? filegroupName)
    {
        if (_boundFilegroups is null || string.IsNullOrWhiteSpace(filegroupName))
            return null;

        var target = filegroupName.Trim();
        return _boundFilegroups.RowsFilegroups
            .FirstOrDefault(r => string.Equals(r.Name.Trim(), target, StringComparison.Ordinal))
            ?.Id;
    }

    private void SyncFromBoundFilegroups()
    {
        if (_boundFilegroups is null)
            return;

        var rows = _boundFilegroups.RowsFilegroups;
        var nextNames = _boundFilegroups.GetRowsFilegroupNames();
        _filegroups = nextNames.Count > 0 ? nextNames : ["PRIMARY"];

        var rowsById = new Dictionary<Guid, DatabasePropertiesFilegroupRow>(rows.Count);
        var nameCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        DatabasePropertiesFilegroupRow? primaryRow = null;

        foreach (var fgRow in rows)
        {
            rowsById[fgRow.Id] = fgRow;
            if (fgRow.IsPrimary && primaryRow is null)
                primaryRow = fgRow;

            var trimmed = fgRow.Name.Trim();
            if (trimmed.Length > 0)
                nameCounts[trimmed] = nameCounts.TryGetValue(trimmed, out var count) ? count + 1 : 1;
        }

        primaryRow ??= rows.FirstOrDefault();
        var fallbackName = primaryRow is not null && !string.IsNullOrWhiteSpace(primaryRow.Name)
            ? primaryRow.Name.Trim()
            : _filegroups[0];

        var assignmentsChanged = false;
        _syncingFilegroups = true;
        try
        {
            foreach (var file in Files)
            {
                if (!file.HasFilegroup)
                {
                    file.FilegroupId = null;
                    continue;
                }

                if (!file.CanEditFilegroup)
                {
                    file.FilegroupId = primaryRow?.Id;
                    continue;
                }

                if (file.FilegroupId is null && !string.IsNullOrWhiteSpace(file.Filegroup))
                    file.FilegroupId = ResolveFilegroupId(file.Filegroup);

                if (file.FilegroupId is { } fgId && rowsById.TryGetValue(fgId, out var fgRow))
                {
                    var trimmed = fgRow.Name.Trim();
                    if (trimmed.Length > 0 && nameCounts.GetValueOrDefault(trimmed) == 1)
                    {
                        if (!string.Equals(file.Filegroup, trimmed, StringComparison.Ordinal))
                        {
                            file.Filegroup = trimmed;
                            assignmentsChanged = true;
                        }
                    }
                }
                else
                {
                    file.FilegroupId = primaryRow?.Id;
                    if (!string.Equals(file.Filegroup, fallbackName, StringComparison.Ordinal))
                    {
                        file.Filegroup = fallbackName;
                        assignmentsChanged = true;
                    }
                }
            }
        }
        finally
        {
            _syncingFilegroups = false;
        }

        UpdateBoundFileCounts();
        OnPropertyChanged(nameof(Filegroups));
        if (assignmentsChanged)
            FileAssignmentsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateBoundFileCounts()
    {
        if (_boundFilegroups is null)
            return;

        _boundFilegroups.UpdateFileCounts(fgRow =>
            Files.Count(file => file.HasFilegroup && file.FilegroupId == fgRow.Id));
    }

    private void AttachRow(DatabaseFileRow row)
    {
        row.PropertyChanged += (_, args) =>
        {
            _hasEdits = true;
            OnPropertyChanged(nameof(HasChanges));
            if (args.PropertyName is nameof(DatabaseFileRow.FileType) or nameof(DatabaseFileRow.Filegroup))
            {
                if (!_syncingFilegroups && _boundFilegroups is not null)
                {
                    row.FilegroupId = row.HasFilegroup
                        ? ResolveFilegroupId(row.Filegroup)
                        : null;
                    UpdateBoundFileCounts();
                }

                if (!_syncingFilegroups)
                    FileAssignmentsChanged?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
