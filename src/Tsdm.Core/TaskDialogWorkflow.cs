namespace Tsdm.Core;

public sealed record TaskDialogConnection(string Server, string Login, string Version, string Edition,
    int Spid, string Authentication, string? Encryption, string Collation);

public sealed record TaskDialogSession<TSession>(TSession Connection, TaskDialogConnection Facts, bool CanAlter)
    where TSession : IAsyncDisposable;

public sealed record TaskDialogValidation(int PageIndex, string Message);

/// <summary>Coordinates a task's validation and apply callbacks on its dedicated connection.</summary>
public sealed class TaskDialogWorkflow<TSession>(
    Func<CancellationToken, Task<TaskDialogSession<TSession>>> open,
    Func<TSession, IProgress<int>, CancellationToken, Task> apply,
    Func<bool> hasChanges,
    Action? refresh = null) where TSession : IAsyncDisposable
{
    public bool HasChanges => hasChanges();

    public Task<TaskDialogSession<TSession>> OpenAsync(CancellationToken cancellationToken) => open(cancellationToken);

    public TaskDialogValidation? Validate(IEnumerable<Func<string?>> validators)
    {
        var index = 0;
        foreach (var validate in validators)
        {
            if (validate() is { } message)
                return new TaskDialogValidation(index, message);
            index++;
        }
        return null;
    }

    public async Task ApplyAsync(TaskDialogSession<TSession> session, IProgress<int> progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!session.CanAlter || !HasChanges)
            return;

        await apply(session.Connection, progress, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        refresh?.Invoke();
    }
}
