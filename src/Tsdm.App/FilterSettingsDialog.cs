using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
            ColumnDefinitions = new ColumnDefinitions("130,140,*")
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

    internal ObjectExplorerFolderFilter BuildFilter() =>
        ObjectExplorerFolderFilter.Create(_rows.Select(static row => row.BuildCriterion()));

    /// <summary>Builds the filter, or highlights the first row with an invalid date and shows
    /// "Enter a valid date." in the description pane (OE-005 §7.11).</summary>
    internal bool TryBuildFilter(out ObjectExplorerFolderFilter filter)
    {
        foreach (var row in _rows)
            row.SetInvalid(false);

        foreach (var row in _rows)
        {
            var criterion = row.BuildCriterion();
            if (!criterion.IsActive || ObjectExplorerFolderFilter.IsValid(criterion))
                continue;

            row.SetInvalid(true);
            SelectRow(row);
            row.FocusInvalidEditor();
            _descriptionText.Text = _language["FilterSettingsInvalidDate"];
            _descriptionText.Classes.Add("optionsValidationError");
            filter = ObjectExplorerFolderFilter.Empty;
            return false;
        }

        filter = BuildFilter();
        return true;
    }

    internal void ClearAllCriteria()
    {
        foreach (var row in _rows)
        {
            row.ClearValues();
            row.SetInvalid(false);
            row.SelectOperator(row.Definition.DefaultOperator);
        }

        if (_selectedRow is { } selected)
        {
            _descriptionText.Classes.Remove("optionsValidationError");
            _descriptionText.Text = _language[selected.Definition.DescriptionKey];
        }

        UpdateClearButtonState();
    }

    internal void Accept()
    {
        if (TryBuildFilter(out var filter))
            Close(filter);
    }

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

        CriterionRow.ValueEditors editors;
        Control valueContent;
        if (definition.ValueKind == ObjectExplorerFilterValueKind.Date)
        {
            var firstDate = CreateDatePicker($"FilterValue_{definition.Property}", existing?.Value,
                _language.Format("FilterSettingsValueFor", propertyName));
            var secondDate = CreateDatePicker($"FilterSecondValue_{definition.Property}", existing?.SecondValue,
                _language.Format("FilterSettingsSecondValueFor", propertyName));
            var andText = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0)
            };
            andText.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "FilterSettingsBetweenAnd"));

            var dateGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto,*")
            };
            Grid.SetColumn(firstDate, 0);
            Grid.SetColumn(andText, 1);
            Grid.SetColumn(secondDate, 2);
            dateGrid.Children.Add(firstDate);
            dateGrid.Children.Add(andText);
            dateGrid.Children.Add(secondDate);
            editors = new CriterionRow.ValueEditors(null, firstDate, secondDate, [andText, secondDate], dateGrid);
            valueContent = dateGrid;
        }
        else
        {
            var valueBox = new TextBox
            {
                Name = $"FilterValue_{definition.Property}",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Text = existing?.Value ?? string.Empty,
                Margin = new Thickness(4, 2)
            };
            AutomationProperties.SetName(valueBox, _language.Format("FilterSettingsValueFor", propertyName));
            editors = new CriterionRow.ValueEditors(valueBox, null, null, [], valueBox);
            valueContent = valueBox;
        }

        var valueCell = new Border
        {
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Child = valueContent
        };

        var rowGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("130,140,*")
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

        var row = new CriterionRow(definition, rowContainer, operatorBox, operatorItems, editors, valueCell);
        row.SelectOperator(existing?.Operator ?? definition.DefaultOperator);
        row.UpdateRangeVisibility();

        rowContainer.PointerPressed += (_, _) => SelectRow(row);
        operatorBox.GotFocus += (_, _) => SelectRow(row);
        operatorBox.SelectionChanged += (_, _) => row.UpdateRangeVisibility();
        foreach (var editor in row.Editors.All)
        {
            editor.GotFocus += (_, _) => SelectRow(row);
            editor.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty
                    || args.Property == CalendarDatePicker.TextProperty
                    || args.Property == CalendarDatePicker.SelectedDateProperty)
                {
                    UpdateClearButtonState();
                }
            };
        }

        return row;
    }

    private CalendarDatePicker CreateDatePicker(string name, string? value, string accessibleName)
    {
        var picker = new CalendarDatePicker
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(2),
            Padding = new Thickness(6, 4, 2, 4),
            MinWidth = 0,
            SelectedDateFormat = CalendarDatePickerFormat.Custom,
            CustomDateFormatString = ObjectExplorerFolderFilter.DateFormat,
            PlaceholderText = ObjectExplorerFolderFilter.DateFormat
        };
        if (ObjectExplorerFolderFilter.TryParseDate(value, out var date))
            picker.SelectedDate = date.ToDateTime(TimeOnly.MinValue);
        else if (!string.IsNullOrEmpty(value))
            picker.Text = value;
        AutomationProperties.SetName(picker, accessibleName);
        picker.TemplateApplied += (_, args) =>
        {
            if (args.NameScope.Find<TextBox>("PART_TextBox") is { } textBox)
                textBox.TextChanged += (_, _) => UpdateClearButtonState();
        };
        // The picker reverts unparsable text to its previous date when focus leaves; keep the
        // typed text so OK rejects it instead of silently applying the old date (OE-005 §7.11).
        picker.DateValidationError += (_, args) =>
        {
            var typed = args.Text;
            Dispatcher.UIThread.Post(() =>
            {
                // Only undo a revert to the previous date; an emptied box (Clear Filter) stays empty.
                if (picker.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } textBox
                    && !string.IsNullOrEmpty(textBox.Text)
                    && textBox.Text != typed)
                {
                    textBox.Text = typed;
                }
            });
        };
        return picker;
    }

    private void SelectRow(CriterionRow row)
    {
        if (ReferenceEquals(_selectedRow, row))
            return;

        _selectedRow?.Container.ClearValue(Border.BackgroundProperty);

        _selectedRow = row;
        _selectedRow.Container[!Border.BackgroundProperty] = new DynamicResourceExtension("HoverBrush");
        _descriptionText.Classes.Remove("optionsValidationError");
        _descriptionText.Text = _language[row.Definition.DescriptionKey];
    }

    private void UpdateClearButtonState()
    {
        _clearFilterButton.IsEnabled = _rows.Any(static row => row.HasValue);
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
        CriterionRow.ValueEditors editors,
        Border valueCell)
    {
        /// <summary>Text rows use <paramref name="Text"/>; date rows use <paramref name="FirstDate"/>
        /// and, for Between and Not between, <paramref name="SecondDate"/> (OE-005 §5).</summary>
        internal sealed record ValueEditors(
            TextBox? Text,
            CalendarDatePicker? FirstDate,
            CalendarDatePicker? SecondDate,
            IReadOnlyList<Control> RangeOnly,
            Control Content)
        {
            public IEnumerable<Control> All =>
                new Control?[] { Text, FirstDate, SecondDate }.OfType<Control>();
        }

        public ObjectExplorerFilterPropertyDefinition Definition { get; } = definition;
        public Border Container { get; } = container;
        public ComboBox OperatorBox { get; } = operatorBox;
        public ValueEditors Editors { get; } = editors;

        public ObjectExplorerFilterOperator SelectedOperator =>
            (OperatorBox.SelectedItem as OperatorItem)?.Operator ?? Definition.DefaultOperator;

        public bool HasValue => Editors.Text is { } text
            ? !string.IsNullOrEmpty(text.Text)
            : !string.IsNullOrWhiteSpace(ReadDate(Editors.FirstDate))
              || (IsRange && !string.IsNullOrWhiteSpace(ReadDate(Editors.SecondDate)));

        private bool IsRange => ObjectExplorerFolderFilter.IsRangeOperator(SelectedOperator);

        public ObjectExplorerFilterCriterion BuildCriterion()
        {
            if (Editors.Text is { } text)
                return new(Definition.Property, SelectedOperator, text.Text ?? string.Empty);

            return new(
                Definition.Property,
                SelectedOperator,
                ReadDate(Editors.FirstDate),
                IsRange ? NullIfEmpty(ReadDate(Editors.SecondDate)) : null);
        }

        public void ClearValues()
        {
            if (Editors.Text is { } text)
                text.Text = string.Empty;
            foreach (var picker in new[] { Editors.FirstDate, Editors.SecondDate })
            {
                if (picker is null)
                    continue;
                picker.SelectedDate = null;
                picker.Text = string.Empty;
                if (FindPickerTextBox(picker) is { } textBox)
                    textBox.Text = string.Empty;
            }
        }

        public void UpdateRangeVisibility()
        {
            var isRange = IsRange;
            foreach (var control in Editors.RangeOnly)
                control.IsVisible = isRange;
        }

        public void SetInvalid(bool invalid)
        {
            if (invalid)
                valueCell[!Border.BorderBrushProperty] = new DynamicResourceExtension("ErrorIconBrush");
            else
                valueCell.BorderBrush = Brushes.Transparent;
        }

        public void FocusInvalidEditor()
        {
            if (Editors.FirstDate is { } first && !ObjectExplorerFolderFilter.TryParseDate(ReadDate(first), out _))
                first.Focus();
            else if (Editors.SecondDate is { } second)
                second.Focus();
        }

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

        /// <summary>Reads what the picker shows: typed text when present (normalized to the invariant
        /// format when it parses), otherwise the selected date. The picker's own <c>Text</c> stays
        /// empty after an unparsable first entry, so the template text box is read first.</summary>
        private static string ReadDate(CalendarDatePicker? picker)
        {
            if (picker is null)
                return string.Empty;
            var shown = FindPickerTextBox(picker)?.Text
                ?? picker.Text;
            if (!string.IsNullOrWhiteSpace(shown))
            {
                return ObjectExplorerFolderFilter.TryParseDate(shown, out var typed)
                    ? ObjectExplorerFolderFilter.FormatDate(typed)
                    : shown.Trim();
            }

            return picker.SelectedDate is { } selected
                ? ObjectExplorerFolderFilter.FormatDate(DateOnly.FromDateTime(selected))
                : string.Empty;
        }

        private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

        private static TextBox? FindPickerTextBox(CalendarDatePicker picker) =>
            picker.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
    }
}
