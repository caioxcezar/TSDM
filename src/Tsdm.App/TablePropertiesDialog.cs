using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Builds the Table Properties task dialog (DLG-006) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class TablePropertiesDialog
{
    private static readonly Uri GeneralHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/tables/table-properties-ssms");

    private static readonly Uri StorageHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/tables/table-properties-ssms");

    public static TaskDialogWindow<ITablePropertiesSession> Create(
        Localizer language,
        string server,
        string login,
        string tableName,
        Func<CancellationToken, Task<TaskDialogSession<ITablePropertiesSession>>> openSession,
        SettingsStore? settings = null,
        Action? onApplied = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(openSession);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        var generalModel = new TablePropertiesGeneralModel();
        var changeTrackingModel = new TablePropertiesChangeTrackingModel();
        var extendedPropertiesModel = new TablePropertiesExtendedPropertiesModel();

        var generalPage = new TablePropertiesGeneralPage(language, generalModel, settings);
        var changeTrackingPage = new TablePropertiesChangeTrackingPage(language, changeTrackingModel, settings);
        var storagePage = new TablePropertiesStoragePage(language, settings);
        var extendedPropertiesPage = new TablePropertiesExtendedPropertiesPage(language, extendedPropertiesModel);

        var permissions = new ObjectPermissionsModel();
        var permissionsPage = new ObjectPermissionsPage<ITablePropertiesSession>(language, permissions, ObjectPermissionKind.Table, tableName);

        var workflow = new TaskDialogWorkflow<ITablePropertiesSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                await TablePropertiesModel.ApplyAsync(
                    session,
                    generalModel,
                    changeTrackingModel,
                    extendedPropertiesModel,
                    progress,
                    cancellationToken);
                await permissions.ApplyAsync(session, cancellationToken);
            },
            hasChanges: () => generalModel.HasChanges || changeTrackingModel.HasChanges ||
                extendedPropertiesModel.HasChanges || permissions.HasChanges,
            refresh: onApplied,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batches = TablePropertiesModel.BuildBatches(generalModel, changeTrackingModel, extendedPropertiesModel);
                return Task.FromResult(ObjectPermissionsPage<ITablePropertiesSession>.CombineScript(
                    TablePropertiesModel.FormatScript(batches), permissions.BuildScript(language["LoginPermissionCascadeWarning"])));
            });

        var pages = new TaskDialogPage<ITablePropertiesSession>[]
        {
            new(
                Title: language["TablePropertiesPageGeneral"],
                Content: generalPage,
                Load: async (session, cancellationToken) =>
                {
                    var general = await session.LoadGeneralAsync(cancellationToken);
                    generalPage.SetProperties(general);
                },
                HelpUri: GeneralHelpUri),
            new(
                Title: language["TablePropertiesPagePermissions"],
                Content: permissionsPage,
                Load: permissionsPage.LoadAsync,
                HelpUri: GeneralHelpUri,
                LoadOnAccept: false,
                SetCanAlter: permissionsPage.SetCanAlter),
            new(
                Title: language["TablePropertiesPageChangeTracking"],
                Content: changeTrackingPage,
                Load: async (session, cancellationToken) =>
                {
                    var changeTracking = await session.LoadChangeTrackingAsync(cancellationToken);
                    changeTrackingPage.SetProperties(changeTracking);
                },
                HelpUri: GeneralHelpUri,
                LoadOnAccept: false),
            new(
                Title: language["TablePropertiesPageStorage"],
                Content: storagePage,
                Load: async (session, cancellationToken) =>
                {
                    var storage = await session.LoadStorageAsync(cancellationToken);
                    storagePage.SetProperties(storage);
                },
                HelpUri: StorageHelpUri,
                LoadOnAccept: false),
            new(
                Title: language["TablePropertiesPageExtendedProperties"],
                Content: extendedPropertiesPage,
                Load: async (session, cancellationToken) =>
                {
                    var extended = await session.LoadExtendedPropertiesAsync(cancellationToken);
                    extendedPropertiesPage.SetProperties(extended);
                },
                Validate: () => extendedPropertiesPage.Validate(),
                FocusInvalid: () => extendedPropertiesPage.FocusInvalid(),
                HelpUri: GeneralHelpUri,
                LoadOnAccept: false)
        };

        var extendedPropertiesPageIndex = Array.FindIndex(pages, p => ReferenceEquals(p.Content, extendedPropertiesPage));
        var window = new TaskDialogWindow<ITablePropertiesSession>(
            title: language.Format("TablePropertiesTitleFormat", tableName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
        window.ValidateOnServerAsync = async (session, token) =>
        {
            var duplicateError = await extendedPropertiesModel.ValidateDuplicatesOnServerAsync(
                session,
                key => language[key],
                token);
            if (extendedPropertiesPage.ShowValidationError(duplicateError) is { } message)
                return new TaskDialogValidation(extendedPropertiesPageIndex, message);

            return null;
        };
        permissionsPage.RunPageAction = window.RunPageActionAsync;
        window.ConfirmApplyAsync = async () => await ConfirmChangeTrackingResetAsync(window, language, changeTrackingModel)
            && await permissionsPage.ConfirmApplyAsync(window);
        window.AfterIncompleteApplyAsync = () =>
        {
            permissionsPage.RefreshExplicit();
            return Task.CompletedTask;
        };
        return window;
    }

    private static Task<bool> ConfirmChangeTrackingResetAsync(
        Window owner,
        Localizer language,
        TablePropertiesChangeTrackingModel changeTrackingModel)
    {
        if (!changeTrackingModel.RequiresResetConfirmation)
            return Task.FromResult(true);

        var message = new TextBlock
        {
            Name = "TablePropertiesChangeTrackingResetMessage",
            TextWrapping = TextWrapping.Wrap
        };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "TablePropertiesChangeTrackingResetMessage"));

        var dialog = LoginDialog.CreatePicker(
            language,
            "TablePropertiesChangeTrackingResetTitle",
            message,
            "TablePropertiesChangeTrackingResetYes",
            "TablePropertiesChangeTrackingResetNo",
            "TablePropertiesConfirmChangeTrackingReset",
            out var yes);
        yes.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(owner);
    }


}

