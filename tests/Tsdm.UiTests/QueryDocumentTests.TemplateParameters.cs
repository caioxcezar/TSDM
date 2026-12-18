using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-003 §7.4 Specify Values for Template Parameters (Ctrl+Shift+M).</summary>
public partial class QueryDocumentTests
{
    private const string ParameterTemplate =
        "-- <Database_Name, sysname, Database_Name>\n" +
        "CREATE DATABASE [<Database_Name, sysname, Database_Name>]\n" +
        "    ON (NAME = N'<Database_Name, sysname, Database_Name>_data', SIZE = <Size_MB, int, 8>MB);\n";

    [AvaloniaFact]
    public void P2003_3_CtrlShiftMListsEachPlaceholderOnceAndOkReplacesAllOccurrencesAsOneUndoStep()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = ParameterTemplate;
            editor.TextArea.Focus();
            Update(window);
            Assert.True(window.Commands["TemplateParameters"].CanExecute(null));

            Press(window, Key.M, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.M, "M");

            var dialog = Assert.Single(window.OwnedWindows.OfType<TemplateParametersDialog>());
            Assert.Equal("Specify Values for Template Parameters", dialog.Title);
            Assert.Equal(["Database_Name", "Size_MB"], CellTexts(dialog, column: 0));
            Assert.Equal(["sysname", "int"], CellTexts(dialog, column: 1));
            Assert.Equal(["Database_Name", "8"], dialog.ValueBoxes.Select(box => box.Text));
            Assert.Equal("Value for Size_MB", AutomationProperties.GetName(dialog.ValueBoxes[1]));
            Assert.NotNull(dialog.CancelButton.Parent);
            Assert.NotNull(dialog.HelpButton.Parent);

            dialog.ValueBoxes[0].Text = "Sales";
            dialog.ValueBoxes[1].Text = "64";
            // Enter in a Value box accepts the dialog like OK.
            dialog.ValueBoxes[1].Focus();
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Update(window);

            Assert.False(dialog.IsVisible);
            Assert.Equal(
                "-- Sales\n" +
                "CREATE DATABASE [Sales]\n" +
                "    ON (NAME = N'Sales_data', SIZE = 64MB);\n",
                editor.Text);
            Assert.True(tab.IsModified);

            Assert.True(editor.Undo());
            Assert.Equal(ParameterTemplate, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2003_7_ToolbarOpensDialogAndCancelOrEscapeLeaveTheTemplateUnchanged()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = ParameterTemplate;
            editor.TextArea.Focus();
            Update(window);

            // SH-004 §5 control 20: the SQL Editor toolbar button opens the same dialog.
            var toolbarButton = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "TemplateParameters");
            Assert.True(toolbarButton.IsEffectivelyEnabled);
            toolbarButton.Command!.Execute(toolbarButton.CommandParameter);
            Update(window);
            var dialog = Assert.Single(window.OwnedWindows.OfType<TemplateParametersDialog>());
            dialog.ValueBoxes[0].Text = "Ignored";
            dialog.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.False(dialog.IsVisible);
            Assert.Equal(ParameterTemplate, editor.Text);

            window.Commands["TemplateParameters"].Execute(null);
            Update(window);
            var second = Assert.Single(window.OwnedWindows.OfType<TemplateParametersDialog>());
            second.ValueBoxes[0].Text = "Ignored";
            second.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Update(window);
            Assert.False(second.IsVisible);
            Assert.Equal(ParameterTemplate, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2003_7_NoPlaceholdersShowsMessageAndChangesNothing()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1 WHERE 1 < 2 AND 3 > 2;";
            editor.TextArea.Focus();
            Update(window);

            Press(window, Key.M, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.M, "M");

            var dialog = Assert.Single(window.OwnedWindows.OfType<TemplateParametersDialog>());
            var message = Assert.Single(dialog.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "NoTemplateParameters");
            Assert.Equal("No template parameters found.", message.Text);
            Assert.Empty(dialog.ValueBoxes);
            Assert.Null(dialog.CancelButton.Parent);
            dialog.OkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.False(dialog.IsVisible);
            Assert.Equal("SELECT 1 WHERE 1 < 2 AND 3 > 2;", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2003_7_ReadOnlyEditorDisablesTemplateParameters()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = ParameterTemplate;
            editor.IsReadOnly = true;
            editor.TextArea.Focus();
            Update(window);

            Assert.False(window.Commands["TemplateParameters"].CanExecute(null));
            Press(window, Key.M, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.M, "M");
            Assert.Empty(window.OwnedWindows.OfType<TemplateParametersDialog>());
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void P2003_4_TemplateParametersDialogRendersInLightAndDarkThemes(bool dark)
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = ParameterTemplate;
            editor.TextArea.Focus();
            Update(window);

            window.Commands["TemplateParameters"].Execute(null);
            Update(window);
            var dialog = Assert.Single(window.OwnedWindows.OfType<TemplateParametersDialog>());
            dialog.UpdateLayout();
            var size = PixelSize.FromSize(dialog.Bounds.Size, 1);
            Assert.True(size.Width > 0 && size.Height > 0);
            using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
            bitmap.Render(dialog);
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                bitmap.Save(Path.Combine(captureDir, $"P-12-{(dark ? "dark" : "light")}.png"),
                    new PngBitmapEncoderOptions());
            }
            dialog.Close();
        }
        finally
        {
            CloseTemplateDialogsAndDiscard(window);
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static void CloseTemplateDialogsAndDiscard(MainWindow window)
    {
        foreach (var dialog in window.OwnedWindows.OfType<TemplateParametersDialog>().ToArray())
            dialog.Close();
        if (FindDock(window).ActiveDockable is Document active)
            active.IsModified = false;
    }

    private static string[] CellTexts(TemplateParametersDialog dialog, int column)
    {
        var grid = Assert.Single(dialog.GetLogicalDescendants().OfType<Grid>(), g => g.Name == "TemplateParametersGrid");
        return grid.Children.OfType<TextBlock>()
            .Where(cell => Grid.GetColumn(cell) == column && Grid.GetRow(cell) > 0)
            .OrderBy(Grid.GetRow)
            .Select(cell => cell.Text ?? string.Empty)
            .ToArray();
    }
}
