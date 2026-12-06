using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    private const string QuickInfoSql = "SELECT c.Name FROM dbo.Customers c";

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE004_05_HoveringColumnName_ShowsTypeAndNullability(bool dark)
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var editor = view.Editor;
            editor.Text = QuickInfoSql;
            Update(window);

            HoverOffset(window, editor, QuickInfoSql.IndexOf("Name", StringComparison.Ordinal) + 1);

            Assert.True(editor.IsQuickInfoHoverPending);
            Assert.False(editor.QuickInfoPopup.IsOpen);
            Assert.Equal(TimeSpan.FromMilliseconds(500), editor.CompletionPolicy.QuickInfoHoverDelay);
            editor.OnQuickInfoHoverElapsed();
            Update(window);

            Assert.True(editor.QuickInfoPopup.IsOpen);
            Assert.Equal("column Name(nvarchar(50), not null)", editor.QuickInfoPopup.Text);
            Assert.False(string.IsNullOrWhiteSpace(
                AutomationProperties.GetName(editor.QuickInfoPopup.Popup.Child!)));
            Assert.True(editor.QuickInfoPopup.Popup.Child!.Bounds.Width > 0);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q33_DIR") is { Length: > 0 } directory)
            {
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                Directory.CreateDirectory(directory);
                bitmap.Save(Path.Combine(directory, $"Q-33-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            // Typing dismisses the tooltip.
            window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.QuickInfoPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_05_HoverDelayElapses_OpensQuickInfoWithoutCommand()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.CompletionPolicy = editor.CompletionPolicy with { QuickInfoHoverDelay = TimeSpan.FromMilliseconds(20) };
            editor.Text = QuickInfoSql;
            Update(window);

            HoverOffset(window, editor, QuickInfoSql.IndexOf("Customers", StringComparison.Ordinal) + 2);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!editor.QuickInfoPopup.IsOpen && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }

            Assert.True(editor.QuickInfoPopup.IsOpen);
            Assert.Equal("table dbo.Customers", editor.QuickInfoPopup.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_05_QuickInfoChordShowsColumnAtCaret()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.Text = QuickInfoSql;
            editor.CaretOffset = QuickInfoSql.IndexOf("Name", StringComparison.Ordinal) + "Name".Length;
            Update(window);

            window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.I, RawInputModifiers.Control, PhysicalKey.I, null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(editor.QuickInfoPopup.IsOpen);
            Assert.Equal("column Name(nvarchar(50), not null)", editor.QuickInfoPopup.Text);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.QuickInfoPopup.IsOpen);
            Assert.Equal(QuickInfoSql, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_08_IntelliSenseOffOrHoverOptionOff_ShowsNoQuickInfo()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.Text = QuickInfoSql;
            editor.CaretOffset = QuickInfoSql.IndexOf("Name", StringComparison.Ordinal);
            Update(window);
            var nameOffset = editor.CaretOffset + 1;

            editor.ApplyOptions(editor.EditorOptions with { ShowQuickInfoOnHover = false });
            HoverOffset(window, editor, nameOffset);
            Assert.False(editor.IsQuickInfoHoverPending);
            // The command still works with hover turned off.
            Assert.True(window.Commands["QuickInfo"].CanExecute(null));
            window.Commands["QuickInfo"].Execute(null);
            Assert.True(editor.QuickInfoPopup.IsOpen);

            editor.ApplyOptions(editor.EditorOptions with { ShowQuickInfoOnHover = true });
            window.Commands["IntelliSenseEnabled"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.QuickInfoPopup.IsOpen);
            Assert.False(window.Commands["QuickInfo"].CanExecute(null));
            Assert.False(editor.ShowQuickInfoAt(nameOffset));
            Assert.False(editor.QuickInfoPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE004_QuickInfo_FormatsEachKindFromResources()
    {
        var language = new Localizer(System.Globalization.CultureInfo.InvariantCulture, viewResources: DesktopApp.AppStrings);

        Assert.Equal("column Email(varchar(100), null)",
            QuickInfoPopup.Format(language, new SqlQuickInfo(SqlQuickInfoKind.Column, "Email", "varchar(100)", true, 0, 5)));
        Assert.Equal("column OrderId",
            QuickInfoPopup.Format(language, new SqlQuickInfo(SqlQuickInfoKind.Column, "OrderId", null, null, 0, 7)));
        Assert.Equal("table Sales.Customer",
            QuickInfoPopup.Format(language, new SqlQuickInfo(SqlQuickInfoKind.Table, "Sales.Customer", null, null, 0, 8)));
        Assert.Equal("procedure dbo.usp(@Id int)",
            QuickInfoPopup.Format(language, new SqlQuickInfo(SqlQuickInfoKind.Procedure, "dbo.usp", "(@Id int)", null, 0, 3)));
        Assert.Equal("variable @n int",
            QuickInfoPopup.Format(language, new SqlQuickInfo(SqlQuickInfoKind.Variable, "@n", "int", null, 0, 2)));
    }

    private static void HoverOffset(MainWindow window, SqlEditor editor, int offset)
    {
        var textView = editor.TextArea.TextView;
        textView.EnsureVisualLines();
        var location = editor.Document.GetLocation(offset);
        var visual = textView.GetVisualPosition(
            new AvaloniaEdit.TextViewPosition(location), AvaloniaEdit.Rendering.VisualYPosition.LineMiddle);
        var local = new Point(visual.X - textView.ScrollOffset.X + 2, visual.Y - textView.ScrollOffset.Y);
        Assert.Equal(offset, editor.GetOffsetAtPoint(local));
        var point = textView.TranslatePoint(local, window)!.Value;
        window.MouseMove(point);
        Dispatcher.UIThread.RunJobs();
    }
}
