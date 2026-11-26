using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class GenerateScriptsWizardTests
{
    [AvaloniaFact]
    public async Task DLG009_1_DatabaseTasksGenerateScriptsOpensWizardWithFiveSteps()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, catalog) = CreateWindow();
        window.Show();
        try
        {
            var sales = await ConnectAndSelectSalesAsync(window, session);
            var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var menuItems = explorerView.BuildNodeContextMenuItems(sales);
            var tasks = Assert.Single(menuItems.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTasks");
            var generateScripts = Assert.Single(
                tasks.Items.OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerGenerateScripts");

            Assert.True(generateScripts.IsEnabled);
            Assert.NotNull(generateScripts.Command);
            Assert.True(generateScripts.Command!.CanExecute(null));
            generateScripts.Command.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<WizardWindow>().Any());

            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            Assert.Equal("Generate Scripts", wizard.Title);
            Assert.Equal(
                ["Introduction", "Choose Objects", "Set Scripting Options", "Summary", "Save Scripts"],
                GetStepTitles(wizard));
            AssertCurrentStep(wizard, "Introduction");

            // Ensure no reference-app branding in Introduction text.
            var texts = wizard.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToArray();
            Assert.Contains(texts, t => t.Contains("Generate scripts for database objects.", StringComparison.Ordinal));
            Assert.DoesNotContain(texts, t => t.Contains("Database Engine", StringComparison.Ordinal));

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
            Assert.Equal("Sales", catalog.RequestedDatabase);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_2_DoNotShowThisPageAgainStartsLaterRunsAtChooseObjects()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);

            // First run: starts at Introduction.
            var wizard1 = await OpenGenerateScriptsWizardAsync(window);
            AssertCurrentStep(wizard1, "Introduction");

            var skipCheck = Find<CheckBox>(wizard1, "GenerateScriptsSkipIntroduction");
            Assert.False(skipCheck.IsChecked == true);
            skipCheck.IsChecked = true;
            Update(wizard1);

            Click(Find<Button>(wizard1, "WizardCancel"));
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<WizardWindow>().Any());

            // Second run: starts at Choose Objects, with all 5 steps still listed.
            var wizard2 = await OpenGenerateScriptsWizardAsync(window);
            Assert.Equal(
                ["Introduction", "Choose Objects", "Set Scripting Options", "Summary", "Save Scripts"],
                GetStepTitles(wizard2));
            AssertCurrentStep(wizard2, "Choose Objects");

            // User can still navigate back to Introduction via Previous.
            var previous = Find<Button>(wizard2, "WizardPrevious");
            Assert.True(previous.IsEnabled);
            Click(previous);
            Update(wizard2);
            AssertCurrentStep(wizard2, "Introduction");

            Click(Find<Button>(wizard2, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_3_SpecificObjectsWithNothingCheckedDisablesNext()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);

            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            AssertCurrentStep(wizard, "Choose Objects");

            var entireRadio = Find<RadioButton>(wizard, "GenerateScriptsEntireDatabase");
            var specificRadio = Find<RadioButton>(wizard, "GenerateScriptsSpecificObjects");
            var tree = Find<TreeView>(wizard, "GenerateScriptsObjectTree");
            var selectAll = Find<Button>(wizard, "GenerateScriptsSelectAll");
            var deselectAll = Find<Button>(wizard, "GenerateScriptsDeselectAll");
            var next = Find<Button>(wizard, "WizardNext");

            await WaitUntilAsync(wizard, () => tree.Items.Count == 3);

            // Entire database is default: tree and buttons disabled, Next enabled.
            Assert.True(entireRadio.IsChecked == true);
            Assert.False(tree.IsEnabled);
            Assert.False(selectAll.IsEnabled);
            Assert.False(deselectAll.IsEnabled);
            Assert.True(next.IsEnabled);

            // Switch to Select specific database objects with nothing checked: Next disabled.
            specificRadio.IsChecked = true;
            Update(wizard);
            Assert.True(tree.IsEnabled);
            Assert.True(selectAll.IsEnabled);
            Assert.True(deselectAll.IsEnabled);
            Assert.False(next.IsEnabled);

            // Select All enables Next; Deselect All disables Next again.
            Click(selectAll);
            Update(wizard);
            Assert.True(next.IsEnabled);

            Click(deselectAll);
            Update(wizard);
            Assert.False(next.IsEnabled);

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_4_CheckingTablesChecksAllAndUncheckingOneMakesParentTriState()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);

            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);

            var specificRadio = Find<RadioButton>(wizard, "GenerateScriptsSpecificObjects");
            var tree = Find<TreeView>(wizard, "GenerateScriptsObjectTree");
            var next = Find<Button>(wizard, "WizardNext");
            await WaitUntilAsync(wizard, () => tree.Items.Count == 3);

            specificRadio.IsChecked = true;
            Update(wizard);
            Assert.False(next.IsEnabled);

            var tablesItem = Assert.Single(tree.Items.OfType<TreeViewItem>(), i => i.Name == "GenerateScriptsCategory_Tables");
            var tablesCheck = Assert.IsAssignableFrom<CheckBox>(tablesItem.Header);

            // Expand Tables to lazily load child table nodes.
            tablesItem.IsExpanded = true;
            await WaitUntilAsync(wizard, () =>
                tablesItem.Items.OfType<TreeViewItem>().Any(i => i.Name == "GenerateScriptsObject_dbo.Orders"));

            var tableChecks = tablesItem.Items.OfType<TreeViewItem>()
                .Select(i => Assert.IsAssignableFrom<CheckBox>(i.Header))
                .ToArray();
            Assert.Equal(["dbo.Customers", "dbo.Orders", "sales.Invoices"],
                tableChecks.Select(c => c.Content?.ToString() ?? string.Empty).ToArray());

            // Checking Tables checks every table and enables Next.
            ClickCheckBox(wizard, tablesCheck);
            Update(wizard);
            Assert.Equal(true, tablesCheck.IsChecked);
            Assert.All(tableChecks, c => Assert.Equal(true, c.IsChecked));
            Assert.True(next.IsEnabled);

            // Unchecking one table makes the parent tri-state (null).
            ClickCheckBox(wizard, tableChecks[1]);
            Update(wizard);
            Assert.Null(tablesCheck.IsChecked);
            Assert.Equal(true, tableChecks[0].IsChecked);
            Assert.Equal(false, tableChecks[1].IsChecked);
            Assert.Equal(true, tableChecks[2].IsChecked);
            Assert.True(next.IsEnabled);

            // Unchecking the remaining tables unchecks parent and disables Next.
            ClickCheckBox(wizard, tableChecks[0]);
            ClickCheckBox(wizard, tableChecks[2]);
            Update(wizard);
            Assert.Equal(false, tablesCheck.IsChecked);
            Assert.False(next.IsEnabled);

            // Space toggles selected tree node; * expands a category node.
            var viewsItem = Assert.Single(tree.Items.OfType<TreeViewItem>(), i => i.Name == "GenerateScriptsCategory_Views");
            tree.SelectedItem = viewsItem;
            Update(wizard);
            tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Multiply });
            await WaitUntilAsync(wizard, () =>
                viewsItem.Items.OfType<TreeViewItem>().Any(i => i.Name == "GenerateScriptsObject_dbo.ActiveCustomers"));

            tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space });
            Update(wizard);
            Assert.Equal(true, Assert.IsAssignableFrom<CheckBox>(viewsItem.Header).IsChecked);
            Assert.True(next.IsEnabled);

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D34_CaptureGenerateScriptsWizardScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D34_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "D-34-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "D-34-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string outputPath)
        {
            using var env = new IsolatedSettingsEnv();
            var (window, session, _) = CreateWindow();
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                await ConnectAndSelectSalesAsync(window, session);
                var wizard = await OpenGenerateScriptsWizardAsync(window);
                wizard.RequestedThemeVariant = theme;

                // Advance to Choose Objects and show tri-state Tables expanded.
                Click(Find<Button>(wizard, "WizardNext"));
                Update(wizard);

                var tree = Find<TreeView>(wizard, "GenerateScriptsObjectTree");
                await WaitUntilAsync(wizard, () => tree.Items.Count == 3);
                Find<RadioButton>(wizard, "GenerateScriptsSpecificObjects").IsChecked = true;
                Update(wizard);

                var tablesItem = Assert.Single(tree.Items.OfType<TreeViewItem>(), i => i.Name == "GenerateScriptsCategory_Tables");
                tablesItem.IsExpanded = true;
                await WaitUntilAsync(wizard, () =>
                    tablesItem.Items.OfType<TreeViewItem>().Any(i => i.Name == "GenerateScriptsObject_dbo.Orders"));

                ClickCheckBox(wizard, Assert.IsAssignableFrom<CheckBox>(tablesItem.Header));
                Update(wizard);
                var ordersCheck = Assert.IsAssignableFrom<CheckBox>(
                    tablesItem.Items.OfType<TreeViewItem>().Single(i => i.Name == "GenerateScriptsObject_dbo.Orders").Header);
                ClickCheckBox(wizard, ordersCheck);
                Update(wizard);

                var width = (int)Math.Ceiling(wizard.Bounds.Width > 0 ? wizard.Bounds.Width : wizard.Width);
                var height = (int)Math.Ceiling(wizard.Bounds.Height > 0 ? wizard.Bounds.Height : wizard.Height);
                using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
                bitmap.Render(wizard);
                bitmap.Save(outputPath, new PngBitmapEncoderOptions());

                wizard.Close();
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static (MainWindow Window, FakeServerSession Session, FakeGenerateScriptsCatalog Catalog) CreateWindow()
    {
        var session = new FakeServerSession();
        var catalog = new FakeGenerateScriptsCatalog();
        var window = new MainWindow
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session),
            CreateGenerateScriptsCatalog = (_, databaseName) =>
            {
                catalog.RequestedDatabase = databaseName;
                return catalog;
            }
        };
        return (window, session, catalog);
    }

    private static async Task<ObjectExplorerNode> ConnectAndSelectSalesAsync(MainWindow window, FakeServerSession session)
    {
        Update(window);
        var (serverRoot, _) = window.Explorer.ConnectServer(session);
        var databasesFolder = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databasesFolder);
        Update(window);

        var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
        window.Explorer.SelectedNode = sales;
        Update(window);
        return sales;
    }

    private static async Task<WizardWindow> OpenGenerateScriptsWizardAsync(MainWindow window)
    {
        var command = window.Commands["GenerateScripts"];
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<WizardWindow>().Any());
        var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
        Update(wizard);
        return wizard;
    }

    private static string[] GetStepTitles(WizardWindow wizard)
    {
        var sidebar = Find<StackPanel>(wizard, "WizardSteps");
        return sidebar.Children.Select(child => child switch
        {
            HyperlinkButton link => link.Content?.ToString() ?? string.Empty,
            Border { Child: TextBlock text } => text.Text ?? string.Empty,
            _ => string.Empty
        }).ToArray();
    }

    private static void AssertCurrentStep(WizardWindow wizard, string title)
    {
        var row = Find<Border>(wizard, "WizardCurrentStep");
        var text = Assert.IsType<TextBlock>(row.Child);
        Assert.Equal(title, text.Text);
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void ClickCheckBox(Window window, CheckBox checkBox)
    {
        Update(window);
        var pos = checkBox.TranslatePoint(new Point(8, Math.Max(4, checkBox.Bounds.Height / 2)), window)!.Value;
        window.MouseDown(pos, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(pos, MouseButton.Left, RawInputModifiers.None);
    }

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(TopLevel window, Func<bool> condition)
    {
        for (var i = 0; i < 60 && !condition(); i++)
        {
            await Task.Delay(10);
            Update(window);
        }
        Assert.True(condition());
    }

    private sealed class IsolatedSettingsEnv : IDisposable
    {
        private readonly string _dir;
        private readonly string? _previousConfigHome;

        public IsolatedSettingsEnv()
        {
            _dir = Path.Combine(Path.GetTempPath(), $"tsdm-d34-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_dir);
            _previousConfigHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _dir);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _previousConfigHome);
            try { Directory.Delete(_dir, recursive: true); } catch { }
        }
    }

    private sealed class FakeGenerateScriptsCatalog : IGenerateScriptsObjectCatalog
    {
        public string? RequestedDatabase { get; set; }

        public Task<IReadOnlyList<GenerateScriptsObjectCategory>> GetAvailableCategoriesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GenerateScriptsObjectCategory>>(
            [
                GenerateScriptsObjectCategory.Tables,
                GenerateScriptsObjectCategory.Views,
                GenerateScriptsObjectCategory.StoredProcedures
            ]);

        public Task<IReadOnlyList<GenerateScriptsObjectItem>> GetObjectsAsync(
            GenerateScriptsObjectCategory category,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GenerateScriptsObjectItem>>(category switch
            {
                GenerateScriptsObjectCategory.Tables =>
                [
                    new(category, "dbo", "Orders"),
                    new(category, "dbo", "Customers"),
                    new(category, "sales", "Invoices")
                ],
                GenerateScriptsObjectCategory.Views =>
                [
                    new(category, "dbo", "ActiveCustomers")
                ],
                GenerateScriptsObjectCategory.StoredProcedures =>
                [
                    new(category, "dbo", "uspGetOrders"),
                    new(category, "dbo", "uspLogError")
                ],
                _ => []
            });
    }

    private sealed class FakeServerSession : IServerSession
    {
        private static readonly DatabaseCatalogEntry[] Catalog =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(Catalog))
                    onChild(child);
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string databaseName, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
