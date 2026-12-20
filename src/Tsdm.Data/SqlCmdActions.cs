using System.Globalization;
using System.Text;
using Tsdm.Core;

namespace Tsdm.Data;

internal enum SqlCmdActionOutcome
{
    Continue,
    /// <summary><c>:exit()</c> / <c>:exit(statement)</c>: send this batch, then stop.</summary>
    ExitAfterBatch,
    /// <summary><c>:exit</c> / <c>:quit</c>: stop without sending this batch.</summary>
    Exit,
    /// <summary>A command could not run; the run stops as failed.</summary>
    Failed
}

/// <summary>Runs SQLCMD runtime commands for <see cref="BatchScriptRunner"/> (P2-008 §7.3, §10).
/// <c>:connect</c> is left to the caller, which runs the batches after it on another session.</summary>
internal static class SqlCmdActions
{
    /// <summary>Test hook replacing the client shell.</summary>
    internal static Func<string, string?, CancellationToken, Task<SqlCmdShellResult>> Shell { get; set; } = SqlCmdShellRunner.RunAsync;

    /// <summary>Test hook replacing file creation for <c>:out</c> and <c>:error</c>.</summary>
    internal static Func<string, TextWriter> OpenFile { get; set; } =
        path => new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    public static async Task<SqlCmdActionOutcome> RunAsync(SqlCmdRunState state, IReadOnlyList<SqlCmdAction> actions,
        Action<BatchEvent> receive, CancellationToken cancellationToken)
    {
        foreach (var action in actions)
        {
            switch (action)
            {
                case SqlCmdOnError onError:
                    state.ExitOnError = onError.Exit;
                    break;
                case SqlCmdRedirect redirect:
                    try
                    {
                        state.Redirect(redirect, OpenFile);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                    {
                        receive(new BatchEvent.SqlCmdNotice(SqlCmdNoticeKind.RedirectFailed, redirect.Path + ": " + error.Message));
                        return SqlCmdActionOutcome.Failed;
                    }
                    break;
                case SqlCmdShell shell:
                    if (!await RunShellAsync(state, shell, receive, cancellationToken).ConfigureAwait(false))
                        return SqlCmdActionOutcome.Failed;
                    break;
                case SqlCmdExit exit:
                    return exit.SendsBatch ? SqlCmdActionOutcome.ExitAfterBatch : SqlCmdActionOutcome.Exit;
            }
        }
        return SqlCmdActionOutcome.Continue;
    }

    private static async Task<bool> RunShellAsync(SqlCmdRunState state, SqlCmdShell shell, Action<BatchEvent> receive,
        CancellationToken cancellationToken)
    {
        if (!state.AllowShell)
        {
            receive(new BatchEvent.SqlCmdNotice(SqlCmdNoticeKind.ShellSkipped, shell.Command));
            return true;
        }
        if (!state.ShellNoticeShown)
        {
            state.ShellNoticeShown = true;
            receive(new BatchEvent.SqlCmdNotice(SqlCmdNoticeKind.ShellUsed, SqlCmdShellRunner.ShellPath));
        }
        SqlCmdShellResult result;
        try
        {
            result = await Shell(shell.Command, shell.WorkingDirectory, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            receive(new BatchEvent.SqlCmdNotice(SqlCmdNoticeKind.ShellFailed, error.Message));
            return false;
        }
        // The command's output is results text; its errors are error text (P2-008 §7.3).
        foreach (var line in result.Output)
            WriteOutput(state, receive, line);
        foreach (var line in result.Error)
            WriteError(state, receive, line);
        state.Flush();
        return true;
    }

    /// <summary>Wraps <paramref name="receive"/> so results follow <c>:out</c> and errors follow
    /// <c>:error</c>. Results sent to a file or to Messages are written as text.</summary>
    public static Action<BatchEvent> Redirecting(SqlCmdRunState state, Action<BatchEvent> receive)
    {
        TextResultFormatter? formatter = null;
        return item =>
        {
            if (state.OutputTarget != SqlCmdTarget.Stdout)
            {
                switch (item)
                {
                    case BatchEvent.Columns columns:
                        formatter = new TextResultFormatter([.. columns.Items.Select(column => new TextResultColumn(
                            column.Name, column.SqlType, column.ColumnSize, column.NumericPrecision, column.NumericScale))]);
                        foreach (var line in formatter.Header.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'))
                            WriteOutput(state, receive, line);
                        return;
                    case BatchEvent.Row row when formatter is not null:
                        WriteOutput(state, receive, formatter.Row(row.Cells).TrimEnd('\r', '\n'));
                        return;
                    case BatchEvent.SetEnd:
                        formatter = null;
                        WriteOutput(state, receive, string.Empty);
                        return;
                }
            }
            if (state.ErrorTarget == SqlCmdTarget.File && item is BatchEvent.Diagnostic { Severity: > 10 } error)
            {
                state.ErrorWriter!.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"Msg {error.Number}, Level {error.Severity}, State {error.State}, Line {error.Line}"));
                state.ErrorWriter.WriteLine(error.Text);
                // The batch result still reports the failure, so the run ends with errors.
                return;
            }
            receive(item);
        };
    }

    private static void WriteOutput(SqlCmdRunState state, Action<BatchEvent> receive, string line)
    {
        if (state.OutputTarget == SqlCmdTarget.File)
            state.OutputWriter!.WriteLine(line);
        else
            receive(new BatchEvent.SqlCmdOutput(line, IsError: false));
    }

    private static void WriteError(SqlCmdRunState state, Action<BatchEvent> receive, string line)
    {
        if (state.ErrorTarget == SqlCmdTarget.File)
            state.ErrorWriter!.WriteLine(line);
        else
            receive(new BatchEvent.SqlCmdOutput(line, IsError: true));
    }
}

/// <summary>Runs a SQLCMD script whose batches include <c>:connect</c> (P2-008 §7.3, §7.6).</summary>
public static class SqlCmdConnections
{
    /// <summary>Runs <paramref name="batches"/> in segments: batches before the first
    /// <c>:connect</c> run on <paramref name="current"/>; each <c>:connect</c> opens a session with
    /// <paramref name="open"/> for the batches after it, which is disposed when its segment ends.
    /// Database changes on other servers are not reported. The result describes
    /// <paramref name="current"/> with the run's worst outcome.</summary>
    public static async Task<BatchResult> RunAsync(IQuerySession current, IReadOnlyList<ScriptBatch> batches,
        Func<SqlCmdConnect, CancellationToken, Task<IQuerySession>> open,
        Func<IQuerySession, IReadOnlyList<ScriptBatch>, Action<BatchEvent>, Task<BatchResult>> runOn,
        Action<BatchEvent> receive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(batches);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(runOn);
        ArgumentNullException.ThrowIfNull(receive);
        var outcome = BatchOutcome.Succeeded;
        BatchResult? own = null;
        var state = batches.FirstOrDefault()?.SqlCmdRun;
        SqlCmdConnect? connect = null;
        var start = 0;
        while (start < batches.Count)
        {
            var end = start + 1;
            while (end < batches.Count && !batches[end].SqlCmdActions.OfType<SqlCmdConnect>().Any())
                end++;
            connect = batches[start].SqlCmdActions.OfType<SqlCmdConnect>().LastOrDefault() ?? connect;
            var segment = batches.Skip(start).Take(end - start).ToList();
            BatchResult result;
            if (connect is null)
            {
                result = own = await runOn(current, segment, receive).ConfigureAwait(false);
            }
            else
            {
                IQuerySession other;
                try
                {
                    other = await open(connect, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception error) when (error is System.Data.Common.DbException or InvalidOperationException
                    or IOException or ArgumentException or TimeoutException)
                {
                    receive(new BatchEvent.SqlCmdNotice(SqlCmdNoticeKind.ConnectFailed, connect.Server + "\n" + error.Message));
                    if (state is not null)
                        state.Stopped = true;
                    return Combine(BatchOutcome.Failed);
                }
                await using (other.ConfigureAwait(false))
                {
                    receive(new BatchEvent.SqlCmdNotice(SqlCmdNoticeKind.Connected, other.Server));
                    result = await runOn(other, segment, item =>
                    {
                        if (item is not (BatchEvent.DatabaseChanged or BatchEvent.DatabaseUnknown))
                            receive(item);
                    }).ConfigureAwait(false);
                }
            }
            outcome = Worse(outcome, result.Outcome);
            if (state is { Stopped: true } || result.Outcome is BatchOutcome.Canceled or BatchOutcome.ConnectionLost ||
                (connect is null && !result.CanReuseConnection))
                break;
            start = end;
        }
        return Combine(outcome);

        BatchResult Combine(BatchOutcome final) => own is { } mine
            ? mine with { Outcome = Worse(mine.Outcome, final) }
            : new BatchResult(final, true);
    }

    private static BatchOutcome Worse(BatchOutcome current, BatchOutcome next) =>
        Rank(next) > Rank(current) ? next : current;

    private static int Rank(BatchOutcome outcome) => outcome switch
    {
        BatchOutcome.Succeeded => 0,
        BatchOutcome.Failed => 1,
        BatchOutcome.TimedOut => 2,
        BatchOutcome.Canceled => 3,
        _ => 4
    };
}
