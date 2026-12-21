using System.Text;

namespace Tsdm.Core;

/// <summary>Modifier keys for a <see cref="KeyStroke"/> (SH-007).</summary>
[Flags]
public enum KeyModifier
{
    None = 0,
    Control = 1 << 0,
    Shift = 1 << 1,
    Alt = 1 << 2,
    Meta = 1 << 3
}

/// <summary>Well-known key-binding scopes ordered from focused control to document to global
/// (SH-007 §7 rule 3, DLG-010 Keyboard).</summary>
public static class KeyBindingScopes
{
    public const string Global = "Global";
    public const string Document = "Document";
    public const string QueryEditor = "QueryEditor";
    public const string TextEditor = "TextEditor";
    public const string ResultsGrid = "ResultsGrid";
    public const string ObjectExplorer = "ObjectExplorer";
    public const string ObjectExplorerDetails = "ObjectExplorerDetails";
    public const string Report = "Report";
}

/// <summary>A single keystroke (key plus modifiers) independent of UI toolkit types.</summary>
public readonly record struct KeyStroke
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Esc"] = "Escape",
        ["Escape"] = "Escape",
        ["Del"] = "Delete",
        ["Delete"] = "Delete",
        ["Ins"] = "Insert",
        ["Insert"] = "Insert",
        ["Back"] = "Back",
        ["Backspace"] = "Back",
        ["Bkspce"] = "Back",
        ["Return"] = "Enter",
        ["Enter"] = "Enter",
        ["Tab"] = "Tab",
        ["Space"] = "Space",
        ["Home"] = "Home",
        ["End"] = "End",
        ["PgUp"] = "PageUp",
        ["PageUp"] = "PageUp",
        ["Prior"] = "PageUp",
        ["PgDn"] = "PageDown",
        ["PageDown"] = "PageDown",
        ["Next"] = "PageDown",
        ["Left"] = "Left",
        ["Right"] = "Right",
        ["Up"] = "Up",
        ["Down"] = "Down",
        ["Break"] = "Pause",
        ["Pause"] = "Pause",
        ["Menu"] = "Apps",
        ["Apps"] = "Apps",
        ["["] = "OemOpenBrackets",
        ["OemOpenBrackets"] = "OemOpenBrackets",
        ["Oem4"] = "OemOpenBrackets",
        ["]"] = "OemCloseBrackets",
        ["OemCloseBrackets"] = "OemCloseBrackets",
        ["Oem6"] = "OemCloseBrackets",
        ["\\"] = "OemBackslash",
        ["OemBackslash"] = "OemBackslash",
        ["OemPipe"] = "OemBackslash",
        ["Oem5"] = "OemBackslash",
        ["/"] = "OemQuestion",
        ["OemQuestion"] = "OemQuestion",
        ["Oem2"] = "OemQuestion",
        ["-"] = "OemMinus",
        ["OemMinus"] = "OemMinus",
        ["="] = "OemPlus",
        ["OemPlus"] = "OemPlus",
        [","] = "OemComma",
        ["OemComma"] = "OemComma",
        ["."] = "OemPeriod",
        ["OemPeriod"] = "OemPeriod",
        [";"] = "OemSemicolon",
        ["OemSemicolon"] = "OemSemicolon",
        ["Oem1"] = "OemSemicolon",
        ["`"] = "OemTilde",
        ["OemTilde"] = "OemTilde",
        ["Oem3"] = "OemTilde",
        ["+"] = "Add",
        ["Add"] = "Add",
        ["Subtract"] = "Subtract",
        ["*"] = "Multiply",
        ["Multiply"] = "Multiply"
    };

    private static readonly Dictionary<string, string> DisplayNames = new(StringComparer.Ordinal)
    {
        ["Escape"] = "Esc",
        ["Delete"] = "Del",
        ["Back"] = "Backspace",
        ["Apps"] = "Menu",
        ["OemOpenBrackets"] = "[",
        ["OemCloseBrackets"] = "]",
        ["OemBackslash"] = "\\",
        ["OemQuestion"] = "/",
        ["OemMinus"] = "-",
        ["OemPlus"] = "=",
        ["OemComma"] = ",",
        ["OemPeriod"] = ".",
        ["OemSemicolon"] = ";",
        ["OemTilde"] = "`",
        ["Add"] = "+",
        ["Subtract"] = "-",
        ["Multiply"] = "*"
    };

    public static readonly KeyStroke Escape = new("Escape");

    public KeyStroke(string key, KeyModifier modifiers = KeyModifier.None)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = CanonicalizeKey(key);
        Modifiers = modifiers;
    }

    public string Key { get; }

    public KeyModifier Modifiers { get; }

    public static KeyStroke Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var remaining = text.AsSpan().Trim();
        var modifiers = KeyModifier.None;
        while (true)
        {
            if (TryConsumePrefix(ref remaining, "Ctrl+"))
                modifiers |= KeyModifier.Control;
            else if (TryConsumePrefix(ref remaining, "Control+"))
                modifiers |= KeyModifier.Control;
            else if (TryConsumePrefix(ref remaining, "Shift+"))
                modifiers |= KeyModifier.Shift;
            else if (TryConsumePrefix(ref remaining, "Alt+"))
                modifiers |= KeyModifier.Alt;
            else if (TryConsumePrefix(ref remaining, "Meta+"))
                modifiers |= KeyModifier.Meta;
            else if (TryConsumePrefix(ref remaining, "Win+"))
                modifiers |= KeyModifier.Meta;
            else
                break;
        }

        var key = remaining.Trim().ToString();
        if (key.Length == 0)
            throw new FormatException($"Invalid keystroke '{text}'.");
        return new KeyStroke(key, modifiers);
    }

    /// <summary>Formats the keystroke in SH-007 / SH-005 canonical form (e.g. <c>Ctrl+Shift+U</c>).</summary>
    public string Format()
    {
        var builder = new StringBuilder();
        if (Modifiers.HasFlag(KeyModifier.Control))
            builder.Append("Ctrl+");
        if (Modifiers.HasFlag(KeyModifier.Shift))
            builder.Append("Shift+");
        if (Modifiers.HasFlag(KeyModifier.Alt))
            builder.Append("Alt+");
        if (Modifiers.HasFlag(KeyModifier.Meta))
            builder.Append("Meta+");

        if (Key.Length == 2 && Key[0] == 'D' && char.IsAsciiDigit(Key[1]))
            builder.Append(Key[1]);
        else if (DisplayNames.TryGetValue(Key, out var display))
            builder.Append(display);
        else
            builder.Append(Key);
        return builder.ToString();
    }

    public override string ToString() => Format();

    private static bool TryConsumePrefix(ref ReadOnlySpan<char> span, string prefix)
    {
        if (span.Length > prefix.Length && span.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            span = span[prefix.Length..].TrimStart();
            return true;
        }
        return false;
    }

    private static string CanonicalizeKey(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length == 1)
        {
            var ch = trimmed[0];
            if (char.IsAsciiLetter(ch))
                return char.ToUpperInvariant(ch).ToString();
            if (char.IsAsciiDigit(ch))
                return "D" + ch;
        }

        if (trimmed.Length == 2 && (trimmed[0] is 'd' or 'D') && char.IsAsciiDigit(trimmed[1]))
            return "D" + trimmed[1];

        if (trimmed.Length is 2 or 3 && (trimmed[0] is 'f' or 'F') && int.TryParse(trimmed[1..], out var fn) && fn is >= 1 and <= 24)
            return "F" + fn;

        if (Aliases.TryGetValue(trimmed, out var canonical))
            return canonical;

        return trimmed;
    }
}

