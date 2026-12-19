using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Tsdm.Core;

/// <summary>Backup type choices on the Back Up Database General page (P2-011 §5).</summary>
public enum BackupType
{
    Full,
    Differential,
    TransactionLog
}

/// <summary>Backup destinations: a server file or a disk backup device (P2-011 §5, Add...).</summary>
public enum BackupDestinationKind
{
    File,
    Device
}

public sealed record BackupDestination(BackupDestinationKind Kind, string Value)
{
    public override string ToString() => Value;
}

/// <summary>An online database that can be backed up and its recovery model (P2-011 §9, sys.databases).</summary>
public sealed record BackupDatabaseInfo(string Name, string RecoveryModel);

/// <summary>What the General page reads when the dialog opens (P2-011 §9).</summary>
public sealed record BackupDatabaseDefaults(IReadOnlyList<BackupDatabaseInfo> Databases, string BackupDirectory);

/// <summary>One backup set listed by Contents (RESTORE HEADERONLY, P2-011 §5). <paramref name="TypeCode"/>
/// is HEADERONLY's BackupType (1 database, 2 log, 4 file, 5 differential, 6 differential file, 7 partial,
/// 8 differential partial).</summary>
public sealed record BackupSetInfo(string Name, int TypeCode, string Database, DateTime? FinishDate, long? SizeBytes, int Position);

/// <summary>Dedicated task dialog connection for Back Up Database (P2-011 §7, §9).</summary>
public interface IBackupDatabaseSession : IAsyncDisposable
{
    Task<BackupDatabaseDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> LoadBackupDevicesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BackupSetInfo>> ReadBackupSetsAsync(BackupDestination destination, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Runs one BACKUP statement and reports the server's percent-processed messages.</summary>
    Task ExecuteBackupAsync(string statement, IProgress<int> progress, CancellationToken cancellationToken = default);
}

/// <summary>Parses the progress messages that <c>STATS = n</c> makes a BACKUP statement send (P2-011 §7.1).</summary>
public static class BackupProgress
{
    /// <summary>Message 3211: "<c>n</c> percent processed."</summary>
    public const int PercentProcessedMessage = 3211;

    public static bool TryParsePercent(int number, string? message, out int percent)
    {
        percent = 0;
        if (number != PercentProcessedMessage || string.IsNullOrEmpty(message))
            return false;

        var start = 0;
        while (start < message.Length && !char.IsAsciiDigit(message[start]))
            start++;
        var end = start;
        while (end < message.Length && char.IsAsciiDigit(message[end]))
            end++;
        if (end == start || !int.TryParse(message.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out percent))
            return false;

        percent = Math.Clamp(percent, 0, 100);
        return true;
    }
}

/// <summary>General page state and statement generation for the Back Up Database dialog (P2-011).</summary>
public sealed class BackupDatabaseModel : INotifyPropertyChanged
{
    /// <summary>Reference limit on destinations (P2-011 §5, Add...).</summary>
    public const int MaxDestinations = 64;

    /// <summary>OK runs BACKUP with <c>STATS = 10</c> (P2-011 §7.1).</summary>
    public const int StatsPercent = 10;

    public const string SimpleRecoveryModel = "SIMPLE";

    /// <summary>Fallback when the server reports no default backup directory (Linux default instance layout).</summary>
    public const string FallbackBackupDirectory = "/var/opt/mssql/data";

    /// <summary>Backup file filters for the Select Backup Destination picker (P2-011 §5).</summary>
    public const string BackupFilePattern = "*.bak;*.trn";

    private readonly Func<BackupType, string> _typeLabel;
    private IReadOnlyList<BackupDatabaseInfo> _databases = [];
    private string _databaseName = string.Empty;
    private string _recoveryModel = string.Empty;
    private BackupType _backupType = BackupType.Full;
    private bool _copyOnly;
    private string _backupDirectory = FallbackBackupDirectory;
    private BackupDestination? _defaultDestination;

