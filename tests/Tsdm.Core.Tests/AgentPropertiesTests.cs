using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 SQL Server Agent Properties and Agent error logs (issue #227).</summary>
public class AgentPropertiesTests
{
    [Fact]
    public void P2013_CreateErrorLogNodes_AlwaysIncludesCurrentAndSortsAscending()
    {
        // Linux SQL Server xp_enumerrorlogs 2 omits archive 0 (sqlagent.out); Current must still appear first.
        var nodes = AgentProperties.CreateErrorLogNodes([2, 1, 2, -1]);

        Assert.Collection(nodes,
            current =>
            {
                Assert.Equal("AgentErrorLog:0", current.Key);
                Assert.Equal("Current", current.Text);
                Assert.Equal(ObjectExplorerNodeKind.AgentErrorLog, current.Kind);
                Assert.Equal(0, current.ObjectId);
            },
            first =>
            {
                Assert.Equal("AgentErrorLog:1", first.Key);
                Assert.Equal("Archive #1", first.Text);
                Assert.Equal(ObjectExplorerNodeKind.AgentErrorLog, first.Kind);
                Assert.Equal(1, first.ObjectId);
            },
            second =>
            {
                Assert.Equal("AgentErrorLog:2", second.Key);
                Assert.Equal("Archive #2", second.Text);
                Assert.Equal(2, second.ObjectId);
            });
    }

    [Fact]
    public void P2013_PagerTemplate_RoundTripsPrefixAndSuffix()
    {
        Assert.Equal(("", ""), AgentProperties.ParsePagerTemplate(null));
        Assert.Equal(("", ""), AgentProperties.ParsePagerTemplate(""));
        Assert.Equal(("[ALERT] ", " (pager)"), AgentProperties.ParsePagerTemplate("[ALERT] <#A#> (pager)"));
        Assert.Equal(("pre", ""), AgentProperties.ParsePagerTemplate("pre"));

        Assert.Equal("", AgentProperties.FormatPagerTemplate("", ""));
        Assert.Equal("[ALERT] <#A#> (pager)", AgentProperties.FormatPagerTemplate("[ALERT] ", " (pager)"));
        Assert.Equal("<#A#>@sms.local", AgentProperties.FormatPagerTemplate("", "@sms.local"));
    }

    [Fact]
    public void P2013_WithExecutionTraceMessages_TogglesInformationBit()
    {
        Assert.Equal(7, AgentProperties.WithExecutionTraceMessages(3, includeTrace: true));
        Assert.Equal(3, AgentProperties.WithExecutionTraceMessages(7, includeTrace: false));
        Assert.Equal(3, AgentProperties.WithExecutionTraceMessages(4, includeTrace: false));
    }

    [Fact]
    public void P2013_ComputePurgeCutoff_AppliesDaysWeeksAndMonths()
    {
        var now = new DateTime(2026, 12, 21, 10, 0, 0);
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0), AgentProperties.ComputePurgeCutoff(now, 5, AgentHistoryRetentionUnit.Days));
        Assert.Equal(new DateTime(2026, 11, 23, 10, 0, 0), AgentProperties.ComputePurgeCutoff(now, 4, AgentHistoryRetentionUnit.Weeks));
        Assert.Equal(new DateTime(2026, 10, 21, 10, 0, 0), AgentProperties.ComputePurgeCutoff(now, 2, AgentHistoryRetentionUnit.Months));
    }

    [Fact]
    public void P2013_Validate_ChecksAllBoundaries()
    {
        var valid = new AgentPropertiesDefinition();
        Assert.Null(AgentProperties.Validate(valid));

        Assert.Equal("AgentPropertiesValidationForwardingServer",
            AgentProperties.Validate(valid with { ForwardEvents = true, ForwardingServer = " " }));
        Assert.Equal("AgentPropertiesValidationForwardingSeverity",
            AgentProperties.Validate(valid with { ForwardEvents = true, ForwardingServer = "srv02", ForwardingSeverity = 26 }));
        Assert.Equal("AgentPropertiesValidationIdleCpuPercent",
            AgentProperties.Validate(valid with { DefineIdleCpuCondition = true, IdleCpuPercent = 5 }));
        Assert.Equal("AgentPropertiesValidationIdleCpuDuration",
            AgentProperties.Validate(valid with { DefineIdleCpuCondition = true, IdleCpuDuration = 10 }));
        Assert.Equal("AgentPropertiesValidationFailSafeOperator",
            AgentProperties.Validate(valid with { EnableFailSafeOperator = true, FailSafeOperator = "" }));
        Assert.Equal("AgentPropertiesValidationFailSafeMethod",
            AgentProperties.Validate(valid with { EnableFailSafeOperator = true, FailSafeOperator = "Ops", FailSafeNotifyEmail = false, FailSafeNotifyPager = false }));
        Assert.Equal("AgentPropertiesValidationShutdownTimeout",
            AgentProperties.Validate(valid with { ShutdownTimeoutSeconds = 2 }));
        Assert.Equal("AgentPropertiesValidationSqlLogin",
            AgentProperties.Validate(valid with { UseSqlServerAuthentication = true, SqlLogin = "" }));
        Assert.Equal("AgentPropertiesValidationHistoryRows",
            AgentProperties.Validate(valid with { LimitJobHistoryLogSize = true, MaxJobHistoryLogRows = 50, MaxJobHistoryRowsPerJob = 100 }));
        Assert.Equal("AgentPropertiesValidationRemoveHistory",
            AgentProperties.Validate(valid with { RemoveAgentHistory = true, RemoveHistoryOlderThan = 0 }));

        Assert.Equal("AgentErrorLogConfigValidationFile", AgentProperties.ValidateErrorLogConfig(" ", 3));
        Assert.Equal("AgentErrorLogConfigValidationLevel", AgentProperties.ValidateErrorLogConfig("/var/opt/mssql/log/sqlagent.out", 0));
        Assert.Null(AgentProperties.ValidateErrorLogConfig("/var/opt/mssql/log/sqlagent.out", 3));
    }

    [Fact]
    public void P2013_BuildScript_EmitsOnlyChangedPropertiesAndWrapsInTransaction()
    {
        var original = new AgentPropertiesDefinition
        {
            ErrorLogFile = "/var/opt/mssql/log/sqlagent.out",
            ErrorLoggingLevel = 3,
            ShutdownTimeoutSeconds = 15,
            LimitJobHistoryLogSize = true,
            MaxJobHistoryLogRows = 1000,
            MaxJobHistoryRowsPerJob = 100
        };

        Assert.Equal(string.Empty, AgentProperties.BuildScript(original, original));

        var edited = original with
        {
            AutoRestartSqlServer = true,
            ErrorLoggingLevel = 7,
            ForwardEvents = true,
            ForwardingServer = "ops'srv",
            ForwardAllEvents = true,
            ForwardingSeverity = 16,
            PagerToPrefix = "P:",
            PagerToSuffix = "@pager",
            IncludeBodyInEmail = false,
            EnableFailSafeOperator = true,
            FailSafeOperator = "DBA",
            FailSafeNotifyEmail = true,
            ShutdownTimeoutSeconds = 30,
            LimitJobHistoryLogSize = false,
            RemoveAgentHistory = true,
            RemoveHistoryOlderThan = 2,
            RemoveHistoryUnit = AgentHistoryRetentionUnit.Weeks
        };

        var sql = AgentProperties.BuildScript(original, edited, new DateTime(2026, 12, 21, 12, 0, 0));

        Assert.Contains("EXEC msdb.dbo.sp_set_sqlagent_properties", sql, StringComparison.Ordinal);
        Assert.Contains("@sqlserver_restart = 1", sql, StringComparison.Ordinal);
        Assert.Contains("@errorlogging_level = 7", sql, StringComparison.Ordinal);
        Assert.Contains("@job_shutdown_timeout = 30", sql, StringComparison.Ordinal);
        Assert.Contains("@jobhistory_max_rows = -1", sql, StringComparison.Ordinal);
        Assert.Contains("@jobhistory_max_rows_per_job = -1", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("@errorlog_file", sql, StringComparison.Ordinal);

        Assert.Contains("EXEC msdb.dbo.sp_MSsetalertinfo", sql, StringComparison.Ordinal);
        Assert.Contains("@forwardingserver = N'ops''srv'", sql, StringComparison.Ordinal);
        Assert.Contains("@forwardalways = 1", sql, StringComparison.Ordinal);
        Assert.Contains("@forwardingseverity = 16", sql, StringComparison.Ordinal);
        Assert.Contains("@pagertotemplate = N'P:<#A#>@pager'", sql, StringComparison.Ordinal);
        Assert.Contains("@pagersendsubjectonly = 1", sql, StringComparison.Ordinal);
        Assert.Contains("@failsafeoperator = N'DBA'", sql, StringComparison.Ordinal);
        Assert.Contains("@notificationmethod = 1", sql, StringComparison.Ordinal);

        Assert.Contains("EXEC msdb.dbo.sp_purge_jobhistory @oldest_date = N'2026-12-07T12:00:00';", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void P2013_BuildScript_DeclaresVariableForSqlAuthPassword()
    {
        var original = new AgentPropertiesDefinition
        {
            LocalHostServerAlias = "(local)",
            UseSqlServerAuthentication = false,
            SqlLogin = string.Empty
        };

        var sqlAuth = original with
        {
            LocalHostServerAlias = "sql01",
            UseSqlServerAuthentication = true,
            SqlLogin = "agent_user",
            SqlPassword = "p'ssword"
        };

        var enableSql = AgentProperties.BuildScript(original, sqlAuth);
        var declareLine = "DECLARE @host_login_password varbinary(512) = CONVERT(varbinary(512), N'p''ssword');";
        var execLine = "EXEC msdb.dbo.sp_set_sqlagent_properties";
        Assert.Contains(declareLine, enableSql, StringComparison.Ordinal);
        Assert.Contains(execLine, enableSql, StringComparison.Ordinal);
        Assert.True(enableSql.IndexOf(declareLine, StringComparison.Ordinal) < enableSql.IndexOf(execLine, StringComparison.Ordinal));
        Assert.Contains("@local_host_server = N'sql01'", enableSql, StringComparison.Ordinal);
        Assert.Contains("@regular_connections = 1", enableSql, StringComparison.Ordinal);
        Assert.Contains("@host_login_name = N'agent_user'", enableSql, StringComparison.Ordinal);
        Assert.Contains("@host_login_password = @host_login_password", enableSql, StringComparison.Ordinal);
        Assert.DoesNotContain("@host_login_password = CONVERT(", enableSql, StringComparison.Ordinal);

        // Changing only the password when SQL Server Authentication is already enabled.
        var existingSqlAuth = sqlAuth with { SqlPassword = string.Empty };
        var passwordOnlySql = AgentProperties.BuildScript(existingSqlAuth, existingSqlAuth with { SqlPassword = "new_secret" });
        Assert.Contains("DECLARE @host_login_password varbinary(512) = CONVERT(varbinary(512), N'new_secret');", passwordOnlySql, StringComparison.Ordinal);
        Assert.Contains("@host_login_password = @host_login_password", passwordOnlySql, StringComparison.Ordinal);
        Assert.DoesNotContain("@regular_connections", passwordOnlySql, StringComparison.Ordinal);
        Assert.DoesNotContain("@host_login_name", passwordOnlySql, StringComparison.Ordinal);

        // Switching back to Windows Authentication omits login/password even if a password text was left in memory.
        var windowsAuthSql = AgentProperties.BuildScript(existingSqlAuth, existingSqlAuth with
        {
            UseSqlServerAuthentication = false,
            SqlPassword = "ignored"
        });
        Assert.Contains("@regular_connections = 0", windowsAuthSql, StringComparison.Ordinal);
        Assert.DoesNotContain("DECLARE @host_login_password", windowsAuthSql, StringComparison.Ordinal);
        Assert.DoesNotContain("@host_login_password", windowsAuthSql, StringComparison.Ordinal);
        Assert.DoesNotContain("@host_login_name", windowsAuthSql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task P2013_AgentErrorLogContextMenus_ExposeExpectedCommandsAndDefaultAction()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StaticConnection());
        var agent = ObjectExplorerModel.FindAgentNode(root)!;

        var agentMenu = ObjectExplorerContextMenuBuilder.Build(agent);
        Assert.Contains(agentMenu, item => item.CommandName == ObjectExplorerContextMenuBuilder.AgentPropertiesCommandName);
        Assert.DoesNotContain(agentMenu, item => item.DefaultLabel is "Start" or "Stop" or "Restart");

        await model.ExpandNodeAsync(agent);
        var logsFolder = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.AgentErrorLogs);
        var folderMenu = ObjectExplorerContextMenuBuilder.Build(logsFolder);
        Assert.Equal(
            [ObjectExplorerContextMenuBuilder.ConfigureAgentErrorLogsCommandName,
             ObjectExplorerContextMenuBuilder.RecycleAgentErrorLogCommandName,
             "RefreshObjectExplorer"],
            folderMenu.Where(item => !item.IsSeparator).Select(item => item.CommandName));

        await model.ExpandNodeAsync(logsFolder);
        var current = logsFolder.Children.Single(child => child.ObjectId == 0);
        var defaultAction = ObjectExplorerContextMenuBuilder.GetDefaultAction(current);
        Assert.NotNull(defaultAction);
        Assert.Equal(ObjectExplorerContextMenuBuilder.ViewAgentLogCommandName, defaultAction!.CommandName);
        Assert.Equal("View Agent Log", defaultAction.DefaultLabel);

        var entryMenu = ObjectExplorerContextMenuBuilder.Build(current);
        Assert.Equal([ObjectExplorerContextMenuBuilder.ViewAgentLogCommandName, "RefreshObjectExplorer"],
            entryMenu.Where(item => !item.IsSeparator).Select(item => item.CommandName));
    }

    [Fact]
    public void P2013_JobHistoryFilter_FiltersAgentErrorLogEntries()
    {
        var entry = new AgentErrorLogEntry(new DateTime(2026, 12, 21, 8, 30, 0), 2, "Warning: Agent idle CPU not defined");
        Assert.True(new AgentJobHistoryFilter().Matches(entry, "srv01"));
        Assert.True(new AgentJobHistoryFilter(Message: "idle cpu").Matches(entry, "srv01"));
        Assert.False(new AgentJobHistoryFilter(Message: "backup").Matches(entry, "srv01"));
        Assert.False(new AgentJobHistoryFilter(Server: "srv02").Matches(entry, "srv01"));
        Assert.False(new AgentJobHistoryFilter(Outcome: 0).Matches(entry, "srv01"));
    }

    private sealed class StaticConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4325.4", "RTM", "Developer Edition", "sa",
            EngineEdition: 3, AgentXpsEnabled: true);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode folder, Action<ObjectExplorerNodeDescriptor> onChild, CancellationToken cancellationToken = default)
        {
            var nodes = folder.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.AgentErrorLogs => AgentProperties.CreateErrorLogNodes([1]),
                _ => []
            };
            foreach (var node in nodes)
                onChild(node);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
