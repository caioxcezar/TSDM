namespace Tsdm.Core;

/// <summary>Groups typed text into undo steps by word (QE-002 §7 Undo). A run of word
/// characters typed at consecutive positions is one step, as is a run of spaces and tabs;
/// any other character, a caret move, a replaced selection or another edit starts a new step †.
/// Use from the UI thread.</summary>
public sealed class TypingUndoGrouping
{
    private CharacterKind _kind = CharacterKind.None;
    private int _end = -1;

    /// <summary>Returns true when <paramref name="text"/>, typed at <paramref name="offset"/>
    /// with nothing selected, continues the current step; then records it as the latest typing.</summary>
    public bool Continues(string text, int offset, bool replacesSelection)
    {
        ArgumentNullException.ThrowIfNull(text);
        var kind = Classify(text);
        var continues = !replacesSelection && kind is CharacterKind.Word or CharacterKind.Blank
            && kind == _kind && offset == _end;
        _kind = replacesSelection ? CharacterKind.None : kind;
        _end = offset + text.Length;
        return continues;
    }

    /// <summary>Ends the current step, for example after an edit that was not typing.</summary>
    public void Break()
    {
        _kind = CharacterKind.None;
        _end = -1;
    }

    private static CharacterKind Classify(string text)
    {
        if (text.Length == 0)
            return CharacterKind.Other;
        if (text.All(IsWordCharacter))
            return CharacterKind.Word;
        return text.All(character => character is ' ' or '\t') ? CharacterKind.Blank : CharacterKind.Other;
    }

    // T-SQL identifier characters: letters, digits, _, @, # and $.
    private static bool IsWordCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is '_' or '@' or '#' or '$'
        || char.IsSurrogate(character) || char.GetUnicodeCategory(character)
            is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark;

    private enum CharacterKind { None, Word, Blank, Other }
}
