using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class EditorOutlining
{
    private readonly SqlEditor _editor;
    private readonly SettingsStore? _settings;
    private readonly FoldingElementGenerator _generator = new();
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _previewTimer = new();
    private TextDocument? _document;
    private FoldingSection? _preview;
    private bool _canToggle;
    private bool _stopped;
    private int _revision;
    private bool _scanning;

    public EditorOutlining(SqlEditor editor, Localizer language, SettingsStore? settings)
    {
        _editor = editor;
        _settings = settings;
        Margin = new OutlineMargin(language, Toggle) { Name = "OutliningMargin", Width = SqlEditor.OutliningMarginWidth };
        Margin.Bind(FoldingMargin.FoldingMarkerBackgroundBrushProperty, Margin.GetResourceObservable("DockThemeControlBackgroundBrush"));
        Margin.Bind(FoldingMargin.SelectedFoldingMarkerBackgroundBrushProperty, Margin.GetResourceObservable("DockThemeControlBackgroundBrush"));
        Margin.Bind(FoldingMargin.SelectedFoldingMarkerBrushProperty, Margin.GetResourceObservable("SystemControlForegroundBaseHighBrush"));
        var view = editor.TextArea.TextView;
        ToolTip.SetServiceEnabled(view, false);
        _previewTimer.Tick += (_, _) =>
        {
            _previewTimer.Stop();
            ToolTip.SetIsOpen(view, true);
        };
        view.ScrollOffsetChanged += (_, _) => ClearPreview();
        view.ElementGenerators.Insert(0, _generator);
        view.PointerMoved += PreviewPointerMoved;
        view.PointerExited += (_, _) => ClearPreview();
        editor.DocumentChanged += (_, _) => Schedule();
        editor.TextChanged += (_, _) => Schedule();
        editor.AttachedToVisualTree += (_, _) => Schedule();
        editor.DetachedFromVisualTree += (_, _) =>
        {
            _updateTimer.Stop();
            _revision++;
            ClearPreview();
        };
        editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            var offset = editor.CaretOffset;
            if (Manager == null || _document != editor.Document)
                return;
            foreach (var fold in Manager.GetFoldingsContaining(offset))
            {
                if (fold.IsFolded && fold.StartOffset < offset && offset < fold.EndOffset)
                    fold.IsFolded = false;
            }
            var canToggle = CanToggle;
            if (_canToggle != canToggle)
            {
                _canToggle = canToggle;
                Changed?.Invoke();
            }
        };
        _updateTimer.Tick += async (_, _) =>
        {
            if (_scanning)
                return;
            _updateTimer.Stop();
            var revision = _revision;
            var text = _editor.Text;
            if (!IntelliSenseAvailability.IsWithinMaximumScriptSize(text, MaximumScriptSize))
            {
                Clear();
                return;
            }

            var separator = _editor.BatchSeparator;
            _scanning = true;
            try
            {
                var ranges = await Task.Run(() => SqlOutline.Find(text, separator));
                if (revision == _revision)
                    Apply(ranges);
            }
            finally
            {
                _scanning = false;
            }
        };
    }

    public FoldingMargin Margin { get; }
    public event Action? Changed;

    internal FoldingManager? Manager => _generator.FoldingManager;

    private bool PreferenceEnabled => _settings?.Get(SettingsStore.IntelliSenseOutlineStatements) ?? true;

    private IntelliSenseMaximumScriptSize MaximumScriptSize =>
        _settings?.Get(SettingsStore.IntelliSenseMaxScriptSize) ?? SettingsStore.IntelliSenseMaxScriptSize.DefaultValue;

    public void Schedule()
    {
        _revision++;
        _updateTimer.Stop();
        ClearPreview();
        var document = _editor.Document;
        var limit = IntelliSenseAvailability.GetLimitBytes(MaximumScriptSize);
        var enabled = !_stopped && PreferenceEnabled && document is { TextLength: > 0 } &&
            (limit == null || document.TextLength <= limit);
        if (_document != document || !enabled)
            Clear();

        if (enabled && _editor.IsAttachedToVisualTree())
            _updateTimer.Start();
    }

    private void Apply(IReadOnlyList<SqlOutlineRange> ranges)
    {
        if (_editor.Document is not { } document || (Manager == null && ranges.Count == 0))
            return;
        if (Manager == null)
        {
            _document = document;
            Margin.FoldingManager = _generator.FoldingManager = new FoldingManager(document);
        }
        Manager!.UpdateFoldings(ranges.Select(range => new NewFolding(range.Start, range.End) { Name = "..." }), -1);
        _canToggle = CanToggle;
        _editor.TextArea.TextView.Redraw();
        Changed?.Invoke();
    }

    private void Clear()
    {
        if (Manager == null)
            return;
        Manager.Clear();
        Margin.FoldingManager = _generator.FoldingManager = null;
        _document = null;
        _canToggle = false;
        ClearPreview();
        Changed?.Invoke();
    }

    public bool CanToggle => FindCurrent() != null;
    public bool CanToggleAll => Manager?.AllFoldings.Any() == true;
    public bool CanStop => !_stopped && PreferenceEnabled;
    public bool CanStart => _stopped && PreferenceEnabled;

    public void Toggle()
    {
        if (FindCurrent() is { } fold)
            Toggle(fold, !fold.IsFolded);
    }

    public void ToggleAll()
    {
        if (Manager?.AllFoldings.ToArray() is not { Length: > 0 } folds)
            return;
        var collapse = !folds.Any(fold => fold.IsFolded);
        foreach (var fold in folds)
            Toggle(fold, collapse);
    }

    public void SetStopped(bool stopped)
    {
        _stopped = stopped;
        Schedule();
        Changed?.Invoke();
    }

    private FoldingSection? FindCurrent()
    {
        if (Manager == null || _document == null)
            return null;
        var line = _document.GetLineByOffset(_editor.CaretOffset);
        var onLine = Manager.GetNextFolding(line.Offset);
        if (onLine != null && onLine.StartOffset <= line.EndOffset)
        {
            var folds = Manager.GetFoldingsAt(onLine.StartOffset);
            return VisibleCollapsedFold(folds) ?? folds.MinBy(fold => fold.EndOffset);
        }

        return Manager.GetFoldingsContaining(_editor.CaretOffset)
            .OrderByDescending(fold => fold.StartOffset).ThenBy(fold => fold.EndOffset).FirstOrDefault();
    }

    private void Toggle(FoldingSection fold, bool collapse)
    {
        if (collapse && fold.StartOffset < _editor.CaretOffset && _editor.CaretOffset < fold.EndOffset)
            _editor.CaretOffset = fold.StartOffset;
        fold.IsFolded = collapse;
        ClearPreview();
    }

    private void PreviewPointerMoved(object? sender, PointerEventArgs e)
    {
        var view = _editor.TextArea.TextView;
        var preview = PreviewAt(e.GetPosition(view));
        if (ReferenceEquals(_preview, preview))
            return;
        ClearPreview();
        if (preview == null)
            return;

        _preview = preview;
        ToolTip.SetTip(view, preview.TextContent);
        var delay = ToolTip.GetShowDelay(view);
        if (delay <= 0)
            ToolTip.SetIsOpen(view, true);
        else
        {
            _previewTimer.Interval = TimeSpan.FromMilliseconds(delay);
            _previewTimer.Start();
        }
    }

    private FoldingSection? PreviewAt(Point point)
    {
        var view = _editor.TextArea.TextView;
        var position = point + view.ScrollOffset;
        if (Manager == null || !view.VisualLinesValid || view.GetVisualLineFromVisualTop(position.Y) is not { } line)
            return null;
        var column = line.GetVisualColumnFloor(position, allowVirtualSpace: true);
        var offset = line.FirstDocumentLine.Offset + line.GetRelativeOffset(column);
        var fold = VisibleCollapsedFold(Manager.GetFoldingsAt(offset));
        return fold != null && column == line.GetVisualColumn(offset - line.FirstDocumentLine.Offset)
            ? fold
            : null;
    }

    private void ClearPreview()
    {
        if (_preview == null)
            return;
        _preview = null;
        _previewTimer.Stop();
        var view = _editor.TextArea.TextView;
        ToolTip.SetIsOpen(view, false);
        ToolTip.SetTip(view, null);
    }

    private static FoldingSection? VisibleCollapsedFold(IEnumerable<FoldingSection> folds) =>
        folds.Where(fold => fold.IsFolded).MaxBy(fold => fold.EndOffset);

    private sealed class OutlineMargin(Localizer language, Action<FoldingSection, bool> toggle) : FoldingMargin
    {
        protected override void OnTextViewVisualLinesChanged()
        {
            base.OnTextViewVisualLinesChanged();
            if (FoldingManager is not { } manager || TextView is not { VisualLinesValid: true } view)
                return;

            // FoldingMargin uses the first folding on each visual line. Keep that marker
            // and use a picker when several regions start at its offset.
            var starts = view.VisualLines.Select(line =>
            {
                var first = manager.GetNextFolding(line.FirstDocumentLine.Offset);
                return first != null && first.StartOffset <= line.LastDocumentLine.EndOffset ? first : null;
            }).OfType<FoldingSection>();
            foreach (var (marker, first) in this.GetVisualChildren().OfType<Control>().Zip(starts))
            {
                var folds = manager.GetFoldingsAt(first.StartOffset);
                marker.Bind(AutomationProperties.NameProperty,
                    LocExtension.Bind(language, folds.Count > 1 ? "ChooseOutlineRegion" : "ToggleOutlining"));
                if (folds.Count > 1)
                    marker.AddHandler(PointerPressedEvent, (_, e) =>
                    {
                        e.Handled = true;
                        if (e.GetCurrentPoint(marker).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                            OpenRegionPicker(marker, view.Document, folds);
                    }, RoutingStrategies.Tunnel);
            }
        }

        private void OpenRegionPicker(Control marker, TextDocument document, IReadOnlyList<FoldingSection> folds)
        {
            var menu = new ContextMenu();
            foreach (var fold in folds.OrderBy(fold => fold.EndOffset))
            {
                var endLine = document.GetLineByOffset(fold.EndOffset).LineNumber;
                var item = new MenuItem
                {
                    Header = language.Format(fold.IsFolded ? "ExpandOutlineRegion" : "CollapseOutlineRegion", endLine)
                };
                item.Click += (_, _) => toggle(fold, !fold.IsFolded);
                menu.Items.Add(item);
            }
            marker.ContextMenu = menu;
            menu.Open(marker);
        }
    }
}
