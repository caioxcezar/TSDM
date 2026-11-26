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
using Xunit;

namespace Tsdm.UiTests;

public class ServerPropertiesDialogTests
{
    private static readonly ServerGeneralProperties SampleGeneral = new(
        Name: "srv01",
        Product: "Microsoft SQL Server Developer Edition (64-bit)",
        OperatingSystem: "Ubuntu 22.04.4 LTS",
        Platform: "Linux (x64)",
        Version: "16.0.4135.4",
        Language: "English (United States)",
        MemoryMb: 32768,
        Processors: 16,
        RootDirectory: "/var/opt/mssql",
        ServerCollation: "SQL_Latin1_General_CP1_CI_AS",
        IsClustered: false,
        IsHadrEnabled: false);

    [AvaloniaFact]
    public async Task DLG003_1_ServerPropertiesContextMenuOpensServerPropertiesOnGeneralPage()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        await harness.SelectServerRootAsync();

        var explorerView = harness.Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        var items = explorerView.BuildNodeContextMenuItems(harness.ServerRoot);
        var propertiesItem = items.OfType<MenuItem>().First(item => item.Name == "ObjectExplorerProperties");
        Assert.True(propertiesItem.Command!.CanExecute(null));

        propertiesItem.Command.Execute(null);
        await IdleAsync();

        var dialog = Assert.Single(harness.Window.OwnedWindows);
        Assert.Equal("Server Properties - srv01", dialog.Title);

        var pageList = Find<ListBox>(dialog, "TaskPages");
        Assert.Equal(0, pageList.SelectedIndex);
        Assert.IsType<ServerPropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_2_GeneralListsAllTwelveIdentityFieldsReadOnlyWithWarningStrip()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var page = Find<ServerPropertiesGeneralPage>(dialog, "ServerPropertiesGeneralPage");
        Assert.Equal(12, page.Entries.Count);

        var expectedLabels = new[]
        {
            "Name",
            "Product",
            "Operating System",
            "Platform",
            "Version",
            "Language",
            "Memory",
            "Processors",
            "Root Directory",
            "Server Collation",
            "Is Clustered",
            "Is HADR Enabled"
        };
        Assert.Equal(expectedLabels, page.Entries.Select(entry => entry.Label).ToArray());
        Assert.All(page.Entries, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));

        var byLabel = page.Entries.ToDictionary(entry => entry.Label, entry => entry.Value, StringComparer.Ordinal);
        Assert.Equal("srv01", byLabel["Name"]);
        Assert.Equal("Microsoft SQL Server Developer Edition (64-bit)", byLabel["Product"]);
        Assert.Equal("Ubuntu 22.04.4 LTS", byLabel["Operating System"]);
        Assert.Equal("Linux (x64)", byLabel["Platform"]);
        Assert.Equal("16.0.4135.4", byLabel["Version"]);
        Assert.Equal("English (United States)", byLabel["Language"]);
        Assert.Equal("32768 MB", byLabel["Memory"]);
        Assert.Equal("16", byLabel["Processors"]);
        Assert.Equal("/var/opt/mssql", byLabel["Root Directory"]);
        Assert.Equal("SQL_Latin1_General_CP1_CI_AS", byLabel["Server Collation"]);
        Assert.Equal("False", byLabel["Is Clustered"]);
        Assert.Equal("False", byLabel["Is HADR Enabled"]);

        var grid = Find<PropertyGrid>(dialog, "ServerPropertiesGeneralGrid");
        var textBoxes = grid.GetVisualDescendants().OfType<TextBox>().ToArray();
        Assert.NotEmpty(textBoxes);
        Assert.All(textBoxes, box => Assert.True(box.IsReadOnly));

        var warning = Find<TextBlock>(dialog, "ServerPropertiesGeneralWarningText");
        Assert.Contains("performance, security, and availability", warning.Text, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_3_PageListShowsAllEightPagesInOrder()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        var titles = pageList.Items
            .Cast<TaskDialogPage<IServerPropertiesSession>>()
            .Select(page => page.Title)
            .ToArray();

        Assert.Equal(
        [
            "General",
            "Memory",
            "Processors",
            "Security",
            "Connections",
            "Database Settings",
            "Advanced",
            "Permissions"
        ], titles);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_8_NonAdminLoginSeesAllPagesReadOnlyWithOkDisabled()
    {
        using var harness = new MainWindowHarness(canAlter: false, login: "app_reader");
        var dialog = await harness.OpenDialogAsync();

        var okButton = Find<Button>(dialog, "TaskOK");
        Assert.False(okButton.IsEnabled);

        var pageList = Find<ListBox>(dialog, "TaskPages");
        var pageContent = Find<ContentControl>(dialog, "TaskPageContent");
        Assert.True(pageList.IsEnabled);

        for (var i = 0; i < pageList.ItemCount; i++)
        {
            pageList.SelectedIndex = i;
            await IdleAsync();

            var content = Assert.IsAssignableFrom<Control>(pageContent.Content);
            Assert.True(content.IsVisible);
            Assert.False(content.IsEffectivelyEnabled);
            Assert.False(okButton.IsEnabled);
        }

        // Verify the General page values are still populated for restricted logins.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        var generalPage = Find<ServerPropertiesGeneralPage>(dialog, "ServerPropertiesGeneralPage");
        Assert.Equal(12, generalPage.Entries.Count);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG002_7_10_OpeningServerPropertiesTwiceReusesExistingDialog()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var first = await harness.OpenDialogAsync();

        harness.Window.Commands["NodeProperties"].Execute(null);
        await IdleAsync();

        var single = Assert.Single(harness.Window.OwnedWindows);
        Assert.Same(first, single);

        first.Close();
        await IdleAsync();

        harness.Window.Commands["NodeProperties"].Execute(null);
        await IdleAsync();
        var reopened = Assert.Single(harness.Window.OwnedWindows);
        Assert.NotSame(first, reopened);
        reopened.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG003_CapturesLightAndDarkScreenshots(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness(canAlter: true);
            var dialog = await harness.OpenDialogAsync();
            try
            {
                var directory = Environment.GetEnvironmentVariable("TSDM_D06_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(directory, $"D-06-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                dialog.Close();
            }
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private sealed class MainWindowHarness : IDisposable
    {
        public MainWindowHarness(bool canAlter, string login = "sa")
        {
            Session = new FakeServerPropertiesSession(SampleGeneral);
            Window = new MainWindow();
            Window.OpenServerPropertiesSession = (_, _) => Task.FromResult(
                new TaskDialogSession<IServerPropertiesSession>(
                    Session,
                    new TaskDialogConnection("srv01", login, "16.0.4135.4", "Developer Edition (64-bit)", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                    CanAlter: canAlter));

            var connection = new FakeExplorerConnection(login);
            var (root, _) = Window.Explorer.ConnectServer(connection);
            ServerRoot = root;

            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public MainWindow Window { get; }
        public ObjectExplorerNode ServerRoot { get; }
        public FakeServerPropertiesSession Session { get; }

        public async Task SelectServerRootAsync()
        {
            Window.Explorer.SelectedNode = ServerRoot;
            await IdleAsync();
        }

        public async Task<Window> OpenDialogAsync()
        {
            await SelectServerRootAsync();
            Window.Commands["NodeProperties"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows);
        }

        public void Dispose() => Window.Close();
    }

    private sealed class FakeServerPropertiesSession(ServerGeneralProperties general) : IServerPropertiesSession
    {
        public Task<ServerGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(general);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerConnection(string login) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", login);

        public ServerFacts Facts { get; } = new("srv01", "16.0.4135.4", login);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
