using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Runs a split script batch by batch on one session (QE-003 §7).</summary>
public static class BatchScriptRunner
{
    /// <summary>Runs <paramref name="batches"/> in order and repeats each <c>GO n</c> batch.
    /// Diagnostic lines are rewritten to editor lines, counting from
    /// <paramref name="firstLine"/>, the editor line on which the split text starts. A failed
    /// batch does not stop later batches; cancellation or a session that cannot be reused does.
    /// A batch that is canceled before it reports a result leaves the session's state unverified,
    /// so the run is then reported as not reusable. Returns the most severe batch outcome and whether the session can be reused. When it cannot,
    /// the result also carries the database the run last confirmed in any batch, or that it is
    /// unknown, so a caller that discards queued events still restores it (QE-003 §7).</summary>
    public static Task<BatchResult> RunAsync(IQuerySession session, IReadOnlyList<ScriptBatch> batches,
        Action<BatchEvent> receive, int firstLine = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        return RunAsync(session.ExecuteAsync, batches, receive, firstLine, repeatBatches: true, cancellationToken);
    }

    internal static async Task<BatchResult> RunAsync(
        Func<string, Action<BatchEvent>, CancellationToken, Task<BatchResult>> runBatch,
        IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive, int firstLine,
        bool repeatBatches, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batches);
        ArgumentNullException.ThrowIfNull(receive);
        var outcome = BatchOutcome.Succeeded;
        BatchResult? last = null;
        // The run's most recent database state, tracked here rather than through the caller's
        // event queue: a reusable batch reports its change only as an event, and a later batch that
        // starts on a closed connection reports no database.
        string? confirmedDatabase = null;
        bool databaseUnknown = false;
        foreach (var batch in batches)
        {
            var sqlCmd = batch.SqlCmdRun;
            if (sqlCmd is { Stopped: true })
                return Final(outcome, true);
            if (batch.ScriptIssues.Count > 0)
            {
                // P2-008 §7: scripting issues come before the batch; one that stops the run keeps
                // this batch and every later one from being sent.
                foreach (var issue in batch.ScriptIssues)
                    receive(new BatchEvent.ScriptIssue(issue.Kind, issue.Argument, issue.Line + firstLine));
                if (batch.ScriptIssues.Any(issue => issue.StopsRun))
                    return Final(Worse(outcome, BatchOutcome.Failed), true);
            }
            var exitAfterBatch = false;
            if (sqlCmd is not null && batch.SqlCmdActions.Count > 0)
            {
                // P2-008 §7.3: commands act when the run reaches them, before their batch is sent.
                var action = await SqlCmdActions.RunAsync(sqlCmd, batch.SqlCmdActions, receive, cancellationToken)
                    .ConfigureAwait(false);
                if (action == SqlCmdActionOutcome.Failed)
                {
                    sqlCmd.Stopped = true;
                    return Final(Worse(outcome, BatchOutcome.Failed), true);
                }
                if (action == SqlCmdActionOutcome.Exit)
                {
                    sqlCmd.Stopped = true;
                    return Final(outcome, true);
                }
                exitAfterBatch = action == SqlCmdActionOutcome.ExitAfterBatch;
            }
            if (string.IsNullOrWhiteSpace(batch.Text))
            {
                if (exitAfterBatch)
                {
                    sqlCmd!.Stopped = true;
                    return Final(outcome, true);
                }
                continue;
            }
            var deliver = sqlCmd is null ? receive : SqlCmdActions.Redirecting(sqlCmd, receive);
            int repeatCount = repeatBatches ? batch.RepeatCount : 1;
            if (repeatCount > 1)
                receive(new BatchEvent.LoopStart(repeatCount));
            for (int run = 0; run < repeatCount; run++)
            {
                if (cancellationToken.IsCancellationRequested)
                    return Final(Worse(outcome, BatchOutcome.Canceled), true);
                BatchResult result;
                try
                {
                    result = await runBatch(batch.Text, item =>
                    {
                        Track(item);
                        deliver(item switch
                        {
                            BatchEvent.Diagnostic { Procedure: null or "", Line: > 0 } message => message with { Line = batch.EditorLine(message.Line, firstLine) },
                            _ => item
                        });
                    }, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // Cancel reached the batch before it ran, for example while the session waited
                    // for its command lock; the executor reports cancellation once a batch runs.
                    // Nothing of this batch was sent, so the database state tracked so far still holds.
                    return Final(Worse(outcome, BatchOutcome.Canceled), false);
                }
                outcome = Worse(outcome, result.Outcome);
                last = result;
                if (result.DatabaseUnknown)
                    (confirmedDatabase, databaseUnknown) = (null, true);
                else if (!string.IsNullOrEmpty(result.Database))
                    (confirmedDatabase, databaseUnknown) = (result.Database, false);
                if (result.Outcome is BatchOutcome.Canceled or BatchOutcome.ConnectionLost || !result.CanReuseConnection)
                    return Final(outcome, result.CanReuseConnection);
                sqlCmd?.Flush();
                if (sqlCmd is { ExitOnError: true } && result.Outcome != BatchOutcome.Succeeded)
                {
                    // P2-008 §7.3: `:on error exit` stops at the first failing batch.
                    sqlCmd.Stopped = true;
                    receive(new BatchEvent.SqlCmdNotice(SqlCmdNoticeKind.StoppedOnError, string.Empty));
                    return Final(outcome, true);
                }
            }
            if (exitAfterBatch)
            {
                sqlCmd!.Stopped = true;
                return Final(outcome, true);
            }
            if (repeatCount > 1)
                receive(new BatchEvent.LoopEnd(repeatCount));
        }
        return Final(outcome, true);

        void Track(BatchEvent item)
        {
            if (item is BatchEvent.DatabaseChanged changed)
                (confirmedDatabase, databaseUnknown) = (changed.Database, false);
            else if (item is BatchEvent.DatabaseUnknown)
                (confirmedDatabase, databaseUnknown) = (null, true);
        }

        BatchResult Final(BatchOutcome final, bool canReuse) => canReuse
            ? new(final, canReuse, last?.Database, last?.DatabaseUnknown == true)
            : new(final, canReuse, databaseUnknown ? null : confirmedDatabase, databaseUnknown);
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
