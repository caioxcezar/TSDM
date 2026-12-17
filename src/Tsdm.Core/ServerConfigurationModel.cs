using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>One row of <c>sys.configurations</c> (DLG-003 §9).</summary>
public sealed record ServerConfigurationOption(
    string Name,
    long Value,
    long ValueInUse,
    long Minimum,
    long Maximum,
    bool IsDynamic,
    bool IsAdvanced);

/// <summary>Database default locations shown on the Database Settings page (DLG-003 §4, §9).</summary>
public sealed record ServerDefaultLocations(string? Data, string? Log, string? Backup);

/// <summary>Server authentication mode stored in the instance's <c>LoginMode</c> value (DLG-003 §4, §9).</summary>
public enum ServerAuthenticationMode
{
    Windows = 1,
    Mixed = 2
}

/// <summary>Login auditing level stored in the instance's <c>AuditLevel</c> value (DLG-003 §4, §9).</summary>
public enum ServerLoginAuditing
{
    None = 0,
    SuccessfulOnly = 1,
    FailedOnly = 2,
    Both = 3
}

/// <summary>Security page facts that are not <c>sys.configurations</c> rows (DLG-003 §4 Security).</summary>
/// <param name="AuthenticationMode">Null when the login cannot read it.</param>
/// <param name="LoginAuditing">Null when the login cannot read it.</param>
/// <param name="ProxyAccount">Identity of the server proxy credential, or null when none is set.</param>
public sealed record ServerSecuritySettings(
    ServerAuthenticationMode? AuthenticationMode,
    ServerLoginAuditing? LoginAuditing,
    string? ProxyAccount)
{
    public static readonly ServerSecuritySettings Unknown = new(null, null, null);
}

/// <summary>A language offered by the Advanced page drop-downs (id = <c>langid</c> or LCID).</summary>
public sealed record ServerLanguage(int Id, string Name);

/// <summary>Advanced page facts that are not <c>sys.configurations</c> rows (DLG-003 §4 Advanced).</summary>
/// <param name="FullTextUpgradeOption">Null when full-text search is not installed.</param>
public sealed record ServerAdvancedSettings(
    string? FilestreamShareName,
    int? FullTextUpgradeOption,
    IReadOnlyList<ServerLanguage> Languages,
    IReadOnlyList<ServerLanguage> FullTextLanguages)
{
    public static readonly ServerAdvancedSettings Empty = new(null, null, [], []);
}

/// <summary>Configuration rows and default locations loaded for the editable server pages.</summary>
public sealed record ServerConfigurationSnapshot(
    IReadOnlyList<ServerConfigurationOption> Options,
    ServerDefaultLocations Locations,
    ServerSecuritySettings? Security = null,
    ServerAdvancedSettings? Advanced = null,
    ServerProcessorTopology? Processors = null);

public enum ServerDefaultLocationKind
{
    Data,
    Log,
    Backup
}

/// <summary>A documented default connection option and its <c>user options</c> bit (DLG-003 §5, §9).</summary>
public sealed record ServerUserOption(string Name, int Bit);

/// <summary><c>sys.configurations</c> names edited by the Memory, Security, Connections, Database Settings and Advanced pages.</summary>
public static class ServerConfigurationNames
{
    public const string ShowAdvancedOptions = "show advanced options";

    public const string MaxWorkerThreads = "max worker threads";
    public const string AffinityMask = "affinity mask";
    public const string Affinity64Mask = "affinity64 mask";
    public const string IoAffinityMask = "affinity I/O mask";
    public const string IoAffinity64Mask = "affinity64 I/O mask";

    public const string MinServerMemory = "min server memory (MB)";
    public const string MaxServerMemory = "max server memory (MB)";
    public const string IndexCreateMemory = "index create memory (KB)";
    public const string MinMemoryPerQuery = "min memory per query (KB)";

    public const string UserConnections = "user connections";
    public const string QueryGovernorCostLimit = "query governor cost limit";
    public const string UserOptions = "user options";
    public const string RemoteAccess = "remote access";
    public const string RemoteQueryTimeout = "remote query timeout (s)";
    public const string RemoteProcTrans = "remote proc trans";

