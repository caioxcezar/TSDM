using System.Text;

namespace Tsdm.Core;

/// <summary>Maximum script size choices on Options ▸ Text Editor ▸ Transact-SQL ▸ IntelliSense (QE-004 §5).</summary>
public enum IntelliSenseMaximumScriptSize
{
    Size100KB,
    Size500KB,
    Size1MB,
    Size2MB,
    Size5MB,
    Unlimited
}

/// <summary>Decides whether IntelliSense is active for one editor (QE-004 §7 When it is active).</summary>
public static class IntelliSenseAvailability
{
    private const long Kilobyte = 1024;
    private const long Megabyte = 1024 * Kilobyte;

    /// <summary>Limit in bytes for <paramref name="size"/>, or null for Unlimited.</summary>
    public static long? GetLimitBytes(IntelliSenseMaximumScriptSize size) => size switch
    {
        IntelliSenseMaximumScriptSize.Size100KB => 100 * Kilobyte,
        IntelliSenseMaximumScriptSize.Size500KB => 500 * Kilobyte,
        IntelliSenseMaximumScriptSize.Size2MB => 2 * Megabyte,
        IntelliSenseMaximumScriptSize.Size5MB => 5 * Megabyte,
        IntelliSenseMaximumScriptSize.Unlimited => null,
        _ => Megabyte
    };

    /// <summary>True when the script, measured as UTF-8 bytes, is at or below the maximum.</summary>
    public static bool IsWithinMaximumScriptSize(string? text, IntelliSenseMaximumScriptSize size)
    {
        if (GetLimitBytes(size) is not { } limit || string.IsNullOrEmpty(text))
            return true;
        // UTF-8 uses 1–3 bytes per UTF-16 char, so the exact count is needed only between the bounds.
        if (text.Length > limit)
            return false;
        if ((long)text.Length * 3 <= limit)
            return true;
        return Encoding.UTF8.GetByteCount(text) <= limit;
    }

    /// <summary>All of: the editor's toggle is on, the editor is connected, not in SQLCMD mode and the
    /// script is within the maximum size (QE-004 §7).</summary>
    public static bool IsActive(bool enabled, bool connected, bool sqlCmdMode, string? text,
        IntelliSenseMaximumScriptSize maximumScriptSize) =>
        enabled && connected && !sqlCmdMode && IsWithinMaximumScriptSize(text, maximumScriptSize);
}
