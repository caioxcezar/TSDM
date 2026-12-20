using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Proxy Account Properties connection (P2-013 §9): reads <c>sysproxies</c>, <c>sysproxysubsystem</c>,
/// <c>sysproxylogin</c>, <c>sysjobsteps</c>, credentials and principals, and saves through the script
/// <see cref="AgentProxies.BuildScript"/> writes.</summary>
public sealed class SqlAgentProxySession(SqlConnection connection) : IAgentProxySession
{
    /// <summary>Credentials, then the principals a proxy can be granted to: logins outside sysadmin (which always
    /// has access), fixed server roles and msdb roles.
    /// <para>No statement reads logins (<c>sys.sysxlgns</c>) and role membership (<c>sys.sysmultiobjrefs</c>)
    /// together: login and role DDL lock them in the opposite order, so a read holding one while it waits on the other
    /// was chosen as a deadlock victim (#653). Sysadmin members are collected first, then logins are read alone.</para></summary>
    internal const string CatalogSql = """
        SET NOCOUNT ON;
        SELECT name FROM sys.credentials ORDER BY name;
        DECLARE @sysadmin int = (SELECT principal_id FROM sys.server_principals WHERE name = N'sysadmin' AND type = 'R');
        DECLARE @sysadmins TABLE (principal_id int PRIMARY KEY);
        INSERT INTO @sysadmins SELECT member_principal_id FROM sys.server_role_members WHERE role_principal_id = @sysadmin;
        SELECT p.name, 0 FROM sys.server_principals AS p
        WHERE p.type IN ('S', 'U', 'G') AND p.name NOT LIKE N'##%'
          AND p.principal_id NOT IN (SELECT principal_id FROM @sysadmins)
        UNION ALL
        SELECT name, 1 FROM sys.server_principals
        WHERE type = 'R' AND is_fixed_role = 1 AND name <> N'sysadmin'
        UNION ALL
        SELECT name, 2 FROM msdb.sys.database_principals
        WHERE type = 'R' AND name <> N'public'
        ORDER BY 2, 1;
        """;

    internal const string ProxySql = """
        SELECT p.name, ISNULL(c.name, N''), ISNULL(p.description, N''), p.enabled
        FROM msdb.dbo.sysproxies AS p
        LEFT JOIN sys.credentials AS c ON c.credential_id = p.credential_id
        WHERE p.name = @name;
        SELECT s.subsystem
        FROM msdb.dbo.sysproxysubsystem AS ps
        JOIN msdb.dbo.syssubsystems AS s ON s.subsystem_id = ps.subsystem_id
        JOIN msdb.dbo.sysproxies AS p ON p.proxy_id = ps.proxy_id
        WHERE p.name = @name
        ORDER BY s.subsystem;
        SELECT CASE pl.flags WHEN 2 THEN dp.name ELSE sp.name END, pl.flags
        FROM msdb.dbo.sysproxylogin AS pl
        JOIN msdb.dbo.sysproxies AS p ON p.proxy_id = pl.proxy_id
        LEFT JOIN sys.server_principals AS sp ON sp.sid = pl.sid
        LEFT JOIN msdb.sys.database_principals AS dp ON dp.sid = pl.sid
        WHERE p.name = @name;
        SELECT j.name, s.step_name
        FROM msdb.dbo.sysjobsteps AS s
        JOIN msdb.dbo.sysjobs_view AS j ON j.job_id = s.job_id
        JOIN msdb.dbo.sysproxies AS p ON p.proxy_id = s.proxy_id
        WHERE p.name = @name
        ORDER BY j.name, s.step_id;
        """;

    /// <summary>How many times <see cref="LoadCatalogAsync"/> reads the catalog before a deadlock (error 1205) reaches
    /// the caller.</summary>
    internal const int CatalogAttempts = 3;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    /// <summary>Reads the catalog, again up to <see cref="CatalogAttempts"/> times in all when SQL Server picks the
    /// read as a deadlock victim against login DDL elsewhere on the server. The read runs outside any transaction,
    /// so a retry repeats it from a clean state.</summary>
    public async Task<AgentProxyCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await ReadCatalogAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (SqlException error) when (attempt < CatalogAttempts && IsDeadlockVictim(error))
            {
                await Task.Delay(100 * attempt, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static bool IsDeadlockVictim(SqlException error) =>
        error.Number == 1205 || error.Errors.Cast<SqlError>().Any(entry => entry.Number == 1205);

    private async Task<AgentProxyCatalog> ReadCatalogAsync(CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = CatalogSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var credentials = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            credentials.Add(Text(reader, 0));
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var principals = new List<AgentProxyPrincipal>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            principals.Add(new(Text(reader, 0), (AgentProxyPrincipalKind)Number(reader, 1)));
        return new AgentProxyCatalog(credentials, principals);
    }

    public async Task<AgentProxyDefinition?> LoadProxyAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await using var command = _connection.CreateCommand();
        command.CommandText = ProxySql;
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128) { Value = name });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;
        var proxy = new AgentProxyDefinition
        {
            Name = Text(reader, 0),
            CredentialName = Text(reader, 1),
            Description = Text(reader, 2),
            Enabled = Number(reader, 3) == 1
        };

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var subsystems = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            subsystems.Add(Text(reader, 0));

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var principals = new List<AgentProxyPrincipal>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!reader.IsDBNull(0))
                principals.Add(new(Text(reader, 0), (AgentProxyPrincipalKind)Number(reader, 1)));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var references = new List<AgentProxyReference>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            references.Add(new(Text(reader, 0), Text(reader, 1)));
        return proxy with { Subsystems = subsystems, Principals = principals, References = references };
    }

    public async Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (script.Length == 0)
            return;
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new SqlCommand(script, _connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private static string Text(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;

    private static int Number(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
