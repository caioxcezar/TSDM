using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 §4, §6 and Proxy Account Properties: Proxies folder, proxy menu, validation and the saved script.</summary>
public class AgentProxiesTests
{
    private static readonly AgentProxyDefinition Backup = new()
    {
        Name = "Backup runner",
        CredentialName = "backup_cred",
        Description = "Runs file copies",
        Subsystems = [AgentProxies.CmdExecSubsystem],
        Principals = [new("etl", AgentProxyPrincipalKind.Login), new("SQLAgentOperatorRole", AgentProxyPrincipalKind.MsdbRole)]
    };

    [Fact]
    public async Task P2013_4_ProxiesFolderListsProxiesAToZWithMenuAndDefaultAction()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new ProxyConnection());
        var agent = ObjectExplorerModel.FindAgentNode(root)!;
        await model.ExpandNodeAsync(agent);
        var folder = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.AgentProxies);
        await model.ExpandNodeAsync(folder);

        Assert.Equal(["archive", "Backup runner"], folder.Children.Select(child => child.Text));
        Assert.Equal("proxy.disabled", ObjectExplorerIcons.KeyFor(folder.Children[0].Kind));
        Assert.Equal("proxy", ObjectExplorerIcons.KeyFor(folder.Children[1].Kind));
        Assert.Equal(
            ["New Proxy...", "---", "Script Proxy as", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            ObjectExplorerContextMenuBuilder.Build(folder.Children[1]).Select(item => item.DefaultLabel));
        Assert.Equal(ObjectExplorerContextMenuBuilder.AgentProxyPropertiesCommandName,
            ObjectExplorerContextMenuBuilder.GetDefaultAction(folder.Children[1])?.CommandName);
    }

    [Fact]
    public void P2013_NewProxyScriptAddsTheProxyThenGrantsSubsystemsAndPrincipals()
    {
        Assert.Equal("""
            EXEC msdb.dbo.sp_add_proxy @proxy_name = N'Backup runner',
                @credential_name = N'backup_cred',
                @enabled = 1,
                @description = N'Runs file copies';
            EXEC msdb.dbo.sp_grant_proxy_to_subsystem @proxy_name = N'Backup runner', @subsystem_name = N'CmdExec';
            EXEC msdb.dbo.sp_grant_login_to_proxy @proxy_name = N'Backup runner', @login_name = N'etl';
            EXEC msdb.dbo.sp_grant_login_to_proxy @proxy_name = N'Backup runner', @msdb_role = N'SQLAgentOperatorRole';

            """.ReplaceLineEndings("\n"), AgentProxies.BuildScript(null, Backup));
    }

    [Fact]
    public void P2013_ChangingAProxyUpdatesItAndGrantsOrRevokesOnlyTheDifferences()
    {
        var edited = Backup with
        {
            Name = "Backup's runner",
            Subsystems = [],
            Principals = [new("etl", AgentProxyPrincipalKind.Login), new("securityadmin", AgentProxyPrincipalKind.ServerRole)]
        };
        Assert.Equal("""
            EXEC msdb.dbo.sp_update_proxy @proxy_name = N'Backup runner',
                @new_name = N'Backup''s runner',
                @credential_name = N'backup_cred',
                @enabled = 1,
                @description = N'Runs file copies';
            EXEC msdb.dbo.sp_revoke_proxy_from_subsystem @proxy_name = N'Backup''s runner', @subsystem_name = N'CmdExec';
            EXEC msdb.dbo.sp_revoke_login_from_proxy @proxy_name = N'Backup''s runner', @name = N'SQLAgentOperatorRole';
            EXEC msdb.dbo.sp_grant_login_to_proxy @proxy_name = N'Backup''s runner', @fixed_server_role = N'securityadmin';

            """.ReplaceLineEndings("\n"), AgentProxies.BuildScript(Backup, edited));
        Assert.Empty(AgentProxies.BuildScript(Backup, Backup with { References = [new("Nightly", "Copy")] }));
        Assert.Equal(Backup, Backup with { Principals = [.. Backup.Principals.Reverse()] });
    }

    [Fact]
    public void P2013_ProxyValidationNamesTheFirstProblem()
    {
        Assert.Null(AgentProxies.Validate(null, Backup));
        Assert.Equal("AgentProxyNameRequired", AgentProxies.Validate(null, Backup with { Name = "" }));
        Assert.Equal("AgentProxyCredentialRequired", AgentProxies.Validate(null, Backup with { CredentialName = "" }));
        Assert.Null(AgentProxies.Validate(null, Backup with { Description = "" }));
        Assert.Equal("AgentProxyDescriptionCannotBeCleared", AgentProxies.Validate(Backup, Backup with { Description = " " }));
    }

    private sealed class ProxyConnection : IObjectExplorerConnection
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
                ObjectExplorerFolderKind.AgentProxies => AgentProxies.CreateNodes([new("Backup runner", true), new("archive", false)]),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