/// <summary>General page content for the Table Properties task dialog (DLG-006 §4, §5).</summary>
internal sealed class TablePropertiesGeneralPage : Grid
{
    private readonly Localizer _language;
    private readonly TablePropertiesGeneralModel _model;
    private readonly PropertyGrid _grid;

    public TablePropertiesGeneralPage(
        Localizer language,
        TablePropertiesGeneralModel model,
        SettingsStore? settings = null)
    {
        _language = language;
        _model = model;
        Name = "TablePropertiesGeneralPage";

        _grid = new PropertyGrid(language, settings, settingsScope: "tablePropertiesGeneral")
        {
            Name = "TablePropertiesGeneralGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesPageGeneral"));
        Children.Add(_grid);
    }

    public IReadOnlyList<PropertyGridEntry> Entries { get; private set; } = [];

    public void SetProperties(TableGeneralProperties properties)
    {
        _model.Load(properties);
        var entries = TablePropertiesModel.BuildGeneralEntries(properties, key => _language[key]);
        foreach (var entry in entries)
        {
            if (string.Equals(entry.Id, "LockEscalation", StringComparison.Ordinal))
            {
                entry.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(PropertyGridEntry.Value))
                        _model.LockEscalation = entry.Value;
                };
            }
        }

        Entries = entries;
        _grid.SetProperties(Entries);
    }
}

/// <summary>Storage page content for the Table Properties task dialog (DLG-006 §4).</summary>
internal sealed class TablePropertiesStoragePage : Grid
{
    private readonly Localizer _language;
    private readonly PropertyGrid _grid;

