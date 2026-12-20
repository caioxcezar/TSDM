using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-013 Job Properties ▸ Schedules with the schedule and Pick dialogs (issue #225).</summary>
public partial class AgentJobTests
{
    private static readonly DateOnly ScheduleToday = new(2026, 11, 16);

    private static AgentJobSchedulesPage OpenSchedulesPage(TaskDialogWindow<IAgentJobSession> dialog)
    {
        dialog.SelectPage(2);
        Update(dialog);
        var page = Assert.Single(dialog.GetLogicalDescendantsOfType<AgentJobSchedulesPage>());
        page.Today = () => ScheduleToday;
        return page;
    }

    private static List<string> ScheduleNames(AgentJobSchedulesPage page) =>
        page.List.Items.Cast<AgentJobScheduleEntry>().Select(entry => entry.Schedule.Name).ToList();

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_3_NewJobWithAWeeklyMondaySchedule_ScriptsTheScheduleAndDescribesIt(bool dark)
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            window.Explorer.SelectedNode = folder;
            Execute(view, folder, "ObjectExplorerNewAgentJob");
            var dialog = await WaitForJobDialogAsync(window);
            Find<TextBox>(dialog, "AgentJobName").Text = "Weekly backup";
            dialog.SelectPage(1);
            Update(dialog);
            var steps = Assert.Single(dialog.GetLogicalDescendantsOfType<AgentJobStepsPage>());
            steps.ShowStepDialog = step =>
            {
                step.StepName.Text = "Backup";
                step.Command.Text = "BACKUP DATABASE [Sales] TO DISK = N'/backup/Sales.bak';";
                return Task.FromResult(step.Accept());
            };
            await steps.AddAsync(insert: false);

            var page = OpenSchedulesPage(dialog);
            Assert.Equal(["New...", "Pick...", "Edit...", "Remove"],
                new[] { page.NewButton, page.PickButton, page.EditButton, page.RemoveButton }.Select(button => button.Content));
            Assert.False(page.EditButton.IsEnabled);
            Assert.Empty(ScheduleNames(page));
            AgentScheduleDialog? shown = null;
            page.ShowScheduleDialog = async schedule =>
            {
                shown = schedule;
                Assert.Equal("New Job Schedule", schedule.Title);
                Assert.Equal(["Start automatically when SQL Server Agent starts", "Start whenever the CPUs become idle", "Recurring", "One time"],
                    schedule.ScheduleType.Items.Cast<string>());
                Assert.Equal("Recurring", schedule.ScheduleType.SelectedItem);
                Assert.Equal("Weekly", schedule.Frequency.SelectedItem);
                Assert.True(schedule.WeeklyPanel.IsVisible);
                Assert.False(schedule.DailyPanel.IsVisible);
                Assert.False(schedule.OneTimeDate.IsEnabled);
                Assert.True(schedule.DayCheck(AgentScheduleDays.Monday).IsChecked);
                Assert.True(schedule.OnceChoice.IsChecked);
                Assert.True(schedule.NoEndDateChoice.IsChecked);
                Assert.False(schedule.EndDate.IsEnabled);

                // OK without a name is refused.
                Assert.False(schedule.Accept());
                Assert.Equal("Enter a name for the schedule.", schedule.Validation.Text);

                schedule.ScheduleName.Text = "Monday 2 AM";
                schedule.OnceTime.SelectedTime = new TimeSpan(2, 0, 0);
                Assert.Equal("Occurs every week on Monday at 02:00:00. Schedule will be used starting on 11/16/2026.",
                    schedule.Summary.Text);
                schedule.Width = 700;
                schedule.Height = 760;
                schedule.Show(dialog);
                Update(schedule);
                Capture(schedule, dark ? "P-35-schedule-dark.png" : "P-35-schedule-light.png");
                await Task.Yield();
                return schedule.Accept();
            };
            Click(dialog, "AgentJobScheduleNew");
            await WaitUntilAsync(dialog, () => ScheduleNames(page).Count == 1);
            Assert.NotNull(shown);
            var entry = Assert.IsType<AgentJobScheduleEntry>(page.List.SelectedItem);
            Assert.Equal(("Monday 2 AM", true), (entry.Schedule.Name, entry.Schedule.Enabled));
            Assert.Equal("Occurs every week on Monday at 02:00:00. Schedule will be used starting on 11/16/2026.",
                AgentScheduleDescription.Describe(((DesktopApp)Avalonia.Application.Current!).Language, entry.Schedule));
            Assert.True(page.EditButton.IsEnabled);
            Capture(dialog, dark ? "P-35-schedules-dark.png" : "P-35-schedules-light.png");

            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => jobs.Scripts.Count == 1);
            var script = jobs.Scripts[0];
            Assert.Contains("EXEC msdb.dbo.sp_add_job @job_name = N'Weekly backup'", script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_add_schedule @schedule_name = N'Monday 2 AM',\n    @enabled = 1,\n    @freq_type = 8,\n" +
                "    @freq_interval = 2,\n    @freq_subday_type = 1,", script, StringComparison.Ordinal);
            Assert.Contains("@active_start_date = 20261116,", script, StringComparison.Ordinal);
            Assert.Contains("@active_start_time = 20000,", script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_attach_schedule @job_id = @jobId,\n    @schedule_id = @scheduleId;", script, StringComparison.Ordinal);
            await WaitUntilAsync(window, () => !dialog.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_5_RemoveDetachesTheScheduleAndPickAttachesAnOwnedOne(bool dark)
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        jobs.OwnerSchedules.Add(new(7, "Weekly", true, 8, 2, 1, 0, 0, 1, 20261116, 99991231, 20000, 235959, 1));
        jobs.OwnerSchedules.Add(new(9, "Month end", true, 32, 9, 1, 0, 16, 1, 20261116, 99991231, 230000, 235959, 3));
        try
        {
            var job = Assert.Single(folder.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            Execute(view, job, "ObjectExplorerProperties");
            var dialog = await WaitForJobDialogAsync(window);
            var page = OpenSchedulesPage(dialog);
            Assert.Equal(["Weekly"], ScheduleNames(page));

            page.List.SelectedIndex = 0;
            Click(dialog, "AgentJobScheduleRemove");
            Assert.Empty(ScheduleNames(page));
            Assert.False(page.RemoveButton.IsEnabled);

            AgentPickScheduleDialog? picker = null;
            page.ShowPickDialog = pick =>
            {
                picker = pick;
                Assert.Equal("Pick Schedule for Job", pick.Title);
                // The removed schedule is offered again, with the owner's other schedules.
                Assert.Equal(["Weekly", "Month end"], pick.List.Items.Cast<AgentJobScheduleRecord>().Select(schedule => schedule.Name));
                Assert.False(pick.OkButton.IsEnabled);
                pick.List.SelectedIndex = 1;
                Assert.True(pick.OkButton.IsEnabled);
                Assert.True(pick.PropertiesButton.IsEnabled);
                pick.Show(dialog);
                Update(pick);
                Capture(pick, dark ? "P-35-pick-dark.png" : "P-35-pick-light.png");
                return Task.FromResult(pick.Accept());
            };
            AgentScheduleDialog? properties = null;
            page.ShowScheduleDialog = schedule =>
            {
                properties = schedule;
                return Task.FromResult(false);
            };
            Click(dialog, "AgentJobSchedulePick");
            await WaitUntilAsync(dialog, () => ScheduleNames(page).Count == 1);
            Assert.Equal(["sa"], jobs.OwnerQueries);
            Assert.NotNull(picker);
            Assert.Equal(["Month end"], ScheduleNames(page));

            // Pick ▸ Properties shows the schedule read-only.
            await picker!.ShowSelectedAsync();
            var readOnly = Assert.IsType<AgentScheduleDialog>(properties);
            Assert.Equal("Job Schedule Properties - Month end", readOnly.Title);
            Assert.False(readOnly.OkButton.IsEnabled);
            Assert.False(readOnly.Frequency.IsEnabled);
            Assert.Equal("Monthly", readOnly.Frequency.SelectedItem);
            Assert.True(readOnly.MonthlyRelativeChoice.IsChecked);
            Assert.Equal("last", readOnly.RelativeOrdinal.SelectedItem);
            Assert.Equal("weekday", readOnly.RelativeDay.SelectedItem);
            Assert.Equal("Occurs every month on the last weekday of that month at 23:00:00. Schedule will be used starting on 11/16/2026.",
                readOnly.Summary.Text);

            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => jobs.Scripts.Count == 1);
            var script = jobs.Scripts[0];
            Assert.Contains("EXEC msdb.dbo.sp_detach_schedule @job_id = N'8d4c1f8e-0000-4000-8000-000000000001',\n    @schedule_id = 7,\n" +
                "    @delete_unused_schedule = 1;", script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_attach_schedule @job_id = N'8d4c1f8e-0000-4000-8000-000000000001',\n    @schedule_id = 9;",
                script, StringComparison.Ordinal);
            Assert.DoesNotContain("sp_add_schedule", script, StringComparison.Ordinal);
            Assert.DoesNotContain("sp_delete_jobstep", script, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_ScheduleDialogEditsInPlaceAndEnablesTheFieldsTheTypeUses()
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        try
        {
            var job = Assert.Single(folder.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            Execute(view, job, "ObjectExplorerProperties");
            var dialog = await WaitForJobDialogAsync(window);
            var page = OpenSchedulesPage(dialog);
            page.List.SelectedIndex = 0;
            page.ShowScheduleDialog = schedule =>
            {
                Assert.Equal("Job Schedule Properties - Weekly", schedule.Title);
                Assert.Equal("Weekly", schedule.ScheduleName.Text);
                Assert.Equal(new TimeSpan(2, 0, 0), schedule.OnceTime.SelectedTime);

                // One time enables only its date and time.
                schedule.ScheduleType.SelectedIndex = 3;
                Assert.True(schedule.OneTimeDate.IsEnabled);
                Assert.False(schedule.Frequency.IsEnabled);
                Assert.False(schedule.StartDate.IsEnabled);
                Assert.Equal("Occurs on 11/16/2026 at 02:00:00.", schedule.Summary.Text);
                schedule.ScheduleType.SelectedIndex = 2;

                // A weekly schedule needs a day.
                schedule.DayCheck(AgentScheduleDays.Monday).IsChecked = false;
                Assert.False(schedule.Accept());
                Assert.Equal("Select at least one day of the week.", schedule.Validation.Text);

                // Daily every 4 hours between 06:00 and 18:00 until the end of the year.
                schedule.Frequency.SelectedIndex = 0;
                Assert.True(schedule.DailyPanel.IsVisible);
                Assert.False(schedule.WeeklyPanel.IsVisible);
                schedule.EveryChoice.IsChecked = true;
                Assert.False(schedule.OnceTime.IsEnabled);
                Assert.True(schedule.SubdayInterval.IsEnabled);
                schedule.SubdayInterval.Value = 4;
                schedule.StartingAt.SelectedTime = new TimeSpan(6, 0, 0);
                schedule.EndingAt.SelectedTime = new TimeSpan(18, 0, 0);
                schedule.EndDateChoice.IsChecked = true;
                Assert.True(schedule.EndDate.IsEnabled);
                schedule.EndDate.SelectedDate = new DateTime(2026, 12, 31);
                schedule.EnabledInput.IsChecked = false;
                Assert.Equal("Occurs every day every 4 hour(s) between 06:00:00 and 18:00:00. Schedule will be used between " +
                    "11/16/2026 and 12/31/2026.", schedule.Summary.Text);

                // Seconds start at 10, as msdb requires.
                schedule.SubdayUnit.SelectedIndex = 2;
                Assert.Equal(10, schedule.SubdayInterval.Value);
                schedule.SubdayUnit.SelectedIndex = 0;
                schedule.SubdayInterval.Value = 4;
                return Task.FromResult(schedule.Accept());
            };
            await page.EditAsync();
            var entry = Assert.IsType<AgentJobScheduleEntry>(Assert.Single(page.List.Items));
            Assert.Equal((7, false, 4), (entry.Schedule.Id, entry.Schedule.Enabled, entry.Schedule.FreqType));

            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => jobs.Scripts.Count == 1);
            Assert.Contains("EXEC msdb.dbo.sp_update_schedule @schedule_id = 7,\n    @enabled = 0,\n    @freq_type = 4,\n    @freq_interval = 1,\n" +
                "    @freq_subday_type = 8,\n    @freq_subday_interval = 4,\n    @freq_recurrence_factor = 0,\n    @active_end_date = 20261231,\n" +
                "    @active_start_time = 60000,\n    @active_end_time = 180000;", jobs.Scripts[0], StringComparison.Ordinal);
            Assert.DoesNotContain("sp_attach_schedule", jobs.Scripts[0], StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }
}
