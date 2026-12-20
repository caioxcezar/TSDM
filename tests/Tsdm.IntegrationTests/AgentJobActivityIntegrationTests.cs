using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 Job Activity Monitor rows against sql2022 (SQL Agent enabled; issue #187).</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentJobActivityIntegrationTests
{
    private const int AgentPort = 15422;

    [Fact]
    public async Task P2013_9_JobActivityListsEveryJobWithTheDocumentedColumns()
    {
        var token = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{AgentPort}"), "sa") { TrustServerCertificate = true };
        await using var explorer = await ObjectExplorerSession.OpenAsync(
            profile,
            ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: true),
            ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: false),
            token);
        await using var admin = await SqlConnections.OpenAsync(profile, password!, token, pooled: false);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var ready = $"tsdm_p37_ready_{suffix}";
        var bare = $"tsdm_p37_bare_{suffix}";
        try
        {
            await ExecuteAsync(admin, $"""
                EXEC msdb.dbo.sp_add_job @job_name = N'{ready}', @category_name = N'Database Maintenance';
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{ready}', @step_name = N'One', @subsystem = N'TSQL', @command = N'SELECT 1;';
                EXEC msdb.dbo.sp_add_jobschedule @job_name = N'{ready}', @name = N'{ready}_daily', @freq_type = 4,
                     @freq_interval = 1, @active_start_time = 230000;
                EXEC msdb.dbo.sp_add_jobserver @job_name = N'{ready}';
                EXEC msdb.dbo.sp_add_job @job_name = N'{bare}', @enabled = 0;
                """, token);

            var rows = await explorer.LoadAgentJobActivityAsync(token);
            var readyRow = Assert.Single(rows, row => row.Name == ready);
            Assert.True(readyRow.Enabled);
            Assert.Equal(4, readyRow.Status);
            Assert.Equal(5, readyRow.LastRunOutcome);
            Assert.Null(readyRow.LastRun);
            Assert.NotNull(readyRow.NextRun);
            Assert.Equal(new TimeSpan(23, 0, 0), readyRow.NextRun!.Value.TimeOfDay);
            Assert.Equal("Database Maintenance", readyRow.Category);
            Assert.True(readyRow.Runnable);
            Assert.True(readyRow.Scheduled);

            var bareRow = Assert.Single(rows, row => row.Name == bare);
            Assert.Equal((false, false, false, null), (bareRow.Enabled, bareRow.Runnable, bareRow.Scheduled, bareRow.NextRun));
            Assert.Equal("[Uncategorized (Local)]", bareRow.Category);
        }
        finally
        {
            await ExecuteAsync(admin, $"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{ready}') EXEC msdb.dbo.sp_delete_job @job_name = N'{ready}', @delete_unused_schedule = 1;
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{bare}') EXEC msdb.dbo.sp_delete_job @job_name = N'{bare}';
                """, token);
        }
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
    }
}
