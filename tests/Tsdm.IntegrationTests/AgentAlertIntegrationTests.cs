using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 Alert Properties on a real msdb: the saved script round-trips through <c>sysalerts</c> and
/// <c>sysnotifications</c>, and the Alerts folder and Enable / Disable follow it.</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentAlertIntegrationTests
{
    [Fact]
    public async Task P2013_AlertDefinitionAndResponseSettingsPersist()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(15422);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"tsdm alert {suffix}";
        var renamed = $"tsdm alert '{suffix}' renamed";
        var dba = $"tsdm dba {suffix}";
        var ops = $"tsdm ops {suffix}";
        await using var setup = await explorer.OpenQuerySessionAsync("msdb", ct);
        try
        {
            await ExecuteAsync(setup, $"""
                EXEC msdb.dbo.sp_add_operator @name = N'{dba}', @email_address = N'dba@example.invalid';
                EXEC msdb.dbo.sp_add_operator @name = N'{ops}', @pager_address = N'ops@example.invalid';
                """, ct);

            var created = new AgentAlertDefinition
            {
                Name = name,
                UseErrorNumber = false,
                Severity = 17,
                DatabaseName = "master",
                // msdb allows one alert per severity, database and message text, so the text is unique per run
                // and an alert left by an interrupted run cannot block the next one.
                MessageText = $"space {suffix}",
                NotificationMessage = "Check the log",
                IncludeTextInEmail = true,
                DelayMinutes = 2,
                DelaySeconds = 5,
                Notifications = [new(dba, Email: true, Pager: false), new(ops, Email: false, Pager: true)]
            };

            var dialog = await explorer.OpenAgentAlertSessionAsync(ct);
            await using (dialog.Connection)
            {
                Assert.True(dialog.CanAlter);
                var catalog = await dialog.Connection.LoadCatalogAsync(ct);
                Assert.Contains("master", catalog.Databases);
                Assert.Contains(dba, catalog.Operators);
                Assert.NotEmpty(catalog.Counters);

                await dialog.Connection.ExecuteAsync(AgentAlerts.BuildScript(null, created), ct);
                var loaded = await dialog.Connection.LoadAlertAsync(name, ct);
                Assert.Equal(created, loaded);

                var counter = catalog.Counters.First(counter => counter.ObjectName.EndsWith(":Memory Manager", StringComparison.Ordinal));
                var updated = loaded! with
                {
                    Name = renamed,
                    Enabled = false,
                    Type = AgentAlertType.PerformanceCondition,
                    PerformanceObject = counter.ObjectName,
                    PerformanceCounter = counter.CounterName,
                    PerformanceInstance = counter.InstanceName,
                    Comparison = AgentAlertComparison.FallsBelow,
                    Value = 1024,
                    DatabaseName = null,
                    MessageText = "",
                    Notifications = [new(dba, Email: true, Pager: true)]
                };
                await dialog.Connection.ExecuteAsync(AgentAlerts.BuildScript(loaded, updated), ct);
                var reloaded = await dialog.Connection.LoadAlertAsync(renamed, ct);
                Assert.NotNull(reloaded);
                Assert.Equal(updated with { UseErrorNumber = true, Severity = 1 }, reloaded with { UseErrorNumber = true, Severity = 1 });
                Assert.Null(await dialog.Connection.LoadAlertAsync(name, ct));
            }

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(explorer);
            var agent = ObjectExplorerModel.FindAgentNode(root)!;
            await model.ExpandNodeAsync(agent);
            var folder = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.AgentAlerts);
            await model.ExpandNodeAsync(folder);
            var node = Assert.Single(folder.Children, child => child.Text == renamed);
            Assert.Equal(ObjectExplorerNodeKind.DisabledAgentAlert, node.Kind);

            Assert.True(await model.SetAgentAlertEnabledAsync(node, enabled: true, ct));
            Assert.Equal(ObjectExplorerNodeKind.AgentAlert, Assert.Single(folder.Children, child => child.Text == renamed).Kind);
        }
        finally
        {
            await ExecuteAsync(setup, $"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysalerts WHERE name = N'{name}') EXEC msdb.dbo.sp_delete_alert @name = N'{name}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysalerts WHERE name = N'{renamed.Replace("'", "''", StringComparison.Ordinal)}')
                    EXEC msdb.dbo.sp_delete_alert @name = N'{renamed.Replace("'", "''", StringComparison.Ordinal)}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysoperators WHERE name = N'{dba}') EXEC msdb.dbo.sp_delete_operator @name = N'{dba}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysoperators WHERE name = N'{ops}') EXEC msdb.dbo.sp_delete_operator @name = N'{ops}';
                """, ct);
        }
    }

    private static async Task ExecuteAsync(IQuerySession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, cancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static async Task<ObjectExplorerSession> OpenExplorerAsync(int port)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }
}
