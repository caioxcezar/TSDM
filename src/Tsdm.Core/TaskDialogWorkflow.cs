namespace Tsdm.Core;

public sealed record TaskDialogConnection(string Server, string Login, string Version, string Edition,
    int Spid, string Authentication, string? Encryption, string Collation);

public sealed record TaskDialogSession<TSession>(TSession Connection, TaskDialogConnection Facts, bool CanAlter)
    where TSession : IAsyncDisposable;

public sealed record TaskDialogValidation(int PageIndex, string Message);

/// <summary>Output destination for a task dialog's Script command (DLG-002 §6).</summary>
public enum TaskDialogScriptTarget
{
    NewQueryWindow,
    File,
    Clipboard
}

/// <summary>Outcome of generating T-SQL for a task dialog's pending changes (DLG-002 §7.4).</summary>
public sealed record TaskDialogScriptResult(bool HasAction, string Sql)
{
    public static readonly TaskDialogScriptResult None = new(false, string.Empty);

    public static TaskDialogScriptResult FromSql(string? sql) =>
        string.IsNullOrWhiteSpace(sql) ? None : new TaskDialogScriptResult(true, sql);
}

/// <summary>Builds a safe default .sql filename from a task dialog title.</summary>
public static class TaskDialogScriptFileName
{
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    public static string Suggest(string? dialogTitle)
    {
        if (string.IsNullOrWhiteSpace(dialogTitle))
            return "script.sql";

        var sanitized = new string(dialogTitle.Trim().Select(c =>
            c == '/' || c == '\\' || Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c).ToArray()).Trim();
        if (string.IsNullOrEmpty(sanitized))
            return "script.sql";

        return sanitized.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)
            ? sanitized
            : sanitized + ".sql";
    }
}

/// <summary>Tracks per-property dirty state across task dialog pages (DLG-002 §7.3).</summary>
public sealed class TaskDialogChangeTracker
{
    private readonly Dictionary<string, object?> _initial = new(StringComparer.Ordinal);
    private readonly HashSet<string> _changed = new(StringComparer.Ordinal);

    public bool HasChanges => _changed.Count > 0;

    public IReadOnlyCollection<string> ChangedKeys => _changed;

    public event EventHandler? Changed;

    public void SetInitial(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        _initial[key] = value;
        if (_changed.Remove(key))
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetValue(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var hasBaseline = _initial.TryGetValue(key, out var baseline);
        var isDirty = hasBaseline ? !Equals(baseline, value) : value is not null;
        var updated = isDirty ? _changed.Add(key) : _changed.Remove(key);
        if (updated)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public void MarkChanged(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (_changed.Add(key))
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ClearChange(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (_changed.Remove(key))
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool IsChanged(string key) => _changed.Contains(key);

    public void Reset()
    {
        var hadChanges = _changed.Count > 0;
        _initial.Clear();
        _changed.Clear();
        if (hadChanges)
            Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Coordinates a task's validation, scripting and apply callbacks on its dedicated connection.</summary>
public sealed class TaskDialogWorkflow<TSession>(
    Func<CancellationToken, Task<TaskDialogSession<TSession>>> open,
    Func<TSession, IProgress<int>, CancellationToken, Task> apply,
    Func<bool> hasChanges,
    Action? refresh = null,
    Func<TSession, CancellationToken, Task<string?>>? script = null) where TSession : IAsyncDisposable
{
    public TaskDialogWorkflow(
        Func<CancellationToken, Task<TaskDialogSession<TSession>>> open,
        Func<TSession, IProgress<int>, CancellationToken, Task> apply,
        TaskDialogChangeTracker changes,
        Action? refresh = null,
        Func<TSession, CancellationToken, Task<string?>>? script = null)
        : this(open, apply, () => changes.HasChanges, refresh, script)
    {
    }

    public bool HasChanges => hasChanges();

    public bool CanScript => script is not null;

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

    public async Task<TaskDialogScriptResult> GenerateScriptAsync(TaskDialogSession<TSession> session,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (script is null)
            throw new InvalidOperationException("This task dialog does not support scripting.");
        if (!HasChanges)
            return TaskDialogScriptResult.None;

        var sql = await script(session.Connection, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return TaskDialogScriptResult.FromSql(sql);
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
