using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Builds the Back Up Database task dialog (P2-011) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class BackupDatabaseDialog
{
    private static readonly Uri GeneralHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/backup-restore/back-up-database-general-page");

    private static readonly Uri MediaOptionsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/backup-restore/back-up-database-media-options-page");

    private static readonly Uri BackupOptionsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/backup-restore/back-up-database-backup-options-page");

    public static TaskDialogWindow<IBackupDatabaseSession> Create(
        Localizer language,
        string server,
        string login,
        string databaseName,
        Func<CancellationToken, Task<TaskDialogSession<IBackupDatabaseSession>>> openSession)
    {
        var model = new BackupDatabaseModel(type => TypeLabel(language, type),
            name => language.Format("BackupVerifyNotFound", name));
        var generalPage = new BackupDatabaseGeneralPage(language, model, server);
        var mediaPage = new BackupDatabaseMediaOptionsPage(language, model);
        var optionsPage = new BackupDatabaseBackupOptionsPage(language, model);
        string? completedDatabase = null;

        var workflow = new TaskDialogWorkflow<IBackupDatabaseSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                completedDatabase = null;
                var statement = model.BuildScript();
                progress.Report(0);
                await session.ExecuteBackupAsync(statement, progress, cancellationToken);
                progress.Report(100);
                // Verify backup when finished (P2-011 §7.3): a separate step whose failure is reported on its own.
                if (model.BuildVerifyScript() is { } verify)
                {
                    try
                    {
                        await session.ExecuteBackupAsync(verify, new Progress<int>(), cancellationToken);
                    }
                    catch (Exception error) when (error is not OperationCanceledException)
                    {
                        throw new BackupVerificationException(
                            language.Format("BackupVerifyFailed", model.DatabaseName, error.Message), error);
                    }
                }
                completedDatabase = model.DatabaseName;
            },
            // A backup is always an action: OK runs it even when no option was changed (P2-011 §7.1).
            hasChanges: () => true,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(model.BuildFullScript());
            });

        var pages = new TaskDialogPage<IBackupDatabaseSession>[]
        {
            new(
                Title: language["BackupPageGeneral"],
                Content: generalPage,
                Load: async (session, cancellationToken) =>
                {
                    var defaults = await session.LoadDefaultsAsync(cancellationToken);
                    model.Load(defaults, databaseName);
                    generalPage.Refresh();
                },
                Validate: () => model.Validate() is { } key ? language[key] : null,
                FocusInvalid: generalPage.FocusInvalidControl,
                HelpUri: GeneralHelpUri),
            new(
                Title: language["BackupPageMediaOptions"],
                Content: mediaPage,
                Load: (_, _) =>
                {
                    mediaPage.Refresh();
                    return Task.CompletedTask;
                },
                HelpUri: MediaOptionsHelpUri,
                LoadOnAccept: false),
            new(
                Title: language["BackupPageBackupOptions"],
                Content: optionsPage,
                Load: async (session, cancellationToken) =>
                {
                    model.LoadEncryptors(await session.LoadEncryptorsAsync(cancellationToken));
                    optionsPage.Refresh();
                },
                Validate: () => model.ValidateBackupOptions() is { } key ? language[key] : null,
                FocusInvalid: optionsPage.FocusInvalidControl,
                HelpUri: BackupOptionsHelpUri,
                LoadOnAccept: false)
        };

        var window = new TaskDialogWindow<IBackupDatabaseSession>(
            title: language.Format("BackupTitle", databaseName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
        window.Name = "BackupDatabaseDialog";
        generalPage.RunPageAction = window.RunPageActionAsync;
        window.ConfirmApplyAsync = () => model.LeavesDatabaseRestoring
            ? ConfirmTailLogAsync(window, language, model.DatabaseName)
            : Task.FromResult(true);
        window.AfterApplyAsync = () => completedDatabase is { } name && window.IsVisible
            ? ShowSuccessAsync(window, language, name)
            : Task.CompletedTask;
        return window;
    }

    internal static string TypeLabel(Localizer language, BackupType type) => type switch
    {
        BackupType.Differential => language["BackupTypeDifferential"],
        BackupType.TransactionLog => language["BackupTypeTransactionLog"],
        _ => language["BackupTypeFull"]
    };

    /// <summary>"The backup of database '&lt;db&gt;' completed successfully." (P2-011 §7.2 †).</summary>
    private static Task ShowSuccessAsync(Window owner, Localizer language, string databaseName)
    {
        var text = language.Format("BackupCompleted", databaseName);
        var message = new TextBlock { Name = "BackupCompletedText", Text = text, TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Name = "BackupCompletedOK", IsDefault = true, IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ErrorOk"));
        var notice = new Window
        {
            Name = "BackupCompletedNotice",
            Title = owner.Title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { message, ok } }
        };
        AutomationProperties.SetName(notice, text);
        ok.Click += (_, _) => notice.Close();
        return notice.ShowDialog(owner);
    }

    /// <summary>Backing up the tail of the log leaves the database restoring, so OK asks first (P2-011 §7.4).</summary>
    private static Task<bool> ConfirmTailLogAsync(Window owner, Localizer language, string databaseName)
    {
        var message = new TextBlock
        {
            Name = "BackupTailLogMessage",
            Text = language.Format("BackupTailLogConfirm", databaseName),
            TextWrapping = TextWrapping.Wrap
        };
        var dialog = LoginDialog.CreatePicker(language, "BackupTailLogTitle", message, "BackupTailLogYes",
            "BackupTailLogNo", "BackupTailLogConfirmYes", out var yes);
        dialog.Name = "BackupTailLogDialog";
        dialog.RequestedThemeVariant = owner.ActualThemeVariant;
        yes.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(owner);
    }
}

