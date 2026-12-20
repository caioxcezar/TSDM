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

/// <summary>Overwrite media choices on the Media Options page (P2-011 §4).</summary>
public enum BackupMediaMode
{
    /// <summary>Back up to the existing media set, Append to the existing backup set: <c>NOFORMAT, NOINIT</c>.</summary>
    AppendToExisting,

    /// <summary>Back up to the existing media set, Overwrite all existing backup sets: <c>NOFORMAT, INIT</c>.</summary>
    OverwriteExisting,

    /// <summary>Back up to a new media set, and erase all existing backup sets: <c>FORMAT, INIT</c>.</summary>
    NewMediaSet
}

/// <summary>Set backup compression values (P2-011 §5).</summary>
public enum BackupCompression
{
    ServerDefault,
    Compress,
    DoNotCompress
}

/// <summary>Backup set will expire: after a number of days or on a date (P2-011 §4).</summary>
public enum BackupExpiration
{
    AfterDays,
    OnDate
}

/// <summary>Encryption algorithms offered on the Backup Options page (P2-011 §5), in the documented order.</summary>
public enum BackupEncryptionAlgorithm
{
    Aes128,
    Aes192,
    Aes256,
    TripleDes
}

public enum BackupEncryptorKind
{
    Certificate,
    AsymmetricKey
}

/// <summary>A server certificate or asymmetric key in master that can encrypt a backup (P2-011 §9).</summary>
public sealed record BackupEncryptor(BackupEncryptorKind Kind, string Name)
{
    public override string ToString() => Name;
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

    /// <summary>Server certificates and asymmetric keys in master (Backup Options ▸ Encryption, P2-011 §9).</summary>
    Task<IReadOnlyList<BackupEncryptor>> LoadEncryptorsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<BackupEncryptor>>([]);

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

    /// <summary>Largest RETAINDAYS value the engine accepts.</summary>
    public const int MaxRetainDays = 99999;

    private readonly Func<BackupType, string> _typeLabel;
    private readonly Func<string, string> _verifyNotFound;
    private BackupMediaMode _mediaMode = BackupMediaMode.AppendToExisting;
    private bool _checkMediaSet;
    private string _mediaSetName = string.Empty;
    private string _newMediaSetName = string.Empty;
    private string _newMediaSetDescription = string.Empty;
    private bool _verify;
    private bool _checksum;
    private bool _continueOnError;
    private bool _backUpTailLog;
    private string? _customSetName;
    private string _description = string.Empty;
    private BackupExpiration _expiration = BackupExpiration.AfterDays;
    private int _retainDays;
    private DateTime? _expireDate;
    private BackupCompression _compression = BackupCompression.ServerDefault;
    private bool _encrypt;
    private BackupEncryptionAlgorithm _algorithm = BackupEncryptionAlgorithm.Aes256;
    private BackupEncryptor? _encryptor;
    private IReadOnlyList<BackupEncryptor> _encryptors = [];
    private IReadOnlyList<BackupDatabaseInfo> _databases = [];
    private string _databaseName = string.Empty;
    private string _recoveryModel = string.Empty;
    private BackupType _backupType = BackupType.Full;
    private bool _copyOnly;
    private string _backupDirectory = FallbackBackupDirectory;
    private BackupDestination? _defaultDestination;

