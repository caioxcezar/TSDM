using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 Agent node and job start/stop against the f01 fixtures: sql2022 runs with
/// <c>MSSQL_AGENT_ENABLED=true</c>, sql2017 has Agent XPs off.</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentJobIntegrationTests
{
    private const int AgentPort = 15422;
    private const int NoAgentPort = 15417;

    [Fact]
    public async Task P2013_1_AgentXpsDisabledServerShowsDisabledNodeText()
    {
        await using var session = await OpenAsync(NoAgentPort);

        Assert.False(session.Facts.AgentXpsEnabled);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        Assert.Equal("SQL Server Agent (Agent XPs disabled)", agent.Text);
        Assert.Equal(ObjectExplorerNodeKind.StoppedAgent, agent.Kind);
    }

    [Fact]
    public async Task P2013_1_AgentServerShowsSqlServerAgentWithDocumentedChildren()
    {
        await WaitForAgentAsync();
        await using var session = await OpenAsync(AgentPort);

        Assert.True(session.Facts.AgentXpsEnabled);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        Assert.Equal("SQL Server Agent", agent.Text);
        await model.ExpandNodeAsync(agent);
        Assert.Equal(["Jobs", "Job Activity Monitor", "Alerts", "Operators", "Proxies", "Error Logs"],
            agent.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task P2013_6_7_DisabledTwoStepJobStartsAtTheChosenStepAndRunsToCompletion()
    {
        var token = TestContext.Current.CancellationToken;
        await WaitForAgentAsync();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var jobName = $"tsdm_p33_{suffix}";
        var table = $"tempdb.dbo.tsdm_p33_{suffix}";
        await using var admin = await OpenSqlAsync(AgentPort);
        try
        {
            await ExecuteAsync(admin, $"""
                CREATE TABLE {table} (step int NOT NULL);
                EXEC msdb.dbo.sp_add_job @job_name = N'{jobName}', @enabled = 1;
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{jobName}', @step_name = N'First',
                     @subsystem = N'TSQL', @command = N'INSERT INTO {table} VALUES (1);', @on_success_action = 3;
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{jobName}', @step_name = N'Second',
                     @subsystem = N'TSQL', @command = N'WAITFOR DELAY ''00:00:02''; INSERT INTO {table} VALUES (2);';
                EXEC msdb.dbo.sp_add_jobserver @job_name = N'{jobName}';
                """);

            await using var session = await OpenAsync(AgentPort);
            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var agent = ObjectExplorerModel.FindAgentNode(root)!;
            await model.ExpandNodeAsync(agent);
            var jobs = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Jobs);
            await model.ExpandNodeAsync(jobs);
            var job = Assert.Single(jobs.Children, child => child.Text == jobName);
            Assert.Equal(ObjectExplorerNodeKind.AgentJob, job.Kind);

            // P2-013 #6: Disable keeps the job startable.
            Assert.True(await model.SetAgentJobEnabledAsync(job, enabled: false, token));
            job = Assert.Single(jobs.Children, child => child.Text == jobName);
            Assert.Equal(ObjectExplorerNodeKind.DisabledAgentJob, job.Kind);
            Assert.True(Assert.Single(ObjectExplorerContextMenuBuilder.Build(job),
                item => item.Name == "ObjectExplorerStartAgentJob").IsEnabled);

            // P2-013 #7: a two-step job offers both steps; starting at step 2 runs until completion.
            var steps = await session.LoadAgentJobStepsAsync(jobName, token);
            Assert.Equal(["1: First", "2: Second"], steps.Select(step => step.DisplayText));
            var reports = new List<(int, AgentJobActionStatus)>();
            var outcome = await AgentJobStartWorkflow.RunAsync(session, jobName, steps[1].Name,
                (index, status, _) => { lock (reports) reports.Add((index, status)); },
                TimeSpan.FromMilliseconds(250), token).WaitAsync(TimeSpan.FromMinutes(2), token);

            Assert.Equal(AgentJobRunOutcome.Succeeded, outcome);
            Assert.Contains((1, AgentJobActionStatus.InProgress), reports);
            Assert.Equal((1, AgentJobActionStatus.Success), reports[^1]);
            Assert.Equal([2], await ReadStepsAsync(admin, table));
        }
        finally
        {
            await ExecuteAsync(admin, $"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{jobName}')
                    EXEC msdb.dbo.sp_delete_job @job_name = N'{jobName}';
                DROP TABLE IF EXISTS {table};
                """);
        }
    }

    [Fact]
    public async Task P2013_StopJobStopsARunningJob()
    {
        var token = TestContext.Current.CancellationToken;
        await WaitForAgentAsync();
        var jobName = $"tsdm_p33_stop_{Guid.NewGuid():N}"[..28];
        await using var admin = await OpenSqlAsync(AgentPort);
        try
        {
            await ExecuteAsync(admin, $"""
                EXEC msdb.dbo.sp_add_job @job_name = N'{jobName}';
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{jobName}', @step_name = N'Wait',
                     @subsystem = N'TSQL', @command = N'WAITFOR DELAY ''00:05:00'';';
                EXEC msdb.dbo.sp_add_jobserver @job_name = N'{jobName}';
                """);
            await using var session = await OpenAsync(AgentPort);
            await session.StartAgentJobAsync(jobName, null, token);
            await WaitUntilAsync(async () => (await session.ReadAgentJobActivityAsync(jobName, token))?.StartExecution != null);

            await session.StopAgentJobAsync(jobName, token);
            await WaitUntilAsync(async () => ObjectExplorerAgent.Evaluate(await session.ReadAgentJobActivityAsync(jobName, token))
                is AgentJobRunOutcome.Canceled);
        }
        finally
        {
            await ExecuteAsync(admin, $"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{jobName}')
                    EXEC msdb.dbo.sp_delete_job @job_name = N'{jobName}';
                """);
        }
    }

    private static string Password()
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return password!;
    }

    private static ConnectionProfile Profile(int port) =>
        new(FormattableString.Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true };

    private static async Task<ObjectExplorerSession> OpenAsync(int port)
    {
        var password = Password();
        var profile = Profile(port);
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    private static Task<SqlConnection> OpenSqlAsync(int port) =>
        SqlConnections.OpenAsync(Profile(port), Password(), TestContext.Current.CancellationToken, pooled: false);

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<List<int>> ReadStepsAsync(SqlConnection connection, string table)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT step FROM {table} ORDER BY step;";
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var steps = new List<int>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            steps.Add(reader.GetInt32(0));
        return steps;
    }

    /// <summary>The Agent service starts after the engine; wait until it reports running.</summary>
    private static async Task WaitForAgentAsync()
    {
        await using var connection = await OpenSqlAsync(AgentPort);
        await WaitUntilAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT COUNT(*) FROM sys.dm_server_services
                WHERE servicename LIKE N'SQL Server Agent%' AND status_desc = N'Running';
                """;
            return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture) > 0;
        });
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the Agent fixture.");
            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
