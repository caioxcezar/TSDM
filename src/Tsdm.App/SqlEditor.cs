using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Indentation;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed partial class SqlEditor : TextEditor
{
    private const string EditorColorsSettingPrefix = "environment.fontsAndColors.textEditor.";

    // QE-002 §4 margin widths, left to right around the line numbers.
    internal const double IndicatorMarginWidth = 16;
    internal const double OutliningMarginWidth = 12;

    public static readonly StyledProperty<int> ZoomPercentProperty =
        AvaloniaProperty.Register<SqlEditor, int>(
            nameof(ZoomPercent),
            EditorZoom.DefaultPercent,
            coerce: (_, value) => EditorZoom.Clamp(value));

    private readonly Localizer _language;
    private readonly SettingsStore? _settings;
    private ScrollBarVisibility _unwrappedScrollBarVisibility;
    private readonly SqlHighlightingColorizer _colorizer;
    private readonly SqlDelimiterHighlight _delimiterHighlight;
    private readonly SqlDiagnosticUnderlines _diagnosticUnderlines;
    private readonly CompletionListPopup _completionPopup;
    private readonly QuickInfoPopup _quickInfoPopup;
    private readonly ParameterInfoPopup _parameterInfoPopup;
    private readonly Stack<SqlParameterInfo> _parameterInfoOuterCalls = new();
    private bool _parameterInfoCurrentValid;
    private TextDocument? _parameterInfoDocument;
    private bool _parameterInfoOverloadChosen;
    private readonly DispatcherTimer _quickInfoHoverTimer;
    private Point? _quickInfoHoverPoint;
    private readonly TypingUndoGrouping _typing = new();
    private SqlCompletionPolicy _completionPolicy = SqlCompletionPolicy.Default;
    private SqlCompletionResult? _activeCompletion;
    private bool _updatingCompletion;
    private object _burst = new();
    private bool _typingGroupOpen;
    private bool _arrangingMargins;
    private bool _applyingOptions;
    // SH-002 §6 Set Indentation: the per-document choice, keyed by the buffer both split panes share.
    private static readonly ConditionalWeakTable<TextDocument, StrongBox<bool>> IndentationChoices = new();
    private AvaloniaEdit.Search.SearchPanel? _removedSearchPanel;
    private int? _engineMajorVersion;
    private string _batchSeparator = BatchSplitter.DefaultSeparator;
    private bool _sqlCmdMode;

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public SqlEditor(Localizer language, SettingsStore? settings = null, bool useMarginScrollBar = false,
        ChangeBarTracker? changeBarTracker = null, bool trackBookmarkLineChanges = true)
    {
        _language = language;
        _settings = settings ?? (Application.Current as DesktopApp)?.Settings;
        _unwrappedScrollBarVisibility = useMarginScrollBar ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        Classes.Add("sqlEditor");
        SetValue(MainWindow.IsTextEditorProperty, true);
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.TextEditor);
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SqlEditorName"));
        IndicatorMargin = new BookmarkIndicatorMargin(IndicatorMarginWidth, trackBookmarkLineChanges);
        IndicatorMargin.Bind(BookmarkIndicatorMargin.BookmarkBrushProperty, IndicatorMargin.GetResourceObservable("BookmarkBrush"));
        IndicatorMargin.Bind(BookmarkIndicatorMargin.BookmarkBorderBrushProperty, IndicatorMargin.GetResourceObservable("BookmarkBorderBrush"));
        IndicatorMargin.Bind(BookmarkIndicatorMargin.BookmarkDisabledBrushProperty, IndicatorMargin.GetResourceObservable("BookmarkDisabledBrush"));
        Outlining = new EditorOutlining(this, language, _settings);
        ChangeBar = new ChangeBarMargin(changeBarTracker);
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
        _diagnosticUnderlines = new SqlDiagnosticUnderlines(TextArea.TextView);
        TextArea.TextView.BackgroundRenderers.Add(_diagnosticUnderlines);
        _completionPopup = new CompletionListPopup(language, TextArea.TextView, _completionPolicy);
        _completionPopup.ItemCommitted += (_, item) => CommitCompletionItem(item);
        _quickInfoPopup = new QuickInfoPopup(language, TextArea.TextView);
        _quickInfoHoverTimer = new DispatcherTimer { Interval = _completionPolicy.QuickInfoHoverDelay };
        _quickInfoHoverTimer.Tick += (_, _) => OnQuickInfoHoverElapsed();
        TextArea.TextView.PointerMoved += OnTextViewPointerMoved;
        TextArea.TextView.PointerExited += (_, _) => CancelQuickInfoHover(hide: true);
        TextArea.TextView.PointerPressed += (_, _) => CancelQuickInfoHover(hide: true);
        TextArea.TextView.ScrollOffsetChanged += (_, _) => CancelQuickInfoHover(hide: true);
        _parameterInfoPopup = new ParameterInfoPopup(language, TextArea.TextView);
        AttachParameterInfoDocument();
        TextArea.Caret.PositionChanged += (_, _) =>
        {
            _delimiterHighlight.Show(null);
            OnCaretPositionChangedForCompletion();
            RefreshParameterInfo();
        };
        TextChanged += (_, _) =>
        {
            _delimiterHighlight.Show(null);
            DismissQuickInfo();
        };
        DocumentChanged += (_, _) =>
        {
            _delimiterHighlight.Show(null);
            DismissCompletion();
            DismissQuickInfo();
            DismissParameterInfo();
            AttachParameterInfoDocument();
        };
        TextArea.LostFocus += (_, _) =>
        {
            DismissCompletion();
            DismissParameterInfo();
        };
        AddHandler(KeyDownEvent, HandleEditorKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, HandleEditorKeyUp, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, HandlePointerWheelChanged, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        DragDrop.SetAllowDrop(TextArea.TextView, true);
        TextArea.TextView.AddHandler(DragDrop.DragOverEvent, OnObjectExplorerDragOver, RoutingStrategies.Bubble);
        TextArea.TextView.AddHandler(DragDrop.DropEvent, OnObjectExplorerDrop, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DragOverEvent, OnObjectExplorerDragOver, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DropEvent, OnObjectExplorerDrop, RoutingStrategies.Bubble);
        RemoveConflictingKeyBindings();
        EditorRectangularSelection.InstallClipboardHandlers(this);
        IncrementalSearch = new EditorIncrementalSearch(this);
        InstallSnippetHandlers();
        // P2-006: TSDM's own localized Quick Find panel replaces AvaloniaEdit's built-in search panel.
        QuickFind = new QuickFindPanel(this, language);
        LogicalChildren.Add(QuickFind);
        RemoveBuiltInSearchPanel();

        ApplyOptions(EditorOptions.FromSettings(_settings));
        RefreshTypography();
        AttachedToVisualTree += (_, _) => RefreshTypography();
        ResourcesChanged += (_, _) =>
        {
            if (_presenterFont != PresenterTypography.EditorFont)
                RefreshTypography();
        };
        if (_settings != null)
            SubscribeToSettings(_settings, this);
        TextArea.TextEntering += BeginTyping;
        TextArea.TextEntered += CompleteTyping;
        ActualThemeVariantChanged += (_, _) => RefreshHighlighting();
    }

    public BookmarkIndicatorMargin IndicatorMargin { get; }
    public ChangeBarMargin ChangeBar { get; }
    public Control OutliningMargin => Outlining.Margin;
    internal EditorOutlining Outlining { get; }
    internal EditorIncrementalSearch IncrementalSearch { get; }
    internal QuickFindPanel QuickFind { get; }

    internal void AttachBookmarks(BookmarkStore? store, Func<string?>? documentKeyProvider) =>
        IndicatorMargin.Attach(store, documentKeyProvider);
    public EditorOptions EditorOptions { get; private set; } = EditorOptions.Default;

    /// <summary>Raised when <see cref="EditorOptions"/> changes on this editor.</summary>
    internal event EventHandler<EditorOptions>? OptionsChanged;

    /// <summary>Switches whether this editor delegates its horizontal scrollbar to <see cref="EditorMarginBar"/>.</summary>
    internal void SetUseMarginScrollBar(bool useMarginScrollBar)
    {
        _unwrappedScrollBarVisibility = useMarginScrollBar ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = (WordWrap || !EditorOptions.ShowHorizontalScrollBar)
            ? ScrollBarVisibility.Disabled
            : _unwrappedScrollBarVisibility;
    }

    /// <summary>Per-editor zoom percentage in <c>20..400</c> (QE-002 §4.1, default <c>100</c>).</summary>
    public int ZoomPercent
    {
        get => GetValue(ZoomPercentProperty);
        set => SetValue(ZoomPercentProperty, EditorZoom.Clamp(value));
    }

    /// <summary>Whether visible whitespace markers (dots for spaces, arrows for tabs; QE-002 §7) are shown.</summary>
    public bool ShowWhitespace
    {
        get => EditorOptions.ShowWhitespace;
        set => ApplyOptions(EditorOptions with { ShowWhitespace = value });
    }

    internal SqlDelimiterPair? HighlightedDelimiters => _delimiterHighlight.Pair;

    /// <summary>QE-004 §4 completion popup hosted in the editor's container.</summary>
    internal CompletionListPopup CompletionPopup => _completionPopup;

    /// <summary>Delegate supplying completion results for the current text and caret offset.</summary>
    internal Func<string, int, SqlCompletionResult>? CompletionProvider { get; set; }

    /// <summary>QE-004 §4 Quick info tooltip hosted in the editor's container.</summary>
    internal IReadOnlyList<SqlSyntaxDiagnostic> VisibleDiagnostics => _diagnosticUnderlines.Diagnostics;

    internal void ShowDiagnostics(IReadOnlyList<SqlSyntaxDiagnostic> diagnostics)
    {
        if (_quickInfoPopup.Diagnostic is not null)
            DismissQuickInfo();
        _diagnosticUnderlines.Show(diagnostics);
    }

    internal QuickInfoPopup QuickInfoPopup => _quickInfoPopup;

    /// <summary>Delegate resolving the declaration under a script offset for Quick Info (QE-004 §7); null
    /// when nothing resolves or IntelliSense is inactive for the editor.</summary>
    internal Func<string, int, SqlQuickInfo?>? QuickInfoProvider { get; set; }

    /// <summary>QE-004 §4 Parameter info tooltip hosted in the editor's container.</summary>
    internal ParameterInfoPopup ParameterInfoPopup => _parameterInfoPopup;

    /// <summary>Delegate resolving the call around a caret offset for Parameter Info (QE-004 §7); null when the
    /// caret is not in a known call or IntelliSense is inactive for the editor.</summary>
    internal Func<string, int, bool, SqlParameterInfo?>? ParameterInfoProvider { get; set; }

    /// <summary>Delegate refreshing an already-open Parameter Info call from only the text starting at its
    /// <see cref="SqlParameterInfo.CallStart"/>; returns false when a full resolve is needed.</summary>
    internal delegate bool TryRefreshParameterInfoDelegate(
        SqlParameterInfo current,
        string callText,
        int caretOffset,
        Func<string> fullScriptProvider,
        out SqlParameterInfo? refreshed);

    /// <summary>Fast-path refresh delegate for an open Parameter Info tooltip (QE-004 §7).</summary>
    internal TryRefreshParameterInfoDelegate? ParameterInfoRefreshProvider { get; set; }

    /// <summary>True while a hover is waiting for the Quick Info delay to elapse.</summary>
    internal bool IsQuickInfoHoverPending => _quickInfoHoverTimer.IsEnabled;

    /// <summary>Configurable completion policy (OQ-022 triggers, filtering, layout).</summary>
    internal SqlCompletionPolicy CompletionPolicy
    {
        get => _completionPolicy;
        set
        {
            _completionPolicy = value ?? SqlCompletionPolicy.Default;
            _completionPopup.UpdatePolicy(_completionPolicy);
            _quickInfoHoverTimer.Interval = _completionPolicy.QuickInfoHoverDelay;
        }
    }

    /// <summary>Live incremental T-SQL highlighter attached to this editor's view.</summary>
    internal SqlSyntaxHighlighter? Highlighter => _colorizer.Highlighter;
    internal SqlColorPalette ColorPalette => _colorizer.Palette;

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

    /// <summary>Shades SQLCMD command lines when on (P2-008 §4). The owning query editor sets it.</summary>
    internal bool SqlCmdMode
    {
        get => _sqlCmdMode;
        set
        {
            if (_sqlCmdMode == value)
                return;
            _sqlCmdMode = value;
            _colorizer.UpdateSqlCmdMode(value);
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
            Outlining.Schedule();
            _colorizer.UpdateVocabulary(SqlVocabulary.ForEngineVersion(_engineMajorVersion), _batchSeparator);
        }
    }

    /// <summary>Applies QE-002 §5 view options to this editor.</summary>
    public void ApplyOptions(EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var normalized = EditorOptions.Normalize(options);
        _applyingOptions = true;
        try
        {
            EditorOptions = normalized;
            // AvaloniaEdit uses one width for tab stops and indentation; Q-07 indents by IndentSize.
            Options.IndentationSize = normalized.TabSize;
            Options.ConvertTabsToSpaces = normalized.InsertSpaces;
            Options.EnableRectangularSelection = true;
            Options.EnableVirtualSpace = normalized.VirtualSpace;
            Options.CutCopyWholeLine = normalized.CutCopyWholeLine;
            Options.EnableTextDragDrop = normalized.DragDropEditing;
            Options.HighlightCurrentLine = normalized.HighlightCurrentLine;
            Options.ShowSpaces = normalized.ShowWhitespace;
            Options.ShowTabs = normalized.ShowWhitespace;
            Options.LineHeightFactor = EditorLineSpacing.ToFactor(normalized.LineSpacing);
            Options.EnableHyperlinks = normalized.SingleClickUrlNavigation;
            Options.RequireControlModifierForHyperlinkClick = false;
            TextArea.IndentationStrategy = normalized.Indenting switch
            {
                EditorIndentingOption.None => null,
                EditorIndentingOption.Smart => new SqlSmartIndentationStrategy(this),
                _ => new DefaultIndentationStrategy()
            };
            ChangeBar.IsTracking = normalized.TrackChanges;
            if (!normalized.AutomaticDelimiterHighlighting)
                _delimiterHighlight.Show(null);
            ShowLineNumbers = normalized.LineNumbers;
            WordWrap = normalized.WordWrap;
            HorizontalScrollBarVisibility = (normalized.WordWrap || !normalized.ShowHorizontalScrollBar)
                ? ScrollBarVisibility.Disabled
                : _unwrappedScrollBarVisibility;
            VerticalScrollBarVisibility = normalized.ShowVerticalScrollBar
                ? ScrollBarVisibility.Auto
                : ScrollBarVisibility.Hidden;
        }
        finally
        {
            _applyingOptions = false;
        }
        ArrangeMargins();
        OptionsChanged?.Invoke(this, normalized);
    }

    /// <summary>QE-002 §7 View: toggles soft wrapping at the pane width and hides the horizontal scrollbar when on.</summary>
    public void ToggleWordWrap() =>
        ApplyOptions(EditorOptions with { WordWrap = !WordWrap });

    /// <summary>QE-002 §7 View: toggles visible whitespace glyphs (dots for spaces, arrows for tabs).</summary>
    public void ToggleWhitespace() =>
        ApplyOptions(EditorOptions with { ShowWhitespace = !EditorOptions.ShowWhitespace });

    /// <summary>QE-002 §4.1: increases per-editor zoom by one wheel step (clamped to 400 %).</summary>
    public void ZoomIn() => ZoomPercent = EditorZoom.StepWheel(ZoomPercent, 1);

    /// <summary>QE-002 §4.1: decreases per-editor zoom by one wheel step (clamped to 20 %).</summary>
    public void ZoomOut() => ZoomPercent = EditorZoom.StepWheel(ZoomPercent, -1);

    /// <summary>QE-002 §4.1: resets per-editor zoom to 100 %.</summary>
    public void ResetZoom() => ZoomPercent = EditorZoom.DefaultPercent;

    /// <summary>QE-002 §7 Navigation: moves the caret to the start of the 1-based <paramref name="lineNumber"/>
    /// and scrolls it into view.</summary>
    public void GoToLine(int lineNumber) => GoToLocation(lineNumber, columnNumber: 1);

    /// <summary>QE-002 §7 Navigation: moves the caret to a 1-based line and column, clamping to document bounds,
    /// clears selection, scrolls into view, and focuses the editor.</summary>
    public void GoToLocation(int lineNumber, int columnNumber = 1)
    {
        if (Document is not { LineCount: > 0 } document)
            return;

        var targetLine = Math.Clamp(lineNumber, 1, document.LineCount);
        var line = document.GetLineByNumber(targetLine);
        var targetColumn = Math.Clamp(columnNumber, 1, line.Length + 1);
        TextArea.ClearSelection();
        CaretOffset = line.Offset + targetColumn - 1;
        ScrollToLine(targetLine);
        TextArea.Caret.BringCaretToView();
        TextArea.Focus();
    }

    /// <summary>QE-002 §7 Navigation: opens the Go To Line modal dialog and moves the caret if confirmed.</summary>
    internal async Task<bool> ShowGoToLineDialogAsync()
    {
        if (Document is not { LineCount: > 0 } document || TopLevel.GetTopLevel(this) is not Window owner)
            return false;
        if (owner.OwnedWindows.OfType<GoToLineDialog>().Any())
            return false;

        var dialog = new GoToLineDialog(_language, document.LineCount, TextArea.Caret.Line);
        var chosen = await dialog.ShowDialog<int?>(owner);
        if (chosen is { } lineNumber)
        {
            GoToLine(lineNumber);
            return true;
        }
        return false;
    }

    /// <summary>Re-resolves syntax colors from the current theme and <see cref="SettingsStore"/>
    /// overrides and redraws the editor immediately.</summary>
    internal void RefreshHighlighting()
    {
        var palette = ResolvePalette();
        if (palette.LineNumberBrush != null)
            LineNumbersForeground = palette.LineNumberBrush;
        if (palette.PlainTextForegroundBrush != null)
            Foreground = palette.PlainTextForegroundBrush;
        else
            ClearValue(ForegroundProperty);
        if (palette.PlainTextBackgroundBrush != null)
            Background = palette.PlainTextBackgroundBrush;
        else
            ClearValue(BackgroundProperty);
        if (palette.PlainTextBold is { } bold)
            FontWeight = bold ? FontWeight.Bold : FontWeight.Normal;
        else
            ClearValue(FontWeightProperty);
        if (palette.SelectedTextBackgroundBrush != null)
            TextArea.SelectionBrush = palette.SelectedTextBackgroundBrush;
        else
            TextArea.ClearValue(TextArea.SelectionBrushProperty);

        _colorizer.UpdatePalette(palette);
        if (Application.Current!.TryGetResource("SqlDelimiterBrush", ActualThemeVariant, out var brush))
        {
            _delimiterHighlight.Brush = brush as IBrush;
            TextArea.TextView.InvalidateLayer(_delimiterHighlight.Layer);
        }
        if (Application.Current.TryGetResource("ErrorIconBrush", ActualThemeVariant, out var diagnosticBrush))
        {
            _diagnosticUnderlines.Brush = diagnosticBrush as IBrush;
            TextArea.TextView.InvalidateLayer(_diagnosticUnderlines.Layer);
        }
    }

    /// <summary>Undo steps available, for the Standard toolbar Undo drop-down.</summary>
    internal int UndoStepCount => UndoDepth.Count(Document?.UndoStack, redo: false);

    /// <summary>Redo steps available, for the Standard toolbar Redo drop-down.</summary>
    internal int RedoStepCount => UndoDepth.Count(Document?.UndoStack, redo: true);

    private static void Repeat(object? steps, Func<bool> step)
    {
        var count = steps is int requested and > 0 ? requested : 1;
        for (var i = 0; i < count && step(); i++)
        {
        }
    }

    /// <summary>Registers the Edit menu commands: clipboard and selection on the editor's focus
    /// scope, Undo and Redo on the document so they follow the document wherever focus is.</summary>
    internal void RegisterCommands(CommandScope focus, CommandScope document, Action refresh,
        bool registerDocumentCommands = true)
    {
        SetValue(MainWindow.CommandScopeProperty, focus);
        if (registerDocumentCommands)
        {
            // SH-003 §5 controls 8 and 9: the toolbar drop-downs pass the number of steps.
            document.RegisterParameterized("Undo", steps => Repeat(steps, Undo), _ => CanUndo);
            document.RegisterParameterized("Redo", steps => Repeat(steps, Redo), _ => CanRedo);
        }
        focus.Register("Cut", Cut, () => CanCut);
        focus.Register("Copy", Copy, () => CanCopy);
        focus.Register("Paste", Paste, () => CanPaste);
        focus.Register("Delete", () =>
        {
            if (MultipleCarets != null)
                DeleteAtCarets(backwards: false, byWord: false);
            else
                Delete();
        }, () => CanDelete);
        RegisterMultipleCarets(focus);
        focus.Register("SelectAll", SelectAll, () => CanSelectAll);
        focus.Register("SelectCurrentWord", SelectCurrentWord, () => Document != null);
        focus.Register("SwapSelectionAnchor", SwapSelectionAnchorAndEnd, () => Document != null && !TextArea.Selection.IsEmpty);
        EditorRectangularSelection.RegisterBoxSelectCommands(this, focus);
        focus.Register("GoToMatchingBrace", () => JumpOrSelectToDelimiter(extendSelection: false), () => Document != null);
        focus.Register("SelectToMatchingBrace", () => JumpOrSelectToDelimiter(extendSelection: true), () => Document != null);
        focus.Register("ViewTop", () => MoveCaretToViewEdge(top: true, extendSelection: false), () => Document != null);
        focus.Register("ViewBottom", () => MoveCaretToViewEdge(top: false, extendSelection: false), () => Document != null);
        focus.Register("SelectViewTop", () => MoveCaretToViewEdge(top: true, extendSelection: true), () => Document != null);
        focus.Register("SelectViewBottom", () => MoveCaretToViewEdge(top: false, extendSelection: true), () => Document != null);
        focus.Register("ScrollLineUp", () => LineUp(), () => Document != null);
        focus.Register("ScrollLineDown", () => LineDown(), () => Document != null);
        focus.Register("InsertLineAbove", () => InsertBlankLine(above: true), () => CanEdit);
        focus.Register("InsertLineBelow", () => InsertBlankLine(above: false), () => CanEdit);
        focus.Register("DeleteAllText", () => { if (CanEdit) Text = string.Empty; }, () => CanEdit);
        focus.Register("ToggleOvertype", () => TextArea.OverstrikeMode = !TextArea.OverstrikeMode, () => Document != null);
        focus.Register("CommentSelection", CommentSelection, () => CanEdit);
        focus.Register("UncommentSelection", UncommentSelection, () => CanEdit);
        focus.Register("ToggleLineComment", ToggleLineComment, () => CanEdit);
        focus.Register("ToggleBlockComment", ToggleBlockComment, () => CanEdit);
        focus.Register("MoveLinesUp", MoveSelectedLinesUp, () => CanEdit);
        focus.Register("MoveLinesDown", MoveSelectedLinesDown, () => CanEdit);
        focus.Register("SortLines", SortSelectedLines, () => CanEdit);
        focus.Register("JoinLines", JoinSelectedLines, () => CanEdit);
        focus.Register("ExpandSelection", ExpandSelection, () => Document != null);
        focus.Register("ExpandToLine", ExpandSelectionToLine, () => Document != null);
        focus.Register("IncreaseIndent", IncreaseIndent, () => CanEdit);
        focus.Register("DecreaseIndent", DecreaseIndent, () => CanEdit);
        focus.Register(FileFormatCommands.Tabs, () => SetIndentation(useSpaces: false), () => CanEdit);
        focus.Register(FileFormatCommands.Spaces, () => SetIndentation(useSpaces: true), () => CanEdit);
        focus.Register("FormatSql", FormatSql, () => CanEdit && FormatsSql);
        focus.Register("InsertSnippet", ShowSnippetPicker, () => CanEdit && FormatsSql);
        focus.Register("SurroundWith", ShowSurroundWithPicker, () => CanEdit && FormatsSql);
        focus.Register("Uppercase", MakeUppercase, () => CanEdit);
        focus.Register("Lowercase", MakeLowercase, () => CanEdit);
        focus.Register("ToggleOutlining", Outlining.Toggle, () => Outlining.CanToggle);
        focus.Register("ToggleAllOutlining", Outlining.ToggleAll, () => Outlining.CanToggleAll);
        focus.Register("StopOutlining", () => Outlining.SetStopped(true), () => Outlining.CanStop);
        focus.Register("StartOutlining", () => Outlining.SetStopped(false), () => Outlining.CanStart);
        focus.Register("WordWrap", ToggleWordWrap, () => Document != null);
        focus.Register("ViewWhitespace", ToggleWhitespace, () => Document != null);
        focus.RegisterParameterized("GoToLine", ExecuteGoToLine, _ => Document != null);
        focus.Register("IncrementalSearch", () => IncrementalSearch.StartOrFindNext(IncrementalSearchDirection.Forward), () => Document != null);
        focus.Register("QuickFind", () => QuickFind.Open(replace: false), () => Document != null);
        focus.Register("QuickReplace", () => QuickFind.Open(replace: true), () => Document != null);
        focus.Register("FindNext", () => QuickFind.RepeatLastSearch(forward: true), () => Document != null);
        focus.Register("FindPrevious", () => QuickFind.RepeatLastSearch(forward: false), () => Document != null);
        focus.Register("FindNextSelected", () => QuickFind.FindSelected(forward: true), () => Document != null);
        focus.Register("FindPreviousSelected", () => QuickFind.FindSelected(forward: false), () => Document != null);
        focus.Register("ReverseIncrementalSearch", () => IncrementalSearch.StartOrFindNext(IncrementalSearchDirection.Reverse), () => Document != null);
        Outlining.Changed += refresh;
        TextArea.SelectionChanged += (_, _) => refresh();
        TextChanged += (_, _) => refresh();
        DocumentChanged += (_, _) => refresh();
    }

    internal void SelectCurrentWord()
    {
        if (Document is not { TextLength: > 0 } document)
            return;

        var offset = Math.Clamp(CaretOffset, 0, document.TextLength);
        if (offset == document.TextLength || !IsSqlWordChar(document.GetCharAt(offset)))
        {
            if (offset > 0 && IsSqlWordChar(document.GetCharAt(offset - 1)))
                offset--;
            else
                return;
        }

        var start = offset;
        while (start > 0 && IsSqlWordChar(document.GetCharAt(start - 1)))
            start--;

        var end = offset + 1;
        while (end < document.TextLength && IsSqlWordChar(document.GetCharAt(end)))
            end++;

        Select(start, end - start);
    }

    private static bool IsSqlWordChar(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '@' or '#' or '$';

    internal void SwapSelectionAnchorAndEnd()
    {
        if (Document == null || TextArea.Selection.IsEmpty)
            return;

        var start = TextArea.Selection.StartPosition;
        var end = TextArea.Selection.EndPosition;
        if (TextArea.Selection is RectangleSelection)
        {
            TextArea.Selection = new RectangleSelection(TextArea, end, start);
            TextArea.Caret.Position = start;
            return;
        }

        var startOffset = Document.GetOffset(start.Location);
        var endOffset = Document.GetOffset(end.Location);
        TextArea.Selection = Selection.Create(TextArea, endOffset, startOffset);
        CaretOffset = startOffset;
    }

    private void MoveCaretToViewEdge(bool top, bool extendSelection)
    {
        if (Document is not { LineCount: > 0 } document)
            return;

        var view = TextArea.TextView;
        view.EnsureVisualLines();
        int targetLine;
        if (view.VisualLines is { Count: > 0 } visualLines)
        {
            targetLine = top
                ? visualLines[0].FirstDocumentLine.LineNumber
                : visualLines[^1].LastDocumentLine.LineNumber;
        }
        else
        {
            targetLine = top ? 1 : document.LineCount;
        }

        var targetOffset = document.GetLineByNumber(Math.Clamp(targetLine, 1, document.LineCount)).Offset;
        MoveOrSelectToOffset(targetOffset, extendSelection);
    }

    private void InsertBlankLine(bool above)
    {
        if (!CanEdit || Document is not { } document)
            return;

        EndTyping();
        _typing.Break();
        var line = document.GetLineByNumber(TextArea.Caret.Line);
        if (above)
        {
            document.Insert(line.Offset, "\n");
            TextArea.ClearSelection();
            CaretOffset = line.Offset;
        }
        else
        {
            var insertOffset = line.EndOffset;
            document.Insert(insertOffset, "\n");
            TextArea.ClearSelection();
            CaretOffset = insertOffset + 1;
        }
    }

    internal bool JumpOrSelectToDelimiter(bool extendSelection)
    {
        if (Document == null || SqlDelimiterMatcher.Find(Text, CaretOffset, _batchSeparator) is not { } pair)
            return false;

        var destination = pair.PartnerAt(CaretOffset);
        MoveOrSelectToOffset(destination.Start, extendSelection);
        TextArea.Caret.BringCaretToView();
        return true;
    }

    private void MoveOrSelectToOffset(int targetOffset, bool extendSelection)
    {
        if (Document == null)
            return;

        if (!extendSelection)
        {
            TextArea.ClearSelection();
            CaretOffset = targetOffset;
            return;
        }

        var anchor = TextArea.Selection.IsEmpty
            ? CaretOffset
            : Document.GetOffset(TextArea.Selection.StartPosition.Location);
        TextArea.Selection = Selection.Create(TextArea, anchor, targetOffset);
        CaretOffset = targetOffset;
    }

    private void ExecuteGoToLine(object? parameter)
    {
        if (Document is not { LineCount: > 0 } document)
            return;

        if (parameter is int lineNumber)
        {
            if (lineNumber >= 1 && lineNumber <= document.LineCount)
                GoToLine(lineNumber);
            return;
        }

        if (parameter is string text && EditorNavigation.TryParseGoToLine(text, document.LineCount, out var parsed))
        {
            GoToLine(parsed);
            return;
        }

        _ = ShowGoToLineDialogAsync();
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        RemoveBuiltInSearchPanel();
        // Keep the panel above the template so it overlays the top-right corner of the text.
        VisualChildren.Remove(QuickFind);
        VisualChildren.Add(QuickFind);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        // TextEditor forwards any focus inside it to the text area; the panel's boxes keep theirs.
        if (IsFromQuickFind(e))
            return;
        base.OnGotFocus(e);
    }

    private void RemoveBuiltInSearchPanel()
    {
        if (SearchPanel is { } panel && !ReferenceEquals(panel, _removedSearchPanel))
        {
            panel.Uninstall();
            _removedSearchPanel = panel;
        }
    }

    /// <summary>True when a routed event comes from the Quick Find panel, whose keys and drops
    /// belong to its boxes rather than to the editor text.</summary>
    internal bool IsFromQuickFind(RoutedEventArgs e) =>
        e.Source is Visual visual && visual.FindAncestorOfType<QuickFindPanel>(includeSelf: true) == QuickFind;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RefreshTypography();
        RefreshHighlighting();
    }

    private static void SubscribeToSettings(SettingsStore settings, SqlEditor editor)
    {
        var weak = new WeakReference<SqlEditor>(editor);
        EventHandler<string?>? handler = null;
        handler = (sender, key) =>
        {
            if (weak.TryGetTarget(out var target))
                target.OnSettingsChanged(sender, key);
            else
                settings.Changed -= handler;
        };
        settings.Changed += handler;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowLineNumbersProperty)
        {
            if (!_applyingOptions)
            {
                EditorOptions = EditorOptions.Normalize(EditorOptions with { LineNumbers = ShowLineNumbers });
                OptionsChanged?.Invoke(this, EditorOptions);
            }
            Dispatcher.UIThread.Post(ArrangeMargins, DispatcherPriority.Send);
        }
        else if (change.Property == WordWrapProperty)
        {
            HorizontalScrollBarVisibility = (WordWrap || !EditorOptions.ShowHorizontalScrollBar)
                ? ScrollBarVisibility.Disabled
                : _unwrappedScrollBarVisibility;
            if (!_applyingOptions)
            {
                EditorOptions = EditorOptions.Normalize(EditorOptions with { WordWrap = WordWrap });
                OptionsChanged?.Invoke(this, EditorOptions);
            }
        }
        else if (change.Property == ZoomPercentProperty)
        {
            RefreshTypography();
        }
    }

    private PresenterFont? _presenterFont;

    internal void RefreshTypography()
    {
        _presenterFont = PresenterTypography.EditorFont;
        var baseFontSize = EditorZoom.DefaultFontSizeDip;
        if (_presenterFont is { } presenting)
        {
            FontFamily = presenting.Family;
            baseFontSize = presenting.Size;
        }
        else if (_settings != null)
        {
            var configuredPoints = FontsAndColorsCatalog.GetEffectiveFontSize(_settings, FontsAndColorsCatalog.TextEditor);
            baseFontSize = FontsAndColorsCatalog.PointsToDips(configuredPoints);
            if (FontsAndColorsCatalog.GetCustomFontFamily(_settings, FontsAndColorsCatalog.TextEditor) is { } customFamily)
                FontFamily = new FontFamily(customFamily);
            else
                ClearValue(FontFamilyProperty);
        }
        else
        {
            ClearValue(FontFamilyProperty);
            if (Application.Current?.TryGetResource("EditorFontSize", ActualThemeVariant, out var resource) == true &&
                resource is double configured && configured > 0)
                baseFontSize = configured;
        }
        FontSize = EditorZoom.ScaleFontSize(baseFontSize, ZoomPercent);
    }

    private void HandlePointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Delta.Y == 0)
            return;

        ZoomPercent = EditorZoom.StepWheel(ZoomPercent, e.Delta.Y);
        e.Handled = true;
    }

    private void OnSettingsChanged(object? sender, string? key)
    {
        var refreshColors = key == null || key.StartsWith(EditorColorsSettingPrefix, StringComparison.Ordinal);
        var refreshOptions = _settings != null && EditorOptions.IsEditorSettingKey(key);
        var refreshOutlining = key == null || key == SettingsStore.IntelliSenseOutlineStatements.Key ||
            key == SettingsStore.IntelliSenseMaxScriptSize.Key;
        if (!refreshColors && !refreshOptions && !refreshOutlining)
            return;

        void Apply()
        {
            if (refreshOutlining)
                Outlining.Schedule();
            if (refreshColors)
            {
                RefreshTypography();
                RefreshHighlighting();
            }
            if (refreshOptions && _settings != null)
            {
                var next = EditorOptions.WithSettings(_settings);
                if (Document is { } document && IndentationChoices.TryGetValue(document, out var choice))
                    next = next with { InsertSpaces = choice.Value };
                ApplyOptions(next);
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
            Apply();
        else
            Dispatcher.UIThread.Post(Apply);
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

    internal void BreakTypingUndoGroup()
    {
        EndTyping();
        _typing.Break();
    }

    private void BeginTyping(object? sender, TextInputEventArgs e)
    {
        var isMultilineRectangle = TextArea.Selection is RectangleSelection activeRect &&
            activeRect.StartPosition.Line != activeRect.EndPosition.Line;
        if ((isMultilineRectangle || MultipleCarets != null) && _completionPopup.IsOpen)
            DismissCompletion();

        if (!isMultilineRectangle && _completionPopup.IsOpen && !string.IsNullOrEmpty(e.Text) && e.Text.Length == 1 &&
            SqlCompletionPolicy.IsCommitCharacter(e.Text[0]))
        {
            // A typed qualifier can already be an alias even when the list highlights another name.
            var extendsAlias = e.Text[0] == '.' && TextArea.Selection.IsEmpty &&
                _activeCompletion is { FilterText.Length: > 0 } &&
                CompletionProvider?.Invoke(Text.Insert(CaretOffset, "."), CaretOffset + 1).ContextKind ==
                    SqlCompletionContextKind.AliasMembers;
            if (extendsAlias)
                DismissCompletion();
            else
                CommitCompletion();
        }

        EndTyping();
        if (string.IsNullOrEmpty(e.Text) || Document is not { } document)
            return;
        var undo = document.UndoStack;
        bool continues;
        if (TextArea.Selection is RectangleSelection rectSelection)
        {
            var startLine = Math.Min(rectSelection.StartPosition.Line, rectSelection.EndPosition.Line);
            var endLine = Math.Max(rectSelection.StartPosition.Line, rectSelection.EndPosition.Line);
            var startCol = rectSelection.StartPosition.VisualColumn >= 0
                ? rectSelection.StartPosition.VisualColumn
                : rectSelection.StartPosition.Column - 1;
            var endCol = rectSelection.EndPosition.VisualColumn >= 0
                ? rectSelection.EndPosition.VisualColumn
                : rectSelection.EndPosition.Column - 1;
            var column = Math.Min(startCol, endCol);
            continues = _typing.ContinuesRectangular(e.Text, startLine, endLine, column, !rectSelection.IsEmpty)
                && ReferenceEquals(undo.LastGroupDescriptor, _burst);
        }
        else
        {
            continues = _typing.Continues(e.Text, CaretOffset, !TextArea.Selection.IsEmpty)
                && ReferenceEquals(undo.LastGroupDescriptor, _burst);
        }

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
        if (EditorOptions.AutomaticDelimiterHighlighting)
        {
            var line = Document.GetLineByOffset(CaretOffset);
            var start = Math.Max(line.Offset, CaretOffset - 6);
            var end = Math.Min(line.EndOffset, CaretOffset + 6);
            if (SqlDelimiterMatcher.MayHaveCompletedDelimiter(Document.GetText(start, end - start), CaretOffset - start))
                _delimiterHighlight.Show(SqlDelimiterMatcher.FindAtTypedCharacter(Text, CaretOffset - 1, _batchSeparator));
        }

        if (TextArea.Selection is RectangleSelection rect && rect.StartPosition.Line != rect.EndPosition.Line)
        {
            DismissCompletion();
            return;
        }

        if (!string.IsNullOrEmpty(e.Text) && e.Text.Length == 1 && !_parameterInfoPopup.IsOpen &&
            EditorOptions.ParameterInformation && e.Text[0] is '(' or ',' or ' ' &&
            // A space reads only the characters before it, so it never copies or scans a large document.
            (e.Text[0] != ' ' || SqlCompletionEngine.MayFollowExecProcedureName(Document.GetCharAt, CaretOffset)))
            ShowParameterInfo(proceduresOnly: e.Text[0] == ' ');

        if (CompletionProvider != null && !string.IsNullOrEmpty(e.Text) && e.Text.Length == 1)
        {
            if (_completionPopup.IsOpen)
                TriggerCompletion();
            else if (EditorOptions.AutoListMembers &&
                SqlCompletionEngine.ShouldAutoTrigger(Text, CaretOffset, e.Text[0], _completionPolicy))
                TriggerCompletion();
        }
    }

    /// <summary>Shows the completion list or inserts a unique prefix match for Complete Word (QE-004 §7).</summary>
    internal bool TriggerCompletion(bool completeWord = false)
    {
        if (!CanEdit || CompletionProvider == null || Document == null)
        {
            DismissCompletion();
            return false;
        }

        var result = CompletionProvider(Text, CaretOffset);
        if (!result.HasItems)
        {
            DismissCompletion();
            return false;
        }

        _activeCompletion = result;
        if (completeWord && result.GetUniquePrefixMatch() is { } match)
            return CommitCompletionItem(match);

        _completionPopup.Show(result, GetCaretVisualRect());
        return true;
    }

    /// <summary>Edit ▸ IntelliSense ▸ Parameter Info (Ctrl+Shift+Space), or typing <c>(</c>, <c>,</c> or a space after
    /// a procedure name: shows the declaration of the call around the caret (QE-004 §7 Parameter info).</summary>
    internal bool ShowParameterInfo(bool proceduresOnly = false)
    {
        var info = ParameterInfoProvider?.Invoke(Text, CaretOffset, proceduresOnly);
        if (info == null || (proceduresOnly && !info.Signatures[0].IsProcedure))
        {
            if (!proceduresOnly)
                DismissParameterInfo();
            return false;
        }

        _parameterInfoOuterCalls.Clear();
        _parameterInfoCurrentValid = true;
        _parameterInfoOverloadChosen = false;
        _parameterInfoPopup.Show(info, info.SelectedSignature, GetParameterInfoAnchor(info));
        return true;
    }

    /// <summary>Closes the Parameter Info tooltip.</summary>
    internal void DismissParameterInfo()
    {
        _parameterInfoOuterCalls.Clear();
        _parameterInfoCurrentValid = false;
        _parameterInfoOverloadChosen = false;
        _parameterInfoPopup.Hide();
    }

    /// <summary>Moves the open tooltip to the previous or next overload (Up/Down, a TSDM addition).</summary>
    internal bool SwitchParameterInfoOverload(int delta)
    {
        if (!_parameterInfoPopup.IsOpen || _parameterInfoPopup.Info is not { Signatures.Count: > 1 } info)
            return false;
        var count = info.Signatures.Count;
        _parameterInfoOverloadChosen = true;
        _parameterInfoPopup.Show(info, ((_parameterInfoPopup.SignatureIndex + delta) % count + count) % count,
            GetParameterInfoAnchor(info));
        return true;
    }

    private void AttachParameterInfoDocument()
    {
        if (_parameterInfoDocument != null)
            _parameterInfoDocument.Changed -= OnParameterInfoDocumentChanged;
        _parameterInfoDocument = Document;
        if (_parameterInfoDocument != null)
            _parameterInfoDocument.Changed += OnParameterInfoDocumentChanged;
    }

    private void OnParameterInfoDocumentChanged(object? sender, DocumentChangeEventArgs e)
    {
        if (!_parameterInfoPopup.IsOpen || _parameterInfoPopup.Info is not { } shown)
            return;
        var headerEnd = shown.ArgumentListStart >= shown.CallStart ? shown.ArgumentListStart : shown.CallStart;
        if (e.Offset < headerEnd)
            _parameterInfoCurrentValid = false;
        while (_parameterInfoOuterCalls.Count > 0)
        {
            var outer = _parameterInfoOuterCalls.Peek();
            var outerEnd = outer.ArgumentListStart >= outer.CallStart ? outer.ArgumentListStart : outer.CallStart;
            if (e.Offset < outerEnd)
                _parameterInfoOuterCalls.Pop();
            else
                break;
        }
    }

    /// <summary>Follows the caret while the tooltip is open: the bold moves with the argument, a nested call takes
    /// over until it is complete, and leaving the call closes the tooltip. While the edit stays inside the open
    /// call, only the text from <see cref="SqlParameterInfo.CallStart"/> to the caret is tokenized.</summary>
    private void RefreshParameterInfo()
    {
        if (!_parameterInfoPopup.IsOpen || _parameterInfoPopup.Info is not { } shown)
            return;

        SqlParameterInfo? info = null;
        var resolved = false;

        if (ParameterInfoRefreshProvider is { } tryRefresh && Document is { } document)
        {
            if (_parameterInfoCurrentValid && TryRefreshCall(tryRefresh, document, shown, out info))
            {
                resolved = true;
                if (info != null && info.CallStart > shown.CallStart)
                    _parameterInfoOuterCalls.Push(shown);
            }
            else
            {
                while (_parameterInfoOuterCalls.Count > 0)
                {
                    var outer = _parameterInfoOuterCalls.Pop();
                    if (TryRefreshCall(tryRefresh, document, outer, out info))
                    {
                        resolved = true;
                        if (info != null && info.CallStart > outer.CallStart)
                            _parameterInfoOuterCalls.Push(outer);
                        break;
                    }
                }
            }
        }

        if (!resolved)
        {
            _parameterInfoOuterCalls.Clear();
            info = ParameterInfoProvider?.Invoke(Text, CaretOffset, false);
        }

        if (info is null)
        {
            DismissParameterInfo();
            return;
        }

        _parameterInfoCurrentValid = true;
        var sameCall = info.CallStart == shown.CallStart && info.Signatures.Count == shown.Signatures.Count;
        if (!sameCall)
            _parameterInfoOverloadChosen = false;
        var index = _parameterInfoOverloadChosen ? _parameterInfoPopup.SignatureIndex : info.SelectedSignature;
        _parameterInfoPopup.Show(info, index, GetParameterInfoAnchor(info));
    }

    private bool TryRefreshCall(
        TryRefreshParameterInfoDelegate tryRefresh,
        TextDocument document,
        SqlParameterInfo call,
        out SqlParameterInfo? refreshed)
    {
        refreshed = null;
        var minCaret = call.ArgumentListStart >= call.CallStart ? call.ArgumentListStart : call.CallStart + 1;
        if (CaretOffset < minCaret || CaretOffset > document.TextLength || call.CallStart < 0)
            return false;
        var callText = document.GetText(call.CallStart, CaretOffset - call.CallStart);
        return tryRefresh(call, callText, CaretOffset, () => Text, out refreshed);
    }

    /// <summary>Anchors the tooltip above the caret line, aligned with the called name when it is on that line.</summary>
    private Rect GetParameterInfoAnchor(SqlParameterInfo info)
    {
        var caret = GetCaretVisualRect();
        if (Document is { } document && info.CallStart >= 0 && info.CallStart <= document.TextLength &&
            document.GetLineByOffset(info.CallStart).LineNumber == TextArea.Caret.Line)
            return caret.WithX(GetOffsetVisualRect(info.CallStart).X);
        return caret;
    }

    /// <summary>Edit ▸ IntelliSense ▸ Quick Info (Ctrl+K, Ctrl+I): shows Quick Info for the identifier at or
    /// just before the caret (QE-004 §5).</summary>
    internal bool ShowQuickInfoAtCaret()
    {
        CancelQuickInfoHover(hide: true);
        var offset = CaretOffset;
        return ShowQuickInfoAt(offset) || (offset > 0 && ShowQuickInfoAt(offset - 1));
    }

    /// <summary>Resolves and shows Quick Info for the character at <paramref name="offset"/>.</summary>
    internal bool ShowQuickInfoAt(int offset)
    {
        if (FindDiagnosticAt(offset) is { } diagnostic)
        {
            _quickInfoPopup.ShowDiagnostic(diagnostic, GetOffsetVisualRect(diagnostic.Start));
            return true;
        }

        if (QuickInfoProvider == null || Document is not { } document || offset < 0 || offset >= document.TextLength ||
            QuickInfoProvider(Text, offset) is not { } info)
        {
            DismissQuickInfo();
            return false;
        }

        _quickInfoPopup.Show(info, GetOffsetVisualRect(info.Start));
        return true;
    }

    private SqlSyntaxDiagnostic? FindDiagnosticAt(int offset) =>
        VisibleDiagnostics.FirstOrDefault(item => offset >= item.Start && offset < item.Start + item.Length);

    /// <summary>Closes the Quick Info tooltip.</summary>
    internal void DismissQuickInfo() => CancelQuickInfoHover(hide: true);

    private void CancelQuickInfoHover(bool hide)
    {
        _quickInfoHoverTimer.Stop();
        _quickInfoHoverPoint = null;
        if (hide)
            _quickInfoPopup.Hide();
    }

    private void OnTextViewPointerMoved(object? sender, PointerEventArgs e)
    {
        var showQuickInfo = EditorOptions.ShowQuickInfoOnHover && QuickInfoProvider != null;
        if ((!showQuickInfo && VisibleDiagnostics.Count == 0) ||
            e.GetCurrentPoint(TextArea.TextView).Properties.IsLeftButtonPressed)
        {
            CancelQuickInfoHover(hide: true);
            return;
        }

        var point = e.GetPosition(TextArea.TextView);
        var offset = GetOffsetAtPoint(point);
        if (_quickInfoPopup.ContainsOffset(offset))
            return;

        _quickInfoPopup.Hide();
        _quickInfoHoverTimer.Stop();
        if (offset < 0)
        {
            _quickInfoHoverPoint = null;
            return;
        }
        _quickInfoHoverPoint = point;
        _quickInfoHoverTimer.Start();
    }

    /// <summary>QE-004 §5: the pointer rested on the text for the hover delay.</summary>
    internal void OnQuickInfoHoverElapsed()
    {
        _quickInfoHoverTimer.Stop();
        if (_quickInfoHoverPoint is not { } point)
            return;
        _quickInfoHoverPoint = null;
        var offset = GetOffsetAtPoint(point);
        if (offset >= 0 && (EditorOptions.ShowQuickInfoOnHover || FindDiagnosticAt(offset) is not null))
            ShowQuickInfoAt(offset);
    }

    /// <summary>Document offset of the character under <paramref name="point"/> (TextView coordinates), or -1
    /// when the point is past the end of a line or below the text.</summary>
    internal int GetOffsetAtPoint(Point point)
    {
        if (Document is not { } document)
            return -1;
        var textView = TextArea.TextView;
        textView.EnsureVisualLines();
        if (textView.GetPositionFloor(point + textView.ScrollOffset) is not { } position || position.IsAtEndOfLine)
            return -1;
        var line = textView.GetVisualLineFromVisualTop(point.Y + textView.ScrollOffset.Y);
        if (line == null)
            return -1;
        var offset = document.GetOffset(position.Location);
        return offset < document.TextLength && document.GetCharAt(offset) is not ('\r' or '\n') ? offset : -1;
    }

    private Rect GetOffsetVisualRect(int offset)
    {
        var textView = TextArea.TextView;
        textView.EnsureVisualLines();
        var location = Document.GetLocation(Math.Clamp(offset, 0, Document.TextLength));
        var visualPosition = textView.GetVisualPosition(new TextViewPosition(location), VisualYPosition.LineTop);
        var lineHeight = textView.DefaultLineHeight > 0 ? textView.DefaultLineHeight : FontSize * 1.3;
        var x = Math.Max(0, visualPosition.X - textView.ScrollOffset.X);
        var y = Math.Max(0, visualPosition.Y - textView.ScrollOffset.Y);
        return new Rect(x, y, 1, lineHeight);
    }

    /// <summary>Closes the completion list without inserting text (QE-004 §7.4, #3).</summary>
    internal void DismissCompletion()
    {
        _activeCompletion = null;
        _completionPopup.Hide();
    }

    /// <summary>Inserts the currently selected completion item and closes the list (QE-004 §7.4, #3).</summary>
    internal bool CommitCompletion() => CommitCompletionItem(_completionPopup.SelectedItem);

    private bool CommitCompletionItem(SqlCompletionItem? item)
    {
        if (item == null || _activeCompletion is not { } active || !CanEdit || Document is not { } document)
        {
            DismissCompletion();
            return false;
        }

        var replaceStart = Math.Clamp(active.ReplaceStart, 0, document.TextLength);
        var replaceLength = Math.Clamp(active.ReplaceLength, 0, document.TextLength - replaceStart);

        _updatingCompletion = true;
        try
        {
            EndTyping();
            _typing.Break();
            document.Replace(replaceStart, replaceLength, item.InsertText);
            TextArea.ClearSelection();
            CaretOffset = replaceStart + item.InsertText.Length;
            DismissCompletion();
        }
        finally
        {
            _updatingCompletion = false;
        }

        TextArea.Focus();
        return true;
    }

    private Rect GetCaretVisualRect()
    {
        var textView = TextArea.TextView;
        textView.EnsureVisualLines();
        var visualPosition = textView.GetVisualPosition(TextArea.Caret.Position, VisualYPosition.LineTop);
        var lineHeight = textView.DefaultLineHeight > 0 ? textView.DefaultLineHeight : FontSize * 1.3;
        var x = Math.Max(0, visualPosition.X - textView.ScrollOffset.X);
        var y = Math.Max(0, visualPosition.Y - textView.ScrollOffset.Y);
        return new Rect(x, y, 1, lineHeight);
    }

    private void OnCaretPositionChangedForCompletion()
    {
        if (_updatingCompletion || !_completionPopup.IsOpen || _activeCompletion is not { } active)
            return;

        if (CaretOffset < active.ReplaceStart || CaretOffset > active.ReplaceStart + active.ReplaceLength + 1)
            DismissCompletion();
    }

    private bool CanEdit => !IsReadOnly && Document != null;

    /// <summary>True on query editors, where Format SQL applies (P2-018 §6).</summary>
    internal bool FormatsSql { get; set; }

    /// <summary>Formatter style at the time of a format: the SQL Formatter settings and the
    /// <c>.editorconfig</c> overrides for the document's file (P2-018 §7.5).</summary>
    internal Func<SqlFormatterOptions>? FormatterOptionsProvider { get; set; }

    /// <summary>The application status bar that reports a format refused for syntax errors.</summary>
    internal ShellStatus? ShellStatus { get; set; }

    /// <summary>P2-018 §7: formats the selection, or the whole document when nothing is selected,
    /// as one undo step. Text that does not parse is left unchanged and the status bar says why.</summary>
    internal void FormatSql()
    {
        if (!CanEdit || !FormatsSql)
            return;
        Format(FormatterOptionsProvider?.Invoke() ?? SqlFormatterOptions.Default, wholeDocument: false);
    }

    /// <summary>P2-018 §7.4: formats the whole document before a save, as one undo step. Returns
    /// false when the text does not parse; it is then left unchanged and the status bar says why.</summary>
    internal bool FormatDocument(SqlFormatterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !CanEdit || Format(options, wholeDocument: true);
    }

    private bool Format(SqlFormatterOptions options, bool wholeDocument)
    {
        if (Document is not { } document)
            return false;

        var selection = TextArea.Selection;
        var text = document.Text;
        var formatAll = wholeDocument || selection.IsEmpty;
        int start, length;
        var reversed = false;
        if (formatAll)
        {
            (start, length) = (0, text.Length);
        }
        else
        {
            var segment = selection.SurroundingSegment;
            (start, length) = (segment.Offset, segment.Length);
            reversed = selection.StartPosition.Location > selection.EndPosition.Location;
        }

        var result = SqlFormatter.FormatRange(text, start, length, options);
        if (!result.Succeeded)
        {
            ShellStatus?.ShowFormatSqlSyntaxErrors();
            return false;
        }

        if (!result.Changed)
            return true;

        var edits = new[] { new TextEdit(start, length, result.Text) };
        var transform = formatAll
            ? new TextTransformResult(edits, null, start + result.MapOffset(CaretOffset - start))
            : new TextTransformResult(edits, new TextSelectionSpan(start, start + result.Text.Length), null);
        ApplyTransformResult(transform, reversed);
        return true;
    }

    /// <summary>QE-002 §7: comments every line touched by the selection (or the caret line) as one undo step.</summary>
    internal void CommentSelection() =>
        ApplyLineTransform(lines => SqlTextTransforms.CommentLines(lines, EditorOptions.TabSize));

    /// <summary>QE-002 §7: removes one leading <c>--</c> from each touched line that has one, as one undo step.</summary>
    internal void UncommentSelection() =>
        ApplyLineTransform(lines => SqlTextTransforms.UncommentLines(lines));

    /// <summary>QE-002 / SH-002 §6: toggles line comments on the touched lines as one undo step.</summary>
    internal void ToggleLineComment() =>
        ApplyLineTransform(lines => SqlTextTransforms.ToggleLineComment(lines, EditorOptions.TabSize));

    /// <summary>QE-002 / SH-002 §6: toggles a T-SQL <c>/* ... */</c> block comment around the selection or caret as one undo step.</summary>
    internal void ToggleBlockComment()
    {
        if (!CanEdit || Document is not { } document)
            return;

        var selection = TextArea.Selection;
        int start, end;
        var reversed = false;
        if (selection.IsEmpty)
        {
            start = end = CaretOffset;
        }
        else
        {
            var segment = selection.SurroundingSegment;
            start = segment.Offset;
            end = segment.EndOffset;
            reversed = selection.StartPosition.Location > selection.EndPosition.Location;
        }

        var result = SqlTextTransforms.ToggleBlockComment(document.Text, start, end);
        ApplyTransformResult(result, reversed);
    }

    /// <summary>QE-002 / SH-002 §6: moves the touched line(s) up by one line as one undo step.</summary>
    internal void MoveSelectedLinesUp() => MoveSelectedLines(up: true);

    /// <summary>QE-002 / SH-002 §6: moves the touched line(s) down by one line as one undo step.</summary>
    internal void MoveSelectedLinesDown() => MoveSelectedLines(up: false);

    /// <summary>QE-002 / SH-002 §6: sorts the selected lines (or all lines when there is no selection) as one undo step.</summary>
    internal void SortSelectedLines()
    {
        if (!CanEdit || Document is not { } document)
            return;

        var selection = TextArea.Selection;
        int firstLine, lastLine;
        if (selection.IsEmpty)
        {
            firstLine = 1;
            lastLine = document.LineCount;
        }
        else
        {
            (firstLine, lastLine) = ResolveTouchedLines(selection);
        }

        if (lastLine <= firstLine)
            return;

        var lines = ReadLineEntries(document, firstLine, lastLine);
        if (SqlTextTransforms.SortLines(lines) is { } result)
            ApplyTransformResult(result, reversed: false);
    }

    /// <summary>QE-002 / SH-002 §6: joins the touched lines (or current and next line when one line is touched) as one undo step.</summary>
    internal void JoinSelectedLines()
    {
        if (!CanEdit || Document is not { } document)
            return;

        var (firstLine, lastLine) = ResolveTouchedLines(TextArea.Selection);
        if (lastLine == firstLine)
        {
            if (firstLine >= document.LineCount)
                return;
            lastLine = firstLine + 1;
        }

        var lines = ReadLineEntries(document, firstLine, lastLine);
        if (SqlTextTransforms.JoinLines(lines) is { } result)
            ApplyTransformResult(result, reversed: false);
    }

    /// <summary>QE-002 / SH-002 §6: expands the selection outward by structural scope.</summary>
    internal void ExpandSelection()
    {
        if (Document is not { } document)
            return;

        var (start, end) = GetCurrentSelectionRange();
        var next = SqlTextTransforms.ExpandSelection(document.Text, start, end);
        if (next.Start == start && next.End == end)
            return;

        Select(next.Start, next.Length);
        CaretOffset = next.End;
    }

    /// <summary>QE-002 / SH-002 §6: expands the selection to full line(s).</summary>
    internal void ExpandSelectionToLine()
    {
        if (Document is not { } document || document.LineCount == 0)
            return;

        var (start, end) = GetCurrentSelectionRange();
        var allLines = ReadLineEntries(document, 1, document.LineCount);
        var next = SqlTextTransforms.ExpandSelectionToLine(allLines, start, end);
        if (next.Start == start && next.End == end)
            return;

        Select(next.Start, next.Length);
        CaretOffset = next.End;
    }

    private void MoveSelectedLines(bool up)
    {
        if (!CanEdit || Document is not { } document)
            return;

        var selection = TextArea.Selection;
        var (firstLine, lastLine) = ResolveTouchedLines(selection);
        if (up && firstLine <= 1)
            return;
        if (!up && lastLine >= document.LineCount)
            return;

        var block = ReadLineEntries(document, firstLine, lastLine);
        var isEmpty = selection.IsEmpty;
        var isRectangle = selection is RectangleSelection;
        var reversed = !isEmpty && !isRectangle && selection.StartPosition.Location > selection.EndPosition.Location;
        var rectStart = isRectangle ? selection.StartPosition : default;
        var rectEnd = isRectangle ? selection.EndPosition : default;

        int selStart, selEnd;
        if (isEmpty)
        {
            selStart = selEnd = CaretOffset;
        }
        else if (isRectangle)
        {
            selStart = selEnd = CaretOffset;
        }
        else
        {
            var segment = selection.SurroundingSegment;
            selStart = segment.Offset;
            selEnd = segment.EndOffset;
        }

        var result = up
            ? SqlTextTransforms.MoveLinesUp(
                ReadLineEntry(document, firstLine - 1), block, selStart, selEnd, !isEmpty && !isRectangle, reversed)
            : SqlTextTransforms.MoveLinesDown(
                block, ReadLineEntry(document, lastLine + 1), selStart, selEnd, !isEmpty && !isRectangle, reversed);

        if (isRectangle)
        {
            ApplyEditsOnly(result.Edits);
            var lineDelta = up ? -1 : 1;
            var nextRectStart = new TextViewPosition(rectStart.Line + lineDelta, rectStart.Column, rectStart.VisualColumn);
            var nextRectEnd = new TextViewPosition(rectEnd.Line + lineDelta, rectEnd.Column, rectEnd.VisualColumn);
            TextArea.Selection = new RectangleSelection(TextArea, nextRectStart, nextRectEnd);
            TextArea.Caret.Position = nextRectEnd;
            return;
        }

        ApplyTransformResult(result, reversed);
    }

    private (int Start, int End) GetCurrentSelectionRange()
    {
        var selection = TextArea.Selection;
        if (selection.IsEmpty)
            return (CaretOffset, CaretOffset);
        var segment = selection.SurroundingSegment;
        return (segment.Offset, segment.EndOffset);
    }

    private static TextLineEntry ReadLineEntry(TextDocument document, int lineNumber)
    {
        var line = document.GetLineByNumber(lineNumber);
        var text = document.GetText(line.Offset, line.Length);
        var delimiter = line.DelimiterLength > 0
            ? document.GetText(line.Offset + line.Length, line.DelimiterLength)
            : string.Empty;
        return new TextLineEntry(line.Offset, text, delimiter);
    }

    private static List<TextLineEntry> ReadLineEntries(TextDocument document, int firstLine, int lastLine)
    {
        var lines = new List<TextLineEntry>(lastLine - firstLine + 1);
        for (var number = firstLine; number <= lastLine; number++)
            lines.Add(ReadLineEntry(document, number));
        return lines;
    }

    /// <summary>P2-003 §7.4: replaces every template parameter token named in
    /// <paramref name="values"/> as one undo step. Returns false when nothing changed.</summary>
    internal bool ReplaceTemplateParameters(IReadOnlyDictionary<string, string> values)
    {
        if (!CanEdit || Document is not { } document)
            return false;
        var edits = TemplateParameters.GetReplacements(document.Text, values);
        if (edits.Count == 0)
            return false;
        ApplyEditsOnly(edits);
        return true;
    }

    private void ApplyEditsOnly(IReadOnlyList<TextEdit> edits)
    {
        if (edits.Count == 0 || Document is not { } document)
            return;

        EndTyping();
        _typing.Break();

        document.BeginUpdate();
        try
        {
            for (var i = edits.Count - 1; i >= 0; i--)
            {
                var edit = edits[i];
                document.Replace(edit.Offset, edit.Length, edit.Replacement);
            }
        }
        finally
        {
            document.EndUpdate();
        }
    }

    private void ApplyTransformResult(TextTransformResult result, bool reversed)
    {
        if (result.Edits.Count == 0 || Document is not { } document)
            return;

        ApplyEditsOnly(result.Edits);

        if (result.Selection is { } sel)
        {
            var nextStart = Math.Clamp(sel.Start, 0, document.TextLength);
            var nextEnd = Math.Clamp(sel.End, nextStart, document.TextLength);
            TextArea.Selection = Selection.Create(TextArea, reversed ? nextEnd : nextStart, reversed ? nextStart : nextEnd);
            CaretOffset = reversed ? nextStart : nextEnd;
        }
        else
        {
            TextArea.ClearSelection();
            if (result.CaretOffset is { } caret)
                CaretOffset = Math.Clamp(caret, 0, document.TextLength);
        }
    }

    /// <summary>True when the margin's whitespace cell reads <c>SPC</c> (QE-002 §4.1).</summary>
    internal bool UsesSpaceIndentation => EditorOptions.UsesSpaceIndentation(Text);

    /// <summary>SH-002 §6 Edit ▸ Advanced ▸ Set Indentation: converts the leading whitespace of every line
    /// to tabs or spaces as one undo step, and makes Tab and new indents use that choice for this
    /// document (shared by split panes and kept when editor settings change) †.</summary>
    internal void SetIndentation(bool useSpaces)
    {
        if (!CanEdit || Document is not { } document)
            return;

        IndentationChoices.AddOrUpdate(document, new StrongBox<bool>(useSpaces));
        var lines = new List<TextLineSpan>(document.LineCount);
        foreach (var line in document.Lines)
            lines.Add(new TextLineSpan(line.Offset, document.GetText(line.Offset, line.Length)));
        var edits = SqlTextTransforms.ConvertIndentation(lines, useSpaces, EditorOptions.TabSize);
        if (edits.Count > 0)
            ApplyEdits(edits, TextArea.Selection);
        if (EditorOptions.InsertSpaces != useSpaces)
            ApplyOptions(EditorOptions with { InsertSpaces = useSpaces });
    }

    /// <summary>QE-002 §7: shifts every touched line right by one indent unit as one undo step.</summary>
    internal void IncreaseIndent() =>
        ApplyLineTransform(lines => SqlTextTransforms.IncreaseIndent(lines, EditorOptions));

    /// <summary>QE-002 §7: shifts every touched line left by up to one indent unit as one undo step.</summary>
    internal void DecreaseIndent() =>
        ApplyLineTransform(lines => SqlTextTransforms.DecreaseIndent(lines, EditorOptions));

    /// <summary>QE-002 §7: converts the selected text to uppercase as one undo step.</summary>
    internal void MakeUppercase() => TransformSelectionCase(toUpper: true);

    /// <summary>QE-002 §7: converts the selected text to lowercase as one undo step.</summary>
    internal void MakeLowercase() => TransformSelectionCase(toUpper: false);

    private void ApplyLineTransform(Func<IReadOnlyList<TextLineSpan>, IReadOnlyList<TextEdit>> transform)
    {
        if (!CanEdit || Document is not { } document)
            return;

        var selection = TextArea.Selection;
        var (firstLine, lastLine) = ResolveTouchedLines(selection);
        var lines = new List<TextLineSpan>(lastLine - firstLine + 1);
        for (var number = firstLine; number <= lastLine; number++)
        {
            var docLine = document.GetLineByNumber(number);
            lines.Add(new TextLineSpan(docLine.Offset, document.GetText(docLine.Offset, docLine.Length)));
        }

        var edits = transform(lines);
        if (edits.Count == 0)
            return;

        ApplyEdits(edits, selection);
    }

    private void TransformSelectionCase(bool toUpper)
    {
        if (!CanEdit || Document is not { } document)
            return;

        var selection = TextArea.Selection;
        if (selection.IsEmpty)
            return;

        var segments = selection.Segments
            .OrderBy(segment => segment.StartOffset)
            .Select(segment => new TextSegmentSpan(segment.StartOffset, document.GetText(segment.StartOffset, segment.Length)))
            .ToArray();

        var edits = SqlTextTransforms.TransformCase(segments, toUpper);
        if (edits.Count == 0)
            return;

        ApplyEdits(edits, selection);
    }

    private (int FirstLine, int LastLine) ResolveTouchedLines(Selection selection)
    {
        var document = Document!;
        if (selection.IsEmpty)
        {
            var line = TextArea.Caret.Line;
            return (line, line);
        }

        if (selection is RectangleSelection)
        {
            var start = Math.Min(selection.StartPosition.Line, selection.EndPosition.Line);
            var end = Math.Max(selection.StartPosition.Line, selection.EndPosition.Line);
            return (start, end);
        }

        var segment = selection.SurroundingSegment;
        var startLine = document.GetLineByOffset(segment.Offset).LineNumber;
        var endDocLine = document.GetLineByOffset(segment.EndOffset);
        return SqlTextTransforms.TouchedLineRange(
            startLine, endDocLine.LineNumber, segment.Length, endDocLine.Offset, segment.EndOffset);
    }

    private void ApplyEdits(IReadOnlyList<TextEdit> edits, Selection selection)
    {
        var document = Document!;
        EndTyping();
        _typing.Break();

        var isEmpty = selection.IsEmpty;
        var isRectangle = selection is RectangleSelection;
        var caretOffset = CaretOffset;
        int startOffset = 0, endOffset = 0;
        var reversed = false;
        TextViewPosition rectStart = default, rectEnd = default;
        if (!isEmpty)
        {
            if (isRectangle)
            {
                rectStart = selection.StartPosition;
                rectEnd = selection.EndPosition;
            }
            else
            {
                var segment = selection.SurroundingSegment;
                startOffset = segment.Offset;
                endOffset = segment.EndOffset;
                reversed = selection.StartPosition.Location > selection.EndPosition.Location;
            }
        }

        document.BeginUpdate();
        try
        {
            for (var i = edits.Count - 1; i >= 0; i--)
            {
                var edit = edits[i];
                document.Replace(edit.Offset, edit.Length, edit.Replacement);
            }
        }
        finally
        {
            document.EndUpdate();
        }

        if (isEmpty)
        {
            var nextCaret = Math.Clamp(
                SqlTextTransforms.AdjustOffset(caretOffset, edits, shiftAtInsertionStart: true),
                0, document.TextLength);
            TextArea.ClearSelection();
            CaretOffset = nextCaret;
        }
        else if (isRectangle)
        {
            TextArea.Selection = new RectangleSelection(TextArea, rectStart, rectEnd);
        }
        else
        {
            var nextStart = Math.Clamp(
                SqlTextTransforms.AdjustOffset(startOffset, edits, shiftAtInsertionStart: false),
                0, document.TextLength);
            var nextEnd = Math.Clamp(
                SqlTextTransforms.AdjustOffset(endOffset, edits, shiftAtInsertionStart: true),
                nextStart, document.TextLength);
            TextArea.Selection = Selection.Create(TextArea, reversed ? nextEnd : nextStart, reversed ? nextStart : nextEnd);
            CaretOffset = reversed ? nextStart : nextEnd;
        }
    }

    private void RemoveConflictingKeyBindings()
    {
        // Let MainWindow / S-21 command bindings handle Ctrl+Shift+U/L instead of AvaloniaEdit defaults.
        var bindings = TextArea.DefaultInputHandler.Editing.KeyBindings;
        foreach (var binding in bindings.Where(binding =>
            binding.Gesture is { KeyModifiers: KeyModifiers.Control | KeyModifiers.Shift, Key: Key.U or Key.L }).ToArray())
            bindings.Remove(binding);
    }

    private bool TryHandleParameterInfoKeyDown(KeyEventArgs e)
    {
        if (!_parameterInfoPopup.IsOpen || e.KeyModifiers != KeyModifiers.None)
            return false;
        switch (e.Key)
        {
            case Key.Escape:
                DismissParameterInfo();
                e.Handled = true;
                return true;
            case Key.Up or Key.Down when SwitchParameterInfoOverload(e.Key == Key.Up ? -1 : 1):
                e.Handled = true;
                return true;
            default:
                return false;
        }
    }

    internal bool TryHandleCompletionKeyDown(KeyEventArgs e)
    {
        if (!_completionPopup.IsOpen)
            return false;

        if (e.Key is Key.LeftCtrl or Key.RightCtrl)
        {
            _completionPopup.SetTranslucent(true);
            return false;
        }

        if (e.Key == Key.Escape)
        {
            // One Esc closes every IntelliSense popup, including Parameter Info under the list (QE-004 §7).
            DismissCompletion();
            DismissParameterInfo();
            e.Handled = true;
            return true;
        }

        if (e.KeyModifiers == KeyModifiers.None)
        {
            switch (e.Key)
            {
                case Key.Tab:
                case Key.Enter:
                    CommitCompletion();
                    e.Handled = true;
                    return true;
                case Key.Up:
                    _completionPopup.MoveSelection(-1);
                    e.Handled = true;
                    return true;
                case Key.Down:
                    _completionPopup.MoveSelection(1);
                    e.Handled = true;
                    return true;
                case Key.PageUp:
                    _completionPopup.PageUp();
                    e.Handled = true;
                    return true;
                case Key.PageDown:
                    _completionPopup.PageDown();
                    e.Handled = true;
                    return true;
                case Key.Back:
                    var replaceStart = _activeCompletion?.ReplaceStart ?? CaretOffset;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!_completionPopup.IsOpen)
                            return;
                        if (CaretOffset < replaceStart)
                            DismissCompletion();
                        else
                            TriggerCompletion();
                    }, DispatcherPriority.Input);
                    return false;
            }
        }

        return false;
    }

    private void HandleEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsFromQuickFind(e))
            return;
        if (_quickInfoPopup.IsOpen && e.Key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
                or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin))
        {
            var escape = e.Key == Key.Escape && !_completionPopup.IsOpen;
            DismissQuickInfo();
            if (escape)
            {
                // One Esc closes both tooltips, as it does with an open completion list (QE-004 §7).
                if (_parameterInfoPopup.IsOpen && e.KeyModifiers == KeyModifiers.None)
                    DismissParameterInfo();
                e.Handled = true;
                return;
            }
        }
        else
            CancelQuickInfoHover(hide: false);

        if (TryHandleCompletionKeyDown(e) || TryHandleSnippetKeyDown(e))
            return;

        if (TryHandleParameterInfoKeyDown(e))
            return;

        if (IncrementalSearch.TryHandleKeyDown(e) || HandleMultipleCaretKey(e))
            return;

        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.G && Document != null)
        {
            _ = ShowGoToLineDialogAsync();
            e.Handled = true;
            return;
        }

        if (CanEdit && e.Key == Key.Tab)
        {
            if (e.KeyModifiers == KeyModifiers.Shift)
            {
                DecreaseIndent();
                e.Handled = true;
                return;
            }
            if (e.KeyModifiers == KeyModifiers.None && !TextArea.Selection.IsEmpty &&
                TextArea.Selection.StartPosition.Line != TextArea.Selection.EndPosition.Line)
            {
                IncreaseIndent();
                e.Handled = true;
                return;
            }
        }

        JumpToDelimiter(sender, e);
    }

    private void HandleEditorKeyUp(object? sender, KeyEventArgs e)
    {
        if (IsFromQuickFind(e))
            return;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl)
            _completionPopup.SetTranslucent(false);
    }

    private void JumpToDelimiter(object? sender, KeyEventArgs e)
    {
        var isCtrlOnly = e.KeyModifiers == KeyModifiers.Control;
        var isCtrlShift = e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift);
        if ((!isCtrlOnly && !isCtrlShift) || (e.Key != Key.OemCloseBrackets && e.KeySymbol != "]"))
            return;

        if (JumpOrSelectToDelimiter(extendSelection: isCtrlShift))
            e.Handled = true;
    }

    private void EndTyping()
    {
        if (!_typingGroupOpen)
            return;
        _typingGroupOpen = false;
        Document?.UndoStack.EndUndoGroup();
    }

    private void OnObjectExplorerDragOver(object? sender, DragEventArgs e)
    {
        if (IsFromQuickFind(e))
            return;
        if (!ObjectExplorerDragDrop.CanAcceptDrop(e.DataTransfer))
            return;

        if (IsReadOnly || Document == null)
        {
            e.DragEffects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var dropOffset = GetDropOffset(e.GetPosition(TextArea.TextView));
        TextArea.ClearSelection();
        TextArea.Caret.Offset = dropOffset;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnObjectExplorerDrop(object? sender, DragEventArgs e)
    {
        if (IsFromQuickFind(e))
            return;
        if (!ObjectExplorerDragDrop.CanAcceptDrop(e.DataTransfer))
            return;

        if (IsReadOnly || Document == null)
        {
            e.DragEffects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;

        var targetDocument = Document;
        var dropOffset = GetDropOffset(e.GetPosition(TextArea.TextView));
        if (ObjectExplorerDragDrop.TryGetImmediateDropText(e.DataTransfer, out var text))
        {
            InsertDroppedObjectName(targetDocument, dropOffset, text);
            return;
        }

        if (ObjectExplorerDragDrop.TryBeginDeferredDropAsync(e.DataTransfer) is { } deferredTask)
        {
            // Track the drop point through edits made while the column lookup is pending.
            var dropAnchor = targetDocument.CreateAnchor(Math.Clamp(dropOffset, 0, targetDocument.TextLength));
            dropAnchor.SurviveDeletion = true;
            _ = InsertDeferredDroppedObjectNameAsync(deferredTask, targetDocument, dropAnchor);
        }
    }

    private async Task InsertDeferredDroppedObjectNameAsync(
        Task<string?> deferredTask,
        TextDocument targetDocument,
        TextAnchor dropAnchor)
    {
        try
        {
            var text = await deferredTask.ConfigureAwait(true);
            if (string.IsNullOrEmpty(text) || IsReadOnly || !ReferenceEquals(Document, targetDocument))
                return;

            InsertDroppedObjectName(targetDocument, dropAnchor.Offset, text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            // Ignore failed lazy column fetch on drop so an unhandled async void / fire-and-forget exception never crashes the UI.
        }
    }

    private void InsertDroppedObjectName(TextDocument document, int offset, string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        EndTyping();
        var clampedOffset = Math.Clamp(offset, 0, document.TextLength);
        document.Replace(clampedOffset, 0, text);
        TextArea.ClearSelection();
        TextArea.Caret.Offset = clampedOffset + text.Length;
        TextArea.Caret.BringCaretToView();
        TextArea.Focus();
    }

    private int GetDropOffset(Point textViewPoint)
    {
        if (Document == null)
            return 0;

        var textView = TextArea.TextView;
        textView.EnsureVisualLines();
        if (textView.GetPosition(textViewPoint + textView.ScrollOffset) is { } position)
            return Document.GetOffset(position.Location);

        return textViewPoint.Y < 0 ? 0 : Document.TextLength;
    }

    private sealed class SqlSmartIndentationStrategy(SqlEditor editor) : IIndentationStrategy
    {
        public void IndentLine(TextDocument document, DocumentLine line)
        {
            if (document == null || line == null || line.PreviousLine is not { } previous)
                return;

            var previousText = document.GetText(previous.Offset, previous.Length);
            var indent = SqlTextTransforms.ComputeAutoIndent(previousText, editor.EditorOptions);
            var existing = TextUtilities.GetWhitespaceAfter(document, line.Offset);
            document.Replace(existing.Offset, existing.Length, indent, OffsetChangeMappingType.RemoveAndInsert);
        }

        public void IndentLines(TextDocument document, int beginLine, int endLine)
        {
            if (document == null)
                return;
            for (var number = Math.Max(1, beginLine); number <= Math.Min(endLine, document.LineCount); number++)
                IndentLine(document, document.GetLineByNumber(number));
        }
    }
}