    public TablePropertiesStoragePage(Localizer language, SettingsStore? settings = null)
    {
        _language = language;
        Name = "TablePropertiesStoragePage";

        _grid = new PropertyGrid(language, settings, settingsScope: "tablePropertiesStorage")
        {
            Name = "TablePropertiesStorageGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesPageStorage"));
        Children.Add(_grid);
    }

    public IReadOnlyList<PropertyGridEntry> Entries { get; private set; } = [];

    public void SetProperties(TableStorageProperties properties)
    {
        Entries = TablePropertiesModel.BuildStorageEntries(properties, key => _language[key]);
        _grid.SetProperties(Entries);
    }
}

/// <summary>Change Tracking page content for the Table Properties task dialog (DLG-006 §4, §5).</summary>
internal sealed class TablePropertiesChangeTrackingPage : Grid
{
    private readonly Localizer _language;
    private readonly TablePropertiesChangeTrackingModel _model;
    private readonly PropertyGrid _grid;

    public TablePropertiesChangeTrackingPage(
        Localizer language,
        TablePropertiesChangeTrackingModel model,
        SettingsStore? settings = null)
    {
        _language = language;
        _model = model;
        Name = "TablePropertiesChangeTrackingPage";

        _grid = new PropertyGrid(language, settings, settingsScope: "tablePropertiesChangeTracking")
        {
            Name = "TablePropertiesChangeTrackingGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesPageChangeTracking"));
        Children.Add(_grid);
    }

    public IReadOnlyList<PropertyGridEntry> Entries { get; private set; } = [];

    public TablePropertiesChangeTrackingModel Model => _model;

    public void SetProperties(TableChangeTrackingProperties properties)
    {
        _model.Load(properties);
        RefreshGrid();
    }

    private void RefreshGrid()
    {
        var entries = TablePropertiesModel.BuildChangeTrackingEntries(_model, key => _language[key]);
        foreach (var entry in entries)
        {
            if (string.Equals(entry.Id, "ChangeTracking", StringComparison.Ordinal))
            {
                entry.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(PropertyGridEntry.Value))
                    {
                        var enabled = string.Equals(entry.Value, "True", StringComparison.OrdinalIgnoreCase);
                        if (_model.IsEnabled != enabled)
                        {
                            _model.IsEnabled = enabled;
                            RefreshGrid();
                        }
                    }
                };
            }
            else if (string.Equals(entry.Id, "TrackColumnsUpdated", StringComparison.Ordinal))
            {
                entry.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(PropertyGridEntry.Value))
                    {
                        _model.TrackColumnsUpdated = string.Equals(entry.Value, "True", StringComparison.OrdinalIgnoreCase);
                    }
                };
            }
        }

        Entries = entries;
        _grid.SetProperties(Entries);
    }
}

/// <summary>Extended Properties page content for the Table Properties task dialog (DLG-006 §4, §5).</summary>
internal sealed class TablePropertiesExtendedPropertiesPage : Grid
{
    private readonly Localizer _language;
    private readonly TablePropertiesExtendedPropertiesModel _model;
    private readonly TextBox _databaseBox;
    private readonly TextBox _tableBox;
    private readonly ListBox _list;
    private readonly Button _deleteButton;
    private TableExtendedPropertiesValidationError? _lastValidationError;

    public TablePropertiesExtendedPropertiesPage(
        Localizer language,
        TablePropertiesExtendedPropertiesModel model)
    {
        _language = language;
        _model = model;
        Name = "TablePropertiesExtendedPropertiesPage";
        RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto");
        RowSpacing = 8;

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*"),
            ColumnSpacing = 8
        };

        var dbLabel = MakeLabel("TablePropertiesExtendedDatabaseLabel");
        _databaseBox = new TextBox
        {
            Name = "TablePropertiesExtendedDatabase",
            IsReadOnly = true
        };
        _databaseBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesExtendedDatabaseLabel"));

        var tableLabel = MakeLabel("TablePropertiesExtendedTableLabel");
        _tableBox = new TextBox
        {
            Name = "TablePropertiesExtendedTable",
            IsReadOnly = true
        };
        _tableBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesExtendedTableLabel"));

