using System.Collections.Specialized;
using System.ComponentModel;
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
using Tsdm.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace Tsdm.App;

/// <summary>Table Designer document view: editable three-column grid (Column Name, Data Type, Allow Nulls)
/// with row selector and editable Data Type drop-down (DLG-008 §4, §5, §7, §8).</summary>
internal sealed class TableDesignerView : UserControl
{
    private const double RowSelectorWidth = 24;
    private const double ColumnNameWidth = 180;
    private const double DataTypeWidth = 160;
    private const double AllowNullsWidth = 88;
    private const double RowHeight = 24;
    private const double ColumnPropertiesHeight = 240;

    private readonly Localizer _language;
    private readonly StackPanel _rowsPanel;
    private readonly List<RowControls> _rowControls = [];
    private readonly PropertyGrid _columnProperties;
    private IReadOnlyList<PropertyGridEntry> _propertyEntries = [];
    private TableDesignerColumn? _propertiesColumn;
    private bool _syncingModel;
    private bool _syncingProperties;
    private bool _propertiesRefreshPending;

    internal TableDesignerModel Model { get; }

    /// <summary>Raised when committing a cell edit fails validation (DLG-008 §7).</summary>
    internal event Action<TableDesignerEditResult>? ValidationFailed;

    internal static Control CreateLoadingSpinner(Localizer language)
    {
        var arc = new Path
        {
            Data = Geometry.Parse("M 13,1 A 12,12 0 1 1 1,13"),
            StrokeThickness = 2,
            Width = 26,
            Height = 26,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        arc.Bind(Shape.StrokeProperty, new DynamicResourceExtension("SystemControlForegroundBaseHighBrush"));
        var spinner = new Border { Name = "TableDesignerLoading", Child = arc };
        spinner.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TableDesignerLoading"));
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
        spinner.Styles.Add(new Style(selector => selector.OfType<Path>()) { Animations = { rotation } });
        return spinner;
    }

    internal TableDesignerView(Localizer language, TableDesignerModel model, SettingsStore? settings = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(model);

        _language = language;
        Model = model;
        Name = "TableDesignerView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TableDesignerGridName"));

