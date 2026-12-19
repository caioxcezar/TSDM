using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using Tsdm.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace Tsdm.App;

/// <summary>QE-001 §4 layout: editor pane on top, results pane below a splitter, editor status bar at bottom.</summary>
internal sealed class QueryDocumentView : Grid
{
    // G-Q1-RESULT-LEFT: editor ≈ 45 %, results ≈ 55 % after the first execution.
    private const double DefaultEditorShare = 45;
    private const double DefaultResultsShare = 55;
    private const double SplitHandleWidth = 12;
    private const double SplitHandleHeight = 9;
    private const int ServerDisplayLimit = 30;
    private const int LoginDisplayLimit = 30;

    private static readonly Geometry ConnectedGlyph = Geometry.Parse("M6 1 H8 V5 H12 V1 H14 V5 H16 V8 H14 V11 L11 14 V18 H9 V14 L6 11 V8 H4 V5 H6 Z");
    private static readonly Geometry DisconnectedGlyph = Geometry.Parse("M3 5 L5 3 L7 5 L9 3 L11 5 L7 9 Z M9 11 L13 7 L15 9 L13 11 L16 14 L14 16 L11 13 L9 15 L7 13 Z");
    private static readonly Geometry SuccessGlyph = Geometry.Parse("M1 9 L3 7 L7 11 L15 3 L17 5 L7 15 Z");
    private static readonly Geometry ErrorGlyph = Geometry.Parse("F0 M9 1 L18 17 H0 Z M8 6 H10 V11 H8 Z M8 13 H10 V15 H8 Z");
    private static readonly Geometry CanceledGlyph = Geometry.Parse("F0 M9 0 A9 9 0 1 0 9 18 A9 9 0 1 0 9 0 Z M5 4 L9 8 L13 4 L14 5 L10 9 L14 13 L13 14 L9 10 L5 14 L4 13 L8 9 L4 5 Z");
    private static readonly Geometry EncryptedGlyph = Geometry.Parse("F0 M4.5 7 V5 A3.5 3.5 0 0 1 11.5 5 V7 H13.5 V15 H2.5 V7 Z M6.2 7 V5 A1.8 1.8 0 0 1 9.8 5 V7 Z M7.2 9.5 H8.8 V12.8 H7.2 Z");

    private GridLength _editorHeight = new(DefaultEditorShare, GridUnitType.Star);
    private GridLength _resultsHeight = new(DefaultResultsShare, GridUnitType.Star);
    private readonly TextBlock[] _statusPanels;
    private readonly List<Border> _statusDividers = [];
    private readonly Localizer _language;
    private readonly PathIcon _stateIcon = new() { Width = 12, Height = 12 };
    private readonly Path _spinner = new()
    {
        Width = 12,
        Height = 12,
        Data = Geometry.Parse("M 6,1 A 5,5 0 1 1 1,6"),
        StrokeThickness = 1.5,
        VerticalAlignment = VerticalAlignment.Center
    };
    private string? _statusKey;
    private IDisposable? _statusTextBinding;
    private IDisposable? _stateIconBackgroundBinding;
    private IDisposable? _stateIconForegroundBinding;
    private readonly ThemeVariantScope _editorThemeScope;
    private readonly Grid _editorPane;
    private readonly Grid _splitContainer;
    private readonly Border _splitDragPreview;
    private readonly SettingsStore? _settings;
    private EditorStatusBarOptions _statusBarOptions = EditorStatusBarOptions.Default;
    private string? _connectionCustomColor;
    private string? _serverFullText;
    private string? _loginFullText;
    private string? _databaseFullText;
    private bool _isEncrypted;
    private bool _metricsConnected;
    private TimeSpan _lastElapsed;
    private DateTimeOffset? _lastCompletedAt;
    private long _lastReturnedRows;
    private GridCell? _lastGridCell;
    private IDisposable? _statusBarBackgroundBinding;
    private readonly List<IDisposable> _statusForegroundBindings = [];
    private SqlEditor _activeEditor;
    private SqlEditor? _secondaryEditor;
    private double _splitRatio = EditorSplitLayout.DefaultRatio;
    private bool _isSplit;
    private bool _draggingHandle;
    private bool _draggingDivider;
    private bool _syncingPanes;
    private bool _resultsInSeparateTab;
    private TabControl? _separateTabs;
    private TabItem? _separateQueryTab;
    private TabItem? _separateResultsTab;

