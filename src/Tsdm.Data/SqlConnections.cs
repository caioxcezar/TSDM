using System.Security.Authentication;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

public sealed class CertificateValidationException(SqlException providerError)
    : Exception(providerError.Message, providerError);

public static class SqlConnections
{
    public static void ClearIdlePools() => SqlConnection.ClearAllPools();

    /// <summary>Opens a SQL login session. The caller owns the returned connection.</summary>
    public static async Task<SqlConnection> OpenAsync(ConnectionProfile profile, string password,
        CancellationToken cancellationToken = default)
    {
        var connection = new SqlConnection(BuildOptions(profile, password).ConnectionString);
        try
        {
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

    internal static SqlConnectionStringBuilder BuildOptions(ConnectionProfile profile, string password)
    {
        var trust = profile.TrustServerCertificate && profile.Encryption != ConnectionEncryption.Strict;
        return new SqlConnectionStringBuilder
        {
            ApplicationName = "TSDM",
            DataSource = profile.Server,
            UserID = profile.Login,
            Password = password,
            InitialCatalog = profile.Database,
            PacketSize = profile.PacketSize,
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
            ConnectTimeout = profile.ConnectionTimeoutSeconds,
            CommandTimeout = profile.ExecutionTimeoutSeconds,
            ConnectRetryCount = 0,
            Pooling = false
        };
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
