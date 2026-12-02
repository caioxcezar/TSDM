namespace Tsdm.Core;

public enum WindowDocumentSortColumn
{
    None,
    Name,
    Path
}

public sealed record WindowDocumentItem(
    string Id,
    string Name,
    string Path,
    bool IsActive,
    bool IsModified,
    bool CanSave,
    int OriginalIndex);

public readonly record struct WindowDialogButtonState(
    bool CanActivate,
    bool CanSave,
    bool CanClose);

/// <summary>Pure formatting, slicing, sorting and selection rules for the Window menu and Windows dialog (SH-002 §6).</summary>
public static class WindowDocumentList
{
    public const int MinMenuItems = 1;
    public const int MaxMenuItems = 24;
    public const int DefaultMaxMenuTitleLength = 60;
    private const string Ellipsis = "...";

    public static int ClampMenuItemCount(int count) => Math.Clamp(count, MinMenuItems, MaxMenuItems);

    public static string ElideMiddle(string? title, int maxLength = DefaultMaxMenuTitleLength)
    {
        if (string.IsNullOrEmpty(title))
            return string.Empty;
        if (maxLength <= 0)
            return string.Empty;
        if (title.Length <= maxLength)
            return title;
        if (maxLength <= Ellipsis.Length)
            return title[..maxLength];

        var available = maxLength - Ellipsis.Length;
        var headLength = (available + 1) / 2;
        var tailLength = available / 2;
        return string.Concat(title.AsSpan(0, headLength), Ellipsis, title.AsSpan(title.Length - tailLength));
    }

    public static string FormatMenuHeader(int oneBasedIndex, string? title, int maxLength = DefaultMaxMenuTitleLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(oneBasedIndex, 1);
        var elided = ElideMiddle(title, maxLength);
        var escaped = elided.Replace("_", "__", StringComparison.Ordinal);
        return oneBasedIndex <= 9
            ? $"_{oneBasedIndex} {escaped}"
            : $"{oneBasedIndex} {escaped}";
    }

    public static IReadOnlyList<T> SelectMenuItems<T>(IReadOnlyList<T> documents, int maxItems)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var limit = ClampMenuItemCount(maxItems);
        if (documents.Count <= limit)
            return documents;

        var slice = new T[limit];
        for (var i = 0; i < limit; i++)
            slice[i] = documents[i];
        return slice;
    }

    public static IReadOnlyList<WindowDocumentItem> SortDialogItems(
        IReadOnlyList<WindowDocumentItem> items,
        WindowDocumentSortColumn column,
        bool descending)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count <= 1)
            return items;

        IEnumerable<WindowDocumentItem> ordered = column switch
        {
            WindowDocumentSortColumn.Name => descending
                ? items.OrderByDescending(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(i => i.OriginalIndex)
                : items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(i => i.OriginalIndex),
            WindowDocumentSortColumn.Path => descending
                ? items.OrderByDescending(i => i.Path, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(i => i.OriginalIndex)
                : items.OrderBy(i => i.Path, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(i => i.OriginalIndex),
            _ => items.OrderBy(i => i.OriginalIndex)
        };

        return ordered.ToArray();
    }

    public static WindowDialogButtonState ComputeButtonState(IReadOnlyList<WindowDocumentItem> selected)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return new WindowDialogButtonState(
            CanActivate: selected.Count == 1,
            CanSave: selected.Any(item => item.CanSave),
            CanClose: selected.Count > 0);
    }
}
