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
    /// has access), fixed server roles and msdb roles.</summary>
    internal const string CatalogSql = """
        SELECT name FROM sys.credentials ORDER BY name;
        SELECT name, 0 FROM sys.server_principals
        WHERE type IN ('S', 'U', 'G') AND name NOT LIKE N'##%' AND ISNULL(IS_SRVROLEMEMBER(N'sysadmin', name), 0) = 0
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

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task<AgentProxyCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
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
