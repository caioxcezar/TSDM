using System.Data.Common;
using System.Globalization;

namespace Tsdm.Core;

/// <summary>Driver-supported Advanced Properties for the modern connection dialog (P2-017 §5, D-CONNECT-ADVANCED).</summary>
public sealed record ModernConnectionAdvancedProperties
{
    public const int DefaultConnectRetryCount = 0;
    public const int DefaultConnectRetryInterval = 10;
    public const string DefaultApplicationName = "TSDM";
    public const string DefaultTypeSystemVersion = "Latest";
    public const string DefaultApplicationIntent = "ReadWrite";
    public const string DefaultIpAddressPreference = "IPv4First";

    public int CommandTimeout { get; init; } = ConnectionProfile.DefaultExecutionTimeoutSeconds;
    public int ConnectTimeout { get; init; } = ConnectionProfile.DefaultConnectionTimeoutSeconds;
    public bool MultipleActiveResultSets { get; init; }
    public ConnectionNetworkProtocol NetworkProtocol { get; init; } = ConnectionNetworkProtocol.Default;
    public int PacketSize { get; init; } = ConnectionProfile.DefaultPacketSize;
    public string TypeSystemVersion { get; init; } = DefaultTypeSystemVersion;
    public int ConnectRetryCount { get; init; } = DefaultConnectRetryCount;
    public int ConnectRetryInterval { get; init; } = DefaultConnectRetryInterval;
    public string ApplicationName { get; init; } = DefaultApplicationName;
    public string WorkstationId { get; init; } = "";
    public string ApplicationIntent { get; init; } = DefaultApplicationIntent;
    public string CurrentLanguage { get; init; } = "";
    public bool Replication { get; init; }
    public string IpAddressPreference { get; init; } = DefaultIpAddressPreference;
    public string AttachDbFileName { get; init; } = "";
    public string FailoverPartner { get; init; } = "";
    public string FailoverPartnerSpn { get; init; } = "";
    public bool MultiSubnetFailover { get; init; }
    public string ServerSpn { get; init; } = "";

