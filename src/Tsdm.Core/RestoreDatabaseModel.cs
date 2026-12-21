using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>Backup set kinds reported by <c>RESTORE HEADERONLY</c> (column <c>BackupType</c>).</summary>
public enum RestoreBackupType
{
    Full = 1,
    TransactionLog = 2,
    File = 4,
    Differential = 5,
    FileDifferential = 6,
    Partial = 7,
    PartialDifferential = 8
}

/// <summary>One backup set on a backup device, with the documented grid columns (P2-012 §5).</summary>
public sealed record RestoreBackupSet(
    string DevicePath,
    int Position,
    string? Name,
    RestoreBackupType Type,
    string ServerName,
    string DatabaseName,
    decimal FirstLsn,
    decimal LastLsn,
    decimal CheckpointLsn,
    decimal DatabaseBackupLsn,
    DateTime StartDate,
    DateTime FinishDate,
    long Size,
    string UserName,
    DateTime? Expiration)
{
    /// <summary>Component column: file and filegroup backups show <c>File</c>, everything else <c>Database</c>.</summary>
    public bool IsFileComponent => Type is RestoreBackupType.File or RestoreBackupType.FileDifferential;

    public bool IsLog => Type == RestoreBackupType.TransactionLog;
}

/// <summary>One file listed by <c>RESTORE FILELISTONLY</c>.</summary>
public sealed record RestoreBackupFile(string LogicalName, char Type, string PhysicalName);

/// <summary>Result of <c>RESTORE VERIFYONLY</c> for one backup set.</summary>
public sealed record RestoreVerifyResult(RestoreBackupSet Set, bool IsValid, string? Message);

/// <summary>Why a checked combination of backup sets cannot be restored (P2-012 §5 banner).</summary>
public enum RestorePlanError
{
    NoBackupSelected,
    NoFullBackup,
    MultipleFullBackups,
    DifferentialNotBasedOnFull,
    LogChainBroken,
    UnsupportedComponent
}

/// <summary>Where the Restore Database dialog reads backup sets from (P2-012 §4, §5).</summary>
public enum RestoreSourceMode
{
    Database,
    Device
}

/// <summary>One backup set mapped onto the normalized [0, 1] timeline track (P2-012 §5).</summary>
public sealed record RestoreTimelineSegment(RestoreBackupSet Set, double StartFraction, double EndFraction);

/// <summary>Interval across a database's backup sets used by the Backup Timeline dialog (P2-012 §5).</summary>
public sealed class RestoreTimelineRange
{
    private RestoreTimelineRange(DateTime start, DateTime end, IReadOnlyList<RestoreTimelineSegment> segments)
    {
        Start = start;
        End = end;
        TotalSeconds = Math.Max(0d, (end - start).TotalSeconds);
        Segments = segments;
    }

    public DateTime Start { get; }

    public DateTime End { get; }

    public double TotalSeconds { get; }

    public IReadOnlyList<RestoreTimelineSegment> Segments { get; }

    public DateTime TimeAtOffset(double seconds)
    {
        if (TotalSeconds <= 0d)
            return End;
        var clamped = Math.Clamp(seconds, 0d, TotalSeconds);
        if (clamped >= TotalSeconds)
            return End;
        return Start.AddSeconds(Math.Round(clamped));
    }

    public double OffsetOf(DateTime time) =>
        TotalSeconds <= 0d ? 0d : Math.Clamp((time - Start).TotalSeconds, 0d, TotalSeconds);

    public static RestoreTimelineRange? FromSets(IEnumerable<RestoreBackupSet> sets)
    {
        var dated = sets.Where(set => set.FinishDate != default).ToList();
        if (dated.Count == 0)
            return null;

        var start = dated.Min(set => set.StartDate != default && set.StartDate <= set.FinishDate ? set.StartDate : set.FinishDate);
        var end = dated.Max(set => set.FinishDate);
        var total = (end - start).TotalSeconds;
        var segments = dated
            .OrderBy(set => set.FinishDate)
            .ThenBy(set => set.Position)
            .Select(set =>
            {
                var setStart = set.StartDate != default && set.StartDate <= set.FinishDate ? set.StartDate : set.FinishDate;
                var startFraction = total <= 0d ? 0d : Math.Clamp((setStart - start).TotalSeconds / total, 0d, 1d);
                var endFraction = total <= 0d ? 1d : Math.Clamp((set.FinishDate - start).TotalSeconds / total, 0d, 1d);
                return new RestoreTimelineSegment(set, startFraction, endFraction);
            })
            .ToList();
        return new RestoreTimelineRange(start, end, segments);
    }
}

