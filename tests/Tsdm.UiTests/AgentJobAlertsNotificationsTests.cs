using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-013 §4 Job Properties: Alerts and Notifications pages (issue #226).</summary>
public partial class AgentJobTests
{
    private static AgentJobRecord NightlyWithAlertsRecord() => NightlyRecord() with
    {
        NotifyLevelEmail = 2,
        EmailOperator = "DBA On-Call",
        Alerts =
        [
            new AgentAlertDefinition
            {
                Name = "Severity 17",
                Enabled = true,
                Type = AgentAlertType.Event,
                UseErrorNumber = false,
                Severity = 17,
                JobName = "Nightly",
                Notifications = [new AgentAlertNotification("DBA On-Call", Email: true, Pager: false)]
            },
            new AgentAlertDefinition
            {
                Name = "High Connections",
                Enabled = false,
                Type = AgentAlertType.PerformanceCondition,
                PerformanceObject = "SQLServer:General Statistics",
                PerformanceCounter = "User Connections",
                Comparison = AgentAlertComparison.RisesAbove,
                Value = 500,
                JobName = "Nightly"
            }
        ]
    };

    private static AgentJobAlertsPage OpenAlertsPage(TaskDialogWindow<IAgentJobSession> dialog)
    {
        dialog.SelectPage(3);
        Update(dialog);
        return Assert.Single(dialog.GetLogicalDescendantsOfType<AgentJobAlertsPage>());
    }

    private static AgentJobNotificationsPage OpenNotificationsPage(TaskDialogWindow<IAgentJobSession> dialog)
    {
        dialog.SelectPage(4);
        Update(dialog);
        return Assert.Single(dialog.GetLogicalDescendantsOfType<AgentJobNotificationsPage>());
    }

    [AvaloniaFact]
    public async Task P2013_P54_NewJobNotificationsDefaultsValidationAndApply()
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        try
        {
            window.Explorer.SelectedNode = folder;
            Execute(view, folder, "ObjectExplorerNewAgentJob");
            var dialog = await WaitForJobDialogAsync(window);
            Find<TextBox>(dialog, "AgentJobName").Text = "NotifyJob";

            var page = OpenNotificationsPage(dialog);
            Assert.False(page.EmailCheck.IsChecked);
            Assert.False(page.EmailOperator.IsEnabled);
            Assert.False(page.PageCheck.IsChecked);
            Assert.True(page.EventLogCheck.IsChecked);
            Assert.Equal("When the job fails", page.EventLogLevel.SelectedItem);
            Assert.False(page.DeleteCheck.IsChecked);
            Assert.Equal("When the job succeeds", page.DeleteLevel.SelectedItem);

            // Checking E-mail enables dropdowns and selects the first operator; configure all rows and apply.
            page.EmailCheck.IsChecked = true;
            Update(dialog);
            Assert.True(page.EmailOperator.IsEnabled);
            Assert.Equal("DBA On-Call", page.EmailOperator.SelectedItem);
            page.EmailOperator.SelectedItem = "Night Ops";
            page.EmailLevel.SelectedIndex = 2; // When the job completes
            page.PageCheck.IsChecked = true;
            page.PageOperator.SelectedItem = "DBA On-Call";
            page.EventLogCheck.IsChecked = false;
            page.DeleteCheck.IsChecked = true;
            Update(dialog);

            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => jobs.Scripts.Count == 1);
            var script = jobs.Scripts[0];
            Assert.Contains("@notify_level_eventlog = 0", script, StringComparison.Ordinal);
            Assert.Contains("@notify_level_email = 3", script, StringComparison.Ordinal);
            Assert.Contains("@notify_email_operator_name = N'Night Ops'", script, StringComparison.Ordinal);
            Assert.Contains("@notify_level_page = 2", script, StringComparison.Ordinal);
            Assert.Contains("@notify_page_operator_name = N'DBA On-Call'", script, StringComparison.Ordinal);
            Assert.Contains("@delete_level = 1", script, StringComparison.Ordinal);
            await WaitUntilAsync(window, () => !dialog.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_P54_NotificationsValidationRequiresOperatorWhenNoneExist()
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        jobs.Operators.Clear();
        try
        {
            window.Explorer.SelectedNode = folder;
            Execute(view, folder, "ObjectExplorerNewAgentJob");
            var dialog = await WaitForJobDialogAsync(window);
            Find<TextBox>(dialog, "AgentJobName").Text = "NoOpsJob";

            var page = OpenNotificationsPage(dialog);
            page.EmailCheck.IsChecked = true;
            Update(dialog);

            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => Find<TextBlock>(dialog, "TaskValidation").Text is { Length: > 0 });
            Assert.Equal("Select an operator for e-mail notification.", Find<TextBlock>(dialog, "TaskValidation").Text);
            Assert.Empty(jobs.Scripts);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_P54_AlertsPageAddEditRemoveAndScreenshots(bool dark)
    {
        var session = new AgentFakeSession(agentXps: true);
        var record = NightlyWithAlertsRecord();
        session.Records["Nightly"] = record;
        var window = CreateWindow(session);
        var jobs = new FakeAgentJobSession(record);
        window.OpenAgentJobSession = (_, _) => Task.FromResult(new TaskDialogSession<IAgentJobSession>(jobs, JobFacts, CanAlter: true));
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            var (view, _, folder) = await ConnectAndExpandJobsAsync(window, session);
            var job = Assert.Single(folder.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            Execute(view, job, "ObjectExplorerProperties");
            var dialog = await WaitForJobDialogAsync(window);

            // Capture Notifications page first with populated operator.
            var notifications = OpenNotificationsPage(dialog);
            Assert.True(notifications.EmailCheck.IsChecked);
            Assert.Equal("DBA On-Call", notifications.EmailOperator.SelectedItem);
            Capture(dialog, dark ? "P-54-notifications-dark.png" : "P-54-notifications-light.png");

            // Switch to Alerts page, verify existing alerts and capture.
            var alerts = OpenAlertsPage(dialog);
            Assert.Equal(2, alerts.List.ItemCount);
            Assert.True(alerts.AddButton.IsEnabled);
            Assert.False(alerts.EditButton.IsEnabled);
            Assert.False(alerts.RemoveButton.IsEnabled);
            alerts.List.SelectedIndex = 0;
            Update(dialog);
            Assert.True(alerts.EditButton.IsEnabled);
            Assert.True(alerts.RemoveButton.IsEnabled);
            Capture(dialog, dark ? "P-54-alerts-dark.png" : "P-54-alerts-light.png");

            // Add a new alert via the modal dialog (verify Execute job is checked and locked to Nightly).
            alerts.ShowAlertDialog = modal =>
            {
                var executeCheck = Find<CheckBox>(modal, "AgentAlertExecuteJob");
                var jobCombo = Find<ComboBox>(modal, "AgentAlertJob");
                Assert.True(executeCheck.IsChecked);
                Assert.False(executeCheck.IsEnabled);
                Assert.False(jobCombo.IsEnabled);
                Assert.Equal("Nightly", jobCombo.SelectedItem);

                // Duplicate name in the job's alert list is rejected.
                Find<TextBox>(modal, "AgentAlertName").Text = "severity 17";
                Find<RadioButton>(modal, "AgentAlertUseSeverity").IsChecked = true;
                Assert.False(modal.Accept());
                Assert.Contains("already in the list", modal.Validation.Text, StringComparison.Ordinal);

                Find<TextBox>(modal, "AgentAlertName").Text = "Disk Alert";
                Find<CheckBox>(modal, "AgentAlertNotifyOperators").IsChecked = true;
                Find<CheckBox>(modal, "AgentAlertEmail0").IsChecked = true;
                return Task.FromResult(modal.Accept());
            };
            await alerts.AddAsync();
            Assert.Equal(3, alerts.List.ItemCount);

            // Edit the first alert (disable it).
            alerts.List.SelectedIndex = 0;
            alerts.ShowAlertDialog = modal =>
            {
                Find<CheckBox>(modal, "AgentAlertEnabled").IsChecked = false;
                return Task.FromResult(modal.Accept());
            };
            await alerts.EditAsync();

            // Remove the second alert (High Connections).
            alerts.List.SelectedIndex = 1;
            alerts.Remove();
            Assert.Equal(2, alerts.List.ItemCount);

            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => jobs.Scripts.Count == 1);
            var script = jobs.Scripts[0];
            Assert.Contains("EXEC msdb.dbo.sp_update_alert @name = N'High Connections',\n    @job_id = '00000000-0000-0000-0000-000000000000';",
                script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_update_alert @name = N'Severity 17'", script, StringComparison.Ordinal);
            Assert.Contains("@enabled = 0", script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_add_alert @name = N'Disk Alert'", script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_add_notification @alert_name = N'Disk Alert', @operator_name = N'DBA On-Call', @notification_method = 1;",
                script, StringComparison.Ordinal);
            await WaitUntilAsync(window, () => !dialog.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_P54_AlertsPageDisablesActionsWhenNotSysadmin()
    {
        var session = new AgentFakeSession(agentXps: true);
        var record = NightlyWithAlertsRecord();
        session.Records["Nightly"] = record;
        var window = CreateWindow(session);
        var jobs = new FakeAgentJobSession(record) { CanAlterAlerts = false };
        window.OpenAgentJobSession = (_, _) => Task.FromResult(new TaskDialogSession<IAgentJobSession>(jobs, JobFacts, CanAlter: true));
        window.Show();
        try
        {
            var (view, _, folder) = await ConnectAndExpandJobsAsync(window, session);
            var job = Assert.Single(folder.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            Execute(view, job, "ObjectExplorerProperties");
            var dialog = await WaitForJobDialogAsync(window);

            var alerts = OpenAlertsPage(dialog);
            alerts.List.SelectedIndex = 0;
            Update(dialog);
            Assert.False(alerts.AddButton.IsEnabled);
            Assert.False(alerts.EditButton.IsEnabled);
            Assert.False(alerts.RemoveButton.IsEnabled);
        }
        finally { window.Close(); }
    }
}
