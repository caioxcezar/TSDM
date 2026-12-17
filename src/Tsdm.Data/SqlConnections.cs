using System.Data.Common;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

public sealed class CertificateValidationException(SqlException providerError)
    : Exception(providerError.Message, providerError);

/// <summary>DLG-001 §7 Connecting: the server closed the connection during the Strict (TDS 8.0) TLS handshake.</summary>
public sealed class StrictEncryptionRefusedException(string message, Exception? innerException = null)
    : DbException(message, innerException)
{
    public StrictEncryptionRefusedException(SqlException providerError)
        : this(Localizer.CoreText("ConnectionStrictRefused"), providerError)
    {
    }
}

/// <summary>DLG-001 §7 Connecting 7: the SQL login's password expired (18487) or must be changed (18488).</summary>
public sealed class PasswordChangeRequiredException(string message, int errorNumber, Exception? innerException = null)
    : DbException(message, innerException)
{
    public PasswordChangeRequiredException(SqlException providerError)
        : this(providerError.Message, providerError.Number, providerError)
    {
    }

    public override int ErrorCode => errorNumber;
}

public static class SqlConnections
{
    public static void ClearIdlePools() => SqlConnection.ClearAllPools();

    /// <summary>SQL Server errors raised at login when the password expired or must be changed.</summary>
    public static readonly IReadOnlyList<int> PasswordChangeErrorNumbers = [18487, 18488];

    /// <summary>Placeholder substituted for secrets in the modern dialog's Connection String tab (P2-017 §5, #5).</summary>
    public const string MaskedPasswordPlaceholder = "********";

