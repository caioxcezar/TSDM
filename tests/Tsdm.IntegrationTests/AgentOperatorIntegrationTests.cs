using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 Operator Properties on a real msdb: the saved script round-trips through <c>sysoperators</c>
/// and <c>sysnotifications</c>, job notifications are read back, and the Operators folder lists the operator.</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentOperatorIntegrationTests
{
    [Fact]
    public async Task P2013_OperatorDefinitionAndNotificationsPersist()
    {
        var ct = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile("127.0.0.1,15422", "sa") { TrustServerCertificate = true };
        await using var explorer = await ObjectExplorerSession.OpenAsync(profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false), ct);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"tsdm operator {suffix}";
        var renamed = $"tsdm operator '{suffix}'";
        var alert = $"tsdm op alert {suffix}";
        var job = $"tsdm op job {suffix}";
        await using var setup = await explorer.OpenQuerySessionAsync("msdb", ct);
        try
        {
            await ExecuteAsync(setup, $"EXEC msdb.dbo.sp_add_alert @name = N'{alert}', @severity = 18;", ct);
            var created = new AgentOperatorDefinition
            {
                Name = name,
                EmailAddress = "dba@example.invalid",
                PagerDays = AgentPagerDays.Monday | AgentPagerDays.Saturday,
                WeekdayBegin = new(7, 30, 0),
                SaturdayEnd = new(12, 15, 30),
                AlertNotifications = [new(alert, Email: true, Pager: false)]
            };

            var dialog = await explorer.OpenAgentOperatorSessionAsync(ct);
            await using (dialog.Connection)
            {
                Assert.True(dialog.CanAlter);
                Assert.Contains(alert, await dialog.Connection.LoadAlertNamesAsync(ct));
                await dialog.Connection.ExecuteAsync(AgentOperators.BuildScript(null, created), ct);
                Assert.Equal(created, await dialog.Connection.LoadOperatorAsync(name, ct));

                await ExecuteAsync(setup, $"""
                    EXEC msdb.dbo.sp_add_job @job_name = N'{job}', @notify_level_email = 2, @notify_email_operator_name = N'{name}';
                    """, ct);
                var loaded = await dialog.Connection.LoadOperatorAsync(name, ct);
                Assert.Equal([new AgentOperatorNotification(job, Email: true, Pager: false)], loaded!.JobNotifications);

                var updated = loaded with
                {
                    Name = renamed,
                    Enabled = false,
                    EmailAddress = "",
                    PagerAddress = "pager@example.invalid",
                    AlertNotifications = [new(alert, Email: false, Pager: true)]
                };
                await dialog.Connection.ExecuteAsync(AgentOperators.BuildScript(loaded, updated), ct);
                Assert.Equal(updated, await dialog.Connection.LoadOperatorAsync(renamed, ct));

                var cleared = updated with { AlertNotifications = [] };
                await dialog.Connection.ExecuteAsync(AgentOperators.BuildScript(updated, cleared), ct);
                Assert.Empty((await dialog.Connection.LoadOperatorAsync(renamed, ct))!.AlertNotifications);
            }

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(explorer);
            var agent = ObjectExplorerModel.FindAgentNode(root)!;
            await model.ExpandNodeAsync(agent);
            var folder = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.AgentOperators);
            await model.ExpandNodeAsync(folder);
            Assert.Equal(ObjectExplorerNodeKind.DisabledAgentOperator, Assert.Single(folder.Children, child => child.Text == renamed).Kind);
        }
        finally
        {
            var quotedRenamed = renamed.Replace("'", "''", StringComparison.Ordinal);
            await ExecuteAsync(setup, $"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{job}') EXEC msdb.dbo.sp_delete_job @job_name = N'{job}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysalerts WHERE name = N'{alert}') EXEC msdb.dbo.sp_delete_alert @name = N'{alert}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysoperators WHERE name = N'{name}') EXEC msdb.dbo.sp_delete_operator @name = N'{name}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysoperators WHERE name = N'{quotedRenamed}') EXEC msdb.dbo.sp_delete_operator @name = N'{quotedRenamed}';
                """, ct);
        }
    }

    private static async Task ExecuteAsync(IQuerySession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, cancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }
}
