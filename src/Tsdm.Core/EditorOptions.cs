namespace Tsdm.Core;

/// <summary>Query editor view options with the QE-002 §5 defaults (captured 22.12). The Options
/// pages and view commands replace the record; editors apply it as a whole.</summary>
public sealed record EditorOptions
{
    public static EditorOptions Default { get; } = new();

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Line numbers.</summary>
    public bool LineNumbers { get; init; } = true;

    /// <summary>Off: the caret wraps from the end of a line to the start of the next.</summary>
    public bool VirtualSpace { get; init; }

    public int TabSize { get; init; } = 4;

    public int IndentSize { get; init; } = 4;

    /// <summary>Tab character <c>Keep tabs</c> (false) or <c>Insert spaces</c> (true).</summary>
    public bool InsertSpaces { get; init; }

    /// <summary>Text Editor ▸ General ▸ Cut or Copy the current line without selection.</summary>
    public bool CutCopyWholeLine { get; init; } = true;

    public bool DragDropEditing { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Track changes (the change bar).</summary>
    public bool TrackChanges { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Display ▸ Highlight current line.</summary>
    public bool HighlightCurrentLine { get; init; } = true;
}
