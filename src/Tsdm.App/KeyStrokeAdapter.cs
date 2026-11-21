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
