using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Tsdm.App;

/// <summary>
/// A drawn title row (SH-001 §4, S-39). The main window shows the TSDM icon, the menu bar, the
/// window title and Minimize, Maximize/Restore and Close; a dialog shows its heading and the
/// buttons its window allows (<see cref="Window.CanMinimize"/>, <see cref="Window.CanMaximize"/>).
/// With the native title bar (<see cref="NativeTitleBarVariable"/>) only the leading content is shown.
/// </summary>
internal sealed class ShellTitleBar : Border
{
    /// <summary>Set to 1 to keep the desktop's own title bar instead of TSDM's.</summary>
    internal const string NativeTitleBarVariable = "TSDM_NATIVE_TITLEBAR";

    // Original glyphs on a 10x10 grid.
    private static readonly Geometry MinimizeGeometry = Geometry.Parse("M0,5.5 H10");
    private static readonly Geometry MaximizeGeometry = Geometry.Parse("M0.5,0.5 H9.5 V9.5 H0.5 Z");
    private static readonly Geometry RestoreGeometry = Geometry.Parse("M0.5,2.5 H7.5 V9.5 H0.5 Z M2.5,2.5 V0.5 H9.5 V7.5 H7.5");
    private static readonly Geometry CloseGeometry = Geometry.Parse("M0,0 L10,10 M10,0 L0,10");

    private readonly Window _window;
    private readonly Action _requestClose;
    private readonly Path? _maximizeGlyph;
    private readonly LocExtension _maximizeTip = new("TitleBarMaximize");
    private readonly LocExtension _restoreTip = new("TitleBarRestore");
    private bool? _maximizedShown;