    /// <param name="typeLabel">Backup type word used in the default backup set name.</param>
    /// <param name="verifyNotFound">Message the verification batch raises when msdb has no backup of the
    /// database; receives the database name.</param>
    public BackupDatabaseModel(Func<BackupType, string>? typeLabel = null, Func<string, string>? verifyNotFound = null)
    {
        _typeLabel = typeLabel ?? DefaultTypeLabel;
        _verifyNotFound = verifyNotFound ?? (name => $"Verify failed. Backup information for database '{name}' not found.");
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
            OnPropertyChanged(nameof(CanBackUpTailLog));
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

    /// <summary>Backup set Name: <c>&lt;db&gt;-&lt;Type&gt; Database Backup</c> until edited (P2-011 §5). Setting an
    /// empty or the default text makes it follow the database and type again.</summary>
    public string BackupSetName
    {
        get => _customSetName ?? DefaultBackupSetName;
        set
        {
            var custom = string.IsNullOrWhiteSpace(value) || value == DefaultBackupSetName ? null : value;
            if (_customSetName == custom)
                return;
            _customSetName = custom;
            OnPropertyChanged();
        }
    }

    public string DefaultBackupSetName => $"{_databaseName}-{_typeLabel(_backupType)} Database Backup";

    /// <summary>Media Options ▸ Overwrite media (P2-011 §4).</summary>
    public BackupMediaMode MediaMode
    {
        get => _mediaMode;
        set
        {
            if (!Set(ref _mediaMode, value))
                return;
            if (!CanEncrypt)
                Encrypt = false;
            OnPropertyChanged(nameof(CanCheckMediaSet));
            OnPropertyChanged(nameof(CanEncrypt));
        }
    }

    /// <summary>Check media set name and backup set expiration applies to the existing media set.</summary>
    public bool CanCheckMediaSet => _mediaMode != BackupMediaMode.NewMediaSet;

    public bool CheckMediaSet
    {
        get => _checkMediaSet;
        set => Set(ref _checkMediaSet, value);
    }

    public string MediaSetName
    {
        get => _mediaSetName;
        set => Set(ref _mediaSetName, value ?? string.Empty);
    }

    public string NewMediaSetName
    {
        get => _newMediaSetName;
        set => Set(ref _newMediaSetName, value ?? string.Empty);
    }

    public string NewMediaSetDescription
    {
        get => _newMediaSetDescription;
        set => Set(ref _newMediaSetDescription, value ?? string.Empty);
    }

    /// <summary>Reliability ▸ Verify backup when finished: a RESTORE VERIFYONLY follows (P2-011 §7.3).</summary>
    public bool VerifyWhenFinished
    {
        get => _verify;
        set => Set(ref _verify, value);
    }

    public bool PerformChecksum
    {
        get => _checksum;
        set => Set(ref _checksum, value);
    }

    public bool ContinueOnError
    {
        get => _continueOnError;
        set => Set(ref _continueOnError, value);
    }

    /// <summary>Transaction log options apply to Backup type = Transaction Log (P2-011 §4).</summary>
    public bool CanBackUpTailLog => _backupType == BackupType.TransactionLog;

    /// <summary>Back up the tail of the log, and leave the database in the restoring state (<c>NORECOVERY</c>).</summary>
    public bool BackUpTailLog
    {
        get => _backUpTailLog;
        set => Set(ref _backUpTailLog, value);
    }

    /// <summary>True when OK will leave the database restoring, so the dialog asks first (P2-011 §7.4).</summary>
    public bool LeavesDatabaseRestoring => CanBackUpTailLog && _backUpTailLog;

    public string Description
    {
        get => _description;
        set => Set(ref _description, value ?? string.Empty);
    }

    public BackupExpiration Expiration
    {
        get => _expiration;
        set => Set(ref _expiration, value);
    }

    /// <summary>Backup set will expire After n days; 0 means the set never expires (no RETAINDAYS).</summary>
    public int RetainDays
    {
        get => _retainDays;
        set => Set(ref _retainDays, Math.Clamp(value, 0, MaxRetainDays));
    }

    public DateTime? ExpireDate
    {
        get => _expireDate;
        set => Set(ref _expireDate, value?.Date);
    }

    public BackupCompression Compression
    {
        get => _compression;
        set => Set(ref _compression, value);
    }

    /// <summary>Encryption requires a new media set (P2-011 §5).</summary>
    public bool CanEncrypt => _mediaMode == BackupMediaMode.NewMediaSet;

    public bool Encrypt
    {
        get => _encrypt;
        set => Set(ref _encrypt, value && CanEncrypt);
    }

    public BackupEncryptionAlgorithm Algorithm
    {
        get => _algorithm;
        set => Set(ref _algorithm, value);
    }

    public IReadOnlyList<BackupEncryptor> Encryptors => _encryptors;

    public BackupEncryptor? Encryptor
    {
        get => _encryptor;
        set => Set(ref _encryptor, value);
    }

    /// <summary>Fills the Certificate or key list; the first entry is chosen when none is.</summary>
    public void LoadEncryptors(IReadOnlyList<BackupEncryptor> encryptors)
    {
        ArgumentNullException.ThrowIfNull(encryptors);
        _encryptors = encryptors;
        OnPropertyChanged(nameof(Encryptors));
        if (_encryptor is null || !encryptors.Contains(_encryptor))
            Encryptor = encryptors.FirstOrDefault();
    }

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
        OnPropertyChanged(nameof(DefaultBackupSetName));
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

    /// <summary>Returns the resource key of the first Backup Options failure, or null.</summary>
    public string? ValidateBackupOptions()
    {
        if (_expiration == BackupExpiration.OnDate && _expireDate is null)
            return "BackupValidationExpireDate";
        if (_encrypt && _encryptor is null)
            return "BackupValidationEncryptor";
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
        if (_mediaMode == BackupMediaMode.NewMediaSet)
        {
            options.Add("FORMAT");
            options.Add("INIT");
            if (_newMediaSetDescription.Length > 0)
                options.Add("MEDIADESCRIPTION = " + DeleteObjectSql.QuoteUnicodeLiteral(_newMediaSetDescription));
            if (_newMediaSetName.Length > 0)
                options.Add("MEDIANAME = " + DeleteObjectSql.QuoteUnicodeLiteral(_newMediaSetName));
        }
        else
        {
            options.Add("NOFORMAT");
            options.Add(_mediaMode == BackupMediaMode.OverwriteExisting ? "INIT" : "NOINIT");
            if (_checkMediaSet && _mediaSetName.Length > 0)
                options.Add("MEDIANAME = " + DeleteObjectSql.QuoteUnicodeLiteral(_mediaSetName));
        }

        options.Add("NAME = " + DeleteObjectSql.QuoteUnicodeLiteral(BackupSetName));
        if (_description.Length > 0)
            options.Add("DESCRIPTION = " + DeleteObjectSql.QuoteUnicodeLiteral(_description));
        if (_expiration == BackupExpiration.OnDate && _expireDate is { } date)
            options.Add("EXPIREDATE = " + DeleteObjectSql.QuoteUnicodeLiteral(
                date.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)));
        else if (_expiration == BackupExpiration.AfterDays && _retainDays > 0)
            options.Add(string.Create(CultureInfo.InvariantCulture, $"RETAINDAYS = {_retainDays}"));
        // Checking the media set name and expiration means NOSKIP; otherwise the engine skips the checks.
        options.Add(CanCheckMediaSet && _checkMediaSet ? "NOSKIP" : "SKIP");
        if (_compression == BackupCompression.Compress)
            options.Add("COMPRESSION");
        else if (_compression == BackupCompression.DoNotCompress)
            options.Add("NO_COMPRESSION");
        if (_encrypt && CanEncrypt && _encryptor is { } encryptor)
            options.Add($"ENCRYPTION(ALGORITHM = {AlgorithmKeyword(_algorithm)}, " +
                $"{(encryptor.Kind == BackupEncryptorKind.Certificate ? "SERVER CERTIFICATE" : "SERVER ASYMMETRIC KEY")} = " +
                $"{DeleteObjectSql.QuoteIdentifier(encryptor.Name)})");
        if (_checksum)
            options.Add("CHECKSUM");
        if (_continueOnError)
            options.Add("CONTINUE_AFTER_ERROR");
        if (LeavesDatabaseRestoring)
            options.Add("NORECOVERY");
        options.Add(string.Create(CultureInfo.InvariantCulture, $"STATS = {StatsPercent}"));
        builder.AppendJoin(", ", options);
        builder.Append(';');
        return builder.ToString();
    }

