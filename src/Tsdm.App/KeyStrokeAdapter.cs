using Avalonia.Input;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Translates Avalonia keyboard events into toolkit-independent <see cref="KeyStroke"/>
/// values and formats <see cref="KeyBindingStatus"/> messages via <see cref="Localizer"/>.</summary>
internal static class KeyStrokeAdapter
{
    internal static KeyStroke? FromKeyEvent(KeyEventArgs e)
    {
        if (IsIgnoredKey(e.Key))
            return null;

        var modifiers = KeyModifier.None;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            modifiers |= KeyModifier.Control;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            modifiers |= KeyModifier.Shift;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            modifiers |= KeyModifier.Alt;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            modifiers |= KeyModifier.Meta;

        return new KeyStroke(MapKeyName(e.Key), modifiers);
    }

    /// <summary>Converts a single-step <see cref="KeyChord"/> to an Avalonia <see cref="KeyGesture"/>
    /// for menu shortcut display. Two-step chords return null because Avalonia menus only display
    /// single-keystroke gestures.</summary>
    internal static KeyGesture? ToKeyGesture(KeyChord? chord)
    {
        if (chord is not { IsTwoStep: false } single)
            return null;
        return ToKeyGesture(single.First);
    }

    internal static KeyGesture? ToKeyGesture(KeyStroke stroke)
    {
        if (!TryMapAvaloniaKey(stroke.Key, out var key))
            return null;

        var modifiers = KeyModifiers.None;
        if (stroke.Modifiers.HasFlag(KeyModifier.Control))
            modifiers |= KeyModifiers.Control;
        if (stroke.Modifiers.HasFlag(KeyModifier.Shift))
            modifiers |= KeyModifiers.Shift;
        if (stroke.Modifiers.HasFlag(KeyModifier.Alt))
            modifiers |= KeyModifiers.Alt;
        if (stroke.Modifiers.HasFlag(KeyModifier.Meta))
            modifiers |= KeyModifiers.Meta;

        return new KeyGesture(key, modifiers);
    }

    /// <summary>Resolves the current menu <see cref="KeyGesture"/> for <paramref name="command"/> from
    /// <paramref name="keyMap"/>, falling back to <paramref name="fallback"/> for commands not in
    /// <see cref="DefaultKeyBindings"/>.</summary>
    internal static KeyGesture? ResolveMenuGesture(KeyBindingMap? keyMap, string command, KeyGesture? fallback)
    {
        if (keyMap == null)
            return fallback;
        if (keyMap.GetPrimaryBinding(command) is { } primary)
            return ToKeyGesture(primary.Chord);
        return DefaultKeyBindings.HasCommand(command) ? null : fallback;
    }

    /// <summary>Formats a toolbar button tooltip with its live shortcut from <paramref name="keyMap"/>
    /// (SH-007 #7). Shared by the Standard toolbar and SQL Editor toolbar (SH-004).</summary>
    internal static string FormatToolbarTooltip(
        Localizer language,
        KeyBindingMap? keyMap,
        string label,
        string command,
        string? fallbackShortcut = null,
        bool showShortcut = true)
    {
        if (!showShortcut)
            return label;

        var shortcut = keyMap == null
            ? fallbackShortcut
            : keyMap.GetDisplayShortcut(command) ?? (DefaultKeyBindings.HasCommand(command) ? null : fallbackShortcut);
        if (string.Equals(shortcut, "Alt+Pause", StringComparison.Ordinal))
            shortcut = "Alt+Break";
        return string.IsNullOrEmpty(shortcut)
            ? label
            : language.Format("ToolbarTooltipShortcut", label, shortcut);
    }

    private static bool TryMapAvaloniaKey(string keyName, out Key key)
    {
        switch (keyName)
        {
            case "Enter":
                key = Key.Enter;
                return true;
            case "Back":
                key = Key.Back;
                return true;
            case "OemBackslash":
                key = Key.OemBackslash;
                return true;
            case "OemQuestion":
                key = Key.OemQuestion;
                return true;
            case "OemOpenBrackets":
                key = Key.OemOpenBrackets;
                return true;
            case "OemCloseBrackets":
                key = Key.OemCloseBrackets;
                return true;
            case "OemMinus":
                key = Key.OemMinus;
                return true;
            case "OemPlus":
                key = Key.OemPlus;
                return true;
            case "OemComma":
                key = Key.OemComma;
                return true;
            case "OemPeriod":
                key = Key.OemPeriod;
                return true;
            case "OemSemicolon":
                key = Key.OemSemicolon;
                return true;
            case "OemTilde":
                key = Key.OemTilde;
                return true;
            default:
                return Enum.TryParse(keyName, ignoreCase: true, out key) && key != Key.None;
        }
    }

    internal static string FormatStatus(Localizer language, KeyBindingStatus status) => status.Kind switch
    {
        KeyBindingStatusKind.WaitingForChord when status.FirstKey is { } first =>
            language.Format("ChordWaitingStatus", first.Format()),
        KeyBindingStatusKind.UnboundChord when status.FirstKey is { } first && status.SecondKey is { } second =>
            language.Format("ChordUnboundStatus", first.Format(), second.Format()),
        _ => language["ReadyStatus"]
    };

    private static bool IsIgnoredKey(Key key) => key is
        Key.None or
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftShift or Key.RightShift or
        Key.LeftAlt or Key.RightAlt or
        Key.LWin or Key.RWin or
        Key.System or
        Key.DeadCharProcessed;

    private static string MapKeyName(Key key) => key switch
    {
        Key.OemBackslash or Key.OemPipe => "OemBackslash",
        Key.OemQuestion => "OemQuestion",
        Key.OemOpenBrackets => "OemOpenBrackets",
        Key.OemCloseBrackets => "OemCloseBrackets",
        Key.OemMinus => "OemMinus",
        Key.OemPlus => "OemPlus",
        Key.OemComma => "OemComma",
        Key.OemPeriod => "OemPeriod",
        Key.OemSemicolon => "OemSemicolon",
        Key.OemTilde => "OemTilde",
        Key.Return => "Enter",
        _ => key.ToString()
    };
}