    /// <param name="leading">The menu bar (main window) or the heading (dialog).</param>
    /// <param name="showIconAndTitle">Show the TSDM icon and the window title (main window only).</param>
    internal ShellTitleBar(Window window, Control leading, bool nativeTitleBar, Action? requestClose = null,
        bool showIconAndTitle = true)
    {
        _window = window;
        // A programmatic Window.Close skips the save prompts, so the owner passes its close request.
        _requestClose = requestClose ?? window.Close;
        Classes.Add("titleBar");
        IsNative = nativeTitleBar;
        if (nativeTitleBar)
        {
            Child = leading;
            return;
        }
        if (!showIconAndTitle)
            Classes.Add("dialogTitleBar");

        var mark = new Image
        {
            Name = "PART_TitleBarIcon",
            Source = AppIcon.Load(32),
            Width = 16,
            Height = 16,
            Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapInterpolationMode(mark, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);

        var title = new TextBlock
        {
            Name = "PART_TitleText",
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(12, 0),
            IsHitTestVisible = false
        };
        title.Classes.Add("titleBarText");
        title.Bind(TextBlock.TextProperty, new Binding(nameof(Window.Title)) { Source = window });

        // The free space around the title is the drag area.
        DragArea = new Panel { Name = "PART_TitleDragArea" };
        if (showIconAndTitle)
            DragArea.Children.Add(title);
        DragArea.Classes.Add("titleDragArea");
        DragArea.PointerPressed += OnDragAreaPressed;
        DragArea.ContextMenu = CreateWindowMenu();

        MinimizeButton = CaptionButton("PART_MinimizeButton", "TitleBarMinimize", MinimizeGeometry);
        MinimizeButton.Click += (_, _) => _window.WindowState = WindowState.Minimized;
        MinimizeButton.Bind(IsVisibleProperty, new Binding(nameof(Window.CanMinimize)) { Source = window });
        _maximizeGlyph = Glyph(MaximizeGeometry);
        MaximizeButton = CaptionButton("PART_MaximizeButton", null, _maximizeGlyph);
        MaximizeButton.Click += (_, _) => ToggleMaximized();
        MaximizeButton.Bind(IsVisibleProperty, new Binding(nameof(Window.CanMaximize)) { Source = window });
        CloseButton = CaptionButton("PART_CloseButton", "TitleBarClose", CloseGeometry);
        CloseButton.Classes.Add("close");
        CloseButton.Click += (_, _) => _requestClose();
        foreach (var button in new[] { MinimizeButton, MaximizeButton, CloseButton })
            KeepFocusOnPointerClick(button);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto,Auto") };
        if (showIconAndTitle)
            grid.Children.Add(mark);
        Grid.SetColumn(leading, 1);
        grid.Children.Add(leading);
        Grid.SetColumn(DragArea, 2);
        grid.Children.Add(DragArea);
        Grid.SetColumn(MinimizeButton, 3);
        grid.Children.Add(MinimizeButton);
        Grid.SetColumn(MaximizeButton, 4);
        grid.Children.Add(MaximizeButton);
        Grid.SetColumn(CloseButton, 5);
        grid.Children.Add(CloseButton);
        Child = grid;

        SyncWindowState();
        window.PropertyChanged += OnWindowPropertyChanged;
        DetachedFromVisualTree += (_, _) => window.PropertyChanged -= OnWindowPropertyChanged;
    }

    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>True when the desktop draws the title bar (<see cref="NativeTitleBarVariable"/>).</summary>
    internal bool IsNative { get; }
    internal Panel? DragArea { get; }
    internal Button? MinimizeButton { get; }
    internal Button? MaximizeButton { get; }
    internal Button? CloseButton { get; }

    internal static bool NativeTitleBarRequested(Func<string, string?> environment) =>
        environment(NativeTitleBarVariable) == "1";

    /// <summary>Removes the desktop's title bar and keeps its frame, shadow and resize edges.</summary>
    internal static void ApplyDecorations(Window window, Control content)
    {
        window.ExtendClientAreaToDecorationsHint = true;
        window.WindowDecorations = WindowDecorations.BorderOnly;
        content.Margin = window.WindowDecorationMargin;
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowDecorationMarginProperty)
                content.Margin = window.WindowDecorationMargin;
        };
    }

    internal void ToggleMaximized()
    {
        if (_window.CanMaximize || _window.WindowState == WindowState.Maximized)
            _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnDragAreaPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(DragArea).Properties.IsLeftButtonPressed)
            return;
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            ToggleMaximized();
            return;
        }
        if (_window.WindowState != WindowState.FullScreen)
            _window.BeginMoveDrag(e);
    }

    /// <summary>A mouse click on a caption button hands focus back to the control that had it
    /// (for example the editor); keyboard activation keeps focus on the button.</summary>
    private static void KeepFocusOnPointerClick(Button button)
    {
        IInputElement? focusBeforePointer = null;
        button.AddHandler(PointerPressedEvent, (_, _) =>
            focusBeforePointer = TopLevel.GetTopLevel(button)?.FocusManager?.GetFocusedElement(),
            RoutingStrategies.Tunnel);
        button.Click += (_, _) =>
        {
            var previous = focusBeforePointer;
            focusBeforePointer = null;
            if (previous is InputElement { IsEffectivelyVisible: true } element && !ReferenceEquals(previous, button))
                element.Focus();
        };
    }

    private ContextMenu CreateWindowMenu()
    {
        var restore = MenuItem("TitleBarMenuRestore", () => _window.WindowState = WindowState.Normal);
        var minimize = MenuItem("TitleBarMenuMinimize", () => _window.WindowState = WindowState.Minimized);
        var maximize = MenuItem("TitleBarMenuMaximize", () => _window.WindowState = WindowState.Maximized);
        var close = MenuItem("TitleBarMenuClose", _requestClose);
        close.InputGesture = new KeyGesture(Key.F4, KeyModifiers.Alt);
        var menu = new ContextMenu { Items = { restore, minimize, maximize, new Separator(), close } };
        menu.Opening += (_, _) =>
        {
            var state = _window.WindowState;
            minimize.IsVisible = _window.CanMinimize;
            restore.IsVisible = maximize.IsVisible = _window.CanMaximize;
            restore.IsEnabled = state != WindowState.Normal;
            maximize.IsEnabled = state != WindowState.Maximized;
        };
        return menu;

        static MenuItem MenuItem(string key, Action action)
        {
            var item = new MenuItem { Name = key };
            item.Bind(Avalonia.Controls.Primitives.HeaderedSelectingItemsControl.HeaderProperty, new LocExtension(key).ProvideValue());
            item.Click += (_, _) => action();
            return item;
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty)
            SyncWindowState();
    }

    private void SyncWindowState()
    {
        var maximized = _window.WindowState == WindowState.Maximized;
        if (_maximizedShown == maximized || _maximizeGlyph == null || MaximizeButton == null)
            return;
        _maximizedShown = maximized;
        _maximizeGlyph.Data = maximized ? RestoreGeometry : MaximizeGeometry;
        var tip = (maximized ? _restoreTip : _maximizeTip).ProvideValue();
        MaximizeButton.Bind(AutomationProperties.NameProperty, tip);
        MaximizeButton.Bind(ToolTip.TipProperty, tip);
        Classes.Set("maximized", maximized);
    }

    private static Path Glyph(Geometry geometry)
    {
        var path = new Path { Data = geometry, Width = 10, Height = 10, Stretch = Stretch.None };
        path.Classes.Add("captionGlyph");
        return path;
    }

    private static Button CaptionButton(string name, string? tipKey, Geometry geometry) =>
        CaptionButton(name, tipKey, Glyph(geometry));

    private static Button CaptionButton(string name, string? tipKey, Path glyph)
    {
        // Focusable so keyboard users can Tab to the caption buttons and press Enter or Space.
        var button = new Button { Name = name, Content = glyph };
        button.Classes.Add("captionButton");
        if (tipKey != null)
        {
            var tip = new LocExtension(tipKey).ProvideValue();
            button.Bind(AutomationProperties.NameProperty, tip);
            button.Bind(ToolTip.TipProperty, tip);
        }
        return button;
    }
}
