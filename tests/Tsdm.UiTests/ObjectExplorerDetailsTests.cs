using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerDetailsTests
{
    private const string ServerPath = "srv01 (SQL Server 16.0.4135 - sa)";

    [AvaloniaFact]
    public async Task OE008_1_F7OpensObjectExplorerDetailsTabWithChildrenOfSelectedNode()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            var databases = Child(root, "Databases");
            window.Explorer.SelectedNode = databases;
            await WaitLoadedAsync(window, databases);

            Press(window, Key.F7, RawInputModifiers.None, PhysicalKey.F7);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            Assert.Equal("Object Explorer Details", FindTab(window, view).Title);
            Assert.Equal(databases.Children.Select(child => child.Text), ListTexts(view));
            Assert.Contains("Sales", ListTexts(view));
            Assert.Equal(ServerPath + @"\Databases", view.PathBar.Text);
            Assert.True(view.List.IsFocused || view.List.IsKeyboardFocusWithin);

            // F7 again activates the existing tab instead of opening a second one.
            Press(window, Key.F7, RawInputModifiers.None, PhysicalKey.F7);
            Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_2_SelectingAnotherTreeNodeUpdatesListAndPathBar()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            Assert.Equal(["Databases", "Security", "Server Objects", "Management"], ListTexts(view));
            Assert.Equal(ServerPath, view.PathBar.Text);

            var tables = await OpenTablesAsync(window, root);

            Assert.Contains("dbo.Customer", ListTexts(view));
            Assert.Contains("dbo.Orders", ListTexts(view));
            Assert.Equal(ServerPath + @"\Databases\Sales\Tables", view.PathBar.Text);
            Assert.Same(tables, view.Model.CurrentNode);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                view.List.SelectedItem = view.Model.Items.Single(item => item.Text == "dbo.Orders");
                view.Model.Synchronize();
                Update(window);
                Capture(window, captureDir, "O-40");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_3_ClickingNameHeaderTogglesSortAndChoiceSurvivesRestart()
    {
        using var temp = new TempSettings();
        var window = new MainWindow(settings: temp.Open());
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(window, root);
            Assert.Equal(["dbo.Customer", "dbo.Orders"], ObjectTexts(view));
            Assert.EndsWith("\u25B2", HeaderText(view, "name"), StringComparison.Ordinal);

            Click(window, HeaderButton(view, "name"));
            Assert.Equal(["dbo.Orders", "dbo.Customer"], ObjectTexts(view));
            Assert.EndsWith("\u25BC", HeaderText(view, "name"), StringComparison.Ordinal);
            Assert.Equal("Name, sorted descending", Avalonia.Automation.AutomationProperties.GetName(HeaderButton(view, "name")));

            Click(window, HeaderButton(view, "name"));
            Assert.Equal(["dbo.Customer", "dbo.Orders"], ObjectTexts(view));
            Click(window, HeaderButton(view, "name"));
        }
        finally
        {
            window.Close();
        }

        var restarted = new MainWindow(settings: temp.Open());
        restarted.Show();
        try
        {
            var root = Connect(restarted);
            restarted.Commands["ObjectExplorerDetails"].Execute(null);
            Update(restarted);
            var view = Assert.Single(restarted.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(restarted, root);
            Assert.Equal(["dbo.Orders", "dbo.Customer"], ObjectTexts(view));
            Assert.EndsWith("\u25BC", HeaderText(view, "name"), StringComparison.Ordinal);
        }
        finally
        {
            restarted.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_4_RightClickingHeaderAddsRowCountToTablesAndChoiceSurvivesRestart()
    {
        using var temp = new TempSettings();
        var window = new MainWindow(settings: temp.Open());
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(window, root);
            Assert.Equal(["name", "schema", "createDate"], HeaderIds(view));

            var menu = HeaderButton(view, "schema").ContextMenu!;
            menu.Open(HeaderButton(view, "schema"));
            Update(window);
            var labels = menu.Items.OfType<MenuItem>().Select(item => item.Header as string).ToArray();
            Assert.Equal("Sort Ascending", labels[0]);
            Assert.Equal("Sort Descending", labels[1]);
            Assert.Equal("Reset View", labels[^1]);
            var nameToggle = menu.Items.OfType<MenuItem>().Single(item => item.Name == "ObjectExplorerDetailsColumnToggle_name");
            Assert.True(nameToggle.IsChecked);
            Assert.False(nameToggle.IsEnabled);
            var rowCount = menu.Items.OfType<MenuItem>().Single(item => item.Name == "ObjectExplorerDetailsColumnToggle_rowCount");
            Assert.Equal("Row Count", rowCount.Header);
            Assert.False(rowCount.IsChecked);

            rowCount.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            Update(window);

            Assert.Equal(["name", "schema", "createDate", "rowCount"], HeaderIds(view));
            Assert.Contains("500", RowCellTexts(view));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Click(window, HeaderButton(view, "rowCount"));
                Click(window, HeaderButton(view, "rowCount"));
                Capture(window, captureDir, "O-41");
                Click(window, HeaderButton(view, "name"));
            }
        }
        finally
        {
            window.Close();
        }

        var restarted = new MainWindow(settings: temp.Open());
        restarted.Show();
        try
        {
            var root = Connect(restarted);
            restarted.Commands["ObjectExplorerDetails"].Execute(null);
            Update(restarted);
            var view = Assert.Single(restarted.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(restarted, root);
            Update(restarted);
            Assert.Equal(["name", "schema", "createDate", "rowCount"], HeaderIds(view));
            Assert.Equal("Row Count", HeaderText(view, "rowCount"));
            Assert.Contains("20", RowCellTexts(view));
        }
        finally
        {
            restarted.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_8_SynchronizeSelectsRowObjectInObjectExplorerTree()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            var tables = await OpenTablesAsync(window, root);
            var orders = view.Model.Items.Single(item => item.Text == "dbo.Orders");
            Assert.False(view.SynchronizeButton.IsEnabled);

            view.List.SelectedItem = orders;
            Update(window);
            Assert.True(view.SynchronizeButton.IsEnabled);
            Click(window, view.SynchronizeButton);

            Assert.Same(orders, window.Explorer.SelectedNode);
            var tree = window.GetVisualDescendants().OfType<TreeView>().Single(t => t.Name == "ObjectExplorerTree");
            Assert.Same(orders, tree.SelectedItem);
            Assert.Same(tables, view.Model.CurrentNode);
            Assert.Contains("dbo.Customer", ListTexts(view));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_9_BackForwardAndUpNavigateFolders()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            var tables = await OpenTablesAsync(window, root);
            var sales = tables.Parent!;
            Assert.True(view.BackButton.IsEnabled);
            Assert.False(view.ForwardButton.IsEnabled);

            Click(window, view.BackButton);
            Assert.Same(sales, view.Model.CurrentNode);
            Assert.Equal(ServerPath + @"\Databases\Sales", view.PathBar.Text);
            Assert.Same(sales, window.Explorer.SelectedNode);
            Assert.True(view.ForwardButton.IsEnabled);

            Click(window, view.ForwardButton);
            Assert.Same(tables, view.Model.CurrentNode);
            Assert.Equal(ServerPath + @"\Databases\Sales\Tables", view.PathBar.Text);

            Click(window, view.UpButton);
            Assert.Same(sales, view.Model.CurrentNode);
            Assert.Same(tables, view.List.SelectedItem);

            // Keyboard: Alt+Left goes back, Alt+Right forward, Alt+Up to the parent.
            view.List.Focus();
            Press(window, Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft);
            Assert.Same(tables, view.Model.CurrentNode);
            Press(window, Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp);
            Assert.Same(sales, view.Model.CurrentNode);
            Press(window, Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp);
            Assert.Same(sales.Parent, view.Model.CurrentNode);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_7_2_EnterOnFolderRowNavigatesIntoIt()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            var databases = Child(root, "Databases");

            view.List.SelectedItem = databases;
            view.List.Focus();
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            await WaitLoadedAsync(window, databases);

            Assert.Same(databases, view.Model.CurrentNode);
            Assert.Contains("Sales", ListTexts(view));
            Assert.Same(databases, window.Explorer.SelectedNode);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_7_2_EnterActivatesRowOnlyWhenListHasFocusAndPreservesToolbarButtonEnter()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            var tables = await OpenTablesAsync(window, root);
            var sales = tables.Parent!;
            var orders = view.Model.Items.Single(item => item.Text == "dbo.Orders");

            // With a row selected in the list, Enter on the focused Up toolbar button activates Up instead of opening the row.
            view.List.SelectedItem = orders;
            Update(window);
            view.UpButton.Focus();
            Update(window);
            Assert.True(view.UpButton.IsFocused);

            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Same(sales, view.Model.CurrentNode);
            Assert.Same(sales, window.Explorer.SelectedNode);

            // Returning to Tables and pressing Enter with focus in the list opens the selected row.
            Click(window, view.BackButton);
            Assert.Same(tables, view.Model.CurrentNode);
            view.List.SelectedItem = orders;
            view.List.Focus();
            Update(window);

            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Same(orders, view.Model.CurrentNode);
            Assert.Same(orders, window.Explorer.SelectedNode);

            // Rebinding DefaultAction in the Details scope still applies when the list has focus.
            Click(window, view.BackButton);
            Assert.Same(tables, view.Model.CurrentNode);
            Assert.True(window.KeyMap.Remove("DefaultAction", KeyChord.Parse("Enter"), KeyBindingScopes.ObjectExplorerDetails));
            window.KeyMap.Add("DefaultAction", "Ctrl+Shift+O", KeyBindingScopes.ObjectExplorerDetails);

            view.List.SelectedItem = orders;
            view.List.Focus();
            Update(window);

            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Same(tables, view.Model.CurrentNode);

            Press(window, Key.O, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.O);
            Assert.Same(orders, view.Model.CurrentNode);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void OE008_12_CtrlWClosesActiveDetailsTabWhenListHasFocus()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Connect(window);
            Press(window, Key.F7, RawInputModifiers.None, PhysicalKey.F7);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            view.List.Focus();
            Update(window);
            Assert.True(view.List.IsFocused);

            Press(window, Key.W, RawInputModifiers.Control, PhysicalKey.W);

            Assert.Empty(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            var (factory, layout) = GetDock(window);
            Assert.DoesNotContain(factory.GetOpenDocuments(layout), doc => doc.Id == MainWindow.ObjectExplorerDetailsDocumentId);

            // A closed tab no longer follows the tree.
            window.Explorer.SelectedNode = window.Explorer.Roots[0].Children[1];
            Assert.Null(view.Model.CurrentNode);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH007_DetailsShortcutsUseDetailsScopeOverrideGlobalAndSupportRebinding()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            var tables = await OpenTablesAsync(window, root);
            var sales = tables.Parent!;
            var globalTriggered = false;
            window.Commands.Global.Register("TestGlobalAltLeftConflict", () => globalTriggered = true);
            window.KeyMap.Add("TestGlobalAltLeftConflict", "Alt+Left", KeyBindingScopes.Global);

            // Focused Details scope takes precedence over a conflicting global binding (SH-007 §7 rule 3).
            view.List.Focus();
            Update(window);
            Press(window, Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft);
            Assert.Same(sales, view.Model.CurrentNode);
            Assert.False(globalTriggered);

            // Rebinding and removing Details shortcuts in KeyMap takes effect (SH-007 §7 rule 7).
            Assert.True(window.KeyMap.Remove("ObjectExplorerDetailsForward", KeyChord.Parse("Alt+Right"), KeyBindingScopes.ObjectExplorerDetails));
            window.KeyMap.Add("ObjectExplorerDetailsForward", "Ctrl+Shift+B", KeyBindingScopes.ObjectExplorerDetails);

            Press(window, Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Assert.Same(sales, view.Model.CurrentNode);

            Press(window, Key.B, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.B);
            Assert.Same(tables, view.Model.CurrentNode);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_7_WithSeveralRowsSelectedPropertyPaneShowsOnlyCount()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(window, root);

            // No selection: the folder and its item count.
            Assert.Equal("Tables", view.PaneTitle.Text);
            Assert.True(view.PaneSummary.IsVisible);
            Assert.Equal($"{view.Model.Items.Count} Items", view.PaneSummary.Text);

            ClickRow(window, view, "dbo.Customer", RawInputModifiers.None);
            Assert.Equal("dbo.Customer", view.PaneTitle.Text);
            Assert.True(view.PropertyList.IsVisible);

            ClickRow(window, view, "dbo.Orders", RawInputModifiers.Control);

            Assert.Equal(2, view.List.SelectedItems!.Count);
            Assert.Equal(2, view.Model.SelectedItems.Count);
            Assert.Equal("2 items selected", view.PaneTitle.Text);
            Assert.False(view.PaneIcon.IsVisible);
            Assert.False(view.PaneSummary.IsVisible);
            Assert.False(view.PropertyList.IsVisible);
            Assert.Empty(view.PropertyList.Items);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "O-42-multiple");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_11_CtrlCInPropertyPaneCopiesValueAndCtrlShiftCCopiesNameTabValue()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var root = Connect(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(window, root);
            ClickRow(window, view, "dbo.Customer", RawInputModifiers.None);
            for (var i = 0; i < 200 && PropertyValue(view, "rowCount") != "500"; i++)
            {
                Update(window);
                await Task.Delay(5, TestContext.Current.CancellationToken);
            }

            // Row Count is not a visible column, yet the pane shows it (OE-008 §7.5).
            Assert.Equal(["name", "schema", "createDate"], HeaderIds(view));
            Assert.Equal("500", PropertyValue(view, "rowCount"));
            Assert.Contains("Row Count:", view.PropertyList.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text));

            var rows = view.PropertyList.Items.OfType<ObjectExplorerDetailsView.PropertyRow>().ToList();
            var index = rows.FindIndex(row => row.Id == "rowCount");
            view.PropertyList.SelectedIndex = index;
            Update(window);
            Assert.True(view.PropertyList.ContainerFromIndex(index)!.Focus());
            Update(window);

            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
            window.KeyRelease(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
            Update(window);
            Assert.Equal("500", await window.Clipboard!.TryGetTextAsync());

            window.KeyPress(Key.C, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.C, null);
            window.KeyRelease(Key.C, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.C, null);
            Update(window);
            Assert.Equal("Row Count\t500", await window.Clipboard!.TryGetTextAsync());

            // Copy All with Names puts one name/value pair per line.
            Assert.True(await view.CopyPropertiesAsync(all: true, withNames: true));
            var all = (await window.Clipboard!.TryGetTextAsync())!.Split(Environment.NewLine);
            Assert.Equal(rows.Count, all.Length);
            Assert.Contains("Schema\tdbo", all);

            // Typing a letter jumps to the next property starting with it.
            window.KeyTextInput("s");
            Update(window);
            Assert.StartsWith("S", ((ObjectExplorerDetailsView.PropertyRow)view.PropertyList.SelectedItem!).Name,
                StringComparison.Ordinal);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "O-42");
        }
        finally
        {
            window.Close();
        }
    }

    private static string? PropertyValue(ObjectExplorerDetailsView view, string id) =>
        view.PropertyList.Items.OfType<ObjectExplorerDetailsView.PropertyRow>().SingleOrDefault(row => row.Id == id)?.Value;

    private static void ClickRow(MainWindow window, ObjectExplorerDetailsView view, string text, RawInputModifiers modifiers)
    {
        var item = view.Model.Items.Single(node => node.Text == text);
        view.List.ScrollIntoView(item);
        Update(window);
        var container = Assert.IsAssignableFrom<Control>(view.List.ContainerFromItem(item));
        var point = container.TranslatePoint(new Point(20, container.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left, modifiers);
        window.MouseUp(point, MouseButton.Left, modifiers);
        Update(window);
    }

    private static ObjectExplorerNode Connect(MainWindow window)
    {
        var (root, _) = window.Explorer.ConnectServer(new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
        Update(window);
        return root;
    }

    private static async Task<ObjectExplorerNode> OpenTablesAsync(MainWindow window, ObjectExplorerNode root)
    {
        var databases = Child(root, "Databases");
        window.Explorer.SelectedNode = databases;
        await WaitLoadedAsync(window, databases);
        var sales = Child(databases, "Sales");
        window.Explorer.SelectedNode = sales;
        await WaitLoadedAsync(window, sales);
        var tables = Child(sales, "Tables");
        window.Explorer.SelectedNode = tables;
        await WaitLoadedAsync(window, tables);
        return tables;
    }

    private static ObjectExplorerNode Child(ObjectExplorerNode parent, string text) =>
        parent.Children.Single(child => child.Text == text);

    private static Button HeaderButton(ObjectExplorerDetailsView view, string columnId) =>
        view.Header.Children.OfType<Button>().Single(button => button.Name == "ObjectExplorerDetailsHeader_" + columnId);

    private static string HeaderText(ObjectExplorerDetailsView view, string columnId) =>
        ((TextBlock)HeaderButton(view, columnId).Content!).Text!;

    private static string[] HeaderIds(ObjectExplorerDetailsView view) =>
        view.Header.Children.OfType<Button>().Select(button => (string)button.Tag!).ToArray();

    private static string[] ObjectTexts(ObjectExplorerDetailsView view) =>
        view.List.Items.OfType<ObjectExplorerNode>().Where(node => node.Kind != ObjectExplorerNodeKind.Folder)
            .Select(node => node.Text).ToArray();

    private static string[] RowCellTexts(ObjectExplorerDetailsView view) =>
        view.List.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty).ToArray();

    private sealed class TempSettings : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("tsdm-oed-ui-");

        public SettingsStore Open()
        {
            var paths = new AppPaths(_directory.FullName, _directory.FullName, _directory.FullName, _directory.FullName);
            var store = new SettingsStore(paths, _ => { });
            store.Reload();
            return store;
        }

        public void Dispose() => _directory.Delete(recursive: true);
    }

    private static string[] ListTexts(ObjectExplorerDetailsView view) =>
        view.List.Items.OfType<ObjectExplorerNode>().Select(node => node.Text).ToArray();

    private static async Task WaitLoadedAsync(MainWindow window, ObjectExplorerNode node)
    {
        for (var i = 0; i < 400 && (node.IsLoading || (node.HasLazyChildren && !node.HasCompletedLoad)); i++)
        {
            Update(window);
            await Task.Delay(5);
        }
        Update(window);
        Assert.False(node.IsLoading);
    }

    private static void Click(MainWindow window, Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Update(window);
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Update(window);
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static (ShellDockFactory Factory, IRootDock Layout) GetDock(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        return ((ShellDockFactory)host.Factory!, (IRootDock)host.Layout!);
    }

    private static Document FindTab(MainWindow window, ObjectExplorerDetailsView view)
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

    private sealed class CatalogConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        private static readonly DatabaseCatalogEntry[] Databases =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        private static readonly TableCatalogEntry[] Tables =
        [
            new("dbo", "Customer", 100, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false),
            new("dbo", "Orders", 101, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false)
        ];

        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var db = node.DatabaseName ?? string.Empty;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(Databases),
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Tables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateTablesFolderChildren(db, Tables),
                ObjectExplorerFolderKind.Table =>
                [
                    new ObjectExplorerNodeDescriptor("Folder:Columns", "Columns", ObjectExplorerNodeKind.Folder,
                        ObjectExplorerFolderKind.Columns, HasLazyChildren: true, DatabaseName: db,
                        SchemaName: node.SchemaName, ObjectName: node.ObjectName, ObjectId: node.ObjectId)
                ],
                _ => []
            };

            foreach (var child in children)
                onChild(child);

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ObjectExplorerDetailsRow>> LoadDetailsAsync(
            ObjectExplorerNode folder,
            IReadOnlyCollection<string> columnIds,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ObjectExplorerDetailsRow> rows = folder.FolderKind == ObjectExplorerFolderKind.Tables
                ?
                [
                    new("Customer", 100, new Dictionary<string, object?>
                    {
                        ["createDate"] = new DateTime(2024, 3, 14), ["rowCount"] = 500L
                    }),
                    new("Orders", 101, new Dictionary<string, object?>
                    {
                        ["createDate"] = new DateTime(2025, 1, 2), ["rowCount"] = 20L
                    })
                ]
                : [];
            return Task.FromResult(rows);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
