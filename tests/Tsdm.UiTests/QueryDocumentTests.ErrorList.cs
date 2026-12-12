using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
    public async Task QE004_09_SyntaxErrorIsUnderlinedListedAndNavigable(bool dark)
    {
        var (window, view, doc) = await OpenConnectedCompletionEditorAsync();
        try
        {
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var editor = view.Editor;
            const string sql = "-- Check the customer query\nSELECT FROM dbo.Customers;";
            editor.Text = sql;
            var offset = sql.IndexOf("FROM", StringComparison.Ordinal);
            Assert.Empty(editor.VisibleDiagnostics);
            Assert.Empty(window.GetVisualDescendants().OfType<ErrorListView>());

            await WaitForDiagnosticAsync(doc);
            var diagnostic = Assert.Single(editor.VisibleDiagnostics);
            Assert.Equal(offset, diagnostic.Start);
            Assert.Equal(4, diagnostic.Length);
            var renderer = Assert.Single(editor.TextArea.TextView.BackgroundRenderers.OfType<SqlDiagnosticUnderlines>());
            Assert.NotNull(renderer.Brush);
            Assert.Same(diagnostic, Assert.Single(renderer.Diagnostics));
            Update(window);
            HoverOffset(window, editor, offset + 1);
            editor.OnQuickInfoHoverElapsed();
            Assert.Equal(diagnostic.Message, editor.QuickInfoPopup.Text);
            editor.DismissQuickInfo();

            window.KeyPress(Key.OemBackslash, RawInputModifiers.Control, PhysicalKey.Backslash, null);
            window.KeyPress(Key.E, RawInputModifiers.None, PhysicalKey.E, null);
            Update(window);

            var errorList = Assert.Single(window.GetVisualDescendants().OfType<ErrorListView>());
            var entry = Assert.IsType<ErrorListEntry>(Assert.Single(errorList.List.Items));
            Assert.Equal(doc.FileName, entry.File);
            Assert.Equal(2, entry.Diagnostic.Line);
            Assert.Equal(8, entry.Diagnostic.Column);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q35_DIR") is { Length: > 0 } directory)
            {
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                Directory.CreateDirectory(directory);
                bitmap.Save(Path.Combine(directory, $"Q-35-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            var cell = Assert.Single(errorList.List.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == diagnostic.Message);
            var click = Assert.IsType<Point>(cell.TranslatePoint(new Point(15, cell.Bounds.Height / 2), window));
            DoubleClick(window, click);

            Assert.Equal(offset, editor.CaretOffset);
            Assert.True(editor.TextArea.IsKeyboardFocusWithin);

            editor.CaretOffset = 0;
            window.KeyPress(Key.F12, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F12, null);
            Update(window);
            Assert.Equal(offset, editor.CaretOffset);

            editor.Text = "SELECT * FROM dbo.Customers;";
            Assert.Empty(editor.VisibleDiagnostics);
            Assert.Empty(errorList.List.Items);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_09_TogglingIntelliSenseClearsBothSplitPanesAndTheErrorList()
    {
        var (window, view, doc) = await OpenConnectedCompletionEditorAsync();
        try
        {
            view.Editor.Text = "SELECT FROM dbo.Customers;";
            await WaitForDiagnosticAsync(doc);
            view.ToggleSplit();
            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);

            Assert.Single(view.Editor.VisibleDiagnostics);
            Assert.Single(secondary.VisibleDiagnostics);
            window.Commands["ErrorList"].Execute(null);
            Update(window);
            var errorList = Assert.Single(window.GetVisualDescendants().OfType<ErrorListView>());
            Assert.Single(errorList.List.Items);

            doc.IsIntelliSenseEnabled = false;
            Assert.Empty(view.Editor.VisibleDiagnostics);
            Assert.Empty(secondary.VisibleDiagnostics);
            Assert.Empty(errorList.List.Items);

            doc.IsIntelliSenseEnabled = true;
            await WaitForDiagnosticAsync(doc);
            Assert.Single(errorList.List.Items);
        }
        finally { window.Close(); }
    }

    private static async Task WaitForDiagnosticAsync(QueryDocument doc)
    {
        for (var attempt = 0; attempt < 200 && doc.Diagnostics.Count == 0; attempt++)
            await Task.Delay(25, TestContext.Current.CancellationToken);
        Assert.NotEmpty(doc.Diagnostics);
    }
}
