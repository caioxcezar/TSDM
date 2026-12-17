namespace Tsdm.Core;

public enum ConnectionAuthentication
{
    SqlLogin,
    EntraMfa,
    EntraPassword,
    EntraServicePrincipal,
    EntraManagedIdentity,
    EntraDefault,
    Kerberos
}

public enum ConnectionEncryption { Mandatory, Optional, Strict }

public enum ConnectionNetworkProtocol { Default, TcpIp }

public enum EnclaveAttestationProtocol { HostGuardianService, AzureAttestation, None }

public sealed record ConnectionProfile(string Server, string Login)
{
    public const int DefaultPacketSize = 4096;
    public const int MinimumPacketSize = 512;
    public const int MaximumPacketSize = 32767;
    public const int DefaultConnectionTimeoutSeconds = 30;
    public const int DefaultExecutionTimeoutSeconds = 0;
    public const int MinimumTimeoutSeconds = 0;
    public const int MaximumTimeoutSeconds = int.MaxValue;
    public const string DefaultSelectionToken = "<default>";

    public ConnectionAuthentication Authentication { get; init; }
    public ConnectionEncryption Encryption { get; init; } = ConnectionEncryption.Mandatory;
    public bool TrustServerCertificate { get; init; }
    public string HostNameInCertificate { get; init; } = "";
    public string Database { get; init; } = "";
    public bool AlwaysEncrypted { get; init; }
    /// <summary>Null disables secure enclaves. None enables enclaves without attestation.</summary>
    public EnclaveAttestationProtocol? AttestationProtocol { get; init; }
    public string AttestationUrl { get; init; } = "";
    public ConnectionNetworkProtocol NetworkProtocol { get; init; } = ConnectionNetworkProtocol.Default;
    public int PacketSize { get; init; } = DefaultPacketSize;
    public int ConnectionTimeoutSeconds { get; init; } = DefaultConnectionTimeoutSeconds;
    public int ExecutionTimeoutSeconds { get; init; } = DefaultExecutionTimeoutSeconds;
    /// <summary>Optional display name used in Object Explorer and modern connection history (P2-017 §5).</summary>
    public string CustomName { get; init; } = "";
    /// <summary>Optional per-connection status bar color as <c>#RRGGBB</c> (DLG-001 §5, QE-007 §7).</summary>
    public string? CustomColor { get; init; }
    /// <summary>Additional Connection Parameters tab text: <c>key=value</c> pairs separated by <c>;</c> or line
    /// breaks, applied after every other setting (DLG-001 §5, §7 Connecting 3).</summary>
    public string AdditionalParameters { get; init; } = "";

    public static string? NormalizeCustomColor(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        if (trimmed[0] == '#')
            trimmed = trimmed[1..];
        if (trimmed.Length == 8)
            trimmed = trimmed[2..];
        if (trimmed.Length != 6)
            return null;
        for (var i = 0; i < 6; i++)
        {
            if (!Uri.IsHexDigit(trimmed[i]))
                return null;
        }
        return "#" + trimmed.ToUpperInvariant();
    }

    /// <summary>Returns true when dark text (black) gives better contrast than white on
    /// <paramref name="hexColor"/> (WCAG relative luminance, QE-007 §4).</summary>
    public static bool PrefersDarkForeground(string hexColor)
    {
        var normalized = NormalizeCustomColor(hexColor);
        if (normalized == null)
            return true;
        var r = Convert.ToByte(normalized.Substring(1, 2), 16) / 255.0;
        var g = Convert.ToByte(normalized.Substring(3, 2), 16) / 255.0;
        var b = Convert.ToByte(normalized.Substring(5, 2), 16) / 255.0;
        var luminance = 0.2126 * Linearize(r) + 0.7152 * Linearize(g) + 0.0722 * Linearize(b);
        return luminance > 0.179;

        static double Linearize(double channel) =>
            channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    public static string NormalizeDatabase(string? value, string? localizedDefault = null)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0 ||
            string.Equals(trimmed, DefaultSelectionToken, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(localizedDefault) &&
                string.Equals(trimmed, localizedDefault.Trim(), StringComparison.OrdinalIgnoreCase)))
            return "";
        return trimmed;
    }

    public static int NormalizePacketSize(int value) =>
        value is >= MinimumPacketSize and <= MaximumPacketSize
            ? value
            : Math.Clamp(value == 0 ? DefaultPacketSize : value, MinimumPacketSize, MaximumPacketSize);

    public static int NormalizeTimeout(int value) =>
        Math.Clamp(value, MinimumTimeoutSeconds, MaximumTimeoutSeconds);

    public static bool UsesUnsupportedPlatformProtocol(string server)
    {
        var trimmed = server.TrimStart();
        return trimmed.StartsWith("np:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("lpc:", StringComparison.OrdinalIgnoreCase);
    }

    public static string FormatDataSource(string server, ConnectionNetworkProtocol protocol)
    {
        var trimmed = server.Trim();
        if (protocol != ConnectionNetworkProtocol.TcpIp || trimmed.Length == 0)
            return trimmed;
        return trimmed.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : "tcp:" + trimmed;
    }

    public static string FormatKerberosSpn(string? server)
    {
        const string fallback = "MSSQLSvc/<fqdn>:<port>";
        var trimmed = server?.Trim() ?? "";
        if (trimmed.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[4..].Trim();
        if (trimmed.Length == 0)
            return fallback;

        var host = trimmed;
        var suffix = "1433";
        var comma = trimmed.LastIndexOf(',');
        if (comma > 0)
        {
            host = trimmed[..comma].Trim();
            var port = trimmed[(comma + 1)..].Trim();
            if (port.Length > 0)
                suffix = port;
            var instance = host.IndexOf('\\', StringComparison.Ordinal);
            if (instance > 0)
                host = host[..instance].Trim();
        }
        else
        {
            var backslash = trimmed.IndexOf('\\', StringComparison.Ordinal);
            if (backslash > 0)
            {
                host = trimmed[..backslash].Trim();
                var instance = trimmed[(backslash + 1)..].Trim();
                if (instance.Length > 0)
                    suffix = instance;
            }
        }

        return host.Length == 0 ? fallback : $"MSSQLSvc/{host}:{suffix}";
    }
}
