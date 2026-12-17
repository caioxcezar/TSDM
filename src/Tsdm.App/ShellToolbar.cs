using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The Standard toolbar (SH-003): the button set from <see cref="StandardToolbarLayout"/>,
/// enabled through the command registry, with a grip, an overflow menu and Add or Remove Buttons.</summary>
internal sealed class ShellToolbar : Border
{
    private const double RowHeight = 28;

    /// <summary>SH-003 §7 Behavior 2: tooltips appear after 500 ms hover.</summary>
    private const int TooltipDelay = 500;

    // Original stroke icons on a 16×16 grid.
    private static readonly Dictionary<string, string> IconGeometry = new(StringComparer.Ordinal)
    {
        ["NavigateBackward"] = "M13,8 H3 M7,4 L3,8 L7,12",
        ["NavigateForward"] = "M3,8 H13 M9,4 L13,8 L9,12",
        ["OpenFile"] = "M1.5,13 V3.5 H6 L7.5,5 H12 V7 M1.5,13 L4,7 H14.5 L12,13 Z",
        ["SaveDocument"] = "M2.5,2.5 H11 L13.5,5 V13.5 H2.5 Z M5,2.5 V6 H10 V2.5 M5,13.5 V9.5 H11 V13.5",
        ["SaveAll"] = "M5,5 H11.5 L14,7.5 V14.5 H5 Z M7,5 V8 H11 V5 M2,11.5 V2 H9.5",
        ["NewQuery"] = "M3.5,1.5 H9.5 L12.5,4.5 V14.5 H3.5 Z M9.5,1.5 V4.5 H12.5 M8,7 V12 M5.5,9.5 H10.5",
        ["DatabaseEngineQuery"] = "M3,4 A5,2 0 1 0 13,4 A5,2 0 1 0 3,4 M3,4 V12 A5,2 0 0 0 13,12 V4 M3,8 A5,2 0 0 0 13,8",
        ["Undo"] = "M5.5,3.5 L2.5,6.5 L5.5,9.5 M2.5,6.5 H9.5 A3.5,3.5 0 0 1 9.5,13.5 H6",
        ["Redo"] = "M10.5,3.5 L13.5,6.5 L10.5,9.5 M13.5,6.5 H6.5 A3.5,3.5 0 0 0 6.5,13.5 H10"
    };

    // SH-003 §5 control 3: the arrow shows TSDM's File ▸ Open submenu (SH-002); null is a separator.
    private static readonly string?[] OpenMenuCommands =
        ["OpenProject", "MergeExtendedEvents", null, "OpenFile", null, "OpenFileNewConnection", "OpenFileDisconnected"];

    protected override Type StyleKeyOverride => typeof(Border);
    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
    private readonly SettingsStore? _settings;
    private readonly KeyBindingMap? _keyMap;
    private readonly ToolbarStrip _strip;
    private readonly Entry[] _entries;
    private readonly MenuItem _addRemove;
    private readonly List<MenuItem> _visibilityItems = [];
    private readonly List<MenuItem> _sqlEditorVisibilityItems = [];
    private readonly List<MenuItem> _textEditorVisibilityItems = [];
    private bool _sqlEditorVisible;
    private bool _textEditorVisible;
    private string[] _removed;
    private string? _documentName;
    private bool _secondRow;
    private double _offset;

    /// <summary>The active document's editor, for the Undo and Redo step lists.</summary>
    public Func<SqlEditor?>? ActiveEditor { get; set; }

    /// <summary>Recent backward navigation locations for the Navigate Backward drop-down (SH-003 §5, Q-26).</summary>
    public Func<IReadOnlyList<NavigationDropDownEntry>>? BackwardNavigationEntries { get; set; }