    public const string FillFactor = "fill factor (%)";
    public const string MediaRetention = "media retention";
    public const string BackupCompressionDefault = "backup compression default";
    public const string BackupChecksumDefault = "backup checksum default";
    public const string RecoveryInterval = "recovery interval (min)";

    public const string CommonCriteriaCompliance = "common criteria compliance enabled";
    public const string C2AuditMode = "c2 audit mode";
    public const string CrossDbOwnershipChaining = "cross db ownership chaining";

    public const string ContainedDatabaseAuthentication = "contained database authentication";
    public const string FilestreamAccessLevel = "filestream access level";
    public const string NestedTriggers = "nested triggers";
    public const string BlockedProcessThreshold = "blocked process threshold (s)";
    public const string PriorityBoost = "priority boost";
    public const string CursorThreshold = "cursor threshold";
    public const string DefaultFullTextLanguage = "default full-text language";
    public const string DefaultLanguage = "default language";
    public const string MaxTextReplicationSize = "max text repl size (B)";
    public const string OptimizeForAdHocWorkloads = "optimize for ad hoc workloads";
    public const string ScanForStartupProcs = "scan for startup procs";
    public const string TwoDigitYearCutoff = "two digit year cutoff";
    public const string LightweightPooling = "lightweight pooling";
    public const string NetworkPacketSize = "network packet size (B)";
    public const string RemoteLoginTimeout = "remote login timeout (s)";
    public const string CostThresholdForParallelism = "cost threshold for parallelism";
    public const string Locks = "locks";
    public const string MaxDegreeOfParallelism = "max degree of parallelism";
    public const string QueryWait = "query wait (s)";

    public static readonly IReadOnlyList<string> ProcessorsPage =
        [IoAffinityMask, IoAffinity64Mask, MaxWorkerThreads];

    public static readonly IReadOnlyList<string> MemoryPage =
        [MinServerMemory, MaxServerMemory, IndexCreateMemory, MinMemoryPerQuery];

    public static readonly IReadOnlyList<string> ConnectionsPage =
        [UserConnections, QueryGovernorCostLimit, UserOptions, RemoteAccess, RemoteQueryTimeout, RemoteProcTrans];

    public static readonly IReadOnlyList<string> DatabaseSettingsPage =
        [FillFactor, MediaRetention, BackupCompressionDefault, BackupChecksumDefault, RecoveryInterval];

    public static readonly IReadOnlyList<string> SecurityPage =
        [CommonCriteriaCompliance, C2AuditMode, CrossDbOwnershipChaining];

    public static readonly IReadOnlyList<string> AdvancedPage =
    [
        ContainedDatabaseAuthentication, FilestreamAccessLevel, NestedTriggers, BlockedProcessThreshold, PriorityBoost,
        CursorThreshold, DefaultFullTextLanguage, DefaultLanguage, MaxTextReplicationSize, OptimizeForAdHocWorkloads,
        ScanForStartupProcs, TwoDigitYearCutoff, LightweightPooling, NetworkPacketSize, RemoteLoginTimeout,
        CostThresholdForParallelism, Locks, MaxDegreeOfParallelism, QueryWait
    ];

    /// <summary>Script order: the pages' order, then each page's field order.</summary>
    public static readonly IReadOnlyList<string> Editable =
        [.. MemoryPage, .. ProcessorsPage, .. SecurityPage, .. ConnectionsPage, .. DatabaseSettingsPage, .. AdvancedPage];

    /// <summary>Default connection options in the documented order (DLG-003 §5).</summary>
    public static readonly IReadOnlyList<ServerUserOption> DefaultConnectionOptions =
    [
        new("disable deferred constraint checking", 1),
        new("implicit transactions", 2),
        new("cursor close on commit", 4),
        new("ansi warnings", 8),
        new("ansi padding", 16),
        new("ansi nulls", 32),
        new("arithmetic abort", 64),
        new("arithmetic ignore", 128),
        new("quoted identifier", 256),
        new("no count", 512),
        new("ansi null default on", 1024),
        new("ansi null default off", 2048),
        new("concat null yields null", 4096),
        new("numeric round abort", 8192),
        new("xact abort", 16384)
    ];

