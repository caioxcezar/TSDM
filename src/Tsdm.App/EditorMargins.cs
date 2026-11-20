using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace Tsdm.App;

/// <summary>A fixed-width strip in the editor's left margin (QE-002 §4). The indicator strip
/// holds bookmark glyphs (Q-24); the outlining strip holds the outline boxes (Q-22).</summary>
internal sealed class EditorStripMargin : AbstractMargin
{
    public EditorStripMargin(string name, double width)
    {
        Name = name;
        Width = width;
    }

    protected override Size MeasureOverride(Size availableSize) => new(Width, 0);
}

/// <summary>Change bar (QE-002 §4, Track changes): lines edited since the last save are marked
/// with <c>ChangeBarUnsavedBrush</c>, and edited lines that have been saved with
/// <c>ChangeBarSavedBrush</c> †.</summary>
internal sealed class ChangeBarMargin : AbstractMargin
{
    internal const double BarWidth = 4;

    public static readonly StyledProperty<IBrush?> UnsavedBrushProperty =
        AvaloniaProperty.Register<ChangeBarMargin, IBrush?>(nameof(UnsavedBrush));

    public static readonly StyledProperty<IBrush?> SavedBrushProperty =
        AvaloniaProperty.Register<ChangeBarMargin, IBrush?>(nameof(SavedBrush));

    private readonly Dictionary<DocumentLine, LineChange> _lines = [];
    private bool _isTracking = true;

    static ChangeBarMargin() =>
        AffectsRender<ChangeBarMargin>(UnsavedBrushProperty, SavedBrushProperty);

    public ChangeBarMargin()
    {
        Name = "ChangeBar";
        Width = BarWidth;
    }

    public IBrush? UnsavedBrush
    {
        get => GetValue(UnsavedBrushProperty);
        set => SetValue(UnsavedBrushProperty, value);
    }

    public IBrush? SavedBrush
    {
        get => GetValue(SavedBrushProperty);
        set => SetValue(SavedBrushProperty, value);
    }

    /// <summary>When off, the bar is hidden and edits are not recorded.</summary>
    public bool IsTracking
    {
        get => _isTracking;
        set
        {
            _isTracking = IsVisible = value;
            if (!value)
                Reset();
        }
    }

    public LineChange GetChange(int lineNumber)
    {
        var line = Document?.GetLineByNumber(lineNumber);
        return line != null && _lines.TryGetValue(line, out var change) ? change : LineChange.None;
    }

    /// <summary>Turns the unsaved marks into saved marks.</summary>
    public void MarkSaved()
    {
        foreach (var line in _lines.Keys.ToArray())
        {
            if (line.IsDeleted)
                _lines.Remove(line);
            else
                _lines[line] = LineChange.Saved;
        }
        InvalidateVisual();
    }

    /// <summary>Clears all marks, for example after loading a file.</summary>
    public void Reset()
    {
        _lines.Clear();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(Width, 0);

    protected override void OnDocumentChanged(TextDocument? oldDocument, TextDocument? newDocument)
    {
        if (oldDocument != null)
            oldDocument.Changed -= DocumentEdited;
        _lines.Clear();
        base.OnDocumentChanged(oldDocument, newDocument);
        if (newDocument != null)
            newDocument.Changed += DocumentEdited;
        InvalidateVisual();
    }

    protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
    {
        if (oldTextView != null)
            oldTextView.ScrollOffsetChanged -= Redraw;
        base.OnTextViewChanged(oldTextView, newTextView);
        if (newTextView != null)
            newTextView.ScrollOffsetChanged += Redraw;
    }

    private void Redraw(object? sender, EventArgs e) => InvalidateVisual();

    private void DocumentEdited(object? sender, DocumentChangeEventArgs e)
    {
        if (!_isTracking || Document is not { } document)
            return;
        var first = document.GetLineByOffset(Math.Min(e.Offset, document.TextLength));
        var last = document.GetLineByOffset(Math.Min(e.Offset + e.InsertionLength, document.TextLength));
        for (var line = first; line != null; line = line.NextLine)
        {
            _lines[line] = LineChange.Unsaved;
            if (line == last)
                break;
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (TextView is not { VisualLinesValid: true } view || _lines.Count == 0)
            return;
        foreach (var visual in view.VisualLines)
        {
            var change = LineChange.None;
            for (var line = visual.FirstDocumentLine; line != null; line = line.NextLine)
            {
                if (_lines.TryGetValue(line, out var mark) && mark > change)
                    change = mark;
                if (line == visual.LastDocumentLine)
                    break;
            }
            var brush = change switch
            {
                LineChange.Unsaved => UnsavedBrush,
                LineChange.Saved => SavedBrush,
                _ => null
            };
            if (brush != null)
                context.FillRectangle(brush, new Rect(0, visual.VisualTop - view.VerticalOffset, Bounds.Width, visual.Height));
        }
    }
}

internal enum LineChange { None, Saved, Unsaved }
