using System.Security.Authentication;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

public sealed class CertificateValidationException(SqlException providerError)
    : Exception(providerError.Message, providerError);

public static class SqlConnections
{
    public static void ClearIdlePools() => SqlConnection.ClearAllPools();

    /// <summary>Opens a session using the configured SqlClient authentication. The caller owns the returned connection.</summary>
    public static Task<SqlConnection> OpenAsync(ConnectionProfile profile, string password,
        CancellationToken cancellationToken = default, bool pooled = false)
        => OpenSessionAsync(BuildOptions(profile, password, pooled), null, cancellationToken);

    public static async Task<SqlConnection> OpenEntraAsync(ConnectionProfile profile, EntraSignIn signIn,
        Func<EntraDeviceCode, Task> showDeviceCode, CancellationToken cancellationToken, bool pooled = false)
    {
        var options = BuildOptions(profile, "", pooled);
        var token = await signIn.AcquireAsync(profile.Login, showDeviceCode, cancellationToken).ConfigureAwait(false);
        return await OpenSessionAsync(options, token, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<SqlConnection> OpenSessionAsync(SqlConnectionStringBuilder options,
        string? token, CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(options.ConnectionString);
        try
        {
            if (token != null)
                connection.AccessToken = token;
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch (SqlException error) when (IsCertificateValidationFailure(error))
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw new CertificateValidationException(error);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    internal static SqlConnectionStringBuilder BuildOptions(ConnectionProfile profile, string password,
        bool pooled = false)
    {
        if (ConnectionProfile.UsesUnsupportedPlatformProtocol(profile.Server))
            throw new ArgumentException(Localizer.CoreText("ConnectionUnsupportedProtocol"), nameof(profile));

        var trust = profile.TrustServerCertificate && profile.Encryption != ConnectionEncryption.Strict;
        var options = new SqlConnectionStringBuilder
        {
            ApplicationName = "TSDM",
            DataSource = ConnectionProfile.FormatDataSource(profile.Server, profile.NetworkProtocol),
            InitialCatalog = ConnectionProfile.NormalizeDatabase(profile.Database),
            PacketSize = ConnectionProfile.NormalizePacketSize(profile.PacketSize),
            Encrypt = profile.Encryption switch
            {
                ConnectionEncryption.Optional => SqlConnectionEncryptOption.Optional,
                ConnectionEncryption.Mandatory => SqlConnectionEncryptOption.Mandatory,
                ConnectionEncryption.Strict => SqlConnectionEncryptOption.Strict,
                _ => throw new ArgumentOutOfRangeException(nameof(profile))
            },
            TrustServerCertificate = trust,
            HostNameInCertificate = !trust && profile.Encryption != ConnectionEncryption.Optional
                ? profile.HostNameInCertificate : "",
            ConnectTimeout = ConnectionProfile.NormalizeTimeout(profile.ConnectionTimeoutSeconds),
            CommandTimeout = ConnectionProfile.NormalizeTimeout(profile.ExecutionTimeoutSeconds),
            ConnectRetryCount = 0,
            Pooling = pooled
        };
        var authentication = profile.Authentication;
        options.Authentication = authentication switch
        {
            ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraMfa => SqlAuthenticationMethod.NotSpecified,
#pragma warning disable CS0618 // P-62 explicitly supports the legacy Entra password mode.
            ConnectionAuthentication.EntraPassword => SqlAuthenticationMethod.ActiveDirectoryPassword,
#pragma warning restore CS0618
            ConnectionAuthentication.EntraServicePrincipal => SqlAuthenticationMethod.ActiveDirectoryServicePrincipal,
            ConnectionAuthentication.EntraManagedIdentity => SqlAuthenticationMethod.ActiveDirectoryManagedIdentity,
            ConnectionAuthentication.EntraDefault => SqlAuthenticationMethod.ActiveDirectoryDefault,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };
        if (authentication != ConnectionAuthentication.EntraMfa && !string.IsNullOrEmpty(profile.Login))
            options.UserID = profile.Login;
        if (authentication is ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraPassword
            or ConnectionAuthentication.EntraServicePrincipal)
            options.Password = password;
        return options;
    }

    private static bool IsCertificateValidationFailure(SqlException error)
    {
        for (Exception? cause = error.InnerException; cause != null; cause = cause.InnerException)
        {
            // Managed SNI wraps several TLS failures in AuthenticationException. Only its
            // certificate validator identifies a certificate failure independently of locale.
            if (cause is AuthenticationException &&
                cause.TargetSite?.Name == "ValidateSslServerCertificate" &&
                cause.TargetSite.DeclaringType?.Assembly == typeof(SqlConnection).Assembly)
                return true;
        }
        return false;
    }
}
