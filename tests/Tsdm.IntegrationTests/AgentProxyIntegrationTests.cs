using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 Proxy Account Properties on a real msdb: the catalog and proxy reads run, a rejected save leaves
/// nothing behind, the Proxies folder loads, and the catalog loads while logins change elsewhere.</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentProxyIntegrationTests
{
    [Fact]
    public async Task P2013_ProxyCatalogLoadsAndARejectedSaveRollsBack()
    {
        var ct = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile("127.0.0.1,15422", "sa") { TrustServerCertificate = true };
        await using var explorer = await ObjectExplorerSession.OpenAsync(profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false), ct);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"tsdm proxy {suffix}";
        var credential = $"tsdm_cred_{suffix}";
        var login = $"tsdm_proxy_login_{suffix}";
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE CREDENTIAL [{credential}] WITH IDENTITY = N'tsdm', SECRET = N'{Guid.NewGuid():N}';
                CREATE LOGIN [{login}] WITH PASSWORD = N'Tsdm!{Guid.NewGuid():N}', CHECK_POLICY = OFF;
                """, ct);
            var created = new AgentProxyDefinition
            {
                Name = name,
                CredentialName = credential,
                Description = "Runs file copies",
                Subsystems = [AgentProxies.CmdExecSubsystem],
                Principals = [new(login, AgentProxyPrincipalKind.Login), new("SQLAgentOperatorRole", AgentProxyPrincipalKind.MsdbRole)]
            };

            var dialog = await explorer.OpenAgentProxySessionAsync(ct);
            await using (dialog.Connection)
            {
                Assert.True(dialog.CanAlter);
                var catalog = await dialog.Connection.LoadCatalogAsync(ct);
                Assert.Contains(credential, catalog.Credentials);
                Assert.Contains(new AgentProxyPrincipal(login, AgentProxyPrincipalKind.Login), catalog.Principals);
                Assert.Contains(new AgentProxyPrincipal("SQLAgentOperatorRole", AgentProxyPrincipalKind.MsdbRole), catalog.Principals);
                Assert.DoesNotContain(new AgentProxyPrincipal("sa", AgentProxyPrincipalKind.Login), catalog.Principals);
                Assert.DoesNotContain(catalog.Principals, principal => principal.Name == "sysadmin");
                Assert.Null(await dialog.Connection.LoadProxyAsync(name, ct));

                // A Linux engine without Active Directory accepts only Windows identities for proxy credentials and
                // rejects the proxy (error 14529); the grants in the same script roll back with it.
                var error = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                    dialog.Connection.ExecuteAsync(AgentProxies.BuildScript(null, created), ct));
                Assert.Contains(error.Errors.Cast<Microsoft.Data.SqlClient.SqlError>(), entry => entry.Number == 14529);
                Assert.Null(await dialog.Connection.LoadProxyAsync(name, ct));
            }

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(explorer);
            var agent = ObjectExplorerModel.FindAgentNode(root)!;
            await model.ExpandNodeAsync(agent);
            var folder = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.AgentProxies);
            await model.ExpandNodeAsync(folder);
            // P2-013 §4: one folder per subsystem but TSQL, CmdExec among them, then Unassigned Proxies.
            Assert.All(folder.Children, child => Assert.True(AgentProxies.IsProxyGroup(child)));
            Assert.Contains(folder.Children, child => child.NodeKey == $"ProxySubsystem:{AgentProxies.CmdExecSubsystem}");
            Assert.DoesNotContain(folder.Children, child => child.NodeKey == "ProxySubsystem:TSQL");
            Assert.Equal(ObjectExplorerFolderKind.AgentUnassignedProxies, folder.Children[^1].FolderKind);
            var proxies = folder.Children.SelectMany(group => group.Children).ToArray();
            Assert.DoesNotContain(proxies, child => child.Text == name);
            Assert.All(proxies, child => Assert.True(AgentProxies.IsProxy(child)));
        }
        finally
        {
            await ExecuteAsync(setup, $"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysproxies WHERE name = N'{name}') EXEC msdb.dbo.sp_delete_proxy @proxy_name = N'{name}';
                IF EXISTS (SELECT 1 FROM sys.credentials WHERE name = N'{credential}') DROP CREDENTIAL [{credential}];
                IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                """, ct);
        }
    }

    /// <summary>#653: the catalog read deadlocked with <c>CREATE</c>/<c>DROP LOGIN</c> on <c>sys.sysxlgns</c> and failed
    /// as the victim. Loads run while another connection keeps creating, granting sysadmin to, and dropping logins;
    /// every load succeeds and still keeps sysadmin members out of the principals.</summary>
    [Fact]
    public async Task P2013_ProxyCatalogLoadsWhileLoginsAreCreatedAndDropped()
    {
        var ct = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile("127.0.0.1,15422", "sa") { TrustServerCertificate = true };
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var member = $"tsdm_proxy_member_{suffix}";
        var admin = $"tsdm_proxy_admin_{suffix}";
        var churnPrefix = $"tsdm_proxy_churn_{suffix}_";
        await using var setup = await SqlConnections.OpenAsync(profile, password!, ct, pooled: false);
        await using var churn = await SqlConnections.OpenAsync(profile, password!, ct, pooled: false);
        await using var session = new SqlAgentProxySession(await SqlConnections.OpenAsync(profile, password!, ct, pooled: false));
        try
        {
            await ExecuteDdlAsync(setup, $"""
                IF SUSER_ID(N'{member}') IS NULL CREATE LOGIN [{member}] WITH PASSWORD = N'Tsdm!{Guid.NewGuid():N}', CHECK_POLICY = OFF;
                IF SUSER_ID(N'{admin}') IS NULL CREATE LOGIN [{admin}] WITH PASSWORD = N'Tsdm!{Guid.NewGuid():N}', CHECK_POLICY = OFF;
                ALTER SERVER ROLE [sysadmin] ADD MEMBER [{admin}];
                """, ct);

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var cycles = 0;
            var churnTask = Task.Run(async () =>
            {
                for (var i = 0; !stop.IsCancellationRequested; i++)
                {
                    var login = churnPrefix + i.ToString(CultureInfo.InvariantCulture);
                    await ExecuteDdlAsync(churn, $"""
                        USE master;
                        IF SUSER_ID(N'{login}') IS NULL CREATE LOGIN [{login}] WITH PASSWORD = N'Tsdm!{Guid.NewGuid():N}', CHECK_POLICY = OFF;
                        ALTER SERVER ROLE [sysadmin] ADD MEMBER [{login}];
                        DROP LOGIN [{login}];
                        """, CancellationToken.None);
                    Interlocked.Increment(ref cycles);
                }
            }, CancellationToken.None);

            try
            {
                // Keep loading until the churn has run long enough to overlap many loads.
                for (var load = 0; load < 40 || Volatile.Read(ref cycles) < 40; load++)
                {
                    Assert.False(churnTask.IsFaulted, churnTask.Exception?.ToString());
                    var catalog = await session.LoadCatalogAsync(ct);
                    Assert.Contains(new AgentProxyPrincipal(member, AgentProxyPrincipalKind.Login), catalog.Principals);
                    Assert.DoesNotContain(new AgentProxyPrincipal(admin, AgentProxyPrincipalKind.Login), catalog.Principals);
                    Assert.DoesNotContain(new AgentProxyPrincipal("sa", AgentProxyPrincipalKind.Login), catalog.Principals);
                }
            }
            finally
            {
                await stop.CancelAsync();
                await churnTask;
            }
        }
        finally
        {
            await ExecuteDdlAsync(setup, $"""
                DECLARE @sql nvarchar(max) = N'';
                SELECT @sql += N'DROP LOGIN ' + QUOTENAME(name) + N';' FROM sys.server_principals
                WHERE name IN (N'{member}', N'{admin}') OR name LIKE N'{churnPrefix}%';
                EXEC (@sql);
                """, CancellationToken.None);
        }
    }

    /// <summary>Runs login DDL, again when it is itself chosen as a deadlock victim against other tests' master DDL. The
    /// batches guard their <c>CREATE LOGIN</c>, so a batch that ran partly before it was chosen can run again.</summary>
    private static async Task ExecuteDdlAsync(SqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync(cancellationToken);
                return;
            }
            catch (SqlException error) when (SqlAgentProxySession.IsDeadlockVictim(error) && attempt < 10)
            {
                await Task.Delay(100 * attempt, cancellationToken);
            }
        }
    }

    private static async Task ExecuteAsync(IQuerySession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, cancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }
}
