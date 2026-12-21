using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-013 Job Properties scripts against sql2022 (SQL Agent enabled; issues #185, #225).</summary>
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
                Schedules = recreated.Schedules,
                Alerts = recreated.Alerts
            }, recreated);
            Assert.Equal(original.Steps, recreated.Steps);
            Assert.Equal(original.Schedules.Select(schedule => schedule with { Id = 0 }),
                recreated.Schedules.Select(schedule => schedule with { Id = 0 }));
            Assert.Equal(original.Alerts ?? [], recreated.Alerts ?? []);
        }
        finally
        {
            await session.ExecuteAsync($"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{jobName}') EXEC msdb.dbo.sp_delete_job @job_name = N'{jobName}', @delete_unused_schedule = 1;
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysschedules WHERE name = N'{scheduleName}') EXEC msdb.dbo.sp_delete_schedule @schedule_name = N'{scheduleName}', @force_delete = 1;
                """, token);
        }
    }
    private static async Task DeleteJobsAndSchedulesAsync(IAgentJobSession session, string prefix, CancellationToken token) =>
        await session.ExecuteAsync($"""
            DECLARE @name sysname;
            WHILE EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name LIKE N'{prefix}%')
            BEGIN
                SELECT TOP (1) @name = name FROM msdb.dbo.sysjobs WHERE name LIKE N'{prefix}%';
                EXEC msdb.dbo.sp_delete_job @job_name = @name, @delete_unused_schedule = 0;
            END;
            DECLARE @id int;
            WHILE EXISTS (SELECT 1 FROM msdb.dbo.sysschedules WHERE name LIKE N'{prefix}%')
            BEGIN
                SELECT TOP (1) @id = schedule_id FROM msdb.dbo.sysschedules WHERE name LIKE N'{prefix}%';
                EXEC msdb.dbo.sp_delete_schedule @schedule_id = @id, @force_delete = 1;
            END;
            """, token);

    private static async Task<bool> ScheduleExistsAsync(IAgentJobSession session, int id, CancellationToken token) =>
        (await session.LoadOwnerSchedulesAsync("sa", token)).Any(schedule => schedule.Id == id);

    [Fact]
    public async Task P2013_3_NewJobWithWeeklyMondayScheduleStoresTheJobAndDescribesTheRecurrence()
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await OpenAsync();
        var task = await explorer.OpenAgentJobSessionAsync(token);
        await using var session = task.Connection;
        var prefix = $"tsdm_p35a_{Guid.NewGuid():N}"[..20];
        try
        {
            var defaults = await session.LoadDefaultsAsync(token);
            var model = new AgentJobModel();
            model.Load(defaults, null);
            model.Name = prefix + "_job";
            model.AddStep(Step("Backup", "SELECT 1;"), null);
            var schedule = AgentScheduleDefinition.CreateDefault(new DateOnly(2026, 11, 16));
            schedule.Name = prefix + "_weekly";
            schedule.StartTime = new TimeSpan(2, 0, 0);
            Assert.Equal(AgentScheduleDays.Monday, schedule.WeekDays);
            model.AddSchedule(schedule.ToRecord());
            await session.ExecuteAsync(model.BuildScript(), token);

            var job = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_job", token));
            Assert.Equal(["Backup"], job.Steps.Select(step => step.Name));
            var stored = Assert.Single(job.Schedules);
            Assert.Equal((prefix + "_weekly", true, 8, 2, 1, 1, 20261116, 99991231, 20000, 1),
                (stored.Name, stored.Enabled, stored.FreqType, stored.FreqInterval, stored.FreqSubdayType,
                    stored.FreqRecurrenceFactor, stored.ActiveStartDate, stored.ActiveEndDate, stored.ActiveStartTime, stored.JobCount));
            var language = new Localizer(System.Globalization.CultureInfo.GetCultureInfo("en"));
            Assert.Equal("Occurs every week on Monday at 02:00:00. Schedule will be used starting on 11/16/2026.",
                AgentScheduleDescription.Describe(language, stored));

            // Edit... changes the days and time in place: the schedule keeps its id.
            model = new AgentJobModel();
            model.Load(defaults, job);
            var edited = AgentScheduleDefinition.FromRecord(stored, new DateOnly(2026, 11, 16));
            edited.WeekDays = AgentScheduleDays.Monday | AgentScheduleDays.Thursday;
            edited.StartTime = new TimeSpan(3, 30, 0);
            model.EditSchedule(model.Schedules[0], edited.ToRecord());
            await session.ExecuteAsync(model.BuildScript(), token);
            var updated = Assert.Single(Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_job", token)).Schedules);
            Assert.Equal((stored.Id, 18, 33000), (updated.Id, updated.FreqInterval, updated.ActiveStartTime));
            Assert.Equal("Occurs every week on Monday, Thursday at 03:30:00. Schedule will be used starting on 11/16/2026.",
                AgentScheduleDescription.Describe(language, updated));
        }
        finally
        {
            await DeleteJobsAndSchedulesAsync(session, prefix, token);
        }
    }

    [Fact]
    public async Task P2013_5_RemoveDetachesASharedScheduleAndDeletesAnUnsharedOne()
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await OpenAsync();
        var task = await explorer.OpenAgentJobSessionAsync(token);
        await using var session = task.Connection;
        var prefix = $"tsdm_p35r_{Guid.NewGuid():N}"[..20];
        try
        {
            var defaults = await session.LoadDefaultsAsync(token);
            var shared = AgentScheduleDefinition.CreateDefault(new DateOnly(2026, 11, 16));
            shared.Name = prefix + "_shared";
            var own = AgentScheduleDefinition.CreateDefault(new DateOnly(2026, 11, 16));
            own.Name = prefix + "_own";
            own.Frequency = AgentScheduleFrequency.Daily;

            // First job: creates both schedules.
            var first = new AgentJobModel();
            first.Load(defaults, null);
            first.Name = prefix + "_a";
            first.AddStep(Step("One", "SELECT 1;"), null);
            first.AddSchedule(shared.ToRecord());
            first.AddSchedule(own.ToRecord());
            await session.ExecuteAsync(first.BuildScript(), token);
            var a = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_a", token));
            var sharedId = a.Schedules.Single(schedule => schedule.Name == shared.Name).Id;
            var ownId = a.Schedules.Single(schedule => schedule.Name == own.Name).Id;

            // Second job: Pick... lists the owner's schedules and attaches the shared one by id.
            var second = new AgentJobModel();
            second.Load(defaults, null);
            second.Name = prefix + "_b";
            second.AddStep(Step("One", "SELECT 1;"), null);
            var picked = (await session.LoadOwnerSchedulesAsync("sa", token)).Single(schedule => schedule.Id == sharedId);
            Assert.Equal(1, picked.JobCount);
            second.PickSchedule(picked);
            await session.ExecuteAsync(second.BuildScript(), token);
            Assert.Equal(sharedId, Assert.Single(Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_b", token)).Schedules).Id);
            Assert.Equal(2, (await session.LoadOwnerSchedulesAsync("sa", token)).Single(schedule => schedule.Id == sharedId).JobCount);

            // Remove both from the first job: the shared one stays for the second job, the unshared one is deleted.
            var edit = new AgentJobModel();
            edit.Load(defaults, Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_a", token)));
            foreach (var entry in edit.Schedules.ToList())
                edit.RemoveSchedule(entry);
            await session.ExecuteAsync(edit.BuildScript(), token);
            Assert.Empty(Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_a", token)).Schedules);
            Assert.True(await ScheduleExistsAsync(session, sharedId, token));
            Assert.False(await ScheduleExistsAsync(session, ownId, token));
            var b = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_b", token));
            Assert.Equal((sharedId, 1), (Assert.Single(b.Schedules).Id, b.Schedules[0].JobCount));

            // Removing it from its last job deletes it too.
            edit = new AgentJobModel();
            edit.Load(defaults, b);
            edit.RemoveSchedule(edit.Schedules[0]);
            await session.ExecuteAsync(edit.BuildScript(), token);
            Assert.False(await ScheduleExistsAsync(session, sharedId, token));
        }
        finally
        {
            await DeleteJobsAndSchedulesAsync(session, prefix, token);
        }
    }

    [Theory]
    [InlineData(AgentScheduleType.AgentStart, AgentScheduleFrequency.Weekly, false)]
    [InlineData(AgentScheduleType.Idle, AgentScheduleFrequency.Weekly, false)]
    [InlineData(AgentScheduleType.OneTime, AgentScheduleFrequency.Weekly, false)]
    [InlineData(AgentScheduleType.Recurring, AgentScheduleFrequency.Daily, true)]
    [InlineData(AgentScheduleType.Recurring, AgentScheduleFrequency.Monthly, false)]
    [InlineData(AgentScheduleType.Recurring, AgentScheduleFrequency.Monthly, true)]
    public async Task P2013_EveryScheduleTypeIsAcceptedAndReadsBackUnchanged(AgentScheduleType type, AgentScheduleFrequency frequency,
        bool variant)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await OpenAsync();
        var task = await explorer.OpenAgentJobSessionAsync(token);
        await using var session = task.Connection;
        var prefix = $"tsdm_p35t_{Guid.NewGuid():N}"[..20];
        try
        {
            // A future start: Agent disables a one-time schedule whose time has passed.
            var schedule = AgentScheduleDefinition.CreateDefault(new DateOnly(2040, 1, 2));
            schedule.Name = prefix + "_s";
            schedule.Type = type;
            schedule.Frequency = frequency;
            schedule.OneTimeTime = new TimeSpan(4, 5, 6);
            schedule.MonthlyRelative = variant;
            schedule.RelativeOrdinal = AgentScheduleOrdinal.Last;
            schedule.RelativeDay = AgentScheduleRelativeDay.WeekendDay;
            schedule.MonthDay = 28;
            if (variant)
            {
                schedule.SubdayUnit = AgentScheduleSubdayUnit.Seconds;
                schedule.SubdayInterval = 30;
                schedule.StartTime = new TimeSpan(1, 0, 0);
                schedule.EndTime = new TimeSpan(22, 0, 0);
                schedule.EndDate = new DateOnly(2041, 1, 31);
            }
            var model = new AgentJobModel();
            model.Load(await session.LoadDefaultsAsync(token), null);
            model.Name = prefix + "_job";
            model.AddStep(Step("One", "SELECT 1;"), null);
            model.AddSchedule(schedule.ToRecord());
            await session.ExecuteAsync(model.BuildScript(), token);
            var stored = Assert.Single(Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(prefix + "_job", token)).Schedules);
            Assert.Equal(schedule.ToRecord(stored.Id, jobCount: 1), stored);
        }
        finally
        {
            await DeleteJobsAndSchedulesAsync(session, prefix, token);
        }
    }

    [Fact]
    public async Task P2013_P54_AlertsAndNotificationsRoundTripOnSqlServer()
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await OpenAsync();
        var task = await explorer.OpenAgentJobSessionAsync(token);
        await using var session = task.Connection;
        var prefix = $"tsdm_p54_{Guid.NewGuid():N}"[..18];
        var op1 = prefix + "_op1";
        var op2 = prefix + "_op2";
        var jobName = prefix + "_job";
        var renamedJob = prefix + "_job2";
        var alert1 = prefix + "_al1";
        var alert2 = prefix + "_al2";
        try
        {
            await session.ExecuteAsync($"""
                EXEC msdb.dbo.sp_add_operator @name = N'{op1}', @enabled = 1, @email_address = N'op1@example.test';
                EXEC msdb.dbo.sp_add_operator @name = N'{op2}', @enabled = 1, @pager_address = N'op2@example.test';
                """, token);

            var defaults = await session.LoadDefaultsAsync(token);
            Assert.True(defaults.CanAlterAlerts);
            Assert.Contains(op1, defaults.Operators ?? []);
            Assert.Contains(op2, defaults.Operators ?? []);

            var catalog = await session.LoadAlertCatalogAsync(token);
            Assert.Contains(op1, catalog.Operators);

            // Create job with notifications and one attached alert with operator notification.
            var model = new AgentJobModel();
            model.Load(defaults, null);
            model.Name = jobName;
            model.AddStep(Step("One", "SELECT 1;"), null);
            model.NotifyLevelEventLog = 1;
            model.NotifyLevelEmail = 2;
            model.EmailOperator = op1;
            model.NotifyLevelPage = 3;
            model.PageOperator = op2;
            model.DeleteLevel = 2;
            model.AddAlert(new AgentAlertDefinition
            {
                Name = alert1,
                Enabled = true,
                Type = AgentAlertType.Event,
                UseErrorNumber = false,
                Severity = 17,
                Notifications = [new AgentAlertNotification(op1, Email: true, Pager: false)]
            });
            await session.ExecuteAsync(model.BuildScript(), token);

            var created = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(jobName, token));
            Assert.Equal((1, 2, op1, 3, op2, 2),
                (created.NotifyLevelEventLog, created.NotifyLevelEmail, created.EmailOperator,
                    created.NotifyLevelPage, created.PageOperator, created.DeleteLevel));
            var createdAlert = Assert.Single(created.Alerts ?? []);
            Assert.Equal(alert1, createdAlert.Name);
            Assert.Equal(17, createdAlert.Severity);
            var createdNotification = Assert.Single(createdAlert.ActiveNotifications);
            Assert.Equal((op1, true, false), (createdNotification.OperatorName, createdNotification.Email, createdNotification.Pager));

            // Edit: rename job, clear page notification, change email operator, edit alert1, add alert2.
            model = new AgentJobModel();
            model.Load(defaults, created);
            Assert.False(model.HasChanges);
            model.Name = renamedJob;
            model.NotifyLevelEventLog = 0;
            model.EmailOperator = op2;
            model.NotifyLevelPage = 0;
            model.PageOperator = "";
            model.DeleteLevel = 0;
            model.EditAlert(model.Alerts[0], model.Alerts[0].Alert with
            {
                Enabled = false,
                Severity = 18,
                Notifications = [new AgentAlertNotification(op2, Email: false, Pager: true)]
            });
            model.AddAlert(new AgentAlertDefinition
            {
                Name = alert2,
                Enabled = true,
                Type = AgentAlertType.Event,
                UseErrorNumber = false,
                Severity = 19
            });
            await session.ExecuteAsync(model.BuildScript(), token);

            var edited = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(renamedJob, token));
            Assert.Equal((0, 2, op2, 0, "", 0),
                (edited.NotifyLevelEventLog, edited.NotifyLevelEmail, edited.EmailOperator,
                    edited.NotifyLevelPage, edited.PageOperator, edited.DeleteLevel));
            Assert.Equal(2, (edited.Alerts ?? []).Count);
            var editedAlert1 = Assert.Single(edited.Alerts!, alert => alert.Name == alert1);
            Assert.False(editedAlert1.Enabled);
            Assert.Equal(18, editedAlert1.Severity);
            var editedNotification = Assert.Single(editedAlert1.ActiveNotifications);
            Assert.Equal((op2, false, true), (editedNotification.OperatorName, editedNotification.Email, editedNotification.Pager));

            // Remove alert1: dissociates from job without deleting the alert from msdb.dbo.sysalerts.
            model = new AgentJobModel();
            model.Load(defaults, edited);
            model.RemoveAlert(model.Alerts.Single(entry => entry.Alert.Name == alert1));
            await session.ExecuteAsync(model.BuildScript(), token);

            var detached = Assert.IsType<AgentJobRecord>(await session.LoadJobAsync(renamedJob, token));
            Assert.Equal([alert2], (detached.Alerts ?? []).Select(alert => alert.Name));

            // Verify alert1 still exists in sysalerts with empty job_id.
            var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{AgentPort}"), "sa") { TrustServerCertificate = true };
            await using var verifyConn = await SqlConnections.OpenAsync(profile, Password(), token, pooled: false);
            await using var checkCmd = verifyConn.CreateCommand();
            checkCmd.CommandText = "SELECT job_id FROM msdb.dbo.sysalerts WHERE name = @name;";
            checkCmd.Parameters.AddWithValue("@name", alert1);
            Assert.Equal(Guid.Empty, (Guid?)await checkCmd.ExecuteScalarAsync(token));
        }
        finally
        {
            await session.ExecuteAsync($"""
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysalerts WHERE name = N'{alert1}') EXEC msdb.dbo.sp_delete_alert @name = N'{alert1}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysalerts WHERE name = N'{alert2}') EXEC msdb.dbo.sp_delete_alert @name = N'{alert2}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{jobName}') EXEC msdb.dbo.sp_delete_job @job_name = N'{jobName}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysjobs WHERE name = N'{renamedJob}') EXEC msdb.dbo.sp_delete_job @job_name = N'{renamedJob}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysoperators WHERE name = N'{op1}') EXEC msdb.dbo.sp_delete_operator @name = N'{op1}';
                IF EXISTS (SELECT 1 FROM msdb.dbo.sysoperators WHERE name = N'{op2}') EXEC msdb.dbo.sp_delete_operator @name = N'{op2}';
                """, token);
        }
    }
}
