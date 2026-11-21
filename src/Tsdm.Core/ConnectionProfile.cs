namespace Tsdm.Core;

public enum ConnectionAuthentication
{
    SqlLogin,
    EntraMfa,
    EntraPassword,
    EntraServicePrincipal,
    EntraManagedIdentity,
    EntraDefault
}

public enum ConnectionEncryption { Mandatory, Optional, Strict }

public enum ConnectionNetworkProtocol { Default, TcpIp }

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
    public ConnectionNetworkProtocol NetworkProtocol { get; init; } = ConnectionNetworkProtocol.Default;
    public int PacketSize { get; init; } = DefaultPacketSize;
    public int ConnectionTimeoutSeconds { get; init; } = DefaultConnectionTimeoutSeconds;
    public int ExecutionTimeoutSeconds { get; init; } = DefaultExecutionTimeoutSeconds;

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
}
