using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Runs a split script batch by batch on one session (QE-003 §7).</summary>
public static class BatchScriptRunner
{
    /// <summary>Runs <paramref name="batches"/> in order and repeats each <c>GO n</c> batch.
    /// Diagnostic lines are rewritten to editor lines, counting from
    /// <paramref name="firstLine"/>, the editor line on which the split text starts. A failed
    /// batch does not stop later batches; cancellation or a session that cannot be reused does.
    /// Returns the most severe batch outcome and whether the session can be reused.</summary>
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
        foreach (var batch in batches)
        {
            int repeatCount = repeatBatches ? batch.RepeatCount : 1;
            if (repeatCount > 1)
                receive(new BatchEvent.LoopStart(repeatCount));
            for (int run = 0; run < repeatCount; run++)
            {
                if (cancellationToken.IsCancellationRequested)
                    return new BatchResult(Worse(outcome, BatchOutcome.Canceled), true);
                var result = await runBatch(batch.Text, item => receive(item switch
                {
                    BatchEvent.Diagnostic { Procedure: null or "", Line: > 0 } message => message with { Line = batch.EditorLine(message.Line, firstLine) },
                    _ => item
                }), cancellationToken).ConfigureAwait(false);
                outcome = Worse(outcome, result.Outcome);
                if (result.Outcome is BatchOutcome.Canceled or BatchOutcome.ConnectionLost || !result.CanReuseConnection)
                    return new BatchResult(outcome, result.CanReuseConnection);
            }
            if (repeatCount > 1)
                receive(new BatchEvent.LoopEnd(repeatCount));
        }
        return new BatchResult(outcome, true);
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
