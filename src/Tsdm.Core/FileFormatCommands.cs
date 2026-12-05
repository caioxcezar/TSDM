namespace Tsdm.Core;

/// <summary>Edit ▸ Advanced ▸ Set End of Line Sequence, Set Indentation and Set Encoding command names and
/// the item each one marks for the active document (SH-002 §6, QE-001 §7, QE-002 §4.1).</summary>
public static class FileFormatCommands
{
    public const string CrLf = "CrLf";
    public const string Lf = "Lf";
    public const string Tabs = "Tabs";
    public const string Spaces = "Spaces";
    public const string Utf8Bom = "Utf8Bom";
    public const string Utf8 = "Utf8";
    public const string Utf16Le = "Utf16Le";
    public const string Utf16Be = "Utf16Be";
    public const string Windows1252 = "Windows1252";

    /// <summary>True when <paramref name="command"/> names one of the Set End of Line Sequence,
    /// Set Indentation or Set Encoding items.</summary>
    public static bool IsFormatCommand(string command) => command is
        CrLf or Lf or Tabs or Spaces or Utf8Bom or Utf8 or Utf16Le or Utf16Be or Windows1252;

    /// <summary>Whether the item for <paramref name="command"/> is checked. Line endings are checked only
    /// when the document is not mixed, matching the margin's <c>MIXED</c> cell; indentation follows the
    /// margin's <c>TABS</c> / <c>SPC</c> cell.</summary>
    public static bool IsChecked(string command, TextFileFormat format, bool usesSpaces)
    {
        ArgumentNullException.ThrowIfNull(format);
        return command switch
        {
            CrLf => !format.HasMixedLineEndings && format.LineEnding == LineEndingStyle.CrLf,
            Lf => !format.HasMixedLineEndings && format.LineEnding == LineEndingStyle.Lf,
            Tabs => !usesSpaces,
            Spaces => usesSpaces,
            Utf8Bom => format.Encoding == TextFileEncoding.Utf8Bom,
            Utf8 => format.Encoding == TextFileEncoding.Utf8,
            Utf16Le => format.Encoding.CodePage == TextFileEncoding.Utf16Le.CodePage,
            Utf16Be => format.Encoding.CodePage == TextFileEncoding.Utf16Be.CodePage,
            Windows1252 => format.Encoding == TextFileEncoding.Windows1252,
            _ => false
        };
    }
}
