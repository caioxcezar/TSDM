using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the Login task dialog (DLG-007 §7, §9).</summary>
public sealed class SqlLoginSession(SqlConnection connection) : ILoginSession
{
    internal const string CanAlterSql = """
        SELECT CASE WHEN HAS_PERMS_BY_NAME(NULL, NULL, 'ALTER ANY LOGIN') = 1
                      OR (@name IS NOT NULL AND HAS_PERMS_BY_NAME(@name, 'LOGIN', 'ALTER') = 1)
                      OR IS_SRVROLEMEMBER('securityadmin') = 1
                    THEN 1 ELSE 0 END;
        """;

    internal const string CatalogSql = """
        SELECT name, CASE WHEN state = 0 AND user_access <> 1 AND HAS_DBACCESS(name) = 1 THEN 1 ELSE 0 END
        FROM sys.databases ORDER BY name;
        SELECT alias FROM sys.syslanguages ORDER BY alias;
        SELECT name FROM sys.server_principals WHERE type = 'R'
        ORDER BY CASE WHEN is_fixed_role = 1 OR name = 'public' THEN 0 ELSE 1 END, name;
        """;

    internal const string LoginSql = """
        SELECT p.principal_id, p.sid, p.type, p.default_database_name,
               COALESCE((SELECT TOP (1) lang.alias FROM sys.syslanguages AS lang WHERE lang.name = p.default_language_name), p.default_language_name),
               p.is_disabled,
               l.is_policy_checked, l.is_expiration_checked,
               CONVERT(int, LOGINPROPERTY(p.name, 'IsLocked')),
               CONVERT(int, LOGINPROPERTY(p.name, 'IsMustChange'))
        FROM sys.server_principals AS p
        LEFT JOIN sys.sql_logins AS l ON l.principal_id = p.principal_id
        WHERE p.name = @name AND p.type IN ('S','U','G','E','X','C','K');

        SELECT r.name
        FROM sys.server_role_members AS m
        JOIN sys.server_principals AS r ON r.principal_id = m.role_principal_id
        JOIN sys.server_principals AS p ON p.principal_id = m.member_principal_id
        WHERE p.name = @name
        ORDER BY r.name;

        SELECT COUNT(*)
        FROM sys.server_permissions AS sp
        JOIN sys.server_principals AS p ON p.principal_id = sp.grantee_principal_id
        WHERE p.name = @name AND sp.type = 'COSQ' AND sp.state = 'D';

        SELECT name FROM sys.databases WHERE state = 0 AND user_access <> 1 AND HAS_DBACCESS(name) = 1 ORDER BY name;
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    /// <summary>DLG-007 §7.1: ALTER ANY LOGIN, ALTER on the login, or securityadmin membership.</summary>
    public static async Task<bool> CanAlterLoginAsync(SqlConnection connection, string? loginName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        await using var command = connection.CreateCommand();
        command.CommandText = CanAlterSql;
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128)
        {
            Value = (object?)loginName ?? DBNull.Value
        });
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is not null && result is not DBNull && Convert.ToInt32(result, CultureInfo.InvariantCulture) == 1;
    }

    public async Task<LoginDialogCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = CatalogSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        var databases = new List<string>();
        var inaccessible = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var database = reader.GetString(0);
            databases.Add(database);
            if (reader.GetInt32(1) == 0)
                inaccessible.Add(database);
        }
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var languages = await ReadStringsAsync(reader, cancellationToken).ConfigureAwait(false);
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var roles = await ReadStringsAsync(reader, cancellationToken).ConfigureAwait(false);
        return new LoginDialogCatalog(databases, languages, roles, inaccessible);
    }

    public async Task<LoginDatabaseMetadata> LoadDatabaseMetadataAsync(string database,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(database);
        var db = DeleteObjectSql.QuoteIdentifier(database);
        await using var command = _connection.CreateCommand();
        command.CommandText = $"""
            SELECT name FROM {db}.sys.database_principals WHERE type = 'R'
            ORDER BY CASE WHEN is_fixed_role = 1 OR principal_id = 0 THEN 0 ELSE 1 END, name;
            SELECT name FROM {db}.sys.schemas ORDER BY name;
            SELECT COALESCE(MAX(CASE WHEN state IN ('G', 'W') THEN 1 ELSE 0 END), 0)
            FROM {db}.sys.database_permissions
            WHERE grantee_principal_id = 2 AND class = 0 AND type = 'CO';
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var roles = await ReadStringsAsync(reader, cancellationToken).ConfigureAwait(false);
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var schemas = await ReadStringsAsync(reader, cancellationToken).ConfigureAwait(false);
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var guestEnabled = await reader.ReadAsync(cancellationToken).ConfigureAwait(false) && reader.GetInt32(0) == 1;
        return new LoginDatabaseMetadata(roles, schemas, guestEnabled);
    }

    public async Task<LoginSnapshot?> LoadLoginAsync(string loginName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(loginName);

        byte[] sid;
        string type;
        string defaultDatabase;
        string? defaultLanguage;
        bool isDisabled, isPolicy, isExpiration, isLocked, isMustChange;
        List<string> roles;
        bool connectDenied;
        List<string> accessibleDatabases;

        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = LoginSql;
            command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128) { Value = loginName });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            sid = reader.IsDBNull(1) ? [] : (byte[])reader.GetValue(1);
            type = reader.IsDBNull(2) ? string.Empty : reader.GetString(2).Trim();
            defaultDatabase = reader.IsDBNull(3) ? LoginModel.DefaultDatabaseName : reader.GetString(3);
            defaultLanguage = reader.IsDBNull(4) ? null : reader.GetString(4);
            isDisabled = !reader.IsDBNull(5) && reader.GetBoolean(5);
            isPolicy = !reader.IsDBNull(6) && reader.GetBoolean(6);
            isExpiration = !reader.IsDBNull(7) && reader.GetBoolean(7);
            isLocked = !reader.IsDBNull(8) && reader.GetInt32(8) == 1;
            isMustChange = !reader.IsDBNull(9) && reader.GetInt32(9) == 1;

            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            roles = await ReadStringsAsync(reader, cancellationToken).ConfigureAwait(false);
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            connectDenied = await reader.ReadAsync(cancellationToken).ConfigureAwait(false) &&
                            Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture) > 0;
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            accessibleDatabases = await ReadStringsAsync(reader, cancellationToken).ConfigureAwait(false);
        }

        var mappings = new List<LoginUserMapping>();
        if (sid.Length > 0)
        {
            foreach (var database in accessibleDatabases)
            {
                if (await LoadMappingAsync(database, sid, cancellationToken).ConfigureAwait(false) is { } mapping)
                    mappings.Add(mapping);
            }
        }

        return new LoginSnapshot(
            loginName,
            ToAuthentication(type),
            isPolicy,
            isExpiration,
            isMustChange,
            defaultDatabase,
            defaultLanguage,
            roles,
            mappings,
            connectDenied,
            isDisabled,
            isLocked)
        {
            Sid = sid
        };
    }

    public async Task ApplyAsync(IReadOnlyList<string> statements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statements);
        foreach (var statement in statements)
        {
            if (string.IsNullOrWhiteSpace(statement))
                continue;
            await using var command = _connection.CreateCommand();
            command.CommandText = statement;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    internal static LoginAuthentication ToAuthentication(string type) => type switch
    {
        "S" => LoginAuthentication.SqlServer,
        "U" or "G" => LoginAuthentication.Windows,
        _ => LoginAuthentication.Other
    };

    private async Task<LoginUserMapping?> LoadMappingAsync(string database, byte[] sid, CancellationToken cancellationToken)
    {
        var db = DeleteObjectSql.QuoteIdentifier(database);
        await using var command = _connection.CreateCommand();
        command.CommandText = $"""
            SELECT u.name, u.default_schema_name
            FROM {db}.sys.database_principals AS u
            WHERE u.sid = @sid AND u.type IN ('S','U','G','E','X','C','K');

            SELECT r.name
            FROM {db}.sys.database_role_members AS m
            JOIN {db}.sys.database_principals AS r ON r.principal_id = m.role_principal_id
            JOIN {db}.sys.database_principals AS u ON u.principal_id = m.member_principal_id
            WHERE u.sid = @sid
            ORDER BY r.name;
            """;
        command.Parameters.Add(new SqlParameter("@sid", SqlDbType.VarBinary, 85) { Value = sid });
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;
            var userName = reader.GetString(0);
            var schema = reader.IsDBNull(1) ? null : reader.GetString(1);
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            var roles = await ReadStringsAsync(reader, cancellationToken).ConfigureAwait(false);
            return new LoginUserMapping(database, userName, schema, roles);
        }
        catch (SqlException) when (_connection.State == ConnectionState.Open)
        {
            // A fatal error (for example a concurrent SET SINGLE_USER WITH ROLLBACK IMMEDIATE) closes the
            // connection; that propagates instead of failing the next database with a closed connection.
            // DLG-007 §7.7: a database the current login cannot read is listed without a mapping.
            return null;
        }
    }

    private static async Task<List<string>> ReadStringsAsync(SqlDataReader reader, CancellationToken cancellationToken)
    {
        var values = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!reader.IsDBNull(0))
                values.Add(reader.GetString(0));
        }
        return values;
    }
}
