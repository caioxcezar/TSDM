using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.Document;
using AvaloniaEdit.Snippets;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>P2-007 Insert Snippet: the inline picker, one-undo-step expansion and linked placeholders.</summary>
internal sealed partial class SqlEditor
{
    private static readonly Lazy<string> UserSnippetRoot = new(() => CodeSnippetLibrary.UserRoot(AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable)));

    private SnippetPickerPopup _snippetPopup = null!;
    private CodeSnippetPicker? _snippetPicker;
    private InsertionContext? _snippetSession;

    /// <summary>Supplies the snippet folders each time the picker opens, so new user files show up.</summary>
    internal Func<CodeSnippetLibrary> SnippetLibraryProvider { get; set; } =
        () => CodeSnippetLibrary.Load(UserSnippetRoot.Value);

    /// <summary>P2-007 §4 picker popup; its host adds <see cref="SnippetPickerPopup.Popup"/> beside the editor.</summary>
    internal SnippetPickerPopup SnippetPopup => _snippetPopup;
    internal CodeSnippetPicker? SnippetPicker => _snippetPopup.IsOpen ? _snippetPicker : null;

    /// <summary>True while inserted placeholders are live (Tab / Shift+Tab move between them).</summary>
    internal bool IsSnippetPlaceholderModeActive => _snippetSession != null;

    /// <summary>Editable placeholder segments of the live snippet, in document order.</summary>
    internal IReadOnlyList<ISegment> SnippetPlaceholderSegments => _snippetSession is { } session
        ? EditableElements(session).Select(element => element.Segment!).ToList()
        : [];

    private void InstallSnippetHandlers()
    {
        _snippetPopup = new SnippetPickerPopup(_language, TextArea.TextView);
        _snippetPopup.ItemActivated += (_, _) => CommitSnippetPicker();
        AddHandler(TextInputEvent, (_, e) =>
        {
            if (SnippetPicker is not { } picker || string.IsNullOrEmpty(e.Text))
                return;
            picker.TypeText(e.Text);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        TextArea.Caret.PositionChanged += (_, _) =>
        {
            if (_snippetPopup.IsOpen)
                DismissSnippetPicker();
        };
        TextArea.LostFocus += (_, _) => DismissSnippetPicker();
        DocumentChanged += (_, _) =>
        {
            DismissSnippetPicker();
            EndSnippetPlaceholders();
        };
    }

    /// <summary>Edit ▸ IntelliSense ▸ Insert Snippet... (Ctrl+K, Ctrl+X): opens the folder list at the caret.</summary>
    internal void ShowSnippetPicker()
    {
        if (!CanEdit)
            return;
        DismissCompletion();
        DismissQuickInfo();
        DismissParameterInfo();
        _snippetPicker = new CodeSnippetPicker(SnippetLibraryProvider());
        _snippetPopup.Show(_snippetPicker, GetCaretVisualRect());
        TextArea.Focus();
    }

    /// <summary>Edit ▸ IntelliSense ▸ Surround With... (Ctrl+K, Ctrl+S): lists the surround-with snippets; the chosen
    /// one wraps the selected lines (P2-007 §7.2).</summary>
    internal void ShowSurroundWithPicker()
    {
        if (!CanEdit)
            return;
        DismissCompletion();
        DismissQuickInfo();
        DismissParameterInfo();
        _snippetPicker = CodeSnippetPicker.ForSurroundWith(SnippetLibraryProvider());
        _snippetPopup.Show(_snippetPicker, GetCaretVisualRect());
        TextArea.Focus();
    }

    /// <summary>Wraps the lines the selection touches (the caret line when nothing is selected) in
    /// <paramref name="snippet"/>: the block starts at the first line's indentation and the lines move one level in.
    /// A selection ending at the start of a line leaves that line out. One undo step (P2-007 §7.2, §7.6).</summary>
    internal void SurroundSelection(CodeSnippet snippet)
    {
        if (!CanEdit || Document is not { } document)
            return;
        var selection = TextArea.Selection.IsEmpty ? null : TextArea.Selection.SurroundingSegment;
        var first = document.GetLineByOffset(selection?.Offset ?? CaretOffset);
        var last = document.GetLineByOffset(selection?.EndOffset ?? CaretOffset);
        if (selection is not null && last.LineNumber > first.LineNumber && selection.EndOffset == last.Offset)
            last = last.PreviousLine;
        var indent = TextUtilities.GetWhitespaceAfter(document, first.Offset);
        var lines = document.GetText(first.Offset, last.EndOffset - first.Offset);
        var unit = Options.ConvertTabsToSpaces ? new string(' ', Options.IndentationSize) : "\t";
        var selected = CodeSnippetSurround.Reindent(lines, unit);
        InsertSnippetAt(snippet, indent.EndOffset, last.EndOffset, selected);
    }

    internal void DismissSnippetPicker()
    {
        _snippetPopup.Hide();
        _snippetPicker = null;
    }

    /// <summary>Picker keys (P2-007 §5) and placeholder keys (Tab, Shift+Tab, Enter, Esc). Runs ahead of
    /// shortcut dispatch so Tab moves between placeholders instead of indenting.</summary>
    internal bool TryHandleSnippetKeyDown(KeyEventArgs e)
    {
        if (SnippetPicker is { } picker)
            return HandlePickerKey(picker, e);
        if (_snippetSession is { } session)
            return HandlePlaceholderKey(session, e);
        return false;
    }

    private bool HandlePickerKey(CodeSnippetPicker picker, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None && e.KeyModifiers != KeyModifiers.Shift)
            return false;
        switch (e.Key)
        {
            case Key.Escape:
                DismissSnippetPicker();
                break;
            case Key.Enter or Key.Tab when e.KeyModifiers == KeyModifiers.None:
                CommitSnippetPicker();
                break;
            case Key.Back:
                picker.Backspace();
                break;
            case Key.Up:
                picker.MoveSelection(-1);
                break;
            case Key.Down:
                picker.MoveSelection(1);
                break;
            case Key.PageUp:
                picker.MoveSelection(-8);
                break;
            case Key.PageDown:
                picker.MoveSelection(8);
                break;
            default:
                return false;
        }
        e.Handled = true;
        return true;
    }

    private void CommitSnippetPicker()
    {
        var surround = _snippetPicker?.IsSurroundWith == true;
        if (_snippetPicker?.Commit() is { } snippet)
        {
            DismissSnippetPicker();
            if (surround)
                SurroundSelection(snippet);
            else
                InsertSnippet(snippet);
        }
    }

    /// <summary>Inserts <paramref name="snippet"/> at the caret (replacing a selection) as one undo step,
    /// indenting continuation lines to the caret column, then enters placeholder mode (P2-007 §7.1, §7.6).</summary>
    internal void InsertSnippet(CodeSnippet snippet)
    {
        if (!CanEdit || Document is null)
            return;
        var start = TextArea.Selection.IsEmpty ? CaretOffset : TextArea.Selection.SurroundingSegment.Offset;
        var end = TextArea.Selection.IsEmpty ? CaretOffset : TextArea.Selection.SurroundingSegment.EndOffset;
        InsertSnippetAt(snippet, start, end, selected: null);
    }

    /// <summary>Replaces <paramref name="start"/>..<paramref name="end"/> with the snippet; <paramref name="selected"/>
    /// fills <c>$selected$</c> (Surround With) and is dropped for an expansion.</summary>
    private void InsertSnippetAt(CodeSnippet snippet, int start, int end, string? selected)
    {
        if (Document is not { } document)
            return;

        EndSnippetPlaceholders();
        EndTyping();
        _typing.Break();

        var line = document.GetLineByOffset(start);
        var lineIndent = TextUtilities.GetWhitespaceAfter(document, line.Offset);
        var beforeCaret = document.GetText(line.Offset, start - line.Offset);
        // InsertionContext repeats the line's indentation after each break; pad the rest of the way to the caret.
        var padding = beforeCaret.Length > lineIndent.Length
            ? new string(' ', VisualWidth(beforeCaret) - VisualWidth(document.GetText(lineIndent)))
            : string.Empty;

        var body = BuildSnippet(snippet, padding, selected);
        using (document.RunUpdate())
        {
            if (end > start)
                document.Remove(start, end - start);
            TextArea.ClearSelection();
            var context = new InsertionContext(TextArea, start);
            body.Insert(context);
            context.Deactivated += (_, _) =>
            {
                if (ReferenceEquals(_snippetSession, context))
                    _snippetSession = null;
            };
            // Raising completion deactivates a snippet without editable fields, which clears the session again.
            _snippetSession = context;
            context.RaiseInsertionCompleted(EventArgs.Empty);
        }

        if (_snippetSession is not { } session)
            return;
        SelectPlaceholder(EditableElements(session).First());
        TextArea.Focus();
    }

    private int VisualWidth(string text)
    {
        var width = 0;
        foreach (var character in text)
            width = character == '\t' ? width + Options.IndentationSize - width % Options.IndentationSize : width + 1;
        return width;
    }

    internal void EndSnippetPlaceholders()
    {
        var session = _snippetSession;
        _snippetSession = null;
        session?.Deactivate(new SnippetEventArgs(DeactivateReason.Unknown));
    }

    private bool HandlePlaceholderKey(InsertionContext session, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Tab when e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift:
                MovePlaceholder(session, backwards: e.KeyModifiers == KeyModifiers.Shift);
                break;
            case Key.Escape when e.KeyModifiers == KeyModifiers.None:
                FinishPlaceholders(session, DeactivateReason.EscapePressed);
                break;
            case Key.Enter when e.KeyModifiers == KeyModifiers.None:
                FinishPlaceholders(session, DeactivateReason.ReturnPressed);
                break;
            default:
                return false;
        }
        e.Handled = true;
        return true;
    }

    private void FinishPlaceholders(InsertionContext session, DeactivateReason reason)
    {
        _snippetSession = null;
        TextArea.ClearSelection();
        session.Deactivate(new SnippetEventArgs(reason));
    }

    private void MovePlaceholder(InsertionContext session, bool backwards)
    {
        var elements = EditableElements(session).ToList();
        if (elements.Count == 0)
            return;
        var caret = CaretOffset;
        var current = elements.FindIndex(element =>
            element.Segment!.Offset <= caret && caret <= element.Segment.EndOffset);
        int next;
        if (current >= 0)
            next = (current + (backwards ? -1 : 1) + elements.Count) % elements.Count;
        else if (backwards)
            next = elements.FindLastIndex(element => element.Segment!.EndOffset < caret) is var before and >= 0 ? before : elements.Count - 1;
        else
            next = elements.FindIndex(element => element.Segment!.Offset > caret) is var after and >= 0 ? after : 0;
        SelectPlaceholder(elements[next]);
    }

    private void SelectPlaceholder(IActiveElement element)
    {
        var segment = element.Segment!;
        Select(segment.Offset, segment.Length);
        CaretOffset = segment.EndOffset;
    }

    private static IEnumerable<IActiveElement> EditableElements(InsertionContext session) =>
        session.ActiveElements.Where(element => element.IsEditable && element.Segment != null)
            .OrderBy(element => element.Segment!.Offset);

    /// <summary>Maps a parsed body to AvaloniaEdit snippet elements: the first occurrence of each literal is the
    /// replaceable field and later occurrences are bound to it, so typing updates them together.</summary>
    private static Snippet BuildSnippet(CodeSnippet snippet, string padding, string? selected)
    {
        var result = new Snippet();
        var fields = new Dictionary<string, SnippetReplaceableTextElement>(StringComparer.Ordinal);
        foreach (var part in snippet.ParseBody())
        {
            switch (part)
            {
                case CodeSnippetPart.Text text:
                    result.Elements.Add(new SnippetTextElement
                    {
                        Text = padding.Length == 0 ? text.Value : text.Value.Replace("\n", "\n" + padding, StringComparison.Ordinal)
                    });
                    break;
                case CodeSnippetPart.Field field when fields.TryGetValue(field.Literal.Id, out var target):
                    result.Elements.Add(new SnippetBoundElement { TargetElement = target });
                    break;
                case CodeSnippetPart.Field field:
                    var element = new SnippetReplaceableTextElement { Text = field.Literal.Default };
                    fields[field.Literal.Id] = element;
                    result.Elements.Add(element);
                    break;
                case CodeSnippetPart.End:
                    result.Elements.Add(new SnippetCaretElement());
                    break;
                case CodeSnippetPart.Selected when !string.IsNullOrEmpty(selected):
                    result.Elements.Add(new SnippetTextElement
                    {
                        Text = padding.Length == 0 ? selected : selected.Replace("\n", "\n" + padding, StringComparison.Ordinal)
                    });
                    break;
                default:
                    // $selected$ only carries text for Surround With; an expansion drops it.
                    break;
            }
        }
        return result;
    }
}
