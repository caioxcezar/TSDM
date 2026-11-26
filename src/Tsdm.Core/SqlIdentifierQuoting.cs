namespace Tsdm.Core;

/// <summary>Determines when a T-SQL identifier requires bracket quoting and formats it for insertion
/// (QE-004 §7.4, #14).</summary>
public static class SqlIdentifierQuoting
{
    /// <summary>Returns true when <paramref name="name"/> must be wrapped in <c>[...]</c> to be a valid
    /// T-SQL identifier (for example when it contains spaces, special characters, starts with a digit,
    /// or collides with a T-SQL keyword).</summary>
    public static bool NeedsQuoting(string name, SqlVocabulary? vocabulary = null)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        // Variables (@name / @@name) are never bracket-quoted.
        if (name[0] == '@')
            return false;

        var startIndex = 0;
        if (name[0] == '#')
        {
            startIndex = name.Length > 1 && name[1] == '#' ? 2 : 1;
            if (startIndex >= name.Length)
                return true;
        }
        else
        {
            var first = name[0];
            if (!IsRegularIdentifierStart(first))
                return true;
            startIndex = 1;
        }

        for (var i = startIndex; i < name.Length; i++)
        {
            if (!IsRegularIdentifierPart(name[i]))
                return true;
        }

        if (name[0] != '#' && vocabulary != null &&
            (vocabulary.IsKeyword(name) || vocabulary.IsOperator(name)))
            return true;

        return false;
    }

    /// <summary>Formats <paramref name="name"/> for insertion into a T-SQL script, bracket-quoting and
    /// escaping embedded <c>]</c> characters when required (QE-004 §7.4, #14).</summary>
    public static string FormatForInsertion(string name, bool isKeyword = false, SqlVocabulary? vocabulary = null)
    {
        if (string.IsNullOrEmpty(name) || isKeyword || !NeedsQuoting(name, vocabulary))
            return name;

        return $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    private static bool IsRegularIdentifierStart(char c) =>
        char.IsLetter(c) || c == '_';

    private static bool IsRegularIdentifierPart(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '$' or '#' or '@';
}
