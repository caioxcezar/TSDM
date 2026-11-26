using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Modal Filter Settings dialog for Object Explorer folders (OE-005 §4, §5, §7, §8; D-FILTER-TABLES).</summary>
internal sealed class FilterSettingsDialog : Window
{
    private static readonly Uri HelpUri = new("https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer");

    private readonly Localizer _language;
    private readonly List<CriterionRow> _rows = [];
    private readonly TextBlock _descriptionText;
    private readonly Button _clearFilterButton;
    private CriterionRow? _selectedRow;

    internal FilterSettingsDialog(
        Localizer language,
        string serverName,
        string? databaseName,
        ObjectExplorerFolderKind folderKind,
        ObjectExplorerFolderFilter? currentFilter = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        _language = language;

        Name = "FilterSettingsDialog";
        Width = 560;
        Height = 360;
        MinWidth = 440;
        MinHeight = 280;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "ObjectExplorerFilterSettings"));

        var serverLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        serverLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "FilterSettingsServerLabel"));

        var serverValue = new TextBlock
        {
            Name = "FilterServerValue",
            Text = serverName ?? string.Empty,
            VerticalAlignment = VerticalAlignment.Center
        };

        var databaseLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        databaseLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "FilterSettingsDatabaseLabel"));

        var databaseValue = new TextBlock
        {
            Name = "FilterDatabaseValue",
            Text = databaseName ?? string.Empty,
            VerticalAlignment = VerticalAlignment.Center
        };

        var infoGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 4
        };
        Grid.SetRow(serverLabel, 0);
        Grid.SetColumn(serverLabel, 0);
        Grid.SetRow(serverValue, 0);
        Grid.SetColumn(serverValue, 1);
        Grid.SetRow(databaseLabel, 1);
        Grid.SetColumn(databaseLabel, 0);
        Grid.SetRow(databaseValue, 1);
        Grid.SetColumn(databaseValue, 1);
        infoGrid.Children.Add(serverLabel);
        infoGrid.Children.Add(serverValue);
        infoGrid.Children.Add(databaseLabel);
        infoGrid.Children.Add(databaseValue);

        var criteriaLabel = new TextBlock
        {
            Margin = new Thickness(0, 8, 0, 4)
        };
        criteriaLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "FilterSettingsCriteriaLabel"));

        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("150,150,*")
        };
        headerGrid.Children.Add(CreateHeaderCell("FilterSettingsColumnProperty", 0, hasRightBorder: true));
        headerGrid.Children.Add(CreateHeaderCell("FilterSettingsColumnOperator", 1, hasRightBorder: true));
        headerGrid.Children.Add(CreateHeaderCell("FilterSettingsColumnValue", 2, hasRightBorder: false));

        var headerBorder = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("PanelBrush"),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = headerGrid
        };

        var rowsPanel = new StackPanel
        {
            Name = "FilterCriteriaRows"
        };

        var properties = ObjectExplorerFolderFilter.GetPropertiesForFolder(folderKind);
        foreach (var definition in properties)
        {
            var existing = currentFilter?.GetCriterion(definition.Property);
            var row = CreateCriterionRow(definition, existing);
            _rows.Add(row);
            rowsPanel.Children.Add(row.Container);
        }

        var criteriaTable = new DockPanel();
        DockPanel.SetDock(headerBorder, DockSide.Top);
        criteriaTable.Children.Add(headerBorder);
        criteriaTable.Children.Add(new ScrollViewer
        {
            Content = rowsPanel
        });

        var criteriaBorder = new Border
        {
            Name = "FilterCriteriaGrid",
            BorderThickness = new Thickness(1),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("SurfaceBrush"),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = criteriaTable
        };
        criteriaBorder.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FilterSettingsCriteriaName"));

        _descriptionText = new TextBlock
        {
            Name = "FilterDescriptionText",
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top
        };

        var descriptionBorder = new Border
        {
            Name = "FilterDescriptionPane",
            MinHeight = 46,
            Padding = new Thickness(8, 6),
            Margin = new Thickness(0, 8, 0, 0),
            BorderThickness = new Thickness(1),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("PanelBrush"),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = _descriptionText
        };
        descriptionBorder.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FilterSettingsDescriptionName"));

        _clearFilterButton = new Button
        {
            Name = "ClearFilterButton",
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _clearFilterButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "FilterSettingsClearFilter"));
        _clearFilterButton.Click += (_, _) => ClearAllCriteria();

        var okButton = new Button
        {
            Name = "OkButton",
            MinWidth = 80,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        okButton.Classes.Add("accent");
        okButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Click += (_, _) => Accept();

        var cancelButton = new Button
        {
            Name = "CancelButton",
            MinWidth = 80,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancelButton.Click += (_, _) => Close(null);

        var helpButton = new Button
        {
            Name = "HelpButton",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        helpButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionHelp"));
        helpButton.Click += async (_, _) => await Launcher.LaunchUriAsync(HelpUri);

        var rightButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { okButton, cancelButton, helpButton }
        };

        var footerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(0, 12, 0, 0)
        };
        Grid.SetColumn(_clearFilterButton, 0);
        Grid.SetColumn(rightButtons, 1);
        footerGrid.Children.Add(_clearFilterButton);
        footerGrid.Children.Add(rightButtons);

        var root = new Grid
        {
            Margin = new Thickness(14),
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto")
        };
        Grid.SetRow(infoGrid, 0);
        Grid.SetRow(criteriaLabel, 1);
        Grid.SetRow(criteriaBorder, 2);
        Grid.SetRow(descriptionBorder, 3);
        Grid.SetRow(footerGrid, 4);
        root.Children.Add(infoGrid);
        root.Children.Add(criteriaLabel);
        root.Children.Add(criteriaBorder);
        root.Children.Add(descriptionBorder);
        root.Children.Add(footerGrid);

        Content = root;

        if (_rows.Count > 0)
            SelectRow(_rows[0]);
        UpdateClearButtonState();
    }

    internal ObjectExplorerFolderFilter BuildFilter()
    {
        var criteria = new List<ObjectExplorerFilterCriterion>(_rows.Count);
        foreach (var row in _rows)
        {
            var selectedOperator = (row.OperatorBox.SelectedItem as OperatorItem)?.Operator ?? row.Definition.DefaultOperator;
            criteria.Add(new ObjectExplorerFilterCriterion(
                row.Definition.Property,
                selectedOperator,
                row.ValueBox.Text ?? string.Empty));
        }

        return ObjectExplorerFolderFilter.Create(criteria);
    }

    internal void ClearAllCriteria()
    {
        foreach (var row in _rows)
        {
            row.ValueBox.Text = string.Empty;
            row.SelectOperator(row.Definition.DefaultOperator);
        }

        UpdateClearButtonState();
    }

    internal void Accept() => Close(BuildFilter());

    private Control CreateHeaderCell(string labelKey, int column, bool hasRightBorder)
    {
        var text = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));

        var border = new Border
        {
            Padding = new Thickness(8, 5),
            BorderThickness = hasRightBorder ? new Thickness(0, 0, 1, 0) : new Thickness(0),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = text
        };
        Grid.SetColumn(border, column);
        return border;
    }

    private CriterionRow CreateCriterionRow(
        ObjectExplorerFilterPropertyDefinition definition,
        ObjectExplorerFilterCriterion? existing)
    {
        var propertyName = _language[definition.LabelKey];

        var propertyText = new TextBlock
        {
            Name = $"FilterProperty_{definition.Property}",
            VerticalAlignment = VerticalAlignment.Center,
            Text = propertyName
        };
        var propertyCell = new Border
        {
            Padding = new Thickness(8, 4),
            BorderThickness = new Thickness(0, 0, 1, 0),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = propertyText
        };

        var operatorItems = definition.AllowedOperators
            .Select(op => new OperatorItem(op, _language[ObjectExplorerFolderFilter.GetOperatorLabelKey(op)]))
            .ToList();

        var operatorBox = new ComboBox
        {
            Name = $"FilterOperator_{definition.Property}",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = operatorItems,
            Margin = new Thickness(4, 2)
        };
        AutomationProperties.SetName(operatorBox, _language.Format("FilterSettingsOperatorFor", propertyName));
        operatorBox.KeyDown += (_, args) =>
        {
            if (args.Key == Key.F4 || (args.Key == Key.Down && args.KeyModifiers.HasFlag(KeyModifiers.Alt)))
            {
                operatorBox.IsDropDownOpen = !operatorBox.IsDropDownOpen;
                args.Handled = true;
            }
        };

        var operatorCell = new Border
        {
            BorderThickness = new Thickness(0, 0, 1, 0),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = operatorBox
        };

        var valueBox = new TextBox
        {
            Name = $"FilterValue_{definition.Property}",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Text = existing?.Value ?? string.Empty,
            Margin = new Thickness(4, 2)
        };
        AutomationProperties.SetName(valueBox, _language.Format("FilterSettingsValueFor", propertyName));

        var valueCell = new Border
        {
            Child = valueBox
        };

        var rowGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("150,150,*")
        };
        Grid.SetColumn(propertyCell, 0);
        Grid.SetColumn(operatorCell, 1);
        Grid.SetColumn(valueCell, 2);
        rowGrid.Children.Add(propertyCell);
        rowGrid.Children.Add(operatorCell);
        rowGrid.Children.Add(valueCell);

        var rowContainer = new Border
        {
            Name = $"FilterRow_{definition.Property}",
            BorderThickness = new Thickness(0, 0, 0, 1),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = rowGrid
        };

        var row = new CriterionRow(definition, rowContainer, operatorBox, operatorItems, valueBox);
        row.SelectOperator(existing?.Operator ?? definition.DefaultOperator);

        rowContainer.PointerPressed += (_, _) => SelectRow(row);
        operatorBox.GotFocus += (_, _) => SelectRow(row);
        valueBox.GotFocus += (_, _) => SelectRow(row);
        valueBox.TextChanged += (_, _) => UpdateClearButtonState();

        return row;
    }

    private void SelectRow(CriterionRow row)
    {
        _selectedRow?.Container.ClearValue(Border.BackgroundProperty);

        _selectedRow = row;
        _selectedRow.Container[!Border.BackgroundProperty] = new DynamicResourceExtension("HoverBrush");
        _descriptionText.Text = _language[row.Definition.DescriptionKey];
    }

    private void UpdateClearButtonState()
    {
        _clearFilterButton.IsEnabled = _rows.Any(static row => !string.IsNullOrEmpty(row.ValueBox.Text));
    }

    private sealed record OperatorItem(ObjectExplorerFilterOperator Operator, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class CriterionRow(
        ObjectExplorerFilterPropertyDefinition definition,
        Border container,
        ComboBox operatorBox,
        IReadOnlyList<OperatorItem> operatorItems,
        TextBox valueBox)
    {
        public ObjectExplorerFilterPropertyDefinition Definition { get; } = definition;
        public Border Container { get; } = container;
        public ComboBox OperatorBox { get; } = operatorBox;
        public TextBox ValueBox { get; } = valueBox;

        public void SelectOperator(ObjectExplorerFilterOperator op)
        {
            for (var i = 0; i < operatorItems.Count; i++)
            {
                if (operatorItems[i].Operator == op)
                {
                    OperatorBox.SelectedIndex = i;
                    return;
                }
            }

            if (operatorItems.Count > 0)
                OperatorBox.SelectedIndex = 0;
        }
    }
}
