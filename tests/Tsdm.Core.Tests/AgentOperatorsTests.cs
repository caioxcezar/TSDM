using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 §4, §6 and Operator Properties: Operators folder, operator menu and the saved script.</summary>
public class AgentOperatorsTests
{
    private static readonly AgentOperatorDefinition Dba = new()
    {
        Name = "DBA",
        EmailAddress = "dba@example.invalid",
        PagerDays = AgentPagerDays.Monday | AgentPagerDays.Friday | AgentPagerDays.Sunday,
        WeekdayBegin = new(7, 30, 0),
        WeekdayEnd = new(19, 0, 0),
        AlertNotifications = [new("Severity 17", Email: true, Pager: false), new("Low memory", Email: false, Pager: false)],
        JobNotifications = [new("Nightly", Email: true, Pager: false)]
    };

    [Fact]
    public async Task P2013_4_OperatorsFolderListsOperatorsAToZWithMenuAndDefaultAction()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new OperatorConnection());
        var agent = ObjectExplorerModel.FindAgentNode(root)!;
        await model.ExpandNodeAsync(agent);
        var folder = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.AgentOperators);
        await model.ExpandNodeAsync(folder);

        Assert.Equal(["night shift", "Ops"], folder.Children.Select(child => child.Text));
        Assert.Equal("user.disabled", ObjectExplorerIcons.KeyFor(folder.Children[0].Kind));
        Assert.Equal("user", ObjectExplorerIcons.KeyFor(folder.Children[1].Kind));
        Assert.True(AgentOperators.IsOperator(folder.Children[1]));
        Assert.Equal(
            ["New Operator...", "---", "Script Operator as", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            ObjectExplorerContextMenuBuilder.Build(folder.Children[1]).Select(item => item.DefaultLabel));
        Assert.Equal(ObjectExplorerContextMenuBuilder.AgentOperatorPropertiesCommandName,
            ObjectExplorerContextMenuBuilder.GetDefaultAction(folder.Children[1])?.CommandName);
        Assert.Equal(ObjectExplorerContextMenuBuilder.NewAgentOperatorCommandName,
            ObjectExplorerContextMenuBuilder.Build(folder)[0].CommandName);
    }

    [Fact]
    public void P2013_NewOperatorScriptAddsTheOperatorThenItsAlertNotifications()
    {
        Assert.Equal("""
            EXEC msdb.dbo.sp_add_operator @name = N'DBA',
                @enabled = 1,
                @email_address = N'dba@example.invalid',
                @weekday_pager_start_time = 73000,
                @weekday_pager_end_time = 190000,
                @saturday_pager_start_time = 80000,
                @saturday_pager_end_time = 180000,
                @sunday_pager_start_time = 80000,
                @sunday_pager_end_time = 180000,
                @pager_days = 35;
            EXEC msdb.dbo.sp_add_notification @alert_name = N'Severity 17', @operator_name = N'DBA', @notification_method = 1;

            """.ReplaceLineEndings("\n"), AgentOperators.BuildScript(null, Dba));
    }

    [Fact]
    public void P2013_RenamingAnOperatorClearsAddressesAndChangesOnlyTheEditedNotifications()
    {
        var edited = Dba with
        {
            Name = "DBA's team",
            EmailAddress = "",
            PagerAddress = "pager@example.invalid",
            AlertNotifications = [new("Severity 17", Email: true, Pager: true), new("Low memory", Email: false, Pager: true)]
        };
        var script = AgentOperators.BuildScript(Dba, edited);
        Assert.StartsWith("EXEC msdb.dbo.sp_update_operator @name = N'DBA',\n    @new_name = N'DBA''s team',\n    @enabled = 1,\n    @email_address = N'',\n    @pager_address = N'pager@example.invalid',",
            script, StringComparison.Ordinal);
        Assert.EndsWith("""
            EXEC msdb.dbo.sp_update_notification @alert_name = N'Severity 17', @operator_name = N'DBA''s team', @notification_method = 3;
            EXEC msdb.dbo.sp_add_notification @alert_name = N'Low memory', @operator_name = N'DBA''s team', @notification_method = 2;

            """.ReplaceLineEndings("\n"), script, StringComparison.Ordinal);

        var removed = AgentOperators.BuildScript(edited, edited with { AlertNotifications = [] });
        Assert.Equal("""
            EXEC msdb.dbo.sp_delete_notification @alert_name = N'Severity 17', @operator_name = N'DBA''s team';
            EXEC msdb.dbo.sp_delete_notification @alert_name = N'Low memory', @operator_name = N'DBA''s team';

            """.ReplaceLineEndings("\n"), removed);
        Assert.Empty(AgentOperators.BuildScript(Dba, Dba with { JobNotifications = [] }));
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(73000, 7, 30, 0)]
    [InlineData(235959, 23, 59, 59)]
    public void P2013_PagerTimesUseTheAgentHhmmssFormat(int stored, int hours, int minutes, int seconds)
    {
        var time = new TimeSpan(hours, minutes, seconds);
        Assert.Equal(time, AgentOperators.FromAgentTime(stored));
        Assert.Equal(stored, AgentOperators.ToAgentTime(time));
    }

    [Fact]
    public void P2013_OperatorValidationNamesTheFirstProblem()
    {
        Assert.Null(AgentOperators.Validate(Dba));
        Assert.Equal("AgentOperatorNameRequired", AgentOperators.Validate(Dba with { Name = "" }));
        Assert.Equal("AgentOperatorAddressTooLong", AgentOperators.Validate(Dba with { PagerAddress = new string('p', 101) }));
    }

    private sealed class OperatorConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: true);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.AgentOperators => AgentOperators.CreateNodes([new("Ops", true), new("night shift", false)]),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
