using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    private static Color? SqlCmdBackground(SqlEditor editor) =>
        (editor.ColorPalette.GetColor(SqlTokenKind.SqlCmdCommand)?.Background?.GetBrush(null) as ISolidColorBrush)?.Color;

    private static bool LineIsShaded(SqlEditor editor, int line)
    {
        var shade = SqlCmdBackground(editor);
        var highlighter = Assert.IsType<SqlSyntaxHighlighter>(editor.Highlighter);
        return highlighter.HighlightLine(line).Sections.Any(section =>
            section.Color.Background?.GetBrush(null) is ISolidColorBrush brush && brush.Color == shade);
    }

    [AvaloniaFact]
    public void P2008_01_SqlCmdModeTogglesActiveEditorOnlyAndShadesCommandLines()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);
            var firstEditor = Assert.IsType<QueryDocumentView>(first.Content).Editor;
            var secondEditor = Assert.IsType<QueryDocumentView>(second.Content).Editor;
            firstEditor.Text = secondEditor.Text = ":setvar db Sales\nUSE $(db);";
            Update(window);
            Assert.Equal(Color.Parse("#C0C0C0"), SqlCmdBackground(secondEditor));
            Assert.False(LineIsShaded(secondEditor, 1));

            window.Commands["SqlCmdMode"].Execute(null);
            Update(window);

            Assert.True(State(second).IsSqlCmdMode);
            Assert.True(State(second).IsToggled("SqlCmdMode"));
            Assert.False(State(first).IsSqlCmdMode);
            Assert.True(LineIsShaded(secondEditor, 1));
            Assert.False(LineIsShaded(secondEditor, 2));
            Assert.False(LineIsShaded(firstEditor, 1));
            Assert.Equal(":setvar db Sales\nUSE $(db);", secondEditor.Text);

            window.Commands["SqlCmdMode"].Execute(null);
            Update(window);
            Assert.False(State(second).IsSqlCmdMode);
            Assert.False(LineIsShaded(secondEditor, 1));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2008_02_SetVarThenUse_SendsTheSubstitutedBatch()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            State(tab).IsSqlCmdMode = true;
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = ":setvar db Sales\nUSE $(db);";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal("\nUSE Sales;", Assert.Single(session.Sent).ReplaceLineEndings("\n"));
            Assert.Equal("Query executed successfully.", State(tab).Status);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2008_03_UndefinedVariable_ReportsTheErrorAndSendsNothing()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            State(tab).IsSqlCmdMode = true;
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "PRINT 'a'\nGO\nSELECT $(x);\nGO\nPRINT 'b'";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal(["PRINT 'a'\n"], session.Sent.Select(sql => sql.ReplaceLineEndings("\n")));
            Assert.Contains("'x' scripting variable not defined.", State(tab).Output, StringComparison.Ordinal);
            Assert.Equal("Query completed with errors.", State(tab).Status);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2008_09_ModeOff_SendsSetVarLineToTheServer()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.False(State(tab).IsSqlCmdMode);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = ":setvar a b";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal([":setvar a b"], session.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void P2008_01_CommandShadingRendersInLightAndDarkThemes(bool dark)
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "/* Deploy */ :setvar db Sales\n:setvar schema \"dbo\"\nUSE [$(db)];\nGO\nSELECT name FROM [$(schema)].Customers;";
            State(tab).IsSqlCmdMode = true;
            Update(window);
            Assert.Equal(Color.Parse(dark ? "#404455" : "#C0C0C0"), SqlCmdBackground(view.Editor));
            Assert.True(LineIsShaded(view.Editor, 1));
            Assert.True(LineIsShaded(view.Editor, 2));

            var size = PixelSize.FromSize(view.Bounds.Size, 1);
            Assert.True(size.Width > 0 && size.Height > 0);
            using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
            bitmap.Render(view);
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                bitmap.Save(Path.Combine(captureDir, $"P-23-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }
}
