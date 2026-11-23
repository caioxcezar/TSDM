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
}
