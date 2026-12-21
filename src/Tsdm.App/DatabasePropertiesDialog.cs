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

/// <summary>Builds the Database Properties task dialog (DLG-004) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class DatabasePropertiesDialog
{
    private static readonly Uri GeneralHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-general-page");

    private static readonly Uri FilesHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-files-page");

    private static readonly Uri FilegroupsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-filegroups-page");

    private static readonly Uri OptionsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-options-page");

    private static readonly Uri ChangeTrackingHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-changetracking-page");

    private static readonly Uri PermissionsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-general-page");

    private static readonly Uri ExtendedPropertiesHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-general-page");

    private static readonly Uri QueryStoreHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-query-store-page");

    public static TaskDialogWindow<IDatabasePropertiesSession> Create(
        Localizer language,
        string server,
        string login,
        string databaseName,
        Func<CancellationToken, Task<TaskDialogSession<IDatabasePropertiesSession>>> openSession,
        SettingsStore? settings = null,
        Action? onApplied = null,
        Action? showServerPermissions = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(openSession);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        var permissions = new ObjectPermissionsModel();
        var permissionsPage = new ObjectPermissionsPage<IDatabasePropertiesSession>(language, permissions,
            ObjectPermissionKind.Database, language.Format("ObjectPermissionDatabaseScope", server, databaseName),
            showServerPermissions);
        var generalPage = new DatabasePropertiesGeneralPage(language, settings);
        var filesModel = new DatabasePropertiesFilesModel();
        var filesPage = new DatabasePropertiesFilesPage(language, filesModel);
        var filegroupsModel = new DatabasePropertiesFilegroupsModel();
        var filegroupsPage = new DatabasePropertiesFilegroupsPage(language, filegroupsModel);
        var optionsModel = new DatabasePropertiesOptionsModel(key => language[key]);
        var optionsPage = new DatabasePropertiesOptionsPage(language, optionsModel, settings);
        var extendedPropertiesModel = new DatabasePropertiesExtendedPropertiesModel();
        var extendedPropertiesPage = new DatabasePropertiesExtendedPropertiesPage(language, extendedPropertiesModel);
        var queryStoreModel = new DatabasePropertiesQueryStoreModel(key => language[key]);
        var queryStorePage = new DatabasePropertiesQueryStorePage(language, queryStoreModel, settings);

        filegroupsModel.FilegroupNamesChanged += (_, _) =>
        {
            if (filesModel.IsLoaded)
                filesModel.UpdateFilegroups(filegroupsModel.GetRowsFilegroupNames());
        };

        var changeTrackingPlaceholder = CreatePlaceholderPage(language, "DatabasePropertiesChangeTrackingPlaceholder");

        var workflow = new TaskDialogWorkflow<IDatabasePropertiesSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                var batches = BuildBatches();
                progress.Report(10);
                if (batches.Count > 0)
                    await session.ApplyBatchesAsync(batches, cancellationToken);
                await permissions.ApplyAsync(session, cancellationToken);
                progress.Report(100);
            },
            hasChanges: () =>
                filesModel.HasChanges ||
                filegroupsModel.HasChanges ||
                optionsModel.HasChanges ||
                extendedPropertiesModel.HasChanges || queryStoreModel.HasChanges || permissions.HasChanges,
            refresh: onApplied,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(ObjectPermissionsPage<IDatabasePropertiesSession>.CombineScript(
                    DatabasePropertiesModel.FormatScript(BuildBatches()), permissions.BuildScript(language["LoginPermissionCascadeWarning"])));
            });

        // DLG-004 §7.2: owner → filegroup adds → file adds/modifications → filegroup modifications →
        // file removes → filegroup removes → options/collation/scoped configurations → extended properties →
        // Query Store options.
        IReadOnlyList<string> BuildBatches() =>
            DatabasePropertiesModel.BuildAllBatches(filesModel, filegroupsModel, optionsModel, extendedPropertiesModel, queryStoreModel);

        var pages = new TaskDialogPage<IDatabasePropertiesSession>[]
        {
            new(
                Title: language["DatabasePropertiesPageGeneral"],
                Content: generalPage,
                Load: async (session, cancellationToken) =>
                {
                    var general = await session.LoadGeneralAsync(cancellationToken);
                    generalPage.SetProperties(general);
                    filesModel.IsOffline = general.IsOffline;
                    filesPage.SetOffline(general.IsOffline);
                    filegroupsModel.IsOffline = general.IsOffline;
                    filegroupsPage.SetOffline(general.IsOffline);
                    optionsModel.IsOffline = general.IsOffline;
                    optionsPage.SetOffline(general.IsOffline);
                    extendedPropertiesModel.IsOffline = general.IsOffline;
                    extendedPropertiesPage.SetOffline(general.IsOffline);
                    queryStoreModel.IsOffline = general.IsOffline;
                    queryStorePage.SetOffline(general.IsOffline);
                    if (general.IsOffline)
                        changeTrackingPlaceholder.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabasePropertiesOfflineMessage"));
                },
                HelpUri: GeneralHelpUri),
            new(
                Title: language["DatabasePropertiesPageFiles"],
                Content: filesPage,
                Load: async (session, cancellationToken) =>
                {
                    if (filesModel.IsOffline)
                    {
                        filesPage.SetOffline(true);
                        return;
                    }

                    var snapshot = await session.LoadFilesAsync(cancellationToken);
                    filesModel.Load(snapshot);
                    if (filegroupsModel.IsLoaded)
                        filesModel.UpdateFilegroups(filegroupsModel.GetRowsFilegroupNames());
                    filesPage.SetOffline(false);
                },
                Validate: () => filesPage.Validate(),
                FocusInvalid: () => filesPage.FocusInvalidControl(),
                HelpUri: FilesHelpUri),
            new(
                Title: language["DatabasePropertiesPageFilegroups"],
                Content: filegroupsPage,
                Load: async (session, cancellationToken) =>
                {
                    if (filegroupsModel.IsOffline)
                    {
                        filegroupsPage.SetOffline(true);
                        return;
                    }

                    filegroupsModel.Load(await session.LoadFilegroupsAsync(cancellationToken));
                    filegroupsPage.SetOffline(false);
                },
                Validate: () => filegroupsPage.Validate(),
                FocusInvalid: () => filegroupsPage.FocusInvalidControl(),
                HelpUri: FilegroupsHelpUri),
            new(
                Title: language["DatabasePropertiesPageOptions"],
                Content: optionsPage,
                Load: async (session, cancellationToken) =>
                {
                    if (optionsModel.IsOffline)
                    {
                        optionsPage.SetOffline(true);
                        return;
                    }

                    optionsModel.Load(await session.LoadOptionsAsync(cancellationToken));
                    optionsPage.SetOffline(false);
                },
                Validate: () => optionsPage.Validate(),
                HelpUri: OptionsHelpUri),
            new(
                Title: language["DatabasePropertiesPageChangeTracking"],
                Content: changeTrackingPlaceholder,
                HelpUri: ChangeTrackingHelpUri),
            new(
                Title: language["DatabasePropertiesPagePermissions"],
                Content: permissionsPage,
                Load: (session, cancellationToken) =>
                {
                    if (!optionsModel.IsOffline)
                        return permissionsPage.LoadAsync(session, cancellationToken);
                    permissionsPage.ShowOffline();
                    return Task.CompletedTask;
                },
                HelpUri: PermissionsHelpUri,
                LoadOnAccept: false,
                SetCanAlter: permissionsPage.SetCanAlter),
            new(
                Title: language["DatabasePropertiesPageExtendedProperties"],
                Content: extendedPropertiesPage,
                Load: async (session, cancellationToken) =>
                {
                    if (extendedPropertiesModel.IsOffline)
                    {
                        extendedPropertiesPage.SetOffline(true);
                        return;
                    }

                    extendedPropertiesModel.Load(await session.LoadExtendedPropertiesAsync(cancellationToken));
                    extendedPropertiesPage.SetOffline(false);
                },
                Validate: () => extendedPropertiesPage.Validate(),
                FocusInvalid: () => extendedPropertiesPage.FocusInvalidControl(),
                HelpUri: ExtendedPropertiesHelpUri),
            new(
                Title: language["DatabasePropertiesPageQueryStore"],
                Content: queryStorePage,
                Load: async (session, cancellationToken) =>
                {
                    if (queryStoreModel.IsOffline)
                    {
                        queryStorePage.SetOffline(true);
                        return;
                    }

                    queryStoreModel.Load(await session.LoadQueryStoreAsync(cancellationToken));
                    queryStorePage.SetOffline(false);
                },
                Validate: () => queryStorePage.Validate(),
                HelpUri: QueryStoreHelpUri)
        };

        var window = new TaskDialogWindow<IDatabasePropertiesSession>(
            title: language.Format("DatabasePropertiesTitleFormat", databaseName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
        permissionsPage.RunPageAction = window.RunPageActionAsync;
        // P2-015 §6, §9: Purge Query Data asks first, then clears the store at once; the page keeps its other edits.
        queryStorePage.PurgeAsync = async () =>
        {
            if (!queryStoreModel.CanPurge || !await ConfirmPurgeAsync(window, language, databaseName))
                return;
            var purge = queryStoreModel.BuildPurgeBatch();
            await window.RunPageActionAsync(async (session, cancellationToken) =>
            {
                await session.ApplyBatchesAsync([purge], cancellationToken);
                queryStoreModel.UpdateUsage(await session.LoadQueryStoreAsync(cancellationToken));
            });
        };
        window.ConfirmApplyAsync = () => permissionsPage.ConfirmApplyAsync(window);
        window.AfterIncompleteApplyAsync = () =>
        {
            permissionsPage.RefreshExplicit();
            return Task.CompletedTask;
        };
        return window;
    }

    /// <summary>Asks before Purge Query Data; replaceable in tests.</summary>
    internal static Func<Window, Localizer, string, Task<bool>> ConfirmPurgeAsync { get; set; } = (owner, language, databaseName) =>
    {
        var message = new TextBlock
        {
            Name = "DatabaseQueryStorePurgeMessage",
            Text = language.Format("DatabaseQueryStorePurgeConfirm", databaseName),
            TextWrapping = TextWrapping.Wrap
        };
        var dialog = LoginDialog.CreatePicker(language, "DatabaseQueryStorePurge", message, "ConnectionTrustYes",
            "ConnectionTrustNo", "DatabaseQueryStorePurgeYes", out var accept);
        AutomationProperties.SetName(dialog, language["DatabaseQueryStorePurge"]);
        accept.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(owner);
    };

    private static TextBlock CreatePlaceholderPage(Localizer language, string resourceKey)
    {
        var text = new TextBlock
        {
            Name = resourceKey,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4)
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        return text;
    }
}

