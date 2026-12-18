using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Settings;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class DocumentWellTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH006_NewQueryUsesInsertionPreferenceAndIsActivated(bool insertRight)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var dock = FindDock(window);
            if (insertRight)
            {
                var options = FindAction(window, "Tab Layout Settings");
                PointerClick(window, options);
                Click(Assert.Single(Assert.IsType<MenuFlyout>(options.Flyout).ShownMenuItems()));
                options.Flyout!.Hide();
                var reloaded = new SettingsStore(paths, _ => { });
                reloaded.Reload();
                Assert.True(reloaded.Get(SettingsStore.InsertNewTabsToRight));
            }
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);
            Assert.Equal(insertRight ? [first, second] : new[] { second, first }, dock.VisibleDockables);
            Assert.Same(second, dock.ActiveDockable);

            var files = FindAction(window, "Active Files");
            Assert.True(files.IsEnabled);
            PointerClick(window, files);
            var items = Assert.IsType<MenuFlyout>(files.Flyout).ShownMenuItems();
            Assert.Equal(["SQLQuery1.sql - not connected", "SQLQuery2.sql - not connected"], items.Select(item => Assert.IsType<TextBlock>(item.Header).Text));
            Assert.True(items[1].IsChecked);
            Click(items[0]);
            files.Flyout!.Hide();
            Assert.Same(first, dock.ActiveDockable);

            // The list is rebuilt on every open (#608).
            PointerClick(window, files);
            items = Assert.IsType<MenuFlyout>(files.Flyout).ShownMenuItems();
            Assert.True(items[0].IsChecked);
            Assert.False(items[1].IsChecked);
            files.Flyout!.Hide();
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH006_11_DocumentNavigatorPreviewsAndActivatesOnCtrlRelease(bool backwards)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);
            var third = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(third.Content).Editor.TextArea.Focus();

            PressNavigator(window, backwards);
            var navigator = Assert.Single(window.GetVisualDescendants().OfType<DocumentNavigator>());
            Assert.True(navigator.IsEffectivelyVisible);
            var lists = navigator.GetVisualDescendants().OfType<ListBox>().ToArray();
            Assert.Contains(lists, list => AutomationProperties.GetName(list) == "Active Files");
            Assert.Contains(lists, list => AutomationProperties.GetName(list) == "Active Tool Windows" &&
                list.Items.OfType<ListBoxItem>().Any(item => AutomationProperties.GetName(item) == "Object Explorer"));
            Assert.Same(backwards ? first : second, navigator.SelectedDocument);
            Assert.Same(third, dock.ActiveDockable);

            PressNavigator(window, backwards);
            var chosen = backwards ? second : first;
            Assert.Same(chosen, navigator.SelectedDocument);
            Assert.Same(third, dock.ActiveDockable);
            window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
            Update(window);
            Assert.False(navigator.IsVisible);
            Assert.Same(chosen, dock.ActiveDockable);
            Assert.Same(Assert.IsType<QueryDocumentView>(chosen.Content).Editor.TextArea, window.FocusManager?.GetFocusedElement());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_11_EscapeCancelsDocumentNavigation()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);
            PressNavigator(window);
            var navigator = Assert.Single(window.GetVisualDescendants().OfType<DocumentNavigator>());
            Assert.Same(first, navigator.SelectedDocument);
            window.KeyPress(Key.Escape, RawInputModifiers.Control, PhysicalKey.Escape, null);
            window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
            Update(window);
            Assert.False(navigator.IsVisible);
            Assert.Same(second, dock.ActiveDockable);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SH006_11_NavigatorFromNativeFloatingEditorActivatesTheChosenMainTab(
        bool deferred, bool releaseBeforeTimeout)
    {
        var prior = DockSettings.UseManagedWindows;
        DockSettings.UseManagedWindows = false;
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            var next = OpenQuery(window, dock);
            var current = OpenQuery(window, dock);
            var floatingDocument = OpenQuery(window, dock);
            var shell = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            shell.Factory!.FloatDockable(floatingDocument);
            Update(window);
            Assert.Same(current, dock.ActiveDockable);
            var root = Assert.IsType<RootDock>(shell.Layout);
            var floating = Assert.IsAssignableFrom<Window>(Assert.Single(root.Windows!).Host);
            Assert.IsType<QueryDocumentView>(floatingDocument.Content).Editor.TextArea.Focus();
            Update(floating);

            if (deferred)
            {
                Assert.True(window.KeyMap.Assign("DocumentNavigatorBackward", KeyChord.Parse("Ctrl+F12")));
                Assert.True(window.KeyMap.Assign("NewQuery", KeyChord.Parse("Ctrl+F12, N")));
                var fallbackCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.KeyEngine.StatusChanged += (_, status) =>
                {
                    if (status.Kind == KeyBindingStatusKind.Ready)
                        fallbackCompleted.TrySetResult();
                };

                floating.KeyPress(Key.F12, RawInputModifiers.Control, PhysicalKey.F12, null);
                Assert.True(window.KeyEngine.IsWaitingForChord);
                Assert.Empty(floating.GetVisualDescendants().OfType<DocumentNavigator>());
                if (releaseBeforeTimeout)
                    floating.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);

                await fallbackCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Update(floating);
            }
            else
            {
                PressNavigator(floating, backwards: true);
                PressNavigator(floating, backwards: true);
            }
            var navigator = Assert.Single(floating.GetVisualDescendants().OfType<DocumentNavigator>());
            var chosen = deferred ? first : next;
            Assert.Same(chosen, navigator.SelectedDocument);
            Assert.Same(current, dock.ActiveDockable);

            if (releaseBeforeTimeout)
                floating.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            else
                floating.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
            Update(window);
            Assert.False(navigator.IsVisible);
            Assert.Same(chosen, dock.ActiveDockable);
        }
        finally
        {
            window.Close();
            DockSettings.UseManagedWindows = prior;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureDocumentNavigatorScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S19_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);
            OpenQuery(window, dock);
            OpenQuery(window, dock);
            window.Commands["BookmarksWindow"].Execute(null);
            window.Commands["Output"].Execute(null);
            Update(window);
            PressNavigator(window);
            Assert.Single(window.GetVisualDescendants().OfType<DocumentNavigator>());

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"S-19-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static void PressNavigator(Window window, bool backwards = false)
    {
        var modifiers = RawInputModifiers.Control | (backwards ? RawInputModifiers.Shift : RawInputModifiers.None);
        window.KeyPress(Key.Tab, modifiers, PhysicalKey.Tab, null);
        window.KeyRelease(Key.Tab, modifiers, PhysicalKey.Tab, null);
        Update(window);
    }

    [AvaloniaFact]
    public async Task SH006_ModifiedTabShowsAsteriskAndSuccessfulSaveClearsIt()
    {
        var filePath = Path.GetTempFileName();
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1;";
            Update(window);
            Assert.True(tab.IsModified);
            Assert.Contains(FindTab(window, tab).GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "*" && text.IsEffectivelyVisible);

            var query = tab.GetValue(QueryDocument.StateProperty)!;
            query.PickFile = async options =>
            {
                Assert.Equal("SQLQuery1.sql", options.SuggestedFileName);
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath));
            };
            Assert.True(await query.SaveAsync());
            Update(window);
            Assert.False(tab.IsModified);
            Assert.Equal($"{Path.GetFileName(filePath)} - not connected", tab.Title);
            Assert.DoesNotContain(FindTab(window, tab).GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "*" && text.IsEffectivelyVisible);
            Assert.Equal("SELECT 1;", await File.ReadAllTextAsync(filePath));
        }
        finally
        {
            window.Close();
            File.Delete(filePath);
        }
    }

    [AvaloniaFact]
    public void SH006_MiddleClickClosesCleanTabAndPromptsBeforeClosingModifiedTab()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            MiddleClick(OpenQuery(window, dock));
            Assert.Empty(dock.VisibleDockables!);
            Assert.Empty(window.OwnedWindows);

            var modified = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(modified.Content).Editor.Text = "SELECT 1;";
            MiddleClick(modified);
            var prompt = Assert.Single(window.OwnedWindows);
            Assert.Contains(prompt.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "Save changes to the following items?");
            Click(FindButton(prompt, "Cancel"));
            Update(window);
            Assert.Same(modified, Assert.Single(dock.VisibleDockables!));

            MiddleClick(modified);
            Click(FindButton(Assert.Single(window.OwnedWindows), "Don’t Save"));
            Update(window);
            Assert.Empty(dock.VisibleDockables!);
        }
        finally { window.Close(); }

        void MiddleClick(Document tab)
        {
            Update(window);
            var control = FindTab(window, tab);
            var center = control.TranslatePoint(control.Bounds.Center - control.Bounds.Position, window)!.Value;
            window.MouseDown(center, MouseButton.Middle);
            window.MouseUp(center, MouseButton.Middle);
            Update(window);
        }
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static Document OpenQuery(MainWindow window, DocumentDock dock)
    {
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        return Assert.IsType<Document>(dock.ActiveDockable);
    }

    private static DocumentTabStripItem FindTab(Window window, Document tab) =>
        Assert.Single(window.GetVisualDescendants().OfType<DocumentTabStripItem>(), item => item.DataContext == tab);

    private static Button FindAction(Window window, string name)
    {
        Update(window);
        return Assert.Single(window.GetVisualDescendants().OfType<Button>(), button => AutomationProperties.GetName(button) == name);
    }

    private static Button FindButton(Window window, string caption) =>
        Assert.Single(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, caption));

    private static void PointerClick(Window window, Button button)
    {
        var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Update(window);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
