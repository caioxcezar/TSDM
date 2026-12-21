namespace Tsdm.Core;

/// <summary>Recovery state on the Options page (P2-012 §5).</summary>
public enum RestoreRecoveryState
{
    Recovery,
    NoRecovery,
    Standby
}

/// <summary>MOVE clause: restore the logical file to a new physical path (P2-012 §9).</summary>
public sealed record RestoreFileMove(string LogicalName, string PhysicalName);

/// <summary>WITH options of the RESTORE statements built from the Files and Options pages.</summary>
public sealed record RestoreStatementOptions(
    IReadOnlyList<RestoreFileMove> Moves,
    bool Replace = false,
    bool KeepReplication = false,
    bool RestrictedUser = false,
    RestoreRecoveryState RecoveryState = RestoreRecoveryState.Recovery,
    string? StandbyFile = null,
    DateTime? StopAt = null)
{
    public static RestoreStatementOptions Default { get; } = new([]);
}

/// <summary>One statement OK runs: the close-connections batch has no backup set. A <paramref name="Cleanup"/> step
/// runs after the others, even when one of them fails (<see cref="RestorePlan.RunStepsAsync"/>).</summary>
public sealed record RestoreStep(string Sql, RestoreBackupSet? Set, bool Cleanup = false);

/// <summary>Why the Files or Options page cannot be applied.</summary>
public enum RestoreOptionsError
{
    RestoreAsRequired,
    RestoreAsDuplicate,
    RelocateFolderRequired,
    StandbyFileRequired
}

/// <summary>Files and Options pages state (P2-012 §4, §5, §7.2, §10).</summary>
public sealed partial class RestoreDatabaseModel
{
    private readonly Dictionary<string, string> _restoreAsEdits = new(StringComparer.Ordinal);
    private IReadOnlyList<RestoreBackupFile> _files = [];
    private IReadOnlyList<string> _existingDatabases = [];
    private string _defaultDataFolder = string.Empty;
    private string _defaultLogFolder = string.Empty;
    private string _dataFileFolder = string.Empty;
    private string _logFileFolder = string.Empty;
    private bool _relocateAllFiles;
    private bool _relocateTouched;
    private bool _replace;
    private bool _keepReplication;
    private bool _restrictedUser;
    private RestoreRecoveryState _recoveryState;
    private string _standbyFile = string.Empty;
    private bool _closeExistingConnections;
    private bool _promptBeforeEachBackup;

    /// <summary>Files of the plan's full backup (RESTORE FILELISTONLY), in backup order.</summary>
    public IReadOnlyList<RestoreBackupFile> Files => _files;

    /// <summary>Existing databases on the server (Destination combo); decides whether closing
    /// connections applies and whether a renamed restore can collide with the source's files.</summary>
    public IReadOnlyList<string> ExistingDatabases => _existingDatabases;

