using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class SqlEditor : TextEditor
{
    private const string EditorColorsSettingPrefix = "environment.fontsAndColors.textEditor.";

    // QE-002 §4 margin widths, left to right around the line numbers.
    internal const double IndicatorMarginWidth = 16;
    internal const double OutliningMarginWidth = 12;

    private readonly SettingsStore? _settings;
    private readonly SqlHighlightingColorizer _colorizer;
    private readonly SqlDelimiterHighlight _delimiterHighlight;
    private readonly TypingUndoGrouping _typing = new();
    private object _burst = new();
    private bool _typingGroupOpen;
    private bool _arrangingMargins;
    private int? _engineMajorVersion;
    private string _batchSeparator = BatchSplitter.DefaultSeparator;

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public SqlEditor(Localizer language, SettingsStore? settings = null)
    {
        _settings = settings ?? (Application.Current as DesktopApp)?.Settings;
        Classes.Add("sqlEditor");
        SetValue(MainWindow.IsTextEditorProperty, true);
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SqlEditorName"));
        IndicatorMargin = new EditorStripMargin("IndicatorMargin", IndicatorMarginWidth);
        OutliningMargin = new EditorStripMargin("OutliningMargin", OutliningMarginWidth);
        ChangeBar = new ChangeBarMargin();
        ChangeBar.Bind(ChangeBarMargin.UnsavedBrushProperty, ChangeBar.GetResourceObservable("ChangeBarUnsavedBrush"));
        ChangeBar.Bind(ChangeBarMargin.SavedBrushProperty, ChangeBar.GetResourceObservable("ChangeBarSavedBrush"));
        TextArea.TextView.Bind(TextView.CurrentLineBackgroundProperty, this.GetResourceObservable("EditorCurrentLineBrush"));
        // A zero-width pen; a null pen leaves the highlight renderer on its default green border.
        TextArea.TextView.Bind(TextView.CurrentLineBorderProperty, this.GetResourceObservable("EditorCurrentLineBorder"));

        var palette = ResolvePalette();
        _colorizer = new SqlHighlightingColorizer(palette, SqlVocabulary.Latest, _batchSeparator);
        TextArea.TextView.LineTransformers.Add(_colorizer);
        if (palette.LineNumberBrush != null)
            LineNumbersForeground = palette.LineNumberBrush;

        _delimiterHighlight = new SqlDelimiterHighlight(TextArea.TextView);
        TextArea.TextView.BackgroundRenderers.Add(_delimiterHighlight);
        TextArea.Caret.PositionChanged += (_, _) => _delimiterHighlight.Show(null);
        TextChanged += (_, _) => _delimiterHighlight.Show(null);
        DocumentChanged += (_, _) => _delimiterHighlight.Show(null);
        TextArea.AddHandler(KeyDownEvent, JumpToDelimiter, RoutingStrategies.Tunnel);

        ApplyOptions(EditorOptions.Default);
        TextArea.TextEntering += BeginTyping;
        TextArea.TextEntered += CompleteTyping;
        ActualThemeVariantChanged += (_, _) => RefreshHighlighting();
    }

    public EditorStripMargin IndicatorMargin { get; }
    public ChangeBarMargin ChangeBar { get; }
    public EditorStripMargin OutliningMargin { get; }
    public EditorOptions EditorOptions { get; private set; } = EditorOptions.Default;

    internal SqlDelimiterPair? HighlightedDelimiters => _delimiterHighlight.Pair;

    /// <summary>Live incremental T-SQL highlighter attached to this editor's view.</summary>
    internal SqlSyntaxHighlighter? Highlighter => _colorizer.Highlighter;

    /// <summary>Connected engine major version used to choose the T-SQL keyword/function list
    /// (QE-002 §7 Tokenizer 2). Null selects the latest vocabulary.</summary>
    internal int? EngineMajorVersion
    {
        get => _engineMajorVersion;
        set
        {
            if (_engineMajorVersion == value)
                return;
            _engineMajorVersion = value;
            _colorizer.UpdateVocabulary(SqlVocabulary.ForEngineVersion(value), _batchSeparator);
        }
    }

    /// <summary>Batch separator word highlighted as a keyword when alone on a line (QE-002 §7).</summary>
    internal string BatchSeparator
    {
        get => _batchSeparator;
        set
        {
            if (string.Equals(_batchSeparator, value, StringComparison.Ordinal))
                return;
            _batchSeparator = value;
            _colorizer.UpdateVocabulary(SqlVocabulary.ForEngineVersion(_engineMajorVersion), _batchSeparator);
        }
    }

    /// <summary>Applies QE-002 §5 view options to this editor.</summary>
    public void ApplyOptions(EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        EditorOptions = options;
        // AvaloniaEdit uses one width for tab stops and indentation; Q-07 indents by IndentSize.
        Options.IndentationSize = options.TabSize;
        Options.ConvertTabsToSpaces = options.InsertSpaces;
        Options.EnableVirtualSpace = options.VirtualSpace;
        Options.CutCopyWholeLine = options.CutCopyWholeLine;
        Options.EnableTextDragDrop = options.DragDropEditing;
        Options.HighlightCurrentLine = options.HighlightCurrentLine;
        ChangeBar.IsTracking = options.TrackChanges;
        ShowLineNumbers = options.LineNumbers;
        ArrangeMargins();
    }

    /// <summary>Re-resolves syntax colors from the current theme and <see cref="SettingsStore"/>
    /// overrides and redraws the editor immediately.</summary>
    internal void RefreshHighlighting()
    {
        var palette = ResolvePalette();
        if (palette.LineNumberBrush != null)
            LineNumbersForeground = palette.LineNumberBrush;
        _colorizer.UpdatePalette(palette);
        if (Application.Current!.TryGetResource("SqlDelimiterBrush", ActualThemeVariant, out var brush))
        {
            _delimiterHighlight.Brush = brush as IBrush;
            TextArea.TextView.InvalidateLayer(_delimiterHighlight.Layer);
        }
    }

    /// <summary>Registers the Edit menu commands: clipboard and selection on the editor's focus
    /// scope, Undo and Redo on the document so they follow the document wherever focus is.</summary>
    internal void RegisterCommands(CommandScope focus, CommandScope document, Action refresh)
    {
        SetValue(MainWindow.CommandScopeProperty, focus);
        document.Register("Undo", () => Undo(), () => CanUndo);
        document.Register("Redo", () => Redo(), () => CanRedo);
        focus.Register("Cut", Cut, () => CanCut);
        focus.Register("Copy", Copy, () => CanCopy);
        focus.Register("Paste", Paste, () => CanPaste);
        focus.Register("Delete", Delete, () => CanDelete);
        focus.Register("SelectAll", SelectAll, () => CanSelectAll);
        TextArea.SelectionChanged += (_, _) => refresh();
        TextChanged += (_, _) => refresh();
        DocumentChanged += (_, _) => refresh();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_settings != null)
            _settings.Changed += OnSettingsChanged;
        RefreshHighlighting();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_settings != null)
            _settings.Changed -= OnSettingsChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowLineNumbersProperty)
            Dispatcher.UIThread.Post(ArrangeMargins, DispatcherPriority.Send);
    }

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (key != null && !key.StartsWith(EditorColorsSettingPrefix, StringComparison.Ordinal))
            return;
        if (Dispatcher.UIThread.CheckAccess())
            RefreshHighlighting();
        else
            Dispatcher.UIThread.Post(RefreshHighlighting);
    }

    private SqlColorPalette ResolvePalette()
    {
        var variant = ActualThemeVariant ?? ThemeVariant.Light;
        var resources = (DesktopApp)Application.Current!;
        return SqlColorPalette.Resolve(resources, variant, _settings);
    }

    /// <summary>Keeps the QE-002 §4 order: indicator, line numbers, change bar, outlining.
    /// AvaloniaEdit inserts its line-number margin and a dotted separator at the front.</summary>
    private void ArrangeMargins()
    {
        if (_arrangingMargins)
            return;
        _arrangingMargins = true;
        try
        {
            var margins = TextArea.LeftMargins;
            foreach (var separator in margins.OfType<Line>().ToArray())
                margins.Remove(separator);
            var index = 0;
            Place(IndicatorMargin);
            if (margins.OfType<LineNumberMargin>().FirstOrDefault() is { } numbers)
                Place(numbers);
            Place(ChangeBar);
            Place(OutliningMargin);

            void Place(Control margin)
            {
                var current = margins.IndexOf(margin);
                if (current != index)
                {
                    if (current >= 0)
                        margins.RemoveAt(current);
                    margins.Insert(index, margin);
                }
                index++;
            }
        }
        finally { _arrangingMargins = false; }
    }

    private void BeginTyping(object? sender, TextInputEventArgs e)
    {
        EndTyping();
        if (string.IsNullOrEmpty(e.Text) || Document is not { } document)
            return;
        var undo = document.UndoStack;
        var continues = _typing.Continues(e.Text, CaretOffset, !TextArea.Selection.IsEmpty)
            && ReferenceEquals(undo.LastGroupDescriptor, _burst);
        if (continues)
        {
            undo.StartContinuedUndoGroup(_burst);
        }
        else
        {
            _burst = new object();
            undo.StartUndoGroup(_burst);
        }
        _typingGroupOpen = true;
        // TextEntered is skipped when a later handler consumes the input; close the group anyway.
        Dispatcher.UIThread.Post(EndTyping, DispatcherPriority.Send);
    }

    private void CompleteTyping(object? sender, TextInputEventArgs e)
    {
        EndTyping();
        var line = Document.GetLineByOffset(CaretOffset);
        var start = Math.Max(line.Offset, CaretOffset - 6);
        var end = Math.Min(line.EndOffset, CaretOffset + 6);
        if (SqlDelimiterMatcher.MayHaveCompletedDelimiter(Document.GetText(start, end - start), CaretOffset - start))
            _delimiterHighlight.Show(SqlDelimiterMatcher.FindAtTypedCharacter(Text, CaretOffset - 1, _batchSeparator));
    }

    private void JumpToDelimiter(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Control || e.Key != Key.OemCloseBrackets && e.KeySymbol != "]" ||
            Document == null || SqlDelimiterMatcher.Find(Text, CaretOffset, _batchSeparator) is not { } pair)
            return;

        var destination = pair.PartnerAt(CaretOffset);
        TextArea.ClearSelection();
        CaretOffset = destination.Start;
        TextArea.Caret.BringCaretToView();
        e.Handled = true;
    }

    private void EndTyping()
    {
        if (!_typingGroupOpen)
            return;
        _typingGroupOpen = false;
        Document?.UndoStack.EndUndoGroup();
    }
}
