using System.Text;

namespace Tsdm.Core;

/// <summary>Reads spreadsheet TSV, preserving empty cells and quoted tabs, quotes, and line breaks.</summary>
public static class EditRowsClipboard
{
    /// <summary>Returns one entry per clipboard record. A null entry represents malformed quoting.</summary>
    public static IEnumerable<IReadOnlyList<string>?> ReadRows(string text)
    {
        int offset = 0;
        while (offset < text.Length)
        {
            var cells = new List<string>();
            while (true)
            {
                if (!TryReadCell(text, ref offset, out string cell))
                {
                    while (offset < text.Length && text[offset] is not ('\r' or '\n'))
                        offset++;
                    yield return null;
                    break;
                }

                cells.Add(cell);
                if (offset == text.Length || text[offset] != '\t')
                {
                    yield return cells;
                    break;
                }
                offset++;
            }

            if (offset < text.Length && text[offset++] == '\r' && offset < text.Length && text[offset] == '\n')
                offset++;
        }
    }

    private static bool TryReadCell(string text, ref int offset, out string cell)
    {
        if (offset == text.Length || text[offset] != '"')
        {
            int start = offset;
            while (offset < text.Length && !IsDelimiter(text[offset]))
                offset++;
            cell = text[start..offset];
            return true;
        }

        offset++;
        var content = new StringBuilder();
        while (offset < text.Length)
        {
            char character = text[offset++];
            if (character == '"')
            {
                if (offset == text.Length || text[offset] != '"')
                {
                    cell = content.ToString();
                    return offset == text.Length || IsDelimiter(text[offset]);
                }
                offset++;
            }
            content.Append(character);
        }

        cell = string.Empty;
        return false;
    }

    private static bool IsDelimiter(char character) => character is '\t' or '\r' or '\n';
}