/// <summary>Builds and checks restore plans from backup history or device backup sets (P2-012 §7.1, §9).</summary>
public static class RestorePlan
{
    /// <summary>Percent step reported by the server while restoring (P2-012 §7.3).</summary>
    public const int StatsPercent = 5;

    /// <summary>Maps <c>msdb.dbo.backupset.type</c> single-character codes to <see cref="RestoreBackupType"/>.</summary>
    public static RestoreBackupType ParseHistoryBackupType(string? code) => code?.Trim().ToUpperInvariant() switch
    {
        "D" => RestoreBackupType.Full,
        "I" => RestoreBackupType.Differential,
        "L" => RestoreBackupType.TransactionLog,
        "F" => RestoreBackupType.File,
        "G" => RestoreBackupType.FileDifferential,
        "P" => RestoreBackupType.Partial,
        "Q" => RestoreBackupType.PartialDifferential,
        _ => RestoreBackupType.Full
    };

    /// <summary>Newest full backup, the newest differential based on it, then the log chain
    /// up to <paramref name="targetTime"/> (or the last backup taken when null) (P2-012 §7.1).
    /// Returns the proposed sets in restore order.</summary>
    public static IReadOnlyList<RestoreBackupSet> Propose(IEnumerable<RestoreBackupSet> sets, DateTime? targetTime = null)
    {
        var all = sets.ToList();
        var full = all.Where(set => set.Type == RestoreBackupType.Full &&
                (targetTime is null || set.FinishDate <= targetTime.Value))
            .OrderByDescending(set => set.CheckpointLsn).ThenByDescending(set => set.FinishDate)
            .FirstOrDefault();
        if (full is null)
            return [];

        var plan = new List<RestoreBackupSet> { full };
        var differential = all.Where(set => set.Type == RestoreBackupType.Differential &&
                set.DatabaseBackupLsn == full.CheckpointLsn && set.LastLsn > full.LastLsn &&
                (targetTime is null || set.FinishDate <= targetTime.Value))
            .OrderByDescending(set => set.LastLsn)
            .FirstOrDefault();
        if (differential is not null)
            plan.Add(differential);

        if (targetTime is { } target && plan[^1].FinishDate >= target)
            return plan;

        var current = plan[^1].LastLsn;
        var logs = all.Where(set => set.IsLog).OrderBy(set => set.FirstLsn).ToList();
        while (logs.FirstOrDefault(log => log.FirstLsn <= current && log.LastLsn > current) is { } next)
        {
            plan.Add(next);
            current = next.LastLsn;
            if (targetTime is { } stopAt && next.FinishDate >= stopAt)
                break;
        }

        return plan;
    }

    /// <summary>Orders checked sets for restore and reports the first rule they break.</summary>
    public static RestorePlanError? Validate(IEnumerable<RestoreBackupSet> checkedSets)
    {
        var ordered = Order(checkedSets);
        if (ordered.Count == 0)
            return RestorePlanError.NoBackupSelected;
        if (ordered.Any(set => set.IsFileComponent || set.Type is RestoreBackupType.Partial or RestoreBackupType.PartialDifferential))
            return RestorePlanError.UnsupportedComponent;

        var fulls = ordered.Count(set => set.Type == RestoreBackupType.Full);
        if (fulls == 0)
            return RestorePlanError.NoFullBackup;
        if (fulls > 1)
            return RestorePlanError.MultipleFullBackups;

        var full = ordered[0];
        var differentials = ordered.Where(set => set.Type == RestoreBackupType.Differential).ToList();
        if (differentials.Count > 1 || differentials.Any(set => set.DatabaseBackupLsn != full.CheckpointLsn))
            return RestorePlanError.DifferentialNotBasedOnFull;

        var current = (differentials.FirstOrDefault() ?? full).LastLsn;
        foreach (var log in ordered.Where(set => set.IsLog))
        {
            if (log.FirstLsn > current || log.LastLsn <= current)
                return RestorePlanError.LogChainBroken;
            current = log.LastLsn;
        }

        return null;
    }

