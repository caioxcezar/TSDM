using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-013 Proxies folder and New Proxy / Proxy Account Properties (General, Principals, References).</summary>
public class AgentProxyUiTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_ProxyPropertiesLoadsCredentialPrincipalsAndReferencesAndSavesGrants(bool dark)
    {
        var session = new ProxyFakeSession();
        var window = new MainWindow { Width = 1120, Height = 720, OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session) };
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            Update(window);
            var (root, _) = window.Explorer.ConnectServer(session);
            var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
            await window.Explorer.ExpandNodeAsync(agent);
            var folder = Assert.Single(agent.Children, child => child.FolderKind == ObjectExplorerFolderKind.AgentProxies);
            await window.Explorer.ExpandNodeAsync(folder);
            var cmdExec = Assert.Single(folder.Children, child => child.FolderKind == ObjectExplorerFolderKind.AgentProxySubsystem);
            await window.Explorer.ExpandNodeAsync(cmdExec);
            Update(window);
            var proxy = Assert.Single(cmdExec.Children);
            Assert.Equal("proxy", proxy.IconKey);
            window.Explorer.SelectedNode = proxy;
            Capture(window, dark ? "P-57-proxies-tree-dark.png" : "P-57-proxies-tree-light.png");
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var item = Assert.Single(view.BuildNodeContextMenuItems(proxy).OfType<MenuItem>(), item => item.Name == "ObjectExplorerProperties");
            item.Command!.Execute(item.CommandParameter);
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 1);
            var dialog = Assert.Single(window.OwnedWindows);
            await WaitUntilAsync(dialog, () => Any<TextBox>(dialog, "AgentProxyName") && Find<TextBox>(dialog, "AgentProxyName").Text == "Backup runner");

            Assert.Equal("Proxy Account Properties - Backup runner", dialog.Title);
            Assert.Equal("backup_cred", Find<ComboBox>(dialog, "AgentProxyCredential").SelectedItem);
            Assert.True(Find<CheckBox>(dialog, "AgentProxySubsystemCmdExec").IsChecked);
            Capture(dialog, dark ? "P-57-proxy-dark.png" : "P-57-proxy-light.png");

            Find<ListBox>(dialog, "TaskPages").SelectedIndex = 1;
            await WaitUntilAsync(dialog, () => Any<CheckBox>(dialog, "AgentProxyLogin0"));
            Assert.True(Find<CheckBox>(dialog, "AgentProxyLogin0").IsChecked);
            Find<CheckBox>(dialog, "AgentProxyMsdbRole2").IsChecked = true;
            Capture(dialog, dark ? "P-57-proxy-principals-dark.png" : "P-57-proxy-principals-light.png");

            Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2;
            await WaitUntilAsync(dialog, () => Any<Grid>(dialog, "AgentProxyReferences"));
            Assert.Contains(Find<Grid>(dialog, "AgentProxyReferences").Children.OfType<TextBlock>(), text => text.Text == "Copy files");

            Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => session.Scripts.Count == 1);
            Assert.Equal("EXEC msdb.dbo.sp_grant_login_to_proxy @proxy_name = N'Backup runner', @msdb_role = N'SQLAgentOperatorRole';\n",
                session.Scripts[0]);
        }
        finally
        {
            window.Close();
        }
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static bool Any<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Any(control => control.Name == name);

    private static void Capture(Window dialog, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
        if (string.IsNullOrEmpty(directory))
            return;
        Directory.CreateDirectory(directory);
        Update(dialog);
        var bounds = dialog.Bounds;
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height)), new Vector(96, 96));
        bitmap.Render(dialog);
        bitmap.Save(Path.Combine(directory, fileName), new PngBitmapEncoderOptions());
    }

    private static async Task WaitUntilAsync(TopLevel window, Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
            Update(window);
        }
        Assert.True(condition());
    }

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class ProxyFakeSession : IServerSession
    {
        public List<string> Scripts { get; } = [];
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: true);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.AgentProxies => AgentProxies.CreateFolders([new(3, AgentProxies.CmdExecSubsystem, "Backup runner", true)]),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task<TaskDialogSession<IAgentProxySession>> OpenAgentProxySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskDialogSession<IAgentProxySession>(new FakeProxySession(this),
                new TaskDialogConnection("srv01", "sa", "16.0.4135", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                CanAlter: true));

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class FakeProxySession(ProxyFakeSession owner) : IAgentProxySession
        {
            public Task<AgentProxyCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new AgentProxyCatalog(["backup_cred", "etl_cred"],
                [
                    new("etl", AgentProxyPrincipalKind.Login),
                    new("securityadmin", AgentProxyPrincipalKind.ServerRole),
                    new("SQLAgentOperatorRole", AgentProxyPrincipalKind.MsdbRole),
                    new("SQLAgentUserRole", AgentProxyPrincipalKind.MsdbRole)
                ]));

            public Task<AgentProxyDefinition?> LoadProxyAsync(string name, CancellationToken cancellationToken = default) =>
                Task.FromResult<AgentProxyDefinition?>(new AgentProxyDefinition
                {
                    Name = name,
                    CredentialName = "backup_cred",
                    Description = "Runs file copies",
                    Subsystems = [AgentProxies.CmdExecSubsystem],
                    Principals = [new("etl", AgentProxyPrincipalKind.Login)],
                    References = [new("Nightly", "Copy files")]
                });

            public Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
            {
                owner.Scripts.Add(script);
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
