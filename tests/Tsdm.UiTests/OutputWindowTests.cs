using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public sealed class OutputWindowTests
{
    [AvaloniaFact]
    public void S30_ViewOutputCommandAndCtrlAltOOpenAndFocusOutputWindow()
    {
        var window = CreateWindow();
        try
        {
            Assert.True(window.Commands["Output"].CanExecute(null));
            Assert.Empty(window.GetVisualDescendants().OfType<OutputWindowView>());

            // Trigger via Ctrl+Alt+O shortcut (SH-002 §6, SH-007).
            window.KeyPress(Key.O, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.O, null);
            Flush(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<OutputWindowView>());
            Assert.True(view.IsVisible);
            Assert.Equal(OutputChannelIds.General, view.SelectedChannelId);

            // Close and reopen via View ▸ Output command.
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var outputTool = Assert.IsType<Tool>(factory.FindDockable(host.Layout!, d => d.Id == ShellDockFactory.OutputId));
            factory.CloseDockable(outputTool);
            Flush(window);

            window.Commands["Output"].Execute(null);
            Flush(window);

            var reopened = Assert.Single(window.GetVisualDescendants().OfType<OutputWindowView>());
            Assert.Same(view, reopened);
            Assert.True(reopened.Editor.TextArea.IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void S30_ChannelSelectorSwitchesStreamsAndRoutesMessagesToSourceChannel()
    {
        var window = CreateWindow();
        try
        {
            window.Commands["Output"].Execute(null);
            Flush(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<OutputWindowView>());

            window.OutputLog.WriteLine(OutputChannelIds.General, "TSDM initialized.");
            window.OutputLog.WriteLine(OutputChannelIds.ObjectExplorer, "[OE] SELECT name FROM sys.databases;");
            window.OutputLog.WriteLine(OutputChannelIds.ObjectExplorer, "[OE] Loaded 4 databases.");
            Flush(window);

            // Default channel is General — only General messages appear.
            Assert.Equal("TSDM initialized.\n", view.Editor.Text);

            // Switch to Object Explorer via the channel selector ComboBox.
            view.ChannelSelector.SelectedIndex = 1;
            Flush(window);

            Assert.Equal(OutputChannelIds.ObjectExplorer, view.SelectedChannelId);
            Assert.Equal("[OE] SELECT name FROM sys.databases;\n[OE] Loaded 4 databases.\n", view.Editor.Text);

            // Writing to General while Object Explorer is selected does not alter the visible text.
            window.OutputLog.WriteLine(OutputChannelIds.General, "Background general note.");
            Flush(window);
            Assert.Equal("[OE] SELECT name FROM sys.databases;\n[OE] Loaded 4 databases.\n", view.Editor.Text);

            // Switching back to General shows both General entries.
            view.ChannelSelector.SelectedIndex = 0;
            Flush(window);
            Assert.Equal("TSDM initialized.\nBackground general note.\n", view.Editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void S30_ClearAllAndWordWrapToolbarControlsOperateOnActiveChannel()
    {
        var window = CreateWindow();
        try
        {
            window.Commands["Output"].Execute(null);
            Flush(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<OutputWindowView>());
            window.OutputLog.WriteLine(OutputChannelIds.General, "General entry");
            window.OutputLog.WriteLine(OutputChannelIds.ObjectExplorer, "OE entry");
            Flush(window);

            Assert.False(view.Editor.WordWrap);
            view.WordWrapButton.IsChecked = true;
            Flush(window);
            Assert.True(view.Editor.WordWrap);

            // Clear All clears only the active (General) channel.
            view.ClearButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush(window);
            Assert.Equal(string.Empty, view.Editor.Text);

            // Object Explorer channel retains its entry.
            window.OutputLog.SelectChannel(OutputChannelIds.ObjectExplorer);
            Flush(window);
            Assert.Equal("OE entry\n", view.Editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void S30_OutputWindowAppliesFontsAndColorsImmediately()
    {
        var dir = Directory.CreateTempSubdirectory("tsdm-output-fonts-");
        try
        {
            var paths = new AppPaths(dir.FullName, dir.FullName, dir.FullName, dir.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(null, settings);
            window.Show();
            try
            {
                Flush(window);
                window.Commands["Output"].Execute(null);
                Flush(window);

                var view = Assert.Single(window.GetVisualDescendants().OfType<OutputWindowView>());
                var initialSize = view.Editor.FontSize;

                FontsAndColorsCatalog.SetFontSize(settings, FontsAndColorsCatalog.OutputWindow, 14);
                var themeName = view.ActualThemeVariant == ThemeVariant.Dark ? "Dark" : "Light";
                FontsAndColorsCatalog.SetColorOverride(
                    settings,
                    FontsAndColorsCatalog.OutputWindow.Id,
                    themeName,
                    "PlainText",
                    new SyntaxColorOverride("#2266AA", null, true));
                Flush(window);

                Assert.NotEqual(initialSize, view.Editor.FontSize);
                Assert.Equal(FontsAndColorsCatalog.PointsToDips(14), view.Editor.FontSize, precision: 2);
                Assert.Equal(FontWeight.Bold, view.Editor.FontWeight);
                var fg = Assert.IsType<SolidColorBrush>(view.Editor.Foreground);
                Assert.Equal(Color.Parse("#2266AA"), fg.Color);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void S30_OutputWindowPersistsAndRestoresAcrossWindowLayout()
    {
        var dir = Directory.CreateTempSubdirectory("tsdm-output-layout-");
        try
        {
            var paths = new AppPaths(dir.FullName, dir.FullName, dir.FullName, dir.FullName);
            var store = new WindowLayoutStore(paths, _ => { });

            var first = new MainWindow(store);
            first.Show();
            try
            {
                Flush(first);
                first.Commands["Output"].Execute(null);
                Flush(first);
                Assert.Single(first.GetVisualDescendants().OfType<OutputWindowView>());
            }
            finally
            {
                first.Close();
            }

            var second = new MainWindow(store);
            second.Show();
            try
            {
                Flush(second);
                var restored = Assert.Single(second.GetVisualDescendants().OfType<OutputWindowView>());
                second.OutputLog.WriteLine(OutputChannelIds.General, "Restored session message");
                Flush(second);
                Assert.Equal("Restored session message\n", restored.Editor.Text);
            }
            finally
            {
                second.Close();
            }
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task S30_BackgroundThreadWritesMarshalToUiAndUpdateActiveChannel()
    {
        var window = CreateWindow();
        try
        {
            window.Commands["Output"].Execute(null);
            Flush(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<OutputWindowView>());

            await Task.Run(() =>
            {
                window.OutputLog.WriteLine(OutputChannelIds.General, "Line from background thread 1");
                window.OutputLog.WriteLine(OutputChannelIds.General, "Line from background thread 2", OutputLogLevelOption.Error);
            });

            Flush(window);
            Assert.Equal("Line from background thread 1\nLine from background thread 2\n", view.Editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureOutputWindowScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S30_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { Width = 1280, Height = 800, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Flush(window);
            var editor = window.GetVisualDescendants().OfType<QueryDocumentView>().Last().Editor;
            editor.Text = "SELECT name, state_desc\nFROM sys.databases\nORDER BY name;";
            Flush(window);

            window.Commands["Output"].Execute(null);
            Flush(window);

            window.OutputLog.WriteLine(OutputChannelIds.General, "TSDM shell ready.");
            window.OutputLog.WriteLine(OutputChannelIds.ObjectExplorer, "[10:42:01] Begin: Enumerate databases on localhost,1433");
            window.OutputLog.WriteLine(OutputChannelIds.ObjectExplorer, "[10:42:01] SELECT name, database_id, state FROM sys.databases ORDER BY name;");
            window.OutputLog.WriteLine(OutputChannelIds.ObjectExplorer, "[10:42:01] End: Enumerate databases (14 ms, 6 rows)");
            window.OutputLog.WriteLine(OutputChannelIds.ObjectExplorer, "[10:42:02] Error: Permission denied while querying sys.master_files.", OutputLogLevelOption.Error);
            window.OutputLog.SelectChannel(OutputChannelIds.ObjectExplorer);
            Flush(window);

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"S-30-{(dark ? "dark" : "light")}.png"),
                new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static MainWindow CreateWindow()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        Flush(window);
        return window;
    }

    private static void Flush(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