    public QueryDocumentView(Localizer language, SettingsStore? settings = null)
    {
        _language = language;
        _settings = settings ?? (Application.Current as DesktopApp)?.Settings;
        Editor = new SqlEditor(language, _settings, useMarginScrollBar: true);
        Editor.Classes.Add("hasSplitHandle");
        _activeEditor = Editor;
        Editor.AddHandler(GotFocusEvent, (_, _) => SetActiveEditor(Editor), RoutingStrategies.Bubble, handledEventsToo: true);
        Editor.PropertyChanged += (_, args) =>
        {
            if (args.Property == SqlEditor.ZoomPercentProperty)
                SyncZoom(Editor, _secondaryEditor);
        };
        Editor.OptionsChanged += (_, options) => SyncOptions(Editor, _secondaryEditor, options);
        Editor.DocumentChanged += (_, _) =>
        {
            if (_secondaryEditor != null && !ReferenceEquals(_secondaryEditor.Document, Editor.Document))
                _secondaryEditor.Document = Editor.Document;
        };

        SplitHandle = CreateSplitHandle(language);
        SplitDivider = CreateSplitDivider(language);
        _splitDragPreview = new Border
        {
            Name = "EditorSplitDragPreview",
            Height = 2,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            IsVisible = false,
            Classes = { "editorSplitPreview" }
        };
        SetRowSpan(SplitHandle, 3);
        SetRowSpan(_splitDragPreview, 3);
        SetRow(SplitDivider, 1);

        _splitContainer = new Grid
        {
            Name = "EditorSplitContainer",
            RowDefinitions = new RowDefinitions("*,0,0"),
            Children = { Editor, SplitDivider, SplitHandle, _splitDragPreview }
        };

        MarginBar = new EditorMarginBar(language, Editor);
        _editorPane = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { _splitContainer, MarginBar, Editor.CompletionPopup.Popup, Editor.QuickInfoPopup.Popup, Editor.ParameterInfoPopup.Popup, Editor.SnippetPopup.Popup } };
        SetRow(MarginBar, 1);
        _editorThemeScope = new ThemeVariantScope { Child = _editorPane };
        ApplyEditorAppearance();
        // Match Theme follows the shell theme's Light or Dark base (SH-001 §7).
        ActualThemeVariantChanged += (_, _) => ApplyEditorAppearance();
        _statusBarOptions = EditorStatusBarOptions.FromSettings(_settings);
        if (_settings != null)
            SubscribeToSettings(_settings, this);
        RowDefinitions = new RowDefinitions("*,Auto,0,Auto");
        Splitter = new GridSplitter
        {
            Height = 4,
            ResizeDirection = GridResizeDirection.Rows,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsVisible = false
        };
        ResultsPane = new ResultsPane(language, _settings) { IsVisible = false };
        ResultsPane.GridPositionChanged += (_, cell) => UpdateGridPosition(cell);

        Status = CreateStatusLabel("QueryStatus");
        EncryptedIcon = new PathIcon
        {
            Name = "QueryStatusEncryptedIcon",
            Data = EncryptedGlyph,
            Width = 11,
            Height = 11,
            Margin = new Thickness(0, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        EncryptedIcon.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStatusEncryptedConnectionName"));
        EncryptedIcon.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "QueryStatusEncryptedConnectionName"));
        ServerStatus = CreateStatusLabel("QueryStatusServer", 224);
        LoginStatus = CreateStatusLabel("QueryStatusLogin", 204);
        DatabaseStatus = CreateStatusLabel("QueryStatusDatabase", 160);
        ElapsedStatus = CreateStatusLabel("QueryStatusElapsed");
        GridPositionStatus = CreateStatusLabel("QueryStatusGridPosition");
        RowsStatus = CreateStatusLabel("QueryStatusRows");
        _statusPanels = [Status, ServerStatus, LoginStatus, DatabaseStatus, ElapsedStatus, GridPositionStatus, RowsStatus];

