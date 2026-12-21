using System.Collections.ObjectModel;

namespace Tsdm.Core;

public enum ShellStatusKind
{
    Ready,
    IncrementalSearch,
    ItemsSaved,
    ScriptingObject,
    ScriptCopied,
    SavingGridResults,
    FormatSqlSyntaxErrors,
    FindNotFound,
    FindWrapped,
    FindReplaced,
    FindInvalidPattern,
    FindInFilesStatus
}

/// <summary>Structured application state text (SH-005 §7). Formatting into localized text
/// happens in the UI layer.</summary>
public readonly record struct ShellStatusMessage(
    ShellStatusKind Kind,
    string? SearchText = null,
    bool NotFound = false,
    bool Reverse = false,
    int Count = 0)
{
    public static readonly ShellStatusMessage Ready = new(ShellStatusKind.Ready);
}

/// <summary>Owns the application status bar state text (SH-005 §7). Background work keeps the
/// text at <c>Ready</c> unless it reports an explicit operation state. Chord messages come
/// from <see cref="KeyBindingEngine.Status"/> and take precedence over this message.</summary>
public sealed class ShellStatus : IDisposable
{
    /// <summary>How long <c>Item(s) Saved</c> stays before reverting to <c>Ready</c>
    /// (SH-005 §7, OQ-005).</summary>
    public static readonly TimeSpan SavedMessageDuration = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time;
    private ITimer? _revert;

    public ShellStatus(TimeProvider? time = null) => _time = time ?? TimeProvider.System;

    public ShellStatusMessage Message { get; private set; } = ShellStatusMessage.Ready;

    public event EventHandler? Changed;

    /// <summary>Shows <c>Incremental Search: text</c> (or reverse), with <c>(not found)</c> on a miss.</summary>
    public void ShowIncrementalSearch(string text, bool found, bool reverse = false) =>
        Set(new ShellStatusMessage(ShellStatusKind.IncrementalSearch, text ?? string.Empty, !found, reverse));

    /// <summary>Returns to <c>Ready</c> when incremental search ends.</summary>
    public void EndIncrementalSearch()
    {
        if (Message.Kind == ShellStatusKind.IncrementalSearch)
            Set(ShellStatusMessage.Ready);
    }

