using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Tsdm.UiTests.MainWindowTests))]

namespace Tsdm.UiTests;

public class MainWindowTests
{
    public static AppBuilder BuildAvaloniaApp()
    {
        // Most UI tests only need an editor; SH-003 tests opt back into DLG-001 per window.
        MainWindow.OpenDisconnectedNewQueryByDefault = true;
        // Connection-flow tests drive the classic DLG-001 controls; P2-017 tests opt into the setting per window.
        MainWindow.ConnectionExperienceOverrideByDefault = ConnectionExperienceOption.Classic;
        var useSkia = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TSDM_USE_SKIA"));
        var builder = AppBuilder.Configure(() => new DesktopApp(null, language: new Localizer(
                CultureInfo.GetCultureInfo("en"), viewResources: [LocalizationTests.FixtureStrings, DesktopApp.AppStrings])));
        if (useSkia)
            builder = builder.UseSkia();
        return builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = !useSkia });
    }

    [AvaloniaFact]
    public void SH001_EmptyWindow_DisplaysOnlyTsdmBranding()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Assert.Contains(window.Title, new[] { "TSDM", "TSDM (Administrator)" });
            var text = window.GetVisualDescendants().OfType<Control>().SelectMany(control =>
                new[] { AutomationProperties.GetName(control), (control as TextBlock)?.Text,
                    (control as ContentControl)?.Content as string }).Append(window.Title);
            foreach (var value in text.OfType<string>())
            {
                foreach (var name in new[] { "Microsoft", "SQL Server Management Studio", "SSMS" })
                    Assert.DoesNotContain(name, value, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SH001_FirstLaunchShowsDefaultSizeMenuStandardToolbarExplorerAndReady()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(new Size(1280, 800), window.ClientSize);
            Assert.Equal(800, window.MinWidth);
            Assert.Equal(500, window.MinHeight);
            var controls = window.GetVisualDescendants().OfType<Control>().ToArray();
            Assert.Contains(controls, control => control is Menu);
            Assert.Contains(controls, control => AutomationProperties.GetName(control) == "Standard toolbar");
            Assert.Contains(controls.OfType<TextBlock>(), text => text.Text == "Ready");
            var explorer = Assert.Single(controls.OfType<TreeView>());
            Assert.InRange(explorer.Bounds.Width, 290, 310);
            Assert.InRange(explorer.TranslatePoint(default, window)!.Value.X, 0, 5);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH001_ActiveDockDocumentUpdatesTitleOnSelectionModificationAndClose()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var product = window.Title;
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = host.Factory!;
            var dock = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, item => item.Id == "documents"));
            var query = new Document { Id = "query", Title = "SQLQuery1.sql" };
            query.SetValue(MainWindow.QueryTitleProperty, new QueryWindowTitle("srv01", "Sales", false));
            factory.AddDockable(dock, query);
            factory.SetActiveDockable(query);
            Assert.Equal($"SQLQuery1.sql - srv01.Sales - {product}", window.Title);

            query.SetValue(MainWindow.QueryTitleProperty, new QueryWindowTitle("srv01", "Sales", true));
            Assert.Equal($"SQLQuery1.sql - srv01.Sales* - {product}", window.Title);

            var other = new Document { Id = "other", Title = "Options" };
            factory.AddDockable(dock, other);
            factory.SetActiveDockable(other);
            Assert.Equal($"Options - {product}", window.Title);

            factory.RemoveDockable(other, collapse: true);
            factory.RemoveDockable(query, collapse: true);
            Assert.Equal(product, window.Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH001_WindowSizePositionAndMaximizedStateSurviveRestart(bool maximized)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings) { Width = 960, Height = 620 };
            window.Show();
            window.Position = new PixelPoint(64, 48);
            if (maximized)
                window.WindowState = WindowState.Maximized;
            window.Close();

            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            Assert.Equal(new WindowPlacement(960, 620, 64, 48, maximized),
                reloaded.Get(SettingsStore.MainWindowPlacement));
            var restored = new MainWindow(settings: reloaded);
            restored.Show();
            try
            {
                Assert.Equal(maximized ? WindowState.Maximized : WindowState.Normal, restored.WindowState);
                restored.WindowState = WindowState.Normal;
                Assert.Equal(new Size(960, 620), restored.ClientSize);
                Assert.Equal(new PixelPoint(64, 48), restored.Position);
            }
            finally { restored.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public async Task SH001_2_DefaultStartupOptionOpensConnectDialogOnTopOfMainWindowAtLaunch()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings, runStartup: true)
            {
                OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                    new FakeStartupServerSession(profile))
            };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
                Assert.True(dialog.IsVisible);
                Assert.Equal("Connect to Server", dialog.Title);

                Find<TextBox>(dialog, "ServerName").Text = "srv01";
                Find<TextBox>(dialog, "Login").Text = "sa";
                Find<TextBox>(dialog, "Password").Text = "secret";
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Find<Button>(dialog, "Connect").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, dialog);

                Assert.Empty(window.OwnedWindows);
                var root = Assert.Single(window.Explorer.Roots);
                Assert.Equal("srv01 (SQL Server 16.0.4135 - sa)", root.Text);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public async Task SH001_3_CancelingStartupConnectDialogLeavesEmptyMainWindowWithTsdmTitle()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings, runStartup: true);
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
                Find<Button>(dialog, "Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, dialog);

                Assert.True(window.IsVisible);
                Assert.Empty(window.OwnedWindows);
                Assert.Empty(window.Explorer.Roots);
                Assert.Empty(FindDock(window).VisibleDockables!);
                Assert.Contains(window.Title, new[] { "TSDM", "TSDM (Administrator)" });
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public void SH001_4_EmptyEnvironmentStartupOptionOpensNoDialogAtLaunch()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            settings.Set(SettingsStore.StartupOpenObjectExplorer, false);
            var window = new MainWindow(settings: settings, runStartup: true);
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                Assert.True(window.IsVisible);
                Assert.Empty(window.OwnedWindows);
                Assert.Empty(window.Explorer.Roots);
                Assert.Empty(FindDock(window).VisibleDockables!);
                Assert.Contains(window.Title, new[] { "TSDM", "TSDM (Administrator)" });
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaTheory]
    [InlineData(true, false, false, false, true, false)]
    [InlineData(false, true, false, false, false, true)]
    [InlineData(false, true, true, false, true, true)]
    [InlineData(false, false, true, true, true, false)]
    public async Task SH001_7_StartupCheckBoxesShowOneConnectDialogThenEverythingChecked(
        bool defaults, bool queryWindow, bool objectExplorer, bool activityMonitor,
        bool expectsExplorerRoot, bool expectsQueryDocument)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            if (!defaults)
            {
                settings.Set(SettingsStore.StartupOpenQueryWindow, queryWindow);
                settings.Set(SettingsStore.StartupOpenObjectExplorer, objectExplorer);
                settings.Set(SettingsStore.StartupOpenActivityMonitor, activityMonitor);
            }

            var canceledWindow = new MainWindow(settings: settings, runStartup: true);
            canceledWindow.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var canceledDialog = Assert.IsType<ConnectDialog>(Assert.Single(canceledWindow.OwnedWindows));
                Find<Button>(canceledDialog, "Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(canceledWindow, canceledDialog);
                Assert.Empty(canceledWindow.Explorer.Roots);
                Assert.Empty(FindDock(canceledWindow).VisibleDockables!);
                Assert.Contains(canceledWindow.Title, new[] { "TSDM", "TSDM (Administrator)" });
            }
            finally { canceledWindow.Close(); }

            var connectedWindow = new MainWindow(settings: settings, runStartup: true)
            {
                OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                    new FakeStartupServerSession(profile)),
                OpenQuerySession = (profile, _, _, _) => Task.FromResult<IQuerySession>(
                    new FakeStartupQuerySession(profile.Server, profile.Login, 51))
            };
            connectedWindow.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var dialog = Assert.IsType<ConnectDialog>(Assert.Single(connectedWindow.OwnedWindows));
                Find<TextBox>(dialog, "ServerName").Text = "srv01";
                Find<TextBox>(dialog, "Login").Text = "sa";
                Find<TextBox>(dialog, "Password").Text = "secret";
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Find<Button>(dialog, "Connect").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(connectedWindow, dialog);
                Dispatcher.UIThread.RunJobs();

                if (expectsExplorerRoot)
                    Assert.Single(connectedWindow.Explorer.Roots);
                else
                    Assert.Empty(connectedWindow.Explorer.Roots);

                var dock = FindDock(connectedWindow);
                if (expectsQueryDocument)
                {
                    var document = Assert.IsType<Document>(Assert.Single(dock.VisibleDockables!));
                    Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (51))", document.Title);
                    Assert.StartsWith("SQLQuery1.sql - srv01.Sales - TSDM", connectedWindow.Title, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Empty(dock.VisibleDockables!);
                }
            }
            finally { connectedWindow.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static async Task WaitForDialogCloseAsync(MainWindow window, Window dialog)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (dialog.IsVisible || window.OwnedWindows.Contains(dialog))
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class FakeStartupServerSession(ConnectionProfile profile) : IServerSession
    {
        public ConnectionProfile Profile { get; } = profile;
        public ServerFacts Facts { get; } = new(profile.Server, "16.0.4135", profile.Login, Database: "Sales");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeStartupQuerySession(Profile.Server, Profile.Login, 51));

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeStartupQuerySession(string server, string login, int spid) : IQuerySession
    {
        public string Server => server;
        public string Login => login;
        public int Spid => spid;
        public string Database => "Sales";

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeStartupQuerySession(server, login, spid + 1));

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