/// <summary>The backup completed but Verify backup when finished failed (P2-011 §7.3).</summary>
internal sealed class BackupVerificationException(string message, Exception inner) : Exception(message, inner)
{
}

/// <summary>General page of the Back Up Database dialog: Source and Destination (P2-011 §4, §5).</summary>
internal sealed class BackupDatabaseGeneralPage : UserControl
{
    private readonly Localizer _language;
    private readonly BackupDatabaseModel _model;
    private readonly string _server;
    private readonly ComboBox _database = new() { Name = "BackupDatabase", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _recoveryModel = new() { Name = "BackupRecoveryModel", IsReadOnly = true };
    private readonly ComboBox _backupType = new() { Name = "BackupType", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _copyOnly = new() { Name = "BackupCopyOnly" };
    private readonly RadioButton _componentDatabase = new() { Name = "BackupComponentDatabase", GroupName = "BackupComponent", IsChecked = true };
    private readonly RadioButton _componentFiles = new() { Name = "BackupComponentFiles", GroupName = "BackupComponent", IsEnabled = false };
    private readonly ComboBox _backUpTo = new() { Name = "BackupTo", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ListBox _destinations = new() { Name = "BackupDestinations", MinHeight = 120 };
    private readonly Button _add;
    private readonly Button _remove;
    private readonly Button _contents;
    private bool _updating;

    public BackupDatabaseGeneralPage(Localizer language, BackupDatabaseModel model, string server)
    {
        _language = language;
        _model = model;
        _server = server;
        Name = "BackupGeneralPage";

        _database.SelectionChanged += (_, _) =>
        {
            if (!_updating && _database.SelectedItem is string name)
            {
                _model.SelectDatabase(name);
                Refresh();
            }
        };
        _backupType.DisplayMemberBinding = new Avalonia.Data.Binding(nameof(TypeChoice.Label));
        _backupType.SelectionChanged += (_, _) =>
        {
            if (!_updating && _backupType.SelectedItem is TypeChoice choice)
            {
                _model.BackupType = choice.Type;
                Refresh();
            }
        };
        _copyOnly.IsCheckedChanged += (_, _) =>
        {
            if (!_updating)
                _model.CopyOnly = _copyOnly.IsChecked == true;
        };
        // Linux adaptation (P2-011 §5, §10): Disk is the only destination type; Tape and URL are not offered.
        _backUpTo.ItemsSource = new[] { language["BackupToDisk"] };
        _backUpTo.SelectedIndex = 0;
        _destinations.ItemsSource = _model.Destinations;
        _destinations.ItemTemplate = new FuncDataTemplate<BackupDestination>((destination, _) =>
            new TextBlock { Text = destination?.Value, FlowDirection = FlowDirection.LeftToRight });
        _destinations.SelectionChanged += (_, _) => UpdateButtons();
        _model.Destinations.CollectionChanged += (_, args) =>
        {
            if (args.Action == NotifyCollectionChangedAction.Add && args.NewItems is { Count: > 0 } added)
                _destinations.SelectedItem = added[^1];
            UpdateButtons();
        };

        _add = MakeButton("BackupAddDestination", "BackupAdd");
        _remove = MakeButton("BackupRemoveDestination", "BackupRemove");
        _contents = MakeButton("BackupContents", "BackupContentsButton");
        _add.Click += async (_, _) => await AddDestinationAsync();
        _remove.Click += (_, _) =>
        {
            if (_destinations.SelectedItem is BackupDestination destination)
                _model.RemoveDestination(destination);
        };
        _contents.Click += async (_, _) => await ShowContentsAsync();

        var source = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, RowSpacing = 8 };
        AddField(source, 0, "BackupDatabaseLabel", _database);
        AddField(source, 1, "BackupRecoveryModelLabel", _recoveryModel);
        AddField(source, 2, "BackupTypeLabel", _backupType);
        BindText(_copyOnly, "BackupCopyOnlyLabel");
        AddSpanning(source, 3, _copyOnly);
        BindText(_componentDatabase, "BackupComponentDatabaseLabel");
        BindText(_componentFiles, "BackupComponentFilesLabel");
        var component = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { Label("BackupComponentLabel"), _componentDatabase, _componentFiles }
        };
        AddSpanning(source, 4, component);

        var destinationFields = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, RowSpacing = 8 };
        AddField(destinationFields, 0, "BackupToLabel", _backUpTo);
        var buttons = new StackPanel { Spacing = 6, Children = { _add, _remove, _contents } };
        var list = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        var outline = new Border { Child = _destinations, BorderThickness = new Thickness(1) };
        outline.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        AutomationProperties.SetName(_destinations, language["BackupDestinationsLabel"]);
        list.Children.Add(outline);
        Grid.SetColumn(buttons, 1);
        list.Children.Add(buttons);
        AddSpanning(destinationFields, 1, list);

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    Header("BackupSourceHeader"),
                    source,
                    Header("BackupDestinationHeader"),
                    destinationFields
                }
            }
        };
        UpdateButtons();
    }

    internal BackupDatabaseModel Model => _model;

    /// <summary>Runs a server command on the dialog's connection (Add... and Contents).</summary>
    public Func<Func<IBackupDatabaseSession, CancellationToken, Task>, Task>? RunPageAction { get; set; }

    /// <summary>Test hook replacing the Select Backup Destination dialog.</summary>
    internal Func<IBackupDatabaseSession, CancellationToken, Task<BackupDestination?>>? PickDestination { get; set; }

    /// <summary>Test hook replacing the Contents window.</summary>
    internal Func<BackupDestination, IReadOnlyList<BackupSetInfo>, Task>? ShowBackupSets { get; set; }

    /// <summary>Re-reads the model into the controls after a load or a choice that changes other fields.</summary>
    public void Refresh()
    {
        _updating = true;
        try
        {
            var names = _model.Databases.Select(db => db.Name).ToArray();
            if (_database.ItemsSource is not string[] current || !current.SequenceEqual(names))
                _database.ItemsSource = names;
            _database.SelectedItem = _model.DatabaseName;
            _recoveryModel.Text = _model.RecoveryModel;
            var choices = _model.AvailableTypes.Select(type => new TypeChoice(type, BackupDatabaseDialog.TypeLabel(_language, type))).ToArray();
            _backupType.ItemsSource = choices;
            _backupType.SelectedItem = choices.FirstOrDefault(choice => choice.Type == _model.BackupType);
            _copyOnly.IsEnabled = _model.CanCopyOnly;
            _copyOnly.IsChecked = _model.CopyOnly;
        }
        finally
        {
            _updating = false;
        }

        UpdateButtons();
    }

    public void FocusInvalidControl()
    {
        if (_model.Validate() == "BackupValidationDatabase")
            _database.Focus();
        else
            _add.Focus();
    }

    private void UpdateButtons()
    {
        _add.IsEnabled = _model.CanAddDestination;
        var selected = _destinations.SelectedItem is BackupDestination;
        _remove.IsEnabled = selected;
        _contents.IsEnabled = selected;
    }

    private async Task AddDestinationAsync()
    {
        if (RunPageAction is not { } run || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        await run(async (session, token) =>
        {
            var destination = PickDestination is { } pick
                ? await pick(session, token)
                : await new SelectBackupDestinationDialog(_language, _server, _model, session).PickAsync(owner, token);
            if (destination is not null)
                _model.AddDestination(destination);
        });
    }

    private async Task ShowContentsAsync()
    {
        if (RunPageAction is not { } run || _destinations.SelectedItem is not BackupDestination destination ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        await run(async (session, token) =>
        {
            var sets = await session.ReadBackupSetsAsync(destination, token);
            if (ShowBackupSets is { } show)
                await show(destination, sets);
            else
                await BackupContentsWindow.ShowAsync(owner, _language, destination, sets);
        });
    }

    private Button MakeButton(string name, string key)
    {
        var button = new Button { Name = name, MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }

    private TextBlock Label(string key)
    {
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return text;
    }

    private TextBlock Header(string key)
    {
        var text = Label(key);
        text.FontWeight = FontWeight.SemiBold;
        return text;
    }

    private void BindText(ContentControl control, string key) =>
        control.Bind(ContentProperty, LocExtension.Bind(_language, key));

    private void AddField(Grid grid, int row, string labelKey, Control control)
    {
        while (grid.RowDefinitions.Count <= row)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        var label = Label(labelKey);
        Grid.SetRow(label, row);
        grid.Children.Add(label);
        Grid.SetRow(control, row);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
    }

    private static void AddSpanning(Grid grid, int row, Control control)
    {
        while (grid.RowDefinitions.Count <= row)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetRow(control, row);
        Grid.SetColumnSpan(control, 2);
        grid.Children.Add(control);
    }

    private sealed record TypeChoice(BackupType Type, string Label);
}

/// <summary>Select Backup Destination: a server file name or a disk backup device (P2-011 §5, Add...).</summary>
internal sealed class SelectBackupDestinationDialog : Window
{
    private readonly RadioButton _fileOption = new() { Name = "BackupDestinationFileOption", GroupName = "BackupDestinationKind", IsChecked = true };
    private readonly RadioButton _deviceOption = new() { Name = "BackupDestinationDeviceOption", GroupName = "BackupDestinationKind" };
    private readonly TextBox _fileName = new() { Name = "BackupDestinationFileName", FlowDirection = FlowDirection.LeftToRight };
    private readonly Button _browse = new() { Name = "BackupDestinationBrowse", Content = "...", MinWidth = 32 };
    private readonly ComboBox _device = new() { Name = "BackupDestinationDevice", HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = false };
    private readonly Button _ok = new() { Name = "BackupDestinationOK", IsDefault = true, MinWidth = 80 };
    private readonly Localizer _language;
    private readonly string _server;
    private readonly BackupDatabaseModel _model;
    private readonly IBackupDatabaseSession _session;
    private CancellationToken _token;

    public SelectBackupDestinationDialog(Localizer language, string server, BackupDatabaseModel model, IBackupDatabaseSession session)
    {
        _language = language;
        _server = server;
        _model = model;
        _session = session;
        Title = language["BackupSelectDestinationTitle"];
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _fileOption.Content = language["BackupDestinationFileLabel"];
        _deviceOption.Content = language["BackupDestinationDeviceLabel"];
        AutomationProperties.SetName(_fileName, language["BackupDestinationFileLabel"]);
        AutomationProperties.SetName(_device, language["BackupDestinationDeviceLabel"]);
        AutomationProperties.SetName(_browse, language["BackupDestinationBrowse"]);
        _fileName.Text = model.Destinations.FirstOrDefault(d => d.Kind == BackupDestinationKind.File)?.Value
            ?? BackupDatabaseModel.DefaultDestinationPath(model.BackupDirectory, model.DatabaseName);
        _fileOption.IsCheckedChanged += (_, _) => UpdateState();
        _deviceOption.IsCheckedChanged += (_, _) => UpdateState();
        _fileName.TextChanged += (_, _) => UpdateState();
        _device.SelectionChanged += (_, _) => UpdateState();
        _browse.Click += async (_, _) => await BrowseAsync();
        _ok.Content = language["ErrorOk"];
        _ok.Click += (_, _) => Close(Selected());
        var cancel = new Button { Name = "BackupDestinationCancel", Content = language["DialogCancel"], IsCancel = true, MinWidth = 80 };
        cancel.Click += (_, _) => Close();

        var fileRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6, Margin = new Thickness(24, 0, 0, 0) };
        fileRow.Children.Add(_fileName);
        Grid.SetColumn(_browse, 1);
        fileRow.Children.Add(_browse);
        _device.Margin = new Thickness(24, 0, 0, 0);
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = language["BackupSelectDestinationPrompt"], TextWrapping = TextWrapping.Wrap },
                _fileOption,
                fileRow,
                _deviceOption,
                _device,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 8, 0, 0),
                    Children = { _ok, cancel }
                }
            }
        };
        UpdateState();
    }

    public async Task<BackupDestination?> PickAsync(Window owner, CancellationToken cancellationToken)
    {
        _token = cancellationToken;
        RequestedThemeVariant = owner.ActualThemeVariant;
        FlowDirection = owner.FlowDirection;
        var devices = await _session.LoadBackupDevicesAsync(cancellationToken);
        _device.ItemsSource = devices;
        _deviceOption.IsEnabled = devices.Count > 0;
        if (devices.Count > 0)
            _device.SelectedIndex = 0;
        using var registration = cancellationToken.Register(() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible)
                Close();
        }));
        return await ShowDialog<BackupDestination?>(owner);
    }

    private async Task BrowseAsync()
    {
        var current = _fileName.Text?.Trim() ?? string.Empty;
        var location = ServerPath.Parse(DirectoryOf(current)) ?? ServerPath.Parse(_model.BackupDirectory)
            ?? ServerPath.Parse(BackupDatabaseModel.FallbackBackupDirectory)!;
        var picker = new ServerPathPicker(_language, _server, location, _session.ListDirectoryAsync,
            [new ServerFileFilter(_language["BackupFileFilter"], BackupDatabaseModel.BackupFilePattern)]);
        if (await picker.PickAsync(this, _token) is { } path)
            _fileName.Text = path;
    }

    private static string DirectoryOf(string path)
    {
        var index = path.LastIndexOfAny(['/', '\\']);
        return index switch
        {
            < 0 => string.Empty,
            0 => path[..1],
            _ => path[..index]
        };
    }

    private BackupDestination? Selected()
    {
        if (_deviceOption.IsChecked == true)
            return _device.SelectedItem is string device ? new BackupDestination(BackupDestinationKind.Device, device) : null;
        var file = _fileName.Text?.Trim();
        return string.IsNullOrEmpty(file) ? null : new BackupDestination(BackupDestinationKind.File, file);
    }

    private void UpdateState()
    {
        var useFile = _fileOption.IsChecked == true;
        _fileName.IsEnabled = useFile;
        _browse.IsEnabled = useFile;
        _device.IsEnabled = !useFile;
        _ok.IsEnabled = Selected() is not null;
    }
}