    public BackupDatabaseModel(Func<BackupType, string>? typeLabel = null)
    {
        _typeLabel = typeLabel ?? DefaultTypeLabel;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<BackupDatabaseInfo> Databases => _databases;

    public ObservableCollection<BackupDestination> Destinations { get; } = [];

    public string DatabaseName => _databaseName;

    public string RecoveryModel => _recoveryModel;

    public string BackupDirectory => _backupDirectory;

    public BackupType BackupType
    {
        get => _backupType;
        set
        {
            if (!AvailableTypes.Contains(value))
                value = BackupType.Full;
            if (!Set(ref _backupType, value))
                return;
            if (!CanCopyOnly)
                CopyOnly = false;
            OnPropertyChanged(nameof(CanCopyOnly));
            OnPropertyChanged(nameof(BackupSetName));
        }
    }

    public bool CopyOnly
    {
        get => _copyOnly;
        set => Set(ref _copyOnly, value && CanCopyOnly);
    }

    /// <summary>Copy-only is disabled for Differential (P2-011 §5).</summary>
    public bool CanCopyOnly => _backupType != BackupType.Differential;

    /// <summary>Full and Differential, plus Transaction Log unless SIMPLE; master offers only Full (P2-011 §5).</summary>
    public IReadOnlyList<BackupType> AvailableTypes => GetAvailableTypes(_databaseName, _recoveryModel);

    /// <summary>Default backup set name <c>&lt;db&gt;-&lt;Type&gt; Database Backup</c> (P2-011 §5).</summary>
    public string BackupSetName => $"{_databaseName}-{_typeLabel(_backupType)} Database Backup";

    public bool CanAddDestination => Destinations.Count < MaxDestinations;

    public static IReadOnlyList<BackupType> GetAvailableTypes(string databaseName, string recoveryModel)
    {
        if (string.Equals(databaseName, "master", StringComparison.OrdinalIgnoreCase))
            return [BackupType.Full];
        return string.Equals(recoveryModel, SimpleRecoveryModel, StringComparison.OrdinalIgnoreCase)
            ? [BackupType.Full, BackupType.Differential]
            : [BackupType.Full, BackupType.Differential, BackupType.TransactionLog];
    }

    /// <summary>Default destination <c>&lt;server default backup directory&gt;/&lt;database&gt;.bak</c> (P2-011 §5).</summary>
    public static string DefaultDestinationPath(string backupDirectory, string databaseName)
    {
        var directory = string.IsNullOrWhiteSpace(backupDirectory) ? FallbackBackupDirectory : backupDirectory.Trim();
        var fileName = databaseName + ".bak";
        if (ServerPath.Parse(directory) is { } path)
            return path.Append(directory, fileName);
        return directory.EndsWith('/') ? directory + fileName : directory + "/" + fileName;
    }

    public void Load(BackupDatabaseDefaults defaults, string? initialDatabase)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        _databases = defaults.Databases;
        _backupDirectory = string.IsNullOrWhiteSpace(defaults.BackupDirectory) ? FallbackBackupDirectory : defaults.BackupDirectory;
        OnPropertyChanged(nameof(Databases));
        OnPropertyChanged(nameof(BackupDirectory));
        var initial = _databases.FirstOrDefault(db => string.Equals(db.Name, initialDatabase, StringComparison.Ordinal))
            ?? _databases.FirstOrDefault(db => string.Equals(db.Name, initialDatabase, StringComparison.OrdinalIgnoreCase))
            ?? _databases.FirstOrDefault();
        if (initial is not null)
            SelectDatabase(initial.Name);
    }