    public const int AnsiNullDefaultOnBit = 1024;
    public const int AnsiNullDefaultOffBit = 2048;
}

/// <summary>
/// Pending edits for the server configuration pages (DLG-003 §7): validation, and the single
/// <c>sp_configure</c> + <c>RECONFIGURE</c> batch that Script and OK share (§7.3, §9).
/// </summary>
public sealed partial class ServerConfigurationModel
{
    /// <summary>Registry key holding the instance default locations (DLG-003 §9).</summary>
    public const string RegistryKey = @"Software\Microsoft\MSSQLServer\MSSQLServer";

    /// <summary>Stands in for the proxy password in Script output so the secret never leaves the dialog.</summary>
    public const string PasswordPlaceholder = "********";

    /// <summary>Index creation memory values between 1 and this bound are replaced by it (DLG-003 §4).</summary>
    public const long IndexCreateMemoryFloor = 704;

    private readonly Dictionary<string, ServerConfigurationOption> _options = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ServerDefaultLocationKind, string> _pendingLocations = [];
    private ServerDefaultLocations _locations = new(null, null, null);
    private ServerAuthenticationMode? _authenticationMode;
    private ServerLoginAuditing? _loginAuditing;
    private bool _proxyEnabled;
    private string _proxyAccount = string.Empty;
    private string _proxyPassword = string.Empty;
    private int? _fullTextUpgradeOption;

    public event EventHandler? Changed;

    public bool IsLoaded { get; private set; }

    public bool HasChanges =>
        _pending.Count > 0 || _pendingLocations.Count > 0 || AuthenticationModeChanged || LoginAuditingChanged ||
        ProxyChanged || FullTextUpgradeOptionChanged || ProcessorAffinityChanged;

    public ServerSecuritySettings Security { get; private set; } = ServerSecuritySettings.Unknown;

    public ServerAdvancedSettings Advanced { get; private set; } = ServerAdvancedSettings.Empty;