        var header = BuildHeader();
        _rowsPanel = new StackPanel
        {
            Name = "TableDesignerRowsPanel",
            IsEnabled = !model.IsReadOnly,
            Orientation = Orientation.Vertical
        };

        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _rowsPanel
        };

        var columnGrid = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        columnGrid.Children.Add(header);
        columnGrid.Children.Add(scroller);

        _columnProperties = new PropertyGrid(language, settings, settingsScope: "tableDesignerColumnProperties")
        {
            Name = "TableDesignerColumnProperties",
            CommitTextOnLostFocus = true,
            IsEnabled = !model.IsReadOnly
        };
        _columnProperties.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TableDesignerColumnPropertiesTab"));

        var splitter = new GridSplitter
        {
            Name = "TableDesignerSplitter",
            ResizeDirection = GridResizeDirection.Rows,
            Height = 4
        };
        splitter.Bind(BackgroundProperty, new DynamicResourceExtension("BorderBrush"));
        splitter.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TableDesignerSplitterName"));

        var root = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(1, GridUnitType.Star) { MinHeight = RowHeight * 2 },
                new RowDefinition(GridLength.Auto),
                new RowDefinition(ColumnPropertiesHeight, GridUnitType.Pixel) { MinHeight = RowHeight * 2 }
            },
            Children = { columnGrid, splitter, BuildColumnPropertiesPane() }
        };
        Grid.SetRow(splitter, 1);
        Grid.SetRow(root.Children[2], 2);
        root.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        root.AddHandler(KeyDownEvent, HandleViewKeyDown, RoutingStrategies.Tunnel);

        if (model.IsReadOnly)
        {
            var banner = new TextBlock { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
            banner.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "TableDesignerReadOnly"));
            var panel = new DockPanel();
            DockPanel.SetDock(banner, Avalonia.Controls.Dock.Top);
            panel.Children.Add(banner);
            panel.Children.Add(root);
            Content = panel;
        }
        else
            Content = root;

        Model.Rows.CollectionChanged += OnRowsCollectionChanged;
        Model.PropertyChanged += OnModelPropertyChanged;

        RebuildRows();
        RefreshColumnProperties();
    }

    /// <summary>Entries currently shown in the Column Properties pane (DLG-008 §5).</summary>
    internal IReadOnlyList<PropertyGridEntry> ColumnPropertyEntries => _propertyEntries;

    internal PropertyGrid ColumnPropertiesGrid => _columnProperties;

    /// <summary>F6 moves focus between the column grid and Column Properties (DLG-008 §8).</summary>
    internal void SwitchPane()
    {
        if (_columnProperties.IsKeyboardFocusWithin)
            FocusRowColumnName(Math.Max(0, Model.ActiveRowIndex));
        else
            _columnProperties.FocusRows();
    }

    private Control BuildColumnPropertiesPane()
    {
        var tabText = new TextBlock
        {
            Name = "TableDesignerColumnPropertiesTab",
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        tabText.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "TableDesignerColumnPropertiesTab"));
        var tab = new Border
        {
            Padding = new Thickness(8, 3),
            BorderThickness = new Thickness(1, 1, 1, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = tabText
        };
        tab.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        tab.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));

        var body = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = _columnProperties };
        body.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));

        var pane = new DockPanel { LastChildFill = true, Margin = new Thickness(4, 4, 4, 0) };
        DockPanel.SetDock(tab, Avalonia.Controls.Dock.Top);
        pane.Children.Add(tab);
        pane.Children.Add(body);
        return pane;
    }

    private void HandleViewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F6 && e.KeyModifiers == KeyModifiers.None)
        {
            SwitchPane();
            e.Handled = true;
        }
    }

    private void RefreshColumnProperties()
    {
        _propertiesRefreshPending = false;
        var column = Model.ActiveRow;
        if (!ReferenceEquals(column, _propertiesColumn))
        {
            if (_propertiesColumn != null)
                _propertiesColumn.PropertyChanged -= OnPropertiesColumnChanged;
            _propertiesColumn = column;
            if (column != null)
                column.PropertyChanged += OnPropertiesColumnChanged;
        }

        var fresh = TableDesignerColumnProperties.Build(Model, column, key => _language[key]);
        if (SameShape(_propertyEntries, fresh))
        {
            _syncingProperties = true;
            try
            {
                for (var i = 0; i < fresh.Count; i++)
                    _propertyEntries[i].Value = fresh[i].Value;
            }
            finally
            {
                _syncingProperties = false;
            }

            return;
        }

        foreach (var entry in _propertyEntries)
            entry.PropertyChanged -= OnPropertyEntryChanged;
        _propertyEntries = fresh;
        foreach (var entry in fresh)
            entry.PropertyChanged += OnPropertyEntryChanged;
        _columnProperties.SetProperties(fresh);
    }

    private static bool SameShape(IReadOnlyList<PropertyGridEntry> current, IReadOnlyList<PropertyGridEntry> fresh) =>
        current.Count == fresh.Count && current.Count > 0 &&
        current.Zip(fresh).All(pair =>
            string.Equals(pair.First.Id, pair.Second.Id, StringComparison.Ordinal) &&
            pair.First.Editor == pair.Second.Editor &&
            pair.First.Choices.Count == pair.Second.Choices.Count);

    private void ScheduleColumnPropertiesRefresh()
    {
        if (_propertiesRefreshPending)
            return;
        _propertiesRefreshPending = true;
        Dispatcher.UIThread.Post(RefreshColumnProperties, DispatcherPriority.Background);
    }

    private void OnPropertiesColumnChanged(object? sender, PropertyChangedEventArgs e) => ScheduleColumnPropertiesRefresh();

    private void OnPropertyEntryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncingProperties || sender is not PropertyGridEntry entry || _propertiesColumn is null)
            return;

        var rowIndex = Model.Rows.IndexOf(_propertiesColumn);
        var result = TableDesignerColumnProperties.Apply(Model, rowIndex, entry.Id, entry.Value,
            _language["TableDesignerCollationDatabaseDefault"]);
        ScheduleColumnPropertiesRefresh();
        if (!result.Succeeded)
            ValidationFailed?.Invoke(result);
    }

    internal int RowCount => _rowControls.Count;

    internal void CommitFocusedEditor()
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox editor)
            return;

        var active = Model.ActiveRowIndex;
        if (active >= 0 && active < _rowControls.Count)
        {
            var row = _rowControls[active];
            if (ReferenceEquals(editor, row.ColumnNameBox))
            {
                CommitColumnNameFromUi(row);
                return;
            }
            if (ReferenceEquals(editor, row.DataTypeBox))
            {
                CommitDataTypeFromUi(row);
                return;
            }
        }

        if (_columnProperties.IsKeyboardFocusWithin)
            BindingOperations.GetBindingExpressionBase(editor, TextBox.TextProperty)?.UpdateSource();
    }

    internal void FocusFirstCell()
    {
        if (_rowControls.Count == 0)
            return;
        var box = _rowControls[0].ColumnNameBox;
        box.Focus();
        box.SelectAll();
    }

    internal void FocusRowColumnName(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _rowControls.Count)
            return;
        var box = _rowControls[rowIndex].ColumnNameBox;
        box.Focus();
        box.SelectAll();
    }

    internal void InsertColumnAtActiveRow()
    {
        var index = Model.InsertColumnAbove(Model.ActiveRowIndex);
        Dispatcher.UIThread.Post(() => FocusRowColumnName(index), DispatcherPriority.Input);
    }

    internal void DeleteSelectedColumns()
    {
        if (Model.DeleteSelectedColumns() > 0)
            Dispatcher.UIThread.Post(() => FocusRowColumnName(Model.ActiveRowIndex), DispatcherPriority.Input);
    }

    internal void Close()
    {
        Model.Rows.CollectionChanged -= OnRowsCollectionChanged;
        Model.PropertyChanged -= OnModelPropertyChanged;
        if (_propertiesColumn != null)
            _propertiesColumn.PropertyChanged -= OnPropertiesColumnChanged;
        foreach (var entry in _propertyEntries)
            entry.PropertyChanged -= OnPropertyEntryChanged;
        foreach (var row in _rowControls)
            row.Detach();
        _rowControls.Clear();
    }

    private Border BuildHeader()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(
                $"{RowSelectorWidth},{ColumnNameWidth},{DataTypeWidth},{AllowNullsWidth},*")
        };

        grid.Children.Add(CreateHeaderCell(null, 0, HorizontalAlignment.Center));
        grid.Children.Add(CreateHeaderCell("TableDesignerColumnNameHeader", 1, HorizontalAlignment.Left));
        grid.Children.Add(CreateHeaderCell("TableDesignerDataTypeHeader", 2, HorizontalAlignment.Left));
        grid.Children.Add(CreateHeaderCell("TableDesignerAllowNullsHeader", 3, HorizontalAlignment.Center));

        var filler = new Border();
        Grid.SetColumn(filler, 4);
        grid.Children.Add(filler);

        var border = new Border
        {
            Name = "TableDesignerHeader",
            Height = RowHeight,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid
        };
        border.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        border.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));
        return border;
    }

    private Border CreateHeaderCell(string? labelKey, int column, HorizontalAlignment alignment)
    {
        var cell = new Border
        {
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(6, 0)
        };
        cell.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));

        if (labelKey != null)
        {
            var text = new TextBlock
            {
                Name = labelKey,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = alignment,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
            cell.Child = text;
        }

        Grid.SetColumn(cell, column);
        return cell;
    }

    private void OnRowsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems != null:
                var insertAt = e.NewStartingIndex;
                foreach (TableDesignerColumn col in e.NewItems)
                {
                    var ctrl = CreateRowControls(col);
                    _rowControls.Insert(insertAt, ctrl);
                    _rowsPanel.Children.Insert(insertAt, ctrl.Root);
                    insertAt++;
                }
                RefreshRowIndices();
                break;

            case NotifyCollectionChangedAction.Remove when e.OldItems != null:
                for (var i = 0; i < e.OldItems.Count; i++)
                {
                    var idx = e.OldStartingIndex;
                    _rowControls[idx].Detach();
                    _rowControls.RemoveAt(idx);
                    _rowsPanel.Children.RemoveAt(idx);
                }
                RefreshRowIndices();
                break;

            default:
                RebuildRows();
                break;
        }
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TableDesignerModel.ActiveRowIndex))
        {
            for (var i = 0; i < _rowControls.Count; i++)
                _rowControls[i].UpdateIndicators(i == Model.ActiveRowIndex);
            RefreshColumnProperties();
        }
        else if (e.PropertyName == nameof(TableDesignerModel.AvailableDataTypes))
        {
            foreach (var row in _rowControls)
                row.UpdateTypeChoices(Model.AvailableDataTypes);
        }
    }

    private void RebuildRows()
    {
        foreach (var row in _rowControls)
            row.Detach();
        _rowControls.Clear();
        _rowsPanel.Children.Clear();

        foreach (var column in Model.Rows)
        {
            var ctrl = CreateRowControls(column);
            _rowControls.Add(ctrl);
            _rowsPanel.Children.Add(ctrl.Root);
        }

        RefreshRowIndices();
    }

    private void RefreshRowIndices()
    {
        for (var i = 0; i < _rowControls.Count; i++)
        {
            _rowControls[i].SetRowIndex(i, _language);
            _rowControls[i].UpdateIndicators(i == Model.ActiveRowIndex);
        }
    }

    private RowControls CreateRowControls(TableDesignerColumn column)
    {
        var rowGrid = new Grid
        {
            Height = RowHeight,
            ColumnDefinitions = new ColumnDefinitions(
                $"{RowSelectorWidth},{ColumnNameWidth},{DataTypeWidth},{AllowNullsWidth},*")
        };

        var activeArrow = new Avalonia.Controls.Shapes.Path
        {
            Name = "ActiveRowIndicator",
            Width = 6,
            Height = 8,
            Stretch = Stretch.Uniform,
            Data = Geometry.Parse("M0,0 L6,4 L0,8 Z"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        activeArrow.Bind(Shape.FillProperty, new DynamicResourceExtension("SystemControlForegroundBaseHighBrush"));

        var keyGlyph = new Avalonia.Controls.Shapes.Path
        {
            Name = "PrimaryKeyGlyph",
            Width = 11,
            Height = 11,
            Stretch = Stretch.Uniform,
            Data = Geometry.Parse("M4.5,2 A2.5,2.5 0 1 0 7,4.5 L11,8.5 V10.5 H9 V9 H7.5 V7.5 L6.2,6.2 A2.5,2.5 0 0 0 4.5,2 Z"),
            StrokeThickness = 1.2,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = column.IsPrimaryKey
        };
        keyGlyph.Bind(Shape.StrokeProperty, new DynamicResourceExtension("ChangeBarUnsavedBrush"));

        var selectorStack = new Panel { Children = { activeArrow, keyGlyph } };
        var selectorButton = new Button
        {
            Name = "RowSelector",
            IsTabStop = false,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0, 0, 1, 1),
            CornerRadius = new CornerRadius(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = selectorStack
        };
        selectorButton.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        selectorButton.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));
        Grid.SetColumn(selectorButton, 0);
        rowGrid.Children.Add(selectorButton);

        var nameBox = new TextBox
        {
            Name = "ColumnNameBox",
            Text = column.ColumnName,
            MaxLength = TableDesignerModel.MaxColumnNameLength,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            Padding = new Thickness(6, 2),
            MinHeight = 0,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        nameBox.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        var nameCell = WrapCell(nameBox, 1);
        rowGrid.Children.Add(nameCell);

        var typeBox = new TextBox
        {
            Name = "DataTypeBox",
            Text = column.DataType,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            Padding = new Thickness(6, 2),
            MinHeight = 0,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        typeBox.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));

        var dropDownGlyph = new Avalonia.Controls.Shapes.Path
        {
            Width = 8,
            Height = 5,
            Stretch = Stretch.Uniform,
            Data = Geometry.Parse("M0,0 L8,0 L4,5 Z"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        dropDownGlyph.Bind(Shape.FillProperty, new DynamicResourceExtension("SystemControlForegroundBaseHighBrush"));

        var dropDownButton = new Button
        {
            Name = "DataTypeDropDownButton",
            IsTabStop = false,
            Width = 18,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(1, 0, 0, 0),
            CornerRadius = new CornerRadius(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = dropDownGlyph
        };
        dropDownButton.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        dropDownButton.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));

        var typeList = new ListBox
        {
            Name = "DataTypeDropDownList",
            ItemsSource = Model.AvailableDataTypes,
            MaxHeight = 220,
            MinWidth = DataTypeWidth
        };
        typeList.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        typeList.Bind(FontSizeProperty, new DynamicResourceExtension("UiFontSize"));
        typeList.Styles.Add(new Avalonia.Styling.Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Avalonia.Styling.Setter(PaddingProperty, new Thickness(6, 2)),
                new Avalonia.Styling.Setter(MinHeightProperty, 20d)
            }
        });

        var popupBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Child = typeList
        };
        popupBorder.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        popupBorder.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseMediumLowBrush"));

        var typePopup = new Popup
        {
            Name = "DataTypePopup",
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            IsLightDismissEnabled = true,
            Child = popupBorder
        };

        var typeGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        Grid.SetColumn(typeBox, 0);
        Grid.SetColumn(dropDownButton, 1);
        typeGrid.Children.Add(typeBox);
        typeGrid.Children.Add(dropDownButton);
        typeGrid.Children.Add(typePopup);
        typePopup.PlacementTarget = typeGrid;

        var typeCell = WrapCell(typeGrid, 2);
        rowGrid.Children.Add(typeCell);

        var allowNullsCheck = new CheckBox
        {
            Name = "AllowNullsCheckBox",
            IsChecked = column.AllowNulls,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var allowNullsCell = WrapCell(allowNullsCheck, 3);
        rowGrid.Children.Add(allowNullsCell);

        var trailing = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        trailing.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));
        Grid.SetColumn(trailing, 4);
        rowGrid.Children.Add(trailing);

        var ctrl = new RowControls(
            column,
            rowGrid,
            selectorButton,
            activeArrow,
            keyGlyph,
            nameBox,
            typeBox,
            dropDownButton,
            typePopup,
            typeList,
            allowNullsCheck);

        WireRowEvents(ctrl);
        return ctrl;
    }

    private static Border WrapCell(Control child, int columnIndex)
    {
        var border = new Border
        {
            BorderThickness = new Thickness(0, 0, 1, 1),
            Child = child
        };
        border.Bind(BorderBrushProperty, new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"));
        Grid.SetColumn(border, columnIndex);
        return border;
    }

    private void WireRowEvents(RowControls ctrl)
    {
        ctrl.SelectorButton.Click += (_, _) =>
        {
            var modifiers = KeyModifiers.None;
            Model.SelectRow(ctrl.RowIndex,
                toggle: modifiers.HasFlag(KeyModifiers.Control),
                extendRange: modifiers.HasFlag(KeyModifiers.Shift));
            ctrl.SelectorButton.Focus();
        };

        ctrl.SelectorButton.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(ctrl.SelectorButton).Properties.IsLeftButtonPressed)
            {
                Model.SelectRow(
                    ctrl.RowIndex,
                    toggle: e.KeyModifiers.HasFlag(KeyModifiers.Control),
                    extendRange: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            }
        };

        ctrl.SelectorButton.KeyDown += (_, e) => HandleNonTextRowKeyDown(e);
        ctrl.AllowNullsCheckBox.AddHandler(KeyDownEvent, (_, e) => HandleAllowNullsKeyDown(ctrl, e), RoutingStrategies.Tunnel);

        ctrl.ColumnNameBox.GotFocus += (_, _) => Model.SelectRow(ctrl.RowIndex);
        ctrl.DataTypeBox.GotFocus += (_, _) => Model.SelectRow(ctrl.RowIndex);
        ctrl.AllowNullsCheckBox.GotFocus += (_, _) => Model.SelectRow(ctrl.RowIndex);

        ctrl.ColumnNameBox.LostFocus += (_, _) => CommitColumnNameFromUi(ctrl);
        ctrl.ColumnNameBox.AddHandler(KeyDownEvent, (_, e) => HandleColumnNameKeyDown(ctrl, e), RoutingStrategies.Tunnel);

        ctrl.DataTypeBox.LostFocus += (_, _) =>
        {
            if (ctrl.TypePopup.IsOpen || ctrl.PickingFromPopup)
                return;
            CommitDataTypeFromUi(ctrl);
        };
        ctrl.DataTypeBox.AddHandler(KeyDownEvent, (_, e) => HandleDataTypeKeyDown(ctrl, e), RoutingStrategies.Tunnel);

        ctrl.DropDownButton.Click += (_, _) => ToggleDataTypePopup(ctrl);

        ctrl.TypeList.PointerReleased += (_, _) =>
        {
            if (ctrl.TypeList.SelectedItem is string chosen)
                ApplyPopupChoice(ctrl, chosen);
        };

        ctrl.TypeList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && ctrl.TypeList.SelectedItem is string chosen)
            {
                ApplyPopupChoice(ctrl, chosen);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                ctrl.TypePopup.IsOpen = false;
                ctrl.DataTypeBox.Focus();
                e.Handled = true;
            }
        };

        ctrl.AllowNullsCheckBox.IsCheckedChanged += (_, _) =>
        {
            if (_syncingModel)
                return;
            Model.SetAllowNulls(ctrl.RowIndex, ctrl.AllowNullsCheckBox.IsChecked == true);
            if (ctrl.AllowNullsCheckBox.IsChecked != ctrl.Column.AllowNulls)
                Dispatcher.UIThread.Post(() => ctrl.AllowNullsCheckBox.IsChecked = ctrl.Column.AllowNulls);
        };
    }

    private bool CommitColumnNameFromUi(RowControls ctrl)
    {
        if (_syncingModel)
            return true;

        var result = Model.CommitColumnName(ctrl.RowIndex, ctrl.ColumnNameBox.Text);
        if (!result.Succeeded)
        {
            _syncingModel = true;
            try
            {
                ctrl.ColumnNameBox.Text = ctrl.Column.ColumnName;
            }
            finally
            {
                _syncingModel = false;
            }

            ValidationFailed?.Invoke(result);
            return false;
        }

        return true;
    }

    private bool CommitDataTypeFromUi(RowControls ctrl)
    {
        if (_syncingModel)
            return true;

        var result = Model.CommitDataType(ctrl.RowIndex, ctrl.DataTypeBox.Text);
        if (!result.Succeeded)
        {
            _syncingModel = true;
            try
            {
                ctrl.DataTypeBox.Text = ctrl.Column.DataType;
            }
            finally
            {
                _syncingModel = false;
            }

            ValidationFailed?.Invoke(result);
            return false;
        }

        _syncingModel = true;
        try
        {
            ctrl.DataTypeBox.Text = ctrl.Column.DataType;
        }
        finally
        {
            _syncingModel = false;
        }

        return true;
    }

    private void ToggleDataTypePopup(RowControls ctrl)
    {
        if (ctrl.TypePopup.IsOpen)
        {
            ctrl.TypePopup.IsOpen = false;
            return;
        }

        OpenDataTypePopup(ctrl);
    }

    private void OpenDataTypePopup(RowControls ctrl)
    {
        var current = ctrl.DataTypeBox.Text?.Trim();
        var matchIndex = -1;
        if (!string.IsNullOrEmpty(current))
        {
            for (var i = 0; i < Model.AvailableDataTypes.Count; i++)
            {
                if (string.Equals(Model.AvailableDataTypes[i], current, StringComparison.OrdinalIgnoreCase))
                {
                    matchIndex = i;
                    break;
                }
            }
        }

        ctrl.TypeList.SelectedIndex = matchIndex;
        ctrl.TypePopup.IsOpen = true;
        if (matchIndex >= 0)
            ctrl.TypeList.ScrollIntoView(Model.AvailableDataTypes[matchIndex]);
    }

    private void ApplyPopupChoice(RowControls ctrl, string chosen)
    {
        ctrl.PickingFromPopup = true;
        try
        {
            ctrl.TypePopup.IsOpen = false;
            ctrl.DataTypeBox.Text = chosen;
            CommitDataTypeFromUi(ctrl);
            ctrl.DataTypeBox.Focus();
            ctrl.DataTypeBox.SelectAll();
        }
        finally
        {
            ctrl.PickingFromPopup = false;
        }
    }

    private void HandleColumnNameKeyDown(RowControls ctrl, KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
        {
            if (!CommitColumnNameFromUi(ctrl))
            {
                e.Handled = true;
                return;
            }

            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                if (ctrl.RowIndex > 0)
                {
                    _rowControls[ctrl.RowIndex - 1].AllowNullsCheckBox.Focus();
                    e.Handled = true;
                }
            }
            else if (e.KeyModifiers == KeyModifiers.None)
            {
                ctrl.DataTypeBox.Focus();
                ctrl.DataTypeBox.SelectAll();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            if (CommitColumnNameFromUi(ctrl))
            {
                ctrl.DataTypeBox.Focus();
                ctrl.DataTypeBox.SelectAll();
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            ctrl.ColumnNameBox.Text = ctrl.Column.ColumnName;
            ctrl.ColumnNameBox.SelectAll();
            e.Handled = true;
        }
    }

    private void HandleDataTypeKeyDown(RowControls ctrl, KeyEventArgs e)
    {
        if (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt)
        {
            OpenDataTypePopup(ctrl);
            e.Handled = true;
            return;
        }

        if (ctrl.TypePopup.IsOpen)
        {
            if (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.None)
            {
                var next = Math.Min(Model.AvailableDataTypes.Count - 1, ctrl.TypeList.SelectedIndex + 1);
                ctrl.TypeList.SelectedIndex = Math.Max(0, next);
                if (ctrl.TypeList.SelectedItem is string item)
                    ctrl.TypeList.ScrollIntoView(item);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Up && e.KeyModifiers == KeyModifiers.None)
            {
                var prev = Math.Max(0, ctrl.TypeList.SelectedIndex - 1);
                ctrl.TypeList.SelectedIndex = prev;
                if (ctrl.TypeList.SelectedItem is string item)
                    ctrl.TypeList.ScrollIntoView(item);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None &&
                ctrl.TypeList.SelectedItem is string chosen)
            {
                ApplyPopupChoice(ctrl, chosen);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                ctrl.TypePopup.IsOpen = false;
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Tab)
        {
            ctrl.TypePopup.IsOpen = false;
            if (!CommitDataTypeFromUi(ctrl))
            {
                e.Handled = true;
                return;
            }

            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                ctrl.ColumnNameBox.Focus();
                ctrl.ColumnNameBox.SelectAll();
                e.Handled = true;
            }
            else if (e.KeyModifiers == KeyModifiers.None)
            {
                ctrl.AllowNullsCheckBox.Focus();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            if (CommitDataTypeFromUi(ctrl))
                ctrl.AllowNullsCheckBox.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            ctrl.DataTypeBox.Text = ctrl.Column.DataType;
            ctrl.DataTypeBox.SelectAll();
            e.Handled = true;
        }
    }

    private void HandleAllowNullsKeyDown(RowControls ctrl, KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                ctrl.DataTypeBox.Focus();
                ctrl.DataTypeBox.SelectAll();
                e.Handled = true;
            }
            else if (e.KeyModifiers == KeyModifiers.None && ctrl.RowIndex + 1 < _rowControls.Count)
            {
                var nextBox = _rowControls[ctrl.RowIndex + 1].ColumnNameBox;
                nextBox.Focus();
                nextBox.SelectAll();
                e.Handled = true;
            }

            return;
        }

        HandleNonTextRowKeyDown(e);
    }

    private void HandleNonTextRowKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Insert && e.KeyModifiers == KeyModifiers.None)
        {
            InsertColumnAtActiveRow();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None)
        {
            DeleteSelectedColumns();
            e.Handled = true;
        }
    }

    private sealed class RowControls
    {
        public TableDesignerColumn Column { get; }
        public Grid Root { get; }
        public Button SelectorButton { get; }
        public Avalonia.Controls.Shapes.Path ActiveArrow { get; }
        public Avalonia.Controls.Shapes.Path KeyGlyph { get; }
        public TextBox ColumnNameBox { get; }
        public TextBox DataTypeBox { get; }
        public Button DropDownButton { get; }
        public Popup TypePopup { get; }
        public ListBox TypeList { get; }
        public CheckBox AllowNullsCheckBox { get; }
        public int RowIndex { get; private set; }
        public bool PickingFromPopup { get; set; }

        public RowControls(
            TableDesignerColumn column,
            Grid root,
            Button selectorButton,
            Avalonia.Controls.Shapes.Path activeArrow,
            Avalonia.Controls.Shapes.Path keyGlyph,
            TextBox columnNameBox,
            TextBox dataTypeBox,
            Button dropDownButton,
            Popup typePopup,
            ListBox typeList,
            CheckBox allowNullsCheckBox)
        {
            Column = column;
            Root = root;
            SelectorButton = selectorButton;
            ActiveArrow = activeArrow;
            KeyGlyph = keyGlyph;
            ColumnNameBox = columnNameBox;
            DataTypeBox = dataTypeBox;
            DropDownButton = dropDownButton;
            TypePopup = typePopup;
            TypeList = typeList;
            AllowNullsCheckBox = allowNullsCheckBox;
            Column.PropertyChanged += OnColumnPropertyChanged;
            UpdateComputed();
        }

        public void SetRowIndex(int index, Localizer language)
        {
            RowIndex = index;
            var displayRow = index + 1;
            AutomationProperties.SetName(SelectorButton, language.Format("TableDesignerRowSelectorName", displayRow));
            AutomationProperties.SetName(ColumnNameBox, language.Format("TableDesignerColumnNameCellName", displayRow));
            AutomationProperties.SetName(DataTypeBox, language.Format("TableDesignerDataTypeCellName", displayRow));
            AutomationProperties.SetName(DropDownButton, language.Format("TableDesignerDataTypeDropDownName", displayRow));
            AutomationProperties.SetName(AllowNullsCheckBox, language.Format("TableDesignerAllowNullsCellName", displayRow));
        }

        private bool _isActive;

        public void UpdateIndicators(bool isActive)
        {
            _isActive = isActive;
            ActiveArrow.IsVisible = isActive && !Column.IsPrimaryKey;
            KeyGlyph.IsVisible = Column.IsPrimaryKey;
            if (Column.IsSelected)
                SelectorButton.Bind(BackgroundProperty, new DynamicResourceExtension("GridSelectionBrush"));
            else
                SelectorButton.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        }

        public void UpdateTypeChoices(IReadOnlyList<string> types) => TypeList.ItemsSource = types;

        public void Detach() => Column.PropertyChanged -= OnColumnPropertyChanged;

        /// <summary>A computed column's Data Type cell is read-only (DLG-008 §5).</summary>
        private void UpdateComputed()
        {
            DataTypeBox.IsReadOnly = Column.IsComputed;
            DropDownButton.IsEnabled = !Column.IsComputed;
        }

        private void OnColumnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(TableDesignerColumn.ColumnName):
                    if (!string.Equals(ColumnNameBox.Text, Column.ColumnName, StringComparison.Ordinal))
                        ColumnNameBox.Text = Column.ColumnName;
                    break;
                case nameof(TableDesignerColumn.DataType):
                    if (!string.Equals(DataTypeBox.Text, Column.DataType, StringComparison.Ordinal))
                        DataTypeBox.Text = Column.DataType;
                    break;
                case nameof(TableDesignerColumn.AllowNulls):
                    if (AllowNullsCheckBox.IsChecked != Column.AllowNulls)
                        AllowNullsCheckBox.IsChecked = Column.AllowNulls;
                    break;
                case nameof(TableDesignerColumn.IsPrimaryKey):
                    KeyGlyph.IsVisible = Column.IsPrimaryKey;
                    ActiveArrow.IsVisible = _isActive && !Column.IsPrimaryKey;
                    break;
                case nameof(TableDesignerColumn.IsComputed):
                    UpdateComputed();
                    break;
                case nameof(TableDesignerColumn.IsSelected):
                    if (Column.IsSelected)
                        SelectorButton.Bind(BackgroundProperty, new DynamicResourceExtension("GridSelectionBrush"));
                    else
                        SelectorButton.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
                    break;
            }
        }
    }
}