    /// <summary>The verification that follows the backup when Verify backup when finished is checked (P2-011
    /// §7.3, §9): RESTORE VERIFYONLY of the newest backup set msdb records for the database; null otherwise.</summary>
    public string? BuildVerifyScript()
    {
        if (!_verify)
            return null;
        if (string.IsNullOrEmpty(_databaseName) || Destinations.Count == 0)
            throw new InvalidOperationException("No database or backup destination is selected.");

        var database = DeleteObjectSql.QuoteUnicodeLiteral(_databaseName);
        var builder = new StringBuilder();
        builder.AppendLine("DECLARE @backupSetId int;");
        builder.Append("SELECT @backupSetId = position FROM msdb.dbo.backupset WHERE database_name = ").Append(database)
            .Append(" AND backup_set_id = (SELECT MAX(backup_set_id) FROM msdb.dbo.backupset WHERE database_name = ")
            .Append(database).AppendLine(");");
        builder.AppendLine("IF @backupSetId IS NULL");
        builder.Append("    RAISERROR(")
            .Append(DeleteObjectSql.QuoteUnicodeLiteral(_verifyNotFound(_databaseName).Replace("%", "%%", StringComparison.Ordinal)))
            .AppendLine(", 16, 1);");
        builder.AppendLine("ELSE");
        builder.Append("    RESTORE VERIFYONLY FROM ");
        builder.AppendJoin(", ", Destinations.Select(FormatDestination));
        // Linux adaptation (P2-011 §10): NOUNLOAD and NOREWIND are omitted.
        builder.Append(" WITH FILE = @backupSetId");
        if (_checksum)
            builder.Append(", CHECKSUM");
        builder.Append(';');
        return builder.ToString();
    }

    /// <summary>What Script shows: the BACKUP statement and, when verifying, the verification batch.</summary>
    public string BuildFullScript() =>
        BuildVerifyScript() is { } verify ? BuildScript() + Environment.NewLine + "GO" + Environment.NewLine + verify : BuildScript();

    private static string AlgorithmKeyword(BackupEncryptionAlgorithm algorithm) => algorithm switch
    {
        BackupEncryptionAlgorithm.Aes128 => "AES_128",
        BackupEncryptionAlgorithm.Aes192 => "AES_192",
        BackupEncryptionAlgorithm.TripleDes => "TRIPLE_DES_3KEY",
        _ => "AES_256"
    };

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
