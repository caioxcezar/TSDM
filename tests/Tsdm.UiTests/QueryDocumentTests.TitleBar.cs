using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void S39_TitleBarHostsMarkMenuTitleAndCaptionButtons(bool dark)
    {
        var window = new MainWindow(nativeTitleBar: false)
        {
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            OpenDisconnectedNewQuery = true
        };
        window.Show();
        try
        {
            Update(window);
            var titleBar = window.TitleBar;
            Assert.False(titleBar.IsNative);
            Assert.True(window.ExtendClientAreaToDecorationsHint);
            Assert.Equal(WindowDecorations.BorderOnly, window.WindowDecorations);
            Assert.Single(titleBar.GetVisualDescendants().OfType<ShellMenu>());
            var icon = Assert.Single(titleBar.GetVisualDescendants().OfType<Image>(), image => image.Name == "PART_TitleBarIcon");
            Assert.NotNull(icon.Source);
            Assert.NotNull(window.Icon);

            var buttons = new[] { titleBar.MinimizeButton!, titleBar.MaximizeButton!, titleBar.CloseButton! };
            Assert.Equal(["Minimize", "Maximize", "Close"], buttons.Select(AutomationProperties.GetName));
            Assert.Equal(["Minimize", "Maximize", "Close"], buttons.Select(button => ToolTip.GetTip(button) as string));
            // Caption buttons sit right of the menu, in order, flush with the window's right edge.
            var lefts = buttons.Select(button => button.TranslatePoint(default, titleBar)!.Value.X).ToArray();
            Assert.True(lefts[0] < lefts[1] && lefts[1] < lefts[2]);
            Assert.Equal(titleBar.Bounds.Width, lefts[2] + buttons[2].Bounds.Width, 1);

            OpenQuery(window, FindDock(window));
            var title = titleBar.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "PART_TitleText");
            Assert.Equal(window.Title, title.Text);
            Assert.EndsWith(" - TSDM", title.Text, StringComparison.Ordinal);
            CaptureS39(window, dark);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S39_CaptionButtonsMinimizeAndToggleMaximizeWithRestoreDownTip()
    {
        var window = new MainWindow(nativeTitleBar: false);
        window.Show();
        try
        {
            var titleBar = window.TitleBar;
            var maximize = titleBar.MaximizeButton!;
            var glyph = Assert.IsType<Path>(maximize.Content);
            var maximizeGlyph = glyph.Data;

            Click(maximize);
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.Equal("Restore Down", AutomationProperties.GetName(maximize));
            Assert.Equal("Restore Down", ToolTip.GetTip(maximize));
            Assert.NotSame(maximizeGlyph, glyph.Data);

            Click(maximize);
            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.Equal("Maximize", AutomationProperties.GetName(maximize));
            Assert.Same(maximizeGlyph, glyph.Data);

            titleBar.ToggleMaximized();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            titleBar.ToggleMaximized();
            Assert.Equal(WindowState.Normal, window.WindowState);

            Click(titleBar.MinimizeButton!);
            Assert.Equal(WindowState.Minimized, window.WindowState);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task S39_CloseButtonRunsTheSavePromptAndCancelKeepsTheAppOpen()
    {
        var window = new MainWindow(nativeTitleBar: false) { OpenDisconnectedNewQuery = true };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        try
        {
            var query = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(query.Content).Editor.Text = "SELECT 1;";
            Update(window);

            Click(window.TitleBar.CloseButton!);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "Cancel");
            await WaitUntilAsync(window, () => !window.IsClosingInProgress);
            Assert.False(closed);
            Assert.True(window.IsVisible);

            Click(window.TitleBar.CloseButton!);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "DontSave");
            await WaitUntilAsync(window, () => closed);
        }
        finally
        {
            if (!closed)
                window.Close();
        }
    }

    [AvaloniaFact]
    public void S39_TitleAreaWindowMenuListsRestoreMinimizeMaximizeAndClose()
    {
        var window = new MainWindow(nativeTitleBar: false);
        window.Show();
        try
        {
            var menu = Assert.IsType<ContextMenu>(window.TitleBar.DragArea!.ContextMenu);
            var items = menu.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(["_Restore", "Mi_nimize", "Ma_ximize", "_Close"], items.Select(item => item.Header as string));
            Assert.Equal("Alt+F4", items[3].InputGesture?.ToString());

            items[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(WindowState.Maximized, window.WindowState);
            items[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(WindowState.Normal, window.WindowState);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S39_CaptionButtonsAreKeyboardFocusableAndActivateWithEnterOrSpace()
    {
        var window = new MainWindow(nativeTitleBar: false);
        window.Show();
        try
        {
            Update(window);
            var titleBar = window.TitleBar;
            foreach (var button in new[] { titleBar.MinimizeButton!, titleBar.MaximizeButton!, titleBar.CloseButton! })
                Assert.True(button.Focusable && button.IsTabStop, button.Name);

            var maximize = titleBar.MaximizeButton!;
            Assert.True(maximize.Focus(NavigationMethod.Tab));
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Update(window);
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.True(maximize.IsFocused);

            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Update(window);
            Assert.Equal(WindowState.Normal, window.WindowState);

            Assert.True(titleBar.MinimizeButton!.Focus(NavigationMethod.Tab));
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Update(window);
            Assert.Equal(WindowState.Minimized, window.WindowState);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S39_MouseClickOnACaptionButtonKeepsTheEditorFocused()
    {
        var window = new MainWindow(nativeTitleBar: false) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            OpenQuery(window, FindDock(window));
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.TextArea.Focus();
            Update(window);
            Assert.True(editor.TextArea.IsKeyboardFocusWithin);

            var maximize = window.TitleBar.MaximizeButton!;
            var center = maximize.TranslatePoint(new Point(maximize.Bounds.Width / 2, maximize.Bounds.Height / 2), window)!.Value;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Update(window);

            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.True(editor.TextArea.IsKeyboardFocusWithin);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S39_NativeTitleBarVariableKeepsDesktopDecorationsAndHidesCaptionButtons()
    {
        Assert.True(ShellTitleBar.NativeTitleBarRequested(name => name == "TSDM_NATIVE_TITLEBAR" ? "1" : null));
        Assert.False(ShellTitleBar.NativeTitleBarRequested(_ => null));
        Assert.False(ShellTitleBar.NativeTitleBarRequested(_ => "0"));

        var window = new MainWindow(nativeTitleBar: true);
        window.Show();
        try
        {
            Update(window);
            var titleBar = window.TitleBar;
            Assert.True(titleBar.IsNative);
            Assert.False(window.ExtendClientAreaToDecorationsHint);
            Assert.Equal(WindowDecorations.Full, window.WindowDecorations);
            Assert.Null(titleBar.MinimizeButton);
            Assert.Null(titleBar.DragArea);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), button => button.Classes.Contains("captionButton"));
            Assert.IsType<ShellMenu>(titleBar.Child);
        }
        finally { window.Close(); }
    }

    private static void CaptureS39(Window window, bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_S39_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(System.IO.Path.Combine(directory, $"S-39-{(dark ? "dark" : "light")}.png"),
            new PngBitmapEncoderOptions());
    }
}
