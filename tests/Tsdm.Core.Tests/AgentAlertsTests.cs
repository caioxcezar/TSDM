using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 §4, §6 and Alert Properties: Alerts folder, alert menu, validation and the saved script.</summary>
public class AgentAlertsTests
{
    private static readonly AgentAlertDefinition Severity17 = new()
    {
        Name = "Severity 17",
        UseErrorNumber = false,
        Severity = 17,
        DatabaseName = "Sales",
        NotificationMessage = "Check the 'Sales' log",
        DelayMinutes = 1,
        DelaySeconds = 30,
        IncludeTextInEmail = true,
        Notifications = [new("DBA", Email: true, Pager: false), new("Night shift", Email: false, Pager: false)]
    };

    [Fact]
    public async Task P2013_4_AlertsFolderListsAlertsAToZWithDisabledIcon()
    {
        var model = new ObjectExplorerModel();
        var connection = new AlertConnection { Alerts = [new("Severity 17", true), new("blocked", false)] };
        var (root, _) = model.ConnectServer(connection);
        var alerts = await ExpandAlertsAsync(model, root);

        Assert.Equal(["blocked", "Severity 17"], alerts.Children.Select(child => child.Text));
        Assert.Equal("alert.disabled", ObjectExplorerIcons.KeyFor(alerts.Children[0].Kind));
        Assert.Equal("alert", ObjectExplorerIcons.KeyFor(alerts.Children[1].Kind));
        Assert.True(AgentAlerts.IsDisabledAlert(alerts.Children[0]));
        Assert.True(AgentAlerts.IsAlert(alerts.Children[1]));
        Assert.True(ObjectExplorerContextMenuBuilder.IsAgentNode(alerts.Children[1]));
    }