        var state = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("12,*"),
            Children = { _stateIcon, CreateStatusSpinner(), Status }
        };
        Status.Margin = new Thickness(5, 0, 0, 0);
        SetColumn(Status, 1);
        state.Bind(ToolTip.TipProperty, new Binding(nameof(TextBlock.Text)) { Source = Status });
        var statusGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto,Auto,Auto") };
        statusGrid.Children.Add(state);
        for (var column = 1; column < _statusPanels.Length; column++)
        {
            var label = _statusPanels[column];
            var divider = new Border
            {
                Width = 1,
                Height = 12,
                Opacity = 0.35,
                Margin = new Thickness(7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusDividers.Add(divider);
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(divider);
            if (ReferenceEquals(label, ServerStatus))
                panel.Children.Add(EncryptedIcon);
            panel.Children.Add(label);
            panel.Bind(IsVisibleProperty, new Binding(nameof(IsVisible)) { Source = label });
            SetColumn(panel, column);
            statusGrid.Children.Add(panel);
        }

        StatusBar = new Border
        {
            Name = "QueryStatusBar",
            MinHeight = 22,
            Padding = new Thickness(6, 2),
            Child = statusGrid
        };
        StatusBar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStatusBarName"));
        ApplyStatusBarColor(null);

        ApplyStatusBarLocation();
        Children.Add(_editorThemeScope);
        Children.Add(Splitter);
        Children.Add(ResultsPane);
        Children.Add(StatusBar);
    }

    internal ThemeVariantScope EditorThemeScope => _editorThemeScope;
    internal EditorStatusBarOptions StatusBarOptions => _statusBarOptions;

    private static void SubscribeToSettings(SettingsStore settings, QueryDocumentView view)
    {
        var weak = new WeakReference<QueryDocumentView>(view);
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

    private void OnSettingsChanged(object? sender, string? key)
    {
        var refreshAppearance = key is null || key == SettingsStore.EditorAppearance.Key;
        var refreshStatusBar = EditorStatusBarOptions.IsStatusBarSettingKey(key);
        if (!refreshAppearance && !refreshStatusBar)
            return;

        void Apply()
        {
            if (refreshAppearance)
                ApplyEditorAppearance();
            if (refreshStatusBar)
                ApplyStatusBarOptions();
        }

        if (Dispatcher.UIThread.CheckAccess())
            Apply();
        else
            Dispatcher.UIThread.Post(Apply);
    }

    private void ApplyStatusBarOptions()
    {
        _statusBarOptions = EditorStatusBarOptions.FromSettings(_settings);
        ApplyStatusBarLocation();
        ServerStatus.IsVisible = _statusBarOptions.IncludeServerName && !string.IsNullOrEmpty(_serverFullText);
        EncryptedIcon.IsVisible = _isEncrypted && ServerStatus.IsVisible;
        LoginStatus.IsVisible = _statusBarOptions.IncludeLoginName && !string.IsNullOrEmpty(_loginFullText);
        DatabaseStatus.IsVisible = _statusBarOptions.IncludeDatabaseName && !string.IsNullOrEmpty(_databaseFullText);
        UpdateStatusMetrics(_metricsConnected, _lastElapsed, _lastReturnedRows, _lastCompletedAt);
        ApplyStatusBarColor(_connectionCustomColor);
    }

    private int EditorRow => _statusBarOptions.Location == StatusBarLocationOption.Top ? 1 : 0;
    private int SplitterRow => _statusBarOptions.Location == StatusBarLocationOption.Top ? 2 : 1;
    private int ResultsRow => _statusBarOptions.Location == StatusBarLocationOption.Top ? 3 : 2;

    private void ApplyStatusBarLocation(bool captureCurrentHeights = true)
    {
        var top = _statusBarOptions.Location == StatusBarLocationOption.Top;
        if (_resultsInSeparateTab && _separateTabs != null)
        {
            if (top)
            {
                RowDefinitions[0].Height = GridLength.Auto;
                RowDefinitions[1].Height = GridLength.Star;
                RowDefinitions[2].Height = new GridLength(0);
                RowDefinitions[3].Height = new GridLength(0);
                SetRow(StatusBar, 0);
                SetRow(_separateTabs, 1);
                SetRow(Splitter, 2);
            }
            else
            {
                RowDefinitions[0].Height = GridLength.Star;
                RowDefinitions[1].Height = new GridLength(0);
                RowDefinitions[2].Height = new GridLength(0);
                RowDefinitions[3].Height = GridLength.Auto;
                SetRow(_separateTabs, 0);
                SetRow(Splitter, 1);
                SetRow(StatusBar, 3);
            }
            return;
        }

        if (captureCurrentHeights && ResultsPane.IsVisible)
        {
            var currentEditorRow = GetRow(_editorThemeScope);
            var currentResultsRow = GetRow(ResultsPane);
            if (currentEditorRow < RowDefinitions.Count && currentResultsRow < RowDefinitions.Count)
            {
                _editorHeight = RowDefinitions[currentEditorRow].Height;
                _resultsHeight = RowDefinitions[currentResultsRow].Height;
            }
        }

        if (top)
        {
            RowDefinitions[0].Height = GridLength.Auto;
            RowDefinitions[1].Height = ResultsPane.IsVisible ? _editorHeight : GridLength.Star;
            RowDefinitions[2].Height = GridLength.Auto;
            RowDefinitions[3].Height = ResultsPane.IsVisible ? _resultsHeight : new GridLength(0);
            SetRow(StatusBar, 0);
            SetRow(_editorThemeScope, 1);
            SetRow(Splitter, 2);
            SetRow(ResultsPane, 3);
        }
        else
        {
            RowDefinitions[0].Height = ResultsPane.IsVisible ? _editorHeight : GridLength.Star;
            RowDefinitions[1].Height = GridLength.Auto;
            RowDefinitions[2].Height = ResultsPane.IsVisible ? _resultsHeight : new GridLength(0);
            RowDefinitions[3].Height = GridLength.Auto;
            SetRow(_editorThemeScope, 0);
            SetRow(Splitter, 1);
            SetRow(ResultsPane, 2);
            SetRow(StatusBar, 3);
        }
    }

    private void ApplyEditorAppearance()
    {
        var appearance = _settings?.Get(SettingsStore.EditorAppearance) ?? SettingsStore.EditorAppearance.DefaultValue;
        _editorThemeScope.RequestedThemeVariant = Application.Current is DesktopApp app
            ? app.EditorVariant(appearance, ActualThemeVariant)
            : appearance switch
            {
                EditorAppearanceOption.Light or EditorAppearanceOption.LightHighContrast => ThemeVariant.Light,
                EditorAppearanceOption.Dark or EditorAppearanceOption.DarkHighContrast => ThemeVariant.Dark,
                _ => ThemeCatalog.BaseVariant(ActualThemeVariant)
            };
    }

    public SqlEditor Editor { get; }
    public SqlEditor? SecondaryEditor => _secondaryEditor;
    public SqlEditor ActiveEditor => _activeEditor;
    public Border SplitHandle { get; }
    public Border SplitDivider { get; }
    public bool IsSplit => _isSplit;
    public double SplitRatio => _splitRatio;
    public EditorMarginBar MarginBar { get; }
    public GridSplitter Splitter { get; }
    public ResultsPane ResultsPane { get; }
    public bool ResultsInSeparateTab => _resultsInSeparateTab;
    public TabControl? SeparateTabs => _separateTabs;
    public TabItem? SeparateQueryTab => _separateQueryTab;
    public TabItem? SeparateResultsTab => _separateResultsTab;
    public MessageEditor Output => ResultsPane.Messages;
    public Border StatusBar { get; }
    public TextBlock Status { get; }
    public PathIcon EncryptedIcon { get; }
    public TextBlock ServerStatus { get; }
    public TextBlock LoginStatus { get; }
    public TextBlock DatabaseStatus { get; }
    public TextBlock ElapsedStatus { get; }
    public TextBlock GridPositionStatus { get; }
    public TextBlock RowsStatus { get; }
    public string? ActiveCustomColor { get; private set; }

    /// <summary>Raised once when the secondary split pane is lazily instantiated.</summary>
    internal event EventHandler<SqlEditor>? SecondaryEditorCreated;

    /// <summary>Raised whenever the editor enters or leaves split view.</summary>
    internal event EventHandler? SplitChanged;

    /// <summary>Raised whenever keyboard focus switches between the primary and split editor panes.</summary>
    internal event EventHandler<SqlEditor>? ActiveEditorChanged;

    /// <summary>Toggles split view on (50/50) or off (SH-002 Window ▸ Split Tab).</summary>
    public void ToggleSplit()
    {
        if (_isSplit)
            Unsplit(keepBottomPane: ReferenceEquals(_activeEditor, _secondaryEditor));
        else
            SetSplit(true, EditorSplitLayout.DefaultRatio);
    }

    /// <summary>Splits or unsplits the editor pane (QE-001 §5, §7).</summary>
    public void SetSplit(bool split, double? ratio = null)
    {
        if (!split)
        {
            Unsplit(keepBottomPane: false);
            return;
        }

        var clamped = EditorSplitLayout.ClampRatio(ratio ?? _splitRatio, _splitContainer.Bounds.Height);
        var wasSplit = _isSplit;
        var secondary = EnsureSecondaryEditor();

        if (!wasSplit)
        {
            var initialOffset = FindScrollViewer(Editor)?.Offset ?? default;
            CopyCaretAndSelection(Editor, secondary);
            ApplyScrollOffset(secondary, initialOffset);

            Editor.SetUseMarginScrollBar(false);
            Editor.Classes.Remove("hasSplitHandle");
            secondary.SetUseMarginScrollBar(true);
            MarginBar.SetScrollEditor(secondary);

            SplitHandle.IsVisible = false;
            SplitDivider.IsVisible = true;
            secondary.IsVisible = true;
            _isSplit = true;
        }

        ApplySplitRatio(clamped);

        if (!wasSplit)
            SplitChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes the split view, optionally transferring the bottom pane's caret and scroll
    /// position into the surviving single pane.</summary>
    public void Unsplit(bool keepBottomPane = false)
    {
        if (!_isSplit)
            return;

        var restoreFocus = _secondaryEditor?.IsKeyboardFocusWithin == true || SplitDivider.IsFocused;
        if (keepBottomPane && _secondaryEditor != null)
        {
            CopyCaretAndSelection(_secondaryEditor, Editor);
            if (FindScrollViewer(_secondaryEditor) is { } sourceScroll)
                ApplyScrollOffset(Editor, sourceScroll.Offset);
        }

        _secondaryEditor?.DismissCompletion();
        _secondaryEditor?.IncrementalSearch.End(restoreStatus: true);

        _isSplit = false;
        SplitDivider.IsVisible = false;
        if (_secondaryEditor != null)
            _secondaryEditor.IsVisible = false;

        _splitContainer.RowDefinitions[0].Height = GridLength.Star;
        _splitContainer.RowDefinitions[1].Height = new GridLength(0);
        _splitContainer.RowDefinitions[2].Height = new GridLength(0);

        Editor.SetUseMarginScrollBar(true);
        Editor.Classes.Add("hasSplitHandle");
        MarginBar.SetScrollEditor(Editor);
        SetActiveEditor(Editor);
        SplitHandle.IsVisible = true;

        SplitChanged?.Invoke(this, EventArgs.Empty);
        if (restoreFocus)
            Editor.TextArea.Focus();
    }

    private Border CreateSplitHandle(Localizer language)
    {
        var topBar = new Border { Height = 1, Margin = new Thickness(2, 2, 2, 1), Classes = { "editorSplitHandleGrip" } };
        var bottomBar = new Border { Height = 1, Margin = new Thickness(2, 1, 2, 2), Classes = { "editorSplitHandleGrip" } };
        var grip = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { topBar, bottomBar }
        };
        var handle = new Border
        {
            Name = "EditorSplitHandle",
            Width = SplitHandleWidth,
            Height = SplitHandleHeight,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth),
            Classes = { "editorSplitHandle" },
            Child = grip
        };
        handle.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "EditorSplitHandleTooltip"));
        handle.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditorSplitHandleName"));

        handle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
                return;
            if (e.ClickCount == 2)
            {
                SetSplit(true, EditorSplitLayout.DefaultRatio);
                e.Handled = true;
                return;
            }
            _draggingHandle = true;
            e.Pointer.Capture(handle);
            e.Handled = true;
        };
        handle.PointerMoved += (_, e) =>
        {
            if (!_draggingHandle)
                return;
            var y = e.GetPosition(_splitContainer).Y;
            var height = _splitContainer.Bounds.Height;
            if (EditorSplitLayout.ComputeSplitRatio(y, height) is not null)
            {
                _splitDragPreview.Margin = new Thickness(0, Math.Clamp(y, 0, Math.Max(0, height - 2)), 0, 0);
                _splitDragPreview.IsVisible = true;
            }
            else
            {
                _splitDragPreview.IsVisible = false;
            }
            e.Handled = true;
        };
        handle.PointerReleased += (_, e) =>
        {
            if (!_draggingHandle)
                return;
            _draggingHandle = false;
            _splitDragPreview.IsVisible = false;
            if (Equals(e.Pointer.Captured, handle))
                e.Pointer.Capture(null);
            var y = e.GetPosition(_splitContainer).Y;
            if (EditorSplitLayout.ComputeSplitRatio(y, _splitContainer.Bounds.Height) is { } ratio)
                SetSplit(true, ratio);
            e.Handled = true;
        };
        handle.PointerCaptureLost += (_, _) =>
        {
            _draggingHandle = false;
            _splitDragPreview.IsVisible = false;
        };
        return handle;
    }

    private Border CreateSplitDivider(Localizer language)
    {
        var divider = new Border
        {
            Name = "EditorSplitDivider",
            Height = EditorSplitLayout.DividerHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth),
            Focusable = true,
            IsVisible = false,
            Classes = { "editorSplitDivider" }
        };
        divider.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditorSplitDividerName"));

        divider.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(divider).Properties.IsLeftButtonPressed)
                return;
            if (e.ClickCount == 2)
            {
                Unsplit(keepBottomPane: ReferenceEquals(_activeEditor, _secondaryEditor));
                e.Handled = true;
                return;
            }
            _draggingDivider = true;
            divider.Classes.Add("dragging");
            e.Pointer.Capture(divider);
            e.Handled = true;
        };
        divider.PointerMoved += (_, e) =>
        {
            if (!_draggingDivider)
                return;
            var y = e.GetPosition(_splitContainer).Y;
            if (EditorSplitLayout.ComputeSplitRatio(y, _splitContainer.Bounds.Height) is { } ratio)
                ApplySplitRatio(ratio);
            e.Handled = true;
        };
        divider.PointerReleased += (_, e) =>
        {
            if (!_draggingDivider)
                return;
            _draggingDivider = false;
            divider.Classes.Remove("dragging");
            if (Equals(e.Pointer.Captured, divider))
                e.Pointer.Capture(null);
            var y = e.GetPosition(_splitContainer).Y;
            var height = _splitContainer.Bounds.Height;
            if (EditorSplitLayout.ComputeSplitRatio(y, height) is { } ratio)
                ApplySplitRatio(ratio);
            else
                Unsplit(keepBottomPane: EditorSplitLayout.ShouldKeepBottomPaneOnCollapse(y, height));
            e.Handled = true;
        };
        divider.PointerCaptureLost += (_, _) =>
        {
            _draggingDivider = false;
            divider.Classes.Remove("dragging");
        };
        divider.KeyDown += (_, e) =>
        {
            if (!_isSplit)
                return;
            if (e.Key == Key.Up)
            {
                ApplySplitRatio(EditorSplitLayout.AdjustRatio(_splitRatio, -EditorSplitLayout.KeyboardResizeStep, _splitContainer.Bounds.Height));
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                ApplySplitRatio(EditorSplitLayout.AdjustRatio(_splitRatio, EditorSplitLayout.KeyboardResizeStep, _splitContainer.Bounds.Height));
                e.Handled = true;
            }
        };
        return divider;
    }

    private SqlEditor EnsureSecondaryEditor()
    {
        if (_secondaryEditor != null)
            return _secondaryEditor;

        var secondary = new SqlEditor(
            _language,
            _settings,
            useMarginScrollBar: true,
            changeBarTracker: Editor.ChangeBar.Tracker,
            trackBookmarkLineChanges: false)
        {
            Name = "SecondarySqlEditor",
            IsVisible = false,
            IsReadOnly = Editor.IsReadOnly,
            Document = Editor.Document,
            EngineMajorVersion = Editor.EngineMajorVersion,
            BatchSeparator = Editor.BatchSeparator,
            CompletionProvider = Editor.CompletionProvider,
            CompletionPolicy = Editor.CompletionPolicy
        };
        secondary.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "SqlEditorSecondaryName"));
        _syncingPanes = true;
        try
        {
            secondary.ZoomPercent = Editor.ZoomPercent;
            secondary.ApplyOptions(Editor.EditorOptions);
        }
        finally
        {
            _syncingPanes = false;
        }
        secondary.AddHandler(GotFocusEvent, (_, _) => SetActiveEditor(secondary), RoutingStrategies.Bubble, handledEventsToo: true);
        secondary.PropertyChanged += (_, args) =>
        {
            if (args.Property == SqlEditor.ZoomPercentProperty)
                SyncZoom(secondary, Editor);
        };
        secondary.OptionsChanged += (_, options) => SyncOptions(secondary, Editor, options);

        SetRow(secondary, 2);
        _splitContainer.Children.Insert(2, secondary);
        _editorPane.Children.Add(secondary.CompletionPopup.Popup);
        _editorPane.Children.Add(secondary.QuickInfoPopup.Popup);
        _editorPane.Children.Add(secondary.ParameterInfoPopup.Popup);
        _editorPane.Children.Add(secondary.SnippetPopup.Popup);
        _secondaryEditor = secondary;
        SecondaryEditorCreated?.Invoke(this, secondary);
        return secondary;
    }

    private void ApplySplitRatio(double ratio)
    {
        _splitRatio = EditorSplitLayout.ClampRatio(ratio, _splitContainer.Bounds.Height);
        _splitContainer.RowDefinitions[0].Height = new GridLength(_splitRatio, GridUnitType.Star);
        _splitContainer.RowDefinitions[1].Height = new GridLength(EditorSplitLayout.DividerHeight);
        _splitContainer.RowDefinitions[2].Height = new GridLength(1.0 - _splitRatio, GridUnitType.Star);
    }

    private void SetActiveEditor(SqlEditor editor)
    {
        if (ReferenceEquals(_activeEditor, editor))
            return;
        _activeEditor = editor;
        MarginBar.SetActiveEditor(editor);
        ActiveEditorChanged?.Invoke(this, editor);
    }

    private void SyncZoom(SqlEditor source, SqlEditor? target)
    {
        if (_syncingPanes || target == null || target.ZoomPercent == source.ZoomPercent)
            return;
        _syncingPanes = true;
        try
        {
            target.ZoomPercent = source.ZoomPercent;
        }
        finally
        {
            _syncingPanes = false;
        }
    }

    private void SyncOptions(SqlEditor source, SqlEditor? target, EditorOptions options)
    {
        if (_syncingPanes || target == null || target.EditorOptions == options)
            return;
        _syncingPanes = true;
        try
        {
            target.ApplyOptions(options);
        }
        finally
        {
            _syncingPanes = false;
        }
    }

    private static ScrollViewer? FindScrollViewer(SqlEditor editor) =>
        editor.GetVisualDescendants().OfType<ScrollViewer>()
            .FirstOrDefault(sv => sv.Name == "PART_ScrollViewer");

    private static void ApplyScrollOffset(SqlEditor target, Vector offset)
    {
        if (FindScrollViewer(target) is { } existing)
        {
            existing.Offset = offset;
            return;
        }

        void OnApplied(object? sender, TemplateAppliedEventArgs args)
        {
            target.TemplateApplied -= OnApplied;
            if (args.NameScope.Find<ScrollViewer>("PART_ScrollViewer") is { } viewer)
                Dispatcher.UIThread.Post(() => viewer.Offset = offset, DispatcherPriority.Loaded);
        }

        target.TemplateApplied += OnApplied;
    }

    private static void CopyCaretAndSelection(SqlEditor source, SqlEditor target)
    {
        if (target.Document is not { } document)
            return;
        var clampedCaret = Math.Clamp(source.CaretOffset, 0, document.TextLength);
        target.CaretOffset = clampedCaret;
        if (source.TextArea.Selection.IsEmpty)
        {
            target.TextArea.ClearSelection();
            return;
        }

        if (source.TextArea.Selection is RectangleSelection rect)
        {
            target.TextArea.Selection = new RectangleSelection(target.TextArea, rect.StartPosition, rect.EndPosition);
            return;
        }

        var start = Math.Clamp(document.GetOffset(source.TextArea.Selection.StartPosition.Location), 0, document.TextLength);
        var end = Math.Clamp(document.GetOffset(source.TextArea.Selection.EndPosition.Location), 0, document.TextLength);
        target.TextArea.Selection = Selection.Create(target.TextArea, start, end);
    }

    public bool ResultsVisible
    {
        get => ResultsPane.IsVisible;
        set
        {
            if (value == ResultsPane.IsVisible)
                return;
            if (_resultsInSeparateTab)
            {
                ResultsPane.IsVisible = value;
                Splitter.IsVisible = false;
                if (_separateResultsTab != null)
                {
                    _separateResultsTab.IsVisible = value;
                    if (!value && _separateTabs?.SelectedItem == _separateResultsTab)
                        _separateTabs.SelectedItem = _separateQueryTab;
                }
                return;
            }
            if (value)
            {
                RowDefinitions[EditorRow].Height = _editorHeight;
                RowDefinitions[ResultsRow].Height = _resultsHeight;
            }
            else
            {
                _editorHeight = RowDefinitions[EditorRow].Height;
                _resultsHeight = RowDefinitions[ResultsRow].Height;
                RowDefinitions[EditorRow].Height = GridLength.Star;
                RowDefinitions[ResultsRow].Height = new GridLength(0);
            }
            ResultsPane.IsVisible = Splitter.IsVisible = value;
        }
    }

    /// <summary>Switches between split editor/results view and "Display results in a separate tab"
    /// mode (QE-008 §5).</summary>
    public void SetResultsPresentation(bool separateTab)
    {
        if (separateTab == _resultsInSeparateTab)
            return;

        if (separateTab)
        {
            if (ResultsPane.IsVisible)
            {
                _editorHeight = RowDefinitions[EditorRow].Height;
                _resultsHeight = RowDefinitions[ResultsRow].Height;
            }
            Children.Remove(_editorThemeScope);
            Children.Remove(ResultsPane);
            EnsureSeparateTabs();
            _separateQueryTab!.Content = _editorThemeScope;
            _separateResultsTab!.Content = ResultsPane;
            _separateResultsTab.IsVisible = ResultsPane.IsVisible;
            _separateTabs!.SelectedItem = _separateQueryTab;
            Splitter.IsVisible = false;
            _resultsInSeparateTab = true;
            Children.Insert(0, _separateTabs);
            ApplyStatusBarLocation();
        }
        else
        {
            _resultsInSeparateTab = false;
            if (_separateTabs != null)
                Children.Remove(_separateTabs);
            if (_separateQueryTab != null)
                _separateQueryTab.Content = null;
            if (_separateResultsTab != null)
                _separateResultsTab.Content = null;
            Children.Insert(0, _editorThemeScope);
            Children.Insert(2, ResultsPane);
            Splitter.IsVisible = ResultsPane.IsVisible;
            ApplyStatusBarLocation(captureCurrentHeights: false);
        }
    }

    public void SelectQueryTab()
    {
        if (_resultsInSeparateTab && _separateTabs != null && _separateQueryTab != null)
            _separateTabs.SelectedItem = _separateQueryTab;
    }

    public void SelectResultsTab()
    {
        if (_resultsInSeparateTab && _separateTabs != null && _separateResultsTab is { IsVisible: true })
            _separateTabs.SelectedItem = _separateResultsTab;
    }

    private void EnsureSeparateTabs()
    {
        if (_separateTabs != null)
            return;

        var queryHeader = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        queryHeader.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "SeparateQueryTab"));
        _separateQueryTab = new TabItem
        {
            Name = "SeparateQueryTab",
            Header = queryHeader
        };
        _separateQueryTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "SeparateQueryTab"));

        var resultsHeader = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        resultsHeader.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "ResultsTab"));
        _separateResultsTab = new TabItem
        {
            Name = "SeparateResultsTab",
            Header = resultsHeader,
            IsVisible = false
        };
        _separateResultsTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ResultsTab"));

        _separateTabs = new TabControl
        {
            Name = "QueryResultsSeparateTabs",
            TabStripPlacement = Avalonia.Controls.Dock.Top,
            Classes = { "resultTabs" },
            Items = { _separateQueryTab, _separateResultsTab }
        };
    }

    private static TextBlock CreateStatusLabel(string name, double maxWidth = double.PositiveInfinity) => new()
    {
        Name = name,
        MaxWidth = maxWidth,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    private Border CreateStatusSpinner()
    {
        var spinner = new Border { Child = _spinner };
        var rotation = new Animation { Duration = TimeSpan.FromSeconds(1), IterationCount = IterationCount.Infinite };
        rotation.Children.Add(new KeyFrame
        {
            Cue = new Cue(0),
            Setters = { new Setter(RotateTransform.AngleProperty, 0d) }
        });
        rotation.Children.Add(new KeyFrame
        {
            Cue = new Cue(1),
            Setters = { new Setter(RotateTransform.AngleProperty, 360d) }
        });
        spinner.Styles.Add(new Style(selector => selector.OfType<Path>().Class("queryStatusSpinning")) { Animations = { rotation } });
        return spinner;
    }

    public void SetStatus(string resourceKey)
    {
        if (_statusKey == resourceKey)
            return;
        _statusKey = resourceKey;
        _statusTextBinding?.Dispose();
        _statusTextBinding = Status.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, resourceKey));
        var glyph = resourceKey switch
        {
            "QueryConnectedStatus" => ConnectedGlyph,
            "QueryDisconnectedStatus" => DisconnectedGlyph,
            "QuerySucceededStatus" => SuccessGlyph,
            "QueryErrorsStatus" => ErrorGlyph,
            "QueryCanceledStatus" => CanceledGlyph,
            _ => null
        };
        _stateIcon.Data = glyph;
        _stateIcon.IsVisible = glyph != null;
        _stateIconBackgroundBinding?.Dispose();
        string? background = resourceKey switch
        {
            "QuerySucceededStatus" => "EditorStatusBarSuccessBrush",
            "QueryErrorsStatus" => "EditorStatusBarWarningBrush",
            "QueryCanceledStatus" => "EditorStatusBarCanceledBrush",
            _ => null
        };
        _stateIconBackgroundBinding = background == null ? null : _stateIcon.Bind(PathIcon.BackgroundProperty,
            new DynamicResourceExtension(background));
        SetStateIconForeground();
        _spinner.IsVisible = glyph == null;
        if (glyph == null)
            _spinner.Classes.Add("queryStatusSpinning");
        else
            _spinner.Classes.Remove("queryStatusSpinning");
    }

    /// <summary>Updates the editor status bar connection panels and custom color (QE-005 §7, QE-007 §7).</summary>
    public void UpdateConnectionStatus(string? server, string? version, string? productLevel,
        string? loginDisplay, string? database, string? customColor, bool isEncrypted = false)
    {
        string? fullServer = server;
        if (server != null && Version.TryParse(version, out var engineVersion))
        {
            string shortVersion = engineVersion.ToString(2);
            string release = string.IsNullOrEmpty(productLevel)
                ? shortVersion : _language.Format("QueryStatusVersionFormat", shortVersion, productLevel);
            fullServer = _language.Format("QueryStatusServerFormat", server, release);
        }
        _serverFullText = fullServer;
        _loginFullText = loginDisplay;
        _databaseFullText = database;
        _connectionCustomColor = customColor;
        _isEncrypted = isEncrypted;
        UpdateLabel(ServerStatus, fullServer, LimitLength(fullServer, ServerDisplayLimit),
            string.IsNullOrEmpty(productLevel) ? version : _language.Format("QueryStatusVersionFormat", version, productLevel),
            _statusBarOptions.IncludeServerName);
        EncryptedIcon.IsVisible = _isEncrypted && ServerStatus.IsVisible;
        UpdateLabel(LoginStatus, loginDisplay, LimitLength(loginDisplay, LoginDisplayLimit, middle: true),
            include: _statusBarOptions.IncludeLoginName);
        UpdateLabel(DatabaseStatus, database, database, include: _statusBarOptions.IncludeDatabaseName);
        var effectiveColor = ResolveEffectiveStatusBarColor(customColor);
        if (!string.Equals(ActiveCustomColor, effectiveColor, StringComparison.Ordinal))
            ApplyStatusBarColor(customColor);
    }

    public void UpdateStatusMetrics(bool connected, TimeSpan elapsed, long returnedRows, DateTimeOffset? completedAt = null)
    {
        _metricsConnected = connected;
        _lastElapsed = elapsed;
        _lastCompletedAt = completedAt;
        _lastReturnedRows = returnedRows;
        ElapsedStatus.IsVisible = connected;
        RowsStatus.IsVisible = connected && _statusBarOptions.IncludeRowCount;
        ElapsedStatus.Text = connected
            ? EditorStatusBarOptions.FormatExecutionTime(elapsed, completedAt, _statusBarOptions.DisplayExecutionTime)
            : string.Empty;
        RowsStatus.Text = connected ? _language.Format("QueryStatusRowsFormat",
            returnedRows.ToString("N0", CultureInfo.CurrentCulture)) : string.Empty;
        RefreshGridPositionStatus();
    }

    /// <summary>Updates the QE-007 §5 grid position panel (<c>Row: r, Col: c</c>) from the active grid cell.</summary>
    public void UpdateGridPosition(GridCell? cell)
    {
        _lastGridCell = cell;
        RefreshGridPositionStatus();
    }

    private void RefreshGridPositionStatus()
    {
        var visible = _metricsConnected && _statusBarOptions.IncludeSelectedRowAndColumn;
        GridPositionStatus.IsVisible = visible;
        if (!visible)
        {
            GridPositionStatus.Text = string.Empty;
            AutomationProperties.SetName(GridPositionStatus, null);
            return;
        }

        var (row, column) = EditorStatusBarOptions.ToOneBasedGridPosition(_lastGridCell);
        var text = _language.Format("QueryStatusGridPositionFormat", row, column);
        GridPositionStatus.Text = text;
        AutomationProperties.SetName(GridPositionStatus, text);
    }

    private static string? LimitLength(string? text, int limit, bool middle = false)
    {
        if (text == null || text.Length <= limit)
            return text;
        var elements = StringInfo.ParseCombiningCharacters(text);
        if (elements.Length <= limit)
            return text;
        const string ellipsis = "...";
        var available = limit - ellipsis.Length;
        if (!middle)
            return text[..elements[available]] + ellipsis;
        return text[..elements[available / 2]] + ellipsis + text[elements[elements.Length - (available + 1) / 2]..];
    }

    private static void UpdateLabel(TextBlock panel, string? fullText, string? display, string? tooltip = null, bool include = true)
    {
        panel.Text = display ?? string.Empty;
        panel.IsVisible = include && !string.IsNullOrEmpty(fullText);
        ToolTip.SetTip(panel, tooltip ?? fullText);
        AutomationProperties.SetName(panel, fullText);
    }

    private string? ResolveEffectiveStatusBarColor(string? customColor)
    {
        if (ConnectionProfile.NormalizeCustomColor(customColor) is { } perConnection)
            return perConnection;

        var configured = _statusBarOptions.SingleServerConnectionsColor;
        if (!string.Equals(configured, StatusBarColorPalette.DefaultSingleServerColor, StringComparison.OrdinalIgnoreCase))
            return StatusBarColorPalette.TryResolveHex(configured);

        return null;
    }

    private void ApplyStatusBarColor(string? customColor)
    {
        _statusBarBackgroundBinding?.Dispose();
        _statusBarBackgroundBinding = null;
        foreach (var binding in _statusForegroundBindings)
            binding.Dispose();
        _statusForegroundBindings.Clear();

        if (ResolveEffectiveStatusBarColor(customColor) is { } hex && Color.TryParse(hex, out var color))
        {
            ActiveCustomColor = hex;
            StatusBar.Background = new SolidColorBrush(color);
        }
        else
        {
            ActiveCustomColor = null;
            _statusBarBackgroundBinding = StatusBar.Bind(Border.BackgroundProperty,
                new DynamicResourceExtension("EditorStatusBarDefaultBrush"));
        }
        string foreground = StatusForegroundResource();
        foreach (var panel in _statusPanels)
            _statusForegroundBindings.Add(panel.Bind(TextBlock.ForegroundProperty,
                new DynamicResourceExtension(foreground)));
        foreach (var divider in _statusDividers)
            _statusForegroundBindings.Add(divider.Bind(Border.BackgroundProperty, new DynamicResourceExtension(foreground)));
        _statusForegroundBindings.Add(EncryptedIcon.Bind(PathIcon.ForegroundProperty,
            new DynamicResourceExtension(foreground)));
        _statusForegroundBindings.Add(_spinner.Bind(Shape.StrokeProperty, new DynamicResourceExtension(foreground)));
        SetStateIconForeground();
    }

    private string StatusForegroundResource() => ActiveCustomColor is not { } customColor
        ? "EditorStatusBarDefaultForegroundBrush"
        : ConnectionProfile.PrefersDarkForeground(customColor) ? "EditorStatusBarDarkTextBrush" : "EditorStatusBarLightTextBrush";

    private void SetStateIconForeground()
    {
        _stateIconForegroundBinding?.Dispose();
        string foreground = _statusKey switch
        {
            "QueryErrorsStatus" => "EditorStatusBarDarkTextBrush",
            "QuerySucceededStatus" or "QueryCanceledStatus" => "EditorStatusBarLightTextBrush",
            _ => StatusForegroundResource()
        };
        _stateIconForegroundBinding = _stateIcon.Bind(PathIcon.ForegroundProperty, new DynamicResourceExtension(foreground));
    }
}
