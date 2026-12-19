using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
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
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerDetailsTests
{
    private const string ServerPath = "srv01 (SQL Server 16.0.4135 - sa)";

    [AvaloniaFact]
    public async Task OE008_10_F7SearchShowsSystemViewsAndSynchronizesWithoutLeavingResults()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var catalog = new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
            var (root, _) = window.Explorer.ConnectServer(catalog);
            var databases = Child(root, "Databases");
            await window.Explorer.ExpandNodeAsync(databases);
            await WaitLoadedAsync(window, databases);
            window.Explorer.SelectedNode = Child(databases, "Sales");
            Press(window, Key.F7, RawInputModifiers.None, PhysicalKey.F7);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());

            Press(window, Key.E, RawInputModifiers.Control, PhysicalKey.E);
            Assert.True(view.SearchBox.IsKeyboardFocusWithin);
            view.SearchBox.Text = "dm_os%counters";
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Equal(("Sales", "dm_os%counters"), Assert.Single(catalog.Searches));
            Assert.Equal(["name", "type", "schema", "path"], HeaderIds(view));
            var row = Assert.Single(view.Model.Items);
            Assert.Equal("dm_os_performance_counters", row.Text);
            Assert.Equal("View", view.Model.GetCellText(row, "type"));
            Assert.Equal("sys", view.Model.GetCellText(row, "schema"));
            Assert.Equal(ServerPath + @"\Databases\Sales\Views\System Views\sys.dm_os_performance_counters",
                view.Model.GetCellText(row, "path"));
            Assert.Contains("database 'Sales' has been completed. 1 matches found.", view.PathBar.Text, StringComparison.Ordinal);
            Assert.Equal("Search Results", view.PaneTitle.Text);
            Assert.Equal("1 Items", view.PaneSummary.Text);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR") is { Length: > 0 } captureDir)
                Capture(window, captureDir, "O-44", width: 1400);

            Click(window, view.BackButton);
            Assert.Contains("Views", ListTexts(view));
            Click(window, view.ForwardButton);
            Assert.Equal(2, catalog.Searches.Count);
            var searchResult = Assert.Single(view.Model.Items);
            view.List.SelectedItem = searchResult;
            Assert.True(await view.Model.SynchronizeAsync());
            Assert.Equal("sys.dm_os_performance_counters", window.Explorer.SelectedNode?.BaseText);
            Assert.Same(searchResult, Assert.Single(view.Model.Items));

            view.FocusList();
            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5);
            Assert.Equal(3, catalog.Searches.Count);
            Assert.Same(Assert.Single(view.Model.Items), view.Model.SelectedItem);

            window.Explorer.SelectedNode = root;
            Assert.False(view.Model.IsSearchView);
            view.SearchBox.Focus();
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Equal((null, "dm_os%counters"), catalog.Searches[^1]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_10_EscapeStopsAStreamingSearchAndRetryIgnoresItsLateResults()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var catalog = new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
            window.Explorer.ConnectServer(catalog);
            Press(window, Key.F7, RawInputModifiers.None, PhysicalKey.F7);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            catalog.DeferSearch = finish.Task;
            view.SearchBox.Focus();
            view.SearchBox.Text = "dm_os%counters";
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.True(view.Model.IsSearching);
            Assert.Single(view.Model.Items);
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.Equal(ObjectExplorerSearchStatus.Stopped, view.Model.SearchStatus);
            Assert.True(catalog.SearchToken.IsCancellationRequested);

            catalog.DeferSearch = null;
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            finish.SetResult();
            await catalog.DeferredSearchCompletion!;
            Update(window);
            Assert.Equal(ObjectExplorerSearchStatus.Completed, view.Model.SearchStatus);
            Assert.Single(view.Model.Items);
        }
        finally
        {
            window.Close();
        }
    }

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
            Assert.Equal(["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"], ListTexts(view));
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

    [AvaloniaFact]
    public async Task OE008_5_CtrlClickSelectsSeveralTablesAndContextMenuOffersScriptTableAsAndDelete()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var (root, _) = ConnectThreeTables(window);
            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(window, root);

            ClickRow(window, view, "dbo.Customer", RawInputModifiers.None);
            ClickRow(window, view, "dbo.Orders", RawInputModifiers.Control);
            ClickRow(window, view, "dbo.AuditLog", RawInputModifiers.Control);

            Assert.Equal(["dbo.Customer", "dbo.Orders", "dbo.AuditLog"],
                view.Model.SelectedItems.Select(item => item.Text).ToArray());

            // Right-clicking an already-selected row preserves the multi-selection and opens the multi-select menu.
            RightClickRow(window, view, "dbo.Orders");

            Assert.Equal(["dbo.Customer", "dbo.Orders", "dbo.AuditLog"],
                view.Model.SelectedItems.Select(item => item.Text).ToArray());
            Assert.True(view.RowContextMenu.IsOpen);

            var controls = view.RowContextMenu.Items.Cast<Control>().ToArray();
            Assert.Equal(4, controls.Length);
            Assert.IsType<Separator>(controls[2]);
            var menuItems = controls.OfType<MenuItem>().ToArray();
            Assert.Equal(["ObjectExplorerScriptAs", "ObjectExplorerDelete", "Refresh"],
                menuItems.Select(item => item.Name ?? string.Empty).ToArray());
            Assert.Equal("Script Table as", menuItems[0].Header);
            Assert.Equal("Delete", menuItems[1].Header);
            Assert.True(menuItems[0].IsEnabled);
            Assert.True(menuItems[1].IsEnabled);
            Assert.DoesNotContain(menuItems, item => item.Name is "ObjectExplorerRename" or "ObjectExplorerProperties" or "ObjectExplorerDesign");

            var scriptActions = menuItems[0].Items.OfType<MenuItem>().ToArray();
            Assert.Equal(10, scriptActions.Length);
            Assert.True(scriptActions.Single(item => item.Name == "ScriptAs_Create").IsEnabled);
            Assert.False(scriptActions.Single(item => item.Name == "ScriptAs_Alter").IsEnabled);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "O-43-multiselect");

            view.RowContextMenu.Hide();
            Update(window);

            // Shift+F10 opens the same multi-select context menu from the keyboard.
            view.List.Focus();
            Update(window);
            Press(window, Key.F10, RawInputModifiers.Shift, PhysicalKey.F10);
            Assert.True(view.RowContextMenu.IsOpen);
            Assert.Equal(["ObjectExplorerScriptAs", "ObjectExplorerDelete", "Refresh"],
                view.RowContextMenu.Items.OfType<MenuItem>().Select(item => item.Name ?? string.Empty).ToArray());
            view.RowContextMenu.Hide();
            Update(window);

            // Right-clicking an unselected row replaces the selection with that single row and shows the full OE-004 menu.
            ClickRow(window, view, "dbo.Customer", RawInputModifiers.None);
            RightClickRow(window, view, "dbo.AuditLog");
            Assert.Equal(["dbo.AuditLog"], view.Model.SelectedItems.Select(item => item.Text).ToArray());
            var singleNames = view.RowContextMenu.Items.OfType<MenuItem>().Select(item => item.Name).ToArray();
            Assert.Contains("ObjectExplorerNewTable", singleNames);
            Assert.Contains("ObjectExplorerScriptAs", singleNames);
            Assert.Contains("ObjectExplorerDelete", singleNames);
            Assert.Contains("ObjectExplorerProperties", singleNames);
            view.RowContextMenu.Hide();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_6_ScriptTableAsCreateToNewQueryEditorWindowWithThreeTablesOpensOneEditorWithThreeCreateScripts()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-oed-o43-file-");
        var targetPath = Path.Combine(tempDir.FullName, "Sales.Table.sql");
        await File.WriteAllBytesAsync(targetPath, [], TestContext.Current.CancellationToken);
        var window = new MainWindow();
        window.Show();
        try
        {
            var (root, session) = ConnectThreeTables(window);
            var scriptedOrder = new List<string>();
            window.GenerateObjectScript = (_, request, action, _, _) =>
            {
                scriptedOrder.Add($"{action}:{request.DisplayName}");
                return Task.FromResult(
                    $"USE [{request.DatabaseName}]\nGO\n\nCREATE TABLE [{request.SchemaName}].[{request.ObjectName}](\n\t[Id] [int] NOT NULL\n) ON [PRIMARY]\nGO\n");
            };

            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(window, root);

            // Select three tables in a non-alphabetical order via Ctrl+click.
            ClickRow(window, view, "dbo.Orders", RawInputModifiers.None);
            ClickRow(window, view, "dbo.Customer", RawInputModifiers.Control);
            ClickRow(window, view, "dbo.AuditLog", RawInputModifiers.Control);
            RightClickRow(window, view, "dbo.Orders");

            var (factory, layout) = GetDock(window);
            var docsBefore = factory.GetOpenDocuments(layout).Count;

            var createToEditor = FindScriptAsTarget(view.RowContextMenu, ScriptAsAction.Create, ScriptAsTarget.NewQueryEditorWindow);
            createToEditor.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync(window);
            view.RowContextMenu.Hide();

            Assert.Equal(["Create:dbo.Orders", "Create:dbo.Customer", "Create:dbo.AuditLog"], scriptedOrder);
            Assert.Contains("Sales", session.OpenedDatabases);

            var openDocs = factory.GetOpenDocuments(layout);
            Assert.Equal(docsBefore + 1, openDocs.Count);
            var queryDoc = Assert.IsType<Document>(Assert.Single(openDocs, doc => doc.Content is QueryDocumentView));
            Assert.False(queryDoc.IsModified);
            var editor = Assert.IsType<QueryDocumentView>(queryDoc.Content);
            var text = editor.Editor.Text;

            var ordersPos = text.IndexOf("CREATE TABLE [dbo].[Orders]", StringComparison.Ordinal);
            var customerPos = text.IndexOf("CREATE TABLE [dbo].[Customer]", StringComparison.Ordinal);
            var auditPos = text.IndexOf("CREATE TABLE [dbo].[AuditLog]", StringComparison.Ordinal);
            Assert.True(ordersPos >= 0, text);
            Assert.True(customerPos > ordersPos, text);
            Assert.True(auditPos > customerPos, text);
            Assert.DoesNotContain("GO\nGO", text, StringComparison.Ordinal);
            Assert.Equal("Ready", window.StatusText);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "O-43-script");

            // Clipboard target copies all three scripts without opening another tab.
            string? copied = null;
            window.CopyToClipboard = sql =>
            {
                copied = sql;
                return Task.CompletedTask;
            };
            var clipboardTarget = FindScriptAsTarget(view.BuildSelectionContextMenuItems(view.Model.SelectedItems),
                ScriptAsAction.Create, ScriptAsTarget.Clipboard);
            clipboardTarget.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync(window);

            Assert.Equal(text, copied);
            Assert.Equal(docsBefore + 1, factory.GetOpenDocuments(layout).Count);
            Assert.Equal("Script copied to clipboard", window.StatusText);

            // File target suggests Sales.Table.sql and writes all three concatenated scripts.
            FilePickerSaveOptions? capturedSave = null;
            window.PickSaveFile = async options =>
            {
                capturedSave = options;
                return await window.StorageProvider.TryGetFileFromPathAsync(targetPath);
            };
            var fileTarget = FindScriptAsTarget(view.BuildSelectionContextMenuItems(view.Model.SelectedItems),
                ScriptAsAction.Create, ScriptAsTarget.File);
            fileTarget.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var expectedUtf8 = text.ReplaceLineEndings("\n");
            var bytes = await WaitForFileBytesAsync(window, targetPath, 3 + Encoding.UTF8.GetByteCount(expectedUtf8));

            Assert.Equal("Sales.Table.sql", capturedSave?.SuggestedFileName);
            Assert.Equal(expectedUtf8, Encoding.UTF8.GetString(bytes[3..]));

            // Error on one of the selected tables shows ErrorDialog and opens nothing.
            window.GenerateObjectScript = (_, request, _, _, _) =>
                request.ObjectName == "Customer"
                    ? Task.FromException<string>(SmoScriptingException.Encrypted(SmoObjectFamily.Table, request.DisplayName))
                    : Task.FromResult($"CREATE TABLE [dbo].[{request.ObjectName}] (Id int)\nGO\n");
            var failingTarget = FindScriptAsTarget(view.BuildSelectionContextMenuItems(view.Model.SelectedItems),
                ScriptAsAction.Create, ScriptAsTarget.NewQueryEditorWindow);
            failingTarget.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync(window);

            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            errorDialog.Close();
            await IdleAsync(window);
            Assert.Equal(docsBefore + 1, factory.GetOpenDocuments(layout).Count);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE008_7_7_MultiSelectDeleteOpensDeleteObjectDialogAndDropsAllSelectedTables()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var (root, session) = ConnectThreeTables(window);
            var dropped = new List<string>();
            window.OpenDeleteObjectSession = (_, _) => Task.FromResult(
                new TaskDialogSession<IDeleteObjectSession>(
                    new FakeDeleteSession((target, _) =>
                    {
                        dropped.Add(target.Name);
                        session.RemoveTable(target.SchemaName ?? "dbo", target.Name);
                        return Task.CompletedTask;
                    }),
                    new TaskDialogConnection("srv01", "sa", "16.0.4135", "Developer", 55, "SQL Server Authentication", "False", "SQL_Latin1_General_CP1_CI_AS"),
                    CanAlter: true));

            window.Commands["ObjectExplorerDetails"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerDetailsView>());
            await OpenTablesAsync(window, root);

            ClickRow(window, view, "dbo.Customer", RawInputModifiers.None);
            ClickRow(window, view, "dbo.Orders", RawInputModifiers.Control);
            ClickRow(window, view, "dbo.AuditLog", RawInputModifiers.Control);

            // Context menu Delete opens Delete Object listing all three tables; Cancel drops nothing.
            RightClickRow(window, view, "dbo.Orders");
            var deleteItem = Assert.Single(view.RowContextMenu.Items.OfType<MenuItem>(), item => item.Name == "ObjectExplorerDelete");
            Assert.True(deleteItem.Command!.CanExecute(null));
            deleteItem.Command.Execute(null);
            await IdleAsync(window);

            var dialog = Assert.Single(window.OwnedWindows);
            Assert.Equal("Delete Object", dialog.Title);
            var rowNames = dialog.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Name == "DeleteObjectRowName")
                .Select(t => t.Text ?? string.Empty)
                .ToArray();
            Assert.Equal(["Customer", "Orders", "AuditLog"], rowNames);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "O-43-delete");

            Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TaskCancel"));
            await IdleAsync(window);
            Assert.Empty(window.OwnedWindows);
            Assert.Empty(dropped);

            // Pressing Del while OED list has focus opens Delete Object for all three selected tables; OK drops all three and refreshes OED.
            view.List.Focus();
            Update(window);
            Press(window, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
            await IdleAsync(window);

            dialog = Assert.Single(window.OwnedWindows);
            Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TaskOK"));
            await IdleAsync(window);

            Assert.Empty(window.OwnedWindows);
            Assert.Equal(["Customer", "Orders", "AuditLog"], dropped);
            Assert.Empty(ObjectTexts(view));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE008_7_4_CtrlCInListCopiesSelectedRowsTabSeparated()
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
            ClickRow(window, view, "dbo.Orders", RawInputModifiers.Control);
            view.List.Focus();
            Update(window);

            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
            window.KeyRelease(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
            await IdleAsync(window);

            var clipboard = await window.Clipboard!.TryGetTextAsync();
            Assert.NotNull(clipboard);
            var lines = clipboard.Split(Environment.NewLine);
            Assert.Equal(2, lines.Length);
            Assert.StartsWith("dbo.Customer\tdbo\t", lines[0], StringComparison.Ordinal);
            Assert.StartsWith("dbo.Orders\tdbo\t", lines[1], StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    private static void RightClickRow(MainWindow window, ObjectExplorerDetailsView view, string text)
    {
        var item = view.Model.Items.Single(node => node.Text == text);
        view.List.ScrollIntoView(item);
        Update(window);
        var container = Assert.IsAssignableFrom<Control>(view.List.ContainerFromItem(item));
        var point = container.TranslatePoint(new Point(20, container.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
        Update(window);
    }

    private static MenuItem FindScriptAsTarget(MenuFlyout menu, ScriptAsAction action, ScriptAsTarget target) =>
        FindScriptAsTarget(menu.Items.Cast<Control>(), action, target);

    private static MenuItem FindScriptAsTarget(IEnumerable<Control> items, ScriptAsAction action, ScriptAsTarget target)
    {
        var scriptMenu = Assert.Single(items.OfType<MenuItem>(), item => item.Name == "ObjectExplorerScriptAs");
        var actionItem = Assert.Single(scriptMenu.Items.OfType<MenuItem>(), item => item.Name == $"ScriptAs_{action}");
        return Assert.Single(actionItem.Items.OfType<MenuItem>(), item => item.Name == $"ScriptAs_{action}_{target}");
    }

    private static async Task IdleAsync(MainWindow window)
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        Update(window);
    }

    private static async Task<byte[]> WaitForFileBytesAsync(MainWindow window, string path, int minBytes)
    {
        byte[] bytes = [];
        for (var i = 0; i < 200; i++)
        {
            await IdleAsync(window);
            try
            {
                bytes = await File.ReadAllBytesAsync(path);
                if (bytes.Length >= minBytes)
                    return bytes;
            }
            catch (IOException)
            {
                // File stream may still be open for writing.
            }
            await Task.Delay(10);
        }
        return bytes;
    }

    private static (ObjectExplorerNode Root, MultiSelectServerSession Session) ConnectThreeTables(MainWindow window)
    {
        var session = new MultiSelectServerSession(new ServerFacts("srv01", "16.0.4135", "sa"));
        var (root, _) = window.Explorer.ConnectServer(session);
        Update(window);
        return (root, session);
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

    private static void Capture(MainWindow window, string captureDir, string prefix, int width = 1100)
    {
        Directory.CreateDirectory(captureDir);
        window.Width = width;
        window.Height = 640;
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            window.RequestedThemeVariant = variant;
            Update(window);
            Update(window);
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, 640), new Vector(96, 96));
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

        public List<(string? Database, string Pattern)> Searches { get; } = [];
        public Task? DeferSearch { get; set; }
        public Task? DeferredSearchCompletion { get; private set; }
        public CancellationToken SearchToken { get; private set; }

        public Task SearchDetailsAsync(string? databaseName, string pattern,
            Action<ObjectExplorerSearchResult> onResult, CancellationToken cancellationToken = default)
        {
            Searches.Add((databaseName, pattern));
            SearchToken = cancellationToken;
            onResult(new("dm_os_performance_counters", "sys", "V", "VIEW", 200, true, null, null, databaseName ?? "Sales"));
            if (DeferSearch is not { } completion)
                return Task.CompletedTask;
            return DeferredSearchCompletion = SendLateResultAsync(completion);

            async Task SendLateResultAsync(Task wait)
            {
                await wait;
                onResult(new("late", "sys", "V", "VIEW", 201, true, null, null, databaseName ?? "Sales"));
            }
        }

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
                ObjectExplorerFolderKind.Views =>
                    ObjectExplorerTablesAndViews.CreateViewsFolderChildren(db, []),
                ObjectExplorerFolderKind.SystemViews =>
                    ObjectExplorerTablesAndViews.CreateSystemViewNodes(db,
                        [new("sys", "dm_os_performance_counters", 200, IsMsShipped: true)]),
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

    private sealed class MultiSelectServerSession(ServerFacts facts) : IServerSession
    {
        private readonly List<DatabaseCatalogEntry> _databases =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        private readonly List<TableCatalogEntry> _tables =
        [
            new("dbo", "AuditLog", 102, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false),
            new("dbo", "Customer", 100, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false),
            new("dbo", "Orders", 101, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false)
        ];

        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;
        public List<string> OpenedDatabases { get; } = [];

        public void RemoveTable(string schema, string name) =>
            _tables.RemoveAll(t =>
                string.Equals(t.SchemaName, schema, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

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
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(_databases),
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Tables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateTablesFolderChildren(db, _tables),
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
                    new("AuditLog", 102, new Dictionary<string, object?> { ["createDate"] = new DateTime(2025, 2, 10), ["rowCount"] = 12L }),
                    new("Customer", 100, new Dictionary<string, object?> { ["createDate"] = new DateTime(2024, 3, 14), ["rowCount"] = 500L }),
                    new("Orders", 101, new Dictionary<string, object?> { ["createDate"] = new DateTime(2025, 1, 2), ["rowCount"] = 20L })
                ]
                : [];
            return Task.FromResult(rows);
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(Profile.Database, cancellationToken);

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default)
        {
            OpenedDatabases.Add(database);
            return Task.FromResult<IQuerySession>(new FakeQuerySession(Profile.Server, Profile.Login, database));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeQuerySession(string server, string login, string database) : IQuerySession
    {
        public string Server { get; } = server;
        public string Login { get; } = login;
        public string Database { get; } = database;
        public int Spid => 56;
        public ConnectionProfile? Profile => new(Server, Login) { Database = Database };

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, CanReuseConnection: true));

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession(Server, Login, Database));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeDeleteSession(Func<DeleteObjectTarget, DeleteObjectOptions, Task> onDrop) : IDeleteObjectSession
    {
        public Task DropObjectAsync(DeleteObjectTarget target, DeleteObjectOptions options, CancellationToken cancellationToken = default) =>
            onDrop(target, options);

        public Task<ObjectDependencyItem> LoadDependenciesAsync(
            DeleteObjectTarget target,
            ObjectDependencyDirection direction,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ObjectDependencyItem(target.SchemaName, target.Name, target.DefaultObjectTypeLabel, string.Empty, ObjectExplorerNodeKind.Table));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
