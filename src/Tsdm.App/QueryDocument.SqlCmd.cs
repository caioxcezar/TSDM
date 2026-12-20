using Avalonia.Automation;
using Avalonia.Controls;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>SQLCMD-mode runtime (P2-008 §7.3, §10): <c>:r</c> folders, the <c>!!</c> confirmation and
/// <c>:connect</c>, which runs the batches after it on a session of its own.</summary>
internal sealed partial class QueryDocument
{
    // P2-008 §10: !! runs local commands, so each editor asks once before its first one †.
    private bool _shellCommandsAllowed;

    /// <summary>Opens the session a <c>:connect</c> switches to. Replaceable for tests.</summary>
    internal Func<ConnectionProfile, string, CancellationToken, Task<IQuerySession>> OpenSqlCmdSession { get; set; } =
        async (profile, password, token) => await QuerySession.OpenAsync(profile.Server,
            cancellationToken => SqlConnections.OpenAsync(profile, password, cancellationToken), token, profile);

    /// <summary>Asks whether this editor may run <c>!!</c> commands. Replaceable for tests.</summary>
    internal Func<string, Task<bool>>? ConfirmShellCommands { get; set; }

    /// <summary><c>:r</c> paths resolve against the saved file's folder, otherwise the home folder †.</summary>
    private SqlCmdOptions SqlCmdScriptOptions() => SqlCmdOptions.Default with
    {
        BaseDirectory = _filePath is { } path ? Path.GetDirectoryName(path) : null
    };

    /// <summary>Asks before the first <c>!!</c> of this editor; declining skips them for the run.</summary>
    private async Task PrepareSqlCmdRunAsync(IReadOnlyList<ScriptBatch> batches)
    {
        if (batches.FirstOrDefault()?.SqlCmdRun is not { } state ||
            batches.SelectMany(batch => batch.SqlCmdActions).OfType<SqlCmdShell>().FirstOrDefault() is not { } shell)
            return;
        if (!_shellCommandsAllowed)
            _shellCommandsAllowed = await (ConfirmShellCommands ?? AskShellCommandsAsync)(shell.Command);
        state.AllowShell = _shellCommandsAllowed;
    }

    private async Task<bool> AskShellCommandsAsync(string command)
    {
        var text = language.Format("SqlCmdShellConfirmMessage", command);
        var message = new TextBlock { Name = "SqlCmdShellConfirmText", Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var dialog = LoginDialog.CreatePicker(language, "SqlCmdShellConfirmTitle", message, "SqlCmdShellConfirmRun",
            "SqlCmdShellConfirmSkip", "SqlCmdShellConfirmRun", out var run);
        dialog.Name = "SqlCmdShellConfirmDialog";
        AutomationProperties.SetName(dialog, text);
        var allowed = false;
        run.Click += (_, _) =>
        {
            allowed = true;
            dialog.Close();
        };
        await dialog.ShowDialog(owner);
        return allowed;
    }

    /// <summary>Runs a SQLCMD script whose batches include <c>:connect</c>; the editor's own
    /// session is back when the run ends (P2-008 §7.6) †.</summary>
    private Task<BatchResult> RunSqlCmdSegmentsAsync(IQuerySession current, IReadOnlyList<ScriptBatch> batches,
        Func<IQuerySession, IReadOnlyList<ScriptBatch>, Action<BatchEvent>, Task<BatchResult>> runOn,
        Action<BatchEvent> post, CancellationToken cancellationToken) =>
        SqlCmdConnections.RunAsync(current, batches, OpenSqlCmdConnectionAsync, runOn, post, cancellationToken);

    /// <summary>Opens the <c>:connect</c> session with the editor's connection settings and Query Options.</summary>
    private async Task<IQuerySession> OpenSqlCmdConnectionAsync(SqlCmdConnect connect, CancellationToken cancellationToken)
    {
        var session = await OpenSqlCmdSession(connect.ToProfile(CurrentProfile()), connect.Password ?? string.Empty, cancellationToken);
        session.CommandTimeoutSeconds = _queryOptions.ExecutionTimeoutSeconds;
        await ApplySessionOptionBatchesAsync(session, _queryOptions.BuildFullSessionBatches(),
            _queryOptions.SuppressUnsupportedSettingErrors, cancellationToken);
        return session;
    }

    /// <summary>Words a SQLCMD runtime notice in Messages (P2-008 §7.3, §10).</summary>
    private void ReportSqlCmdNotice(BatchEvent.SqlCmdNotice notice)
    {
        _batchHasOutput = true;
        if (notice.Kind == SqlCmdNoticeKind.ConnectFailed)
        {
            _runErrors = true;
            var parts = notice.Argument.Split('\n', 2);
            Message(language.Format("SqlCmdConnectFailedMessage", parts[0], parts.Length > 1 ? parts[1] : string.Empty), true);
            return;
        }
        var (key, isError) = notice.Kind switch
        {
            SqlCmdNoticeKind.ShellUsed => ("SqlCmdShellUsedMessage", false),
            SqlCmdNoticeKind.ShellSkipped => ("SqlCmdShellSkippedMessage", false),
            SqlCmdNoticeKind.ShellFailed => ("SqlCmdShellFailedMessage", true),
            SqlCmdNoticeKind.RedirectFailed => ("SqlCmdRedirectFailedMessage", true),
            SqlCmdNoticeKind.Connected => ("SqlCmdConnectedMessage", false),
            _ => ("SqlCmdStoppedOnErrorMessage", false)
        };
        if (isError)
            _runErrors = true;
        Message(language.Format(key, notice.Argument), isError);
    }
}
