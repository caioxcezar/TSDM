using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class ShellToolbar : Border
{
    private const double RowHeight = 28;
    protected override Type StyleKeyOverride => typeof(Border);
    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
    private readonly SettingsStore? _settings;
    private readonly ToolbarStrip _strip;
    private readonly List<MenuItem> _visibilityItems = [];
    private bool _secondRow;
    private double _offset;

    public ShellToolbar(Localizer language, CommandRegistry commands, SettingsStore? settings)
    {
        _language = language;
        _commands = commands;
        _settings = settings;
        var placement = settings?.Get(SettingsStore.StandardToolbarPlacement);
        _secondRow = placement?.SecondRow ?? false;
        _offset = double.IsFinite(placement?.Offset ?? 0) ? Math.Max(0, placement?.Offset ?? 0) : 0;
        Classes.Add("toolbar");

        var grip = new Border
        {
            Width = 16,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new PathIcon
            {
                Width = 8,
                Height = 12,
                Data = Geometry.Parse("M 1,0 H 3 V 2 H 1 Z M 5,0 H 7 V 2 H 5 Z " +
                    "M 1,5 H 3 V 7 H 1 Z M 5,5 H 7 V 7 H 5 Z M 1,10 H 3 V 12 H 1 Z M 5,10 H 7 V 12 H 5 Z")
            }
        };
        grip.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        grip.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ToolbarGrip"));
        grip.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "ToolbarGrip"));
        Point? press = null;
        grip.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
                return;
            press = args.GetPosition(this);
            args.Pointer.Capture(grip);
            args.Handled = true;
        };
        grip.PointerCaptureLost += (_, _) => press = null;
        grip.PointerReleased += (_, args) =>
        {
            if (press is not { } start || args.Pointer.Captured != grip)
                return;
            var end = args.GetPosition(this);
            args.Pointer.Capture(null);
            args.Handled = true;
            if (double.Hypot(end.X - start.X, end.Y - start.Y) < 4 || end.X < 0 || end.X > Bounds.Width ||
                end.Y < 0 || end.Y >= 2 * RowHeight)
                return;

            _secondRow = end.Y >= RowHeight;
            _offset = Math.Max(0, end.X - grip.Width / 2);
            ApplyPlacement();
            Save(SettingsStore.StandardToolbarPlacement, new ToolbarPlacement(_secondRow, _offset));
        };

        _strip = new ToolbarStrip(language, commands, grip,
            ("NewQuery", "ToolbarNewQuery"), ("ConnectObjectExplorer", "ConnectAction"));
        _strip.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "StandardToolbar"));
        Child = _strip;
        ApplyPlacement();

        commands.Global.Register("StandardToolbarVisibility", () =>
        {
            SetVisible(!_strip.IsVisible);
            Save(SettingsStore.ShowStandardToolbar, _strip.IsVisible);
        });
        SetVisible(settings?.Get(SettingsStore.ShowStandardToolbar) ?? true);
        ContextMenu = new ContextMenu();
        foreach (var item in CreateVisibilityItems())
            ContextMenu.Items.Add(item);
    }

    public MenuItem[] CreateVisibilityItems() =>
    [
        CreateVisibilityItem("SqlEditorToolbar"),
        CreateVisibilityItem("StandardToolbarVisibility"),
        CreateVisibilityItem("TableDesignerToolbar"),
        CreateVisibilityItem("TextEditorToolbar")
    ];

    private MenuItem CreateVisibilityItem(string key)
    {
        var item = new MenuItem { Name = key, Command = _commands[key], ToggleType = MenuItemToggleType.CheckBox };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        if (key == "StandardToolbarVisibility")
        {
            item.IsChecked = _strip.IsVisible;
            _visibilityItems.Add(item);
        }
        return item;
    }

    private void SetVisible(bool visible)
    {
        _strip.IsVisible = visible;
        foreach (var item in _visibilityItems)
            item.IsChecked = visible;
    }

    private void ApplyPlacement()
    {
        _strip.Margin = new Thickness(0, _secondRow ? RowHeight : 0, 0, 0);
        _strip.Offset = _offset;
        _strip.InvalidateMeasure();
    }

    private void Save<T>(Setting<T> setting, T value)
    {
        try
        {
            _settings?.Set(setting, value);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(_language.Format("ToolbarSettingsWriteError", ex.Message));
        }
    }

    private sealed class ToolbarStrip : Panel
    {
        private readonly Border _grip;
        private readonly Button _overflow;
        private readonly MenuFlyout _menu = new() { Placement = PlacementMode.BottomEdgeAlignedRight };
        private readonly (Button Button, MenuItem MenuItem)[] _actions;
        private int _visibleCount = -1;
        private double _left;

        public double Offset { get; set; }

        public ToolbarStrip(Localizer language, CommandRegistry commands, Border grip,
            params (string Command, string Label)[] actions)
        {
            _grip = grip;
            _overflow = new Button
            {
                Content = new PathIcon { Width = 10, Height = 6, Data = Geometry.Parse("M 0,0 H 2 L 5,3 L 8,0 H 10 L 5,6 Z") },
                Flyout = _menu,
                Height = 24,
                Padding = new Thickness(6, 0)
            };
            _overflow.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ToolbarOverflow"));
            _overflow.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "ToolbarOverflow"));
            _actions = actions.Select(action =>
            {
                var command = commands[action.Command];
                var button = new Button
                {
                    Name = action.Command,
                    Command = command,
                    Height = 24,
                    Padding = new Thickness(6, 0)
                };
                var menuItem = new MenuItem { Name = action.Command, Command = command };
                button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, action.Label));
                menuItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, action.Label));
                return (button, menuItem);
            }).ToArray();

            Children.Add(_grip);
            foreach (var action in _actions)
                Children.Add(action.Button);
            Children.Add(_overflow);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var constraint = new Size(double.PositiveInfinity, RowHeight);
            _grip.Measure(constraint);
            _overflow.Measure(constraint);
            var reserved = _grip.DesiredSize.Width + _overflow.DesiredSize.Width;
            var available = Math.Max(0, availableSize.Width - reserved);
            _left = Math.Min(Offset, available);
            var remaining = available - _left;
            var visibleCount = 0;
            foreach (var (button, _) in _actions)
            {
                // Measure the natural size even after the button has moved to the menu.
                button.IsVisible = true;
                button.Measure(constraint);
                var fits = button.DesiredSize.Width <= remaining;
                button.IsVisible = fits;
                if (fits)
                {
                    remaining -= button.DesiredSize.Width;
                    visibleCount++;
                }
                else
                {
                    remaining = -1;
                }
            }

            if (visibleCount != _visibleCount)
            {
                _visibleCount = visibleCount;
                _menu.Items.Clear();
                foreach (var action in _actions.Skip(_visibleCount))
                    _menu.Items.Add(action.MenuItem);
                _overflow.IsEnabled = _menu.Items.Count != 0;
            }

            return new Size(_left + reserved + _actions.Take(_visibleCount).Sum(action => action.Button.DesiredSize.Width), RowHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var x = _left;
            Arrange(_grip);
            foreach (var (button, _) in _actions.Take(_visibleCount))
                Arrange(button);
            Arrange(_overflow);
            return finalSize;

            void Arrange(Control control)
            {
                var width = Math.Min(control.DesiredSize.Width, Math.Max(0, finalSize.Width - x));
                control.Arrange(new Rect(x, 0, width, finalSize.Height));
                x += width;
            }
        }
    }
}