    public ShellToolbar(Localizer language, CommandRegistry commands, SettingsStore? settings,
        KeyBindingMap? keyMap = null)
    {
        _language = language;
        _commands = commands;
        _settings = settings;
        _keyMap = keyMap;
        var placement = settings?.Get(SettingsStore.StandardToolbarPlacement);
        _secondRow = placement?.SecondRow ?? false;
        _offset = double.IsFinite(placement?.Offset ?? 0) ? Math.Max(0, placement?.Offset ?? 0) : 0;
        _removed = settings?.Get(SettingsStore.StandardToolbarRemovedButtons) ?? [];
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

        _entries = [.. StandardToolbarLayout.Buttons.Select(CreateEntry)];
        _addRemove = new MenuItem { Name = "ToolbarAddRemoveButtons" };
        _addRemove.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "ToolbarAddRemoveButtons"));
        foreach (var entry in _entries)
            _addRemove.Items.Add(entry.CheckItem);
        _addRemove.Items.Add(new Separator());
        var reset = new MenuItem { Name = "ToolbarReset", Command = new RelayCommand(ResetToolbar) };
        reset.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "ToolbarReset"));
        _addRemove.Items.Add(reset);

        _strip = new ToolbarStrip(language, grip, _addRemove);
        _strip.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "StandardToolbar"));
        Child = _strip;
        ApplyButtons();
        ApplyPlacement();
        UpdateTexts();

        commands.Global.Register("StandardToolbarVisibility", () =>
        {
            SetVisible(!_strip.IsVisible);
            Save(SettingsStore.ShowStandardToolbar, _strip.IsVisible);
        });
        SetVisible(settings?.Get(SettingsStore.ShowStandardToolbar) ?? true);
        ContextMenu = new ContextMenu();
        foreach (var item in CreateVisibilityItems())
            ContextMenu.Items.Add(item);

        if (_keyMap != null)
            _keyMap.Changed += KeyMapChanged;
        AttachedToVisualTree += (_, _) =>
        {
            language.PropertyChanged += LanguageChanged;
            if (_keyMap != null)
            {
                _keyMap.Changed -= KeyMapChanged;
                _keyMap.Changed += KeyMapChanged;
                UpdateTexts();
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            language.PropertyChanged -= LanguageChanged;
            if (_keyMap != null)
                _keyMap.Changed -= KeyMapChanged;
        };
    }

    public MenuItem[] CreateVisibilityItems() =>
    [
        CreateVisibilityItem("SqlEditorToolbar"),
        CreateVisibilityItem("StandardToolbarVisibility"),
        CreateVisibilityItem("TableDesignerToolbar"),
        CreateVisibilityItem("TextEditorToolbar")
    ];

    /// <summary>SH-003 §5 control 4: Save carries the active document's name.</summary>
    internal void UpdateContext(string? documentName)
    {
        if (string.Equals(_documentName, documentName, StringComparison.Ordinal))
            return;
        _documentName = documentName;
        UpdateTexts();
    }

    private Entry CreateEntry(ToolbarButton spec)
    {
        var command = _commands[spec.Command];
        Control control;
        switch (spec.Kind)
        {
            case ToolbarButtonKind.SplitButton:
                var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
                FillDropDown(spec.Command, flyout);
                control = new SplitButton { Content = CreateIcon(spec.Command), Command = command, Flyout = flyout };
                break;
            case ToolbarButtonKind.TextButton:
                var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
                text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, spec.LabelKey));
                control = new Button
                {
                    Command = command,
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 4,
                        Children = { CreateIcon(spec.Command), text }
                    }
                };
                break;
            default:
                control = new Button { Content = CreateIcon(spec.Command), Command = command };
                break;
        }

        control.Name = spec.Command;
        control.Classes.Add("standardToolButton");
        ToolTip.SetShowDelay(control, TooltipDelay);

        var overflowItem = new MenuItem { Name = spec.Command, Command = command, Icon = CreateIcon(spec.Command) };
        var checkItem = new MenuItem
        {
            Name = spec.Command,
            ToggleType = MenuItemToggleType.CheckBox,
            Icon = CreateIcon(spec.Command),
            Command = new RelayCommand(() => ToggleButton(spec.Command))
        };
        return new Entry(spec, control, overflowItem, checkItem);
    }

    private void FillDropDown(string command, MenuFlyout flyout)
    {
        switch (command)
        {
            case "NavigateBackward":
                // SH-003 §5 control 1: recent locations from navigation history (QE-002 §7, Q-26).
                flyout.Opening += (_, _) =>
                {
                    flyout.Items.Clear();
                    var entries = BackwardNavigationEntries?.Invoke() ?? [];
                    foreach (var entry in entries)
                    {
                        var loc = entry.Location;
                        var label = string.IsNullOrEmpty(loc.LinePreview)
                            ? _language.Format("NavigateLocationEntry", loc.FileName, loc.Line)
                            : _language.Format("NavigateLocationEntryWithPreview", loc.FileName, loc.Line, loc.LinePreview);
                        flyout.Items.Add(new MenuItem
                        {
                            Header = label.Replace("_", "__", StringComparison.Ordinal),
                            Command = _commands["NavigateBackward"],
                            CommandParameter = entry.StepsBack
                        });
                    }
                };
                break;
            case "OpenFile":
                foreach (var name in OpenMenuCommands)
                {
                    if (name == null)
                    {
                        flyout.Items.Add(new Separator());
                        continue;
                    }
                    var item = new MenuItem { Name = name, Command = _commands[name] };
                    item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, name));
                    flyout.Items.Add(item);
                }
                break;
            case "Undo" or "Redo":
                // SH-003 §5 controls 8 and 9: entry n undoes or redoes n steps.
                flyout.Opening += (_, _) =>
                {
                    flyout.Items.Clear();
                    var editor = ActiveEditor?.Invoke();
                    var redo = command == "Redo";
                    var steps = Math.Min(StandardToolbarLayout.MaxListedUndoSteps,
                        editor == null ? 0 : redo ? editor.RedoStepCount : editor.UndoStepCount);
                    for (var n = 1; n <= steps; n++)
                    {
                        flyout.Items.Add(new MenuItem
                        {
                            Header = n == 1 ? _language[redo ? "RedoStepsOne" : "UndoStepsOne"]
                                : _language.Format(redo ? "RedoStepsMany" : "UndoStepsMany", n),
                            Command = _commands[command],
                            CommandParameter = n
                        });
                    }
                };
                break;
        }
    }

    private static Control CreateIcon(string command)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse(IconGeometry[command]),
            StrokeThickness = 1.3,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension(command == "NewQuery" ? "AccentBrush" : "TextBrush"));
        return path;
    }

    private string Label(ToolbarButton spec) =>
        spec.Command == "SaveDocument" && !string.IsNullOrEmpty(_documentName)
            ? _language.Format("SaveDocumentNamed", _documentName)
            : _language[spec.LabelKey];

    private string Tooltip(ToolbarButton spec) =>
        KeyStrokeAdapter.FormatToolbarTooltip(_language, _keyMap, Label(spec), spec.Command, spec.Shortcut);

    private void KeyMapChanged(object? sender, EventArgs e) => UpdateTexts();

    private void UpdateTexts()
    {
        foreach (var entry in _entries)
        {
            var label = Label(entry.Spec);
            var tooltip = Tooltip(entry.Spec);
            ToolTip.SetTip(entry.Control, tooltip);
            AutomationProperties.SetName(entry.Control, label);
            entry.OverflowItem.Header = label;
            entry.CheckItem.Header = tooltip;
        }
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == "Item[]")
            UpdateTexts();
    }

    private void ToggleButton(string command)
    {
        _removed = StandardToolbarLayout.Toggle(_removed, command);
        ApplyButtons();
        Save(SettingsStore.StandardToolbarRemovedButtons, _removed);
    }

    /// <summary>Restores the default SH-001 toolbar visibility and position.</summary>
    internal void ResetLayout() => ApplyLayout(null, true);

    internal ToolbarPlacement Placement => new(_secondRow, _offset);

    internal bool ToolbarVisible => _strip.IsVisible;

    internal void ApplyLayout(ToolbarPlacement? placement, bool visible)
    {
        _secondRow = placement?.SecondRow ?? false;
        _offset = placement?.Offset is { } offset && double.IsFinite(offset) ? Math.Max(0, offset) : 0;
        SetVisible(visible);
        ApplyPlacement();
        Save(SettingsStore.ShowStandardToolbar, visible);
        Save(SettingsStore.StandardToolbarPlacement, placement);
    }

    private void ResetToolbar()
    {
        _removed = [];
        _secondRow = false;
        _offset = 0;
        ApplyButtons();
        ApplyPlacement();
        Save(SettingsStore.StandardToolbarRemovedButtons, _removed);
        Save(SettingsStore.StandardToolbarPlacement, null);
    }

    private void ApplyButtons()
    {
        var shown = StandardToolbarLayout.Shown(_removed);
        foreach (var entry in _entries)
            entry.CheckItem.IsChecked = shown.Contains(entry.Spec);
        _strip.SetItems(shown.Select((spec, index) =>
        {
            var entry = _entries.First(candidate => candidate.Spec == spec);
            return new StripItem(entry.Control, entry.OverflowItem, StandardToolbarLayout.StartsGroup(shown, index));
        }).ToArray());
    }

    private MenuItem CreateVisibilityItem(string key)
    {
        var item = new MenuItem { Name = key, Command = _commands[key], ToggleType = MenuItemToggleType.CheckBox };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        if (key == "StandardToolbarVisibility")
        {
            item.IsChecked = _strip.IsVisible;
            _visibilityItems.Add(item);
        }
        else if (key == "SqlEditorToolbar")
        {
            item.IsChecked = _sqlEditorVisible;
            _sqlEditorVisibilityItems.Add(item);
        }
        else if (key == "TextEditorToolbar")
        {
            item.IsChecked = _textEditorVisible;
            _textEditorVisibilityItems.Add(item);
        }
        return item;
    }

    internal void SetSqlEditorVisible(bool visible)
    {
        _sqlEditorVisible = visible;
        foreach (var item in _sqlEditorVisibilityItems)
            item.IsChecked = visible;
    }

    internal void SetTextEditorVisible(bool visible)
    {
        _textEditorVisible = visible;
        foreach (var item in _textEditorVisibilityItems)
            item.IsChecked = visible;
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

    private sealed record Entry(ToolbarButton Spec, Control Control, MenuItem OverflowItem, MenuItem CheckItem);

    private sealed record StripItem(Control Control, MenuItem OverflowItem, bool StartsGroup);

    private sealed class RelayCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }

    /// <summary>Lays out the grip, the shown buttons with group separators and the overflow
    /// button; buttons that do not fit move, in order, into the overflow menu (SH-003 §6).</summary>
    private sealed class ToolbarStrip : Panel
    {
        private readonly Border _grip;
        private readonly Button _overflow;
        private readonly MenuItem _addRemove;
        private readonly MenuFlyout _menu = new() { Placement = PlacementMode.BottomEdgeAlignedRight };
        private (StripItem Item, Border? Separator)[] _items = [];
        private int _visibleCount = -1;
        private double _left;

        public double Offset { get; set; }

        public ToolbarStrip(Localizer language, Border grip, MenuItem addRemove)
        {
            _grip = grip;
            _addRemove = addRemove;
            _overflow = new Button
            {
                Name = "ToolbarOverflow",
                Content = new PathIcon { Width = 10, Height = 6, Data = Geometry.Parse("M 0,0 H 2 L 5,3 L 8,0 H 10 L 5,6 Z") },
                Flyout = _menu,
                Height = 24,
                Padding = new Thickness(6, 0)
            };
            _overflow.Classes.Add("standardToolButton");
            _overflow.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ToolbarOverflow"));
            _overflow.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "ToolbarOverflow"));
            Children.Add(_grip);
            Children.Add(_overflow);
        }

        public void SetItems(StripItem[] items)
        {
            foreach (var (item, separator) in _items)
            {
                Children.Remove(item.Control);
                if (separator != null)
                    Children.Remove(separator);
            }

            _items = [.. items.Select(item => (item, item.StartsGroup ? CreateSeparator() : null))];
            var index = 1;
            foreach (var (item, separator) in _items)
            {
                if (separator != null)
                    Children.Insert(index++, separator);
                Children.Insert(index++, item.Control);
            }
            _visibleCount = -1;
            InvalidateMeasure();
        }

        private static Border CreateSeparator()
        {
            var separator = new Border();
            separator.Classes.Add("toolbarSeparator");
            return separator;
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
            var used = 0.0;
            foreach (var (item, separator) in _items)
            {
                // Measure the natural size even after the button has moved to the menu.
                item.Control.IsVisible = true;
                item.Control.Measure(constraint);
                var width = item.Control.DesiredSize.Width;
                if (separator != null)
                {
                    separator.IsVisible = true;
                    separator.Measure(constraint);
                    width += separator.DesiredSize.Width;
                }

                var fits = width <= remaining;
                item.Control.IsVisible = fits;
                if (separator != null)
                    separator.IsVisible = fits;
                if (fits)
                {
                    remaining -= width;
                    used += width;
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
                foreach (var (item, _) in _items.Skip(_visibleCount))
                    _menu.Items.Add(item.OverflowItem);
                if (_menu.Items.Count != 0)
                    _menu.Items.Add(new Separator());
                _menu.Items.Add(_addRemove);
            }

            return new Size(_left + reserved + used, RowHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var x = _left;
            Arrange(_grip);
            foreach (var (item, separator) in _items.Take(_visibleCount))
            {
                if (separator != null)
                    Arrange(separator);
                Arrange(item.Control);
            }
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
