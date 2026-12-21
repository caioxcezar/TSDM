using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 §4 Job Properties: Alerts and Notifications pages (issue #226).</summary>
public class AgentJobAlertsNotificationsTests
{
    private static readonly AgentJobDefaults Defaults = new(
        "sa",
        [AgentJobModel.DefaultCategory],
        ["master", "Sales"],
        [],
        ["DBA On-Call", "Night Ops"],
        CanAlterAlerts: true);

    private static AgentJobRecord ExistingJob(
        int eventLog = 2,
        int email = 0,
        string emailOperator = "",
        int page = 0,
        string pageOperator = "",
        int deleteLevel = 0,
        params AgentAlertDefinition[] alerts) => new(
            Guid.Parse("8d4c1f8e-0000-4000-8000-000000000054"),
            "Nightly",
            true,
            "",
            AgentJobModel.DefaultCategory,
            "sa",
            1,
            eventLog,
            email,
            page,
            deleteLevel,
            emailOperator,
            pageOperator,
            null,
            null,
            null,
            [new(1, "Run", "TSQL", "SELECT 1;", "master", "", "", AgentJobStepAction.QuitWithSuccess, 0,
                AgentJobStepAction.QuitWithFailure, 0, 0, 0, "", AgentJobStepFlags.None)],
            [],
            alerts);

    private static AgentAlertDefinition EventAlert(string name, int severity = 17, bool enabled = true,
        params AgentAlertNotification[] notifications) => new()
        {
            Name = name,
            Enabled = enabled,
            Type = AgentAlertType.Event,
            UseErrorNumber = false,
            Severity = severity,
            Notifications = notifications
        };

    [Fact]
    public void P2013_P54_NewJobDefaultsWriteEventLogOnFailureAndValidateRequiredOperators()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, null);
        Assert.Equal(2, model.NotifyLevelEventLog);
        Assert.Equal(0, model.NotifyLevelEmail);
        Assert.Equal(0, model.NotifyLevelPage);
        Assert.Equal(0, model.DeleteLevel);
        Assert.Equal(["DBA On-Call", "Night Ops"], model.Operators);
        Assert.True(model.CanAlterAlerts);

        model.Name = "Backup";
        Assert.Null(model.Validate());

        model.NotifyLevelEmail = 2;
        Assert.Equal("AgentJobEmailOperatorRequired", model.ValidateNotifications());
        Assert.Equal("AgentJobEmailOperatorRequired", model.Validate());
        model.EmailOperator = "DBA On-Call";
        Assert.Null(model.Validate());

        model.NotifyLevelPage = 3;
        Assert.Equal("AgentJobPageOperatorRequired", model.ValidateNotifications());
        model.PageOperator = "Night Ops";
        Assert.Null(model.Validate());
    }

    [Fact]
    public void P2013_P54_NewJobCreateScriptIncludesNotificationsAndAddedAlertsBoundToJobId()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, null);
        model.Name = "Nightly";
        model.NotifyLevelEventLog = 1;
        model.NotifyLevelEmail = 2;
        model.EmailOperator = "DBA On-Call";
        model.NotifyLevelPage = 3;
        model.PageOperator = "Night Ops";
        model.DeleteLevel = 1;
        model.AddAlert(EventAlert("Disk Full", severity: 17, enabled: true,
            new AgentAlertNotification("DBA On-Call", Email: true, Pager: false)));

        var script = model.BuildScript();
        Assert.Contains("@notify_level_eventlog = 1", script, StringComparison.Ordinal);
        Assert.Contains("@notify_level_email = 2", script, StringComparison.Ordinal);
        Assert.Contains("@notify_email_operator_name = N'DBA On-Call'", script, StringComparison.Ordinal);
        Assert.Contains("@notify_level_page = 3", script, StringComparison.Ordinal);
        Assert.Contains("@notify_page_operator_name = N'Night Ops'", script, StringComparison.Ordinal);
        Assert.Contains("@delete_level = 1", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_add_alert @name = N'Disk Full'", script, StringComparison.Ordinal);
        Assert.Contains("@job_id = @jobId", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_add_notification @alert_name = N'Disk Full', @operator_name = N'DBA On-Call', @notification_method = 1;",
            script, StringComparison.Ordinal);

        // Script Job as CREATE To (copySchedules: true) keeps notifications and omits server alerts.
        var createCopy = model.BuildCreateScript(copySchedules: true);
        Assert.Contains("@notify_email_operator_name = N'DBA On-Call'", createCopy, StringComparison.Ordinal);
        Assert.DoesNotContain("sp_add_alert", createCopy, StringComparison.Ordinal);
    }

    [Fact]
    public void P2013_P54_UpdateNotificationsDiffsOnlyChangedFieldsAndClearsOperatorWhenDisabling()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, ExistingJob(eventLog: 2, email: 2, emailOperator: "DBA On-Call", page: 1, pageOperator: "Night Ops", deleteLevel: 0));
        Assert.False(model.HasChanges);
        Assert.Equal("", model.BuildScript());

        // Clear email (sp_update_job requires @notify_email_operator_name = N'' to clear the stored operator),
        // change page operator only, enable delete.
        model.NotifyLevelEmail = 0;
        model.EmailOperator = "";
        model.PageOperator = "DBA On-Call";
        model.NotifyLevelEventLog = 0;
        model.DeleteLevel = 1;
        Assert.True(model.HasChanges);

        var script = model.BuildScript();
        Assert.Contains("@notify_level_eventlog = 0", script, StringComparison.Ordinal);
        Assert.Contains("@notify_level_email = 0", script, StringComparison.Ordinal);
        Assert.Contains("@notify_email_operator_name = N''", script, StringComparison.Ordinal);
        Assert.DoesNotContain("@notify_level_page", script, StringComparison.Ordinal);
        Assert.Contains("@notify_page_operator_name = N'DBA On-Call'", script, StringComparison.Ordinal);
        Assert.Contains("@delete_level = 1", script, StringComparison.Ordinal);
    }

    [Fact]
    public void P2013_P54_AlertAddEditRemoveAndConcurrentJobRenameUseJobId()
    {
        var existing = EventAlert("Severity 17", severity: 17, enabled: true,
            new AgentAlertNotification("DBA On-Call", Email: true, Pager: false));
        var toRemove = EventAlert("Old Alert", severity: 19, enabled: true);

        var model = new AgentJobModel();
        model.Load(Defaults, ExistingJob(alerts: [existing, toRemove]));
        Assert.False(model.HasChanges);
        Assert.False(model.IsAlertNameAvailable("severity 17", null));
        Assert.True(model.IsAlertNameAvailable("severity 17", model.Alerts[0]));

        // Rename job, edit first alert (rename + change operator notification), remove second, add & remove a transient one, add a new one.
        model.Name = "Nightly Renamed";
        model.EditAlert(model.Alerts[0], existing with
        {
            Name = "Severity 18",
            Severity = 18,
            Notifications = [new AgentAlertNotification("Night Ops", Email: false, Pager: true)]
        });
        model.EditAlert(model.Alerts[1], toRemove with { Name = "Edited Before Remove" });
        model.RemoveAlert(model.Alerts[1]);
        var transient = model.AddAlert(EventAlert("Transient"));
        model.RemoveAlert(transient);
        model.AddAlert(EventAlert("Perf Alert", severity: 20, enabled: false));

        var script = model.BuildScript();
        const string jobId = "N'8d4c1f8e-0000-4000-8000-000000000054'";
        Assert.Contains("@new_name = N'Nightly Renamed'", script, StringComparison.Ordinal);
        // Removed alert detaches using its original server name, not the unapplied edited name.
        Assert.Contains("EXEC msdb.dbo.sp_update_alert @name = N'Old Alert',\n    @job_id = '00000000-0000-0000-0000-000000000000';",
            script, StringComparison.Ordinal);
        Assert.DoesNotContain("Transient", script, StringComparison.Ordinal);
        // Edited alert binds via @job_id and updates notifications.
        Assert.Contains("EXEC msdb.dbo.sp_update_alert @name = N'Severity 17',\n    @new_name = N'Severity 18'", script, StringComparison.Ordinal);
        Assert.Contains($"@job_id = {jobId}", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_delete_notification @alert_name = N'Severity 18', @operator_name = N'DBA On-Call';",
            script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_add_notification @alert_name = N'Severity 18', @operator_name = N'Night Ops', @notification_method = 2;",
            script, StringComparison.Ordinal);
        // Added alert binds via @job_id.
        Assert.Contains("EXEC msdb.dbo.sp_add_alert @name = N'Perf Alert'", script, StringComparison.Ordinal);
    }

    [Fact]
    public void P2013_P54_EditingOnlyAlertNotificationsSkipsUpdateAlert()
    {
        var existing = EventAlert("Severity 17", severity: 17, enabled: true);
        var model = new AgentJobModel();
        model.Load(Defaults, ExistingJob(alerts: [existing]));

        model.EditAlert(model.Alerts[0], existing with
        {
            Notifications = [new AgentAlertNotification("DBA On-Call", Email: true, Pager: true)]
        });
        Assert.True(model.HasChanges);
        var script = model.BuildScript();
        Assert.DoesNotContain("sp_update_alert", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_add_notification @alert_name = N'Severity 17', @operator_name = N'DBA On-Call', @notification_method = 3;",
            script, StringComparison.Ordinal);
    }
}
