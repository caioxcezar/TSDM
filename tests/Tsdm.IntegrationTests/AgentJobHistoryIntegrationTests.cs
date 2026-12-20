using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 job history for the Log File Viewer against sql2022 (SQL Agent enabled; issue #186).</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentJobHistoryIntegrationTests
{
    private const int AgentPort = 15422;

    [Fact]
    public async Task P2013_8_HistoryGroupsTheRunWithItsSteps()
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
        var job = $"tsdm_p36_{Guid.NewGuid():N}"[..24];
        try
        {
            await ExecuteAsync(admin, $"""
                EXEC msdb.dbo.sp_add_job @job_name = N'{job}';
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{job}', @step_name = N'Fails', @subsystem = N'TSQL',
                     @command = N'RAISERROR(N''tsdm history check'', 16, 1);', @on_fail_action = 3;
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{job}', @step_name = N'Works', @subsystem = N'TSQL', @command = N'SELECT 1;';
                EXEC msdb.dbo.sp_add_jobserver @job_name = N'{job}';
                EXEC msdb.dbo.sp_start_job @job_name = N'{job}';
                """, token);

            IReadOnlyList<AgentJobHistoryEntry> rows = [];
            for (var attempt = 0; attempt < 120 && !rows.Any(row => row.IsJobOutcome); attempt++)
            {
                await Task.Delay(500, token);
                rows = await explorer.LoadAgentJobHistoryAsync([job], token);
            }

            var run = Assert.Single(AgentJobHistory.GroupRuns(rows));
            Assert.Equal((job, 0, 1), (run.Outcome.JobName, run.Outcome.StepId, run.Outcome.RunStatus));
            Assert.Equal(["Works", "Fails"], run.Steps.Select(step => step.StepName));
            var failed = run.Steps[1];
            Assert.Equal((1, 0, 16, 50000), (failed.StepId, failed.RunStatus, failed.SqlSeverity, failed.SqlMessageId));
            Assert.Contains("tsdm history check", failed.Message, StringComparison.Ordinal);
            Assert.False(string.IsNullOrEmpty(run.Outcome.Server));
            Assert.True(run.Outcome.RunAt > DateTime.Now.AddHours(-1) || run.Outcome.RunAt > DateTime.UtcNow.AddHours(-1));
            Assert.Empty(await explorer.LoadAgentJobHistoryAsync([], token));
        }
        finally
        {
            await ExecuteAsync(admin, $"IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{job}') EXEC msdb.dbo.sp_delete_job @job_name = N'{job}';", token);
        }
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
    }
}
