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

/// <summary>Configuration rows and default locations loaded for the editable server pages.</summary>
public sealed record ServerConfigurationSnapshot(
    IReadOnlyList<ServerConfigurationOption> Options,
    ServerDefaultLocations Locations);

public enum ServerDefaultLocationKind
{
    Data,
    Log,
    Backup
}

/// <summary>A documented default connection option and its <c>user options</c> bit (DLG-003 §5, §9).</summary>
public sealed record ServerUserOption(string Name, int Bit);

/// <summary><c>sys.configurations</c> names edited by the Memory, Connections and Database Settings pages.</summary>
public static class ServerConfigurationNames
{
    public const string ShowAdvancedOptions = "show advanced options";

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

    public static readonly IReadOnlyList<string> MemoryPage =
        [MinServerMemory, MaxServerMemory, IndexCreateMemory, MinMemoryPerQuery];

    public static readonly IReadOnlyList<string> ConnectionsPage =
        [UserConnections, QueryGovernorCostLimit, UserOptions, RemoteAccess, RemoteQueryTimeout, RemoteProcTrans];

    public static readonly IReadOnlyList<string> DatabaseSettingsPage =
        [FillFactor, MediaRetention, BackupCompressionDefault, BackupChecksumDefault, RecoveryInterval];

    /// <summary>Script order: the pages' order, then each page's field order.</summary>
    public static readonly IReadOnlyList<string> Editable = [.. MemoryPage, .. ConnectionsPage, .. DatabaseSettingsPage];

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
public sealed class ServerConfigurationModel
{
    /// <summary>Registry key holding the instance default locations (DLG-003 §9).</summary>
    public const string RegistryKey = @"Software\Microsoft\MSSQLServer\MSSQLServer";

    /// <summary>Index creation memory values between 1 and this bound are replaced by it (DLG-003 §4).</summary>
    public const long IndexCreateMemoryFloor = 704;

    private readonly Dictionary<string, ServerConfigurationOption> _options = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ServerDefaultLocationKind, string> _pendingLocations = [];
    private ServerDefaultLocations _locations = new(null, null, null);

    public event EventHandler? Changed;

    public bool IsLoaded { get; private set; }

    public bool HasChanges => _pending.Count > 0 || _pendingLocations.Count > 0;

    public void Load(ServerConfigurationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _options.Clear();
        _pending.Clear();
        _pendingLocations.Clear();
        foreach (var option in snapshot.Options)
            _options[option.Name] = option;
        _locations = snapshot.Locations;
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

    /// <summary>Replaces index creation memory values 1–703 by 704 (DLG-003 §4).</summary>
    public static long NormalizeIndexCreateMemory(long value) =>
        value is > 0 and < IndexCreateMemoryFloor ? IndexCreateMemoryFloor : value;

    /// <summary>True when a changed option only takes effect after a server restart.</summary>
    public bool RequiresRestart =>
        _pendingLocations.Count > 0 || _pending.Keys.Any(name => GetOption(name) is { IsDynamic: false });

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
            // 0 means "off" / "dynamic" for these two although sys.configurations reports a higher minimum.
            if (value == 0 &&
                (name.Equals(ServerConfigurationNames.QueryGovernorCostLimit, StringComparison.OrdinalIgnoreCase) ||
                 name.Equals(ServerConfigurationNames.IndexCreateMemory, StringComparison.OrdinalIgnoreCase)))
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
    public string? BuildScript()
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

        foreach (var (kind, value) in _pendingLocations.OrderBy(pair => pair.Key))
        {
            sb.AppendLine(FormattableString.Invariant(
                $"EXEC master.dbo.xp_instance_regwrite N'HKEY_LOCAL_MACHINE', {Quote(RegistryKey)}, {Quote(RegistryValueName(kind))}, REG_SZ, {Quote(value.Trim())};"));
        }

        return sb.ToString();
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
