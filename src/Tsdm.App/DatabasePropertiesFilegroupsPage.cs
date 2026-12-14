using System.Globalization;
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

/// <summary>Filegroups page content for the Database Properties task dialog (DLG-004 §4, §7, §8).</summary>
internal sealed class DatabasePropertiesFilegroupsPage : Grid
{
    private readonly Localizer _language;
    private readonly DatabasePropertiesFilegroupsModel _model;
    private readonly ScrollViewer _editorScroll;
    private readonly TextBlock _offlineMessage;
    private readonly ListBox _rowsList;
    private readonly Button _addButton;
    private readonly Button _removeButton;
    private readonly StackPanel _filestreamSection;
    private readonly StackPanel _memoryOptimizedSection;
    private DatabaseFilegroupsValidationError? _lastValidationError;

    public DatabasePropertiesFilegroupsPage(Localizer language, DatabasePropertiesFilegroupsModel model)
    {
        _language = language;
        _model = model;
        Name = "DatabasePropertiesFilegroupsPage";

        _offlineMessage = new TextBlock
        {
            Name = "DatabasePropertiesFilegroupsOfflineMessage",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4),
            IsVisible = false
        };
        _offlineMessage.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabasePropertiesOfflineMessage"));

        var body = new StackPanel
        {
            Spacing = 12
        };

        // Rows section (editable)
        var rowsHeader = MakeSectionHeader("DatabasePropertiesFilegroupsRowsHeader");
        body.Children.Add(rowsHeader);