    /// <summary>Changing the database reloads the recovery model and default name (P2-011 §5).</summary>
    public void SelectDatabase(string name)
    {
        var database = _databases.FirstOrDefault(db => string.Equals(db.Name, name, StringComparison.Ordinal));
        if (database is null)
            return;

        Set(ref _databaseName, database.Name, nameof(DatabaseName));
        Set(ref _recoveryModel, database.RecoveryModel, nameof(RecoveryModel));
        OnPropertyChanged(nameof(AvailableTypes));
        if (!AvailableTypes.Contains(_backupType))
            BackupType = BackupType.Full;
        OnPropertyChanged(nameof(BackupSetName));

        // The default destination follows the database while the list still holds only it.
        var isUntouched = Destinations.Count == 0 ||
            (Destinations.Count == 1 && _defaultDestination is not null && Destinations[0] == _defaultDestination);
        if (isUntouched)
        {
            _defaultDestination = new BackupDestination(BackupDestinationKind.File,
                DefaultDestinationPath(_backupDirectory, database.Name));
            Destinations.Clear();
            Destinations.Add(_defaultDestination);
            OnPropertyChanged(nameof(CanAddDestination));
        }
    }

    /// <summary>Adds a destination; duplicates and entries past the 64-destination limit are ignored.</summary>
    public bool AddDestination(BackupDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (string.IsNullOrWhiteSpace(destination.Value) || !CanAddDestination)
            return false;
        var trimmed = destination with { Value = destination.Value.Trim() };
        if (Destinations.Contains(trimmed))
            return false;
        Destinations.Add(trimmed);
        OnPropertyChanged(nameof(CanAddDestination));
        return true;
    }

    public void RemoveDestination(BackupDestination destination)
    {
        if (Destinations.Remove(destination))
            OnPropertyChanged(nameof(CanAddDestination));
    }

    /// <summary>Returns the resource key of the first validation failure, or null.</summary>
    public string? Validate()
    {
        if (string.IsNullOrEmpty(_databaseName))
            return "BackupValidationDatabase";
        if (Destinations.Count == 0)
            return "BackupValidationDestination";
        return null;
    }

    /// <summary>Builds the BACKUP statement OK runs and Script shows (P2-011 §7.5, §9, §10).</summary>
    public string BuildScript()
    {
        if (string.IsNullOrEmpty(_databaseName))
            throw new InvalidOperationException("No database is selected.");
        if (Destinations.Count == 0)
            throw new InvalidOperationException("No backup destination is selected.");

        var builder = new StringBuilder();
        builder.Append(_backupType == BackupType.TransactionLog ? "BACKUP LOG " : "BACKUP DATABASE ");
        builder.Append(DeleteObjectSql.QuoteIdentifier(_databaseName));
        builder.Append(" TO ");
        builder.AppendJoin(", ", Destinations.Select(FormatDestination));
        builder.AppendLine();
        builder.Append("WITH ");

        var options = new List<string>();
        if (_backupType == BackupType.Differential)
            options.Add("DIFFERENTIAL");
        if (_copyOnly)
            options.Add("COPY_ONLY");
        // Linux adaptation (P2-011 §10): tape options NOREWIND and NOUNLOAD are omitted.
        options.Add("NOFORMAT");
        options.Add("NOINIT");
        options.Add("NAME = " + DeleteObjectSql.QuoteUnicodeLiteral(BackupSetName));
        options.Add("SKIP");
        options.Add(string.Create(CultureInfo.InvariantCulture, $"STATS = {StatsPercent}"));
        builder.AppendJoin(", ", options);
        builder.Append(';');
        return builder.ToString();
    }

    private static string FormatDestination(BackupDestination destination) => destination.Kind switch
    {
        BackupDestinationKind.Device => DeleteObjectSql.QuoteIdentifier(destination.Value),
        _ => "DISK = " + DeleteObjectSql.QuoteUnicodeLiteral(destination.Value)
    };

    private static string DefaultTypeLabel(BackupType type) => type switch
    {
        BackupType.Differential => "Differential",
        BackupType.TransactionLog => "Transaction Log",
        _ => "Full"
    };

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
