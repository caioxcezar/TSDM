using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-001 §4 layout: editor pane on top, results pane below a splitter, editor status bar at bottom.</summary>
internal sealed class QueryDocumentView : Grid
{
    // G-Q1-RESULT-LEFT: editor ≈ 45 %, results ≈ 55 % after the first execution.
    private const double DefaultEditorShare = 45;
    private const double DefaultResultsShare = 55;

    private GridLength _editorHeight = new(DefaultEditorShare, GridUnitType.Star);
    private GridLength _resultsHeight = new(DefaultResultsShare, GridUnitType.Star);
    private readonly TextBlock[] _statusPanels;
    private readonly ThemeVariantScope _editorThemeScope;
    private readonly SettingsStore? _settings;
    private IDisposable? _statusBarBackgroundBinding;
    private readonly List<IDisposable> _statusForegroundBindings = [];

    public QueryDocumentView(Localizer language, SettingsStore? settings = null)
    {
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

        Status = new TextBlock { Name = "QueryStatus", VerticalAlignment = VerticalAlignment.Center };
        ServerStatus = new TextBlock
        {
            Name = "QueryStatusServer",
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        LoginStatus = new TextBlock
        {
            Name = "QueryStatusLogin",
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        DatabaseStatus = new TextBlock
        {
            Name = "QueryStatusDatabase",
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _statusPanels = [Status, ServerStatus, LoginStatus, DatabaseStatus];

        var statusGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };
        SetColumn(ServerStatus, 1);
        SetColumn(LoginStatus, 2);
        SetColumn(DatabaseStatus, 3);
        statusGrid.Children.Add(Status);
        statusGrid.Children.Add(ServerStatus);
        statusGrid.Children.Add(LoginStatus);
        statusGrid.Children.Add(DatabaseStatus);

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

    /// <summary>Updates the editor status bar connection panels and custom color (QE-005 §7, QE-007 §7).</summary>
    public void UpdateConnectionStatus(string? statusText, string? server, string? loginDisplay,
        string? database, string? customColor)
    {
        if (statusText != null)
            Status.Text = statusText;
        ServerStatus.Text = server ?? string.Empty;
        ServerStatus.IsVisible = !string.IsNullOrEmpty(server);
        LoginStatus.Text = loginDisplay ?? string.Empty;
        LoginStatus.IsVisible = !string.IsNullOrEmpty(loginDisplay);
        DatabaseStatus.Text = database ?? string.Empty;
        DatabaseStatus.IsVisible = !string.IsNullOrEmpty(database);
        ApplyStatusBarColor(customColor);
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
            var foregroundKey = ConnectionProfile.PrefersDarkForeground(hex)
                ? "EditorStatusBarDarkTextBrush"
                : "EditorStatusBarLightTextBrush";
            foreach (var panel in _statusPanels)
                _statusForegroundBindings.Add(panel.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension(foregroundKey)));
            return;
        }

        ActiveCustomColor = null;
        _statusBarBackgroundBinding = StatusBar.Bind(Border.BackgroundProperty,
            new DynamicResourceExtension("EditorStatusBarDefaultBrush"));
        foreach (var panel in _statusPanels)
            _statusForegroundBindings.Add(panel.Bind(TextBlock.ForegroundProperty,
                new DynamicResourceExtension("EditorStatusBarDefaultForegroundBrush")));
    }
}
