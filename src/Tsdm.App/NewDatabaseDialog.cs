using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Builds the New Database task dialog (DLG-005) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class NewDatabaseDialog
{
    private static readonly Uri CreateDatabaseHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/create-a-database");

    private static readonly Uri OptionsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-options-page");

    private static readonly Uri FilegroupsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/databases/database-properties-filegroups-page");

    public static TaskDialogWindow<INewDatabaseSession> Create(
        Localizer language,
        string server,
        string login,
        Func<CancellationToken, Task<TaskDialogSession<INewDatabaseSession>>> openSession,
        Action<string>? onCreated = null,
        SettingsStore? settings = null)
    {
        var model = new NewDatabaseModel();
        var optionsModel = new DatabasePropertiesOptionsModel(key => language[key]);
        var optionsPage = new DatabasePropertiesOptionsPage(language, optionsModel, settings, isNewDatabase: true);
        var filegroupsModel = new DatabasePropertiesFilegroupsModel();
        filegroupsModel.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroupsModel);
        var filegroupsPage = new DatabasePropertiesFilegroupsPage(language, filegroupsModel);
        var generalPage = new NewDatabaseGeneralPage(language, model, server)
        {
            CreateFilegroup = result =>
                filegroupsModel.AddFilegroup(result.Name, result.IsReadOnly, result.IsDefault)
        };

        var databaseCreated = false;
        Exception? postCreateError = null;
        var workflow = new TaskDialogWorkflow<INewDatabaseSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                databaseCreated = false;
                postCreateError = null;
                var batches = model.BuildBatches(optionsModel, filegroupsModel);
                progress.Report(10);
                try
                {
                    await session.CreateDatabaseAsync(batches, cancellationToken);
                    databaseCreated = true;
                }
                catch (NewDatabasePartialCreateException partial)
                {
                    databaseCreated = true;
                    postCreateError = partial.InnerException ?? partial;
                }
                progress.Report(100);
            },
            hasChanges: () =>
                model.HasChanges ||
                optionsModel.HasChanges ||
                filegroupsModel.HasChanges,
            refresh: () => onCreated?.Invoke(model.DatabaseName.Trim()),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(model.BuildScript(optionsModel, filegroupsModel));
            });

        var pages = new TaskDialogPage<INewDatabaseSession>[]
        {
            new(
                Title: language["NewDatabasePageGeneral"],
                Content: generalPage,
                Load: async (session, cancellationToken) =>
                {
                    var defaults = await session.LoadDefaultsAsync(cancellationToken);
                    model.ApplyDefaults(defaults);
                    generalPage.FocusDatabaseName();
                },
                Validate: () => generalPage.Validate(),
                FocusInvalid: () => generalPage.FocusInvalidControl(),
                HelpUri: CreateDatabaseHelpUri),
            new(
                Title: language["NewDatabasePageOptions"],
                Content: optionsPage,
                Load: async (session, cancellationToken) =>
                {
                    var snapshot = await session.LoadOptionsAsync(cancellationToken);
                    optionsModel.Load(NewDatabaseModel.CreateInitialOptionsSnapshot(snapshot));
                },
                Validate: () => optionsPage.Validate(),
                HelpUri: OptionsHelpUri),
            new(
                Title: language["NewDatabasePageFilegroups"],
                Content: filegroupsPage,
                Load: null,
                Validate: () => filegroupsPage.Validate(),
                FocusInvalid: () => filegroupsPage.FocusInvalidControl(),
                HelpUri: FilegroupsHelpUri),
            new(
                Title: language["NewDatabasePageExtendedProperties"],
                Content: CreatePlaceholderPage(language, "NewDatabaseExtendedPropertiesPlaceholder"),
                HelpUri: CreateDatabaseHelpUri)
        };

        var window = new TaskDialogWindow<INewDatabaseSession>(
            title: language["NewDatabaseTitle"],
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: CreateDatabaseHelpUri);
        async Task ShowPartialCreateErrorAsync()
        {
            if (postCreateError is not { } error)
                return;
            postCreateError = null;
            if (window.IsVisible)
            {
                await new ErrorDialog(
                    window.Title,
                    language["NewDatabasePartialCreateError"],
                    OperationErrors.Capture(error)).ShowDialog(window);
            }
        }

        Task<DatabaseFilegroupsValidationError?> ValidateFilegroupsAsync(
            INewDatabaseSession session, IReadOnlyList<string> names, int firstIndex, CancellationToken token) =>
            session.ValidateFilegroupNamesAsync(
                optionsModel.CollationChanged ? optionsModel.Collation : null,
                optionsModel.ContainmentType == DatabasePropertiesOptionsModel.ContainmentPartial,
                names, firstIndex, token);

        window.ValidateOnServerAsync = async (session, token) =>
        {
            var names = filegroupsModel.RowsFilegroups.Select(row => row.Name.Trim()).ToArray();
            var filegroupError = await ValidateFilegroupsAsync(session, names, 0, token);
            if (filegroupsPage.ShowValidationError(filegroupError) is { } message)
                return new TaskDialogValidation(2, message);

            if (!model.IsDefaultOwner && optionsModel.SetsReadOnly &&
                !await session.CanSetReadOnlyAfterOwnerChangeAsync(model.Owner.Trim(), token))
            {
                return new TaskDialogValidation(0, language["NewDatabaseValidationReadOnlyOwner"]);
            }

            return null;
        };
        generalPage.ValidateNewFilegroup = async (session, name, token) =>
        {
            var names = filegroupsModel.GetRowsFilegroupNames().Append(name).ToArray();
            return await ValidateFilegroupsAsync(session, names, names.Length - 1, token);
        };
        generalPage.RunPageAction = window.RunPageActionAsync;
        window.AfterApplyAsync = async () =>
        {
            databaseCreated = false;
            await ShowPartialCreateErrorAsync();
        };
        window.AfterIncompleteApplyAsync = async () =>
        {
            if (!databaseCreated)
                return;
            databaseCreated = false;
            onCreated?.Invoke(model.DatabaseName.Trim());
            await ShowPartialCreateErrorAsync();
            if (window.IsVisible)
                window.Close();
        };
        return window;
    }

    private static Control CreatePlaceholderPage(Localizer language, string resourceKey)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4)
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        return text;
    }
}

