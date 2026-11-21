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

    private readonly List<KeyBindingEntry> _entries = [];

    public string SchemeName => DefaultScheme;

    public IReadOnlyList<KeyBindingEntry> Entries => _entries;

    /// <summary>Raised whenever bindings are added, removed or reset.</summary>
    public event EventHandler? Changed;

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

    public bool Remove(string command, KeyChord chord, string scope)
    {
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

    public IReadOnlyList<KeyBindingEntry> GetBindingsForCommand(string command) =>
        [.. _entries.Where(entry => string.Equals(entry.Command, command, StringComparison.Ordinal))];

    public IReadOnlyList<KeyBindingEntry> GetBindingsForChord(KeyChord chord, string? scope = null) =>
        [.. _entries.Where(entry => entry.Chord == chord &&
            (scope == null || string.Equals(entry.Scope, scope, StringComparison.Ordinal)))];

    /// <summary>Resolves a single-key binding by checking <paramref name="activeScopes"/> from
    /// most specific to least specific.</summary>
    public KeyBindingEntry? ResolveSingle(KeyStroke stroke, IReadOnlyList<string> activeScopes)
    {
        foreach (var scope in activeScopes)
        {
            foreach (var entry in _entries)
            {
                if (string.Equals(entry.Scope, scope, StringComparison.Ordinal) && entry.MatchesSingle(stroke))
                    return entry;
            }
        }
        return null;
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
                return Execute(chordMatch);
            }

            SetStatus(new KeyBindingStatus(KeyBindingStatusKind.UnboundChord, first, stroke));
            return new KeyBindingResult(KeyBindingOutcome.UnboundChord);
        }

        var singleMatch = Map.ResolveSingle(stroke, activeScopes);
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
            return Execute(singleMatch);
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
        return Execute(fallback);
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

    private KeyBindingResult Execute(KeyBindingEntry entry)
    {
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