/// <summary>A single keystroke or two-step chord (e.g. <c>F5</c> or <c>Ctrl+K, Ctrl+C</c>).</summary>
public readonly record struct KeyChord(KeyStroke First, KeyStroke? Second = null)
{
    public bool IsTwoStep => Second.HasValue;

    public static KeyChord Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var trimmed = text.Trim();
        var separator = FindChordSeparator(trimmed);
        if (separator < 0)
            return new KeyChord(KeyStroke.Parse(trimmed));

        var first = trimmed[..separator].Trim();
        var second = trimmed[(separator + 1)..].Trim();
        if (first.Length == 0 || second.Length == 0 || FindChordSeparator(second) >= 0)
            throw new FormatException($"Invalid key chord '{text}'.");
        return new KeyChord(KeyStroke.Parse(first), KeyStroke.Parse(second));
    }

    public string Format() => Second is { } second
        ? $"{First.Format()}, {second.Format()}"
        : First.Format();

    public override string ToString() => Format();

    private static int FindChordSeparator(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == ',' && i > 0 && text[i - 1] != '+')
                return i;
        }
        return -1;
    }
}

/// <summary>One binding from a <see cref="KeyChord"/> in a named scope to a <see cref="CommandRegistry"/>
/// command name.</summary>
public sealed record KeyBindingEntry(
    string Command,
    KeyChord Chord,
    string Scope = KeyBindingScopes.Global,
    bool OptionalSecondControl = true)
{
    internal bool MatchesSingle(KeyStroke stroke) => !Chord.IsTwoStep && Chord.First == stroke;

    internal bool MatchesChordExact(KeyStroke first, KeyStroke second) =>
        Chord.Second is { } target && Chord.First == first && target == second;

    internal bool MatchesChordOptionalControl(KeyStroke first, KeyStroke second) =>
        OptionalSecondControl &&
        Chord.Second is { } target &&
        Chord.First == first &&
        first.Modifiers.HasFlag(KeyModifier.Control) &&
        string.Equals(target.Key, second.Key, StringComparison.Ordinal) &&
        (second.Modifiers ^ KeyModifier.Control) == target.Modifiers;
}

/// <summary>Mutable key-binding table for the Default scheme (SH-007 §7).</summary>
public sealed class KeyBindingMap
{
    public const string DefaultScheme = "Default";

    private static readonly HashSet<string> NonRebindableCommands = new(StringComparer.Ordinal)
    {
        // SH-007 §7.1: Presenter mode toggle is not rebindable.
        "PresenterMode"
    };

    private readonly List<KeyBindingEntry> _entries = [];

    public string SchemeName => DefaultScheme;

    public IReadOnlyList<KeyBindingEntry> Entries => _entries;

    /// <summary>Raised whenever bindings are added, removed or reset.</summary>
    public event EventHandler? Changed;

    public static bool IsRebindable(string command) =>
        !string.IsNullOrWhiteSpace(command) && !NonRebindableCommands.Contains(command);