/// <summary>General page content for the New Database task dialog (DLG-005 §4, §5).</summary>
internal sealed class NewDatabaseGeneralPage : Grid
{
    private const double LogicalNameWidth = 130;
    private const double FileTypeWidth = 115;
    private const double FilegroupWidth = 135;
    private const double InitialSizeWidth = 110;
    private const double AutogrowthWidth = 205;
    private const double PathWidth = 190;
    private const double FileNameWidth = 140;

    private static readonly DatabaseFileType[] FileTypeChoices =
    [
        DatabaseFileType.Data,
        DatabaseFileType.Log
    ];

    private readonly Localizer _language;
    private readonly NewDatabaseModel _model;
    private readonly string _server;
    private readonly TextBox _nameBox;
    private readonly TextBox _ownerBox;
    private readonly ListBox _filesList;
    private readonly Button _addButton;
    private readonly Button _removeButton;
    private NewDatabaseValidationError? _lastValidationError;

    public NewDatabaseGeneralPage(Localizer language, NewDatabaseModel model, string server)
    {
        _language = language;
        _model = model;
        _server = server;
        Name = "NewDatabaseGeneralPage";
        RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto");
        RowSpacing = 8;

        // Top fields: Database name, Owner, Use full-text indexing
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
            Name = "NewDatabaseName",
            MaxLength = NewDatabaseModel.MaxDatabaseNameLength,
            Text = model.DatabaseName
        };
        _nameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseNameLabel"));
        _nameBox.TextChanged += (_, _) => _model.DatabaseName = _nameBox.Text ?? string.Empty;

        var ownerLabel = MakeLabel("NewDatabaseOwnerLabel");
        _ownerBox = new TextBox
        {
            Name = "NewDatabaseOwner",
            Text = model.Owner
        };
        _ownerBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseOwnerLabel"));
        _ownerBox.TextChanged += (_, _) => _model.Owner = _ownerBox.Text ?? string.Empty;