    /// <summary>Formats an ADO.NET connection string for display in the modern connection dialog's
    /// Connection String tab with any password masked (P2-017 §5, #5).</summary>
    public static string FormatMaskedConnectionString(ConnectionProfile profile, string password)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var options = BuildOptions(profile, password ?? "");
        if (!string.IsNullOrEmpty(options.Password))
            options.Password = MaskedPasswordPlaceholder;
        return options.ConnectionString;
    }

    /// <summary>Parses an ADO.NET connection string from the modern connection dialog's Connection String tab
    /// back into a <see cref="ConnectionProfile"/> and password (P2-017 §5). Preserves <paramref name="currentPassword"/>
    /// when the password remains <see cref="MaskedPasswordPlaceholder"/>.</summary>
    public static bool TryParseConnectionString(
        string? connectionString,
        ConnectionProfile currentProfile,
        string currentPassword,
        out ConnectionProfile updatedProfile,
        out string updatedPassword,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(currentProfile);
        updatedProfile = currentProfile;
        updatedPassword = currentPassword;
        error = null;

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            error = Localizer.CoreText("ConnectionAdditionalParametersInvalid", "");
            return false;
        }

        SqlConnectionStringBuilder parsed;
        try
        {
            parsed = new SqlConnectionStringBuilder(connectionString.ReplaceLineEndings(";"));
        }
        catch (ArgumentException ex)
        {
            error = Localizer.CoreText("ConnectionAdditionalParametersInvalid", ex.Message);
            return false;
        }

        if (ConnectionProfile.UsesUnsupportedPlatformProtocol(parsed.DataSource))
        {
            error = Localizer.CoreText("ConnectionUnsupportedProtocol");
            return false;
        }

        var server = parsed.DataSource.Trim();
        var protocol = ConnectionNetworkProtocol.Default;
        if (server.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
        {
            protocol = ConnectionNetworkProtocol.TcpIp;
            server = server[4..].Trim();
        }

        var auth = parsed.Authentication switch
        {
#pragma warning disable CS0618
            SqlAuthenticationMethod.ActiveDirectoryPassword => ConnectionAuthentication.EntraPassword,
#pragma warning restore CS0618
            SqlAuthenticationMethod.ActiveDirectoryServicePrincipal => ConnectionAuthentication.EntraServicePrincipal,
            SqlAuthenticationMethod.ActiveDirectoryManagedIdentity => ConnectionAuthentication.EntraManagedIdentity,
            SqlAuthenticationMethod.ActiveDirectoryDefault => ConnectionAuthentication.EntraDefault,
            SqlAuthenticationMethod.ActiveDirectoryInteractive => ConnectionAuthentication.EntraMfa,
            _ => parsed.IntegratedSecurity ? ConnectionAuthentication.Kerberos : ConnectionAuthentication.SqlLogin
        };

        var encryption = parsed.Encrypt == SqlConnectionEncryptOption.Optional
            ? ConnectionEncryption.Optional
            : parsed.Encrypt == SqlConnectionEncryptOption.Strict
                ? ConnectionEncryption.Strict
                : ConnectionEncryption.Mandatory;

        var trust = encryption != ConnectionEncryption.Strict && parsed.TrustServerCertificate;
        var hostInCert = !trust && encryption != ConnectionEncryption.Optional ? parsed.HostNameInCertificate : "";
        var login = auth == ConnectionAuthentication.Kerberos ? "" : parsed.UserID;
        var database = ConnectionProfile.NormalizeDatabase(parsed.InitialCatalog);

        if (parsed.ShouldSerialize("Password"))
        {
            updatedPassword = string.Equals(parsed.Password, MaskedPasswordPlaceholder, StringComparison.Ordinal)
                ? currentPassword
                : parsed.Password;
        }
        else
        {
            updatedPassword = "";
        }

        // Preserve any remaining explicitly set non-core keywords in AdditionalParameters (never storing Password).
        var extra = new DbConnectionStringBuilder();
        foreach (string key in parsed.Keys)
        {
            if (CoreConnectionKeywords.Contains(key) || !parsed.ShouldSerialize(key))
                continue;
            var value = parsed[key];
            if (value == null)
                continue;
            if (string.Equals(key, "Application Name", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(value.ToString(), "TSDM", StringComparison.Ordinal))
                continue;
            if (string.Equals(key, "Pooling", StringComparison.OrdinalIgnoreCase) && value is false)
                continue;
            if (string.Equals(key, "ConnectRetryCount", StringComparison.OrdinalIgnoreCase) && value is 0)
                continue;
            extra[key] = value;
        }

        var identityChanged =
            !string.Equals(currentProfile.Server, server, StringComparison.OrdinalIgnoreCase) ||
            currentProfile.Authentication != auth ||
            !string.Equals(currentProfile.Login, login, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(ConnectionProfile.NormalizeDatabase(currentProfile.Database), database, StringComparison.OrdinalIgnoreCase);

        updatedProfile = currentProfile with
        {
            Server = server,
            Login = login,
            Authentication = auth,
            Encryption = encryption,
            TrustServerCertificate = trust,
            HostNameInCertificate = hostInCert,
            Database = database,
            NetworkProtocol = protocol,
            PacketSize = ConnectionProfile.NormalizePacketSize(parsed.PacketSize),
            ConnectionTimeoutSeconds = ConnectionProfile.NormalizeTimeout(parsed.ConnectTimeout),
            ExecutionTimeoutSeconds = ConnectionProfile.NormalizeTimeout(parsed.CommandTimeout),
            CustomName = identityChanged ? "" : currentProfile.CustomName,
            // The connection string editor owns these keywords through AdditionalParameters.
            AlwaysEncrypted = false,
            AttestationProtocol = null,
            AttestationUrl = "",
            AdditionalParameters = extra.ConnectionString
        };
        return true;
    }

    private static readonly HashSet<string> CoreConnectionKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Data Source", "Server", "Address", "Addr", "Network Address",
        "Initial Catalog", "Database",
        "Integrated Security", "Trusted_Connection",
        "Authentication",
        "User ID", "UID", "User",
        "Password", "PWD",
        "Encrypt",
        "TrustServerCertificate", "Trust Server Certificate",
        "HostNameInCertificate", "Host Name In Certificate",
        "Connect Timeout", "Connection Timeout", "Timeout",
        "Command Timeout",
        "Packet Size",
        "Persist Security Info"
    };

    /// <summary>Sets a new password for the profile's SQL login using its current password (DLG-001 §7 Connecting 7).</summary>
    public static async Task ChangePasswordAsync(ConnectionProfile profile, string oldPassword, string newPassword,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(newPassword);
        if (profile.Authentication != ConnectionAuthentication.SqlLogin)
            throw new ArgumentException(Localizer.CoreText("ConnectionChangePasswordSqlOnly"), nameof(profile));
        var options = BuildOptions(profile, oldPassword);
        var connectionString = options.ConnectionString;
        try
        {
            await Task.Run(() => SqlConnection.ChangePassword(connectionString, newPassword), cancellationToken)
                .WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException error) when (IsCertificateValidationFailure(error))
        {
            throw new CertificateValidationException(error);
        }
        catch (SqlException error) when (options.Encrypt == SqlConnectionEncryptOption.Strict
            && IsStrictEncryptionRefusal(error))
        {
            throw new StrictEncryptionRefusedException(error);
        }
    }

    /// <summary>Opens a session using the configured SqlClient authentication. The caller owns the returned connection.</summary>
    public static Task<SqlConnection> OpenAsync(ConnectionProfile profile, string password,
        CancellationToken cancellationToken = default, bool pooled = false)
        => OpenAsync(profile, password, KerberosTicketCaches.Default, cancellationToken, pooled);

    /// <summary>Reads the database catalog visible to the login using a temporary connection (DLG-001 §9).</summary>
    public static async Task<IReadOnlyList<string>> BrowseDatabasesAsync(
        Func<CancellationToken, Task<SqlConnection>> openConnection, CancellationToken cancellationToken)
    {
        await using var connection = await openConnection(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sys.databases ORDER BY name;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var databases = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            databases.Add(reader.GetString(0));
        return databases;
    }

    /// <summary>Opens a dedicated, non-pooled connection that SMO can reopen during scripting.</summary>
    public static Task<SqlConnection> OpenScriptingAsync(ConnectionProfile profile, string password,
        CancellationToken cancellationToken = default)
        => OpenAsync(profile, password, KerberosTicketCaches.Default, cancellationToken, forScripting: true);

    internal static async Task<SqlConnection> OpenAsync(ConnectionProfile profile, string password,
        IKerberosTicketCache ticketCache, CancellationToken cancellationToken = default, bool pooled = false,
        bool forScripting = false)
    {
        var options = BuildOptions(profile, password, pooled);
        // SMO can close and reopen the provided connection while enumerating a script.
        if (forScripting && options.Password.Length > 0)
            options.PersistSecurityInfo = true;
        if (profile.Authentication == ConnectionAuthentication.Kerberos)
        {
            var status = await ticketCache.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!status.HasValidTicket)
                throw new KerberosAuthenticationException(KerberosAuthenticationFailure.NoTicket,
                    Localizer.CoreText("ConnectionKerberosNoTicket"));
        }
        return await OpenSessionAsync(options, null, profile, cancellationToken, ticketCache.UsesWindowsLogon)
            .ConfigureAwait(false);
    }

    public static async Task<SqlConnection> OpenEntraAsync(ConnectionProfile profile, EntraSignIn signIn,
        Func<EntraDeviceCode, Task> showDeviceCode, CancellationToken cancellationToken, bool pooled = false)
    {
        var options = BuildOptions(profile, "", pooled);
        var token = await signIn.AcquireAsync(profile.Login, showDeviceCode, cancellationToken).ConfigureAwait(false);
        return await OpenSessionAsync(options, token, profile, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<SqlConnection> OpenSessionAsync(SqlConnectionStringBuilder options,
        string? token, ConnectionProfile profile, CancellationToken cancellationToken, bool windowsLogon = false)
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
        catch (SqlException error) when (options.Encrypt == SqlConnectionEncryptOption.Strict
            && IsStrictEncryptionRefusal(error))
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw new StrictEncryptionRefusedException(error);
        }
        catch (SqlException error) when (profile.Authentication == ConnectionAuthentication.SqlLogin
            && PasswordChangeErrorNumbers.Contains(error.Number))
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw new PasswordChangeRequiredException(error);
        }
        catch (SqlException error) when (profile.Authentication == ConnectionAuthentication.Kerberos
            && ClassifyKerberosError(error, profile.Server, windowsLogon) is { } kerberosError)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw kerberosError;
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
            ConnectionAuthentication.Kerberos or ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraMfa
                => SqlAuthenticationMethod.NotSpecified,
#pragma warning disable CS0618 // P-62 explicitly supports the legacy Entra password mode.
            ConnectionAuthentication.EntraPassword => SqlAuthenticationMethod.ActiveDirectoryPassword,
#pragma warning restore CS0618
            ConnectionAuthentication.EntraServicePrincipal => SqlAuthenticationMethod.ActiveDirectoryServicePrincipal,
            ConnectionAuthentication.EntraManagedIdentity => SqlAuthenticationMethod.ActiveDirectoryManagedIdentity,
            ConnectionAuthentication.EntraDefault => SqlAuthenticationMethod.ActiveDirectoryDefault,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };
        if (authentication == ConnectionAuthentication.Kerberos)
            options.IntegratedSecurity = true;
        else if (authentication != ConnectionAuthentication.EntraMfa && !string.IsNullOrEmpty(profile.Login))
            options.UserID = profile.Login;
        if (authentication is ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraPassword
            or ConnectionAuthentication.EntraServicePrincipal)
            options.Password = password;
        if (profile.AlwaysEncrypted)
        {
            options.ColumnEncryptionSetting = SqlConnectionColumnEncryptionSetting.Enabled;
            if (profile.AttestationProtocol is { } protocol)
            {
                options.AttestationProtocol = protocol switch
                {
                    EnclaveAttestationProtocol.HostGuardianService => SqlConnectionAttestationProtocol.HGS,
                    EnclaveAttestationProtocol.AzureAttestation => SqlConnectionAttestationProtocol.AAS,
                    EnclaveAttestationProtocol.None => SqlConnectionAttestationProtocol.None,
                    _ => throw new ArgumentOutOfRangeException(nameof(profile))
                };
                if (protocol != EnclaveAttestationProtocol.None)
                    options.EnclaveAttestationUrl = profile.AttestationUrl;
            }
        }
        ApplyAdditionalParameters(options, profile.AdditionalParameters);
        return options;
    }

    /// <summary>Returns the inline error for the Additional Connection Parameters text, or null when it is valid
    /// (DLG-001 §5). Password keys are rejected so secrets never reach connections.json.</summary>
    public static string? ValidateAdditionalParameters(string? text)
    {
        try
        {
            var pairs = ParseAdditionalParameters(text);
            if (pairs.Any(pair => PasswordKeywords.Contains(pair.Key)))
                return Localizer.CoreText("ConnectionAdditionalParametersPassword");
            ApplyPairs(new SqlConnectionStringBuilder(), pairs);
            return null;
        }
        catch (ArgumentException error)
        {
            return Localizer.CoreText("ConnectionAdditionalParametersInvalid", error.Message);
        }
    }

    private static readonly HashSet<string> PasswordKeywords = new(StringComparer.OrdinalIgnoreCase) { "Password", "PWD" };

    private static void ApplyAdditionalParameters(SqlConnectionStringBuilder options, string? text)
    {
        var pairs = ParseAdditionalParameters(text);
        if (pairs.Any(pair => PasswordKeywords.Contains(pair.Key)))
            throw new ArgumentException(Localizer.CoreText("ConnectionAdditionalParametersPassword"));
        ApplyPairs(options, pairs);
    }

    private static void ApplyPairs(SqlConnectionStringBuilder options, IEnumerable<KeyValuePair<string, object?>> pairs)
    {
        // SqlConnectionStringBuilder resolves synonyms (e.g. "Application Intent") and rejects unsupported keywords.
        foreach (var (key, value) in pairs)
            options[key] = value!;
    }

    private static List<KeyValuePair<string, object?>> ParseAdditionalParameters(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];
        // Line breaks separate pairs like ';' so one pair per line also works in the multi-line box.
        var normalized = text.ReplaceLineEndings(";");
        var parsed = new DbConnectionStringBuilder { ConnectionString = normalized };
        var pairs = new List<KeyValuePair<string, object?>>();
        foreach (string key in parsed.Keys)
            pairs.Add(new(key, parsed[key]));
        return pairs;
    }

    /// <summary>Maps integrated sign-in failures to DLG-001 messages. With the Windows logon there
    /// is no ticket cache, so a credential failure keeps SqlClient's own SSPI message.</summary>
    internal static KerberosAuthenticationException? ClassifyKerberosError(Exception error, string server,
        bool windowsLogon = false)
    {
        var spnFailure = false;
        foreach (var message in CollectMessages(error))
        {
            if (!windowsLogon && ContainsAny(message,
                "No Kerberos credentials available",
                "No credentials cache found",
                "Ticket expired",
                "CredentialsExpired",
                "Credentials have expired"))
            {
                return new KerberosAuthenticationException(KerberosAuthenticationFailure.NoTicket,
                    Localizer.CoreText("ConnectionKerberosNoTicket"), error);
            }

            if (ContainsAny(message,
                "Server not found in Kerberos database",
                "target principal name is incorrect",
                "Cannot generate SSPI context",
                "Could not compose Service Principal Name",
                "Cannot determine realm for numeric host address",
                "TargetUnknown",
                "Matching credential not found",
                "Service Principal Name",
                "MSSQLSvc/"))
            {
                spnFailure = true;
            }
        }

        if (spnFailure)
        {
            return new KerberosAuthenticationException(KerberosAuthenticationFailure.SpnLookup,
                Localizer.CoreText("ConnectionKerberosSpnLookupFailed", ConnectionProfile.FormatKerberosSpn(server)),
                error);
        }

        return null;
    }

    private static IEnumerable<string> CollectMessages(Exception error)
    {
        for (Exception? current = error; current != null; current = current.InnerException)
        {
            if (current is SqlException sql)
            {
                foreach (SqlError entry in sql.Errors)
                    yield return entry.Message;
            }
            yield return current.Message;
            if (current is AggregateException aggregate)
            {
                foreach (var child in aggregate.InnerExceptions)
                {
                    foreach (var nested in CollectMessages(child))
                        yield return nested;
                }
            }
        }
    }

    private static bool ContainsAny(string text, params string[] markers)
    {
        foreach (var marker in markers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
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

    internal static bool IsStrictEncryptionRefusal(SqlException error)
    {
        if (error.Number != 0 || IsCertificateValidationFailure(error))
            return false;

        // Under Strict (TDS 8.0), TLS starts before pre-login. When the server refuses Strict
        // and closes the connection during the handshake, SqlClient wraps SslStream's IOException
        // (unexpected EOF or a connection reset while reading the handshake frame) in a
        // SqlException with Number == 0. Unreachable endpoints and timeouts instead wrap
        // SocketException or Win32Exception directly from SniTcpHandle.Connect.
        for (Exception? cause = error.InnerException; cause != null; cause = cause.InnerException)
        {
            if (cause is IOException io &&
                (io.TargetSite?.DeclaringType?.Assembly == typeof(SslStream).Assembly ||
                 io.InnerException is SocketException
                 {
                     SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown
                 }))
            {
                return true;
            }
        }
        return false;
    }
}