        _rowsList = new ListBox
        {
            Name = "DatabasePropertiesFilegroupsRowsList",
            SelectionMode = SelectionMode.Single,
            ItemsSource = model.RowsFilegroups,
            MinHeight = 140,
            ItemTemplate = new FuncDataTemplate<DatabasePropertiesFilegroupRow>((row, _) => BuildRowsItemControl(row))
        };
        _rowsList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabasePropertiesFilegroupsRowsHeader"));
        _rowsList.SelectionChanged += (_, _) =>
        {
            _model.SelectedRow = _rowsList.SelectedItem as DatabasePropertiesFilegroupRow;
        };
        // DLG-004 §8: Del on a new (unsaved) row removes it.
        _rowsList.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Delete &&
                args.Source is not TextBox &&
                _model.SelectedRow is { IsExisting: false, CanRemove: true })
            {
                _model.RemoveSelectedFilegroup();
                args.Handled = true;
            }
        };

        var rowsTable = new Grid
        {
            Name = "DatabasePropertiesFilegroupsRowsGrid",
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        AddRow(rowsTable, BuildRowsHeaderBar(), 0);
        AddRow(rowsTable, _rowsList, 1);

        var rowsBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Child = rowsTable
        };
        rowsBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        body.Children.Add(rowsBorder);

        _addButton = new Button
        {
            Name = "DatabasePropertiesAddFilegroup",
            MinWidth = 100,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _addButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DatabasePropertiesFilegroupsAdd"));
        _addButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabasePropertiesFilegroupsAdd"));
        _addButton.Click += (_, _) =>
        {
            var added = _model.AddFilegroup();
            _rowsList.SelectedItem = added;
        };

        _removeButton = new Button
        {
            Name = "DatabasePropertiesRemoveFilegroup",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsEnabled = model.CanRemoveSelectedRow
        };
        _removeButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewDatabaseRemove"));
        _removeButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseRemove"));
        _removeButton.Click += (_, _) => _model.RemoveSelectedFilegroup();

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _addButton, _removeButton }
        };
        body.Children.Add(buttonRow);

        // FILESTREAM section (read-only, shown only when such filegroups exist — DLG-004 §4)
        _filestreamSection = BuildReadOnlySection(
            "DatabasePropertiesFilestreamSection",
            "DatabasePropertiesFilestreamList",
            "DatabasePropertiesFilegroupsFilestreamHeader",
            model.FilestreamFilegroups);
        _filestreamSection.IsVisible = model.HasFilestreamFilegroups;
        body.Children.Add(_filestreamSection);

        // Memory-Optimized section (read-only, shown only when such filegroups exist — DLG-004 §4)
        _memoryOptimizedSection = BuildReadOnlySection(
            "DatabasePropertiesMemoryOptimizedSection",
            "DatabasePropertiesMemoryOptimizedList",
            "DatabasePropertiesFilegroupsMemoryOptimizedHeader",
            model.MemoryOptimizedFilegroups);
        _memoryOptimizedSection.IsVisible = model.HasMemoryOptimizedFilegroups;
        body.Children.Add(_memoryOptimizedSection);

        _editorScroll = new ScrollViewer
        {
            Name = "DatabasePropertiesFilegroupsEditor",
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = body
        };

        Children.Add(_editorScroll);
        Children.Add(_offlineMessage);

        _model.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabasePropertiesFilegroupsModel.SelectedRow):
                case nameof(DatabasePropertiesFilegroupsModel.CanRemoveSelectedRow):
                    _rowsList.SelectedItem = _model.SelectedRow;
                    _removeButton.IsEnabled = _model.CanRemoveSelectedRow;
                    break;
                case nameof(DatabasePropertiesFilegroupsModel.HasFilestreamFilegroups):
                    _filestreamSection.IsVisible = _model.HasFilestreamFilegroups;
                    break;
                case nameof(DatabasePropertiesFilegroupsModel.HasMemoryOptimizedFilegroups):
                    _memoryOptimizedSection.IsVisible = _model.HasMemoryOptimizedFilegroups;
                    break;
            }
        };
    }

    public DatabasePropertiesFilegroupsModel Model => _model;

    public void SetOffline(bool isOffline)
    {
        _editorScroll.IsVisible = !isOffline;
        _offlineMessage.IsVisible = isOffline;
    }

    public string? Validate() => ShowValidationError(_model.Validate());

    internal string? ShowValidationError(DatabaseFilegroupsValidationError? error)
    {
        _lastValidationError = error;
        if (_lastValidationError is null)
            return null;

        return _lastValidationError.Kind switch
        {
            DatabaseFilegroupsValidationErrorKind.EmptyName => _language["DatabasePropertiesValidationEmptyFilegroupName"],
            DatabaseFilegroupsValidationErrorKind.NameTooLong => _language.Format(
                "DatabasePropertiesValidationFilegroupNameTooLong",
                DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength),
            DatabaseFilegroupsValidationErrorKind.ReservedName => _language.Format(
                "DatabasePropertiesValidationReservedFilegroupName",
                _lastValidationError.Detail ?? DatabasePropertiesFilegroupsModel.ReservedDefaultFilegroupName),
            DatabaseFilegroupsValidationErrorKind.DuplicateName => _language.Format(
                "DatabasePropertiesValidationDuplicateFilegroupName", _lastValidationError.Detail ?? string.Empty),
            DatabaseFilegroupsValidationErrorKind.EmptyFilegroupCannotChangeProperties => _language.Format(
                "DatabasePropertiesValidationEmptyFilegroupProperties", _lastValidationError.Detail ?? string.Empty),
            _ => _language["DatabasePropertiesValidationEmptyFilegroupName"]
        };
    }

    public void FocusInvalidControl()
    {
        if (_lastValidationError is { RowIndex: { } rowIndex } && rowIndex >= 0 && rowIndex < _model.RowsFilegroups.Count)
        {
            _model.SelectedRow = _model.RowsFilegroups[rowIndex];
            _rowsList.Focus();
        }
    }

    private StackPanel BuildReadOnlySection(
        string sectionName,
        string listName,
        string headerKey,
        System.Collections.IEnumerable itemsSource)
    {
        var section = new StackPanel { Name = sectionName, Spacing = 6 };
        section.Children.Add(MakeSectionHeader(headerKey));

        var list = new ListBox
        {
            Name = listName,
            SelectionMode = SelectionMode.Single,
            ItemsSource = itemsSource,
            ItemTemplate = new FuncDataTemplate<DatabasePropertiesFilegroupRow>((row, _) => BuildReadOnlyItemControl(row))
        };
        list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, headerKey));

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        AddRow(grid, BuildReadOnlyHeaderBar(), 0);
        AddRow(grid, list, 1);

        var border = new Border { BorderThickness = new Thickness(1), Child = grid };
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        section.Children.Add(border);
        return section;
    }

    private Border BuildRowsHeaderBar()
    {
        var grid = CreateRowsColumnsGrid();
        grid.Margin = new Thickness(12, 4);
        AddHeaderCell(grid, 0, "DatabasePropertiesFilegroupsColName");
        AddHeaderCell(grid, 1, "DatabasePropertiesFilegroupsColFiles");
        AddHeaderCell(grid, 2, "DatabasePropertiesFilegroupsColReadOnly");
        AddHeaderCell(grid, 3, "DatabasePropertiesFilegroupsColDefault");
        AddHeaderCell(grid, 4, "DatabasePropertiesFilegroupsColAutogrowAllFiles");

        var header = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = grid };
        header.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        header.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return header;
    }

    private Border BuildReadOnlyHeaderBar()
    {
        var grid = CreateReadOnlyColumnsGrid();
        grid.Margin = new Thickness(12, 4);
        AddHeaderCell(grid, 0, "DatabasePropertiesFilegroupsColName");
        AddHeaderCell(grid, 1, "DatabasePropertiesFilegroupsColFiles");
        AddHeaderCell(grid, 2, "DatabasePropertiesFilegroupsColReadOnly");
        AddHeaderCell(grid, 3, "DatabasePropertiesFilegroupsColDefault");

        var header = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = grid };
        header.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        header.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return header;
    }

    private Control BuildRowsItemControl(DatabasePropertiesFilegroupRow? row)
    {
        if (row is null)
            return new Panel();

        var grid = CreateRowsColumnsGrid();

        var nameBox = new TextBox
        {
            Name = "FilegroupName",
            Text = row.Name,
            IsReadOnly = !row.CanEditName,
            MinWidth = 0
        };
        nameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesFilegroupsColName"));
        var syncingName = false;
        nameBox.TextChanged += (_, _) =>
        {
            if (syncingName || !row.CanEditName)
                return;
            row.Name = nameBox.Text ?? string.Empty;
        };
        nameBox.GotFocus += (_, _) => _model.SelectedRow = row;

        var filesText = new TextBlock
        {
            Name = "FilegroupFiles",
            Text = row.FileCount.ToString(CultureInfo.InvariantCulture),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var readOnlyCheck = new CheckBox
        {
            Name = "FilegroupReadOnly",
            IsChecked = row.IsReadOnly,
            IsEnabled = row.CanEditReadOnly,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        readOnlyCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesFilegroupsColReadOnly"));
        var syncingReadOnly = false;
        readOnlyCheck.IsCheckedChanged += (_, _) =>
        {
            if (syncingReadOnly || !row.CanEditReadOnly)
                return;
            row.IsReadOnly = readOnlyCheck.IsChecked == true;
        };
        readOnlyCheck.GotFocus += (_, _) => _model.SelectedRow = row;

        var defaultCheck = new CheckBox
        {
            Name = "FilegroupDefault",
            IsChecked = row.IsDefault,
            IsEnabled = row.CanEditDefault,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        defaultCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesFilegroupsColDefault"));
        var syncingDefault = false;
        defaultCheck.IsCheckedChanged += (_, _) =>
        {
            if (syncingDefault || !row.CanEditDefault)
                return;
            row.IsDefault = defaultCheck.IsChecked == true;
        };
        defaultCheck.GotFocus += (_, _) => _model.SelectedRow = row;

        var autogrowCheck = new CheckBox
        {
            Name = "FilegroupAutogrowAllFiles",
            IsChecked = row.AutogrowAllFiles,
            IsEnabled = row.CanEditAutogrowAllFiles,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        autogrowCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesFilegroupsColAutogrowAllFiles"));
        var syncingAutogrow = false;
        autogrowCheck.IsCheckedChanged += (_, _) =>
        {
            if (syncingAutogrow || !row.CanEditAutogrowAllFiles)
                return;
            row.AutogrowAllFiles = autogrowCheck.IsChecked == true;
        };
        autogrowCheck.GotFocus += (_, _) => _model.SelectedRow = row;

        row.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabasePropertiesFilegroupRow.Name):
                    if (!string.Equals(nameBox.Text, row.Name, StringComparison.Ordinal))
                    {
                        syncingName = true;
                        nameBox.Text = row.Name;
                        syncingName = false;
                    }
                    break;
                case nameof(DatabasePropertiesFilegroupRow.FileCount):
                    filesText.Text = row.FileCount.ToString(CultureInfo.InvariantCulture);
                    break;
                case nameof(DatabasePropertiesFilegroupRow.IsReadOnly):
                    if (readOnlyCheck.IsChecked != row.IsReadOnly)
                    {
                        syncingReadOnly = true;
                        readOnlyCheck.IsChecked = row.IsReadOnly;
                        syncingReadOnly = false;
                    }
                    break;
                case nameof(DatabasePropertiesFilegroupRow.IsDefault):
                    if (defaultCheck.IsChecked != row.IsDefault)
                    {
                        syncingDefault = true;
                        defaultCheck.IsChecked = row.IsDefault;
                        syncingDefault = false;
                    }
                    break;
                case nameof(DatabasePropertiesFilegroupRow.AutogrowAllFiles):
                    if (autogrowCheck.IsChecked != row.AutogrowAllFiles)
                    {
                        syncingAutogrow = true;
                        autogrowCheck.IsChecked = row.AutogrowAllFiles;
                        syncingAutogrow = false;
                    }
                    break;
            }
        };

        AddToGrid(grid, nameBox, 0, 0);
        AddToGrid(grid, filesText, 0, 1);
        AddToGrid(grid, readOnlyCheck, 0, 2);
        AddToGrid(grid, defaultCheck, 0, 3);
        AddToGrid(grid, autogrowCheck, 0, 4);
        return grid;
    }

    private Control BuildReadOnlyItemControl(DatabasePropertiesFilegroupRow? row)
    {
        if (row is null)
            return new Panel();

        var grid = CreateReadOnlyColumnsGrid();
        var nameText = new TextBlock
        {
            Text = row.Name,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var filesText = new TextBlock
        {
            Text = row.FileCount.ToString(CultureInfo.InvariantCulture),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var readOnlyCheck = new CheckBox
        {
            IsChecked = row.IsReadOnly,
            IsEnabled = false,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        readOnlyCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesFilegroupsColReadOnly"));
        var defaultCheck = new CheckBox
        {
            IsChecked = row.IsDefault,
            IsEnabled = false,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        defaultCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesFilegroupsColDefault"));

        AddToGrid(grid, nameText, 0, 0);
        AddToGrid(grid, filesText, 0, 1);
        AddToGrid(grid, readOnlyCheck, 0, 2);
        AddToGrid(grid, defaultCheck, 0, 3);
        return grid;
    }

    private static Grid CreateRowsColumnsGrid() => new()
    {
        ColumnDefinitions = new ColumnDefinitions("*,52,74,60,122"),
        ColumnSpacing = 6
    };

    private static Grid CreateReadOnlyColumnsGrid() => new()
    {
        ColumnDefinitions = new ColumnDefinitions("*,52,74,60"),
        ColumnSpacing = 6
    };

    private TextBlock MakeSectionHeader(string resourceKey)
    {
        var label = MakeLabel(resourceKey);
        label.FontWeight = FontWeight.SemiBold;
        return label;
    }

    private void AddHeaderCell(Grid grid, int column, string resourceKey)
    {
        var text = MakeLabel(resourceKey);
        text.FontWeight = FontWeight.SemiBold;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        if (column > 0)
            text.HorizontalAlignment = HorizontalAlignment.Center;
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
