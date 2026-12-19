using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class StandardReportViewerUiTests
{
    [AvaloniaFact]
    public async Task P2016_7_ContextMenuHasStandardReportsAndNoCustomReportsEntry()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var (server, sales) = await ConnectAsync(window, new ReportServerSession());
            foreach (var (node, scope) in new[] { (server, ReportScope.Server), (sales, ReportScope.Database) })
            {
                window.Explorer.SelectedNode = node;
                var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
                var items = explorerView.BuildNodeContextMenuItems(node).OfType<MenuItem>().ToArray();
                var reports = Assert.Single(items, item => item.Name == "ObjectExplorerReports");
                Assert.Equal("Reports", reports.Header);
                var standard = Assert.IsType<MenuItem>(Assert.Single(reports.Items));
                Assert.Equal("Standard Reports", standard.Header);
                var entries = standard.Items.OfType<MenuItem>().ToArray();
                Assert.Equal(StandardReportCatalog.For(scope).Where(report => !report.RequiresDefaultTrace)
                        .Select(report => ((DesktopApp)Application.Current!).Language[report.Title]),
                    entries.Select(entry => entry.Header as string));
                Assert.All(entries, entry => Assert.True(entry.Command!.CanExecute(entry.CommandParameter)));
                Assert.DoesNotContain(Flatten(items), item => (item.Header as string ?? string.Empty)
                    .Contains("Custom Reports", StringComparison.Ordinal));
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2016_4_RefreshUpdatesTheTimestampAndData()
    {
        var times = new Queue<DateTime>([new DateTime(2026, 11, 15, 14, 2, 11), new DateTime(2026, 11, 15, 14, 5, 42)]);
        var runs = 0;
        var window = new MainWindow
        {
            RunStandardReport = (_, definition, context, _) =>
            {
                runs++;
                return Task.FromResult(TopConnections(times.Dequeue(), runs == 1 ? ["sa", "app"] : ["sa", "app", "etl"]));
            }
        };
        window.Show();
        try
        {
            var (server, _) = await ConnectAsync(window, new ReportServerSession());
            window.Explorer.SelectedNode = server;
            window.Commands[ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName].Execute("ActivityTopConnections");
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ReportDocumentView>());
            var first = new DateTime(2026, 11, 15, 14, 2, 11).ToString("G", System.Globalization.CultureInfo.CurrentCulture);
            Assert.Equal($"Activity - Top Connections - {first} - srv01", FindTab(window, view).Title);
            Assert.Equal($"on srv01 at {first}", view.SubtitleText.Text);
            Assert.Equal(2, TableRows(view));
            Assert.Contains(Texts(view), text => text.Contains("Connections: 2", StringComparison.Ordinal));
            Assert.Single(view.GetVisualDescendants().OfType<ReportPieChart>());

            // P2-016 §8: F5 inside the report refreshes it.
            view.RefreshButton.Focus();
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Update(window);

            var second = new DateTime(2026, 11, 15, 14, 5, 42).ToString("G", System.Globalization.CultureInfo.CurrentCulture);
            Assert.Equal(2, runs);
            Assert.Equal($"Activity - Top Connections - {second} - srv01", FindTab(window, view).Title);
            Assert.Equal($"on srv01 at {second}", view.SubtitleText.Text);
            Assert.Equal(3, TableRows(view));
            Assert.Contains(Texts(view), text => text.Contains("Connections: 3", StringComparison.Ordinal));

            // The toolbar Refresh button re-runs the queries, too.
            times.Enqueue(new DateTime(2026, 11, 15, 14, 9, 0));
            view.RefreshButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal(3, runs);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "P-44");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2016_2_DiskUsageShowsTotalsTwoPieChartsAndTheFilesTable()
    {
        ReportContext? ran = null;
        var window = new MainWindow
        {
            RunStandardReport = (_, definition, context, _) =>
            {
                ran = context;
                return Task.FromResult(new ReportData(new DateTime(2026, 11, 15, 14, 2, 11), new Dictionary<string, ReportTable>
                {
                    ["summary"] = new(["total_mb", "data_mb", "log_mb"], [[24.00m, 16.00m, 8.00m]]),
                    ["dataSpace"] = new(["label", "mb"], [["ReportSpaceUsed", 10.25m], ["ReportSpaceUnused", 5.75m]]),
                    ["logSpace"] = new(["label", "mb"], [["ReportSpaceUsed", 1.50m], ["ReportSpaceUnused", 6.50m]]),
                    ["files"] = new(["filegroup_name", "logical_name", "physical_name", "type_desc", "reserved_mb", "used_mb"],
                    [
                        ["PRIMARY", "Sales", "/var/opt/mssql/data/Sales.mdf", "ROWS", 16.00m, 10.25m],
                        ["", "Sales_log", "/var/opt/mssql/data/Sales_log.ldf", "LOG", 8.00m, 1.50m]
                    ])
                }));
            }
        };
        window.Show();
        try
        {
            var (_, sales) = await ConnectAsync(window, new ReportServerSession());
            window.Explorer.SelectedNode = sales;
            window.Commands[ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName].Execute("DiskUsage");
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ReportDocumentView>());
            Assert.Equal("Sales", ran?.Database);
            Assert.Equal(2, view.GetVisualDescendants().OfType<ReportPieChart>().Count());
            Assert.Equal(2, view.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "ReportTable3").RowDefinitions.Count - 1);
            var texts = Texts(view).ToArray();
            Assert.Contains(texts, text => text.Contains("Used", StringComparison.Ordinal));
            Assert.Contains(texts, text => text.Contains("Unused", StringComparison.Ordinal));
            Assert.DoesNotContain(texts, text => text.Contains("ReportSpaceUsed", StringComparison.Ordinal));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "P-45-disk-usage");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2016_4_ServerDashboardShowsServerFactsCpuByDatabaseAndConfiguration()
    {
        var window = new MainWindow
        {
            RunStandardReport = (_, definition, context, _) => Task.FromResult(new ReportData(new DateTime(2026, 11, 15, 14, 2, 11),
                new Dictionary<string, ReportTable>
                {
                    ["summary"] = new(["server_name", "product_version", "edition", "sqlserver_start_time", "cpu_count", "scheduler_count",
                        "physical_memory_mb", "database_count"],
                        [["srv01", "16.0.4135.4", "Developer Edition (64-bit)", new DateTime(2026, 11, 15, 8, 0, 0), 8, 8, 15872.25m, 6]]),
                    ["cpuByDatabase"] = new(["database_name", "cpu_ms"], [["Sales", 5200L], ["master", 1800L], ["msdb", 600L]]),
                    ["configuration"] = new(["name", "configured_value", "value_in_use", "is_dynamic", "is_advanced"],
                    [
                        ["backup compression default", "1", "1", 1, 0],
                        ["max degree of parallelism", "4", "4", 1, 1],
                        ["max server memory (MB)", "8192", "8192", 1, 1]
                    ])
                }))
        };
        window.Show();
        try
        {
            var (server, _) = await ConnectAsync(window, new ReportServerSession());
            window.Explorer.SelectedNode = server;
            window.Commands[ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName].Execute("ServerDashboard");
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ReportDocumentView>());
            Assert.StartsWith("Server Dashboard - ", FindTab(window, view).Title, StringComparison.Ordinal);
            Assert.Single(view.GetVisualDescendants().OfType<ReportPieChart>());
            Assert.Equal(3, view.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "ReportTable2").RowDefinitions.Count - 1);
            Assert.Contains(Texts(view), text => text.Contains("Developer Edition (64-bit)", StringComparison.Ordinal));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "P-46-server-dashboard");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2016_5_LoginWithoutPermissionSeesAnExplanatoryMessage()
    {
        var window = new MainWindow
        {
            RunStandardReport = (_, _, _, _) => Task.FromResult(ReportData.Denied(DateTime.Now,
                "VIEW SERVER STATE permission was denied on object 'server', database 'master'."))
        };
        window.Show();
        try
        {
            var (_, sales) = await ConnectAsync(window, new ReportServerSession());
            window.Explorer.SelectedNode = sales;
            window.Commands[ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName].Execute("IndexUsageStatistics");
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ReportDocumentView>());
            Assert.Equal("Index Usage Statistics", view.TitleText.Text);
            Assert.Equal("[Sales]", view.DatabaseText.Text);
            Assert.NotNull(view.MessageText);
            Assert.True(view.MessageText!.IsVisible);
            Assert.Equal("This report needs the VIEW SERVER STATE permission, which the current login does not have. " +
                "Ask an administrator to grant it, then select Refresh. Server message: VIEW SERVER STATE permission was " +
                "denied on object 'server', database 'master'.", view.MessageText.Text);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Grid>(), grid => grid.Name?.StartsWith("ReportTable", StringComparison.Ordinal) == true);
            Assert.True(view.RefreshButton.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2016_6_ExportToHtmlWritesASelfContainedFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tsdm-report-{Guid.NewGuid():N}.html");
        FilePickerSaveOptions? asked = null;
        await File.WriteAllTextAsync(path, "previous content that is longer than nothing");
        var window = new MainWindow
        {
            RunStandardReport = (_, _, _, _) => Task.FromResult(TopConnections(new DateTime(2026, 11, 15, 14, 2, 11), ["sa", "<app>"]))
        };
        window.PickSaveFile = async options =>
        {
            asked = options;
            return await window.StorageProvider.TryGetFileFromPathAsync(path);
        };
        window.Show();
        try
        {
            var (server, _) = await ConnectAsync(window, new ReportServerSession());
            window.Explorer.SelectedNode = server;
            window.Commands[ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName].Execute("ActivityTopConnections");
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ReportDocumentView>());

            Assert.Equal(["HTML...", "PDF...", "CSV (tables only)..."], view.ExportMenu.Items.OfType<MenuItem>().Select(item => item.Header as string));
            await view.ExportAsync(ReportExportKind.Html);

            Assert.Equal("Activity - Top Connections.html", asked!.SuggestedFileName);
            var html = await File.ReadAllTextAsync(path);
            Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
            Assert.Contains("<style>", html, StringComparison.Ordinal);
            Assert.Contains("<svg", html, StringComparison.Ordinal);
            Assert.Contains("&lt;app&gt;", html, StringComparison.Ordinal);
            foreach (var external in new[] { "<script", "<link", "<img", " src=", " href=", "url(" })
                Assert.DoesNotContain(external, html, StringComparison.OrdinalIgnoreCase);

            await view.ExportAsync(ReportExportKind.Csv);
            var csv = await File.ReadAllBytesAsync(path);
            Assert.Equal([0xEF, 0xBB, 0xBF], csv[..3]);
            // The CSV uses the regional list separator, the same rule as the results grid.
            var separator = GridResultExport.CsvSeparator(CultureInfo.CurrentCulture);
            Assert.StartsWith($"Top Connections\r\nLogin Name{separator}Host Name{separator}",
                System.Text.Encoding.UTF8.GetString(csv[3..]), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task P2016_5_TableHeaderSortsAndLoadingCanBeCanceled()
    {
        var pending = new TaskCompletionSource<ReportData>();
        CancellationToken token = default;
        var window = new MainWindow
        {
            RunStandardReport = (_, _, _, cancellationToken) =>
            {
                token = cancellationToken;
                return pending.Task.WaitAsync(cancellationToken);
            }
        };
        window.Show();
        try
        {
            var (server, _) = await ConnectAsync(window, new ReportServerSession());
            window.Explorer.SelectedNode = server;
            window.Commands[ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName].Execute("ActivityTopConnections");
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ReportDocumentView>());
            Assert.True(view.LoadingPanel.IsVisible);
            Assert.False(view.RefreshButton.IsEnabled);

            view.CancelButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.True(token.IsCancellationRequested);
            Assert.False(view.LoadingPanel.IsVisible);
            Assert.Equal("The report was canceled. Select Refresh to run it again.", view.MessageText?.Text);

            pending = new TaskCompletionSource<ReportData>();
            pending.SetResult(TopConnections(DateTime.Now, ["b", "c", "a"]));
            await view.RefreshAsync();
            Update(window);
            var table = view.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "ReportTable2");
            var header = table.Children.OfType<Button>().First();
            header.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal(["a", "b", "c"], FirstColumn(view));
            view.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "ReportTable2")
                .Children.OfType<Button>().First().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal(["c", "b", "a"], FirstColumn(view));

            // Closing the tab cancels a running load.
            pending = new TaskCompletionSource<ReportData>();
            _ = view.RefreshAsync();
            var (factory, _) = GetDock(window);
            factory.CloseDockable(FindTab(window, view));
            Update(window);
            Assert.True(token.IsCancellationRequested);
        }
        finally
        {
            window.Close();
        }
    }

    private static ReportData TopConnections(DateTime timestamp, string[] logins) => new(timestamp, new Dictionary<string, ReportTable>
    {
        ["summary"] = new(["connection_count", "login_count", "host_count"], [[logins.Length, logins.Length, 1]]),
        ["byLogin"] = new(["login_name", "connection_count"], [.. logins.Select(login => (IReadOnlyList<object?>)[login, 1])]),
        ["connections"] = new(["login_name", "host_name", "program_name", "connection_count", "reads", "writes", "first_connect_time"],
            [.. logins.Select(login => (IReadOnlyList<object?>)[login, "host", "tsdm", 1, 10L, 2L, timestamp])])
    });

    private static int TableRows(ReportDocumentView view) =>
        view.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "ReportTable2").RowDefinitions.Count - 1;

    private static string[] FirstColumn(ReportDocumentView view) =>
        [.. view.GetVisualDescendants().OfType<Grid>().Single(grid => grid.Name == "ReportTable2").Children
            .OfType<SelectableTextBlock>().Where(cell => Grid.GetColumn(cell) == 0).OrderBy(Grid.GetRow).Select(cell => cell.Text ?? string.Empty)];

    private static IEnumerable<string> Texts(ReportDocumentView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Inlines?.Text ?? text.Text ?? string.Empty);

    private static IEnumerable<MenuItem> Flatten(IEnumerable<MenuItem> items) =>
        items.SelectMany(item => Flatten(item.Items.OfType<MenuItem>()).Prepend(item));

    private static async Task<(ObjectExplorerNode Server, ObjectExplorerNode Sales)> ConnectAsync(MainWindow window, ReportServerSession session)
    {
        var language = ((DesktopApp)Application.Current!).Language;
        var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
        Update(window);
        var databases = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databases);
        Update(window);
        return (root, databases.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Database));
    }

    private static (ShellDockFactory Factory, IRootDock Layout) GetDock(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        return ((ShellDockFactory)host.Factory!, (IRootDock)host.Layout!);
    }

    private static Document FindTab(MainWindow window, ReportDocumentView view)
    {
        var (factory, layout) = GetDock(window);
        return Assert.IsType<Document>(Assert.Single(factory.GetOpenDocuments(layout), doc => doc.Content == view));
    }

    private static void Capture(MainWindow window, string captureDir, string prefix)
    {
        Directory.CreateDirectory(captureDir);
        window.Width = 1100;
        window.Height = 640;
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            window.RequestedThemeVariant = variant;
            Update(window);
            Update(window);
            using var bitmap = new RenderTargetBitmap(new PixelSize(1100, 640), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(captureDir, $"{prefix}-{suffix}.png"), new PngBitmapEncoderOptions());
        }
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class ReportServerSession : IServerSession
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", Database: "master");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
                onChild(new ObjectExplorerNodeDescriptor("Db:Sales", "Sales", ObjectExplorerNodeKind.Database,
                    ObjectExplorerFolderKind.Database, HasLazyChildren: true, DatabaseName: "Sales"));
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
