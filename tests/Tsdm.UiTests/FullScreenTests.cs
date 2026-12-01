using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Settings;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public class FullScreenTests
{
    [AvaloniaFact]
    public void SH006_10_ShiftAltEnterTogglesFullScreenFromAQueryEditor()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var query = Assert.IsType<Document>(dock.ActiveDockable);
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.TextArea.Focus();
            Update(window);
            Assert.Equal(WindowState.Normal, window.WindowState);

            PressShiftAltEnter(window);
            Assert.Equal(WindowState.FullScreen, window.WindowState);
            Assert.Same(query, dock.ActiveDockable);
            Assert.True(editor.TextArea.IsKeyboardFocusWithin);

            PressShiftAltEnter(window);
            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.Same(query, dock.ActiveDockable);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_10_ShiftAltEnterTogglesFullScreenFromANonQueryDocumentAndRestoresMaximized()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.WindowState = WindowState.Maximized;
            var dock = FindDock(window);
            window.Commands["Options"].Execute(null);
            Update(window);
            var options = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.IsType<OptionsDocumentView>(options.Content);
            var focusable = ((Control)options.Content!).GetSelfAndVisualDescendants().OfType<InputElement>()
                .First(element => element.Focusable && element.IsEffectivelyVisible);
            focusable.Focus();
            Update(window);

            PressShiftAltEnter(window);
            Assert.Equal(WindowState.FullScreen, window.WindowState);

            PressShiftAltEnter(window);
            Assert.Equal(WindowState.Maximized, window.WindowState);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_10_ViewFullScreenMenuCommandTogglesTheMainWindow()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            window.Commands["FullScreen"].Execute(null);
            Update(window);
            Assert.Equal(WindowState.FullScreen, window.WindowState);

            window.Commands["FullScreen"].Execute(null);
            Update(window);
            Assert.Equal(WindowState.Normal, window.WindowState);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_10_ShiftAltEnterTogglesFullScreenForAFloatingDocumentWindow()
    {
        var prior = DockSettings.UseManagedWindows;
        DockSettings.UseManagedWindows = false;
        var window = new MainWindow();
        window.Show();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var query = Assert.IsType<Document>(dock.ActiveDockable);

            host.Factory!.FloatDockable(query);
            Update(window);
            var root = Assert.IsType<RootDock>(host.Layout);
            var floating = Assert.IsAssignableFrom<Window>(Assert.Single(root.Windows!).Host);
            var editor = Assert.Single(floating.GetVisualDescendants().OfType<SqlEditor>());
            editor.TextArea.Focus();
            Update(floating);

            PressShiftAltEnter(floating);
            Assert.Equal(WindowState.FullScreen, floating.WindowState);
            Assert.Equal(WindowState.Normal, window.WindowState);

            PressShiftAltEnter(floating);
            Assert.Equal(WindowState.Normal, floating.WindowState);
            Assert.Equal(WindowState.Normal, window.WindowState);
        }
        finally
        {
            window.Close();
            DockSettings.UseManagedWindows = prior;
        }
    }

    private static void PressShiftAltEnter(Window window)
    {
        const RawInputModifiers modifiers = RawInputModifiers.Shift | RawInputModifiers.Alt;
        window.KeyPress(Key.Enter, modifiers, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Enter, modifiers, PhysicalKey.Enter, null);
        Update(window);
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
