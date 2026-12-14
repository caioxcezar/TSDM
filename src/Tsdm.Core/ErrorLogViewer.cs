using System.Globalization;

namespace Tsdm.Core;

/// <summary>One row returned by <c>xp_readerrorlog</c> (OE-004 §9).</summary>
public sealed record ErrorLogEntry(DateTime LogDate, string ProcessInfo, string Text);

/// <summary>Formats and filters a database engine error log for the read-only viewer tab (OE-004 §6.11).</summary>
public static class ErrorLogViewer
{
    /// <summary>Timestamp layout of each viewer line.</summary>
    public const string DateFormat = "yyyy-MM-dd HH:mm:ss.ff";

    /// <summary>Returns the archive number <c>xp_readerrorlog</c> expects for an error log node (0 = current).</summary>
    public static int? GetArchiveNumber(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind == ObjectExplorerNodeKind.ErrorLog ? node.ObjectId ?? 0 : null;
    }

    /// <summary>Formats one entry as <c>date  source  message</c>.</summary>
    public static string FormatEntry(ErrorLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return string.Create(CultureInfo.InvariantCulture,
            $"{entry.LogDate.ToString(DateFormat, CultureInfo.InvariantCulture)}  {entry.ProcessInfo}  {entry.Text}");
    }

    /// <summary>Keeps entries whose date, source or message contains <paramref name="filter"/>, ignoring case.
    /// A blank filter keeps every entry.</summary>
    public static IReadOnlyList<ErrorLogEntry> Filter(IReadOnlyList<ErrorLogEntry> entries, string? filter)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var term = filter?.Trim();
        if (string.IsNullOrEmpty(term))
            return entries;
        return entries.Where(entry => FormatEntry(entry).Contains(term, StringComparison.CurrentCultureIgnoreCase)).ToArray();
    }

    /// <summary>Formats the entries as the viewer text, one entry per line.</summary>
    public static string FormatText(IEnumerable<ErrorLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return string.Join('\n', entries.Select(FormatEntry));
    }
}