/// <summary>Contents: the backup sets already stored in a destination (P2-011 §5).</summary>
internal static class BackupContentsWindow
{
    public static Task ShowAsync(Window owner, Localizer language, BackupDestination destination, IReadOnlyList<BackupSetInfo> sets)
    {
        const string columns = "2*,1.4*,1.2*,1.6*,*,Auto";
        var rows = new StackPanel { Name = "BackupContentsRows", Spacing = 2 };
        rows.Children.Add(Row(columns, true,
            language["BackupContentsName"], language["BackupContentsType"], language["BackupContentsDatabase"],
            language["BackupContentsDate"], language["BackupContentsSize"], language["BackupContentsPosition"]));
        foreach (var set in sets)
        {
            rows.Children.Add(Row(columns, false,
                set.Name,
                TypeLabel(language, set.TypeCode),
                set.Database,
                set.FinishDate?.ToString("g", CultureInfo.CurrentCulture) ?? string.Empty,
                set.SizeBytes is { } bytes ? language.Format("BackupContentsSizeValue", bytes / 1048576.0) : string.Empty,
                set.Position.ToString(CultureInfo.CurrentCulture)));
        }

        if (sets.Count == 0)
            rows.Children.Add(new TextBlock { Text = language["BackupContentsEmpty"], Margin = new Thickness(0, 8, 0, 0) });

        var close = new Button { Name = "BackupContentsClose", Content = language["ErrorOk"], IsDefault = true, IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right };
        var window = new Window
        {
            Name = "BackupContentsWindow",
            Title = language["BackupContentsTitle"],
            Width = 720,
            Height = 360,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = owner.ActualThemeVariant
        };
        var layout = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 8 };
        var heading = new TextBlock { Text = language.Format("BackupContentsHeading", destination.Value), TextWrapping = TextWrapping.Wrap };
        layout.Children.Add(heading);
        var scroll = new ScrollViewer { Content = rows };
        Grid.SetRow(scroll, 1);
        layout.Children.Add(scroll);
        Grid.SetRow(close, 2);
        layout.Children.Add(close);
        window.Content = layout;
        close.Click += (_, _) => window.Close();
        return window.ShowDialog(owner);
    }

    internal static string TypeLabel(Localizer language, int code) => code switch
    {
        1 => language["BackupContentsTypeFull"],
        2 => language["BackupContentsTypeLog"],
        4 => language["BackupContentsTypeFile"],
        5 => language["BackupContentsTypeDifferential"],
        6 => language["BackupContentsTypeDifferentialFile"],
        7 => language["BackupContentsTypePartial"],
        8 => language["BackupContentsTypeDifferentialPartial"],
        _ => code.ToString(CultureInfo.CurrentCulture)
    };

    private static Grid Row(string columns, bool header, params string[] cells)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 8 };
        for (var index = 0; index < cells.Length; index++)
        {
            var text = new TextBlock { Text = cells[index], TextTrimming = TextTrimming.CharacterEllipsis };
            if (header)
                text.FontWeight = FontWeight.SemiBold;
            Grid.SetColumn(text, index);
            grid.Children.Add(text);
        }

        return grid;
    }
}
