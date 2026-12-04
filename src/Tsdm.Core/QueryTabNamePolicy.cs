namespace Tsdm.Core;

/// <summary>Validation failure for a custom unsaved query tab name (QE-001 §4).</summary>
public enum QueryTabNameValidationError
{
    None,
    Empty,
    InvalidCharacters
}

/// <summary>Validation rules for custom unsaved query tab names (QE-001 §4 Rename tab).</summary>
public static class QueryTabNamePolicy
{
    /// <summary>Characters forbidden in a renamed query tab name (QE-001 §4).</summary>
    public static ReadOnlySpan<char> ForbiddenCharacters => ['\\', '/', ':', '*', '?', '"', '<', '>'];

    /// <summary>Validates and trims a proposed custom tab name.</summary>
    public static bool TryNormalize(string? input, out string normalizedName, out QueryTabNameValidationError error)
    {
        var trimmed = input?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            normalizedName = string.Empty;
            error = QueryTabNameValidationError.Empty;
            return false;
        }

        if (ContainsForbiddenCharacter(trimmed))
        {
            normalizedName = string.Empty;
            error = QueryTabNameValidationError.InvalidCharacters;
            return false;
        }

        normalizedName = trimmed;
        error = QueryTabNameValidationError.None;
        return true;
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="input"/> is a valid custom query tab name.</summary>
    public static bool IsValid(string? input) => TryNormalize(input, out _, out _);

    /// <summary>Returns <see langword="true"/> when <paramref name="text"/> contains a forbidden character or control character.</summary>
    public static bool ContainsForbiddenCharacter(ReadOnlySpan<char> text)
    {
        foreach (var ch in text)
        {
            if (ForbiddenCharacters.Contains(ch) || char.IsControl(ch))
                return true;
        }
        return false;
    }
}
