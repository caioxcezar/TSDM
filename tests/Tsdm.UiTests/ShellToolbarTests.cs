using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ShellToolbarTests
{
    [AvaloniaFact]
    public void SH003_09_NarrowingWindowMovesTrailingActionsIntoOverflowAndWideningRestoresThem()
    {
        var window = new MainWindow { MinWidth = 0, Width = 400 };
        window.Show();
        try
        {
            var toolbar = Toolbar(window);
            var buttons = toolbar.GetVisualDescendants().OfType<Button>().ToArray();
            var query = Assert.Single(buttons, button => button.Name == "NewQuery");
            var connect = Assert.Single(buttons, button => button.Name == "ConnectObjectExplorer");
            var overflow = Assert.Single(buttons, button => button.Flyout is MenuFlyout);
            var flyout = Assert.IsType<MenuFlyout>(overflow.Flyout);
            Assert.True(connect.IsVisible);
            Assert.False(overflow.IsEnabled);

            window.Width = Math.Ceiling(toolbar.DesiredSize.Width - connect.Bounds.Width / 2);
            window.UpdateLayout();
            Assert.True(query.IsVisible);
            Assert.False(connect.IsVisible);
            Assert.True(overflow.IsEnabled);
            flyout.ShowAt(overflow);
            var item = Assert.IsType<MenuItem>(Assert.Single(flyout.Items));
            Dispatcher.UIThread.RunJobs();
            Assert.True(item.IsAttachedToVisualTree());
            Assert.True(item.Bounds.Width > 0);
            Assert.Equal("Connect…", item.Header);
            Assert.Same(window.Commands["ConnectObjectExplorer"], item.Command);
            flyout.Hide();

            window.Width = 70;
            window.UpdateLayout();
            Assert.False(query.IsVisible);
            flyout.ShowAt(overflow);
            Assert.Equal(new[] { "NewQuery", "ConnectObjectExplorer" }, flyout.Items.Cast<MenuItem>().Select(i => i.Name));
            flyout.Hide();

            window.Width = 400;
            window.UpdateLayout();
            Assert.True(query.IsVisible);
            Assert.True(connect.IsVisible);
            Assert.False(overflow.IsEnabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH001_ToolbarVisibilityMenusStayInSyncAndRestoreFromSettings()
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
                var toolbar = Toolbar(window);
                var context = Assert.IsType<ContextMenu>(toolbar.ContextMenu);
                var items = context.Items.Cast<MenuItem>().ToArray();
                Assert.Equal(new[] { "SQL Editor", "Standard", "Table Designer", "Text Editor" }, items.Select(i => i.Header));
                var standard = items[1];
                var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
                var view = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ViewMenu");
                var toolbars = Assert.Single(view.Items.OfType<MenuItem>(), item => item.Name == "ToolbarsMenu");
                var viewStandard = Assert.Single(toolbars.Items.Cast<MenuItem>(), item => item.Name == standard.Name);
                Assert.True(standard.IsChecked);
                Assert.True(viewStandard.IsChecked);
                standard.Command!.Execute(null);
                Assert.False(standard.IsChecked);
                Assert.False(viewStandard.IsChecked);
                Assert.False(toolbar.Child!.IsVisible);

                settings.Reload();
                var restored = new MainWindow(settings: settings);
                var restoredMenu = Assert.IsType<ContextMenu>(Toolbar(restored).ContextMenu);
                Assert.False(restoredMenu.Items.Cast<MenuItem>().ElementAt(1).IsChecked);
                viewStandard.Command!.Execute(null);
                Assert.True(toolbar.Child.IsVisible);
                Assert.True(standard.IsChecked);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public void SH003_DragGripMovesToolbarToSecondRowAndSavesPosition()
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
                var toolbar = Toolbar(window);
                var grip = Assert.Single(toolbar.GetVisualDescendants().OfType<Border>(),
                    control => AutomationProperties.GetName(control) == "Move Standard toolbar");
                var start = grip.TranslatePoint(new Point(8, 10), window)!.Value;
                var end = start + new Point(100, 28);
                window.MouseDown(start, MouseButton.Left);
                window.MouseMove(end);
                window.MouseUp(end, MouseButton.Left);
                window.UpdateLayout();

                settings.Reload();
                var placement = Assert.IsType<ToolbarPlacement>(settings.Get(SettingsStore.StandardToolbarPlacement));
                Assert.True(placement.SecondRow);
                Assert.InRange(placement.Offset, 95, 110);
                Assert.Equal(28, toolbar.Child!.Margin.Top);

                var restored = new MainWindow(settings: settings);
                Assert.Equal(28, Toolbar(restored).Child!.Margin.Top);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    private static Border Toolbar(MainWindow window) =>
        Assert.Single(Assert.IsType<DockPanel>(window.Content).Children.OfType<Border>(),
            control => control.Classes.Contains("toolbar"));
}