    public void Load(ServerConfigurationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _options.Clear();
        _pending.Clear();
        _pendingLocations.Clear();
        foreach (var option in snapshot.Options)
            _options[option.Name] = option;
        _locations = snapshot.Locations;
        Security = snapshot.Security ?? ServerSecuritySettings.Unknown;
        Advanced = snapshot.Advanced ?? ServerAdvancedSettings.Empty;
        LoadProcessorTopology(snapshot.Processors);
        _authenticationMode = Security.AuthenticationMode;
        _loginAuditing = Security.LoginAuditing;
        _proxyEnabled = !string.IsNullOrEmpty(Security.ProxyAccount);
        _proxyAccount = Security.ProxyAccount ?? string.Empty;
        _proxyPassword = string.Empty;
        _fullTextUpgradeOption = Advanced.FullTextUpgradeOption;
        IsLoaded = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public ServerConfigurationOption? GetOption(string name) =>
        _options.TryGetValue(name, out var option) ? option : null;

    /// <summary>The pending configured value, or the server's configured value when unchanged.</summary>
    public long GetValue(string name) =>
        _pending.TryGetValue(name, out var value) ? value : GetOption(name)?.Value ?? 0;

    public long GetRunningValue(string name) => GetOption(name)?.ValueInUse ?? 0;

    public bool IsChanged(string name) => _pending.ContainsKey(name);

    public void SetValue(string name, long value)
    {
        if (GetOption(name) is not { } option)
            return;

        bool changed;
        if (value == option.Value)
        {
            changed = _pending.Remove(name);
        }
        else
        {
            changed = !_pending.TryGetValue(name, out var old) || old != value;
            _pending[name] = value;
        }

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool GetUserOption(int bit, bool running = false) =>
        ((running ? GetRunningValue(ServerConfigurationNames.UserOptions) : GetValue(ServerConfigurationNames.UserOptions)) & bit) != 0;

    public void SetUserOption(int bit, bool isChecked)
    {
        var mask = GetValue(ServerConfigurationNames.UserOptions);
        SetValue(ServerConfigurationNames.UserOptions, isChecked ? mask | (long)(uint)bit : mask & ~(long)(uint)bit);
    }

    public string GetLocation(ServerDefaultLocationKind kind) =>
        _pendingLocations.TryGetValue(kind, out var value) ? value : OriginalLocation(kind) ?? string.Empty;

    public void SetLocation(ServerDefaultLocationKind kind, string? value)
    {
        var text = value ?? string.Empty;
        var original = OriginalLocation(kind) ?? string.Empty;
        bool changed;
        if (string.Equals(text.Trim(), original.Trim(), StringComparison.Ordinal))
        {
            changed = _pendingLocations.Remove(kind);
        }
        else
        {
            changed = !_pendingLocations.TryGetValue(kind, out var old) || !string.Equals(old, text, StringComparison.Ordinal);
            _pendingLocations[kind] = text;
        }

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public ServerAuthenticationMode? AuthenticationMode
    {
        get => _authenticationMode;
        set => Set(ref _authenticationMode, value);
    }

    public bool AuthenticationModeChanged =>
        _authenticationMode is not null && _authenticationMode != Security.AuthenticationMode;

    public ServerLoginAuditing? LoginAuditing
    {
        get => _loginAuditing;
        set => Set(ref _loginAuditing, value);
    }

    public bool LoginAuditingChanged => _loginAuditing is not null && _loginAuditing != Security.LoginAuditing;

    public bool ProxyEnabled
    {
        get => _proxyEnabled;
        set => Set(ref _proxyEnabled, value);
    }

    public string ProxyAccount
    {
        get => _proxyAccount;
        set => Set(ref _proxyAccount, value ?? string.Empty);
    }

    public string ProxyPassword
    {
        get => _proxyPassword;
        set => Set(ref _proxyPassword, value ?? string.Empty);
    }

    /// <summary>True when OK must create, replace or drop the server proxy credential.</summary>
    public bool ProxyChanged
    {
        get
        {
            var wasEnabled = !string.IsNullOrEmpty(Security.ProxyAccount);
            if (_proxyEnabled != wasEnabled)
                return true;
            return _proxyEnabled &&
                (!string.Equals(_proxyAccount.Trim(), Security.ProxyAccount, StringComparison.Ordinal) || _proxyPassword.Length > 0);
        }
    }

    /// <summary>Full-text upgrade option (0 = Rebuild, 1 = Reset, 2 = Import); null when full-text is not installed.</summary>
    public int? FullTextUpgradeOption
    {
        get => _fullTextUpgradeOption;
        set => Set(ref _fullTextUpgradeOption, Advanced.FullTextUpgradeOption is null ? null : value);
    }

    public bool FullTextUpgradeOptionChanged =>
        _fullTextUpgradeOption is not null && _fullTextUpgradeOption != Advanced.FullTextUpgradeOption;

    /// <summary>True when OK writes the authentication mode or login auditing, which the server reads only at startup.</summary>
    public bool ChangesStartupSecurity => AuthenticationModeChanged || LoginAuditingChanged;

    /// <summary>True when the reloaded settings show the authentication mode and login auditing OK wrote (DLG-003 §7.5).</summary>
    public bool IsStartupSecurityKept(ServerSecuritySettings? reloaded) =>
        (!AuthenticationModeChanged || reloaded?.AuthenticationMode == _authenticationMode) &&
        (!LoginAuditingChanged || reloaded?.LoginAuditing == _loginAuditing);

    /// <summary>Validates the Security page's proxy account (DLG-003 §4 Security); null when valid.</summary>
    public string? ValidateSecurity(Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(localize);
        if (!_proxyEnabled || !ProxyChanged)
            return null;
        if (string.IsNullOrWhiteSpace(_proxyAccount))
            return localize("ServerPropertiesProxyAccountRequired");
        if (_proxyPassword.Length == 0)
            return localize("ServerPropertiesProxyPasswordRequired");
        return null;
    }

    /// <summary>Replaces index creation memory values 1–703 by 704 (DLG-003 §4).</summary>
    public static long NormalizeIndexCreateMemory(long value) =>
        value is > 0 and < IndexCreateMemoryFloor ? IndexCreateMemoryFloor : value;

    /// <summary>True when a changed option only takes effect after a server restart.</summary>
    public bool RequiresRestart =>
        _pendingLocations.Count > 0 || ChangesStartupSecurity || _pending.Keys.Any(name => GetOption(name) is { IsDynamic: false });

    /// <summary>Validates the given options' pending values (DLG-003 §5); null when valid.</summary>
    public string? Validate(IEnumerable<string> optionNames, Func<string, string> localize, bool includeLocations = false)
    {
        ArgumentNullException.ThrowIfNull(optionNames);
        ArgumentNullException.ThrowIfNull(localize);

        var names = optionNames.ToArray();
        foreach (var name in names)
        {
            if (!_pending.TryGetValue(name, out var value) || GetOption(name) is not { } option)
                continue;
            if (name.Equals(ServerConfigurationNames.UserOptions, StringComparison.OrdinalIgnoreCase))
                continue;
            // 0 means "off" / "dynamic" for these although sys.configurations reports a higher minimum.
            if (value == 0 &&
                (name.Equals(ServerConfigurationNames.QueryGovernorCostLimit, StringComparison.OrdinalIgnoreCase) ||
                 name.Equals(ServerConfigurationNames.IndexCreateMemory, StringComparison.OrdinalIgnoreCase) ||
                 name.Equals(ServerConfigurationNames.Locks, StringComparison.OrdinalIgnoreCase) ||
                 name.Equals(ServerConfigurationNames.MaxWorkerThreads, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (value < option.Minimum || value > option.Maximum)
            {
                return string.Format(CultureInfo.CurrentCulture, localize("ServerPropertiesValueOutOfRange"),
                    value, option.Name, option.Minimum, option.Maximum);
            }
        }

        if (names.Contains(ServerConfigurationNames.MinServerMemory, StringComparer.OrdinalIgnoreCase) &&
            names.Contains(ServerConfigurationNames.MaxServerMemory, StringComparer.OrdinalIgnoreCase) &&
            GetOption(ServerConfigurationNames.MinServerMemory) is not null &&
            GetOption(ServerConfigurationNames.MaxServerMemory) is not null)
        {
            var min = GetValue(ServerConfigurationNames.MinServerMemory);
            var max = GetValue(ServerConfigurationNames.MaxServerMemory);
            if (min > max)
            {
                return string.Format(CultureInfo.CurrentCulture, localize("ServerPropertiesMinMemoryGreaterThanMax"), min, max);
            }
        }

        if (names.Contains(ServerConfigurationNames.UserOptions, StringComparer.OrdinalIgnoreCase) &&
            IsChanged(ServerConfigurationNames.UserOptions) &&
            GetUserOption(ServerConfigurationNames.AnsiNullDefaultOnBit) &&
            GetUserOption(ServerConfigurationNames.AnsiNullDefaultOffBit))
        {
            return localize("ServerPropertiesAnsiNullDefaultConflict");
        }

        if (includeLocations)
        {
            foreach (var (_, value) in _pendingLocations.OrderBy(pair => pair.Key))
            {
                if (string.IsNullOrWhiteSpace(value))
                    return localize("ServerPropertiesDefaultLocationRequired");
            }
        }

        return null;
    }

    /// <summary>Builds the single batch for Script and OK (DLG-003 §7.3, §9); null when nothing changed.</summary>
    /// <param name="includeSecrets">True only for the batch OK runs; Script shows <see cref="PasswordPlaceholder"/>.</param>
    public string? BuildScript(bool includeSecrets = false)
    {
        if (!HasChanges)
            return null;

        var sb = new StringBuilder();
        var changed = ServerConfigurationNames.Editable
            .Where(name => _pending.ContainsKey(name))
            .Concat(_pending.Keys.Where(name => !ServerConfigurationNames.Editable.Contains(name, StringComparer.OrdinalIgnoreCase)))
            .ToArray();

        if (changed.Length > 0)
        {
            var needsAdvanced = changed.Any(name => GetOption(name) is { IsAdvanced: true }) &&
                GetOption(ServerConfigurationNames.ShowAdvancedOptions) is { ValueInUse: 0 };
            if (needsAdvanced)
                sb.AppendLine(ConfigureStatement(ServerConfigurationNames.ShowAdvancedOptions, 1) + " RECONFIGURE WITH OVERRIDE;");
            foreach (var name in changed)
                sb.AppendLine(ConfigureStatement(GetOption(name)!.Name, _pending[name]));
            sb.AppendLine("RECONFIGURE WITH OVERRIDE;");
            if (needsAdvanced)
                sb.AppendLine(ConfigureStatement(ServerConfigurationNames.ShowAdvancedOptions, 0) + " RECONFIGURE WITH OVERRIDE;");
        }

        if (ProcessorAffinityChanged)
            sb.AppendLine(BuildProcessorAffinityStatement());

        foreach (var (kind, value) in _pendingLocations.OrderBy(pair => pair.Key))
        {
            sb.AppendLine(FormattableString.Invariant(
                $"EXEC master.dbo.xp_instance_regwrite N'HKEY_LOCAL_MACHINE', {Quote(RegistryKey)}, {Quote(RegistryValueName(kind))}, REG_SZ, {Quote(value.Trim())};"));
        }

        // DLG-003 §7.5: authentication mode and login auditing are instance registry values.
        if (AuthenticationModeChanged)
            sb.AppendLine(RegistryDword(LoginModeValueName, (int)_authenticationMode!.Value));
        if (LoginAuditingChanged)
            sb.AppendLine(RegistryDword(AuditLevelValueName, (int)_loginAuditing!.Value));

        if (ProxyChanged)
        {
            sb.AppendLine(_proxyEnabled
                ? $"EXEC sys.sp_xp_cmdshell_proxy_account {Quote(_proxyAccount.Trim())}, {Quote(includeSecrets ? _proxyPassword : PasswordPlaceholder)};"
                : "EXEC sys.sp_xp_cmdshell_proxy_account NULL;");
        }

        if (FullTextUpgradeOptionChanged)
        {
            sb.AppendLine(FormattableString.Invariant(
                $"EXEC sys.sp_fulltext_service N'upgrade_option', {_fullTextUpgradeOption!.Value};"));
        }

        return sb.ToString();
    }

    public const string LoginModeValueName = "LoginMode";
    public const string AuditLevelValueName = "AuditLevel";

    private static string RegistryDword(string valueName, int value) => FormattableString.Invariant(
        $"EXEC master.dbo.xp_instance_regwrite N'HKEY_LOCAL_MACHINE', {Quote(RegistryKey)}, {Quote(valueName)}, REG_DWORD, {value};");

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public static string RegistryValueName(ServerDefaultLocationKind kind) => kind switch
    {
        ServerDefaultLocationKind.Data => "DefaultData",
        ServerDefaultLocationKind.Log => "DefaultLog",
        ServerDefaultLocationKind.Backup => "BackupDirectory",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private string? OriginalLocation(ServerDefaultLocationKind kind) => kind switch
    {
        ServerDefaultLocationKind.Data => _locations.Data,
        ServerDefaultLocationKind.Log => _locations.Log,
        ServerDefaultLocationKind.Backup => _locations.Backup,
        _ => null
    };

    private static string ConfigureStatement(string name, long value) =>
        $"EXEC sys.sp_configure {Quote(name)}, {Quote(value.ToString(CultureInfo.InvariantCulture))};";

    private static string Quote(string value) => $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";
}
