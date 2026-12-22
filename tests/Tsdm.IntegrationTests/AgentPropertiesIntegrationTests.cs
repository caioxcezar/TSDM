using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 SQL Server Agent Properties and Agent error logs on the SQL Server 2022 fixture (issue #227).</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentPropertiesIntegrationTests
{
    [Fact]
    public async Task P2013_AgentPropertiesLoadsSavesAndRestoresSettings()
    {
        var ct = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");

        var profile = new ConnectionProfile("127.0.0.1,15422", "sa") { TrustServerCertificate = true };
        await using var explorer = await ObjectExplorerSession.OpenAsync(profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false), ct);

        var dialog = await explorer.OpenAgentPropertiesSessionAsync(ct);
        await using (dialog.Connection)
        {
            Assert.True(dialog.CanAlter);
            var catalog = await dialog.Connection.LoadCatalogAsync(ct);
            Assert.False(string.IsNullOrWhiteSpace(catalog.ServiceState));

            var original = await dialog.Connection.LoadPropertiesAsync(ct);
            Assert.False(string.IsNullOrWhiteSpace(original.ErrorLogFile));
            Assert.InRange(original.ShutdownTimeoutSeconds, 5, 600);

            // History page one-time purge (sp_purge_jobhistory) executes cleanly on SQL Server for Linux.
            var purge = original with
            {
                RemoveAgentHistory = true,
                RemoveHistoryOlderThan = 9999,
                RemoveHistoryUnit = AgentHistoryRetentionUnit.Days
            };
            var purgeScript = AgentProperties.BuildScript(original, purge, new DateTime(2000, 1, 2, 0, 0, 0));
            Assert.Contains("sp_purge_jobhistory", purgeScript, StringComparison.Ordinal);
            await dialog.Connection.ExecuteAsync(purgeScript, ct);

            // Reloading properties after execution keeps the session healthy.
            var reloaded = await dialog.Connection.LoadPropertiesAsync(ct);
            Assert.Equal(original.ErrorLogFile, reloaded.ErrorLogFile);
            Assert.Equal(original.ShutdownTimeoutSeconds, reloaded.ShutdownTimeoutSeconds);
        }
    }

    [Fact]
    public async Task P2013_AgentErrorLogsFolderListsCurrentReadsEntriesAndRecycles()
    {
        var ct = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");

        var profile = new ConnectionProfile("127.0.0.1,15422", "sa") { TrustServerCertificate = true };
        await using var explorer = await ObjectExplorerSession.OpenAsync(profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false), ct);

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(explorer);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        await model.ExpandNodeAsync(agent);
        var logsFolder = Assert.Single(agent.Children, child => child.FolderKind == ObjectExplorerFolderKind.AgentErrorLogs);
        await model.ExpandNodeAsync(logsFolder);

        Assert.NotEmpty(logsFolder.Children);
        var current = Assert.Single(logsFolder.Children, child => child.ObjectId == 0);
        Assert.Equal(ObjectExplorerNodeKind.AgentErrorLog, current.Kind);
        Assert.Equal("Current", current.Text);

        var entries = await explorer.ReadAgentErrorLogAsync(0, ct);
        Assert.NotEmpty(entries);
        Assert.All(entries, entry =>
        {
            Assert.NotEqual(DateTime.MinValue, entry.LogDate);
            Assert.InRange(entry.ErrorLevel, 1, 3);
            Assert.False(string.IsNullOrWhiteSpace(entry.Text));
        });

        await explorer.RecycleAgentErrorLogAsync(ct);
        // The procedure only notifies the Agent service, which renames the log files after the call returns.
        var archives = await Polling.ReadUntilAsync(() => explorer.LoadAgentErrorLogArchivesAsync(ct),
            numbers => numbers.Contains(0) && numbers.Contains(1), ct);
        Assert.Contains(0, archives);
        Assert.Contains(1, archives);
    }
}
