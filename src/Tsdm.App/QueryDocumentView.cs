using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Tsdm.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace Tsdm.App;

/// <summary>QE-001 §4 layout: editor pane on top, results pane below a splitter, editor status bar at bottom.</summary>
internal sealed class QueryDocumentView : Grid
{
    // G-Q1-RESULT-LEFT: editor ≈ 45 %, results ≈ 55 % after the first execution.
    private const double DefaultEditorShare = 45;
    private const double DefaultResultsShare = 55;
    private const int ServerDisplayLimit = 30;
    private const int LoginDisplayLimit = 30;

    private static readonly Geometry ConnectedGlyph = Geometry.Parse("M6 1 H8 V5 H12 V1 H14 V5 H16 V8 H14 V11 L11 14 V18 H9 V14 L6 11 V8 H4 V5 H6 Z");
    private static readonly Geometry DisconnectedGlyph = Geometry.Parse("M3 5 L5 3 L7 5 L9 3 L11 5 L7 9 Z M9 11 L13 7 L15 9 L13 11 L16 14 L14 16 L11 13 L9 15 L7 13 Z");
    private static readonly Geometry SuccessGlyph = Geometry.Parse("M1 9 L3 7 L7 11 L15 3 L17 5 L7 15 Z");
    private static readonly Geometry ErrorGlyph = Geometry.Parse("F0 M9 1 L18 17 H0 Z M8 6 H10 V11 H8 Z M8 13 H10 V15 H8 Z");
    private static readonly Geometry CanceledGlyph = Geometry.Parse("F0 M9 0 A9 9 0 1 0 9 18 A9 9 0 1 0 9 0 Z M5 4 L9 8 L13 4 L14 5 L10 9 L14 13 L13 14 L9 10 L5 14 L4 13 L8 9 L4 5 Z");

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
    private readonly SettingsStore? _settings;
    private IDisposable? _statusBarBackgroundBinding;
    private readonly List<IDisposable> _statusForegroundBindings = [];

    public QueryDocumentView(Localizer language, SettingsStore? settings = null)
    {
        _language = language;
        _settings = settings ?? (Application.Current as DesktopApp)?.Settings;
        Editor = new SqlEditor(language, _settings, useMarginScrollBar: true);
        MarginBar = new EditorMarginBar(language, Editor);
        var editorPane = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { Editor, MarginBar, Editor.CompletionPopup.Popup } };
        SetRow(MarginBar, 1);
        _editorThemeScope = new ThemeVariantScope { Child = editorPane };
        ApplyEditorAppearance();
        if (_settings != null)
        {
            AttachedToVisualTree += (_, _) => _settings.Changed += OnSettingsChanged;
            DetachedFromVisualTree += (_, _) => _settings.Changed -= OnSettingsChanged;
            _settings.Changed += OnSettingsChanged;
        }
        RowDefinitions = new RowDefinitions("*,Auto,0,Auto");
        Splitter = new GridSplitter
        {
            Height = 4,
            ResizeDirection = GridResizeDirection.Rows,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsVisible = false
        };
        ResultsPane = new ResultsPane(language) { IsVisible = false };

        Status = CreateStatusLabel("QueryStatus");
        ServerStatus = CreateStatusLabel("QueryStatusServer", 224);
        LoginStatus = CreateStatusLabel("QueryStatusLogin", 204);
        DatabaseStatus = CreateStatusLabel("QueryStatusDatabase", 160);
        ElapsedStatus = CreateStatusLabel("QueryStatusElapsed");
        RowsStatus = CreateStatusLabel("QueryStatusRows");
        _statusPanels = [Status, ServerStatus, LoginStatus, DatabaseStatus, ElapsedStatus, RowsStatus];

