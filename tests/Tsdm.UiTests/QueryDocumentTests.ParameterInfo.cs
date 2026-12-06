using Avalonia;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE004_06_TypingDateAddParen_ShowsSignatureAndCommaMovesBold(bool dark)
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var editor = view.Editor;

            TypeText(window, "SELECT DATEADD(");

            Assert.Equal("SELECT DATEADD(", editor.Text);
            var popup = editor.ParameterInfoPopup;
            Assert.True(popup.IsOpen);
            Assert.Equal("DATEADD(datepart, number bigint, date) RETURNS type of date, or datetime when date is a string literal", popup.Text);
            Assert.Equal("datepart", popup.CurrentParameter);
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(popup.Popup.Child!)));

            TypeText(window, "day,");

            Assert.True(popup.IsOpen);
            Assert.Equal("number bigint", popup.CurrentParameter);
            Update(window);
            Assert.True(popup.Popup.Child!.Bounds.Width > 0);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q34_DIR") is { Length: > 0 } directory)
            {
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                Directory.CreateDirectory(directory);
                bitmap.Save(Path.Combine(directory, $"Q-34-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            // A nested call takes over until it is complete; the closing parenthesis closes the tooltip.
            TypeText(window, " LEN(");
            Assert.Equal("LEN(string_expression varchar) RETURNS int, or bigint when string_expression is (max)", popup.Text);
            TypeText(window, "'a')");
            Assert.True(popup.IsOpen);
            Assert.Equal("DATEADD(datepart, number bigint, date) RETURNS type of date, or datetime when date is a string literal", popup.Text);
            TypeText(window, ", GETDATE())");
            Assert.False(popup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_12_TypingExecProcedureSpace_ShowsProcedureParameters()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.Text = "EXEC dbo.uspGetBillOfMaterials";
            editor.CaretOffset = editor.Text.Length;
            Update(window);

            TypeText(window, " ");

            var popup = editor.ParameterInfoPopup;
            Assert.True(popup.IsOpen);
            Assert.Equal("dbo.uspGetBillOfMaterials @StartProductID int, @CheckDate datetime", popup.Text);
            Assert.Equal("@StartProductID int", popup.CurrentParameter);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.CompletionPopup.IsOpen);
            Assert.False(popup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ConnectedEditor_SpaceAfterSelectInALargeBatch_SkipsTheParameterInfoResolver()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            var resolve = editor.ParameterInfoProvider!;
            var calls = 0;
            editor.ParameterInfoProvider = (text, offset, proceduresOnly) =>
            {
                calls++;
                return resolve(text, offset, proceduresOnly);
            };
            editor.Text = string.Concat(Enumerable.Repeat("SELECT CustomerId FROM dbo.Customers WHERE CustomerId = 1;\n", 15_000)) +
                "SELECT";
            editor.CaretOffset = editor.Text.Length;
            Update(window);

            TypeText(window, " ");
            Assert.Equal(0, calls);
            Assert.False(editor.ParameterInfoPopup.IsOpen);

            TypeText(window, "1;\nEXEC dbo.uspGetBillOfMaterials ");
            Assert.Equal(1, calls);
            Assert.True(editor.ParameterInfoPopup.IsOpen);
            Assert.Equal("@StartProductID int", editor.ParameterInfoPopup.CurrentParameter);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ConnectedEditor_TypingInOpenParameterInfoNearEndOfLargeBatch_ReusesCallContext()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            var resolve = editor.ParameterInfoProvider!;
            var fullResolveCalls = 0;
            editor.ParameterInfoProvider = (text, offset, proceduresOnly) =>
            {
                fullResolveCalls++;
                return resolve(text, offset, proceduresOnly);
            };
            // ~900 KB single batch (below the 1 MB default IntelliSense maximum script size).
            editor.Text = string.Concat(Enumerable.Repeat("SELECT 1;\n", 90_000)) + "SELECT DATEADD";
            editor.CaretOffset = editor.Text.Length;
            Update(window);

            TypeText(window, "(");
            Assert.Equal(1, fullResolveCalls);
            Assert.True(editor.ParameterInfoPopup.IsOpen);
            Assert.Equal("datepart", editor.ParameterInfoPopup.CurrentParameter);

            // Typing arguments, spaces, and a nested call inside the open call reuses the bounded call context.
            TypeText(window, "day, 1,     ");
            Assert.Equal(1, fullResolveCalls);
            Assert.True(editor.ParameterInfoPopup.IsOpen);
            Assert.Equal("date", editor.ParameterInfoPopup.CurrentParameter);

            TypeText(window, "LEN('a'");
            Assert.Equal(1, fullResolveCalls);
            Assert.True(editor.ParameterInfoPopup.IsOpen);
            Assert.Equal("string_expression varchar", editor.ParameterInfoPopup.CurrentParameter);

            TypeText(window, ")");
            Assert.Equal(1, fullResolveCalls);
            Assert.True(editor.ParameterInfoPopup.IsOpen);
            Assert.Equal("date", editor.ParameterInfoPopup.CurrentParameter);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ExecArgument_EscThenSpace_KeepsParameterInfoDismissed()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.Text = "EXEC dbo.uspGetBillOfMaterials";
            editor.CaretOffset = editor.Text.Length;
            Update(window);

            TypeText(window, " 1");
            var popup = editor.ParameterInfoPopup;
            Assert.True(popup.IsOpen);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(popup.IsOpen);

            TypeText(window, " ");
            Assert.False(popup.IsOpen);

            TypeText(window, ",");
            Assert.True(popup.IsOpen);
            Assert.Equal("@CheckDate datetime", popup.CurrentParameter);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ExecName_EscThenSpaceInComment_KeepsParameterInfoDismissed()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.Text = "EXEC dbo.uspGetBillOfMaterials";
            editor.CaretOffset = editor.Text.Length;
            Update(window);

            TypeText(window, " ");
            var popup = editor.ParameterInfoPopup;
            Assert.True(popup.IsOpen);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(popup.IsOpen);

            TypeText(window, "-- comment");
            editor.DismissCompletion();
            TypeText(window, " ");
            Assert.False(popup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_ParameterInfoCommand_ShowsCallAtCaret_AndUpDownSwitchOverloads()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.Text = "SELECT CHARINDEX('a', 'abc')";
            editor.CaretOffset = editor.Text.IndexOf("'abc'", StringComparison.Ordinal);
            Update(window);

            window.KeyPress(Key.Space, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Space, null);
            Dispatcher.UIThread.RunJobs();

            var popup = editor.ParameterInfoPopup;
            Assert.True(popup.IsOpen);
            Assert.Equal("expressionToSearch", popup.CurrentParameter);
            Assert.Equal("1 of 2", popup.OverloadText);
            Assert.Equal("CHARINDEX(expressionToFind, expressionToSearch) RETURNS int, or bigint when expressionToSearch is (max)", popup.Text);

            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("2 of 2", popup.OverloadText);
            Assert.Equal("CHARINDEX(expressionToFind, expressionToSearch, start_location bigint) RETURNS int, or bigint when expressionToSearch is (max)", popup.Text);
            Assert.Equal(editor.Text.IndexOf("'abc'", StringComparison.Ordinal), editor.CaretOffset);

            // Moving the caret out of the call closes it.
            editor.CaretOffset = 3;
            Dispatcher.UIThread.RunJobs();
            Assert.False(popup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Escape_WithListMembersOpen_ClosesBothListAndParameterInfo()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            TypeText(window, "SELECT DATEADD(day, ");
            if (editor.CompletionPopup.IsOpen)
                editor.DismissCompletion();
            window.Commands["ParameterInfo"].Execute(null);
            window.Commands["ListMembers"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.ParameterInfoPopup.IsOpen);
            Assert.True(editor.CompletionPopup.IsOpen);
            var text = editor.Text;

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(editor.CompletionPopup.IsOpen);
            Assert.False(editor.ParameterInfoPopup.IsOpen);
            Assert.Equal(text, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Escape_WithQuickInfoOpen_ClosesBothQuickInfoAndParameterInfo()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.Text = "EXEC dbo.uspGetBillOfMaterials 1";
            editor.CaretOffset = editor.Text.Length;
            Update(window);
            window.Commands["ParameterInfo"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.ParameterInfoPopup.IsOpen);

            HoverOffset(window, editor, editor.Text.IndexOf("uspGet", StringComparison.Ordinal) + 2);
            editor.OnQuickInfoHoverElapsed();
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.QuickInfoPopup.IsOpen);
            Assert.False(editor.CompletionPopup.IsOpen);
            var text = editor.Text;

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(editor.QuickInfoPopup.IsOpen);
            Assert.False(editor.ParameterInfoPopup.IsOpen);
            Assert.Equal(text, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_08_ParameterInfoOffOrIntelliSenseOff_DoesNotOpenAutomatically()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var editor = view.Editor;
            editor.ApplyOptions(editor.EditorOptions with { ParameterInformation = false });
            editor.Text = "SELECT DATEADD";
            editor.CaretOffset = editor.Text.Length;
            Update(window);

            TypeText(window, "(");
            Assert.False(editor.ParameterInfoPopup.IsOpen);
            // The command still works with the automatic option off.
            window.Commands["ParameterInfo"].Execute(null);
            Assert.True(editor.ParameterInfoPopup.IsOpen);

            editor.ApplyOptions(editor.EditorOptions with { ParameterInformation = true });
            window.Commands["IntelliSenseEnabled"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.ParameterInfoPopup.IsOpen);
            Assert.False(window.Commands["ParameterInfo"].CanExecute(null));
            TypeText(window, "day,");
            Assert.False(editor.ParameterInfoPopup.IsOpen);
        }
        finally { window.Close(); }
    }
}