    /// <summary>Shows <c>Item(s) Saved</c> for <see cref="SavedMessageDuration"/>.</summary>
    public void ShowItemsSaved()
    {
        Set(new ShellStatusMessage(ShellStatusKind.ItemsSaved));
        _revert = _time.CreateTimer(_ => RevertSaved(), null, SavedMessageDuration, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Shows <c>Scripting &lt;object&gt;...</c> while Script As runs in the background (OE-006 §7.1).</summary>
    public void ShowScriptingObject(string objectName) =>
        Set(new ShellStatusMessage(ShellStatusKind.ScriptingObject, objectName ?? string.Empty));

    /// <summary>Shows <c>Script copied to clipboard</c> for <see cref="SavedMessageDuration"/> (OE-006 §6 †).</summary>
    public void ShowScriptCopied()
    {
        Set(new ShellStatusMessage(ShellStatusKind.ScriptCopied));
        _revert = _time.CreateTimer(_ => RevertTransient(), null, SavedMessageDuration, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Shows <c>Format SQL: the script contains syntax errors</c> for
    /// <see cref="SavedMessageDuration"/> when Format SQL leaves the text unchanged (P2-018 §7.2 †).</summary>
    public void ShowFormatSqlSyntaxErrors()
    {
        Set(new ShellStatusMessage(ShellStatusKind.FormatSqlSyntaxErrors));
        _revert = _time.CreateTimer(_ => RevertTransient(), null, SavedMessageDuration, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Shows that Quick Find found no match for <paramref name="text"/> (P2-006 §7.3 †).</summary>
    public void ShowFindNotFound(string text) =>
        ShowTransient(new ShellStatusMessage(ShellStatusKind.FindNotFound, text ?? string.Empty));

    /// <summary>Shows <c>Find reached the starting point of the search.</c> when Quick Find wraps (P2-006 §7.2 †).</summary>
    public void ShowFindWrapped() => ShowTransient(new ShellStatusMessage(ShellStatusKind.FindWrapped));

    /// <summary>Shows <c>&lt;n&gt; occurrence(s) replaced.</c> after Replace All (P2-006 §7.4).</summary>
    public void ShowFindReplaced(int count) =>
        ShowTransient(new ShellStatusMessage(ShellStatusKind.FindReplaced, Count: count));

    /// <summary>Shows that Find what is not a valid pattern; <paramref name="error"/> is the parser's reason (P2-006 §7.7 †).</summary>
    public void ShowFindInvalidPattern(string error) =>
        ShowTransient(new ShellStatusMessage(ShellStatusKind.FindInvalidPattern, error ?? string.Empty));

    /// <summary>Shows a Find in Files or Replace in Files summary/status message (P2-006 §7.6).</summary>
    public void ShowFindInFilesStatus(string text) =>
        ShowTransient(new ShellStatusMessage(ShellStatusKind.FindInFilesStatus, text ?? string.Empty));

    /// <summary>Clears a Quick Find message, for example when the next search succeeds without wrapping.</summary>
    public void EndFind()
    {
        if (Message.Kind is ShellStatusKind.FindNotFound or ShellStatusKind.FindWrapped or ShellStatusKind.FindReplaced
            or ShellStatusKind.FindInvalidPattern or ShellStatusKind.FindInFilesStatus)
            Set(ShellStatusMessage.Ready);
    }

    public void Reset() => Set(ShellStatusMessage.Ready);

    public void ShowSavingGridResults() => Set(new ShellStatusMessage(ShellStatusKind.SavingGridResults));

    public void EndSavingGridResults()
    {
        if (Message.Kind == ShellStatusKind.SavingGridResults)
            Reset();
    }

    public void Dispose() => CancelRevert();

    private void RevertSaved()
    {
        if (Message.Kind == ShellStatusKind.ItemsSaved)
            Set(ShellStatusMessage.Ready);
    }

    private void RevertTransient()
    {
        if (Message.Kind is ShellStatusKind.ScriptCopied or ShellStatusKind.FormatSqlSyntaxErrors
            or ShellStatusKind.FindNotFound or ShellStatusKind.FindWrapped or ShellStatusKind.FindReplaced
            or ShellStatusKind.FindInvalidPattern)
            Set(ShellStatusMessage.Ready);
    }

    private void ShowTransient(ShellStatusMessage message)
    {
        Set(message);
        _revert = _time.CreateTimer(_ => RevertTransient(), null, SavedMessageDuration, Timeout.InfiniteTimeSpan);
    }

    private void Set(ShellStatusMessage message)
    {
        CancelRevert();
        if (Message == message)
            return;
        Message = message;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void CancelRevert()
    {
        _revert?.Dispose();
        _revert = null;
    }
}

/// <summary>An in-app background event shown in the status bar notification panel (SH-005 §5).</summary>
public sealed record AppNotification(DateTimeOffset Time, string Title, string Message);

/// <summary>Notifications listed behind the status bar bell, newest first, with an unread badge
/// count (SH-005 §5, §7 rule 3).</summary>
public sealed class NotificationCenter
{
    private readonly TimeProvider _time;
    private readonly ObservableCollection<AppNotification> _items = [];

    public NotificationCenter(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        Items = new ReadOnlyObservableCollection<AppNotification>(_items);
    }

    public ReadOnlyObservableCollection<AppNotification> Items { get; }

    public int UnreadCount { get; private set; }

    public event EventHandler? Changed;

    public AppNotification Add(string title, string message)
    {
        var notification = new AppNotification(_time.GetLocalNow(), title, message);
        _items.Insert(0, notification);
        UnreadCount++;
        Changed?.Invoke(this, EventArgs.Empty);
        return notification;
    }

    /// <summary>Adds a notification only when the window that owns the finished task is not
    /// focused (SH-005 §7 rule 3). Returns whether one was added.</summary>
    public bool AddIfUnfocused(bool ownerFocused, string title, string message)
    {
        if (ownerFocused)
            return false;
        Add(title, message);
        return true;
    }

    public void MarkAllRead()
    {
        if (UnreadCount == 0)
            return;
        UnreadCount = 0;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ClearAll()
    {
        if (_items.Count == 0 && UnreadCount == 0)
            return;
        _items.Clear();
        UnreadCount = 0;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
