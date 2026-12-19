using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    private static async Task<(MainWindow Window, Dock.Model.Avalonia.Controls.Document Tab)> SqlCmdEditorAsync(FakeQuerySession session, string text)
    {
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        var tab = OpenQuery(window, FindDock(window));
        State(tab).IsSqlCmdMode = true;
        Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = text;
        await Task.CompletedTask;
        return (window, tab);
    }

    [AvaloniaFact]
    public async Task P2008_04_IncludedFileBatchesRunInPlace()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-sqlcmd-ui-");
        try
        {
            var other = Path.Combine(directory.FullName, "other.sql");
            File.WriteAllText(other, "PRINT 'from other'\nGO\nPRINT 'second'\n");
            var session = new FakeQuerySession();
            var (window, tab) = await SqlCmdEditorAsync(session, $"PRINT 'before'\nGO\n:r \"{other}\"\nGO\nPRINT 'after'");
            try
            {
                await State(tab).ExecuteAsync();
                Update(window);
                Assert.Equal(["PRINT 'before'\n", "PRINT 'from other'\n", "PRINT 'second'\n", "PRINT 'after'"],
                    session.Sent.Select(sql => sql.ReplaceLineEndings("\n")));
                Assert.Equal("Query executed successfully.", State(tab).Status);
            }
            finally { window.Close(); }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2008_06_ShellOutputShowsInTheResultsAfterOneConfirmation()
    {
        var session = new FakeQuerySession();
        var (window, tab) = await SqlCmdEditorAsync(session, "!! echo hi\nSELECT 1");
        try
        {
            var asked = new List<string>();
            State(tab).ConfirmShellCommands = command =>
            {
                asked.Add(command);
                return Task.FromResult(true);
            };
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Contains("!! commands run with /bin/sh.", State(tab).Output, StringComparison.Ordinal);
            Assert.Contains("hi", State(tab).Output.Split('\n').Select(line => line.TrimEnd('\r')));
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal(["echo hi"], asked); // once per editor
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2008_ShellCommandsAreSkippedWhenDeclined()
    {
        var session = new FakeQuerySession();
        var (window, tab) = await SqlCmdEditorAsync(session, "!! echo hi\nSELECT 1");
        try
        {
            State(tab).ConfirmShellCommands = _ => Task.FromResult(false);
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Contains("Skipped the !! command: echo hi", State(tab).Output, StringComparison.Ordinal);
            Assert.DoesNotContain(State(tab).Output.Split('\n'), line => line.TrimEnd('\r') == "hi");
            Assert.Single(session.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2008_07_ConnectRunsTheFollowingBatchesOnThatServer()
    {
        var session = new FakeQuerySession { Profile = new ConnectionProfile("srv01", "sa") { TrustServerCertificate = true } };
        var other = new FakeQuerySession { Database = "master" };
        var (window, tab) = await SqlCmdEditorAsync(session,
            "PRINT 'here'\nGO\n:connect otherserver -U admin -P secret\nPRINT 'there'\nGO\nUSE tempdb\nGO\nPRINT 'still there'");
        try
        {
            ConnectionProfile? opened = null;
            string? password = null;
            State(tab).OpenSqlCmdSession = (profile, secret, _) =>
            {
                (opened, password) = (profile, secret);
                return Task.FromResult<IQuerySession>(other);
            };
            await State(tab).ExecuteAsync();
            Update(window);

            Assert.Equal(["PRINT 'here'\n"], session.Sent.Select(sql => sql.ReplaceLineEndings("\n")));
            Assert.Equal(["\nPRINT 'there'\n", "USE tempdb\n", "PRINT 'still there'"],
                other.Sent.Select(sql => sql.ReplaceLineEndings("\n")));
            Assert.Equal("otherserver", opened!.Server);
            Assert.Equal("admin", opened.Login);
            Assert.Equal(ConnectionAuthentication.SqlLogin, opened.Authentication);
            Assert.True(opened.TrustServerCertificate); // the editor's connection settings carry over
            Assert.Equal("secret", password);
            Assert.True(other.Disposed);
            Assert.Contains("Connected to srv01.", State(tab).Output, StringComparison.Ordinal);
            // The editor keeps its own session and database (P2-008 §7.6).
            Assert.Same(session, State(tab).Session);
            Assert.Equal("Sales", session.Database);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2008_07_ConnectFailureStopsTheRun()
    {
        var session = new FakeQuerySession();
        var (window, tab) = await SqlCmdEditorAsync(session, ":connect nowhere\nPRINT 'there'\nGO\nPRINT 'later'");
        try
        {
            State(tab).OpenSqlCmdSession = (_, _, _) => Task.FromException<IQuerySession>(new InvalidOperationException("No such host."));
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Empty(session.Sent);
            Assert.Contains("Cannot connect to nowhere: No such host.", State(tab).Output, StringComparison.Ordinal);
            Assert.Equal("Query completed with errors.", State(tab).Status);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2008_CaptureDirectiveScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_P24_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var session = new FakeQuerySession();
        var (window, tab) = await SqlCmdEditorAsync(session,
            ":setvar pw example\n:on error exit\n!! echo Deploying the Sales schema\nPRINT 'Sales schema';\nGO\n:connect reporting01 -U deploy -P \"$(pw)\"\nPRINT 'Reporting schema';");
        try
        {
            State(tab).ConfirmShellCommands = _ => Task.FromResult(true);
            State(tab).OpenSqlCmdSession = (_, _, _) => Task.FromResult<IQuerySession>(new FakeQuerySession());
            await State(tab).ExecuteAsync();
            Update(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.ResultsPane.Tabs.SelectedItem = view.ResultsPane.MessagesTab;
            Update(window);
            var size = PixelSize.FromSize(view.Bounds.Size, 1);
            using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
            bitmap.Render(view);
            Directory.CreateDirectory(directory);
            bitmap.Save(Path.Combine(directory, $"P-24-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }
}