/// <summary>General page content for the Database Properties task dialog (DLG-004 §4).</summary>
internal sealed class DatabasePropertiesGeneralPage : Grid
{
    private readonly Localizer _language;
    private readonly PropertyGrid _grid;

    public DatabasePropertiesGeneralPage(Localizer language, SettingsStore? settings = null)
    {
        _language = language;
        Name = "DatabasePropertiesGeneralPage";

        _grid = new PropertyGrid(language, settings, settingsScope: "databasePropertiesGeneral")
        {
            Name = "DatabasePropertiesGeneralGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabasePropertiesPageGeneral"));
        Children.Add(_grid);
    }

    public IReadOnlyList<PropertyGridEntry> Entries { get; private set; } = [];

    public void SetProperties(DatabaseGeneralProperties properties)
    {
        Entries = DatabasePropertiesModel.BuildGeneralEntries(properties, key => _language[key]);
        _grid.SetProperties(Entries);
    }
}

/// <summary>Files page content for the Database Properties task dialog (DLG-004 §4, §5, §7, §8).</summary>
internal sealed class DatabasePropertiesFilesPage : Grid
{
    private const double LogicalNameWidth = 130;
    private const double FileTypeWidth = 115;
    private const double FilegroupWidth = 120;
    private const double SizeWidth = 110;
    private const double AutogrowthWidth = 175;
    private const double PathWidth = 190;
    private const double FileNameWidth = 140;

