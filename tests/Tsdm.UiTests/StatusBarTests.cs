using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class StatusBarTests
{
    [AvaloniaFact]
    public void SH005_1_BarShowsReadyAndBellOnStartup()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            var bar = Find<ShellStatusBar>(window, "AppStatusBar");
            Assert.True(bar.IsVisible);
            Assert.Equal(22, bar.Bounds.Height);
            Assert.Equal(window.ClientSize.Width, bar.Bounds.Width);
            Assert.Equal("Ready", Find<TextBlock>(window, "StatusBarText").Text);
            var bell = Find<Button>(window, "StatusBarNotifications");
            Assert.True(bell.IsEffectivelyVisible);
            Assert.Equal("Notifications", AutomationProperties.GetName(bell));
            Assert.False(Find<Border>(window, "NotificationBadge").IsVisible);
            Assert.True(bell.Bounds.X > window.ClientSize.Width / 2);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH005_2_IncrementalSearchShowsTypedTextAndNotFound()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            var text = Find<TextBlock>(window, "StatusBarText");
            window.Status.ShowIncrementalSearch("SEL", found: true);
            Update(window);
            Assert.Equal("Incremental Search: SEL", text.Text);

            window.Status.ShowIncrementalSearch("SELQ", found: false);
            Update(window);
            Assert.Equal("Incremental Search: SELQ (not found)", text.Text);

            window.Status.EndIncrementalSearch();
            Update(window);
            Assert.Equal("Ready", text.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH005_3_CtrlKShowsWaitingTextAndValidSecondKeyClearsIt()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.Text = "SELECT 1";
            editor.SelectAll();
            Assert.True(editor.TextArea.Focus());
            Update(window);
            var text = Find<TextBlock>(window, "StatusBarText");

            Press(window, Key.K, PhysicalKey.K);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", text.Text);
            Press(window, Key.C, PhysicalKey.C);
            Assert.Equal("--SELECT 1", editor.Text);
            Assert.Equal("Ready", text.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH005_ChordTextTakesPrecedenceOverShellMessage()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            window.Status.ShowIncrementalSearch("abc", found: true);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            Assert.True(Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>()).TextArea.Focus());
            Press(window, Key.K, PhysicalKey.K);
            Assert.StartsWith("(Ctrl+K)", window.StatusText, StringComparison.Ordinal);
            Press(window, Key.Escape, PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Equal("Incremental Search: abc", window.StatusText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH005_4_WizardFinishingWhileUnfocusedAddsNotificationAndBadge()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            var finish = new TaskCompletionSource();
            var wizard = new WizardWindow("Generate Scripts", [new("Introduction", new TextBlock(), () => true)],
                "Save Scripts", async (progress, token) =>
                {
                    progress.Report(new WizardProgress(100, "script",
                        new WizardAction("Script objects", WizardActionStatus.Success)));
                    await finish.Task;
                })
            { HasFocusOnFinish = () => false };
            var dismissed = wizard.ShowDialog(window);
            Update(window);
            Click(Find<Button>(wizard, "WizardFinish"));
            Update(window);
            Assert.Empty(window.Notifications.Items);

            finish.SetResult();
            for (var i = 0; i < 10 && window.Notifications.Items.Count == 0; i++)
            {
                await Task.Delay(10);
                Update(window);
            }

            var notification = Assert.Single(window.Notifications.Items);
            Assert.Equal("Generate Scripts", notification.Title);
            Assert.Equal("The operation completed successfully.", notification.Message);
            var badge = Find<Border>(window, "NotificationBadge");
            Assert.True(badge.IsVisible);
            Assert.Equal("1", Find<TextBlock>(window, "NotificationBadgeText").Text);
            Assert.Equal("Notifications, 1 unread", AutomationProperties.GetName(Find<Button>(window, "StatusBarNotifications")));

            Click(Find<Button>(wizard, "WizardFinish"));
            await dismissed;

            // Opening the panel marks notifications as read; Clear all empties it.
            var bell = Find<Button>(window, "StatusBarNotifications");
            bell.Flyout!.ShowAt(bell);
            Update(window);
            Assert.False(badge.IsVisible);
            Assert.Single(window.Notifications.Items);
            var flyout = Assert.IsType<Flyout>(bell.Flyout);
            var panel = Assert.IsType<StackPanel>(flyout.Content);
            var clearAll = Assert.Single(panel.GetLogicalDescendants().OfType<HyperlinkButton>());
            Assert.Equal("Clear all", clearAll.Content);
            clearAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Empty(window.Notifications.Items);
            flyout.Hide();
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1, "1")]
    [InlineData(150, "99+")]
    public void SH005_4_BadgeFitsInsideStatusBar(int count, string expected)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            for (var i = 0; i < count; i++)
                window.Notifications.Add("Generate Scripts", "The operation completed successfully.");
            Update(window);
            Assert.Equal(expected, Find<TextBlock>(window, "NotificationBadgeText").Text);
            var bar = Find<ShellStatusBar>(window, "AppStatusBar");
            var badge = Find<Border>(window, "NotificationBadge");
            var topLeft = badge.TranslatePoint(default, bar)!.Value;
            var bottomRight = badge.TranslatePoint(new Point(badge.Bounds.Width, badge.Bounds.Height), bar)!.Value;
            Assert.InRange(topLeft.Y, 0, bar.Bounds.Height);
            Assert.InRange(bottomRight.Y, 0, bar.Bounds.Height);
            Assert.InRange(topLeft.X, 0, bar.Bounds.Width);
            Assert.InRange(bottomRight.X, 0, bar.Bounds.Width);
            // Nothing between the badge and the bar clips it.
            foreach (var ancestor in badge.GetVisualAncestors().OfType<Visual>().TakeWhile(v => v != bar))
            {
                var a = badge.TranslatePoint(default, ancestor)!.Value;
                Assert.True(a.Y >= 0 && a.Y + badge.Bounds.Height <= ancestor.Bounds.Height + 0.01,
                    $"Badge overflows {ancestor.GetType().Name} vertically.");
                Assert.True(a.X >= 0 && a.X + badge.Bounds.Width <= ancestor.Bounds.Width + 0.01,
                    $"Badge overflows {ancestor.GetType().Name} horizontally.");
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH005_4_WizardFinishingWhileFocusedAddsNoNotification()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var wizard = new WizardWindow("Generate Scripts", [new("Introduction", new TextBlock(), () => true)],
                "Save Scripts", (_, _) => Task.CompletedTask)
            { HasFocusOnFinish = () => true };
            var dismissed = wizard.ShowDialog(window);
            Click(Find<Button>(wizard, "WizardFinish"));
            for (var i = 0; i < 5; i++)
            {
                await Task.Delay(10);
                Update(window);
            }
            Click(Find<Button>(wizard, "WizardFinish"));
            await dismissed;
            Assert.Empty(window.Notifications.Items);
            Assert.False(Find<Border>(window, "NotificationBadge").IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH005_5_UncheckingShowStatusBarHidesBarImmediately()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings);
            window.Show();
            try
            {
                Update(window);
                var bar = Find<ShellStatusBar>(window, "AppStatusBar");
                Assert.True(bar.IsVisible);

                settings.Set(SettingsStore.ShowStatusBar, false);
                Assert.False(bar.IsVisible);
                Update(window);
                Assert.False(Find<Button>(window, "StatusBarNotifications").IsEffectivelyVisible);

                settings.Set(SettingsStore.ShowStatusBar, true);
                Assert.True(bar.IsVisible);
            }
            finally { window.Close(); }

            // A window opened with the setting off starts without the bar.
            settings.Set(SettingsStore.ShowStatusBar, false);
            var hidden = new MainWindow(settings: settings);
            hidden.Show();
            try { Assert.False(Find<ShellStatusBar>(hidden, "AppStatusBar").IsVisible); }
            finally { hidden.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public void SH005_6_StatusBarKeepsThemeColorInLightAndDark()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.RequestedThemeVariant;
        var window = new MainWindow();
        window.Show();
        try
        {
            var bar = Find<ShellStatusBar>(window, "AppStatusBar");
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                app.SelectTheme(variant);
                Update(window);
                Assert.True(window.TryFindResource("HeaderBrush", window.ActualThemeVariant, out var expected));
                Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(expected).Color,
                    Assert.IsAssignableFrom<ISolidColorBrush>(bar.Background).Color);
            }

            // Opening a query editor (where connection colors belong, QE-007) leaves the bar unchanged.
            var before = Assert.IsAssignableFrom<ISolidColorBrush>(bar.Background).Color;
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            Assert.Equal(before, Assert.IsAssignableFrom<ISolidColorBrush>(bar.Background).Color);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original ?? ThemeVariant.Default);
        }
    }

    [AvaloniaFact]
    public async Task SH005_SavingQueryShowsItemsSaved()
    {
        var filePath = Path.GetTempFileName();
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var host = Assert.Single(window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>());
            var dock = Assert.IsType<Dock.Model.Avalonia.Controls.DocumentDock>(
                host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
            var tab = Assert.IsType<Dock.Model.Avalonia.Controls.Document>(dock.ActiveDockable);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT 1;";
            var query = tab.GetValue(QueryDocument.StateProperty)!;
            query.PickFile = async _ =>
                Assert.IsAssignableFrom<Avalonia.Platform.Storage.IStorageFile>(
                    await window.StorageProvider.TryGetFileFromPathAsync(new Uri(filePath)));
            Assert.True(await query.SaveAsync());
            Update(window);
            Assert.Equal("Item(s) Saved", Find<TextBlock>(window, "StatusBarText").Text);
        }
        finally
        {
            window.Close();
            File.Delete(filePath);
        }
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        Assert.Single(root.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Press(MainWindow window, Key key, PhysicalKey physical,
        RawInputModifiers modifiers = RawInputModifiers.Control)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Update(window);
    }

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
