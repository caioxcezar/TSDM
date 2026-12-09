using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Joins generated batches into script text (OE-006 §9 "Shape of generated scripts").</summary>
public static class ScriptAssembler
{
    /// <summary>Joins <paramref name="batches"/> in order. With Delimit individual statements on,
    /// each batch is followed by a line holding the batch separator and a blank line; with it off,
    /// batches are separated by a blank line only. Line endings are LF; the editor and file
    /// targets apply QE-001 line endings.</summary>
    public static string Join(IEnumerable<string> batches, ScriptingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(batches);
        ArgumentNullException.ThrowIfNull(settings);
        var text = new System.Text.StringBuilder();
        foreach (string batch in batches)
        {
            string body = batch.ReplaceLineEndings("\n").Trim('\n');
            if (body.Trim().Length == 0)
                continue;
            if (text.Length > 0)
                text.Append('\n');
            text.Append(body).Append('\n');
            if (settings.DelimitStatements)
                text.Append(settings.BatchSeparator).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>Concatenates per-object scripts in selection order, separating each script with the
    /// configured batch separator (default <c>GO</c>) without duplicating a trailing separator already
    /// present at the end of a script (OE-006 §7.3).</summary>
    public static string Concatenate(IEnumerable<string> scripts, ScriptingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(settings);

        var separator = string.IsNullOrWhiteSpace(settings.BatchSeparator)
            ? "GO"
            : settings.BatchSeparator.Trim();
        var text = new System.Text.StringBuilder();
        var trailingNewLine = false;

        foreach (string raw in scripts)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string normalized = raw.ReplaceLineEndings("\n");
            trailingNewLine = normalized.EndsWith('\n');
            string body = normalized.Trim('\n');
            if (body.Trim().Length == 0)
                continue;

            if (text.Length > 0)
            {
                if (!EndsWithBatchSeparator(text, separator))
                    text.Append('\n').Append(separator);
                text.Append("\n\n");
            }

            text.Append(body);
        }

        if (text.Length > 0 && trailingNewLine)
            text.Append('\n');

        return text.ToString();
    }

    private static bool EndsWithBatchSeparator(System.Text.StringBuilder text, string separator)
    {
        int end = text.Length - 1;
        while (end >= 0 && (text[end] == '\n' || text[end] == '\r' || text[end] == ' ' || text[end] == '\t'))
            end--;
        if (end < 0)
            return false;

        int lineStart = end;
        while (lineStart > 0 && text[lineStart - 1] != '\n')
            lineStart--;

        int trimmedStart = lineStart;
        while (trimmedStart <= end && (text[trimmedStart] == ' ' || text[trimmedStart] == '\t'))
            trimmedStart++;

        int length = end - trimmedStart + 1;
        if (length != separator.Length)
            return false;

        for (int i = 0; i < length; i++)
        {
            if (char.ToUpperInvariant(text[trimmedStart + i]) != char.ToUpperInvariant(separator[i]))
                return false;
        }

        return true;
    }
}
