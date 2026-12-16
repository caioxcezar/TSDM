using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public void Q43_MatchingShortcutAndMenuEditEveryOccurrenceAndUndoAsOneStep()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var view = Assert.IsType<QueryDocumentView>(OpenQuery(window, FindDock(window)).Content);
            var editor = view.Editor;
            editor.Text = "id id2\nid id";
            editor.CaretOffset = 0;
            editor.Document.UndoStack.ClearAll();
            Assert.True(editor.TextArea.Focus());
            Update(window);

            var items = CaretMenu(window);
            Assert.False(items[2].Command!.CanExecute(null));
            PressCaretShortcut(window, Key.OemPeriod, PhysicalKey.Period);
            var next = Assert.IsType<MultipleCaretSelection>(editor.TextArea.Selection);
            Assert.Equal([0, 7], next.Ranges.Select(range => range.Offset));
            Assert.True(items[2].Command!.CanExecute(null));

            items[1].Command!.Execute(null);
            var all = Assert.IsType<MultipleCaretSelection>(editor.TextArea.Selection);
            Assert.Equal([0, 7, 10], all.Ranges.Select(range => range.Offset));

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q43_SCREENSHOTS") is { Length: > 0 } directory)
            {
                var app = Assert.IsType<DesktopApp>(Application.Current);
                var previousTheme = app.RequestedThemeVariant;
                try
                {
                    foreach (var (theme, label) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                    {
                        app.RequestedThemeVariant = theme;
                        Update(window);
                        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                        bitmap.Render(window);
                        bitmap.Save(Path.Combine(directory, $"Q-43-{label}.png"), new PngBitmapEncoderOptions());
                    }
                }
                finally
                {
                    app.RequestedThemeVariant = previousTheme;
                }
            }

            window.KeyTextInput("x");
            Assert.Equal("x id2\nx x", editor.Text);
            window.KeyTextInput("y");
            Assert.Equal("xy id2\nxy xy", editor.Text);
            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            Assert.Equal("x id2\nx x", editor.Text);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal("xy id2\nxy xy", editor.Text);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal("x id2\nx x", editor.Text);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal("id id2\nid id", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Q43_MoveRemoveAndRotateApplyOnlyToTheFocusedSplitEditor()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var view = Assert.IsType<QueryDocumentView>(OpenQuery(window, FindDock(window)).Content);
            view.Editor.Text = "a a\nb b\nc c";
            view.ToggleSplit();
            Update(window);
            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);
            Assert.True(secondary.TextArea.Focus());
            secondary.Select(0, 1);

            PressCaretShortcut(window, Key.OemSemicolon, PhysicalKey.Semicolon);
            Assert.IsType<MultipleCaretSelection>(secondary.TextArea.Selection);
            Assert.True(view.Editor.TextArea.Selection.IsEmpty);
            var items = CaretMenu(window);
            PressCaretShortcut(window, Key.OemQuestion, PhysicalKey.Slash);
            Assert.Equal([0, 6], Assert.IsType<MultipleCaretSelection>(secondary.TextArea.Selection)
                .Ranges.Select(range => range.Offset));
            items[4].Command!.Execute(null);
            Assert.Equal(7, secondary.CaretOffset);
            items[5].Command!.Execute(null);
            Assert.Equal(1, secondary.CaretOffset);

            PressCaretShortcut(window, Key.OemComma, PhysicalKey.Comma);
            Assert.Equal("a", secondary.SelectedText);
            Assert.False(items[2].Command!.CanExecute(null));
            Assert.True(view.Editor.TextArea.Focus());
            Assert.False(items[2].Command!.CanExecute(null));
        }
        finally
        {
            window.Close();
        }
    }

    private static MenuItem[] CaretMenu(MainWindow window)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
        var edit = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "EditMenu");
        return Assert.Single(edit.Items.OfType<MenuItem>(), item => item.Name == "MultipleCaretsMenu")
            .Items.OfType<MenuItem>().ToArray();
    }

    private static void PressCaretShortcut(MainWindow window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.Alt | RawInputModifiers.Shift, physical, null);
        Dispatcher.UIThread.RunJobs();
    }
}