        var state = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("12,*"),
            Children = { _stateIcon, CreateStatusSpinner(), Status }
        };
        Status.Margin = new Thickness(5, 0, 0, 0);
        SetColumn(Status, 1);
        state.Bind(ToolTip.TipProperty, new Binding(nameof(TextBlock.Text)) { Source = Status });
        var statusGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto,Auto") };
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
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Children = { divider, label } };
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

        SetRow(Splitter, 1);
        SetRow(ResultsPane, 2);
        SetRow(StatusBar, 3);
        Children.Add(_editorThemeScope);
        Children.Add(Splitter);
        Children.Add(ResultsPane);
        Children.Add(StatusBar);
    }

    internal ThemeVariantScope EditorThemeScope => _editorThemeScope;

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (key is not null && key != SettingsStore.EditorAppearance.Key)
            return;
        if (Dispatcher.UIThread.CheckAccess())
            ApplyEditorAppearance();
        else
            Dispatcher.UIThread.Post(ApplyEditorAppearance);
    }

    private void ApplyEditorAppearance()
    {
        var appearance = _settings?.Get(SettingsStore.EditorAppearance) ?? SettingsStore.EditorAppearance.DefaultValue;
        _editorThemeScope.RequestedThemeVariant = appearance switch
        {
            EditorAppearanceOption.Light or EditorAppearanceOption.LightHighContrast => ThemeVariant.Light,
            EditorAppearanceOption.Dark or EditorAppearanceOption.DarkHighContrast => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public SqlEditor Editor { get; }
    public EditorMarginBar MarginBar { get; }
    public GridSplitter Splitter { get; }
    public ResultsPane ResultsPane { get; }
    public MessageEditor Output => ResultsPane.Messages;
    public Border StatusBar { get; }
    public TextBlock Status { get; }
    public TextBlock ServerStatus { get; }
    public TextBlock LoginStatus { get; }
    public TextBlock DatabaseStatus { get; }
    public TextBlock ElapsedStatus { get; }
    public TextBlock RowsStatus { get; }
    public string? ActiveCustomColor { get; private set; }

    public bool ResultsVisible
    {
        get => ResultsPane.IsVisible;
        set
        {
            if (value == ResultsPane.IsVisible)
                return;
            if (value)
            {
                RowDefinitions[0].Height = _editorHeight;
                RowDefinitions[2].Height = _resultsHeight;
            }
            else
            {
                _editorHeight = RowDefinitions[0].Height;
                _resultsHeight = RowDefinitions[2].Height;
                RowDefinitions[0].Height = GridLength.Star;
                RowDefinitions[2].Height = new GridLength(0);
            }
            ResultsPane.IsVisible = Splitter.IsVisible = value;
        }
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
        string? loginDisplay, string? database, string? customColor)
    {
        string? fullServer = server;
        if (server != null && Version.TryParse(version, out var engineVersion))
        {
            string shortVersion = engineVersion.ToString(2);
            string release = string.IsNullOrEmpty(productLevel)
                ? shortVersion : _language.Format("QueryStatusVersionFormat", shortVersion, productLevel);
            fullServer = _language.Format("QueryStatusServerFormat", server, release);
        }
        UpdateLabel(ServerStatus, fullServer, LimitLength(fullServer, ServerDisplayLimit),
            string.IsNullOrEmpty(productLevel) ? version : _language.Format("QueryStatusVersionFormat", version, productLevel));
        UpdateLabel(LoginStatus, loginDisplay, LimitLength(loginDisplay, LoginDisplayLimit, middle: true));
        UpdateLabel(DatabaseStatus, database, database);
        if (!string.Equals(ActiveCustomColor, ConnectionProfile.NormalizeCustomColor(customColor), StringComparison.Ordinal))
            ApplyStatusBarColor(customColor);
    }

    public void UpdateStatusMetrics(bool connected, TimeSpan elapsed, long returnedRows)
    {
        ElapsedStatus.IsVisible = RowsStatus.IsVisible = connected;
        ElapsedStatus.Text = connected
            ? FormattableString.Invariant($"{elapsed.Ticks / TimeSpan.TicksPerHour:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}")
            : string.Empty;
        RowsStatus.Text = connected ? _language.Format("QueryStatusRowsFormat",
            returnedRows.ToString("N0", CultureInfo.CurrentCulture)) : string.Empty;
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

    private static void UpdateLabel(TextBlock panel, string? fullText, string? display, string? tooltip = null)
    {
        panel.Text = display ?? string.Empty;
        panel.IsVisible = !string.IsNullOrEmpty(fullText);
        ToolTip.SetTip(panel, tooltip ?? fullText);
        AutomationProperties.SetName(panel, fullText);
    }

    private void ApplyStatusBarColor(string? customColor)
    {
        _statusBarBackgroundBinding?.Dispose();
        _statusBarBackgroundBinding = null;
        foreach (var binding in _statusForegroundBindings)
            binding.Dispose();
        _statusForegroundBindings.Clear();

        if (ConnectionProfile.NormalizeCustomColor(customColor) is { } hex && Color.TryParse(hex, out var color))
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