    /// <summary>Restore order: full, then differential, then logs by LSN.</summary>
    public static IReadOnlyList<RestoreBackupSet> Order(IEnumerable<RestoreBackupSet> sets) =>
        sets.OrderBy(set => set.Type switch
            {
                RestoreBackupType.Full or RestoreBackupType.File or RestoreBackupType.Partial => 0,
                RestoreBackupType.TransactionLog => 2,
                _ => 1
            })
            .ThenBy(set => set.FirstLsn)
            .ToList();

    /// <summary>The RESTORE statements OK runs, one batch per backup set: all but the last use
    /// NORECOVERY and every statement reports progress with <c>STATS = 5</c> (P2-012 §7.3, §9).
    /// MOVE, REPLACE and RESTRICTED_USER go on the first statement; KEEP_REPLICATION and the chosen
    /// recovery state go on the last (P2-012 §4 Options).</summary>
    public static IReadOnlyList<string> BuildRestoreBatches(string destinationDatabase, IEnumerable<RestoreBackupSet> sets,
        RestoreStatementOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDatabase);
        options ??= RestoreStatementOptions.Default;
        var ordered = Order(sets);
        var batches = new List<string>(ordered.Count);
        for (var index = 0; index < ordered.Count; index++)
        {
            var set = ordered[index];
            var first = index == 0;
            var last = index == ordered.Count - 1;
            var builder = new StringBuilder();
            builder.Append(set.IsLog ? "RESTORE LOG " : "RESTORE DATABASE ")
                .Append(QuoteName(destinationDatabase))
                .Append(" FROM DISK = ").Append(QuoteString(set.DevicePath))
                .Append(" WITH FILE = ").Append(set.Position.ToString(CultureInfo.InvariantCulture));
            if (first)
            {
                foreach (var move in options.Moves)
                {
                    builder.Append(',').Append(Environment.NewLine).Append("    MOVE ")
                        .Append(QuoteString(move.LogicalName)).Append(" TO ").Append(QuoteString(move.PhysicalName));
                }
            }

            if (last && options.KeepReplication && options.RecoveryState != RestoreRecoveryState.NoRecovery)
                builder.Append(", KEEP_REPLICATION");
            if (!last || options.RecoveryState == RestoreRecoveryState.NoRecovery)
                builder.Append(", NORECOVERY");
            else if (options.RecoveryState == RestoreRecoveryState.Standby)
                builder.Append(", STANDBY = ").Append(QuoteString(options.StandbyFile ?? string.Empty));
            else
                builder.Append(", RECOVERY");
            if (set.IsLog && options.StopAt is { } stopAt)
                builder.Append(", STOPAT = ").Append(QuoteString(stopAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)));
            if (first && options.Replace)
                builder.Append(", REPLACE");
            if (first && options.RestrictedUser)
                builder.Append(", RESTRICTED_USER");
            builder.Append(", STATS = ").Append(StatsPercent.ToString(CultureInfo.InvariantCulture)).Append(';');
            batches.Add(builder.ToString());
        }

        return batches;
    }

    /// <summary>Close existing connections (P2-012 §9): switch to master, then roll back other sessions.</summary>
    public static string BuildCloseConnectionsBatch(string destinationDatabase) =>
        "USE [master];" + Environment.NewLine + "ALTER DATABASE " + QuoteName(destinationDatabase) +
        " SET SINGLE_USER WITH ROLLBACK IMMEDIATE;";

    /// <summary>Undoes Close existing connections (P2-012 §9): sets the destination back to MULTI_USER when it is
    /// still online and single-user. This happens when a RESTORE failed (for example, without REPLACE), or when the
    /// restored backup was itself taken in SINGLE_USER mode. A database left Restoring, or one restored with
    /// RESTRICTED_USER, is not touched.</summary>
    public static string BuildMultiUserBatch(string destinationDatabase) =>
        "USE [master];" + Environment.NewLine +
        "IF EXISTS (SELECT 1 FROM sys.databases WHERE name = " + QuoteString(destinationDatabase) +
        " AND user_access = 1 AND state = 0)" + Environment.NewLine +
        "    ALTER DATABASE " + QuoteName(destinationDatabase) + " SET MULTI_USER;";

    /// <summary>Runs the plan's steps in order on <paramref name="session"/> (P2-012 §7.3). Before each backup set
    /// step, <paramref name="continueBefore"/> may stop the run (Prompt before restoring each backup).
    /// <see cref="RestoreStep.Cleanup"/> steps run last, whether the run finished, stopped, failed or was
    /// cancelled. When the run already failed, a cleanup error is dropped so the restore error is the one reported.
    /// Returns the backup set the run stopped before, or null.</summary>
    public static async Task<RestoreBackupSet?> RunStepsAsync(
        IRestoreDatabaseSession session,
        IReadOnlyList<RestoreStep> steps,
        IProgress<int> progress,
        Func<RestoreStep, int, Task<bool>>? continueBefore,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(progress);
        // No ConfigureAwait(false): continueBefore shows a prompt and must run on the caller's (UI) context.
        var main = steps.Where(step => !step.Cleanup).ToList();
        var cleanup = steps.Where(step => step.Cleanup).ToList();
        RestoreBackupSet? stoppedBefore = null;
        var failed = true;
        try
        {
            var restored = 0;
            for (var index = 0; index < main.Count; index++)
            {
                var step = main[index];
                if (step.Set is { } set && continueBefore != null && !await continueBefore(step, restored))
                {
                    stoppedBefore = set;
                    break;
                }

                var stepIndex = index;
                await session.RestoreAsync([step.Sql],
                    new MappedProgress(progress, percent => OverallPercent(stepIndex, main.Count, percent)),
                    cancellationToken);
                if (step.Set is not null)
                    restored++;
            }

            failed = false;
        }
        finally
        {
            foreach (var step in cleanup)
            {
                try
                {
                    // Runs even after cancellation: the database must not stay single-user.
                    await session.RestoreAsync([step.Sql], new MappedProgress(progress, _ => 100), CancellationToken.None);
                }
                catch (Exception) when (failed)
                {
                    // The restore error is the one to show.
                }
            }
        }

        return stoppedBefore;
    }

    private sealed class MappedProgress(IProgress<int> inner, Func<int, int> map) : IProgress<int>
    {
        public void Report(int value) => inner.Report(map(value));
    }

    /// <summary>Script text for the plan: the batches separated by GO.</summary>
    public static string BuildScript(string destinationDatabase, IEnumerable<RestoreBackupSet> sets,
        RestoreStatementOptions? options = null) =>
        JoinBatches(BuildRestoreBatches(destinationDatabase, sets, options));

    public static string JoinBatches(IEnumerable<string> batches) =>
        string.Join(Environment.NewLine, batches.Select(batch => batch + Environment.NewLine + "GO"));

    public static string BuildVerifyStatement(RestoreBackupSet set) =>
        "RESTORE VERIFYONLY FROM DISK = " + QuoteString(set.DevicePath) +
        " WITH FILE = " + set.Position.ToString(CultureInfo.InvariantCulture) + ";";

    public static string BuildHeaderOnlyStatement(string devicePath) =>
        "RESTORE HEADERONLY FROM DISK = " + QuoteString(devicePath) + ";";

    public static string BuildFileListOnlyStatement(string devicePath, int position) =>
        "RESTORE FILELISTONLY FROM DISK = " + QuoteString(devicePath) +
        " WITH FILE = " + position.ToString(CultureInfo.InvariantCulture) + ";";

    /// <summary>Overall progress across steps from the per-statement STATS percent.</summary>
    public static int OverallPercent(int stepIndex, int stepCount, int stepPercent) =>
        stepCount <= 0 ? 0 : Math.Clamp((stepIndex * 100 + Math.Clamp(stepPercent, 0, 100)) / stepCount, 0, 100);

    /// <summary>Parses the server's "<c>n percent processed.</c>" STATS message.</summary>
    public static int? ParseStatsPercent(string message)
    {
        var marker = message.IndexOf(" percent processed", StringComparison.OrdinalIgnoreCase);
        if (marker <= 0)
            return null;
        var start = marker;
        while (start > 0 && char.IsAsciiDigit(message[start - 1]))
            start--;
        return start < marker && int.TryParse(message.AsSpan(start, marker - start), NumberStyles.None,
            CultureInfo.InvariantCulture, out var percent) ? percent : null;
    }

    internal static string QuoteName(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    internal static string QuoteString(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}

/// <summary>Opens backup devices, verifies media and runs the restore for the Restore Database
/// task dialog (P2-012 §9).</summary>
public interface IRestoreDatabaseSession : IAsyncDisposable
{
    /// <summary>Directory the Select backup devices picker starts in (the instance backup folder).</summary>
    Task<string> LoadDefaultBackupDirectoryAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Server default data and log folders: Restore As defaults for a new name and the
    /// starting relocation folders (P2-012 §7.2).</summary>
    Task<(string DataFolder, string LogFolder)> LoadDefaultFileFoldersAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult((string.Empty, string.Empty));

    /// <summary>Existing databases offered by the editable Destination ▸ Database combo.</summary>
    Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default);

    /// <summary>Databases that have disk backup history in <c>msdb</c> (Source ▸ Database, P2-012 §5).</summary>
    Task<IReadOnlyList<string>> ListBackupHistoryDatabasesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>Backup sets recorded in <c>msdb</c> for <paramref name="databaseName"/> (P2-012 §9).</summary>
    Task<IReadOnlyList<RestoreBackupSet>> ReadBackupHistoryAsync(string databaseName, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RestoreBackupSet>>([]);

    Task<IReadOnlyList<RestoreBackupSet>> ReadBackupSetsAsync(string devicePath, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RestoreBackupFile>> ReadFileListAsync(RestoreBackupSet set, CancellationToken cancellationToken = default);

    Task<RestoreVerifyResult> VerifyAsync(RestoreBackupSet set, CancellationToken cancellationToken = default);

    /// <summary>Runs the batches in order and reports overall percent complete.</summary>
    Task RestoreAsync(IReadOnlyList<string> batches, IProgress<int> progress, CancellationToken cancellationToken = default);
}

/// <summary>State of the Restore Database dialog's source, timeline and plan (P2-012 §4, §5, §7.1).</summary>
public sealed partial class RestoreDatabaseModel
{
    private readonly List<string> _devices = [];
    private readonly List<RestoreBackupSet> _deviceSets = [];
    private readonly List<string> _historyDatabases = [];
    private readonly List<RestoreBackupSet> _historySets = [];
    private readonly HashSet<RestoreBackupSet> _checked = [];
    private RestoreSourceMode _sourceMode = RestoreSourceMode.Database;
    private string? _historyDatabase;
    private string? _deviceSourceDatabase;
    private string _destinationDatabase;
    private DateTime? _targetTime;

    public RestoreDatabaseModel(string? initialDatabase = null)
    {
        _destinationDatabase = initialDatabase ?? string.Empty;
        InitialDatabase = initialDatabase;
    }

    /// <summary>Database the dialog was opened on (title and default destination).</summary>
    public string? InitialDatabase { get; }

    public event EventHandler? Changed;

    public RestoreSourceMode SourceMode
    {
        get => _sourceMode;
        set
        {
            if (_sourceMode == value)
                return;
            var previous = SourceDatabase;
            _sourceMode = value;
            _targetTime = null;
            _restoreAsEdits.Clear();
            UpdateDestinationFromSource(previous, SourceDatabase);
            ProposePlan();
        }
    }

    /// <summary>Databases with backup history in <c>msdb</c> (Source ▸ Database list).</summary>
    public IReadOnlyList<string> HistoryDatabases => _historyDatabases;

    /// <summary>Selected database under Source ▸ Database.</summary>
    public string? HistoryDatabase => _historyDatabase;

    public IReadOnlyList<string> Devices => _devices;

    /// <summary>Databases found in the selected backup files (Source ▸ Database list under Device).</summary>
    public IReadOnlyList<string> SourceDatabases =>
        _deviceSets.Select(set => set.DatabaseName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public string? SourceDatabase
    {
        get => _sourceMode == RestoreSourceMode.Database ? _historyDatabase : _deviceSourceDatabase;
        set
        {
            var previous = SourceDatabase;
            if (string.Equals(previous, value, StringComparison.Ordinal))
                return;
            if (_sourceMode == RestoreSourceMode.Database)
                _historyDatabase = value;
            else
                _deviceSourceDatabase = value;
            _targetTime = null;
            UpdateDestinationFromSource(previous, value);
            _restoreAsEdits.Clear();
            ProposePlan();
        }
    }

    public string DestinationDatabase
    {
        get => _destinationDatabase;
        set
        {
            value ??= string.Empty;
            if (string.Equals(_destinationDatabase, value, StringComparison.Ordinal))
                return;
            _destinationDatabase = value;
            _restoreAsEdits.Clear();
            OnChanged();
        }
    }

    /// <summary>Point-in-time target chosen through Timeline...; null restores to the last backup taken.</summary>
    public DateTime? TargetTime
    {
        get => _targetTime;
        set
        {
            if (_targetTime == value)
                return;
            _targetTime = value;
            ProposePlan();
        }
    }

    /// <summary>Backup interval spanned by the active source database's backup sets.</summary>
    public RestoreTimelineRange? TimelineRange => RestoreTimelineRange.FromSets(BackupSets);

    /// <summary>Backup sets of the selected source database, oldest first (grid rows).</summary>
    public IReadOnlyList<RestoreBackupSet> BackupSets =>
        (_sourceMode == RestoreSourceMode.Database
            ? _historySets
            : _deviceSets.Where(set => string.Equals(set.DatabaseName, _deviceSourceDatabase, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(set => set.FinishDate).ThenBy(set => set.Position).ToList();

    public IReadOnlyList<RestoreBackupSet> CheckedSets => RestorePlan.Order(BackupSets.Where(_checked.Contains));

    public bool IsChecked(RestoreBackupSet set) => _checked.Contains(set);

    public void SetChecked(RestoreBackupSet set, bool isChecked)
    {
        if (isChecked ? _checked.Add(set) : _checked.Remove(set))
            OnChanged();
    }

    /// <summary>Last backup in the plan, shown as "Restore to: The last backup taken (…)".</summary>
    public RestoreBackupSet? LastPlannedSet => CheckedSets.LastOrDefault();

    public RestorePlanError? PlanError => RestorePlan.Validate(CheckedSets);

    /// <summary>OK has an action once any backup set is checked.</summary>
    public bool HasChanges => _checked.Count > 0;

    /// <summary>Updates the list of databases with backup history in <c>msdb</c>.</summary>
    public void SetHistoryDatabases(IEnumerable<string> databases)
    {
        _historyDatabases.Clear();
        _historyDatabases.AddRange(databases);
        OnChanged();
    }

    /// <summary>Loads backup history sets for <paramref name="databaseName"/> and proposes a plan
    /// (P2-012 §7.1).</summary>
    public void SetHistoryBackupSets(string? databaseName, IEnumerable<RestoreBackupSet> sets)
    {
        var previous = SourceDatabase;
        _sourceMode = RestoreSourceMode.Database;
        _historyDatabase = databaseName;
        _historySets.Clear();
        _historySets.AddRange(sets);
        _targetTime = null;
        _restoreAsEdits.Clear();
        UpdateDestinationFromSource(previous, _historyDatabase);
        ProposePlan();
    }

    /// <summary>Replaces the device list and its backup sets, then picks the source database and
    /// proposes a plan (P2-012 §7.1).</summary>
    public void SetDevices(IEnumerable<(string Path, IReadOnlyList<RestoreBackupSet> Sets)> devices)
    {
        var previous = SourceDatabase;
        _sourceMode = RestoreSourceMode.Device;
        _devices.Clear();
        _deviceSets.Clear();
        _checked.Clear();
        _targetTime = null;
        foreach (var (path, sets) in devices)
        {
            _devices.Add(path);
            _deviceSets.AddRange(sets);
        }

        var databases = SourceDatabases;
        var source = databases.FirstOrDefault(name => string.Equals(name, _deviceSourceDatabase, StringComparison.OrdinalIgnoreCase)) ??
            databases.FirstOrDefault(name => string.Equals(name, InitialDatabase, StringComparison.OrdinalIgnoreCase)) ??
            databases.FirstOrDefault();
        _deviceSourceDatabase = source;
        UpdateDestinationFromSource(previous, source);
        _restoreAsEdits.Clear();
        ProposePlan();
    }

    private void UpdateDestinationFromSource(string? previousSource, string? newSource)
    {
        if (string.IsNullOrWhiteSpace(_destinationDatabase) ||
            (!string.IsNullOrWhiteSpace(previousSource) &&
             string.Equals(_destinationDatabase, previousSource, StringComparison.Ordinal)))
        {
            if (!string.IsNullOrWhiteSpace(newSource))
                _destinationDatabase = newSource;
        }
    }

    private void ProposePlan()
    {
        _checked.Clear();
        foreach (var set in RestorePlan.Propose(BackupSets, _targetTime))
            _checked.Add(set);
        OnChanged();
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
