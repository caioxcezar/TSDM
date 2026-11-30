using Avalonia;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>A fixed-width strip in the editor's left margin (QE-002 §4). The outlining strip
/// holds the outline boxes (Q-22).</summary>
internal sealed class EditorStripMargin : AbstractMargin
{
    public EditorStripMargin(string name, double width)
    {
        Name = name;
        Width = width;
    }

    protected override Size MeasureOverride(Size availableSize) => new(Width, 0);
}

/// <summary>Indicator margin (QE-002 §4, 16 px wide) rendering bookmark glyphs (Q-24) and
/// keeping bookmark line numbers synchronized as lines are inserted or removed.</summary>
internal sealed class BookmarkIndicatorMargin : AbstractMargin
{
    public static readonly StyledProperty<IBrush?> BookmarkBrushProperty =
        AvaloniaProperty.Register<BookmarkIndicatorMargin, IBrush?>(nameof(BookmarkBrush));

    public static readonly StyledProperty<IBrush?> BookmarkBorderBrushProperty =
        AvaloniaProperty.Register<BookmarkIndicatorMargin, IBrush?>(nameof(BookmarkBorderBrush));

    public static readonly StyledProperty<IBrush?> BookmarkDisabledBrushProperty =
        AvaloniaProperty.Register<BookmarkIndicatorMargin, IBrush?>(nameof(BookmarkDisabledBrush));

    private BookmarkStore? _store;
    private Func<string?>? _documentKeyProvider;
    private bool _subscribed;

    static BookmarkIndicatorMargin() =>
        AffectsRender<BookmarkIndicatorMargin>(BookmarkBrushProperty, BookmarkBorderBrushProperty, BookmarkDisabledBrushProperty);

    public BookmarkIndicatorMargin(double width)
    {
        Name = "IndicatorMargin";
        Width = width;
    }

    public IBrush? BookmarkBrush
    {
        get => GetValue(BookmarkBrushProperty);
        set => SetValue(BookmarkBrushProperty, value);
    }

    public IBrush? BookmarkBorderBrush
    {
        get => GetValue(BookmarkBorderBrushProperty);
        set => SetValue(BookmarkBorderBrushProperty, value);
    }

    public IBrush? BookmarkDisabledBrush
    {
        get => GetValue(BookmarkDisabledBrushProperty);
        set => SetValue(BookmarkDisabledBrushProperty, value);
    }

    internal bool IsSubscribedToStore => _subscribed;

    internal void Attach(BookmarkStore? store, Func<string?>? documentKeyProvider)
    {
        UnsubscribeFromStore();
        _store = store;
        _documentKeyProvider = documentKeyProvider;
        if (this.IsAttachedToVisualTree())
            SubscribeToStore();
        InvalidateVisual();
    }

    internal BookmarkEntry? GetBookmarkForLine(int lineNumber)
    {
        var key = _documentKeyProvider?.Invoke();
        return _store?.FindBookmarkAt(key, lineNumber);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SubscribeToStore();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnsubscribeFromStore();
        base.OnDetachedFromVisualTree(e);
    }

    private void SubscribeToStore()
    {
        if (_store != null && !_subscribed)
        {
            _store.Changed += StoreChanged;
            _subscribed = true;
        }
    }

    private void UnsubscribeFromStore()
    {
        if (_store != null && _subscribed)
        {
            _store.Changed -= StoreChanged;
            _subscribed = false;
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(Width, 0);

    protected override void OnDocumentChanged(TextDocument? oldDocument, TextDocument? newDocument)
    {
        if (oldDocument != null)
            oldDocument.Changed -= DocumentEdited;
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

    private void StoreChanged(object? sender, EventArgs e) => InvalidateVisual();

    private void Redraw(object? sender, EventArgs e) => InvalidateVisual();

    private void DocumentEdited(object? sender, DocumentChangeEventArgs e)
    {
        if (_store == null || Document is not { } document)
            return;
        var key = _documentKeyProvider?.Invoke();
        if (string.IsNullOrEmpty(key) || !_store.HasDocumentBookmarks(key))
            return;

        var linesRemoved = CountLineBreaks(e.RemovedText.Text);
        var linesInserted = CountLineBreaks(e.InsertedText.Text);
        if (linesRemoved == 0 && linesInserted == 0)
            return;

        var startLineObj = document.GetLineByOffset(Math.Min(e.Offset, document.TextLength));
        var startLine = startLineObj.LineNumber;
        // Inserting newline(s) at the very start of a line pushes that line down.
        if (linesRemoved == 0 && linesInserted > 0 && e.Offset == startLineObj.Offset)
            startLine = Math.Max(0, startLine - 1);

        _store.ApplyLineChange(key, startLine, linesRemoved, linesInserted);
    }

    private static int CountLineBreaks(string text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                count++;
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
            }
            else if (text[i] == '\n')
            {
                count++;
            }
        }
        return count;
    }

    public override void Render(DrawingContext context)
    {
        if (_store == null || TextView is not { VisualLinesValid: true } view)
            return;
        var key = _documentKeyProvider?.Invoke();
        if (string.IsNullOrEmpty(key) || !_store.HasDocumentBookmarks(key))
            return;

        var bookmarks = _store.GetDocumentBookmarks(key);
        if (bookmarks.Count == 0)
            return;

        var byLine = new Dictionary<int, BookmarkEntry>(bookmarks.Count);
        foreach (var bookmark in bookmarks)
            byLine.TryAdd(bookmark.LineNumber, bookmark);

        foreach (var visual in view.VisualLines)
        {
            var lineNumber = visual.FirstDocumentLine.LineNumber;
            if (!byLine.TryGetValue(lineNumber, out var bookmark))
                continue;

            var top = visual.VisualTop - view.VerticalOffset;
            var height = Math.Min(12, Math.Max(8, visual.Height - 4));
            var width = Math.Min(12, Math.Max(8, Bounds.Width - 4));
            var rect = new Rect((Bounds.Width - width) / 2, top + (visual.Height - height) / 2, width, height);
            var rounded = new RoundedRect(rect, 2);

            if (bookmark.IsEnabled)
            {
                if (BookmarkBrush is { } fill)
                {
                    var border = BookmarkBorderBrush != null ? new Pen(BookmarkBorderBrush, 1) : null;
                    context.DrawRectangle(fill, border, rounded);
                }
            }
            else if (BookmarkDisabledBrush is { } disabled)
            {
                var pen = new Pen(disabled, 1.2);
                context.DrawRectangle(null, pen, rounded);
            }
        }
    }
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
