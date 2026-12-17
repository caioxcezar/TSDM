using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The SQL Editor toolbar (SH-004): the 20 controls from <see cref="SqlEditorToolbarLayout"/>
/// bound to the active <see cref="QueryDocument"/>, with grip, overflow menu and Add or Remove Buttons.</summary>
internal sealed class SqlEditorToolbar : Border
{
    private const double RowHeight = 24;
    private const int TooltipDelay = 500;

    // Original stroke icons on a 16×16 grid.
    private static readonly Dictionary<string, string> IconGeometry = new(StringComparer.Ordinal)
    {
        ["ConnectQuery"] = "M2,8 H5.5 M10.5,8 H14 M5.5,5 V11 M5.5,6.5 H9.5 V9.5 H5.5",
        ["ChangeConnection"] = "M2,5.5 H11.5 M8.5,2.5 L11.5,5.5 L8.5,8.5 M14,10.5 H4.5 M7.5,7.5 L4.5,10.5 L7.5,13.5",
        ["ExecuteQuery"] = "M4,2.5 L13,8 L4,13.5 Z",
        ["CancelQuery"] = "M3.5,3.5 H12.5 V12.5 H3.5 Z",
        ["ParseQuery"] = "M2.5,8.5 L6,12 L13.5,4",
        ["EstimatedPlan"] = "M2,3 H6 V7 H2 Z M10,3 H14 V7 H10 Z M6,10 H10 V14 H6 Z M6,5 H10 M8,5 V10",
        ["QueryOptions"] = "M2,4 H14 M2,8 H14 M2,12 H14 M5,2.5 V5.5 M10.5,6.5 V9.5 M6.5,10.5 V13.5",
        ["IntelliSenseEnabled"] = "M8,2 A4,4 0 1 0 8,10 V12 M6,14 H10",
        ["ActualPlan"] = "M2,2.5 H5.5 V6 H2 Z M10.5,2.5 H14 V6 H10.5 Z M6,9.5 H10 V13.5 H6 Z M5.5,4.25 H10.5 M8,4.25 V9.5",
        ["LiveStatistics"] = "M1.5,8.5 H4.5 L6.5,3.5 L9,12.5 L11,6.5 L14.5,8.5",
        ["ClientStatistics"] = "M3,13 V8 M7.5,13 V3.5 M12,13 V6 M1.5,13 H14.5",
        ["ResultsText"] = "M2,3.5 H14 M2,6.5 H11.5 M2,9.5 H14 M2,12.5 H9.5",
        ["ResultsGrid"] = "M2,2.5 H14 V13.5 H2 Z M2,6 H14 M2,9.75 H14 M6,2.5 V13.5 M10,2.5 V13.5",
        ["ResultsFile"] = "M3,1.5 H9.5 L13,5 V14.5 H3 Z M9.5,1.5 V5 H13 M5.5,8.5 H10.5 M5.5,11.5 H9",
        ["CommentSelection"] = "M2,4 H14 M2,8 H14 M2,12 H11 M2,6 H5.5",
        ["UncommentSelection"] = "M2,4 H14 M6,8 H14 M2,12 H11 M4.5,6 L2,8 L4.5,10",
        ["DecreaseIndent"] = "M2,3.5 H14 M7,7 H14 M7,10 H14 M2,13 H14 M5,6.5 L2,8.5 L5,10.5",
        ["IncreaseIndent"] = "M2,3.5 H14 M7,7 H14 M7,10 H14 M2,13 H14 M2,6.5 L5,8.5 L2,10.5",
        ["TemplateParameters"] = "M5.5,4 L2,8 L5.5,12 M10.5,4 L14,8 L10.5,12 M9,3.5 L7,12.5"
    };

    protected override Type StyleKeyOverride => typeof(Border);

    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
    private readonly SettingsStore? _settings;
    private readonly KeyBindingMap? _keyMap;
    private readonly AvailableDatabasesSelector _databaseSelector;
    private readonly SqlEditorToolbarVisibility _visibility = new();
    private readonly ToolbarStrip _strip;
    private readonly Entry[] _entries;
    private readonly List<QueryScopedCommand> _scopedCommands = [];
    private readonly MenuItem _addRemove;
    private readonly Action<bool> _onVisibilityChanged;
    private QueryDocument? _document;
    private string[] _removed;
    private bool _secondRow;
    private double _offset;

    public AvailableDatabasesSelector DatabaseSelector => _databaseSelector;

