namespace Tsdm.Core;

public enum SaveChangesDecision
{
    Cancel,
    Save,
    Discard
}

/// <summary>Snapshot of an open document's close requirements for coordinated shell exit.</summary>
public sealed record CloseDocumentEntry(
    string DisplayName,
    bool RequiresSavePrompt,
    bool IsExecuting,
    bool ShouldCheckOpenTransactions,
    Func<Task<bool>>? SaveAsync = null,
    Func<Task<bool>>? ConfirmCancelExecutionAsync = null,
    Func<Task<bool>>? ResolveOpenTransactionsAsync = null);

/// <summary>Coordinates combined save prompts, running-query cancellation prompts and
/// open-transaction checks during application exit (SH-001 §7 Closing, QE-001 §7 Closing).</summary>
public static class ShellCloseCoordinator
{
    public static bool NeedsConfirmation(IReadOnlyList<CloseDocumentEntry> documents) =>
        documents.Any(entry => entry.RequiresSavePrompt || entry.IsExecuting || entry.ShouldCheckOpenTransactions);

    public static async Task<bool> ConfirmCloseAsync(
        IReadOnlyList<CloseDocumentEntry> documents,
        Func<IReadOnlyList<string>, Task<SaveChangesDecision>> promptSaveChanges)
    {
        var modified = documents.Where(entry => entry.RequiresSavePrompt).ToArray();
        if (modified.Length > 0)
        {
            var decision = await promptSaveChanges([.. modified.Select(entry => entry.DisplayName)]);
            if (decision == SaveChangesDecision.Cancel)
                return false;

            if (decision == SaveChangesDecision.Save)
            {
                foreach (var entry in modified)
                {
                    if (entry.SaveAsync != null && !await entry.SaveAsync())
                        return false;
                }
            }
        }

        foreach (var entry in documents)
        {
            if (entry.IsExecuting && entry.ConfirmCancelExecutionAsync != null &&
                !await entry.ConfirmCancelExecutionAsync())
                return false;
        }

        foreach (var entry in documents)
        {
            if (entry.ShouldCheckOpenTransactions && entry.ResolveOpenTransactionsAsync != null &&
                !await entry.ResolveOpenTransactionsAsync())
                return false;
        }

        return true;
    }
}
