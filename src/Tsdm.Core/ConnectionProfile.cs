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

public sealed record ConnectionProfile(string Server, string Login)
{
    public ConnectionAuthentication Authentication { get; init; }
    public ConnectionEncryption Encryption { get; init; } = ConnectionEncryption.Mandatory;
    public bool TrustServerCertificate { get; init; }
    public string HostNameInCertificate { get; init; } = "";
    public string Database { get; init; } = "";
    public int PacketSize { get; init; } = 4096;
    public int ConnectionTimeoutSeconds { get; init; } = 30;
    public int ExecutionTimeoutSeconds { get; init; }
}