    public SqlEditorToolbar(
        Localizer language,
        CommandRegistry commands,
        SettingsStore? settings,
        AvailableDatabasesSelector databaseSelector,
        IEnumerable<MenuItem> visibilityItems,
        Action<bool> onVisibilityChanged,
        KeyBindingMap? keyMap = null)
    {
        _language = language;
        _commands = commands;
        _settings = settings;
        _databaseSelector = databaseSelector;
        _onVisibilityChanged = onVisibilityChanged;
        _keyMap = keyMap;

        Name = "SqlEditorToolbarHost";
        Classes.Add("sqlEditorToolbar");
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SqlEditorToolbar"));

        var placement = settings?.Get(SettingsStore.SqlEditorToolbarPlacement);
        _secondRow = placement?.SecondRow ?? false;
        _offset = double.IsFinite(placement?.Offset ?? 0) ? Math.Max(0, placement?.Offset ?? 0) : 0;
        _removed = settings?.Get(SettingsStore.SqlEditorToolbarRemovedButtons) ?? [];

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
        grip.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SqlEditorToolbarGrip"));
        grip.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "SqlEditorToolbarGrip"));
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
            Save(SettingsStore.SqlEditorToolbarPlacement, new ToolbarPlacement(_secondRow, _offset));
        };

        _entries = [.. SqlEditorToolbarLayout.Items.Select(CreateEntry)];
        _addRemove = new MenuItem { Name = "SqlEditorToolbarAddRemoveButtons" };
        _addRemove.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "ToolbarAddRemoveButtons"));
        foreach (var entry in _entries)
            _addRemove.Items.Add(entry.CheckItem);
        _addRemove.Items.Add(new Separator());
        var reset = new MenuItem { Name = "SqlEditorToolbarReset", Command = new RelayCommand(ResetToolbar) };
        reset.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "ToolbarReset"));
        _addRemove.Items.Add(reset);

        _strip = new ToolbarStrip(language, grip, _addRemove);
        _strip.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SqlEditorToolbar"));
        Child = _strip;
        ApplyItems();
        ApplyPlacement();
        UpdateTexts();
        ApplyVisibility(false);

        ContextMenu = new ContextMenu();
        foreach (var item in visibilityItems)
            ContextMenu.Items.Add(item);

        commands.Global.Register("SqlEditorToolbar", () => ApplyVisibility(_visibility.ToggleManual()));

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

    /// <summary>Binds the toolbar to the active query document (or null when no query editor is active)
    /// and updates visibility and control states immediately (SH-004 §4, §7, SH-001 #8).</summary>
    internal void BindDocument(QueryDocument? document, bool hasActiveDocument)
    {
        if (!ReferenceEquals(_document, document))
        {
            if (_document != null)
            {
                _document.DestinationChanged -= OnDocumentStateChanged;
                _document.ToggleStateChanged -= OnDocumentStateChanged;
                _document.ConnectionChanged -= OnDocumentStateChanged;
            }

            _document = document;
            if (_document != null)
            {
                _document.DestinationChanged += OnDocumentStateChanged;
                _document.ToggleStateChanged += OnDocumentStateChanged;
                _document.ConnectionChanged += OnDocumentStateChanged;
            }
        }

        _databaseSelector.Bind(_document);
        ApplyVisibility(_visibility.SetActiveDocument(hasActiveDocument, _document != null));
        RefreshCommandStates();
        SyncState();
    }

    /// <summary>Restores automatic visibility and default placement (Window ▸ Reset Window Layout).</summary>
    internal void ResetLayout() => ApplyLayout(null, null);

    internal ToolbarPlacement Placement => new(_secondRow, _offset);

    internal bool? VisibilityOverride => _visibility.ManualOverride;

    internal void ApplyLayout(ToolbarPlacement? placement, bool? visibilityOverride)
    {
        _secondRow = placement?.SecondRow ?? false;
        _offset = placement?.Offset is { } offset && double.IsFinite(offset) ? Math.Max(0, offset) : 0;
        ApplyVisibility(_visibility.Restore(visibilityOverride));
        ApplyPlacement();
        Save(SettingsStore.SqlEditorToolbarPlacement, placement);
    }

    private void OnDocumentStateChanged(object? sender, EventArgs e)
    {
        RefreshCommandStates();
        SyncState();
    }

    private void RefreshCommandStates()
    {
        foreach (var command in _scopedCommands)
            command.NotifyCanExecuteChanged();
    }

    private void SyncState()
    {
        var hasQuery = _document != null;
        var destination = _document?.Destination;
        foreach (var entry in _entries)
        {
            if (entry.Control is not ToggleButton toggle)
                continue;

            toggle.IsChecked = entry.Spec.Command switch
            {
                "ResultsText" => hasQuery && destination == ResultDestination.Text,
                "ResultsGrid" => hasQuery && destination == ResultDestination.Grid,
                "ResultsFile" => hasQuery && destination == ResultDestination.File,
                _ => _document?.IsToggled(entry.Spec.Command) == true
            };
        }
    }

    private Entry CreateEntry(SqlEditorToolbarItem spec)
    {
        Control control;
        MenuItem overflowItem;

        if (spec.Kind == SqlEditorToolbarItemKind.DatabaseSelector)
        {
            control = _databaseSelector;
            ToolTip.SetShowDelay(control, TooltipDelay);
            overflowItem = new MenuItem
            {
                Name = spec.Command,
                Command = new RelayCommand(() => _databaseSelector.FocusAndOpen())
            };
        }
        else
        {
            var scopedCommand = new QueryScopedCommand(_commands[spec.Command], () => _document != null);
            _scopedCommands.Add(scopedCommand);

            switch (spec.Kind)
            {
                case SqlEditorToolbarItemKind.TextButton:
                    var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
                    text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, spec.LabelKey));
                    control = new Button
                    {
                        Focusable = false,
                        Command = scopedCommand,
                        Content = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 4,
                            Children = { CreateIcon(spec.Command), text }
                        }
                    };
                    break;
                case SqlEditorToolbarItemKind.ToggleButton:
                case SqlEditorToolbarItemKind.RadioToggleButton:
                    var toggle = new ToggleButton
                    {
                        Focusable = false,
                        Command = scopedCommand,
                        Content = CreateIcon(spec.Command)
                    };
                    toggle.Click += (_, _) => SyncState();
                    control = toggle;
                    break;
                default:
                    control = new Button
                    {
                        Focusable = false,
                        Command = scopedCommand,
                        Content = CreateIcon(spec.Command)
                    };
                    break;
            }

            control.Name = spec.Command;
            control.Classes.Add("standardToolButton");
            ToolTip.SetShowDelay(control, TooltipDelay);
            overflowItem = new MenuItem { Name = spec.Command, Command = scopedCommand, Icon = CreateIcon(spec.Command) };
        }

        var checkItem = new MenuItem
        {
            Name = spec.Command,
            ToggleType = MenuItemToggleType.CheckBox,
            Icon = spec.Kind == SqlEditorToolbarItemKind.DatabaseSelector ? null : CreateIcon(spec.Command),
            Command = new RelayCommand(() => ToggleItem(spec.Command))
        };
        return new Entry(spec, control, overflowItem, checkItem);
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
        if (command == "ExecuteQuery")
        {
            path.Classes.Add("sqlExecuteIcon");
            path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("ExecuteIconBrush"));
            path.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, new DynamicResourceExtension("ExecuteIconBrush"));
        }
        else if (command == "CancelQuery")
        {
            path.Classes.Add("sqlCancelIcon");
        }
        else
        {
            path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        }
        return path;
    }

    private string Label(SqlEditorToolbarItem spec) => _language[spec.LabelKey];

    private string Tooltip(SqlEditorToolbarItem spec) =>
        KeyStrokeAdapter.FormatToolbarTooltip(_language, _keyMap, Label(spec), spec.Command, spec.Shortcut, spec.ShowShortcut);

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

    private void ToggleItem(string command)
    {
        _removed = SqlEditorToolbarLayout.Toggle(_removed, command);
        ApplyItems();
        Save(SettingsStore.SqlEditorToolbarRemovedButtons, _removed);
    }

    private void ResetToolbar()
    {
        _removed = [];
        _secondRow = false;
        _offset = 0;
        ApplyItems();
        ApplyPlacement();
        Save(SettingsStore.SqlEditorToolbarRemovedButtons, _removed);
        Save(SettingsStore.SqlEditorToolbarPlacement, null);
    }

    private void ApplyItems()
    {
        var shown = SqlEditorToolbarLayout.Shown(_removed);
        foreach (var entry in _entries)
            entry.CheckItem.IsChecked = shown.Contains(entry.Spec);
        _strip.SetItems(shown.Select((spec, index) =>
        {
            var entry = _entries.First(candidate => candidate.Spec == spec);
            return new StripItem(entry.Control, entry.OverflowItem, SqlEditorToolbarLayout.StartsGroup(shown, index));
        }).ToArray());
    }

    private void ApplyVisibility(bool visible)
    {
        IsVisible = visible;
        _onVisibilityChanged(visible);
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

    private sealed record Entry(SqlEditorToolbarItem Spec, Control Control, MenuItem OverflowItem, MenuItem CheckItem);

    private sealed record StripItem(Control Control, MenuItem OverflowItem, bool StartsGroup);

    private sealed class QueryScopedCommand : ICommand
    {
        private readonly ICommand _inner;
        private readonly Func<bool> _hasQuery;

        public QueryScopedCommand(ICommand inner, Func<bool> hasQuery)
        {
            _inner = inner;
            _hasQuery = hasQuery;
            _inner.CanExecuteChanged += (_, args) => CanExecuteChanged?.Invoke(this, args);
        }

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => _hasQuery() && _inner.CanExecute(parameter);

        public void Execute(object? parameter)
        {
            if (CanExecute(parameter))
                _inner.Execute(parameter);
        }

        public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class RelayCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }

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
                Name = "SqlEditorToolbarOverflow",
                Focusable = false,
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
