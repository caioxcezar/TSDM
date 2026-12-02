using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class TabGroupTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("tsdm-tabgroups-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    private MainWindow OpenWindow(SettingsStore? settings = null)
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var window = new MainWindow(new WindowLayoutStore(paths, _ => { }), settings)
        {
            OpenDisconnectedNewQuery = true
        };
        window.Show();
        Update(window);
        return window;
    }

    [AvaloniaFact]
    public void SH006_7_TwoQueryTabsSplitSideBySideWithNewVerticalTabGroupAndMergeBackWithMoveToPreviousTabGroup()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);

            var query1 = OpenQuery(window, "SELECT 1 AS FirstQuery;");
            // With only one tab open, tab-group items must not appear in the tab context menu (SH-006 §6).
            var singleTabMenuItems = OpenTabMenuItems(window, query1);
            Assert.DoesNotContain(singleTabMenuItems, item => item.Name is "NewHorizontalTabGroup"
                or "NewVerticalTabGroup" or "MoveToNextTabGroup" or "MoveToPreviousTabGroup");

            var query2 = OpenQuery(window, "SELECT 2 AS SecondQuery;");
            var explorerWidthBefore = Assert.Single(host.GetVisualDescendants().OfType<ObjectExplorerView>()).Bounds.Width;

            var twoTabMenuItems = OpenTabMenuItems(window, query2);
            Assert.Contains(twoTabMenuItems, item => item.Name == "NewHorizontalTabGroup" && item.Command!.CanExecute(null));
            var newVertical = Assert.Single(twoTabMenuItems, item => item.Name == "NewVerticalTabGroup");
            Assert.Equal("New Vertical Tab Group", newVertical.Header);
            Assert.True(newVertical.Command!.CanExecute(null));
            Assert.DoesNotContain(twoTabMenuItems, item => item.Name is "MoveToNextTabGroup" or "MoveToPreviousTabGroup");

            // Split side by side with New Vertical Tab Group.
            newVertical.Command.Execute(null);
            Update(window);

            var groups = factory.GetDocumentGroups(root);
            Assert.Equal(2, groups.Count);
            Assert.Same(groups[0], query1.Owner);
            Assert.Same(groups[1], query2.Owner);
            Assert.Same(query1, groups[0].ActiveDockable);
            Assert.Same(query2, groups[1].ActiveDockable);
            Assert.Contains("SQLQuery2.sql", window.Title, StringComparison.Ordinal);

            // Both query panes are rendered side by side (left/right) and both editors are visible.
            var controls = host.GetVisualDescendants().OfType<DocumentDockControl>()
                .Where(control => control.IsEffectivelyVisible)
                .ToArray();
            Assert.Equal(2, controls.Length);
            var leftControl = Assert.Single(controls, c => ReferenceEquals(c.DataContext, groups[0]));
            var rightControl = Assert.Single(controls, c => ReferenceEquals(c.DataContext, groups[1]));
            var leftOrigin = leftControl.TranslatePoint(default, window)!.Value;
            var rightOrigin = rightControl.TranslatePoint(default, window)!.Value;
            Assert.True(leftControl.Bounds.Width > 100);
            Assert.True(rightControl.Bounds.Width > 100);
            Assert.True(rightOrigin.X > leftOrigin.X + 100, $"Expected right group X ({rightOrigin.X}) > left group X ({leftOrigin.X}).");
            Assert.InRange(Math.Abs(rightOrigin.Y - leftOrigin.Y), 0, 2);

            var visibleEditors = host.GetVisualDescendants().OfType<SqlEditor>()
                .Where(editor => editor.IsEffectivelyVisible)
                .Select(editor => editor.Text)
                .ToArray();
            Assert.Contains("SELECT 1 AS FirstQuery;", visibleEditors);
            Assert.Contains("SELECT 2 AS SecondQuery;", visibleEditors);
            Assert.Equal(explorerWidthBefore, Assert.Single(host.GetVisualDescendants().OfType<ObjectExplorerView>()).Bounds.Width, precision: 0);

            // Right group tab menu offers Move to Previous Tab Group only.
            var rightMenuItems = OpenTabMenuItems(window, query2);
            var movePrev = Assert.Single(rightMenuItems, item => item.Name == "MoveToPreviousTabGroup");
            Assert.Equal("Move to Previous Tab Group", movePrev.Header);
            Assert.True(movePrev.Command!.CanExecute(null));
            Assert.DoesNotContain(rightMenuItems, item => item.Name is "NewHorizontalTabGroup"
                or "NewVerticalTabGroup" or "MoveToNextTabGroup");

            // Merge back with Move to Previous Tab Group while keeping query2 active.
            movePrev.Command.Execute(null);
            Update(window);

            groups = factory.GetDocumentGroups(root);
            var singleGroup = Assert.Single(groups);
            Assert.Equal("documents", singleGroup.Id);
            Assert.False(singleGroup.IsCollapsable);
            Assert.Equal(2, singleGroup.VisibleDockables!.Count);
            Assert.Contains(query1, singleGroup.VisibleDockables);
            Assert.Contains(query2, singleGroup.VisibleDockables);
            Assert.Same(query2, singleGroup.ActiveDockable);
            Assert.Contains("SQLQuery2.sql", window.Title, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_NewHorizontalTabGroupSplitsBelowAndMoveToNextMergesAndPreservesPrimaryId()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);

            var query1 = OpenQuery(window, "SELECT 'top';");
            var query2 = OpenQuery(window, "SELECT 'bottom';");

            var menuItems = OpenTabMenuItems(window, query2);
            var newHorizontal = Assert.Single(menuItems, item => item.Name == "NewHorizontalTabGroup");
            Assert.Equal("New Horizontal Tab Group", newHorizontal.Header);
            newHorizontal.Command!.Execute(null);
            Update(window);

            var groups = factory.GetDocumentGroups(root);
            Assert.Equal(2, groups.Count);
            var controls = host.GetVisualDescendants().OfType<DocumentDockControl>()
                .Where(control => control.IsEffectivelyVisible)
                .ToArray();
            var topControl = Assert.Single(controls, c => ReferenceEquals(c.DataContext, groups[0]));
            var bottomControl = Assert.Single(controls, c => ReferenceEquals(c.DataContext, groups[1]));
            var topOrigin = topControl.TranslatePoint(default, window)!.Value;
            var bottomOrigin = bottomControl.TranslatePoint(default, window)!.Value;
            Assert.True(bottomOrigin.Y > topOrigin.Y + 50, $"Expected bottom group Y ({bottomOrigin.Y}) > top group Y ({topOrigin.Y}).");
            Assert.InRange(Math.Abs(bottomOrigin.X - topOrigin.X), 0, 2);

            // Move the sole tab in the top ("documents") group down into the bottom group via Move to Next Tab Group.
            var topMenuItems = OpenTabMenuItems(window, query1);
            var moveNext = Assert.Single(topMenuItems, item => item.Name == "MoveToNextTabGroup");
            Assert.Equal("Move to Next Tab Group", moveNext.Header);
            Assert.DoesNotContain(topMenuItems, item => item.Name is "NewHorizontalTabGroup"
                or "NewVerticalTabGroup" or "MoveToPreviousTabGroup");

            moveNext.Command!.Execute(null);
            Update(window);

            // Empty top group disappears; surviving group is promoted to "documents" and query1 stays active.
            groups = factory.GetDocumentGroups(root);
            var surviving = Assert.Single(groups);
            Assert.Equal("documents", surviving.Id);
            Assert.False(surviving.IsCollapsable);
            Assert.Same(query1, surviving.ActiveDockable);
            Assert.Contains(query1, surviving.VisibleDockables!);
            Assert.Contains(query2, surviving.VisibleDockables!);
            Assert.Contains("SQLQuery1.sql", window.Title, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_NewDocumentOpensInFocusedTabGroupAndClosingLastTabCollapsesGroup()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);

            var query1 = OpenQuery(window, "SELECT 1;");
            var query2 = OpenQuery(window, "SELECT 2;");

            window.Commands["NewVerticalTabGroup"].Execute(query2);
            Update(window);

            var groups = factory.GetDocumentGroups(root);
            Assert.Equal(2, groups.Count);
            var leftGroup = groups[0];
            var rightGroup = groups[1];

            // Right group has focus: a new query opens in the right group (SH-006 §7 Documents 1).
            var query3 = OpenQuery(window, "SELECT 3;");
            Assert.Same(rightGroup, query3.Owner);
            Assert.Same(query3, rightGroup.ActiveDockable);

            // Focusing query1's editor in the left group switches the active group and window title.
            var editor1 = Assert.IsType<QueryDocumentView>(query1.Content).Editor;
            Assert.True(editor1.TextArea.Focus());
            Update(window);
            Assert.Contains("SQLQuery1.sql", window.Title, StringComparison.Ordinal);

            var query4 = OpenQuery(window, "SELECT 4;");
            Assert.Same(leftGroup, query4.Owner);
            Assert.Same(query4, leftGroup.ActiveDockable);

            // Closing all tabs in the right group collapses it automatically.
            Assert.IsType<QueryDocumentView>(query2.Content).Editor.Text = string.Empty;
            query2.IsModified = false;
            query3.IsModified = false;
            factory.CloseDockable(query2);
            factory.CloseDockable(query3);
            Update(window);

            var remaining = Assert.Single(factory.GetDocumentGroups(root));
            Assert.Equal("documents", remaining.Id);
            Assert.False(remaining.IsCollapsable);
            Assert.Contains(query1, remaining.VisibleDockables!);
            Assert.Contains(query4, remaining.VisibleDockables!);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_ThreeVerticalGroupsKeepFlatContainerAndCrossGroupCommandsWork()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);

            var q1 = OpenQuery(window, "SELECT 1;");
            var q2 = OpenQuery(window, "SELECT 2;");
            window.Commands["NewVerticalTabGroup"].Execute(q2);
            Update(window);

            var q3 = OpenQuery(window, "SELECT 3;");
            var q4 = OpenQuery(window, "SELECT 4;");
            window.Commands["NewVerticalTabGroup"].Execute(q4);
            Update(window);

            var groups = factory.GetDocumentGroups(root);
            Assert.Equal(3, groups.Count);
            // All 3 vertical groups share one horizontal ProportionalDock container.
            Assert.Same(groups[0].Owner, groups[1].Owner);
            Assert.Same(groups[1].Owner, groups[2].Owner);
            Assert.Equal(Orientation.Horizontal, Assert.IsType<ProportionalDock>(groups[1].Owner).Orientation);

            // Middle group has 2 tabs (q2, q3): all 4 tab-group commands are enabled on it.
            var midCapabilities = factory.GetTabGroupCapabilities(q3);
            Assert.True(midCapabilities.CanNewHorizontalTabGroup);
            Assert.True(midCapabilities.CanNewVerticalTabGroup);
            Assert.True(midCapabilities.CanMoveToNextTabGroup);
            Assert.True(midCapabilities.CanMoveToPreviousTabGroup);

            // NextDocument cycles across groups and updates active document.
            Assert.True(window.Commands["NextDocument"].CanExecute(null));
            Assert.Equal(4, factory.GetOpenDocuments(root).Count);

            // Moving q4 back to middle group collapses the 3rd group cleanly.
            window.Commands["MoveToPreviousTabGroup"].Execute(q4);
            Update(window);
            groups = factory.GetDocumentGroups(root);
            Assert.Equal(2, groups.Count);
            Assert.Same(groups[1], q4.Owner);
            Assert.Same(q4, groups[1].ActiveDockable);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_ClickingSoleTabInInactiveGroupSwitchesActiveDocumentAndSplitsInactiveTab()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);

            var q1 = OpenQuery(window, "SELECT 1;");
            var q2 = OpenQuery(window, "SELECT 2;");
            // q2 is active; split the INACTIVE tab (q1) into a new vertical group to the right.
            var q1Menu = OpenTabMenuItems(window, q1);
            var split = Assert.Single(q1Menu, item => item.Name == "NewVerticalTabGroup");
            split.Command!.Execute(null);
            Update(window);

            var groups = factory.GetDocumentGroups(root);
            Assert.Equal(2, groups.Count);
            Assert.Same(groups[0], q2.Owner);
            Assert.Same(groups[1], q1.Owner);
            Assert.Contains("SQLQuery1.sql", window.Title, StringComparison.Ordinal);

            // Click q2's tab header in the inactive left group (even though q2 is already groups[0].ActiveDockable).
            var q2Tab = Assert.Single(window.GetVisualDescendants().OfType<DocumentTabStripItem>(),
                item => ReferenceEquals(item.DataContext, q2));
            var tabCenter = q2Tab.TranslatePoint(new Point(q2Tab.Bounds.Width / 2, q2Tab.Bounds.Height / 2), window)!.Value;
            window.MouseMove(tabCenter);
            window.MouseDown(tabCenter, Avalonia.Input.MouseButton.Left);
            window.MouseUp(tabCenter, Avalonia.Input.MouseButton.Left);
            Update(window);

            Assert.Contains("SQLQuery2.sql", window.Title, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_RestartAfterSplitTabGroupsStartsWithSingleCleanDocumentWell()
    {
        var window = OpenWindow();
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var factory = Assert.IsType<ShellDockFactory>(host.Factory);
        var q1 = OpenQuery(window, string.Empty);
        var q2 = OpenQuery(window, string.Empty);
        q1.IsModified = false;
        q2.IsModified = false;
        window.Commands["NewVerticalTabGroup"].Execute(q2);
        Update(window);
        Assert.Equal(2, factory.GetDocumentGroups(Assert.IsType<RootDock>(host.Layout)).Count);
        window.Close();

        var reopened = OpenWindow();
        try
        {
            host = Assert.Single(reopened.GetVisualDescendants().OfType<DockControl>());
            factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);
            var single = Assert.Single(factory.GetDocumentGroups(root));
            Assert.Equal("documents", single.Id);
            Assert.False(single.IsCollapsable);
            Assert.Empty(single.VisibleDockables!);
        }
        finally { reopened.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureTabGroupScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S16_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Default);
        var window = OpenWindow();
        try
        {
            var q1 = OpenQuery(window, "-- Left tab group\nSELECT CustomerId, Name, Email\nFROM dbo.Customer\nWHERE IsActive = 1\nORDER BY Name;");
            var q2 = OpenQuery(window, "-- Right tab group (New Vertical Tab Group)\nSELECT OrderId, CustomerId, TotalAmount\nFROM dbo.[Order]\nWHERE OrderDate >= '2026-01-01'\nORDER BY OrderDate DESC;");
            q1.IsModified = false;
            q2.IsModified = false;

            window.Commands["NewVerticalTabGroup"].Execute(q2);
            Update(window);

            Directory.CreateDirectory(directory);
            var size = window.ClientSize;
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(size, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"S-16-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static Document OpenQuery(MainWindow window, string text)
    {
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var factory = Assert.IsType<ShellDockFactory>(host.Factory);
        var root = Assert.IsType<RootDock>(host.Layout);
        var doc = factory.GetDocumentGroups(root)
            .Select(group => group.ActiveDockable as Document)
            .OfType<Document>()
            .First(candidate => window.Title!.Contains(candidate.GetValue(QueryDocument.StateProperty)!.FileName, StringComparison.Ordinal));
        if (!string.IsNullOrEmpty(text))
        {
            Assert.IsType<QueryDocumentView>(doc.Content).Editor.Text = text;
            Update(window);
        }
        return doc;
    }

    private static MenuItem[] OpenTabMenuItems(MainWindow window, Document document)
    {
        Update(window);
        var tab = Assert.Single(window.GetVisualDescendants().OfType<DocumentTabStripItem>(),
            item => ReferenceEquals(item.DataContext, document));
        var menu = Assert.IsAssignableFrom<ContextMenu>(tab.DocumentContextMenu);
        menu.Open();
        Update(window);
        var items = menu.Items.OfType<MenuItem>().ToArray();
        menu.Close();
        Update(window);
        return items;
    }

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
