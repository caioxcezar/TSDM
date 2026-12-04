using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class DocumentTabMenuAndPinTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("tsdm-tabmenu-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    private MainWindow OpenWindow(SettingsStore? settings = null)
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var window = new MainWindow(new WindowLayoutStore(paths, _ => { }), settings ?? new SettingsStore(paths, _ => { }))
        {
            OpenDisconnectedNewQuery = true
        };
        window.Show();
        Update(window);
        return window;
    }

    [AvaloniaFact]
    public async Task SH006_SingleUnsavedDocumentTabMenu_ShowsTwelveRowsAndDisablesBulkCloseUntilMoreTabsOpen()
    {
        var savedPath = Path.Combine(_directory, "Customer_Report.sql");
        var window = OpenWindow();
        try
        {
            var doc = OpenQuery(window, "SELECT 1;");
            var items = OpenTabMenuItems(window, doc);

            Assert.Equal(
                ["SaveTab", "RenameTab", "CloseTab", "CloseOtherTabs", "CloseTabsToTheRight", "CloseAllTabs",
                    "RestoreClosedTab", "MoveToNewWindow", "Duplicate", "PinTab", "CopyFullPath", "OpenContainingFolder"],
                items.Select(item => item.Name));

            var saveItem = items[0];
            Assert.Equal("Save SQLQuery1.sql", saveItem.Header);
            Assert.Equal(new KeyGesture(Key.S, KeyModifiers.Control), saveItem.InputGesture);
            Assert.True(saveItem.Command!.CanExecute(null));
            Assert.Equal("Rename Tab", items[1].Header);
            Assert.False(items[1].Command!.CanExecute(null));
            Assert.Equal(new KeyGesture(Key.W, KeyModifiers.Control), items[2].InputGesture);
            Assert.True(items[2].Command!.CanExecute(null));
            Assert.False(items[3].Command!.CanExecute(null)); // Close Other Tabs (single tab)
            Assert.False(items[4].Command!.CanExecute(null)); // Close Tabs to the Right (last tab)
            Assert.True(items[5].Command!.CanExecute(null));
            Assert.False(items[6].Command!.CanExecute(null));
            var restoreHeader = Assert.IsType<StackPanel>(items[6].Header);
            Assert.Equal(["Restore Closed Tab", "Ctrl+K, Ctrl+Z"],
                restoreHeader.Children.OfType<TextBlock>().Select(text => text.Text));
            Assert.Equal("Move To New Window", items[7].Header);
            Assert.True(items[7].Command!.CanExecute(null));
            Assert.Equal("Duplicate", items[8].Header);
            Assert.False(items[8].IsEnabled);
            Assert.IsType<MenuItem>(Assert.Single(items[8].Items));
            Assert.Equal("Pin Tab", items[9].Header);
            Assert.True(items[9].Command!.CanExecute(null));
            Assert.Equal("Copy Full Path", items[10].Header);
            Assert.False(items[10].Command!.CanExecute(null));
            Assert.Equal("Open Containing Folder", items[11].Header);
            Assert.False(items[11].Command!.CanExecute(null));

            var query = doc.GetValue(QueryDocument.StateProperty)!;
            query.PickFile = async _ =>
                Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(savedPath));
            await File.WriteAllTextAsync(savedPath, string.Empty);

            // Save via the tab context menu item.
            saveItem.Command.Execute(null);
            await WaitForAsync(() => !doc.IsModified && File.ReadAllText(savedPath) == "SELECT 1;", window);

            var savedItems = OpenTabMenuItems(window, doc);
            Assert.Equal("Save Customer__Report.sql", savedItems[0].Header);
            Assert.DoesNotContain(savedItems, item => item.Name == "RenameTab");
            Assert.True(savedItems.Single(item => item.Name == "CopyFullPath").Command!.CanExecute(null));
            Assert.True(savedItems.Single(item => item.Name == "OpenContainingFolder").Command!.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_DocumentTabMenuReflectsReboundAndRemovedShortcuts()
    {
        var window = OpenWindow();
        try
        {
            var doc = OpenQuery(window, "SELECT 1;");
            var closeShortcut = KeyChord.Parse("Ctrl+Shift+W");
            var restoreShortcut = KeyChord.Parse("Ctrl+K, Ctrl+Y");
            Assert.True(window.KeyMap.Assign("CloseDocument", closeShortcut, KeyBindingScopes.Document));
            Assert.True(window.KeyMap.Assign("RestoreClosedTab", restoreShortcut));

            var items = OpenTabMenuItems(window, doc);
            var closeItem = Assert.Single(items, item => item.Name == "CloseTab");
            Assert.Equal(new KeyGesture(Key.W, KeyModifiers.Control | KeyModifiers.Shift), closeItem.InputGesture);
            var restoreItem = Assert.Single(items, item => item.Name == "RestoreClosedTab");
            Assert.False(restoreItem.Command!.CanExecute(null));
            var restoreHeader = Assert.IsType<StackPanel>(restoreItem.Header);
            Assert.Equal(["Restore Closed Tab", "Ctrl+K, Ctrl+Y"],
                restoreHeader.Children.OfType<TextBlock>().Select(text => text.Text));

            Assert.True(window.KeyMap.Remove("CloseDocument", closeShortcut, KeyBindingScopes.Document));
            Assert.True(window.KeyMap.Remove("CloseDocument", KeyChord.Parse("Ctrl+W"), KeyBindingScopes.Document));
            Assert.True(window.KeyMap.Remove("RestoreClosedTab", restoreShortcut, KeyBindingScopes.Global));
            Assert.True(window.KeyMap.Remove("RestoreClosedTab", KeyChord.Parse("Ctrl+K, Ctrl+Z"), KeyBindingScopes.Global));

            items = OpenTabMenuItems(window, doc);
            Assert.Null(Assert.Single(items, item => item.Name == "CloseTab").InputGesture);
            restoreItem = Assert.Single(items, item => item.Name == "RestoreClosedTab");
            Assert.Null(restoreItem.InputGesture);
            Assert.Equal("Restore Closed Tab", restoreItem.Header);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH006_CopyFullPathAndOpenContainingFolder_ExecuteForPathBackedDocsAndDisableForNonFileDocs()
    {
        var savedPath = Path.Combine(_directory, "SalesSummary.sql");
        await File.WriteAllTextAsync(savedPath, "SELECT 42;");

        var window = OpenWindow();
        string? copiedPath = null;
        string? openedPath = null;
        var launchResult = true;
        window.CopyToClipboard = text =>
        {
            copiedPath = text;
            return Task.CompletedTask;
        };
        window.OpenContainingFolderHandler = path =>
        {
            openedPath = path;
            return Task.FromResult(launchResult);
        };

        try
        {
            var doc = OpenQuery(window, "SELECT 42;");
            var query = doc.GetValue(QueryDocument.StateProperty)!;
            query.PickFile = async _ =>
                Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(savedPath));
            Assert.True(await query.SaveAsync());
            Update(window);

            var items = OpenTabMenuItems(window, doc);
            var copyPath = Assert.Single(items, item => item.Name == "CopyFullPath");
            var openFolder = Assert.Single(items, item => item.Name == "OpenContainingFolder");
            Assert.True(copyPath.Command!.CanExecute(null));
            Assert.True(openFolder.Command!.CanExecute(null));

            copyPath.Command.Execute(null);
            Update(window);
            Assert.Equal(savedPath, copiedPath);

            openFolder.Command.Execute(null);
            Update(window);
            Assert.Equal(savedPath, openedPath);

            // Failure to launch the file manager presents a localized error dialog.
            launchResult = false;
            openFolder.Command.Execute(null);
            await WaitForAsync(() => window.OwnedWindows.OfType<ErrorDialog>().Any(), window);
            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Equal("Open Containing Folder", errorDialog.Title);
            errorDialog.Close();
            Update(window);

            // Non-file Options document keeps Copy Full Path, Open Containing Folder, and Save disabled.
            window.Commands["Options"].Execute(null);
            Update(window);
            var dock = FindPrimaryDock(window);
            var optionsDoc = Assert.IsType<Document>(dock.ActiveDockable);
            var optionsItems = OpenTabMenuItems(window, optionsDoc);
            Assert.DoesNotContain(optionsItems, item => item.Name == "RenameTab");
            Assert.False(Assert.Single(optionsItems, item => item.Name == "SaveTab").Command!.CanExecute(null));
            Assert.False(Assert.Single(optionsItems, item => item.Name == "CopyFullPath").Command!.CanExecute(null));
            Assert.False(Assert.Single(optionsItems, item => item.Name == "OpenContainingFolder").Command!.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_PinTab_MovesPinnedTabsLeftOfUnpinnedAndUpdatesContextAndWindowMenus()
    {
        var window = OpenWindow();
        try
        {
            var dock = FindPrimaryDock(window);
            var q1 = OpenQuery(window, string.Empty);
            var q2 = OpenQuery(window, string.Empty);
            var q3 = OpenQuery(window, string.Empty);
            // Default InsertNewTabsToRight = false -> [q3, q2, q1]
            Assert.Equal([q3, q2, q1], dock.VisibleDockables);

            // Pin inactive q1 via context menu -> moves to index 0, keeping q3 active.
            var q1Menu = OpenTabMenuItems(window, q1);
            var pinQ1 = Assert.Single(q1Menu, item => item.Name == "PinTab");
            Assert.Equal("Pin Tab", pinQ1.Header);
            pinQ1.Command!.Execute(null);
            Update(window);

            Assert.True(MainWindow.GetIsDocumentPinned(q1));
            Assert.Equal([q1, q3, q2], dock.VisibleDockables);
            Assert.Same(q3, dock.ActiveDockable);

            // Context menu on pinned q1 now shows Unpin Tab and Close All But Pinned.
            var pinnedQ1Menu = OpenTabMenuItems(window, q1);
            Assert.Equal("Unpin Tab", Assert.Single(pinnedQ1Menu, item => item.Name == "PinTab").Header);
            var closeAllButPinned = Assert.Single(pinnedQ1Menu, item => item.Name == "CloseAllButPinned");
            Assert.Equal("Close All But Pinned", closeAllButPinned.Header);
            Assert.True(closeAllButPinned.Command!.CanExecute(null));

            // Window -> Pin Tab pins the active document (q3) -> moves to index 1 (after q1) and changes header to Unpin Tab.
            var windowMenu = FindWindowMenu(window);
            var windowPin = Assert.Single(windowMenu.Items.OfType<MenuItem>(), item => item.Name == "PinTab");
            Assert.Equal("Pin Tab", windowPin.Header);
            Assert.True(windowPin.Command!.CanExecute(null));
            windowPin.Command.Execute(null);
            Update(window);

            Assert.True(MainWindow.GetIsDocumentPinned(q3));
            Assert.Equal([q1, q3, q2], dock.VisibleDockables);
            Assert.Same(q3, dock.ActiveDockable);
            Assert.Equal("Unpin Tab", windowPin.Header);

            // New query q4 inserts after pinned tabs (index 2), to the left of unpinned q2.
            var q4 = OpenQuery(window, string.Empty);
            Assert.Equal([q1, q3, q4, q2], dock.VisibleDockables);
            Assert.Same(q4, dock.ActiveDockable);
            Assert.Equal("Pin Tab", windowPin.Header);

            // Unpin q1 -> moves right after remaining pinned tab q3, left of unpinned q4 & q2.
            var unpinQ1 = Assert.Single(OpenTabMenuItems(window, q1), item => item.Name == "PinTab");
            Assert.Equal("Unpin Tab", unpinQ1.Header);
            unpinQ1.Command!.Execute(null);
            Update(window);

            Assert.False(MainWindow.GetIsDocumentPinned(q1));
            Assert.Equal([q3, q1, q4, q2], dock.VisibleDockables);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_TabPinButton_TogglesPinStateAndRespectsTabSettings()
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var settings = new SettingsStore(paths, _ => { });
        var window = OpenWindow(settings);
        try
        {
            var dock = FindPrimaryDock(window);
            var q1 = OpenQuery(window, string.Empty);
            var q2 = OpenQuery(window, string.Empty);

            var q2Tab = FindTab(window, q2);
            var q2Pin = FindTabPinButton(q2Tab);
            var q2Close = FindTabCloseButton(q2Tab);

            Assert.Equal("Toggle pin status", AutomationProperties.GetName(q2Pin));
            Assert.Equal("Toggle pin status", ToolTip.GetTip(q2Pin));
            Assert.Equal("Close (Ctrl+F4)", AutomationProperties.GetName(q2Close));
            Assert.Equal("Close (Ctrl+F4)", ToolTip.GetTip(q2Close));
            Assert.True(q2Pin.IsEffectivelyVisible);
            Assert.True(q2Close.IsEffectivelyVisible);
            Assert.False(q2Pin.IsChecked == true);

            // Inactive unpinned q1 hides both buttons when not hovered.
            var q1Tab = FindTab(window, q1);
            var q1Pin = FindTabPinButton(q1Tab);
            var q1Close = FindTabCloseButton(q1Tab);
            Assert.False(q1Pin.IsEffectivelyVisible);
            Assert.False(q1Close.IsEffectivelyVisible);

            // Click q2's pin button to pin it.
            q2Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.True(MainWindow.GetIsDocumentPinned(q2));
            Assert.Contains("pinned", FindTab(window, q2).Classes);
            var q2PinAfter = FindTabPinButton(FindTab(window, q2));
            Assert.True(q2PinAfter.IsChecked == true);

            // Activate q1 so q2 is inactive: pinned q2 keeps its pin button visible!
            dock.ActiveDockable = q1;
            Update(window);
            Assert.True(FindTabPinButton(FindTab(window, q2)).IsEffectivelyVisible);

            // Turning off ShowPinButtonOnUnpinnedTabs hides pin on unpinned active q1 but keeps it on pinned q2.
            settings.Set(SettingsStore.ShowPinButtonOnUnpinnedTabs, false);
            Update(window);
            Assert.Contains("hideUnpinnedTabPinButton", window.Classes);
            Assert.False(FindTabPinButton(FindTab(window, q1)).IsEffectivelyVisible);
            Assert.True(FindTabPinButton(FindTab(window, q2)).IsEffectivelyVisible);

            // Turning off ShowCloseButtonOnTabs hides the tab close button while keeping pinned tab's pin button visible.
            settings.Set(SettingsStore.ShowCloseButtonOnTabs, false);
            Update(window);
            Assert.False(FindTabCloseButton(FindTab(window, q1)).IsEffectivelyVisible);
            Assert.True(FindTabPinButton(FindTab(window, q2)).IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_CloseOtherTabs_CloseTabsToRight_CloseAllButPinned_And_CloseAllTabs_PreservePinnedRules()
    {
        var window = OpenWindow();
        try
        {
            var dock = FindPrimaryDock(window);
            var q1 = OpenQuery(window, string.Empty);
            var q2 = OpenQuery(window, string.Empty);
            var q3 = OpenQuery(window, string.Empty);
            var q4 = OpenQuery(window, string.Empty);

            // Pin q1 -> [q1(pinned), q4, q3, q2]
            window.Commands["PinTab"].Execute(q1);
            Update(window);
            Assert.Equal([q1, q4, q3, q2], dock.VisibleDockables);

            // Close Tabs to the Right on q4 closes q3 and q2, keeping q1 and q4.
            var q4Menu = OpenTabMenuItems(window, q4);
            Assert.Single(q4Menu, item => item.Name == "CloseTabsToTheRight").Command!.Execute(null);
            Update(window);
            Assert.Equal([q1, q4], dock.VisibleDockables);

            // With [q1(pinned), q4], Close Other Tabs on q4 is disabled because q1 is pinned.
            var q4MenuAfter = OpenTabMenuItems(window, q4);
            Assert.False(Assert.Single(q4MenuAfter, item => item.Name == "CloseOtherTabs").Command!.CanExecute(null));

            // Open q5 -> [q1(pinned), q5, q4]. Close Other Tabs on q5 closes q4 and preserves pinned q1.
            var q5 = OpenQuery(window, string.Empty);
            Assert.Equal([q1, q5, q4], dock.VisibleDockables);
            var q5Menu = OpenTabMenuItems(window, q5);
            var closeOthers = Assert.Single(q5Menu, item => item.Name == "CloseOtherTabs");
            Assert.True(closeOthers.Command!.CanExecute(null));
            closeOthers.Command.Execute(null);
            Update(window);
            Assert.Equal([q1, q5], dock.VisibleDockables);

            // Close All But Pinned closes unpinned q5 and keeps pinned q1.
            var closeButPinned = Assert.Single(OpenTabMenuItems(window, q1), item => item.Name == "CloseAllButPinned");
            Assert.True(closeButPinned.Command!.CanExecute(null));
            closeButPinned.Command.Execute(null);
            Update(window);
            Assert.Equal([q1], dock.VisibleDockables);

            // Now only pinned q1 remains: Close All But Pinned is disabled, Window -> Close All Tabs closes q1.
            Assert.False(Assert.Single(OpenTabMenuItems(window, q1), item => item.Name == "CloseAllButPinned").Command!.CanExecute(null));
            var windowMenu = FindWindowMenu(window);
            var closeAll = Assert.Single(windowMenu.Items.OfType<MenuItem>(), item => item.Name == "CloseAllTabs");
            Assert.True(closeAll.Command!.CanExecute(null));
            closeAll.Command.Execute(null);
            Update(window);
            Assert.Empty(dock.VisibleDockables!);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S15_DragTearsOffAndRedocksTheSameDirtyEditor()
    {
        var window = OpenWindow();
        Document? document = null;
        try
        {
            const string query = "SELECT CustomerId FROM dbo.Customer;";
            var mainTab = OpenQuery(window, "");
            document = OpenQuery(window, query);
            var view = Assert.IsType<QueryDocumentView>(document.Content);
            var editor = view.Editor;
            Assert.True(document.IsModified);
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsAssignableFrom<IRootDock>(host.Layout);
            var primary = FindPrimaryDock(window);
            var tearOff = new Point(window.ClientSize.Width + 80, 120);

            BeginTabDrag(window, document, tearOff);
            Assert.True(host.IsDraggingDock);
            window.MouseUp(tearOff, MouseButton.Left);
            Update(window);

            var floating = Assert.IsAssignableFrom<Window>(Assert.Single(root.Windows!).Host);
            Update(floating);
            Assert.True(floating.IsVisible);
            Assert.Contains(view, floating.GetVisualDescendants());
            Assert.Same(mainTab, Assert.Single(primary.VisibleDockables!));

            // Keep the host clear of the main well so the guide hit-test reaches the shell.
            floating.Position = window.PointToScreen(new Point(window.ClientSize.Width + 20, 0));
            Update(floating);
            var floatingHost = Assert.Single(floating.GetVisualDescendants().OfType<DockControl>());
            var well = Assert.Single(host.GetVisualDescendants().OfType<DocumentDockControl>());
            var wellCenter = new Point(well.Bounds.Width / 2, well.Bounds.Height / 2);
            BeginTabDrag(floating, document, floating.PointToClient(well.PointToScreen(wellCenter)));
            Update(window);
            Assert.True(floatingHost.IsDraggingDock);
            var guide = Assert.Single(window.GetVisualDescendants().OfType<DockTarget>(), target => target.IsEffectivelyVisible);
            var selector = Assert.IsAssignableFrom<Control>(guide.GetSelector(DockOperation.Right));
            Assert.True(selector.IsEffectivelyVisible);
            var selectorCenter = new Point(selector.Bounds.Width / 2, selector.Bounds.Height / 2);
            var drop = floating.PointToClient(selector.PointToScreen(selectorCenter));
            floating.MouseMove(drop, RawInputModifiers.LeftMouseButton);
            Update(window);
            floating.MouseUp(drop, MouseButton.Left);
            Update(window);

            Assert.False(floating.IsVisible);
            Assert.Empty(root.Windows!);
            var newGroup = Assert.IsType<DocumentDock>(document.Owner);
            Assert.NotSame(primary, newGroup);
            Assert.Contains(newGroup, factory.GetDocumentGroups(root));
            Assert.Same(document, Assert.Single(newGroup.VisibleDockables!));
            var restoredView = Assert.IsType<QueryDocumentView>(document.Content);
            Assert.Contains(restoredView, window.GetVisualDescendants());
            Assert.Same(editor, restoredView.Editor);
            Assert.Equal(query, editor.Text);
            Assert.True(document.IsModified);
        }
        finally
        {
            document?.IsModified = false;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void S15_DockReturnsTheSameDirtyEditorToPrimaryWhenOriginalGroupDisappears()
    {
        var window = OpenWindow();
        Document? document = null;
        try
        {
            const string query = "SELECT CustomerId FROM dbo.Customer;";
            var mainTab = OpenQuery(window, "");
            document = OpenQuery(window, query);
            var view = Assert.IsType<QueryDocumentView>(document.Content);
            var editor = view.Editor;
            Assert.True(document.IsModified);
            var factory = Assert.IsType<ShellDockFactory>(document.Factory);
            var root = Assert.IsAssignableFrom<IRootDock>(factory.FindRoot(document));
            var primary = FindPrimaryDock(window);
            Assert.True(factory.NewVerticalTabGroup(document));
            var originalGroup = Assert.IsType<DocumentDock>(document.Owner);
            Assert.NotSame(primary, originalGroup);
            Assert.Same(mainTab, Assert.Single(primary.VisibleDockables!));
            Assert.Same(document, Assert.Single(originalGroup.VisibleDockables!));

            var move = Assert.Single(OpenTabMenuItems(window, document), item => item.Name == "MoveToNewWindow");
            Assert.True(move.Command!.CanExecute(null));
            move.Command.Execute(null);
            Update(window);

            Assert.Same(primary, Assert.Single(factory.GetDocumentGroups(root)));
            var floating = Assert.IsAssignableFrom<Window>(Assert.Single(root.Windows!).Host);
            Assert.True(floating.IsVisible);
            var dock = Assert.Single(OpenTabMenuItems(floating, document), item => item.Name == "DockTab");
            Assert.True(dock.Command!.CanExecute(null));
            dock.Command.Execute(null);
            Update(window);

            Assert.False(floating.IsVisible);
            Assert.Empty(root.Windows!);
            Assert.Same(primary, document.Owner);
            Assert.Same(document, primary.ActiveDockable);
            var restoredView = Assert.IsType<QueryDocumentView>(document.Content);
            Assert.Contains(restoredView, window.GetVisualDescendants());
            Assert.Same(editor, restoredView.Editor);
            Assert.Equal(query, editor.Text);
            Assert.True(document.IsModified);
        }
        finally
        {
            document?.IsModified = false;
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void S15_DocumentTabMenuFloatsAndReturnsTheSameDirtyEditor(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var window = OpenWindow();
        Document? document = null;
        try
        {
            var mainTab = OpenQuery(window, "");
            var sibling = OpenQuery(window, "");
            document = OpenQuery(window, "SELECT CustomerId, Name\nFROM dbo.Customer;");
            var view = Assert.IsType<QueryDocumentView>(document.Content);
            var factory = Assert.IsType<ShellDockFactory>(document.Factory);
            var root = Assert.IsAssignableFrom<IRootDock>(factory.FindRoot(document));
            Assert.True(factory.NewVerticalTabGroup(document));
            Assert.True(factory.MoveToNextTabGroup(sibling));
            Update(window);
            var originalGroup = document.Owner;

            var move = Assert.Single(OpenTabMenuItems(window, document), item => item.Name == "MoveToNewWindow");
            Assert.True(move.Command!.CanExecute(null));
            move.Command.Execute(null);
            Update(window);

            var floating = Assert.IsAssignableFrom<Window>(Assert.Single(root.Windows!).Host);
            Update(floating);
            Assert.True(floating.IsVisible);
            Assert.Same(view, Assert.Single(floating.GetVisualDescendants().OfType<QueryDocumentView>()));
            Assert.Same(originalGroup, sibling.Owner);

            var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S15_SCREENSHOTS");
            if (!string.IsNullOrWhiteSpace(directory))
            {
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(floating.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(floating);
                bitmap.Save(Path.Combine(directory, $"S-15-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            var dock = Assert.Single(OpenTabMenuItems(floating, document), item => item.Name == "DockTab");
            Assert.True(dock.Command!.CanExecute(null));
            dock.Command.Execute(null);
            Update(window);
            Assert.False(floating.IsVisible);
            Assert.Empty(root.Windows!);
            Assert.Same(originalGroup, document.Owner);
            Assert.NotSame(mainTab.Owner, document.Owner);
            Assert.Contains(view, window.GetVisualDescendants());
            Assert.Equal("SELECT CustomerId, Name\nFROM dbo.Customer;", view.Editor.Text);
            Assert.True(document.IsModified);
        }
        finally
        {
            document?.IsModified = false;
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureS17Screenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S17_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Default);
        var savedPath = Path.Combine(_directory, "SalesReport.sql");
        await File.WriteAllTextAsync(savedPath, "SELECT CustomerId, Name, Email\nFROM dbo.Customer\nWHERE IsActive = 1\nORDER BY Name;");
        var window = OpenWindow();
        try
        {
            var q1 = OpenQuery(window, "SELECT CustomerId, Name, Email\nFROM dbo.Customer\nWHERE IsActive = 1\nORDER BY Name;");
            var query1 = q1.GetValue(QueryDocument.StateProperty)!;
            query1.PickFile = async _ =>
                Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(savedPath));
            Assert.True(await query1.SaveAsync());
            Update(window);

            var q2 = OpenQuery(window, "-- Active unsaved query tab\nSELECT TOP (25) OrderId, OrderDate, TotalAmount\nFROM dbo.[Order]\nORDER BY OrderDate DESC;");
            q2.IsModified = false;

            // Pin the saved query tab so both pinned and active unpinned tabs are visible.
            window.Commands["PinTab"].Execute(q1);
            Update(window);

            // Right-click the saved pinned tab so the context menu opens anchored under the tab.
            var pinnedTab = FindTab(window, q1);
            var tabPoint = pinnedTab.TranslatePoint(new Point(pinnedTab.Bounds.Width * 0.35, pinnedTab.Bounds.Height * 0.7), window)!.Value;
            window.MouseMove(tabPoint);
            window.MouseDown(tabPoint, MouseButton.Right);
            window.MouseUp(tabPoint, MouseButton.Right);
            Update(window);

            Directory.CreateDirectory(directory);
            var size = window.ClientSize;
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(size, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"S-17-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            (pinnedTab.DocumentContextMenu as ContextMenu)?.Close();
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static DocumentDock FindPrimaryDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static Document OpenQuery(MainWindow window, string text)
    {
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        var dock = FindPrimaryDock(window);
        var doc = Assert.IsType<Document>(dock.ActiveDockable);
        if (!string.IsNullOrEmpty(text))
        {
            Assert.IsType<QueryDocumentView>(doc.Content).Editor.Text = text;
            Update(window);
        }
        return doc;
    }

    private static void BeginTabDrag(Window window, Document document, Point destination)
    {
        var tab = FindTab(window, document);
        var start = tab.TranslatePoint(new Point(tab.Bounds.Width * 0.35, tab.Bounds.Height / 2), window)!.Value;
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(destination, RawInputModifiers.LeftMouseButton);
        Update(window);
    }

    private static DocumentTabStripItem FindTab(Window window, Document tab) =>
        Assert.Single(window.GetVisualDescendants().OfType<DocumentTabStripItem>(), item => ReferenceEquals(item.DataContext, tab));

    private static ToggleButton FindTabPinButton(DocumentTabStripItem tab)
    {
        var presenter = Assert.Single(tab.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>(),
            p => p.Name == "PART_ClosePresenter");
        return Assert.Single(presenter.GetVisualDescendants().OfType<ToggleButton>(), b => b.Name == "PART_TabPinButton");
    }

    private static Button FindTabCloseButton(DocumentTabStripItem tab)
    {
        var presenter = Assert.Single(tab.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>(),
            p => p.Name == "PART_ClosePresenter");
        return Assert.Single(presenter.GetVisualDescendants().OfType<Button>(), b => b.Name == "PART_TabCloseButton");
    }

    private static MenuItem FindWindowMenu(Window window)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
        var windowMenu = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "WindowMenu");
        windowMenu.Open();
        Update(window);
        return windowMenu;
    }

    private static MenuItem[] OpenTabMenuItems(Window window, Document document)
    {
        Update(window);
        var tab = FindTab(window, document);
        var menu = Assert.IsAssignableFrom<ContextMenu>(tab.DocumentContextMenu);
        menu.Open();
        Update(window);
        var items = menu.Items.OfType<MenuItem>().ToArray();
        menu.Close();
        Update(window);
        return items;
    }

    private static async Task WaitForAsync(Func<bool> predicate, Window window)
    {
        for (var i = 0; i < 60 && !predicate(); i++)
        {
            Update(window);
            await Task.Delay(10);
        }
        Update(window);
        Assert.True(predicate());
    }

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