    public void Add(string command, KeyChord chord, string scope = KeyBindingScopes.Global,
        bool optionalSecondControl = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        _entries.Add(new KeyBindingEntry(command, chord, scope, optionalSecondControl));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Add(string command, string chord, string scope = KeyBindingScopes.Global,
        bool optionalSecondControl = true) =>
        Add(command, KeyChord.Parse(chord), scope, optionalSecondControl);

    /// <summary>Assigns <paramref name="chord"/> in <paramref name="scope"/> to <paramref name="command"/>,
    /// placing it first so menus and tooltips display the newly assigned binding (SH-007 §7 rule 7).</summary>
    public bool Assign(string command, KeyChord chord, string scope = KeyBindingScopes.Global,
        bool replaceConflicts = true, bool optionalSecondControl = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        if (!IsRebindable(command))
            return false;

        if (replaceConflicts)
        {
            var conflictingNonRebindable = _entries.Any(entry =>
                entry.Chord == chord &&
                string.Equals(entry.Scope, scope, StringComparison.Ordinal) &&
                !string.Equals(entry.Command, command, StringComparison.Ordinal) &&
                !IsRebindable(entry.Command));
            if (conflictingNonRebindable)
                return false;

            _entries.RemoveAll(entry =>
                entry.Chord == chord &&
                string.Equals(entry.Scope, scope, StringComparison.Ordinal) &&
                !string.Equals(entry.Command, command, StringComparison.Ordinal));
        }

        _entries.RemoveAll(entry =>
            string.Equals(entry.Command, command, StringComparison.Ordinal) &&
            entry.Chord == chord &&
            string.Equals(entry.Scope, scope, StringComparison.Ordinal));

        _entries.Insert(0, new KeyBindingEntry(command, chord, scope, optionalSecondControl));
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Remove(string command, KeyChord chord, string scope)
    {
        if (!IsRebindable(command))
            return false;
        var removed = _entries.RemoveAll(entry =>
            string.Equals(entry.Command, command, StringComparison.Ordinal) &&
            entry.Chord == chord &&
            string.Equals(entry.Scope, scope, StringComparison.Ordinal)) > 0;
        if (removed)
            Changed?.Invoke(this, EventArgs.Empty);
        return removed;
    }

    public void Clear()
    {
        if (_entries.Count == 0)
            return;
        _entries.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Reset(IEnumerable<KeyBindingEntry> defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        _entries.Clear();
        _entries.AddRange(defaults);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ResetToDefaults() => Reset(DefaultKeyBindings.Entries);

    public IReadOnlyList<KeyBindingEntry> GetBindingsForCommand(string command) =>
        [.. _entries.Where(entry => string.Equals(entry.Command, command, StringComparison.Ordinal))];

    public KeyBindingEntry? GetPrimaryBinding(string command) =>
        _entries.FirstOrDefault(entry => string.Equals(entry.Command, command, StringComparison.Ordinal));

    public string? GetDisplayShortcut(string command) =>
        GetPrimaryBinding(command)?.Chord.Format();

    public IReadOnlyList<KeyBindingEntry> GetBindingsForChord(KeyChord chord, string? scope = null) =>
        [.. _entries.Where(entry => entry.Chord == chord &&
            (scope == null || string.Equals(entry.Scope, scope, StringComparison.Ordinal)))];

    public IReadOnlyList<KeyBindingEntry> GetConflictingBindings(KeyChord chord, string scope, string targetCommand) =>
        [.. _entries.Where(entry =>
            entry.Chord == chord &&
            string.Equals(entry.Scope, scope, StringComparison.Ordinal) &&
            !string.Equals(entry.Command, targetCommand, StringComparison.Ordinal))];

    /// <summary>Resolves a single-key binding by checking <paramref name="activeScopes"/> from
    /// most specific to least specific.</summary>
    public KeyBindingEntry? ResolveSingle(KeyStroke stroke, IReadOnlyList<string> activeScopes) =>
        ResolveSingleMatches(stroke, activeScopes).FirstOrDefault();

    /// <summary>Returns every single-key binding for <paramref name="stroke"/> in
    /// <paramref name="activeScopes"/>, most specific scope first.</summary>
    public IEnumerable<KeyBindingEntry> ResolveSingleMatches(KeyStroke stroke, IReadOnlyList<string> activeScopes)
    {
        ArgumentNullException.ThrowIfNull(activeScopes);
        foreach (var scope in activeScopes)
        {
            foreach (var entry in _entries)
            {
                if (string.Equals(entry.Scope, scope, StringComparison.Ordinal) && entry.MatchesSingle(stroke))
                    yield return entry;
            }
        }
    }

    /// <summary>Returns whether any active scope defines a two-step chord starting with
    /// <paramref name="first"/>.</summary>
    public bool HasChordPrefix(KeyStroke first, IReadOnlyList<string> activeScopes)
    {
        foreach (var scope in activeScopes)
        {
            foreach (var entry in _entries)
            {
                if (string.Equals(entry.Scope, scope, StringComparison.Ordinal) &&
                    entry.Chord.IsTwoStep && entry.Chord.First == first)
                    return true;
            }
        }
        return false;
    }

    /// <summary>Resolves a two-step chord by checking <paramref name="activeScopes"/> in order,
    /// preferring an exact match over an optional-Ctrl match within each scope (SH-007 §7).</summary>
    public KeyBindingEntry? ResolveChord(KeyStroke first, KeyStroke second, IReadOnlyList<string> activeScopes)
    {
        foreach (var scope in activeScopes)
        {
            KeyBindingEntry? relaxed = null;
            foreach (var entry in _entries)
            {
                if (!string.Equals(entry.Scope, scope, StringComparison.Ordinal))
                    continue;
                if (entry.MatchesChordExact(first, second))
                    return entry;
                relaxed ??= entry.MatchesChordOptionalControl(first, second) ? entry : null;
            }
            if (relaxed != null)
                return relaxed;
        }
        return null;
    }
}

public enum KeyBindingStatusKind
{
    Ready,
    WaitingForChord,
    UnboundChord
}

/// <summary>Structured status bar state owned by <see cref="KeyBindingEngine"/> (SH-005 §7, OQ-005).</summary>
public readonly record struct KeyBindingStatus(
    KeyBindingStatusKind Kind,
    KeyStroke? FirstKey = null,
    KeyStroke? SecondKey = null)
{
    public static readonly KeyBindingStatus Ready = new(KeyBindingStatusKind.Ready);
}

public enum KeyBindingOutcome
{
    NotHandled,
    WaitingForChord,
    Executed,
    Disabled,
    Canceled,
    UnboundChord
}

public readonly record struct KeyBindingResult(
    KeyBindingOutcome Outcome,
    string? Command = null,
    TimeSpan? FallbackDelay = null)
{
    public bool Handled => Outcome != KeyBindingOutcome.NotHandled;
}

/// <summary>Stateful key-binding dispatcher resolving single keys, scoped overrides, two-step chords
/// (with optional Ctrl on the second key and Esc cancellation) and status messages (SH-007 §7).</summary>
public sealed class KeyBindingEngine
{
    /// <summary>SH-007 §7 rule 5: delay before running a single-key command whose key is also
    /// a chord prefix (such as <c>Ctrl+M</c>).</summary>
    public static readonly TimeSpan AmbiguousChordDelay = TimeSpan.FromMilliseconds(250);

    private readonly CommandRegistry _commands;
    private KeyBindingEntry? _pendingFallback;

    public KeyBindingEngine(KeyBindingMap map, CommandRegistry commands)
    {
        Map = map ?? throw new ArgumentNullException(nameof(map));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
    }

    public KeyBindingMap Map { get; }

    public KeyStroke? PendingChordFirst { get; private set; }

    public bool IsWaitingForChord => PendingChordFirst.HasValue;

    public KeyBindingStatus Status { get; private set; } = KeyBindingStatus.Ready;

    public event EventHandler<KeyBindingStatus>? StatusChanged;

    public KeyBindingResult HandleKey(KeyStroke stroke, IReadOnlyList<string> activeScopes)
    {
        ArgumentNullException.ThrowIfNull(activeScopes);

        if (PendingChordFirst is { } first)
        {
            PendingChordFirst = null;
            _pendingFallback = null;

            if (stroke == KeyStroke.Escape)
            {
                SetStatus(KeyBindingStatus.Ready);
                return new KeyBindingResult(KeyBindingOutcome.Canceled);
            }

            if (Map.ResolveChord(first, stroke, activeScopes) is { } chordMatch)
            {
                SetStatus(KeyBindingStatus.Ready);
                return Execute(chordMatch, requireRegisteredHandler: false);
            }

            SetStatus(new KeyBindingStatus(KeyBindingStatusKind.UnboundChord, first, stroke));
            return new KeyBindingResult(KeyBindingOutcome.UnboundChord);
        }

        var singleMatch = ResolveSingle(stroke, activeScopes);
        var hasChordPrefix = Map.HasChordPrefix(stroke, activeScopes);

        if (hasChordPrefix)
        {
            PendingChordFirst = stroke;
            _pendingFallback = singleMatch;
            SetStatus(new KeyBindingStatus(KeyBindingStatusKind.WaitingForChord, stroke));
            return new KeyBindingResult(
                KeyBindingOutcome.WaitingForChord,
                singleMatch?.Command,
                singleMatch != null ? AmbiguousChordDelay : null);
        }

        if (singleMatch != null)
        {
            if (Status.Kind != KeyBindingStatusKind.Ready)
                SetStatus(KeyBindingStatus.Ready);
            return Execute(singleMatch, requireRegisteredHandler: true);
        }

        if (Status.Kind == KeyBindingStatusKind.UnboundChord)
            SetStatus(KeyBindingStatus.Ready);
        return new KeyBindingResult(KeyBindingOutcome.NotHandled);
    }

    /// <summary>Runs the deferred single-key binding after <see cref="AmbiguousChordDelay"/>
    /// elapses with no second keystroke.</summary>
    public KeyBindingResult CompletePendingFallback()
    {
        if (!IsWaitingForChord || _pendingFallback is not { } fallback)
            return new KeyBindingResult(KeyBindingOutcome.NotHandled);

        PendingChordFirst = null;
        _pendingFallback = null;
        SetStatus(KeyBindingStatus.Ready);
        return Execute(fallback, requireRegisteredHandler: true);
    }

    /// <summary>Aborts an in-progress chord and resets the status bar to Ready.</summary>
    public bool CancelPendingChord()
    {
        if (!IsWaitingForChord)
            return false;

        PendingChordFirst = null;
        _pendingFallback = null;
        SetStatus(KeyBindingStatus.Ready);
        return true;
    }

    /// <summary>Resolves a single key in scope order, except that a query shortcut with no text
    /// configured in the active editor yields its key to a less specific scope (SH-007 §7 rule 4).
    /// When no outer binding exists the unassigned shortcut still owns the key.</summary>
    private KeyBindingEntry? ResolveSingle(KeyStroke stroke, IReadOnlyList<string> activeScopes)
    {
        KeyBindingEntry? unassigned = null;
        foreach (var entry in Map.ResolveSingleMatches(stroke, activeScopes))
        {
            if (!IsUnassignedQueryShortcut(entry.Command))
                return entry;
            unassigned ??= entry;
        }
        return unassigned;
    }

    private bool IsUnassignedQueryShortcut(string command) =>
        QueryShortcutCatalog.IsShortcutCommand(command) && !_commands.HasHandler(command);

    private KeyBindingResult Execute(KeyBindingEntry entry, bool requireRegisteredHandler)
    {
        if (IsUnassignedQueryShortcut(entry.Command))
            return new KeyBindingResult(KeyBindingOutcome.Disabled, entry.Command);
        if (requireRegisteredHandler && !_commands.HasHandler(entry.Command))
            return new KeyBindingResult(KeyBindingOutcome.NotHandled, entry.Command);

        var command = _commands[entry.Command];
        if (!command.CanExecute(null))
            return new KeyBindingResult(KeyBindingOutcome.Disabled, entry.Command);

        command.Execute(null);
        return new KeyBindingResult(KeyBindingOutcome.Executed, entry.Command);
    }

    private void SetStatus(KeyBindingStatus status)
    {
        if (Status == status)
            return;
        Status = status;
        StatusChanged?.Invoke(this, status);
    }
}

/// <summary>Default key map tables 7.1–7.5 and 7.9 for the <c>Default</c> scheme (SH-007 §7, §10).</summary>
public static class DefaultKeyBindings
{
    public static IReadOnlyList<KeyBindingEntry> Entries { get; } = CreateDefaults();

    public static IReadOnlySet<string> Commands { get; } =
        new HashSet<string>(Entries.Select(entry => entry.Command), StringComparer.Ordinal);

    public static bool HasCommand(string command) => Commands.Contains(command);

    public static KeyBindingMap CreateMap()
    {
        var map = new KeyBindingMap();
        map.ResetToDefaults();
        return map;
    }

    private static IReadOnlyList<KeyBindingEntry> CreateDefaults()
    {
        var entries = new List<KeyBindingEntry>();
        void Bind(string command, string chord, string scope = KeyBindingScopes.Global, bool optionalSecondControl = true) =>
            entries.Add(new KeyBindingEntry(command, KeyChord.Parse(chord), scope, optionalSecondControl));

        // SH-007 §7.1 Global and window management (M)
        Bind("ContextMenu", "Shift+F10", KeyBindingScopes.Global);
        Bind("ContextMenu", "Menu", KeyBindingScopes.Global);
        Bind("NewQuery", "Ctrl+N", KeyBindingScopes.Global);
        Bind("SnippetsManager", "Ctrl+K, Ctrl+B", KeyBindingScopes.Global);
        Bind("NewFile", "Ctrl+Alt+N", KeyBindingScopes.Global);
        Bind("NewProject", "Ctrl+Shift+N", KeyBindingScopes.Global);
        Bind("OpenFile", "Ctrl+O", KeyBindingScopes.Global);
        Bind("OpenProject", "Ctrl+Shift+O", KeyBindingScopes.Global);
        Bind("AddNewItem", "Ctrl+Shift+A", KeyBindingScopes.Global);
        Bind("AddExistingItem", "Shift+Alt+A", KeyBindingScopes.Global);
        Bind("SaveDocument", "Ctrl+S", KeyBindingScopes.Global);
        Bind("SaveAll", "Ctrl+Shift+S", KeyBindingScopes.Global);
        Bind("Print", "Ctrl+P", KeyBindingScopes.Global);
        Bind("Exit", "Alt+F4", KeyBindingScopes.Global);
        Bind("CloseDocument", "Ctrl+F4", KeyBindingScopes.Global);
        Bind("CloseDocument", "Ctrl+W", KeyBindingScopes.Document);
        Bind("RestoreClosedTab", "Ctrl+K, Ctrl+Z", KeyBindingScopes.Global);
        Bind("CloseToolWindow", "Shift+Esc", KeyBindingScopes.Global);
        Bind("FullScreen", "Shift+Alt+Enter", KeyBindingScopes.Global);
        Bind("PresenterMode", "Ctrl+Shift+F5", KeyBindingScopes.Global);
        Bind("NextDocument", "Ctrl+F6", KeyBindingScopes.Global);
        Bind("PreviousDocument", "Ctrl+Shift+F6", KeyBindingScopes.Global);
        Bind("DocumentNavigatorForward", "Ctrl+Tab", KeyBindingScopes.Global);
        Bind("DocumentNavigatorBackward", "Ctrl+Shift+Tab", KeyBindingScopes.Global);
        Bind("ToolWindowNavigatorForward", "Alt+F7", KeyBindingScopes.Global);
        Bind("ToolWindowNavigatorBackward", "Shift+Alt+F7", KeyBindingScopes.Global);
        Bind("NextToolWindow", "Alt+F6", KeyBindingScopes.Global);
        Bind("PreviousToolWindow", "Shift+Alt+F6", KeyBindingScopes.Global);
        Bind("NextPane", "F6", KeyBindingScopes.QueryEditor);
        Bind("PreviousPane", "Shift+F6", KeyBindingScopes.QueryEditor);
        Bind("DockMenu", "Alt+-", KeyBindingScopes.Global);
        Bind("OpenDocumentsList", "Ctrl+Alt+Down", KeyBindingScopes.Global);
        Bind("ObjectExplorer", "F8", KeyBindingScopes.Global);
        Bind("ObjectExplorerDetails", "F7", KeyBindingScopes.Global);
        Bind("RegisteredServers", "Ctrl+Alt+G", KeyBindingScopes.Global);
        Bind("TemplateExplorer", "Ctrl+Alt+T", KeyBindingScopes.Global);
        Bind("SolutionExplorer", "Ctrl+Alt+L", KeyBindingScopes.Global);
        Bind("PropertiesWindow", "F4", KeyBindingScopes.Global);
        Bind("Output", "Ctrl+Alt+O", KeyBindingScopes.Global);
        Bind("ErrorList", "Ctrl+\\, Ctrl+E", KeyBindingScopes.Global);
        Bind("NextErrorListEntry", "Ctrl+Shift+F12", KeyBindingScopes.Global);
        Bind("BookmarksWindow", "Ctrl+K, Ctrl+W", KeyBindingScopes.Global);
        Bind("ActivityMonitor", "Ctrl+Alt+A", KeyBindingScopes.Global);
        Bind("Help", "F1", KeyBindingScopes.Global);
        Bind("ViewHelp", "Ctrl+F1", KeyBindingScopes.Global);
        Bind("NavigateBackward", "Ctrl+-", KeyBindingScopes.Global);
        Bind("NavigateForward", "Ctrl+Shift+-", KeyBindingScopes.Global);

        // SH-007 §7.2 Query execution (M)
        Bind("ExecuteQuery", "F5", KeyBindingScopes.QueryEditor);
        Bind("ExecuteQuery", "Ctrl+E", KeyBindingScopes.QueryEditor);
        Bind("ExecuteQuery", "Alt+X", KeyBindingScopes.QueryEditor);
        Bind("ParseQuery", "Ctrl+F5", KeyBindingScopes.QueryEditor);
        Bind("CancelQuery", "Alt+Pause", KeyBindingScopes.QueryEditor);
        Bind("CancelQuery", "Alt+End", KeyBindingScopes.QueryEditor);
        Bind("EstimatedPlan", "Ctrl+L", KeyBindingScopes.QueryEditor);
        Bind("ActualPlan", "Ctrl+M", KeyBindingScopes.QueryEditor);
        Bind("ToggleOutlining", "Ctrl+M, Ctrl+M", KeyBindingScopes.QueryEditor);
        Bind("ToggleAllOutlining", "Ctrl+M, Ctrl+L", KeyBindingScopes.QueryEditor);
        Bind("StopOutlining", "Ctrl+M, Ctrl+P", KeyBindingScopes.QueryEditor);
        Bind("ClientStatistics", "Shift+Alt+S", KeyBindingScopes.QueryEditor);
        Bind("ResultsGrid", "Ctrl+D", KeyBindingScopes.QueryEditor);
        Bind("ResultsText", "Ctrl+T", KeyBindingScopes.QueryEditor);
        Bind("ResultsFile", "Ctrl+Shift+F", KeyBindingScopes.QueryEditor);
        Bind("ShowResultsPane", "Ctrl+R", KeyBindingScopes.QueryEditor);
        Bind("IntelliSenseEnabled", "Ctrl+B, Ctrl+I", KeyBindingScopes.QueryEditor);
        Bind("ListMembers", "Ctrl+J", KeyBindingScopes.QueryEditor);
        Bind("CompleteWord", "Ctrl+Space", KeyBindingScopes.QueryEditor);
        Bind("CompleteWord", "Alt+Right", KeyBindingScopes.QueryEditor);
        Bind("QuickInfo", "Ctrl+K, Ctrl+I", KeyBindingScopes.QueryEditor);
        Bind("ParameterInfo", "Ctrl+Shift+Space", KeyBindingScopes.QueryEditor);
        Bind("RefreshCache", "Ctrl+Shift+R", KeyBindingScopes.QueryEditor);
        Bind("TemplateParameters", "Ctrl+Shift+M", KeyBindingScopes.QueryEditor);
        Bind("OpenServerInExplorer", "Alt+F8", KeyBindingScopes.QueryEditor);
        Bind("FocusAvailableDatabases", "Ctrl+U", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcutSpHelp", "Alt+F1", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcutCtrlF1", "Ctrl+F1", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut1", "Ctrl+1", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut2", "Ctrl+2", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut3", "Ctrl+3", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut4", "Ctrl+4", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut5", "Ctrl+5", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut6", "Ctrl+6", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut7", "Ctrl+7", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut8", "Ctrl+8", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut9", "Ctrl+9", KeyBindingScopes.QueryEditor);
        Bind("QueryShortcut0", "Ctrl+0", KeyBindingScopes.QueryEditor);

        // SH-007 §7.3 Results grid (M)
        Bind("Copy", "Ctrl+C", KeyBindingScopes.ResultsGrid);
        Bind("CopyWithHeaders", "Ctrl+Shift+C", KeyBindingScopes.ResultsGrid);
        Bind("SelectAll", "Ctrl+A", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveLeft", "Left", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveRight", "Right", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveUp", "Up", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveDown", "Down", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveRowStart", "Home", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveRowEnd", "End", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveFirstCell", "Ctrl+Home", KeyBindingScopes.ResultsGrid);
        Bind("GridMoveLastCell", "Ctrl+End", KeyBindingScopes.ResultsGrid);
        Bind("GridMovePageUp", "PageUp", KeyBindingScopes.ResultsGrid);
        Bind("GridMovePageDown", "PageDown", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectLeft", "Shift+Left", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectRight", "Shift+Right", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectUp", "Shift+Up", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectDown", "Shift+Down", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectRowStart", "Shift+Home", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectRowEnd", "Shift+End", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectFirstCell", "Ctrl+Shift+Home", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectLastCell", "Ctrl+Shift+End", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectPageUp", "Shift+PageUp", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectPageDown", "Shift+PageDown", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectColumn", "Ctrl+Space", KeyBindingScopes.ResultsGrid);
        Bind("GridSelectRow", "Shift+Space", KeyBindingScopes.ResultsGrid);
        Bind("NextResultTab", "Ctrl+PageDown", KeyBindingScopes.ResultsGrid);
        Bind("PreviousResultTab", "Ctrl+PageUp", KeyBindingScopes.ResultsGrid);

        // SH-007 §7.4 Caret movement and selection (M)
        Bind("CaretLeft", "Left", KeyBindingScopes.TextEditor);
        Bind("CaretRight", "Right", KeyBindingScopes.TextEditor);
        Bind("CaretUp", "Up", KeyBindingScopes.TextEditor);
        Bind("CaretDown", "Down", KeyBindingScopes.TextEditor);
        Bind("WordLeft", "Ctrl+Left", KeyBindingScopes.TextEditor);
        Bind("WordRight", "Ctrl+Right", KeyBindingScopes.TextEditor);
        Bind("LineStart", "Home", KeyBindingScopes.TextEditor);
        Bind("LineEnd", "End", KeyBindingScopes.TextEditor);
        Bind("DocumentStart", "Ctrl+Home", KeyBindingScopes.TextEditor);
        Bind("DocumentEnd", "Ctrl+End", KeyBindingScopes.TextEditor);
        Bind("PageUp", "PageUp", KeyBindingScopes.TextEditor);
        Bind("PageDown", "PageDown", KeyBindingScopes.TextEditor);
        Bind("ViewTop", "Ctrl+PageUp", KeyBindingScopes.TextEditor);
        Bind("ViewBottom", "Ctrl+PageDown", KeyBindingScopes.TextEditor);
        Bind("ScrollLineUp", "Ctrl+Up", KeyBindingScopes.TextEditor);
        Bind("ScrollLineDown", "Ctrl+Down", KeyBindingScopes.TextEditor);
        Bind("SelectLeft", "Shift+Left", KeyBindingScopes.TextEditor);
        Bind("SelectRight", "Shift+Right", KeyBindingScopes.TextEditor);
        Bind("SelectUp", "Shift+Up", KeyBindingScopes.TextEditor);
        Bind("SelectDown", "Shift+Down", KeyBindingScopes.TextEditor);
        Bind("SelectWordLeft", "Ctrl+Shift+Left", KeyBindingScopes.TextEditor);
        Bind("SelectWordRight", "Ctrl+Shift+Right", KeyBindingScopes.TextEditor);
        Bind("SelectLineStart", "Shift+Home", KeyBindingScopes.TextEditor);
        Bind("SelectLineEnd", "Shift+End", KeyBindingScopes.TextEditor);
        Bind("SelectDocumentStart", "Ctrl+Shift+Home", KeyBindingScopes.TextEditor);
        Bind("SelectDocumentEnd", "Ctrl+Shift+End", KeyBindingScopes.TextEditor);
        Bind("SelectPageUp", "Shift+PageUp", KeyBindingScopes.TextEditor);
        Bind("SelectPageDown", "Shift+PageDown", KeyBindingScopes.TextEditor);
        Bind("SelectViewTop", "Ctrl+Shift+PageUp", KeyBindingScopes.TextEditor);
        Bind("SelectViewBottom", "Ctrl+Shift+PageDown", KeyBindingScopes.TextEditor);
        Bind("BoxSelectLeft", "Shift+Alt+Left", KeyBindingScopes.TextEditor);
        Bind("BoxSelectRight", "Shift+Alt+Right", KeyBindingScopes.TextEditor);
        Bind("BoxSelectUp", "Shift+Alt+Up", KeyBindingScopes.TextEditor);
        Bind("BoxSelectDown", "Shift+Alt+Down", KeyBindingScopes.TextEditor);
        Bind("BoxSelectLineStart", "Shift+Alt+Home", KeyBindingScopes.TextEditor);
        Bind("BoxSelectLineEnd", "Shift+Alt+End", KeyBindingScopes.TextEditor);
        Bind("BoxSelectWordLeft", "Ctrl+Shift+Alt+Left", KeyBindingScopes.TextEditor);
        Bind("BoxSelectWordRight", "Ctrl+Shift+Alt+Right", KeyBindingScopes.TextEditor);
        Bind("SelectAll", "Ctrl+A", KeyBindingScopes.TextEditor);
        Bind("SelectCurrentWord", "Ctrl+W", KeyBindingScopes.TextEditor);
        Bind("GoToMatchingBrace", "Ctrl+]", KeyBindingScopes.TextEditor);
        Bind("SelectToMatchingBrace", "Ctrl+Shift+]", KeyBindingScopes.TextEditor);
        Bind("SelectToLastNavigation", "Ctrl+=", KeyBindingScopes.TextEditor);
        Bind("SwapSelectionAnchor", "Ctrl+K, Ctrl+A", KeyBindingScopes.TextEditor);
        Bind("GoToLine", "Ctrl+G", KeyBindingScopes.TextEditor);

        // SH-007 §7.5 Editing (M)
        Bind("Undo", "Ctrl+Z", KeyBindingScopes.Document);
        Bind("Undo", "Alt+Backspace", KeyBindingScopes.Document);
        Bind("Redo", "Ctrl+Y", KeyBindingScopes.Document);
        Bind("Redo", "Ctrl+Shift+Z", KeyBindingScopes.Document);
        Bind("Redo", "Shift+Alt+Backspace", KeyBindingScopes.Document);
        Bind("Cut", "Ctrl+X", KeyBindingScopes.TextEditor);
        Bind("Cut", "Shift+Del", KeyBindingScopes.TextEditor);
        Bind("Copy", "Ctrl+C", KeyBindingScopes.TextEditor);
        Bind("Copy", "Ctrl+Insert", KeyBindingScopes.TextEditor);
        Bind("Paste", "Ctrl+V", KeyBindingScopes.TextEditor);
        Bind("Paste", "Shift+Insert", KeyBindingScopes.TextEditor);
        Bind("CycleClipboardRing", "Ctrl+Shift+V", KeyBindingScopes.TextEditor);
        Bind("DeleteCharRight", "Del", KeyBindingScopes.TextEditor);
        Bind("DeleteCharLeft", "Backspace", KeyBindingScopes.TextEditor);
        Bind("DeleteWordRight", "Ctrl+Del", KeyBindingScopes.TextEditor);
        Bind("DeleteWordLeft", "Ctrl+Backspace", KeyBindingScopes.TextEditor);
        Bind("NewLine", "Enter", KeyBindingScopes.TextEditor);
        Bind("NewLine", "Shift+Enter", KeyBindingScopes.TextEditor);
        Bind("InsertLineAbove", "Ctrl+Enter", KeyBindingScopes.TextEditor);
        Bind("InsertLineBelow", "Ctrl+Shift+Enter", KeyBindingScopes.TextEditor);
        Bind("IncreaseIndent", "Tab", KeyBindingScopes.TextEditor);
        Bind("DecreaseIndent", "Shift+Tab", KeyBindingScopes.TextEditor);
        Bind("CommentSelection", "Ctrl+K, Ctrl+C", KeyBindingScopes.TextEditor);
        Bind("UncommentSelection", "Ctrl+K, Ctrl+U", KeyBindingScopes.TextEditor);
        Bind("Uppercase", "Ctrl+Shift+U", KeyBindingScopes.TextEditor);
        Bind("Lowercase", "Ctrl+Shift+L", KeyBindingScopes.TextEditor);
        Bind("FormatSql", "Ctrl+K, Ctrl+Q", KeyBindingScopes.TextEditor);
        Bind("InsertSnippet", "Ctrl+K, Ctrl+X", KeyBindingScopes.TextEditor);
        Bind("SurroundWith", "Ctrl+K, Ctrl+S", KeyBindingScopes.TextEditor);
        Bind("TransposeLine", "Shift+Alt+T", KeyBindingScopes.TextEditor);
        Bind("DeleteWhitespace", "Ctrl+K, Ctrl+\\", KeyBindingScopes.TextEditor);
        Bind("MoveLinesUp", "Alt+Up", KeyBindingScopes.TextEditor);
        Bind("MoveLinesDown", "Alt+Down", KeyBindingScopes.TextEditor);
        Bind("ToggleLineComment", "Ctrl+/", KeyBindingScopes.TextEditor);
        Bind("ToggleBlockComment", "Ctrl+Shift+/", KeyBindingScopes.TextEditor);
        Bind("SortLines", "Shift+Alt+L, Shift+Alt+S", KeyBindingScopes.TextEditor);
        Bind("JoinLines", "Shift+Alt+L, Shift+Alt+J", KeyBindingScopes.TextEditor);
        Bind("WordWrap", "Ctrl+E, Ctrl+W", KeyBindingScopes.TextEditor);
        Bind("ExpandSelection", "Shift+Alt+=", KeyBindingScopes.TextEditor);
        Bind("ExpandToLine", "Shift+Alt+E", KeyBindingScopes.TextEditor);
        Bind("NextCaret", "Shift+Alt+.", KeyBindingScopes.TextEditor);
        Bind("AllCarets", "Shift+Alt+;", KeyBindingScopes.TextEditor);
        Bind("RemoveCaret", "Shift+Alt+,", KeyBindingScopes.TextEditor);
        Bind("MoveCaret", "Shift+Alt+/", KeyBindingScopes.TextEditor);
        Bind("ViewWhitespace", "Ctrl+R, Ctrl+W", KeyBindingScopes.TextEditor);
        Bind("ToggleOvertype", "Insert", KeyBindingScopes.TextEditor);
        Bind("DeleteAllText", "Ctrl+Shift+Del", KeyBindingScopes.TextEditor);

        // SH-007 §7.6 Bookmarks (S)
        Bind("ToggleBookmark", "Ctrl+K, Ctrl+K", KeyBindingScopes.TextEditor);
        Bind("NextBookmark", "Ctrl+K, Ctrl+N", KeyBindingScopes.Global);
        Bind("PreviousBookmark", "Ctrl+K, Ctrl+P", KeyBindingScopes.Global);
        Bind("NextBookmarkInFolder", "Ctrl+Shift+K, Ctrl+Shift+N", KeyBindingScopes.Global);
        Bind("PreviousBookmarkInFolder", "Ctrl+Shift+K, Ctrl+Shift+P", KeyBindingScopes.Global);
        Bind("ClearBookmarks", "Ctrl+K, Ctrl+L", KeyBindingScopes.TextEditor);

        // SH-007 §7.8 Search (S)
        Bind("QuickFind", "Ctrl+F", KeyBindingScopes.TextEditor);
        Bind("QuickReplace", "Ctrl+H", KeyBindingScopes.TextEditor);
        Bind("ReplaceInFiles", "Ctrl+Shift+H", KeyBindingScopes.Global);
        Bind("StopFindInFiles", "Alt+F3, S", KeyBindingScopes.Global);
        Bind("FindNext", "F3", KeyBindingScopes.TextEditor);
        Bind("FindPrevious", "Shift+F3", KeyBindingScopes.TextEditor);
        Bind("FindNextSelected", "Ctrl+F3", KeyBindingScopes.TextEditor);
        Bind("FindPreviousSelected", "Ctrl+Shift+F3", KeyBindingScopes.TextEditor);
        Bind("IncrementalSearch", "Ctrl+I", KeyBindingScopes.TextEditor);
        Bind("ReverseIncrementalSearch", "Ctrl+Shift+I", KeyBindingScopes.TextEditor);

        // SH-007 §7.9 Trees (Object Explorer and others) (M) + §10 Linux numeric keypad adaptation
        Bind("TreeExpandNode", "Right", KeyBindingScopes.ObjectExplorer);
        Bind("TreeExpandNode", "Add", KeyBindingScopes.ObjectExplorer);
        Bind("TreeExpandNode", "Shift+=", KeyBindingScopes.ObjectExplorer);
        Bind("TreeCollapseNode", "Left", KeyBindingScopes.ObjectExplorer);
        Bind("TreeCollapseNode", "Subtract", KeyBindingScopes.ObjectExplorer);
        Bind("TreeCollapseNode", "-", KeyBindingScopes.ObjectExplorer);
        Bind("TreeExpandAllBelow", "Multiply", KeyBindingScopes.ObjectExplorer);
        Bind("TreeExpandAllBelow", "Shift+8", KeyBindingScopes.ObjectExplorer);
        Bind("TreeScrollUp", "Ctrl+Up", KeyBindingScopes.ObjectExplorer);
        Bind("TreeScrollDown", "Ctrl+Down", KeyBindingScopes.ObjectExplorer);
        Bind("Rename", "F2", KeyBindingScopes.ObjectExplorer);
        Bind("Delete", "Del", KeyBindingScopes.ObjectExplorer);
        Bind("Refresh", "F5", KeyBindingScopes.ObjectExplorer);
        Bind("NodeProperties", "Alt+Enter", KeyBindingScopes.ObjectExplorer);
        Bind("DefaultAction", "Enter", KeyBindingScopes.ObjectExplorer);

        // OE-008 §8 Object Explorer Details
        Bind("ObjectExplorerDetailsFocusSearch", "Ctrl+E", KeyBindingScopes.ObjectExplorerDetails);
        Bind("ObjectExplorerDetailsBack", "Alt+Left", KeyBindingScopes.ObjectExplorerDetails);
        Bind("ObjectExplorerDetailsForward", "Alt+Right", KeyBindingScopes.ObjectExplorerDetails);
        Bind("ObjectExplorerDetailsUp", "Alt+Up", KeyBindingScopes.ObjectExplorerDetails);
        Bind("ObjectExplorerDetailsSynchronize", "Alt+Down", KeyBindingScopes.ObjectExplorerDetails);
        Bind("Refresh", "F5", KeyBindingScopes.ObjectExplorerDetails);
        Bind("DefaultAction", "Enter", KeyBindingScopes.ObjectExplorerDetails);
        Bind("Delete", "Del", KeyBindingScopes.ObjectExplorerDetails);
        Bind("Copy", "Ctrl+C", KeyBindingScopes.ObjectExplorerDetails);
        Bind("CopyWithNames", "Ctrl+Shift+C", KeyBindingScopes.ObjectExplorerDetails);
        Bind("NextPane", "F6", KeyBindingScopes.ObjectExplorerDetails);
        Bind("PreviousPane", "Shift+F6", KeyBindingScopes.ObjectExplorerDetails);

        // P2-016 §8 report viewer
        Bind("Refresh", "F5", KeyBindingScopes.Report);

        return entries;
    }
}