        AddToGrid(header, dbLabel, 0, 0);
        AddToGrid(header, _databaseBox, 0, 1);
        AddToGrid(header, tableLabel, 0, 2);
        AddToGrid(header, _tableBox, 0, 3);
        AddRow(this, header, 0);

        var caption = MakeLabel("TablePropertiesExtendedPropertiesLabel");
        caption.FontWeight = FontWeight.SemiBold;
        AddRow(this, caption, 1);

        var headerBar = BuildHeaderRow();
        _list = new ListBox
        {
            Name = "TablePropertiesExtendedPropertiesList",
            SelectionMode = SelectionMode.Single,
            ItemsSource = model.Rows,
            ItemTemplate = new FuncDataTemplate<TableExtendedPropertyRow>((row, _) => BuildRowControl(row))
        };
        _list.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        _list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesPageExtendedProperties"));
        _list.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(TemplatedControl.PaddingProperty, new Thickness(0)),
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
            }
        });
        _list.SelectionChanged += (_, _) =>
        {
            _model.SelectedRow = _list.SelectedItem as TableExtendedPropertyRow;
        };
        _list.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Delete && args.Source is not TextBox && _model.CanDeleteSelected)
            {
                _model.DeleteSelected();
                args.Handled = true;
            }
        };

        var gridHost = new Grid
        {
            Name = "TablePropertiesExtendedPropertiesGrid",
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        AddRow(gridHost, headerBar, 0);
        AddRow(gridHost, _list, 1);

        var gridBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Child = gridHost
        };
        gridBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        AddRow(this, gridBorder, 2);

        _deleteButton = new Button
        {
            Name = "TablePropertiesExtendedDelete",
            HorizontalAlignment = HorizontalAlignment.Right,
            MinWidth = 80,
            IsEnabled = false
        };
        _deleteButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "TablePropertiesExtendedDelete"));
        _deleteButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesExtendedDelete"));
        _deleteButton.Click += (_, _) => _model.DeleteSelected();
        AddRow(this, _deleteButton, 3);

        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(TablePropertiesExtendedPropertiesModel.CanDeleteSelected))
                _deleteButton.IsEnabled = _model.CanDeleteSelected;
            else if (args.PropertyName == nameof(TablePropertiesExtendedPropertiesModel.SelectedRow) &&
                     !ReferenceEquals(_list.SelectedItem, _model.SelectedRow))
                _list.SelectedItem = _model.SelectedRow;
        };
    }

    public TablePropertiesExtendedPropertiesModel Model => _model;

    public void SetProperties(TableExtendedPropertiesData data)
    {
        _model.Load(data);
        _databaseBox.Text = data.Database;
        _tableBox.Text = data.TableName;
        _list.SelectedItem = _model.SelectedRow;
        _deleteButton.IsEnabled = _model.CanDeleteSelected;
    }

    public string? Validate() =>
        ShowValidationError(_model.Validate(key => _language[key], checkDuplicates: false));

    public string? ShowValidationError(TableExtendedPropertiesValidationError? error)
    {
        _lastValidationError = error;
        return error?.Message;
    }

    public void FocusInvalid()
    {
        if (_lastValidationError is null)
            return;

        var error = _lastValidationError;
        _model.SelectedRow = error.Row;
        _list.SelectedItem = error.Row;
        _list.ScrollIntoView(error.Row);

        if (TryFocusRowField(error.Row, error.Field))
            return;

        (TopLevel.GetTopLevel(this) as Layoutable ?? this).UpdateLayout();
        if (TryFocusRowField(error.Row, error.Field))
            return;

        Dispatcher.UIThread.Post(() =>
        {
            _list.ScrollIntoView(error.Row);
            (TopLevel.GetTopLevel(this) as Layoutable ?? this).UpdateLayout();
            if (!TryFocusRowField(error.Row, error.Field))
                _list.Focus();
        }, DispatcherPriority.Loaded);
    }

    private bool TryFocusRowField(TableExtendedPropertyRow row, TableExtendedPropertyField field)
    {
        var index = _model.Rows.IndexOf(row);
        if (index < 0)
            return false;

        var container = _list.ContainerFromIndex(index);
        if (container is null)
            return false;

        var targetName = field == TableExtendedPropertyField.Value
            ? "ExtendedPropertyValue"
            : "ExtendedPropertyName";
        var editor = container.GetVisualDescendants()
            .OfType<TextBox>()
            .FirstOrDefault(tb => string.Equals(tb.Name, targetName, StringComparison.Ordinal));
        if (editor is null || !editor.IsEffectivelyVisible || !editor.IsEffectivelyEnabled)
            return false;

        editor.Focus();
        editor.SelectAll();
        return editor.IsFocused;
    }

    private Border BuildHeaderRow()
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("2*,3*"),
            ColumnSpacing = 4,
            Margin = new Thickness(6, 4)
        };
        var nameHeader = MakeLabel("TablePropertiesExtendedNameColumn");
        nameHeader.FontWeight = FontWeight.SemiBold;
        var valueHeader = MakeLabel("TablePropertiesExtendedValueColumn");
        valueHeader.FontWeight = FontWeight.SemiBold;

        AddToGrid(row, nameHeader, 0, 0);
        AddToGrid(row, valueHeader, 0, 1);

        var border = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = row
        };
        border.Bind(Border.BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return border;
    }

    private Control BuildRowControl(TableExtendedPropertyRow? row)
    {
        if (row is null)
            return new Grid();

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("2*,3*"),
            ColumnSpacing = 4,
            Margin = new Thickness(4, 2)
        };

        var nameBox = new TextBox
        {
            Name = "ExtendedPropertyName",
            Text = row.Name,
            MaxLength = TablePropertiesExtendedPropertiesModel.MaxNameLength,
            IsReadOnly = row.IsExisting || _model.IsReadOnly,
            PlaceholderText = row.IsPlaceholder ? "*" : null
        };
        nameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "TablePropertiesExtendedNameColumn"));
        nameBox.GotFocus += (_, _) => SelectRow(row);
        nameBox.TextChanged += (_, _) =>
        {
            if (nameBox.IsReadOnly)
                return;
            var text = nameBox.Text ?? string.Empty;
            if (!string.Equals(row.Name, text, StringComparison.Ordinal))
                row.Name = text;
        };

        var valueBox = new TextBox
        {
            Name = "ExtendedPropertyValue",
            Text = row.Value,
            IsReadOnly = _model.IsReadOnly
        };
        valueBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "TablePropertiesExtendedValueColumn"));
        valueBox.GotFocus += (_, _) => SelectRow(row);
        valueBox.TextChanged += (_, _) =>
        {
            if (valueBox.IsReadOnly)
                return;
            var text = valueBox.Text ?? string.Empty;
            if (!string.Equals(row.Value, text, StringComparison.Ordinal))
                row.Value = text;
        };

        row.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(TableExtendedPropertyRow.Name) &&
                !string.Equals(nameBox.Text, row.Name, StringComparison.Ordinal))
                nameBox.Text = row.Name;
            else if (args.PropertyName == nameof(TableExtendedPropertyRow.Value) &&
                     !string.Equals(valueBox.Text, row.Value, StringComparison.Ordinal))
                valueBox.Text = row.Value;
            else if (args.PropertyName == nameof(TableExtendedPropertyRow.IsPlaceholder))
                nameBox.PlaceholderText = row.IsPlaceholder ? "*" : null;
            else if (args.PropertyName == nameof(TableExtendedPropertyRow.IsExisting))
                nameBox.IsReadOnly = row.IsExisting || _model.IsReadOnly;
        };

        AddToGrid(grid, nameBox, 0, 0);
        AddToGrid(grid, valueBox, 0, 1);
        return grid;
    }

    private void SelectRow(TableExtendedPropertyRow row)
    {
        _list.SelectedItem = row;
        _model.SelectedRow = row;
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