    public bool DestinationExists => _existingDatabases.Contains(DestinationDatabase.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Restoring under a name other than the source's moves the files to new names (P2-012 §7.2).</summary>
    public bool IsRenamed =>
        !string.IsNullOrWhiteSpace(SourceDatabase) && !string.IsNullOrWhiteSpace(DestinationDatabase) &&
        !string.Equals(SourceDatabase, DestinationDatabase.Trim(), StringComparison.OrdinalIgnoreCase);

    public string DefaultDataFolder => _defaultDataFolder;

    public string DefaultLogFolder => _defaultLogFolder;

    public void SetExistingDatabases(IReadOnlyList<string> databases)
    {
        _existingDatabases = [.. databases];
        OnChanged();
    }

    /// <summary>Server default data and log folders; also the starting relocation folders.</summary>
    public void SetDefaultFolders(string dataFolder, string logFolder)
    {
        _defaultDataFolder = dataFolder;
        _defaultLogFolder = string.IsNullOrWhiteSpace(logFolder) ? dataFolder : logFolder;
        if (string.IsNullOrWhiteSpace(_dataFileFolder))
            _dataFileFolder = _defaultDataFolder;
        if (string.IsNullOrWhiteSpace(_logFileFolder))
            _logFileFolder = _defaultLogFolder;
        ApplyForeignPathDefault();
        OnChanged();
    }

    public void SetFiles(IReadOnlyList<RestoreBackupFile> files)
    {
        _files = [.. files];
        _restoreAsEdits.Clear();
        ApplyForeignPathDefault();
        OnChanged();
    }

    public bool RelocateAllFiles
    {
        get => _relocateAllFiles;
        set
        {
            _relocateTouched = true;
            if (_relocateAllFiles == value)
                return;
            _relocateAllFiles = value;
            _restoreAsEdits.Clear();
            OnChanged();
        }
    }

    public string DataFileFolder
    {
        get => _dataFileFolder;
        set => SetFolder(ref _dataFileFolder, value);
    }

    public string LogFileFolder
    {
        get => _logFileFolder;
        set => SetFolder(ref _logFileFolder, value);
    }

    /// <summary>Restore As path of a file: an edit wins, then relocation and renaming (P2-012 §5, §7.2).</summary>
    public string RestoreAs(RestoreBackupFile file)
    {
        if (_restoreAsEdits.TryGetValue(file.LogicalName, out var edited))
            return edited;
        if (!IsRenamed && !_relocateAllFiles)
            return file.PhysicalName;

        var isLog = file.Type == 'L';
        var name = IsRenamed ? RenamedFileName(file) : ServerPathText.FileName(file.PhysicalName);
        var folder = _relocateAllFiles
            ? (isLog ? _logFileFolder : _dataFileFolder)
            : (isLog ? _defaultLogFolder : _defaultDataFolder);
        if (string.IsNullOrWhiteSpace(folder))
            folder = ServerPathText.Directory(file.PhysicalName);
        return ServerPathText.Combine(folder, name);
    }

    public void SetRestoreAs(RestoreBackupFile file, string path)
    {
        path ??= string.Empty;
        if (string.Equals(RestoreAs(file), path, StringComparison.Ordinal))
            return;
        _restoreAsEdits[file.LogicalName] = path;
        OnChanged();
    }

    /// <summary>MOVE clauses for the files whose Restore As differs from the backup's path.</summary>
    public IReadOnlyList<RestoreFileMove> Moves =>
        _files.Select(file => new RestoreFileMove(file.LogicalName, RestoreAs(file).Trim()))
            .Where((move, index) => !string.Equals(move.PhysicalName, _files[index].PhysicalName, StringComparison.Ordinal))
            .ToList();

    /// <summary>Restore As paths that are the source database's own files while restoring a copy
    /// next to it: the banner warns (P2-012 §7.2).</summary>
    public IReadOnlyList<RestoreBackupFile> FilesCollidingWithSource =>
        IsRenamed && _existingDatabases.Contains(SourceDatabase!, StringComparer.OrdinalIgnoreCase)
            ? _files.Where(file => string.Equals(RestoreAs(file).Trim(), file.PhysicalName, StringComparison.OrdinalIgnoreCase)).ToList()
            : [];

    public RestoreOptionsError? FilesError
    {
        get
        {
            if (_relocateAllFiles && (string.IsNullOrWhiteSpace(_dataFileFolder) || string.IsNullOrWhiteSpace(_logFileFolder)))
                return RestoreOptionsError.RelocateFolderRequired;
            var paths = _files.Select(file => RestoreAs(file).Trim()).ToList();
            if (paths.Any(string.IsNullOrEmpty))
                return RestoreOptionsError.RestoreAsRequired;
            return paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Count
                ? RestoreOptionsError.RestoreAsDuplicate
                : null;
        }
    }

    public bool Replace
    {
        get => _replace;
        set => Set(ref _replace, value);
    }

    /// <summary>KEEP_REPLICATION cannot be combined with NORECOVERY.</summary>
    public bool CanKeepReplication => _recoveryState != RestoreRecoveryState.NoRecovery;

    public bool KeepReplication
    {
        get => _keepReplication && CanKeepReplication;
        set => Set(ref _keepReplication, value);
    }

    public bool RestrictedUser
    {
        get => _restrictedUser;
        set => Set(ref _restrictedUser, value);
    }

    public RestoreRecoveryState RecoveryState
    {
        get => _recoveryState;
        set => Set(ref _recoveryState, value);
    }

    public string StandbyFile
    {
        get => _standbyFile;
        set
        {
            value ??= string.Empty;
            if (string.Equals(_standbyFile, value, StringComparison.Ordinal))
                return;
            _standbyFile = value;
            OnChanged();
        }
    }

    public bool CloseExistingConnections
    {
        get => _closeExistingConnections;
        set => Set(ref _closeExistingConnections, value);
    }

    public bool PromptBeforeEachBackup
    {
        get => _promptBeforeEachBackup;
        set => Set(ref _promptBeforeEachBackup, value);
    }

    public RestoreOptionsError? OptionsError =>
        _recoveryState == RestoreRecoveryState.Standby && string.IsNullOrWhiteSpace(_standbyFile)
            ? RestoreOptionsError.StandbyFileRequired
            : null;

    public RestoreStatementOptions StatementOptions =>
        new(Moves, _replace, KeepReplication, _restrictedUser, _recoveryState, _standbyFile.Trim(), _targetTime);

    /// <summary>Statements OK runs in order: closing connections (only for an existing
    /// destination), then one RESTORE per checked backup set, then, after closing connections, the
    /// MULTI_USER cleanup step that runs even when a RESTORE fails.</summary>
    public IReadOnlyList<RestoreStep> BuildSteps()
    {
        var destination = DestinationDatabase.Trim();
        var steps = new List<RestoreStep>();
        if (_closeExistingConnections && DestinationExists)
            steps.Add(new RestoreStep(RestorePlan.BuildCloseConnectionsBatch(destination), null));
        var sets = CheckedSets;
        var batches = RestorePlan.BuildRestoreBatches(destination, sets, StatementOptions);
        steps.AddRange(batches.Select((sql, index) => new RestoreStep(sql, sets[index])));
        if (_closeExistingConnections && DestinationExists)
            steps.Add(new RestoreStep(RestorePlan.BuildMultiUserBatch(destination), null, Cleanup: true));
        return steps;
    }

    public IReadOnlyList<string> BuildBatches() => BuildSteps().Select(step => step.Sql).ToList();

    public string BuildScript() => RestorePlan.JoinBatches(BuildBatches());

    /// <summary>New-name file names: <c>&lt;name&gt;.mdf</c>, <c>&lt;name&gt;_1.ndf</c>…,
    /// <c>&lt;name&gt;_log.ldf</c>, <c>&lt;name&gt;_log1.ldf</c>…; FILESTREAM and full-text
    /// containers keep their logical name as a suffix (P2-012 §7.2).</summary>
    private string RenamedFileName(RestoreBackupFile file)
    {
        var name = DestinationDatabase.Trim();
        if (file.Type is 'S' or 'F')
            return name + "_" + file.LogicalName;
        var isLog = file.Type == 'L';
        var index = _files.Where(other => (other.Type == 'L') == isLog && other.Type is not ('S' or 'F'))
            .TakeWhile(other => !ReferenceEquals(other, file)).Count();
        if (isLog)
            return index == 0 ? name + "_log.ldf" : name + "_log" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".ldf";
        return index == 0 ? name + ".mdf" : name + "_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".ndf";
    }

    /// <summary>A backup taken on the other OS has file names the server cannot use, so relocation
    /// starts checked with the server's default folders (P2-012 §10).</summary>
    private void ApplyForeignPathDefault()
    {
        if (_relocateTouched || _files.Count == 0 || string.IsNullOrWhiteSpace(_defaultDataFolder))
            return;
        var serverIsWindows = ServerPathText.IsWindowsPath(_defaultDataFolder);
        _relocateAllFiles = _files.Any(file => ServerPathText.IsWindowsPath(file.PhysicalName) != serverIsWindows);
    }

    private void SetFolder(ref string field, string value)
    {
        value ??= string.Empty;
        if (string.Equals(field, value, StringComparison.Ordinal))
            return;
        field = value;
        if (_relocateAllFiles)
            _restoreAsEdits.Clear();
        OnChanged();
    }

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        OnChanged();
    }
}

/// <summary>Server path text helpers that work for both Windows and Linux hosted engines.</summary>
public static class ServerPathText
{
    public static bool IsWindowsPath(string path) =>
        path.Length >= 2 && (path[1] == ':' || path.StartsWith(@"\\", StringComparison.Ordinal));

    public static string FileName(string path)
    {
        var separator = path.LastIndexOfAny(['/', '\\']);
        return separator < 0 ? path : path[(separator + 1)..];
    }

    public static string Directory(string path)
    {
        var separator = path.LastIndexOfAny(['/', '\\']);
        return separator <= 0 ? (separator == 0 ? path[..1] : string.Empty) : path[..separator];
    }

    public static string Combine(string folder, string name)
    {
        var separator = IsWindowsPath(folder) || (folder.Contains('\\', StringComparison.Ordinal) && !folder.Contains('/', StringComparison.Ordinal)) ? '\\' : '/';
        return folder.Length == 0 ? name : folder.TrimEnd('/', '\\') + separator + name;
    }
}