        var fullTextCheck = new CheckBox
        {
            Name = "NewDatabaseFullText",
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

        AddRow(this, fields, 0);

        var filesCaption = MakeLabel("NewDatabaseFilesLabel");
        filesCaption.FontWeight = FontWeight.SemiBold;
        AddRow(this, filesCaption, 1);

        // Database files grid with column header bar + editable rows
        var headerBar = BuildHeaderRow();
        _filesList = new ListBox
        {
            Name = "NewDatabaseFilesList",
            SelectionMode = SelectionMode.Single,
            ItemsSource = model.Files,
            ItemTemplate = new FuncDataTemplate<DatabaseFileRow>((row, _) => BuildFileRowControl(row))
        };
        _filesList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseFilesLabel"));
        _filesList.SelectionChanged += (_, _) =>
        {
            _model.SelectedFile = _filesList.SelectedItem as DatabaseFileRow;
        };

        var tableGrid = new Grid
        {
            Name = "NewDatabaseFilesGrid",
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
        AddRow(this, tableBorder, 2);

        // Add / Remove buttons
        _addButton = new Button
        {
            Name = "NewDatabaseAddFile",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _addButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewDatabaseAdd"));
        _addButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseAdd"));
        _addButton.Click += (_, _) => AddFile();

        _removeButton = new Button
        {
            Name = "NewDatabaseRemoveFile",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsEnabled = model.CanRemoveSelectedFile
        };
        _removeButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewDatabaseRemove"));
        _removeButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewDatabaseRemove"));
        _removeButton.Click += (_, _) => RemoveSelectedFile();

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _addButton, _removeButton }
        };
        AddRow(this, buttonRow, 3);

        // DLG-005 §8: Alt+A Add, Alt+R Remove
        KeyDown += (_, args) =>
        {
            if (args.KeyModifiers != KeyModifiers.Alt)
                return;
            if (args.Key == Key.A)
            {
                AddFile();
                args.Handled = true;
            }
            else if (args.Key == Key.R && _model.CanRemoveSelectedFile)
            {
                RemoveSelectedFile();
                args.Handled = true;
            }
        };

        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(NewDatabaseModel.SelectedFile) or nameof(NewDatabaseModel.CanRemoveSelectedFile))
            {
                _filesList.SelectedItem = _model.SelectedFile;
                _removeButton.IsEnabled = _model.CanRemoveSelectedFile;
            }
        };

        _filesList.SelectedItem = _model.SelectedFile;
    }

    public NewDatabaseModel Model => _model;

    /// <summary>Runs a command on the task dialog's session; set by the hosting window.</summary>
    public Func<Func<INewDatabaseSession, CancellationToken, Task>, Task>? RunPageAction { get; set; }

    /// <summary>Adds a new filegroup created from the Filegroup drop-down's <c>&lt;new filegroup&gt;</c> dialog.</summary>
    public Action<NewFilegroupResult>? CreateFilegroup { get; set; }

    public Func<INewDatabaseSession, string, CancellationToken, Task<DatabaseFilegroupsValidationError?>>? ValidateNewFilegroup { get; set; }

    public void FocusDatabaseName()
    {
        Dispatcher.UIThread.Post(() => _nameBox.Focus(), DispatcherPriority.Loaded);
    }

    public string? Validate()
    {
        _lastValidationError = _model.Validate();
        if (_lastValidationError is null)
            return null;

        return _lastValidationError.Kind switch
        {
            NewDatabaseValidationErrorKind.EmptyDatabaseName => _language["NewDatabaseValidationEmptyName"],
            NewDatabaseValidationErrorKind.DatabaseNameTooLong => _language.Format(
                "NewDatabaseValidationNameTooLong", NewDatabaseModel.MaxDatabaseNameLength),
            NewDatabaseValidationErrorKind.EmptyLogicalName => _language["NewDatabaseValidationEmptyLogicalName"],
            NewDatabaseValidationErrorKind.DuplicateLogicalName => _language.Format(
                "NewDatabaseValidationDuplicateLogicalName", _lastValidationError.Detail ?? string.Empty),
            NewDatabaseValidationErrorKind.InvalidInitialSize => _language.Format(
                "NewDatabaseValidationInitialSize", _lastValidationError.MinSizeMb ?? 1),
            NewDatabaseValidationErrorKind.InitialSizeExceedsFileTypeLimit => _language.Format(
                "NewDatabaseValidationInitialSizeExceedsLimit",
                _lastValidationError.Detail ?? string.Empty,
                _lastValidationError.MaxSizeMb ?? DatabaseFileAutogrowth.MaxLogFileSizeMb),
            NewDatabaseValidationErrorKind.MaxSizeLessThanInitialSize => _language.Format(
                "NewDatabaseValidationMaxSizeLessThanInitialSize",
                _lastValidationError.Detail ?? string.Empty,
                _lastValidationError.MinSizeMb ?? 1),
            NewDatabaseValidationErrorKind.MaxSizeExceedsFileTypeLimit => _language.Format(
                "NewDatabaseValidationMaxSizeExceedsLimit",
                _lastValidationError.Detail ?? string.Empty,
                _lastValidationError.MaxSizeMb ?? DatabaseFileAutogrowth.MaxLogFileSizeMb),
            NewDatabaseValidationErrorKind.GrowthPercentOutOfRange => _language.Format(
                "NewDatabaseValidationGrowthPercentOutOfRange",
                _lastValidationError.Detail ?? string.Empty,
                _lastValidationError.MinSizeMb ?? DatabaseFileAutogrowth.MinGrowthPercent,
                _lastValidationError.MaxSizeMb ?? DatabaseFileAutogrowth.MaxGrowthPercent),
            NewDatabaseValidationErrorKind.GrowthLessThanMinimum => _language.Format(
                "NewDatabaseValidationGrowthLessThanMinimum",
                _lastValidationError.Detail ?? string.Empty,
                _lastValidationError.MinSizeMb ?? 1),
            NewDatabaseValidationErrorKind.GrowthExceedsMaxSize => _language.Format(
                "NewDatabaseValidationGrowthExceedsMaxSize",
                _lastValidationError.Detail ?? string.Empty,
                _lastValidationError.MaxSizeMb ?? 1),
            NewDatabaseValidationErrorKind.GrowthExceedsFileTypeLimit => _language.Format(
                "NewDatabaseValidationGrowthExceedsLimit",
                _lastValidationError.Detail ?? string.Empty,
                _lastValidationError.MaxSizeMb ?? DatabaseFileAutogrowth.MaxLogFileSizeMb),
            NewDatabaseValidationErrorKind.EmptyPath => _language["NewDatabaseValidationEmptyPath"],
            NewDatabaseValidationErrorKind.UnsupportedFileType => _language["NewDatabaseValidationUnsupportedFileType"],
            _ => _language["NewDatabaseValidationEmptyName"]
        };
    }

    public void FocusInvalidControl()
    {
        if (_lastValidationError is { RowIndex: { } rowIndex } && rowIndex >= 0 && rowIndex < _model.Files.Count)
        {
            _model.SelectedFile = _model.Files[rowIndex];
            _filesList.Focus();
            return;
        }

        _nameBox.Focus();
    }

    private void AddFile()
    {
        var added = _model.AddFile();
        _filesList.SelectedItem = added;
    }

    private void RemoveSelectedFile()
    {
        _model.RemoveSelectedFile();
    }

    private Border BuildHeaderRow()
    {
        var grid = CreateColumnsGrid();
        grid.Margin = new Thickness(12, 4);

        AddHeaderCell(grid, 0, "NewDatabaseColLogicalName");
        AddHeaderCell(grid, 1, "NewDatabaseColFileType");
        AddHeaderCell(grid, 2, "NewDatabaseColFilegroup");
        AddHeaderCell(grid, 3, "NewDatabaseColInitialSize");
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

    private Control BuildFileRowControl(DatabaseFileRow? row)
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
            if (fileTypeCombo.SelectedItem is DatabaseFileType selected)
                row.FileType = selected;
        };
        fileTypeCombo.GotFocus += (_, _) => _model.SelectedFile = row;

        // 2: Filegroup
        var filegroupCombo = new ComboBox
        {
            Name = "Filegroup",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsEnabled = row.CanEditFilegroup,
            ItemTemplate = new FuncDataTemplate<FilegroupDropdownItem>((item, _) =>
                new TextBlock { Text = item?.DisplayText ?? string.Empty })
        };
        filegroupCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColFilegroup"));
        var syncingFilegroup = false;
        void UpdateFilegroupControl()
        {
            syncingFilegroup = true;
            try
            {
                filegroupCombo.IsEnabled = row.CanEditFilegroup;
                if (!row.HasFilegroup)
                {
                    var notApplicable = new FilegroupDropdownItem(
                        _language["NewDatabaseFilegroupNotApplicable"],
                        FilegroupName: null,
                        IsCreateAction: false);
                    filegroupCombo.ItemsSource = new[] { notApplicable };
                    filegroupCombo.SelectedItem = notApplicable;
                }
                else if (!row.CanEditFilegroup)
                {
                    var primaryName = row.Filegroup ?? "PRIMARY";
                    var primary = new FilegroupDropdownItem(primaryName, FilegroupName: primaryName, IsCreateAction: false);
                    filegroupCombo.ItemsSource = new[] { primary };
                    filegroupCombo.SelectedItem = primary;
                }
                else
                {
                    var choices = new List<FilegroupDropdownItem>(_model.Filegroups.Count + 2);
                    foreach (var name in _model.Filegroups)
                        choices.Add(new FilegroupDropdownItem(name, FilegroupName: name, IsCreateAction: false));

                    var current = row.Filegroup ?? "PRIMARY";
                    var selectedChoice = choices.FirstOrDefault(item =>
                        !item.IsCreateAction &&
                        string.Equals(item.FilegroupName, current, StringComparison.Ordinal));
                    if (selectedChoice is null)
                    {
                        selectedChoice = new FilegroupDropdownItem(current, FilegroupName: current, IsCreateAction: false);
                        choices.Add(selectedChoice);
                    }

                    choices.Add(new FilegroupDropdownItem(
                        _language["NewDatabaseNewFilegroupItem"],
                        FilegroupName: null,
                        IsCreateAction: true));
                    filegroupCombo.ItemsSource = choices;
                    filegroupCombo.SelectedItem = selectedChoice;
                }
            }
            finally
            {
                syncingFilegroup = false;
            }
        }
        UpdateFilegroupControl();
        filegroupCombo.SelectionChanged += async (_, _) =>
        {
            if (syncingFilegroup || !row.CanEditFilegroup || filegroupCombo.SelectedItem is not FilegroupDropdownItem selected)
                return;

            if (selected.IsCreateAction)
            {
                UpdateFilegroupControl();
                await CreateNewFilegroupAsync(row);
                return;
            }

            if (selected.FilegroupName is not null)
                row.Filegroup = selected.FilegroupName;
        };
        filegroupCombo.GotFocus += (_, _) => _model.SelectedFile = row;
        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(NewDatabaseModel.Filegroups))
                UpdateFilegroupControl();
        };

        // 3: Initial Size (MB)
        var sizeBox = new NumericUpDown
        {
            Name = "FileInitialSize",
            Minimum = row.MinInitialSizeMb,
            Maximum = DatabaseFileAutogrowth.GetMaxFileSizeMb(row.FileType),
            Increment = 1,
            FormatString = "0",
            ParsingNumberStyle = NumberStyles.Integer,
            Value = row.InitialSizeMb,
            IsEnabled = row.CanEditInitialSize,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        sizeBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColInitialSize"));
        sizeBox.ValueChanged += (_, _) =>
        {
            if (sizeBox.Value is { } value)
                row.InitialSizeMb = (int)value;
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
        var browseAutogrowth = new Button
        {
            Name = "FileAutogrowthBrowse",
            Padding = new Thickness(6, 0),
            IsEnabled = row.CanEditAutogrowth,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        browseAutogrowth.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "NewDatabaseBrowsePath"));
        browseAutogrowth.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseAutogrowthBrowseName"));
        browseAutogrowth.Click += async (_, _) =>
        {
            _model.SelectedFile = row;
            await EditAutogrowthAsync(row);
        };
        var autogrowthCell = new DockPanel { Children = { browseAutogrowth, autogrowthText } };
        DockPanel.SetDock(browseAutogrowth, Avalonia.Controls.Dock.Right);

        // 5: Path
        var pathBox = new TextBox
        {
            Name = "FilePath",
            Text = row.Path,
            MinWidth = 0
        };
        pathBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColPath"));
        var syncingPath = false;
        pathBox.TextChanged += (_, _) =>
        {
            if (syncingPath)
                return;
            row.Path = pathBox.Text ?? string.Empty;
        };
        pathBox.GotFocus += (_, _) => _model.SelectedFile = row;
        var browsePath = new Button
        {
            Name = "FilePathBrowse",
            Padding = new Thickness(6, 0),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        browsePath.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "NewDatabaseBrowsePath"));
        browsePath.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseBrowsePathName"));
        browsePath.Click += async (_, _) =>
        {
            _model.SelectedFile = row;
            await BrowsePathAsync(row);
        };
        var pathCell = new DockPanel { Children = { browsePath, pathBox } };
        DockPanel.SetDock(browsePath, Avalonia.Controls.Dock.Right);

        // 6: File Name
        var fileNameBox = new TextBox
        {
            Name = "FileName",
            Text = row.FileName,
            PlaceholderText = row.PlaceholderFileName,
            MinWidth = 0
        };
        fileNameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "NewDatabaseColFileName"));
        fileNameBox.TextChanged += (_, _) => row.FileName = fileNameBox.Text ?? string.Empty;
        fileNameBox.GotFocus += (_, _) => _model.SelectedFile = row;

        row.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(DatabaseFileRow.LogicalName):
                    if (!string.Equals(logicalBox.Text, row.LogicalName, StringComparison.Ordinal))
                    {
                        syncingLogical = true;
                        logicalBox.Text = row.LogicalName;
                        syncingLogical = false;
                    }
                    break;
                case nameof(DatabaseFileRow.PlaceholderFileName):
                    fileNameBox.PlaceholderText = row.PlaceholderFileName;
                    break;
                case nameof(DatabaseFileRow.HasFilegroup):
                case nameof(DatabaseFileRow.CanEditFilegroup):
                case nameof(DatabaseFileRow.Filegroup):
                    UpdateFilegroupControl();
                    break;
                case nameof(DatabaseFileRow.FileType):
                    sizeBox.Maximum = DatabaseFileAutogrowth.GetMaxFileSizeMb(row.FileType);
                    break;
                case nameof(DatabaseFileRow.CanEditInitialSize):
                    sizeBox.IsEnabled = row.CanEditInitialSize;
                    break;
                case nameof(DatabaseFileRow.CanEditAutogrowth):
                    browseAutogrowth.IsEnabled = row.CanEditAutogrowth;
                    break;
                case nameof(DatabaseFileRow.Path):
                    if (!string.Equals(pathBox.Text, row.Path, StringComparison.Ordinal))
                    {
                        syncingPath = true;
                        pathBox.Text = row.Path;
                        syncingPath = false;
                    }
                    break;
                case nameof(DatabaseFileRow.Autogrowth):
                case nameof(DatabaseFileRow.AutogrowthDisplay):
                    autogrowthText.Text = row.Autogrowth.FormatDisplay(key => _language[key]);
                    break;
            }
        };

        AddToGrid(grid, logicalBox, 0, 0);
        AddToGrid(grid, fileTypeCombo, 0, 1);
        AddToGrid(grid, filegroupCombo, 0, 2);
        AddToGrid(grid, sizeBox, 0, 3);
        AddToGrid(grid, autogrowthCell, 0, 4);
        AddToGrid(grid, pathCell, 0, 5);
        AddToGrid(grid, fileNameBox, 0, 6);

        return grid;
    }

    /// <summary>Opens Change Autogrowth (DLG-005 §4, §5) and writes a confirmed configuration back to the row.</summary>
    private async Task EditAutogrowthAsync(DatabaseFileRow row)
    {
        if (!row.CanEditAutogrowth || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var dialog = new ChangeAutogrowthDialog(_language, row.LogicalName, row.Autogrowth, row.InitialSizeMb, row.FileType);
        if (await dialog.ShowDialog<DatabaseFileAutogrowth?>(owner) is { } updated)
            row.Autogrowth = updated;
    }

    /// <summary>Opens New Filegroup (DLG-005 §5), adds it to the Filegroups page, and assigns it to the row.</summary>
    private async Task CreateNewFilegroupAsync(DatabaseFileRow row)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return;

        if (RunPageAction is not { } run || ValidateNewFilegroup is not { } validate)
            return;

        var dialog = new NewFilegroupDialog(_language, async name =>
        {
            DatabaseFilegroupsValidationError? error = null;
            var validated = false;
            await run(async (session, token) =>
            {
                error = await validate(session, name, token);
                validated = true;
            });
            return (validated, error);
        });
        if (await dialog.ShowDialog<NewFilegroupResult?>(owner) is { } created)
        {
            CreateFilegroup?.Invoke(created);
            row.Filegroup = created.Name;
        }
    }

    /// <summary>Opens the server folder picker (DLG-005 §7.7) and writes a confirmed folder back to the row.</summary>
    private async Task BrowsePathAsync(DatabaseFileRow row)
    {
        if (RunPageAction is not { } run || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var location = _model.BrowseLocation(row);
        await run(async (session, cancellationToken) =>
        {
            var picker = new ServerPathPicker(_language, _server, location, session.ListDirectoryAsync);
            if (await picker.PickAsync(owner, cancellationToken) is { } path)
                row.Path = path;
        });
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
            $"{LogicalNameWidth},{FileTypeWidth},{FilegroupWidth},{InitialSizeWidth},{AutogrowthWidth},{PathWidth},{FileNameWidth}"),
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

    /// <summary>Distinguishes a real filegroup entry from the <c>&lt;new filegroup&gt;</c> creation action (DLG-005 §5).</summary>
    internal sealed record FilegroupDropdownItem(string DisplayText, string? FilegroupName, bool IsCreateAction)
    {
        public override string ToString() => DisplayText;
    }
}