    private static readonly HashSet<string> ManagedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "MultipleActiveResultSets",
        "Type System Version",
        "ConnectRetryCount",
        "ConnectRetryInterval",
        "Application Name",
        "App",
        "Workstation ID",
        "WSID",
        "ApplicationIntent",
        "Application Intent",
        "Current Language",
        "Language",
        "Replication",
        "IPAddressPreference",
        "AttachDbFilename",
        "Initial File Name",
        "Failover Partner",
        "FailoverPartnerSPN",
        "MultiSubnetFailover",
        "ServerSPN"
    };

    public static ModernConnectionAdvancedProperties FromProfile(ConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var pairs = ParseAdditionalPairs(profile.AdditionalParameters);
        return new ModernConnectionAdvancedProperties
        {
            CommandTimeout = ConnectionProfile.NormalizeTimeout(profile.ExecutionTimeoutSeconds),
            ConnectTimeout = ConnectionProfile.NormalizeTimeout(profile.ConnectionTimeoutSeconds),
            NetworkProtocol = profile.NetworkProtocol,
            PacketSize = ConnectionProfile.NormalizePacketSize(profile.PacketSize),
            MultipleActiveResultSets = GetBool(pairs, "MultipleActiveResultSets", false),
            TypeSystemVersion = GetString(pairs, "Type System Version", DefaultTypeSystemVersion),
            ConnectRetryCount = Math.Clamp(GetInt(pairs, "ConnectRetryCount", DefaultConnectRetryCount), 0, 255),
            ConnectRetryInterval = Math.Clamp(GetInt(pairs, "ConnectRetryInterval", DefaultConnectRetryInterval), 1, 60),
            ApplicationName = GetString(pairs, "Application Name", GetString(pairs, "App", DefaultApplicationName)),
            WorkstationId = GetString(pairs, "Workstation ID", GetString(pairs, "WSID", "")),
            ApplicationIntent = GetString(pairs, "ApplicationIntent", GetString(pairs, "Application Intent", DefaultApplicationIntent)),
            CurrentLanguage = GetString(pairs, "Current Language", GetString(pairs, "Language", "")),
            Replication = GetBool(pairs, "Replication", false),
            IpAddressPreference = GetString(pairs, "IPAddressPreference", DefaultIpAddressPreference),
            AttachDbFileName = GetString(pairs, "AttachDbFilename", GetString(pairs, "Initial File Name", "")),
            FailoverPartner = GetString(pairs, "Failover Partner", ""),
            FailoverPartnerSpn = GetString(pairs, "FailoverPartnerSPN", ""),
            MultiSubnetFailover = GetBool(pairs, "MultiSubnetFailover", false),
            ServerSpn = GetString(pairs, "ServerSPN", "")
        };
    }

    public ConnectionProfile ApplyTo(ConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var builder = new DbConnectionStringBuilder();
        foreach (var (key, value) in ParseAdditionalPairs(profile.AdditionalParameters))
        {
            if (!ManagedKeys.Contains(key))
                builder[key] = value;
        }

        if (MultipleActiveResultSets)
            builder["MultipleActiveResultSets"] = "True";
        if (!string.IsNullOrWhiteSpace(TypeSystemVersion) &&
            !string.Equals(TypeSystemVersion.Trim(), DefaultTypeSystemVersion, StringComparison.OrdinalIgnoreCase))
            builder["Type System Version"] = TypeSystemVersion.Trim();
        if (ConnectRetryCount != DefaultConnectRetryCount)
            builder["ConnectRetryCount"] = Math.Clamp(ConnectRetryCount, 0, 255).ToString(CultureInfo.InvariantCulture);
        if (ConnectRetryInterval != DefaultConnectRetryInterval)
            builder["ConnectRetryInterval"] = Math.Clamp(ConnectRetryInterval, 1, 60).ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(ApplicationName) &&
            !string.Equals(ApplicationName.Trim(), DefaultApplicationName, StringComparison.Ordinal))
            builder["Application Name"] = ApplicationName.Trim();
        if (!string.IsNullOrWhiteSpace(WorkstationId))
            builder["Workstation ID"] = WorkstationId.Trim();
        if (!string.IsNullOrWhiteSpace(ApplicationIntent) &&
            !string.Equals(ApplicationIntent.Trim(), DefaultApplicationIntent, StringComparison.OrdinalIgnoreCase))
            builder["ApplicationIntent"] = ApplicationIntent.Trim();
        if (!string.IsNullOrWhiteSpace(CurrentLanguage))
            builder["Current Language"] = CurrentLanguage.Trim();
        if (Replication)
            builder["Replication"] = "True";
        if (!string.IsNullOrWhiteSpace(IpAddressPreference) &&
            !string.Equals(IpAddressPreference.Trim(), DefaultIpAddressPreference, StringComparison.OrdinalIgnoreCase))
            builder["IPAddressPreference"] = IpAddressPreference.Trim();
        if (!string.IsNullOrWhiteSpace(AttachDbFileName))
            builder["AttachDbFilename"] = AttachDbFileName.Trim();
        if (!string.IsNullOrWhiteSpace(FailoverPartner))
            builder["Failover Partner"] = FailoverPartner.Trim();
        if (!string.IsNullOrWhiteSpace(FailoverPartnerSpn))
            builder["FailoverPartnerSPN"] = FailoverPartnerSpn.Trim();
        if (MultiSubnetFailover)
            builder["MultiSubnetFailover"] = "True";
        if (!string.IsNullOrWhiteSpace(ServerSpn))
            builder["ServerSPN"] = ServerSpn.Trim();

        return profile with
        {
            ExecutionTimeoutSeconds = ConnectionProfile.NormalizeTimeout(CommandTimeout),
            ConnectionTimeoutSeconds = ConnectionProfile.NormalizeTimeout(ConnectTimeout),
            NetworkProtocol = NetworkProtocol,
            PacketSize = ConnectionProfile.NormalizePacketSize(PacketSize),
            AdditionalParameters = builder.ConnectionString
        };
    }

    private static List<KeyValuePair<string, string>> ParseAdditionalPairs(string? text)
    {
        var result = new List<KeyValuePair<string, string>>();
        if (string.IsNullOrWhiteSpace(text))
            return result;
        try
        {
            var parsed = new DbConnectionStringBuilder { ConnectionString = text.ReplaceLineEndings(";") };
            foreach (string key in parsed.Keys)
                result.Add(new(key, Convert.ToString(parsed[key], CultureInfo.InvariantCulture) ?? ""));
        }
        catch (ArgumentException)
        {
        }
        return result;
    }

    private static string GetString(List<KeyValuePair<string, string>> pairs, string key, string fallback)
    {
        for (var i = pairs.Count - 1; i >= 0; i--)
        {
            if (string.Equals(pairs[i].Key, key, StringComparison.OrdinalIgnoreCase))
                return pairs[i].Value;
        }
        return fallback;
    }

    private static bool GetBool(List<KeyValuePair<string, string>> pairs, string key, bool fallback) =>
        bool.TryParse(GetString(pairs, key, ""), out var parsed) ? parsed : fallback;

    private static int GetInt(List<KeyValuePair<string, string>> pairs, string key, int fallback) =>
        int.TryParse(GetString(pairs, key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;
}
