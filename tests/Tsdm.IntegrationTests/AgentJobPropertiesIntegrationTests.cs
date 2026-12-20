using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 Job Properties scripts against sql2022 (SQL Agent enabled; issue #185).</summary>
[Collection(nameof(SqlAgentCollection))]
public class AgentJobPropertiesIntegrationTests
{
    private const int AgentPort = 15422;

    private static string Password()
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return password!;
    }

    private static Task<ObjectExplorerSession> OpenAsync()
    {
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{AgentPort}"), "sa") { TrustServerCertificate = true };
        var password = Password();
        return ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    private static AgentJobStepDefinition Step(string name, string command) =>
        new() { Name = name, Command = command, DatabaseName = "tempdb" };

    [Fact]
    public async Task P2013_2_4_NewJobThenEditStepsKeepsOrderTargetsAndStartStep()
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await OpenAsync();
        var task = await explorer.OpenAgentJobSessionAsync(token);
        await using var session = task.Connection;
        var jobName = $"tsdm_p34_{Guid.NewGuid():N}"[..24];
        try
        {
            // New Job with two steps; the first goes to step 2 on failure.
            var defaults = await session.LoadDefaultsAsync(token);
            Assert.Equal("sa", defaults.Owner);
            Assert.Contains(AgentJobModel.DefaultCategory, defaults.Categories);
            Assert.Contains("tempdb", defaults.Databases);
            var model = new AgentJobModel();
            model.Load(defaults, null);
            model.Name = jobName;
            model.Description = "nightly 'work'";
            var first = Step("Load", "SELECT 1;");
            var cleanup = Step("Cleanup", "SELECT 2;");
            model.AddStep(first, null);
            model.AddStep(cleanup, 0);
            first.OnFailAction = AgentJobStepAction.GoToStep;
            first.OnFailStep = cleanup;
            Assert.Null(model.Validate());
            await session.ExecuteAsync(model.BuildScript(), token);

            var created = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(jobName, token));
            Assert.Equal(("nightly 'work'", "sa", AgentJobModel.DefaultCategory, true, 1),
                (created.Description, created.Owner, created.Category, created.Enabled, created.StartStepId));
            Assert.Equal(["Load", "Cleanup"], created.Steps.Select(step => step.Name));
            Assert.Equal((AgentJobStepAction.GoToStep, 2), (created.Steps[0].OnFailAction, created.Steps[0].OnFailStepId));
            Assert.Equal("tempdb", created.Steps[0].DatabaseName);

            // Edit: Insert a step above Load, add one below Cleanup, delete nothing, make the new last one the start,
            // change Load's command and disable the job.
            model = new AgentJobModel();
            model.Load(defaults, created);
            Assert.False(model.HasChanges);
            var prepare = Step("Prepare", "SELECT 0;");
            model.InsertStep(prepare, 0);
            var report = Step("Report", "SELECT 3;");
            model.AddStep(report, 2);
            model.Steps[1].Command = "SELECT 10;";
            model.StartStep = prepare;
            model.Enabled = false;
            Assert.True(model.HasChanges);
            await session.ExecuteAsync(model.BuildScript(), token);

            var edited = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(jobName, token));
            Assert.Equal(["Prepare", "Load", "Cleanup", "Report"], edited.Steps.Select(step => step.Name));
            Assert.Equal("SELECT 10;", edited.Steps[1].Command);
            Assert.Equal((AgentJobStepAction.GoToStep, 3), (edited.Steps[1].OnFailAction, edited.Steps[1].OnFailStepId));
            Assert.Equal(1, edited.StartStepId);
            Assert.False(edited.Enabled);

            // Move Report above Load and delete Cleanup: Load's go-to falls back to quit with failure.
            model = new AgentJobModel();
            model.Load(defaults, edited);
            var reportIndex = model.Steps.FindIndex(step => step.Name == "Report");
            model.MoveStep(reportIndex, -2);
            model.DeleteStep(model.Steps.FindIndex(step => step.Name == "Cleanup"));
            model.StartStep = model.Steps.Single(step => step.Name == "Load");
            model.Steps.Single(step => step.Name == "Report").OnSuccessAction = AgentJobStepAction.GoToStep;
            model.Steps.Single(step => step.Name == "Report").OnSuccessStep = model.Steps.Single(step => step.Name == "Prepare");
            await session.ExecuteAsync(model.BuildScript(), token);

            var moved = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(jobName, token));
            Assert.Equal(["Prepare", "Report", "Load"], moved.Steps.Select(step => step.Name));
            Assert.Equal([1, 2, 3], moved.Steps.Select(step => step.Id));
            Assert.Equal((AgentJobStepAction.GoToStep, 1), (moved.Steps[1].OnSuccessAction, moved.Steps[1].OnSuccessStepId));
            Assert.Equal(AgentJobStepAction.QuitWithFailure, moved.Steps[2].OnFailAction);
            Assert.Equal(3, moved.StartStepId);

            // Rename.
            model = new AgentJobModel();
            model.Load(defaults, moved);
            model.Name = jobName + "_r";
            await session.ExecuteAsync(model.BuildScript(), token);
            Assert.NotNull(await session.LoadJobAsync(jobName + "_r", token));
            jobName += "_r";
            Assert.Null(await session.ParseAsync("SELECT 1;", token));
            Assert.NotNull(await session.ParseAsync("SELECT FROM WHERE;", token));
        }
        finally
        {
            await session.ExecuteAsync($"IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{jobName}') EXEC msdb.dbo.sp_delete_job @job_name = N'{jobName}';", token);
        }
    }

    [Fact]
    public async Task P2013_10_ScriptJobAsCreateRecreatesTheJobWithItsSchedule()
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await OpenAsync();
        var task = await explorer.OpenAgentJobSessionAsync(token);
        await using var session = task.Connection;
        var jobName = $"tsdm_p34s_{Guid.NewGuid():N}"[..24];
        var scheduleName = jobName + "_weekly";
        try
        {
            await session.ExecuteAsync($"""
                EXEC msdb.dbo.sp_add_job @job_name = N'{jobName}', @description = N'scripted';
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{jobName}', @step_name = N'One', @subsystem = N'TSQL',
                     @command = N'SELECT 1;', @on_success_action = 3, @retry_attempts = 2, @retry_interval = 5;
                EXEC msdb.dbo.sp_add_jobstep @job_name = N'{jobName}', @step_name = N'Two', @subsystem = N'CmdExec',
                     @command = N'echo two', @on_fail_action = 4, @on_fail_step_id = 1, @flags = 2, @output_file_name = N'/tmp/two.log';
                EXEC msdb.dbo.sp_update_job @job_name = N'{jobName}', @start_step_id = 2;
                EXEC msdb.dbo.sp_add_schedule @schedule_name = N'{scheduleName}', @freq_type = 8, @freq_interval = 2,
                     @freq_recurrence_factor = 1, @active_start_time = 20000;
                EXEC msdb.dbo.sp_attach_schedule @job_name = N'{jobName}', @schedule_name = N'{scheduleName}';
                EXEC msdb.dbo.sp_add_jobserver @job_name = N'{jobName}';
                """, token);
            var original = Assert.IsType<AgentJobRecord>(await explorer.LoadAgentJobAsync(jobName, token));
            var model = new AgentJobModel();
            model.Load(new AgentJobDefaults("sa", [], [], []), original);
            var create = model.BuildCreateScript();
            foreach (var call in new[] { "sp_add_job ", "sp_add_jobstep ", "sp_add_schedule ", "sp_attach_schedule ", "sp_add_jobserver " })
                Assert.Contains("EXEC msdb.dbo." + call, create, StringComparison.Ordinal);

            await session.ExecuteAsync(AgentJobModel.BuildDropScript(jobName), token);
            Assert.Null(await session.LoadJobAsync(jobName, token));
            await session.ExecuteAsync(create, token);

            var recreated = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(jobName, token));
            Assert.Equal(original with
            {
                JobId = recreated.JobId,
                Created = recreated.Created,
                Modified = recreated.Modified,
                Steps = recreated.Steps,
                Schedules = recreated.Schedules
            }, recreated);
            Assert.Equal(original.Steps, recreated.Steps);
            Assert.Equal(original.Schedules.Select(schedule => schedule with { Id = 0 }),
                recreated.Schedules.Select(schedule => schedule with { Id = 0 }));
        }
        finally
        {
            await session.ExecuteAsync($"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{jobName}') EXEC msdb.dbo.sp_delete_job @job_name = N'{jobName}', @delete_unused_schedule = 1;
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysschedules WHERE name = N'{scheduleName}') EXEC msdb.dbo.sp_delete_schedule @schedule_name = N'{scheduleName}', @force_delete = 1;
                """, token);
        }
    }
}