    private static readonly DatabaseFileType[] FileTypeChoices =
    [
        DatabaseFileType.Data,
        DatabaseFileType.Log,
        DatabaseFileType.FilestreamData
    ];

    private readonly Localizer _language;
    private readonly DatabasePropertiesFilesModel _model;
    private readonly Grid _editorRoot;
    private readonly TextBlock _offlineMessage;
    private readonly TextBox _nameBox;
    private readonly TextBox _ownerBox;
    private readonly ListBox _filesList;
    private readonly Button _addButton;
    private readonly Button _removeButton;
    private DatabasePropertiesValidationError? _lastValidationError;

    public DatabasePropertiesFilesPage(Localizer language, DatabasePropertiesFilesModel model)
    {
        _language = language;
        _model = model;
        Name = "DatabasePropertiesFilesPage";

        _offlineMessage = new TextBlock
        {
            Name = "DatabasePropertiesOfflineMessage",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4),
            IsVisible = false
        };
        _offlineMessage.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabasePropertiesOfflineMessage"));

        _editorRoot = new Grid
        {
            Name = "DatabasePropertiesFilesEditor",
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
            RowSpacing = 8
        };

        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
            ColumnSpacing = 10,
            RowSpacing = 8
        };

        var nameLabel = MakeLabel("NewDatabaseNameLabel");
        _nameBox = new TextBox
        {
            Name = "DatabasePropertiesFilesName",
            IsReadOnly = true,
            Text = model.DatabaseName
        };
        _nameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseNameLabel"));

        var ownerLabel = MakeLabel("NewDatabaseOwnerLabel");
        _ownerBox = new TextBox
        {
            Name = "DatabasePropertiesFilesOwner",
            Text = model.Owner
        };
        _ownerBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseOwnerLabel"));
        var syncingOwner = false;
        _ownerBox.TextChanged += (_, _) =>
        {
            if (syncingOwner)
                return;
            _model.Owner = _ownerBox.Text ?? string.Empty;
        };

        var fullTextCheck = new CheckBox
        {
            Name = "DatabasePropertiesFilesFullText",
            IsChecked = model.UseFullTextIndexing,
            IsEnabled = false
        };
        fullTextCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewDatabaseUseFullText"));
        fullTextCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseUseFullText"));

        AddToGrid(fields, nameLabel, 0, 0);
        AddToGrid(fields, _nameBox, 0, 1);
        AddToGrid(fields, ownerLabel, 1, 0);
        AddToGrid(fields, _ownerBox, 1, 1);
        Grid.SetRow(fullTextCheck, 2);
        Grid.SetColumnSpan(fullTextCheck, 2);
        fields.Children.Add(fullTextCheck);

        AddRow(_editorRoot, fields, 0);

        var filesCaption = MakeLabel("NewDatabaseFilesLabel");
        filesCaption.FontWeight = FontWeight.SemiBold;
        AddRow(_editorRoot, filesCaption, 1);

        var headerBar = BuildHeaderRow();
        _filesList = new ListBox
        {
            Name = "DatabasePropertiesFilesList",
            SelectionMode = SelectionMode.Single,
            ItemsSource = model.Files,
            ItemTemplate = new FuncDataTemplate<DatabasePropertiesFileRow>((row, _) => BuildFileRowControl(row))
        };
        _filesList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseFilesLabel"));
        _filesList.SelectionChanged += (_, _) =>
        {
            _model.SelectedFile = _filesList.SelectedItem as DatabasePropertiesFileRow;
        };
        // DLG-004 §8: Del on a new (unsaved) row removes it.
        _filesList.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Delete &&
                args.Source is not TextBox &&
                _model.SelectedFile is { IsExisting: false, CanRemove: true })
            {
                _model.RemoveSelectedFile();
                args.Handled = true;
            }
        };

        var tableGrid = new Grid
        {
            Name = "DatabasePropertiesFilesGrid",
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        AddRow(tableGrid, headerBar, 0);
        AddRow(tableGrid, _filesList, 1);

        var tableScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = tableGrid
        };

        var tableBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Child = tableScroll
        };
        tableBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        AddRow(_editorRoot, tableBorder, 2);

        _addButton = new Button
        {
            Name = "DatabasePropertiesAddFile",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _addButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewDatabaseAdd"));
        _addButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseAdd"));
        _addButton.Click += (_, _) =>
        {
            var added = _model.AddFile();
            _filesList.SelectedItem = added;
        };

        _removeButton = new Button
        {
            Name = "DatabasePropertiesRemoveFile",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsEnabled = model.CanRemoveSelectedFile
        };
        _removeButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewDatabaseRemove"));
        _removeButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseRemove"));
        _removeButton.Click += (_, _) => _model.RemoveSelectedFile();

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _addButton, _removeButton }
        };
        AddRow(_editorRoot, buttonRow, 3);

        Children.Add(_editorRoot);
        Children.Add(_offlineMessage);

        _model.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabasePropertiesFilesModel.DatabaseName):
                    _nameBox.Text = _model.DatabaseName;
                    break;
                case nameof(DatabasePropertiesFilesModel.Owner):
                    if (!string.Equals(_ownerBox.Text, _model.Owner, StringComparison.Ordinal))
                    {
                        syncingOwner = true;
                        _ownerBox.Text = _model.Owner;
                        syncingOwner = false;
                    }
                    break;
                case nameof(DatabasePropertiesFilesModel.IsOwnerReadOnly):
                    _ownerBox.IsEnabled = !_model.IsOwnerReadOnly;
                    break;
                case nameof(DatabasePropertiesFilesModel.SelectedFile):
                case nameof(DatabasePropertiesFilesModel.CanRemoveSelectedFile):
                    _filesList.SelectedItem = _model.SelectedFile;
                    _removeButton.IsEnabled = _model.CanRemoveSelectedFile;
                    break;
            }
        };
    }

    public DatabasePropertiesFilesModel Model => _model;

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
            DatabasePropertiesValidationErrorKind.EmptyOwner => _language["DatabasePropertiesValidationEmptyOwner"],
            DatabasePropertiesValidationErrorKind.EmptyLogicalName => _language["NewDatabaseValidationEmptyLogicalName"],
            DatabasePropertiesValidationErrorKind.DuplicateLogicalName => _language.Format(
                "NewDatabaseValidationDuplicateLogicalName", _lastValidationError.Detail ?? string.Empty),
            DatabasePropertiesValidationErrorKind.SizeSmallerThanCurrent => _language.Format(
                "DatabasePropertiesValidationUseShrink", _lastValidationError.MinSizeMb ?? 1),
            DatabasePropertiesValidationErrorKind.InvalidSize => _language.Format(
                "NewDatabaseValidationInitialSize", _lastValidationError.MinSizeMb ?? 1),
            DatabasePropertiesValidationErrorKind.EmptyPath => _language["NewDatabaseValidationEmptyPath"],
            _ => _language["NewDatabaseValidationEmptyLogicalName"]
        };
    }

    public void FocusInvalidControl()
    {
        if (_lastValidationError is { Kind: DatabasePropertiesValidationErrorKind.EmptyOwner })
        {
            _ownerBox.Focus();
            return;
        }

        if (_lastValidationError is { RowIndex: { } rowIndex } && rowIndex >= 0 && rowIndex < _model.Files.Count)
        {
            _model.SelectedFile = _model.Files[rowIndex];
            _filesList.Focus();
        }
    }

    private Border BuildHeaderRow()
    {
        var grid = CreateColumnsGrid();
        grid.Margin = new Thickness(12, 4);

        AddHeaderCell(grid, 0, "NewDatabaseColLogicalName");
        AddHeaderCell(grid, 1, "NewDatabaseColFileType");
        AddHeaderCell(grid, 2, "NewDatabaseColFilegroup");
        AddHeaderCell(grid, 3, "DatabasePropertiesColSize");
        AddHeaderCell(grid, 4, "NewDatabaseColAutogrowth");
        AddHeaderCell(grid, 5, "NewDatabaseColPath");
        AddHeaderCell(grid, 6, "NewDatabaseColFileName");

        var header = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid
        };
        header.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        header.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return header;
    }

    private Control BuildFileRowControl(DatabasePropertiesFileRow? row)
    {
        if (row is null)
            return new Panel();

        var grid = CreateColumnsGrid();

        // 0: Logical Name
        var logicalBox = new TextBox
        {
            Name = "FileLogicalName",
            Text = row.LogicalName,
            MinWidth = 0
        };
        logicalBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColLogicalName"));
        var syncingLogical = false;
        logicalBox.TextChanged += (_, _) =>
        {
            if (syncingLogical)
                return;
            row.LogicalName = logicalBox.Text ?? string.Empty;
        };
        logicalBox.GotFocus += (_, _) => _model.SelectedFile = row;

        // 1: File Type
        var fileTypeCombo = new ComboBox
        {
            Name = "FileType",
            ItemsSource = FileTypeChoices,
            SelectedItem = row.FileType,
            IsEnabled = row.CanEditFileType,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = new FuncDataTemplate<DatabaseFileType>((kind, _) =>
                new TextBlock { Text = FormatFileType(kind) })
        };
        fileTypeCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColFileType"));
        fileTypeCombo.SelectionChanged += (_, _) =>
        {
            if (row.CanEditFileType && fileTypeCombo.SelectedItem is DatabaseFileType selected)
                row.FileType = selected;
        };
        fileTypeCombo.GotFocus += (_, _) => _model.SelectedFile = row;

        // 2: Filegroup
        var filegroupCombo = new ComboBox
        {
            Name = "Filegroup",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsEnabled = row.CanEditFilegroup
        };
        filegroupCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColFilegroup"));
        void UpdateFilegroupControl()
        {
            filegroupCombo.IsEnabled = row.CanEditFilegroup;
            if (row.FileType != DatabaseFileType.Log)
            {
                var groups = _model.Filegroups;
                filegroupCombo.ItemsSource = groups;
                filegroupCombo.SelectedItem = row.Filegroup ?? (groups.Count > 0 ? groups[0] : "PRIMARY");
            }
            else
            {
                var notApplicable = _language["NewDatabaseFilegroupNotApplicable"];
                filegroupCombo.ItemsSource = new[] { notApplicable };
                filegroupCombo.SelectedItem = notApplicable;
            }
        }
        UpdateFilegroupControl();
        System.ComponentModel.PropertyChangedEventHandler filegroupsChanged = (_, args) =>
        {
            if (args.PropertyName == nameof(DatabasePropertiesFilesModel.Filegroups))
                UpdateFilegroupControl();
        };
        _model.PropertyChanged += filegroupsChanged;
        filegroupCombo.DetachedFromVisualTree += (_, _) => _model.PropertyChanged -= filegroupsChanged;
        filegroupCombo.SelectionChanged += (_, _) =>
        {
            if (row.CanEditFilegroup && filegroupCombo.SelectedItem is string fg)
                row.Filegroup = fg;
        };
        filegroupCombo.GotFocus += (_, _) => _model.SelectedFile = row;

        // 3: Size (MB)
        var sizeBox = new NumericUpDown
        {
            Name = "FileSize",
            Minimum = 1,
            Maximum = 16_777_216,
            Increment = 1,
            FormatString = "0",
            ParsingNumberStyle = NumberStyles.Integer,
            Value = row.SizeMb,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        sizeBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DatabasePropertiesColSize"));
        sizeBox.ValueChanged += (_, _) =>
        {
            if (sizeBox.Value is { } value)
                row.SizeMb = (int)value;
        };
        sizeBox.GotFocus += (_, _) => _model.SelectedFile = row;

        // 4: Autogrowth / Maxsize
        var autogrowthText = new TextBlock
        {
            Name = "FileAutogrowth",
            Text = row.Autogrowth.FormatDisplay(key => _language[key]),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        // 5: Path
        var pathBox = new TextBox
        {
            Name = "FilePath",
            Text = row.Path,
            IsReadOnly = !row.CanEditPathAndFileName,
            MinWidth = 0
        };
        pathBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColPath"));
        var syncingPath = false;
        pathBox.TextChanged += (_, _) =>
        {
            if (syncingPath || !row.CanEditPathAndFileName)
                return;
            row.Path = pathBox.Text ?? string.Empty;
        };
        pathBox.GotFocus += (_, _) => _model.SelectedFile = row;

        // 6: File Name
        var fileNameBox = new TextBox
        {
            Name = "FileName",
            Text = row.FileName,
            PlaceholderText = row.IsExisting ? string.Empty : row.PlaceholderFileName,
            IsReadOnly = !row.CanEditPathAndFileName,
            MinWidth = 0
        };
        fileNameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColFileName"));
        fileNameBox.TextChanged += (_, _) =>
        {
            if (!row.CanEditPathAndFileName)
                return;
            row.FileName = fileNameBox.Text ?? string.Empty;
        };
        fileNameBox.GotFocus += (_, _) => _model.SelectedFile = row;

        row.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabasePropertiesFileRow.LogicalName):
                    if (!string.Equals(logicalBox.Text, row.LogicalName, StringComparison.Ordinal))
                    {
                        syncingLogical = true;
                        logicalBox.Text = row.LogicalName;
                        syncingLogical = false;
                    }
                    break;
                case nameof(DatabasePropertiesFileRow.PlaceholderFileName):
                    if (!row.IsExisting)
                        fileNameBox.PlaceholderText = row.PlaceholderFileName;
                    break;
                case nameof(DatabasePropertiesFileRow.CanEditFilegroup):
                case nameof(DatabasePropertiesFileRow.Filegroup):
                    UpdateFilegroupControl();
                    break;
                case nameof(DatabasePropertiesFileRow.Path):
                    if (!string.Equals(pathBox.Text, row.Path, StringComparison.Ordinal))
                    {
                        syncingPath = true;
                        pathBox.Text = row.Path;
                        syncingPath = false;
                    }
                    break;
                case nameof(DatabasePropertiesFileRow.Autogrowth):
                case nameof(DatabasePropertiesFileRow.AutogrowthDisplay):
                    autogrowthText.Text = row.Autogrowth.FormatDisplay(key => _language[key]);
                    break;
            }
        };

        AddToGrid(grid, logicalBox, 0, 0);
        AddToGrid(grid, fileTypeCombo, 0, 1);
        AddToGrid(grid, filegroupCombo, 0, 2);
        AddToGrid(grid, sizeBox, 0, 3);
        AddToGrid(grid, autogrowthText, 0, 4);
        AddToGrid(grid, pathBox, 0, 5);
        AddToGrid(grid, fileNameBox, 0, 6);

        return grid;
    }

    private string FormatFileType(DatabaseFileType fileType) => fileType switch
    {
        DatabaseFileType.Data => _language["NewDatabaseFileTypeData"],
        DatabaseFileType.Log => _language["NewDatabaseFileTypeLog"],
        DatabaseFileType.FilestreamData => _language["NewDatabaseFileTypeFilestream"],
        _ => fileType.ToString()
    };

    private static Grid CreateColumnsGrid() => new()
    {
        ColumnDefinitions = new ColumnDefinitions(
            $"{LogicalNameWidth},{FileTypeWidth},{FilegroupWidth},{SizeWidth},{AutogrowthWidth},{PathWidth},{FileNameWidth}"),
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

/// <summary>Options page content for the Database Properties task dialog (DLG-004 §4, §5, §7).</summary>
internal sealed class DatabasePropertiesOptionsPage : Grid
{
    private readonly Localizer _language;
    private readonly DatabasePropertiesOptionsModel _model;
    private readonly bool _isNewDatabase;
    private readonly Grid _editorRoot;
    private readonly TextBlock _offlineMessage;
    private readonly ComboBox _collation;
    private readonly ComboBox _recoveryModel;
    private readonly ComboBox _compatibilityLevel;
    private readonly ComboBox _containmentType;
    private readonly Border _collationWarning;
    private readonly Border _singleUserWarning;
    private readonly PropertyGrid _grid;
    private bool _syncing;

    public DatabasePropertiesOptionsPage(
        Localizer language,
        DatabasePropertiesOptionsModel model,
        SettingsStore? settings = null,
        bool isNewDatabase = false)
    {
        _language = language;
        _model = model;
        _isNewDatabase = isNewDatabase;
        Name = "DatabasePropertiesOptionsPage";

        _offlineMessage = new TextBlock
        {
            Name = "DatabasePropertiesOptionsOfflineMessage",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4),
            IsVisible = false
        };
        _offlineMessage.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabasePropertiesOfflineMessage"));

        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            ColumnSpacing = 10,
            RowSpacing = 8
        };

        // DLG-004 §5: collation list from fn_helpcollations() with type-ahead.
        _collation = new ComboBox { Name = "DatabaseOptionsCollation", IsTextSearchEnabled = true };
        _recoveryModel = ChoiceCombo("DatabaseOptionsRecoveryModel");
        _compatibilityLevel = ChoiceCombo("DatabaseOptionsCompatibilityLevel");
        _containmentType = ChoiceCombo("DatabaseOptionsContainmentType");
        AddField(fields, 0, "DatabaseOptionsCollationLabel", _collation);
        AddField(fields, 1, "DatabaseOptionsRecoveryModelLabel", _recoveryModel);
        AddField(fields, 2, "DatabaseOptionsCompatibilityLevelLabel", _compatibilityLevel);
        AddField(fields, 3, "DatabaseOptionsContainmentTypeLabel", _containmentType);

        _collation.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _collation.SelectedItem is string collation)
                _model.Collation = collation;
        };
        _recoveryModel.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _recoveryModel.SelectedValue is string recovery)
                _model.RecoveryModel = recovery;
        };
        _compatibilityLevel.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _compatibilityLevel.SelectedValue is string level &&
                int.TryParse(level, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                _model.CompatibilityLevel = parsed;
        };
        _containmentType.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _containmentType.SelectedValue is string containment)
                _model.ContainmentType = containment;
        };

        _collationWarning = Warning("DatabaseOptionsCollationWarning");
        _singleUserWarning = Warning("DatabaseOptionsSingleUserWarning");
        var warnings = new StackPanel { Spacing = 4, Children = { _collationWarning, _singleUserWarning } };

        var otherLabel = new TextBlock();
        otherLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabaseOptionsOtherOptionsLabel"));

        _grid = new PropertyGrid(
            language,
            settings,
            settingsScope: isNewDatabase ? "newDatabaseOptions" : "databasePropertiesOptions")
        {
            Name = "DatabasePropertiesOptionsGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabaseOptionsOtherOptionsLabel"));

        _editorRoot = new Grid
        {
            Name = "DatabasePropertiesOptionsEditor",
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
            RowSpacing = 8
        };
        AddRow(_editorRoot, fields, 0);
        AddRow(_editorRoot, warnings, 1);
        AddRow(_editorRoot, otherLabel, 2);
        AddRow(_editorRoot, _grid, 3);

        Children.Add(_editorRoot);
        Children.Add(_offlineMessage);

        _model.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabasePropertiesOptionsModel.Entries):
                    _grid.SetProperties(_model.Entries);
                    break;
                case nameof(DatabasePropertiesOptionsModel.CollationChanged):
                case nameof(DatabasePropertiesOptionsModel.SingleUserSelected):
                    UpdateWarnings();
                    break;
                case nameof(DatabasePropertiesOptionsModel.IsLoaded):
                case nameof(DatabasePropertiesOptionsModel.Collation):
                case nameof(DatabasePropertiesOptionsModel.RecoveryModel):
                case nameof(DatabasePropertiesOptionsModel.CompatibilityLevel):
                case nameof(DatabasePropertiesOptionsModel.ContainmentType):
                    SyncHeader();
                    break;
            }
        };
    }

    public DatabasePropertiesOptionsModel Model => _model;

    public void SetOffline(bool isOffline)
    {
        _editorRoot.IsVisible = !isOffline;
        _offlineMessage.IsVisible = isOffline;
    }

    public string? Validate()
    {
        if (_model.Validate() is not { } error)
            return null;

        var label = _language["DatabaseOptions" + error.OptionId];
        return _language.Format(
            error.AllowsPrimary ? "DatabaseOptionsValidationNumberOrPrimary" : "DatabaseOptionsValidationNumber",
            label, error.Minimum, error.Maximum);
    }

    private void SyncHeader()
    {
        _syncing = true;
        try
        {
            if (!ReferenceEquals(_collation.ItemsSource, _model.Collations))
                _collation.ItemsSource = _model.Collations;
            _collation.SelectedItem = _model.Collation;

            _recoveryModel.ItemsSource ??= _model.RecoveryModels;
            _recoveryModel.SelectedValue = _model.RecoveryModel;

            _compatibilityLevel.ItemsSource = _model.CompatibilityLevels;
            _compatibilityLevel.SelectedValue = _model.CompatibilityLevel.ToString(CultureInfo.InvariantCulture);

            _containmentType.ItemsSource ??= _model.ContainmentTypes;
            _containmentType.SelectedValue = _model.ContainmentType;
            _containmentType.IsEnabled = _model.CanEditContainment;
        }
        finally
        {
            _syncing = false;
        }
        UpdateWarnings();
    }

    private void UpdateWarnings()
    {
        _collationWarning.IsVisible = !_isNewDatabase && _model.CollationChanged;
        _singleUserWarning.IsVisible = !_isNewDatabase && _model.SingleUserSelected;
    }

    private static ComboBox ChoiceCombo(string name) => new()
    {
        Name = name,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        DisplayMemberBinding = new Avalonia.Data.Binding(nameof(PropertyChoice.Label)),
        SelectedValueBinding = new Avalonia.Data.Binding(nameof(PropertyChoice.Value))
    };

    private Border Warning(string resourceKey)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, resourceKey));
        var banner = new Border
        {
            Name = resourceKey,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 4),
            IsVisible = false,
            Child = text
        };
        banner.Bind(Border.BackgroundProperty, new DynamicResourceExtension("WarningBannerBackgroundBrush"));
        banner.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("WarningBannerBorderBrush"));
        return banner;
    }

    private void AddField(Grid grid, int row, string labelKey, ComboBox combo)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        combo.HorizontalAlignment = HorizontalAlignment.Stretch;
        combo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        Grid.SetRow(label, row);
        Grid.SetRow(combo, row);
        Grid.SetColumn(combo, 1);
        grid.Children.Add(label);
        grid.Children.Add(combo);
    }

    private static void AddRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }
}
