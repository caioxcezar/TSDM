using Avalonia.Input;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed partial class SqlEditor
{
    private bool _multipleCaretRendererInstalled;
    private MultipleCaretSelection? MultipleCarets => TextArea.Selection as MultipleCaretSelection;

    private void EnsureMultipleCaretRenderer()
    {
        if (_multipleCaretRendererInstalled)
            return;
        _multipleCaretRendererInstalled = true;

        TextArea.TextView.BackgroundRenderers.Add(new MultipleCaretRenderer(TextArea));
        bool wasActive = false;
        TextArea.SelectionChanged += (_, _) =>
        {
            bool active = MultipleCarets != null;
            if (wasActive || active)
                RedrawCarets();
            wasActive = active;
        };
        TextArea.GotFocus += (_, _) =>
        {
            if (MultipleCarets != null)
                RedrawCarets();
        };
        TextArea.LostFocus += (_, _) =>
        {
            if (MultipleCarets != null)
                RedrawCarets();
        };

        void RedrawCarets() => TextArea.TextView.InvalidateLayer(KnownLayer.Caret);
    }

    private void RegisterMultipleCarets(CommandScope focus)
    {
        focus.Register("NextCaret", () => AddMatchingCarets(all: false), CanAddMatchingCaret);
        focus.Register("AllCarets", () => AddMatchingCarets(all: true), CanAddMatchingCaret);
        focus.Register("RemoveCaret", RemoveLastCaret, () => MultipleCarets != null);
        focus.Register("MoveCaret", MoveLastCaretDown, () => GetMovedCaret() != null);
        focus.Register("RotateCaretDown", () => RotateCaret(1), () => MultipleCarets != null);
        focus.Register("RotateCaretUp", () => RotateCaret(-1), () => MultipleCarets != null);
    }

    private bool CanAddMatchingCaret() => CanEdit && Document.TextLength > 0 &&
        TextArea.Selection is not RectangleSelection && MultipleCarets?.Length != 0;

    private void AddMatchingCarets(bool all)
    {
        var current = MultipleCarets;
        bool wholeWord = current?.WholeWord ?? TextArea.Selection.IsEmpty;
        if (current == null && wholeWord)
            SelectCurrentWord();
        if (TextArea.Selection.IsEmpty)
            return;

        var active = current?.Ranges[current.Primary] ?? new SimpleSegment(SelectionStart, SelectionLength);
        if (active.Length == 0)
            return;

        var ranges = current?.Ranges.ToList() ?? [active];
        var text = Document.Text;
        var needle = Document.GetText(active);
        var ordered = ranges.OrderBy(range => range.Offset).ToArray();
        int next = ranges[^1].EndOffset;
        ranges.AddRange(all
            ? Matches(0, text.Length).ToArray()
            : Matches(next, text.Length).Concat(Matches(0, next)).Take(1).ToArray());

        IEnumerable<SimpleSegment> Matches(int start, int end)
        {
            int rangeIndex = 0;
            int offset = start;
            while (offset <= end - needle.Length)
            {
                offset = text.IndexOf(needle, offset, end - offset, StringComparison.Ordinal);
                if (offset < 0)
                    yield break;

                var match = new SimpleSegment(offset, needle.Length);
                while (rangeIndex < ordered.Length && ordered[rangeIndex].EndOffset <= offset &&
                    ordered[rangeIndex].Offset < offset)
                    rangeIndex++;

                if ((rangeIndex < ordered.Length && Overlaps(ordered[rangeIndex], match)) ||
                    (wholeWord && ((offset > 0 && IsSqlWordChar(text[offset - 1])) ||
                        (match.EndOffset < text.Length && IsSqlWordChar(text[match.EndOffset])))))
                {
                    offset++;
                    continue;
                }
                yield return match;
                offset = match.EndOffset;
            }
        }

        if (ranges.Count > 1)
        {
            EndTyping();
            DismissCompletion();
            EnsureMultipleCaretRenderer();
            MultipleCaretSelection.Set(TextArea, ranges, all ? current?.Primary ?? 0 : ranges.Count - 1, wholeWord);
        }
    }

    private static bool Overlaps(SimpleSegment left, SimpleSegment right) =>
        left.Offset == right.Offset || (left.Offset < right.EndOffset && right.Offset < left.EndOffset);

    private void RemoveLastCaret()
    {
        var selection = MultipleCarets!;
        var remaining = selection.Ranges.Take(selection.Ranges.Count - 1).ToArray();
        MultipleCaretSelection.Set(TextArea, remaining, Math.Min(selection.Primary, remaining.Length - 1), selection.WholeWord);
    }

    private SimpleSegment? GetMovedCaret()
    {
        if (MultipleCarets is not { } selection)
            return null;

        var last = selection.Ranges[^1];
        var start = Document.GetLocation(last.Offset);
        var end = Document.GetLocation(last.EndOffset);
        if (end.Line >= Document.LineCount)
            return null;

        int Move(TextLocation position)
        {
            var line = Document.GetLineByNumber(position.Line + 1);
            return line.Offset + Math.Min(position.Column - 1, line.Length);
        }

        int newStart = Move(start);
        var moved = new SimpleSegment(newStart, Move(end) - newStart);
        return selection.Ranges.Take(selection.Ranges.Count - 1).Any(range => Overlaps(range, moved)) ? null : moved;
    }

    private void MoveLastCaretDown()
    {
        if (MultipleCarets is not { } selection || GetMovedCaret() is not { } moved)
            return;
        var ranges = selection.Ranges.ToArray();
        ranges[^1] = moved;
        MultipleCaretSelection.Set(TextArea, ranges, selection.Primary, selection.WholeWord);
    }

    private void RotateCaret(int delta)
    {
        var selection = MultipleCarets!;
        var ordered = Enumerable.Range(0, selection.Ranges.Count)
            .OrderBy(i => selection.Ranges[i].Offset).ToArray();
        var index = Array.IndexOf(ordered, selection.Primary);
        MultipleCaretSelection.Set(TextArea, selection.Ranges, ordered[(index + delta + ordered.Length) % ordered.Length], selection.WholeWord);
    }

    private void DeleteAtCarets(bool backwards, bool byWord)
    {
        EndTyping();
        MultipleCarets?.Delete(backwards, byWord);
    }

    private bool HandleMultipleCaretKey(KeyEventArgs e)
    {
        if (MultipleCarets is not { } selection)
            return false;

        if (e.Key is Key.Back or Key.Delete && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Control)
            DeleteAtCarets(e.Key == Key.Back, e.KeyModifiers == KeyModifiers.Control);
        else if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.Tab)
        {
            EndTyping();
            if (e.Key == Key.Enter)
                selection.InsertNewLine();
            else
                selection.InsertTab();
        }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            TextArea.ClearSelection();
        else
            return false;

        return e.Handled = true;
    }
}
