namespace Tsdm.Core;

/// <summary>A row of the snippet picker: a folder at the first level, a snippet inside a folder.</summary>
public sealed record CodeSnippetPickerItem(string Label, CodeSnippetFolder? Folder, CodeSnippet? Snippet)
{
    public bool IsFolder => Folder is not null;
}

/// <summary>P2-007 §4 / §5 inline snippet picker state: folder list, drill-in breadcrumb, type-to-filter,
/// Backspace on an empty filter goes up a level. Free of UI types so the popup only renders it.</summary>
public sealed class CodeSnippetPicker
{
    private readonly IReadOnlyList<CodeSnippetFolder> _folders;
    private readonly Func<CodeSnippet, bool> _accepts;

    /// <param name="library">Folders to offer.</param>
    /// <param name="accepts">Which snippets this picker lists (Insert Snippet: expansion snippets).</param>
    public CodeSnippetPicker(CodeSnippetLibrary library, Func<CodeSnippet, bool>? accepts = null)
    {
        _accepts = accepts ?? (snippet => snippet.IsExpansion);
        // Empty shipped folders are hidden; the user folder is always offered (P2-007 §4).
        _folders = library.Folders
            .Select(folder => folder with { Snippets = folder.Snippets.Where(_accepts).ToList() })
            .Where(folder => folder.Snippets.Count > 0 || !folder.IsShipped)
            .ToList();
        Refresh();
    }

    /// <summary>The folder drilled into, or null at the first level.</summary>
    public CodeSnippetFolder? Folder { get; private set; }

    public string Filter { get; private set; } = string.Empty;

    public IReadOnlyList<CodeSnippetPickerItem> Items { get; private set; } = [];

    public int SelectedIndex { get; private set; } = -1;

    public CodeSnippetPickerItem? SelectedItem =>
        SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex] : null;

    /// <summary>The breadcrumb after the prompt, e.g. <c>Table &gt; </c> (P2-007 §4).</summary>
    public string Breadcrumb => Folder is null ? string.Empty : Folder.Name + " > ";

    public event EventHandler? Changed;

    public void TypeText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;
        Filter += text;
        Refresh();
    }

    /// <summary>Deletes one filter character, or goes up a level when the filter is empty.</summary>
    public void Backspace()
    {
        if (Filter.Length > 0)
            Filter = Filter[..^1];
        else if (Folder is not null)
            Folder = null;
        else
            return;
        Refresh();
    }

    public void MoveSelection(int delta)
    {
        if (Items.Count == 0)
            return;
        SelectedIndex = Math.Clamp((SelectedIndex < 0 ? 0 : SelectedIndex) + delta, 0, Items.Count - 1);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Select(int index)
    {
        if (index < 0 || index >= Items.Count || index == SelectedIndex)
            return;
        SelectedIndex = index;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Enter / Tab: drills into a selected folder (returns null) or returns the selected snippet.</summary>
    public CodeSnippet? Commit()
    {
        switch (SelectedItem)
        {
            case { Folder: { } folder }:
                Folder = folder;
                Filter = string.Empty;
                Refresh();
                return null;
            case { Snippet: { } snippet }:
                return snippet;
            default:
                return null;
        }
    }

    private void Refresh()
    {
        IEnumerable<CodeSnippetPickerItem> all = Folder is null
            ? _folders.Select(folder => new CodeSnippetPickerItem(folder.Name, folder, null))
            : Folder.Snippets.Select(snippet => new CodeSnippetPickerItem(snippet.Title, null, snippet));
        Items = all.Where(item => item.Label.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)).ToList();

        var prefix = Items.ToList().FindIndex(item => item.Label.StartsWith(Filter, StringComparison.CurrentCultureIgnoreCase));
        SelectedIndex = Items.Count == 0 ? -1 : Math.Max(prefix, 0);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
