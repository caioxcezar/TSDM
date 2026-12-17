using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace Tsdm.App;

/// <summary>A text area's ordered set of selections. The insertion order is independent of the primary caret.</summary>
internal sealed class MultipleCaretSelection : Selection
{
    private readonly TextArea _area;

    private MultipleCaretSelection(TextArea area, IReadOnlyList<SimpleSegment> ranges, int primary, bool wholeWord)
        : base(area)
    {
        _area = area;
        Ranges = ranges;
        Primary = primary;
        WholeWord = wholeWord;
    }

    internal IReadOnlyList<SimpleSegment> Ranges { get; }
    internal int Primary { get; }
    internal bool WholeWord { get; }
    private SimpleSegment PrimaryRange => Ranges[Primary];
    private TextDocument Document => _area.Document;

    public override TextViewPosition StartPosition => Position(PrimaryRange.Offset);
    public override TextViewPosition EndPosition => Position(PrimaryRange.EndOffset);
    public override IEnumerable<SelectionSegment> Segments => Ranges.OrderBy(range => range.Offset)
        .Select(range => new SelectionSegment(range.Offset, range.EndOffset));
    public override ISegment SurroundingSegment
    {
        get
        {
            int start = Ranges.Min(range => range.Offset);
            return new SimpleSegment(start, Ranges.Max(range => range.EndOffset) - start);
        }
    }

    public override bool EnableVirtualSpace => false;
    public override int Length => Ranges.Sum(range => range.Length);
    public override bool Contains(int offset) => Ranges.Any(range => range.Offset <= offset && offset <= range.EndOffset);

    public override string GetText() =>
        string.Join(Environment.NewLine, Segments.Where(segment => segment.Length > 0).Select(Document.GetText));

    public override Selection SetEndpoint(TextViewPosition endPosition) =>
        Create(_area, PrimaryRange.Offset, Document.GetOffset(endPosition.Location));

    public override Selection StartSelectionOrSetEndpoint(TextViewPosition startPosition, TextViewPosition endPosition) =>
        Create(_area, Document.GetOffset(startPosition.Location), Document.GetOffset(endPosition.Location));

    public override Selection UpdateOnDocumentChange(DocumentChangeEventArgs e)
    {
        var updated = Ranges.Select(range =>
        {
            int start = e.GetNewOffset(range.Offset, AnchorMovementType.AfterInsertion);
            int end = e.GetNewOffset(range.EndOffset, AnchorMovementType.BeforeInsertion);
            return new SimpleSegment(start, Math.Max(0, end - start));
        }).ToArray();
        return new MultipleCaretSelection(_area, updated, Primary, WholeWord);
    }

    public override void ReplaceSelectionWithText(string newText) => Replace(Ranges, _ => newText);

    internal void InsertTab() => Replace(Ranges,
        range => _area.Options.GetIndentationString(Document.GetLocation(range.Offset).Column));

    internal void InsertNewLine() => Replace(Ranges,
        range => TextUtilities.GetNewLineFromDocument(Document, Document.GetLineByOffset(range.Offset).LineNumber),
        indentNewLines: true);

    internal void Delete(bool backwards, bool byWord)
    {
        var direction = backwards ? LogicalDirection.Backward : LogicalDirection.Forward;
        var mode = byWord ? CaretPositioningMode.WordStart : CaretPositioningMode.Normal;
        var deletions = Ranges.Select(range =>
        {
            if (range.Length != 0)
                return range;
            int end = TextUtilities.GetNextCaretPosition(Document, range.Offset, direction, mode);
            return end < 0 ? range : new SimpleSegment(Math.Min(range.Offset, end), Math.Abs(end - range.Offset));
        }).ToArray();
        Replace(deletions, _ => string.Empty);
    }

    private void Replace(IReadOnlyList<SimpleSegment> targets, Func<SimpleSegment, string> replacement, bool indentNewLines = false)
    {
        var offsets = new int[targets.Count];
        int delta = 0;
        var edits = new List<(SimpleSegment Range, string Text)>();
        foreach (int index in Enumerable.Range(0, targets.Count).OrderBy(i => targets[i].Offset))
        {
            var target = targets[index];
            if (edits.Count > 0 && (target.Offset < edits[^1].Range.EndOffset || target.Offset == edits[^1].Range.Offset))
            {
                var (last, lastText) = edits[^1];
                int extra = Math.Max(0, target.EndOffset - last.EndOffset);
                edits[^1] = (new SimpleSegment(last.Offset, last.Length + extra), lastText);
                delta -= extra;
                offsets[index] = last.EndOffset + delta + extra;
                continue;
            }

            string text = replacement(target);
            offsets[index] = target.Offset + delta + text.Length;
            delta += text.Length - target.Length;
            edits.Add((target, text));
        }

        using (Document.RunUpdate())
        {
            for (int i = edits.Count - 1; i >= 0; i--)
            {
                var (edit, text) = edits[i];
                if (edit.Length != 0 || text.Length != 0)
                    Document.Replace(edit.Offset, edit.Length, text);
            }

            if (indentNewLines && _area.IndentationStrategy is { } strategy)
            {
                var anchors = offsets.Select(offset =>
                {
                    var anchor = Document.CreateAnchor(offset);
                    anchor.MovementType = AnchorMovementType.AfterInsertion;
                    anchor.SurviveDeletion = true;
                    return anchor;
                }).ToArray();
                foreach (var anchor in anchors.OrderBy(anchor => anchor.Offset).DistinctBy(anchor => anchor.Line))
                    strategy.IndentLine(Document, Document.GetLineByNumber(anchor.Line));
                offsets = anchors.Select(anchor => anchor.Offset).ToArray();
            }

            var carets = offsets.Distinct().Select(offset => new SimpleSegment(offset, 0)).ToArray();
            Set(_area, carets, Array.FindIndex(carets, caret => caret.Offset == offsets[Primary]));
        }
    }

    internal static void Set(TextArea area, IReadOnlyList<SimpleSegment> ranges, int primary, bool wholeWord = false)
    {
        using var allowCaret = area.AllowCaretOutsideSelection();
        var active = ranges[primary];
        area.Selection = ranges.Count > 1
            ? new MultipleCaretSelection(area, ranges, primary, wholeWord)
            : Create(area, active.Offset, active.EndOffset);
        area.Caret.Offset = active.EndOffset;
        area.Caret.BringCaretToView();
    }

    private TextViewPosition Position(int offset) => new(Document.GetLocation(offset));

    public override bool Equals(object? obj) => ReferenceEquals(this, obj);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
}

internal sealed class MultipleCaretRenderer(TextArea area) : IBackgroundRenderer
{
    public KnownLayer Layer => KnownLayer.Caret;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!area.IsFocused || area.Selection is not MultipleCaretSelection selection || !textView.VisualLinesValid)
            return;

        var brush = area.CaretBrush ?? textView.GetValue(TextBlock.ForegroundProperty);
        if (brush == null)
            return;

        for (int i = 0; i < selection.Ranges.Count; i++)
        {
            if (i == selection.Primary)
                continue;

            var location = area.Document.GetLocation(selection.Ranges[i].EndOffset);
            if (textView.GetVisualLine(location.Line) is null)
                continue;

            var position = new TextViewPosition(location);
            var top = textView.GetVisualPosition(position, VisualYPosition.LineTop) - textView.ScrollOffset;
            var bottom = textView.GetVisualPosition(position, VisualYPosition.LineBottom) - textView.ScrollOffset;
            drawingContext.DrawRectangle(brush, null, new Rect(top.X, top.Y, 1, bottom.Y - top.Y));
        }
    }
}