    [Fact]
    public async Task P2013_6_AlertMenuFollowsTheDocumentedOrderAndEnableTogglesTheIcon()
    {
        var model = new ObjectExplorerModel();
        var connection = new AlertConnection { Alerts = [new("Severity 17", true)] };
        var (root, _) = model.ConnectServer(connection);
        var alert = (await ExpandAlertsAsync(model, root)).Children[0];

        Assert.Equal(
            ["New Alert...", "---", "Script Alert as", "---", "Enable", "Disable", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            ObjectExplorerContextMenuBuilder.Build(alert).Select(item => item.DefaultLabel));
        Assert.Equal(ObjectExplorerContextMenuBuilder.AgentAlertPropertiesCommandName,
            ObjectExplorerContextMenuBuilder.GetDefaultAction(alert)?.CommandName);
        Assert.False(Assert.Single(ObjectExplorerContextMenuBuilder.Build(alert), item => item.Name == "ObjectExplorerEnable").IsEnabled);

        Assert.True(await model.SetAgentAlertEnabledAsync(alert, enabled: false, TestContext.Current.CancellationToken));
        Assert.Equal([("Severity 17", false)], connection.EnabledChanges);
        var disabled = Assert.Single(alert.Parent!.Children);
        Assert.Equal(ObjectExplorerNodeKind.DisabledAgentAlert, disabled.Kind);
        Assert.True(Assert.Single(ObjectExplorerContextMenuBuilder.Build(disabled), item => item.Name == "ObjectExplorerEnable").IsEnabled);
    }

    [Fact]
    public void P2013_NewEventAlertScriptAddsTheAlertThenItsNotifications()
    {
        var script = AgentAlerts.BuildScript(null, Severity17);

        Assert.Equal("""
            EXEC msdb.dbo.sp_add_alert @name = N'Severity 17',
                @enabled = 1,
                @message_id = 0,
                @severity = 17,
                @delay_between_responses = 90,
                @include_event_description_in = 1,
                @notification_message = N'Check the ''Sales'' log',
                @database_name = N'Sales';
            EXEC msdb.dbo.sp_add_notification @alert_name = N'Severity 17', @operator_name = N'DBA', @notification_method = 1;

            """.ReplaceLineEndings("\n"), script);
    }

    [Fact]
    public void P2013_ChangingAnAlertUpdatesEveryFieldAndOnlyTheChangedNotifications()
    {
        var edited = Severity17 with
        {
            Name = "Low memory",
            Type = AgentAlertType.PerformanceCondition,
            PerformanceObject = "SQLServer:Memory Manager",
            PerformanceCounter = "Free Memory (KB)",
            Comparison = AgentAlertComparison.FallsBelow,
            Value = 2048.5m,
            JobName = "Nightly",
            NotificationMessage = "",
            Notifications = [new("DBA", Email: true, Pager: true), new("Ops", Email: false, Pager: true)]
        };

        Assert.Equal("""
            EXEC msdb.dbo.sp_update_alert @name = N'Severity 17',
                @new_name = N'Low memory',
                @enabled = 1,
                @message_id = 0,
                @severity = 0,
                @delay_between_responses = 90,
                @include_event_description_in = 1,
                @notification_message = N'',
                @database_name = N'',
                @event_description_keyword = N'',
                @performance_condition = N'SQLServer:Memory Manager|Free Memory (KB)||<|2048.5',
                @job_name = N'Nightly';
            EXEC msdb.dbo.sp_update_notification @alert_name = N'Low memory', @operator_name = N'DBA', @notification_method = 3;
            EXEC msdb.dbo.sp_add_notification @alert_name = N'Low memory', @operator_name = N'Ops', @notification_method = 2;

            """.ReplaceLineEndings("\n"), AgentAlerts.BuildScript(Severity17, edited));

        // Clearing the job writes the empty job id; removing every operator deletes the notification.
        var cleared = AgentAlerts.BuildScript(edited, edited with { JobName = null, Notifications = [] });
        Assert.Contains("@job_id = '00000000-0000-0000-0000-000000000000'", cleared, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_delete_notification @alert_name = N'Low memory', @operator_name = N'DBA';", cleared, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_delete_notification @alert_name = N'Low memory', @operator_name = N'Ops';", cleared, StringComparison.Ordinal);

        Assert.Empty(AgentAlerts.BuildScript(edited, edited with { Notifications = [.. edited.Notifications] }));
        Assert.Equal(edited, edited with { Notifications = [.. edited.Notifications, new("Idle", false, false)] });
    }

    [Theory]
    [InlineData("SQLServer:Buffer Manager|Page life expectancy||<|300", "SQLServer:Buffer Manager", "Page life expectancy", "", AgentAlertComparison.FallsBelow, 300)]
    [InlineData("SQLServer:Databases|Percent Log Used|Sales|>|90.5", "SQLServer:Databases", "Percent Log Used", "Sales", AgentAlertComparison.RisesAbove, 90.5)]
    public void P2013_PerformanceConditionRoundTrips(string condition, string objectName, string counter, string instance,
        AgentAlertComparison comparison, double value)
    {
        var parsed = AgentAlerts.ParsePerformanceCondition(condition);
        Assert.Equal((objectName, counter, instance, comparison, (decimal)value), parsed);
        var alert = new AgentAlertDefinition
        {
            PerformanceObject = objectName,
            PerformanceCounter = counter,
            PerformanceInstance = instance,
            Comparison = comparison,
            Value = (decimal)value
        };
        Assert.Equal(condition, alert.PerformanceCondition);
        Assert.Null(AgentAlerts.ParsePerformanceCondition("a|b|c"));
        Assert.Null(AgentAlerts.ParsePerformanceCondition("a|b|c|!|1"));
    }

    [Fact]
    public void P2013_ValidationNamesTheFirstProblem()
    {
        var valid = new AgentAlertDefinition { Name = "Error 50001", MessageId = 50001 };
        Assert.Null(AgentAlerts.Validate(valid));
        Assert.Equal("AgentAlertNameRequired", AgentAlerts.Validate(valid with { Name = " " }));
        Assert.Equal("AgentAlertErrorNumberRequired", AgentAlerts.Validate(valid with { MessageId = 0 }));
        Assert.Null(AgentAlerts.Validate(valid with { MessageId = 0, UseErrorNumber = false, Severity = 25 }));
        Assert.Equal("AgentAlertSeverityRange", AgentAlerts.Validate(valid with { UseErrorNumber = false, Severity = 26 }));
        Assert.Equal("AgentAlertCounterRequired", AgentAlerts.Validate(valid with { Type = AgentAlertType.PerformanceCondition }));
        Assert.Equal("AgentAlertDelayRange", AgentAlerts.Validate(valid with { DelaySeconds = 60 }));
    }

    [Fact]
    public void P2013_CatalogListsCountersAndInstancesPerObject()
    {
        var catalog = new AgentAlertCatalog([], [], [],
        [
            new("SQLServer:Databases", "Percent Log Used", "Sales"),
            new("SQLServer:Databases", "Percent Log Used", "master"),
            new("SQLServer:Buffer Manager", "Page life expectancy", "")
        ]);
        Assert.Equal(["SQLServer:Buffer Manager", "SQLServer:Databases"], catalog.Objects);
        Assert.Equal(["Percent Log Used"], catalog.CountersOf("SQLServer:Databases"));
        Assert.Equal(["master", "Sales"], catalog.InstancesOf("SQLServer:Databases", "Percent Log Used"));
        Assert.Empty(catalog.InstancesOf("SQLServer:Buffer Manager", "Page life expectancy"));
    }

    private static async Task<ObjectExplorerNode> ExpandAlertsAsync(ObjectExplorerModel model, ObjectExplorerNode root)
    {
        var agent = ObjectExplorerModel.FindAgentNode(root)!;
        await model.ExpandNodeAsync(agent);
        var alerts = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.AgentAlerts);
        await model.ExpandNodeAsync(alerts);
        return alerts;
    }

    private sealed class AlertConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: true);
        public List<AgentAlertCatalogEntry> Alerts { get; set; } = [];
        public List<(string, bool)> EnabledChanges { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.AgentAlerts => AgentAlerts.CreateNodes(Alerts),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task SetAgentAlertEnabledAsync(string alertName, bool enabled, CancellationToken cancellationToken = default)
        {
            EnabledChanges.Add((alertName, enabled));
            Alerts = Alerts.Select(alert => alert.Name == alertName ? alert with { IsEnabled = enabled } : alert).ToList();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
