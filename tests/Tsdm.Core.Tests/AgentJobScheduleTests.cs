using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 Job Properties ▸ Schedules: schedule encoding, summary text and the scripts OK runs (issue #225).</summary>
public sealed class AgentJobScheduleTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);
    private static readonly AgentJobDefaults Defaults = new("sa", ["[Uncategorized (Local)]"], ["master"], []);
    private static readonly Localizer Language = new(CultureInfo.GetCultureInfo("en"));

    private static AgentJobScheduleRecord Weekly(int id = 7, string name = "Weekly", int jobs = 1) =>
        new(id, name, true, 8, 2, 1, 0, 0, 1, 20261116, 99991231, 20000, 235959, jobs);

    private static AgentJobRecord Job(params AgentJobScheduleRecord[] schedules) => new(
        Guid.Parse("00000000-0000-0000-0000-0000000000aa"), "Job", true, "", "[Uncategorized (Local)]", "sa", 1, 2, 0, 0, 0,
        "", "", null, null, null,
        [new(1, "One", "TSQL", "SELECT 1;", "master", "", "", AgentJobStepAction.GoToNextStep, 0,
            AgentJobStepAction.QuitWithFailure, 0, 0, 0, "", AgentJobStepFlags.None)],
        schedules);

    private static AgentScheduleDefinition WeeklyMondayAtTwo()
    {
        var definition = AgentScheduleDefinition.CreateDefault(Monday);
        definition.Name = "Weekly Monday";
        definition.StartTime = new TimeSpan(2, 0, 0);
        return definition;
    }

    [Fact]
    public void P2013_3_WeeklyMondayAtTwoEncodesAndDescribesTheRecurrence()
    {
        var definition = WeeklyMondayAtTwo();
        Assert.Equal(AgentScheduleDays.Monday, definition.WeekDays);
        Assert.Null(definition.Validate());
        var record = definition.ToRecord();
        Assert.Equal(new AgentJobScheduleRecord(0, "Weekly Monday", true, 8, 2, 1, 0, 0, 1, 20261116, 99991231, 20000, 235959),
            record);
        Assert.Equal("Occurs every week on Monday at 02:00:00. Schedule will be used starting on 11/16/2026.",
            AgentScheduleDescription.Describe(Language, record));
    }

    [Theory]
    [InlineData(64, 0, 0, 0, 0, 0, 99991231, 0, 235959, "Start automatically when SQL Server Agent starts.")]
    [InlineData(128, 0, 0, 0, 0, 0, 99991231, 0, 235959, "Start whenever the CPUs become idle.")]
    [InlineData(1, 0, 0, 0, 0, 0, 99991231, 143000, 235959, "Occurs on 11/16/2026 at 14:30:00.")]
    [InlineData(4, 1, 1, 0, 0, 0, 99991231, 0, 235959, "Occurs every day at 00:00:00. Schedule will be used starting on 11/16/2026.")]
    [InlineData(4, 3, 8, 2, 0, 0, 20271231, 10000, 200000,
        "Occurs every 3 day(s) every 2 hour(s) between 01:00:00 and 20:00:00. Schedule will be used between 11/16/2026 and 12/31/2027.")]
    [InlineData(8, 42, 4, 15, 0, 2, 99991231, 0, 235959,
        "Occurs every 2 week(s) on Monday, Wednesday, Friday every 15 minute(s) between 00:00:00 and 23:59:59. Schedule will be used starting on 11/16/2026.")]
    [InlineData(16, 15, 1, 0, 0, 1, 99991231, 30000, 235959,
        "Occurs every month on day 15 of that month at 03:00:00. Schedule will be used starting on 11/16/2026.")]
    [InlineData(16, 1, 2, 30, 0, 3, 99991231, 0, 235959,
        "Occurs every 3 month(s) on day 1 of that month every 30 second(s) between 00:00:00 and 23:59:59. Schedule will be used starting on 11/16/2026.")]
    [InlineData(32, 9, 1, 0, 16, 1, 99991231, 0, 235959,
        "Occurs every month on the last weekday of that month at 00:00:00. Schedule will be used starting on 11/16/2026.")]
    [InlineData(32, 2, 1, 0, 1, 2, 99991231, 0, 235959,
        "Occurs every 2 month(s) on the first Monday of that month at 00:00:00. Schedule will be used starting on 11/16/2026.")]
    public void P2013_ScheduleTypesRoundTripAndDescribeTheirRecurrence(int type, int interval, int subdayType, int subdayInterval,
        int relative, int factor, int endDate, int startTime, int endTime, string summary)
    {
        var stored = new AgentJobScheduleRecord(3, "S", true, type, interval, subdayType, subdayInterval, relative, factor,
            20261116, endDate, startTime, endTime);
        Assert.Equal(summary, AgentScheduleDescription.Describe(Language, stored));
        var definition = AgentScheduleDefinition.FromRecord(stored, Monday);
        Assert.Null(definition.Validate());
        Assert.Equal(stored, definition.ToRecord(3));
    }

    [Fact]
    public void P2013_ScheduleValidationNamesTheProblem()
    {
        var definition = AgentScheduleDefinition.CreateDefault(Monday);
        Assert.Equal("AgentScheduleNameRequired", definition.Validate());
        definition.Name = "S";
        definition.WeekDays = AgentScheduleDays.None;
        Assert.Equal("AgentScheduleWeekDayRequired", definition.Validate());
        definition.Frequency = AgentScheduleFrequency.Daily;
        definition.EndDate = Monday.AddDays(-1);
        Assert.Equal("AgentScheduleEndBeforeStart", definition.Validate());
        definition.EndDate = null;
        definition.SubdayUnit = AgentScheduleSubdayUnit.Hours;
        definition.StartTime = new TimeSpan(8, 0, 0);
        definition.EndTime = new TimeSpan(8, 0, 0);
        Assert.Equal("AgentScheduleEndTimeBeforeStart", definition.Validate());
        // A one-time schedule ignores the recurring fields.
        definition.Type = AgentScheduleType.OneTime;
        Assert.Null(definition.Validate());
    }

    [Fact]
    public void P2013_3_NewJobCreatesAndAttachesANewScheduleAndAttachesAPickedOne()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, null);
        model.Name = "Nightly";
        model.AddStep(new AgentJobStepDefinition { Name = "One", Command = "SELECT 1;" }, null);
        model.AddSchedule(WeeklyMondayAtTwo().ToRecord());
        model.PickSchedule(Weekly(id: 9, name: "Shared", jobs: 2));
        var script = model.BuildScript();
        Assert.Contains("DECLARE @scheduleId int;\nEXEC msdb.dbo.sp_add_schedule @schedule_name = N'Weekly Monday',\n    @enabled = 1,\n" +
            "    @freq_type = 8,\n    @freq_interval = 2,", script, StringComparison.Ordinal);
        Assert.Contains("@active_start_time = 20000,", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_attach_schedule @job_id = @jobId,\n    @schedule_id = @scheduleId;", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_attach_schedule @job_id = @jobId,\n    @schedule_id = 9;", script, StringComparison.Ordinal);
        Assert.DoesNotContain("@schedule_name = N'Shared'", script, StringComparison.Ordinal);

        // Script Job as still writes a fresh copy of every schedule.
        var copy = model.BuildCreateScript();
        Assert.Contains("@schedule_name = N'Shared'", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("@schedule_id = 9", copy, StringComparison.Ordinal);
    }

    [Fact]
    public void P2013_5_RemoveDetachesWithDeleteUnusedScheduleAndForgetsUnsavedOnes()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, Job(Weekly(), Weekly(id: 8, name: "Shared", jobs: 2)));
        Assert.False(model.HasChanges);
        model.RemoveSchedule(model.Schedules[0]);
        model.RemoveSchedule(model.Schedules[0]);
        var added = model.AddSchedule(WeeklyMondayAtTwo().ToRecord());
        model.RemoveSchedule(added);
        Assert.Empty(model.Schedules);
        var script = model.BuildScript();
        Assert.Contains("EXEC msdb.dbo.sp_detach_schedule @job_id = N'00000000-0000-0000-0000-0000000000aa',\n    @schedule_id = 7,\n" +
            "    @delete_unused_schedule = 1;", script, StringComparison.Ordinal);
        Assert.Contains("@schedule_id = 8,\n    @delete_unused_schedule = 1;", script, StringComparison.Ordinal);
        Assert.DoesNotContain("sp_add_schedule", script, StringComparison.Ordinal);

        // Picking a removed schedule again keeps it attached: nothing to do for it.
        model.PickSchedule(Weekly());
        Assert.DoesNotContain("@schedule_id = 7", model.BuildScript(), StringComparison.Ordinal);
        Assert.Same(model.Schedules[0], model.PickSchedule(Weekly()));
    }

    [Fact]
    public void P2013_EditUpdatesOnlyTheChangedScheduleFields()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, Job(Weekly()));
        var entry = model.Schedules[0];

        // Opening and accepting the dialog unchanged writes nothing.
        model.EditSchedule(entry, AgentScheduleDefinition.FromRecord(entry.Schedule, Monday).ToRecord());
        Assert.False(model.HasChanges);

        var definition = AgentScheduleDefinition.FromRecord(entry.Schedule, Monday);
        definition.Name = "Weekly (Tue)";
        definition.WeekDays = AgentScheduleDays.Tuesday;
        definition.Enabled = false;
        model.EditSchedule(entry, definition.ToRecord());
        Assert.Equal(7, entry.Schedule.Id);
        var script = model.BuildScript();
        Assert.Contains("EXEC msdb.dbo.sp_update_schedule @schedule_id = 7,\n    @new_name = N'Weekly (Tue)',\n    @enabled = 0,\n" +
            "    @freq_interval = 4;", script, StringComparison.Ordinal);
        Assert.DoesNotContain("sp_attach_schedule", script, StringComparison.Ordinal);
    }

    [Fact]
    public void P2013_EditingAStoredScheduleKeepsFieldsItsTypeIgnores()
    {
        // msdb keeps whatever another tool wrote in unused fields; an unedited field is not rewritten.
        var stored = new AgentJobScheduleRecord(5, "Once", true, 1, 1, 1, 0, 0, 1, 20261116, 99991231, 20000, 235959);
        var model = new AgentJobModel();
        model.Load(Defaults, Job(stored));
        var definition = AgentScheduleDefinition.FromRecord(stored, Monday);
        model.EditSchedule(model.Schedules[0], definition.ToRecord());
        Assert.False(model.HasChanges);
        definition.OneTimeTime = new TimeSpan(3, 0, 0);
        model.EditSchedule(model.Schedules[0], definition.ToRecord());
        Assert.Contains("EXEC msdb.dbo.sp_update_schedule @schedule_id = 5,\n    @active_start_time = 30000;", model.BuildScript(),
            StringComparison.Ordinal);
    }
}
