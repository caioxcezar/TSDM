using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Extended Properties page content for the Database Properties task dialog (DLG-004 §4, §7, §8, #8).</summary>
internal sealed class DatabasePropertiesExtendedPropertiesPage : Grid
{
    private readonly Localizer _language;
    private readonly DatabasePropertiesExtendedPropertiesModel _model;
    private readonly Grid _editorRoot;
    private readonly TextBlock _offlineMessage;
    private readonly TextBlock _databaseValue;
    private readonly TextBlock _collationValue;
    private readonly ListBox _propertiesList;
    private readonly Button _deleteButton;
    private DatabaseExtendedPropertiesValidationError? _lastValidationError;

    public DatabasePropertiesExtendedPropertiesPage(
        Localizer language,
        DatabasePropertiesExtendedPropertiesModel model)
    {
        _language = language;
        _model = model;
        Name = "DatabasePropertiesExtendedPropertiesPage";

        _offlineMessage = new TextBlock
        {
            Name = "DatabasePropertiesExtendedPropertiesOfflineMessage",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4),
            IsVisible = false
        };
        _offlineMessage.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabasePropertiesOfflineMessage"));

        _editorRoot = new Grid
        {
            Name = "DatabasePropertiesExtendedPropertiesEditor",
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
            RowSpacing = 8
        };

        // Header bar: Database: <name>   Collation: <collation> (DLG-004 §4, D-DBPROPS)
        var headerFields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*"),
            ColumnSpacing = 8
        };

        var dbLabel = MakeLabel("DatabasePropertiesExtendedDatabaseLabel");
        _databaseValue = new TextBlock
        {
            Name = "DatabaseExtendedPropertiesDatabase",
            Text = model.DatabaseName,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 16, 0)
        };
        var collationLabel = MakeLabel("DatabasePropertiesExtendedCollationLabel");
        _collationValue = new TextBlock
        {
            Name = "DatabaseExtendedPropertiesCollation",
            Text = model.CollationName,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        AddToGrid(headerFields, dbLabel, 0, 0);
        AddToGrid(headerFields, _databaseValue, 0, 1);
        AddToGrid(headerFields, collationLabel, 0, 2);
        AddToGrid(headerFields, _collationValue, 0, 3);
        AddRow(_editorRoot, headerFields, 0);

        var propertiesCaption = MakeLabel("DatabasePropertiesExtendedPropertiesLabel");
        propertiesCaption.FontWeight = FontWeight.SemiBold;
        AddRow(_editorRoot, propertiesCaption, 1);

        _propertiesList = new ListBox
        {
            Name = "DatabasePropertiesExtendedPropertiesList",
            SelectionMode = SelectionMode.Single,
            ItemsSource = model.Properties,
            ItemTemplate = new FuncDataTemplate<DatabasePropertiesExtendedPropertyRow>((row, _) => BuildPropertyRowControl(row))
        };
        _propertiesList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabasePropertiesExtendedPropertiesLabel"));
        _propertiesList.SelectionChanged += (_, _) =>
        {
            _model.SelectedProperty = _propertiesList.SelectedItem as DatabasePropertiesExtendedPropertyRow;
        };
        // DLG-004 §8: Del on a new (unsaved) row removes it.
        _propertiesList.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Delete &&
                args.Source is not TextBox &&
                _model.SelectedProperty is { IsExisting: false } selected &&
                !_model.IsTrailingPlaceholder(selected))
            {
                _model.DeleteSelectedProperty();
                args.Handled = true;
            }
        };

        var tableGrid = new Grid
        {
            Name = "DatabasePropertiesExtendedPropertiesGrid",
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        AddRow(tableGrid, BuildHeaderRow(), 0);
        AddRow(tableGrid, _propertiesList, 1);

        var tableBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Child = tableGrid
        };
        tableBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        AddRow(_editorRoot, tableBorder, 2);

        _deleteButton = new Button
        {
            Name = "DatabasePropertiesDeleteExtendedProperty",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            IsEnabled = model.CanDeleteSelectedProperty
        };
        _deleteButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DatabasePropertiesExtendedDelete"));
        _deleteButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabasePropertiesExtendedDelete"));
        _deleteButton.Click += (_, _) => _model.DeleteSelectedProperty();
        AddRow(_editorRoot, _deleteButton, 3);

        Children.Add(_editorRoot);
        Children.Add(_offlineMessage);

        _model.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabasePropertiesExtendedPropertiesModel.DatabaseName):
                    _databaseValue.Text = _model.DatabaseName;
                    break;
                case nameof(DatabasePropertiesExtendedPropertiesModel.CollationName):
                    _collationValue.Text = _model.CollationName;
                    break;
                case nameof(DatabasePropertiesExtendedPropertiesModel.SelectedProperty):
                case nameof(DatabasePropertiesExtendedPropertiesModel.CanDeleteSelectedProperty):
                    _propertiesList.SelectedItem = _model.SelectedProperty;
                    _deleteButton.IsEnabled = _model.CanDeleteSelectedProperty;
                    break;
            }
        };
    }

    public DatabasePropertiesExtendedPropertiesModel Model => _model;

    public void SetOffline(bool isOffline)
    {
        _editorRoot.IsVisible = !isOffline;
        _offlineMessage.IsVisible = isOffline;
    }

    public string? Validate()
    {
        _lastValidationError = _model.Validate();
        if (_lastValidationError is null)
            return null;

        return _lastValidationError.Kind switch
        {
            DatabaseExtendedPropertiesValidationErrorKind.EmptyName => _language["DatabasePropertiesValidationEmptyExtendedPropertyName"],
            DatabaseExtendedPropertiesValidationErrorKind.DuplicateName => _language.Format(
                "DatabasePropertiesValidationDuplicateExtendedPropertyName", _lastValidationError.Detail ?? string.Empty),
            _ => _language["DatabasePropertiesValidationEmptyExtendedPropertyName"]
        };
    }

    public void FocusInvalidControl()
    {
        if (_lastValidationError is { RowIndex: { } rowIndex } && rowIndex >= 0 && rowIndex < _model.Properties.Count)
        {
            _model.SelectedProperty = _model.Properties[rowIndex];
            _propertiesList.Focus();
        }
    }

    private Border BuildHeaderRow()
    {
        var grid = CreateColumnsGrid();
        grid.Margin = new Thickness(12, 4);
        AddHeaderCell(grid, 0, "DatabasePropertiesExtendedColName");
        AddHeaderCell(grid, 1, "DatabasePropertiesExtendedColValue");

        var header = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = grid };
        header.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        header.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return header;
    }

    private Control BuildPropertyRowControl(DatabasePropertiesExtendedPropertyRow? row)
    {
        if (row is null)
            return new Panel();

        var grid = CreateColumnsGrid();

        var nameBox = new TextBox
        {
            Name = "ExtendedPropertyName",
            Text = row.Name,
            PlaceholderText = _model.IsTrailingPlaceholder(row) ? "*" : string.Empty,
            MinWidth = 0
        };
        nameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesExtendedColName"));
        var syncingName = false;
        nameBox.TextChanged += (_, _) =>
        {
            if (syncingName)
                return;
            row.Name = nameBox.Text ?? string.Empty;
        };
        nameBox.GotFocus += (_, _) => _model.SelectedProperty = row;

        var valueBox = new TextBox
        {
            Name = "ExtendedPropertyValue",
            Text = row.Value,
            MinWidth = 0
        };
        valueBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesExtendedColValue"));
        var syncingValue = false;
        valueBox.TextChanged += (_, _) =>
        {
            if (syncingValue)
                return;
            row.Value = valueBox.Text ?? string.Empty;
        };
        valueBox.GotFocus += (_, _) => _model.SelectedProperty = row;

        // D-DBPROPS: "..." per value opens a multi-line value editor dialog.
        var ellipsis = new Button
        {
            Name = "ExtendedPropertyValueEllipsis",
            Content = "...",
            MinWidth = 28,
            Padding = new Thickness(6, 2)
        };
        ellipsis.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesExtendedEditValue"));
        ellipsis.Click += async (_, _) =>
        {
            _model.SelectedProperty = row;
            if (TopLevel.GetTopLevel(this) is Window owner &&
                await ShowValueEditorAsync(owner, row.Name, row.Value) is { } updated)
            {
                row.Value = updated;
            }
        };

        var valueCell = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 4
        };
        AddToGrid(valueCell, valueBox, 0, 0);
        AddToGrid(valueCell, ellipsis, 0, 1);

        row.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabasePropertiesExtendedPropertyRow.Name):
                    if (!string.Equals(nameBox.Text, row.Name, StringComparison.Ordinal))
                    {
                        syncingName = true;
                        nameBox.Text = row.Name;
                        syncingName = false;
                    }
                    nameBox.PlaceholderText = _model.IsTrailingPlaceholder(row) ? "*" : string.Empty;
                    break;
                case nameof(DatabasePropertiesExtendedPropertyRow.Value):
                    if (!string.Equals(valueBox.Text, row.Value, StringComparison.Ordinal))
                    {
                        syncingValue = true;
                        valueBox.Text = row.Value;
                        syncingValue = false;
                    }
                    nameBox.PlaceholderText = _model.IsTrailingPlaceholder(row) ? "*" : string.Empty;
                    break;
            }
        };

        AddToGrid(grid, nameBox, 0, 0);
        AddToGrid(grid, valueCell, 0, 1);
        return grid;
    }

    internal Task<string?> ShowValueEditorAsync(Window owner, string propertyName, string initialValue)
    {
        var label = new TextBlock { TextWrapping = TextWrapping.Wrap };
        label.Text = string.IsNullOrWhiteSpace(propertyName)
            ? _language["DatabasePropertiesExtendedValuePrompt"]
            : _language.Format("DatabasePropertiesExtendedValuePromptNamed", propertyName.Trim());

        var editor = new TextBox
        {
            Name = "ExtendedPropertyValueDialogText",
            Text = initialValue,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 140
        };
        editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesExtendedColValue"));

        var ok = new Button
        {
            Name = "ExtendedPropertyValueDialogOK",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ErrorOk"));

        var cancel = new Button
        {
            Name = "ExtendedPropertyValueDialogCancel",
            IsCancel = true,
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "WizardCancel"));

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { ok, cancel }
        };

        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 10,
            Margin = new Thickness(12)
        };
        AddRow(layout, label, 0);
        AddRow(layout, editor, 1);
        AddRow(layout, buttons, 2);

        var dialog = new Window
        {
            Name = "ExtendedPropertyValueDialog",
            Width = 440,
            Height = 280,
            MinWidth = 340,
            MinHeight = 220,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = layout
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(_language, "DatabasePropertiesExtendedValueDialogTitle"));
        ok.Click += (_, _) => dialog.Close(editor.Text ?? string.Empty);
        cancel.Click += (_, _) => dialog.Close(null);
        return dialog.ShowDialog<string?>(owner);
    }

    private static Grid CreateColumnsGrid() => new()
    {
        ColumnDefinitions = new ColumnDefinitions("180,*"),
        ColumnSpacing = 6
    };

    private void AddHeaderCell(Grid grid, int column, string resourceKey)
    {
        var text = MakeLabel(resourceKey);
        text.FontWeight = FontWeight.SemiBold;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        AddToGrid(grid, text, 0, column);
    }

    private TextBlock MakeLabel(string resourceKey)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, resourceKey));
        return label;
    }

    private static void AddRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    private static void AddToGrid(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}
