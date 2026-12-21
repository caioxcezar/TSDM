using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Builds the Restore Database task dialog (P2-012) on top of <see cref="TaskDialogWindow{TSession}"/>.
/// P-30 covers the device source, the plan grid, Verify Backup Media and execution; P-31 the Files
/// page (relocation, Restore As) and the Options page (REPLACE, recovery state, connections);
/// P-32 history-based plans from <c>msdb</c> and point-in-time Timeline selection.</summary>
internal static class RestoreDatabaseDialog
{
    internal static readonly Uri GeneralHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/backup-restore/restore-database-general-page");

    internal static readonly Uri FilesHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/backup-restore/restore-database-files-page");

    internal static readonly Uri OptionsHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/backup-restore/restore-database-options-page");

    public static TaskDialogWindow<IRestoreDatabaseSession> Create(
        Localizer language,
        string server,
        string login,
        string? databaseName,
        Func<CancellationToken, Task<TaskDialogSession<IRestoreDatabaseSession>>> openSession,
        Action<string>? onRestored = null)
    {
        var model = new RestoreDatabaseModel(databaseName);
        TaskDialogWindow<IRestoreDatabaseSession>? window = null;
        Func<Func<IRestoreDatabaseSession, CancellationToken, Task>, Task> run =
            action => window?.RunPageActionAsync(action) ?? Task.CompletedTask;
        var filesPage = new RestoreDatabaseFilesPage(language, model, server, run, () => window!);
        var optionsPage = new RestoreDatabaseOptionsPage(language, model, server, run, () => window!);
        var generalPage = new RestoreDatabaseGeneralPage(language, model, server, run, () => window!);
        var restoredName = string.Empty;
        RestoreBackupSet? stoppedBefore = null;

        var workflow = new TaskDialogWorkflow<IRestoreDatabaseSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                restoredName = model.DestinationDatabase.Trim();
                stoppedBefore = null;
                progress.Report(0);
                stoppedBefore = await RestorePlan.RunStepsAsync(
                    session,
                    model.BuildSteps(),
                    progress,
                    // P2-012 §7.3: "Prompt before restoring each backup" asks between steps.
                    model.PromptBeforeEachBackup
                        ? (step, restored) => restored > 0 ? ConfirmNextBackupAsync(window!, language, step.Set!) : Task.FromResult(true)
                        : null,
                    cancellationToken);
                progress.Report(100);
            },
            hasChanges: () => model.HasChanges,
            refresh: () => onRestored?.Invoke(restoredName),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(model.BuildScript());
            });

        var pages = new TaskDialogPage<IRestoreDatabaseSession>[]
        {
            new(
                Title: language["RestoreDatabasePageGeneral"],
                Content: generalPage,
                Load: generalPage.LoadAsync,
                Validate: generalPage.Validate,
                FocusInvalid: generalPage.FocusInvalid,
                HelpUri: GeneralHelpUri),
            new(
                Title: language["RestoreDatabasePageFiles"],
                Content: filesPage,
                Validate: filesPage.Validate,
                FocusInvalid: filesPage.FocusInvalid,
                HelpUri: FilesHelpUri),
            new(
                Title: language["RestoreDatabasePageOptions"],
                Content: optionsPage,
                Validate: optionsPage.Validate,
                FocusInvalid: optionsPage.FocusInvalid,
                HelpUri: OptionsHelpUri)
        };

        window = new TaskDialogWindow<IRestoreDatabaseSession>(
            title: string.IsNullOrWhiteSpace(databaseName)
                ? language["RestoreDatabaseTitle"]
                : language.Format("RestoreDatabaseTitleWithName", databaseName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri)
        {
            Name = "RestoreDatabaseDialog"
        };
        window.AfterApplyAsync = () => !window.IsVisible
            ? Task.CompletedTask
            : stoppedBefore is { } stopped
                ? ShowNoticeAsync(window, language, "RestoreDatabaseStoppedNotice",
                    language.Format("RestoreDatabaseStopped", restoredName, SetLabel(language, stopped), stopped.Position))
                : ShowNoticeAsync(window, language, "RestoreDatabaseSucceededNotice",
                    language.Format("RestoreDatabaseSucceeded", restoredName));
        model.Changed += (_, _) => window.RefreshActionState();
        return window;
    }

    /// <summary>A modal message with an OK button (success and verification reports).</summary>
    internal static Task ShowNoticeAsync(Window owner, Localizer language, string name, string text)
    {
        var message = new SelectableTextBlock { Name = name + "Text", Text = text, TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Name = name + "OK", IsDefault = true, IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ErrorOk"));
        var notice = new Window
        {
            Name = name,
            Title = owner.Title,
            Width = 480,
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

    /// <summary>Yes / No before the next backup set when "Prompt before restoring each backup" is on.</summary>
    internal static async Task<bool> ConfirmNextBackupAsync(Window owner, Localizer language, RestoreBackupSet set)
    {
        var text = language.Format("RestorePromptNextMessage", SetLabel(language, set), set.Position, set.DevicePath);
        var message = new TextBlock { Name = "RestorePromptNextText", Text = text, TextWrapping = TextWrapping.Wrap };
        var dialog = LoginDialog.CreatePicker(language, "RestorePromptNextTitle", message, "RestorePromptNextYes",
            "RestorePromptNextNo", "RestorePromptNextConfirm", out var yes);
        dialog.Name = "RestorePromptNextDialog";
        AutomationProperties.SetName(dialog, text);
        var confirmed = false;
        yes.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };
        await dialog.ShowDialog(owner);
        return confirmed;
    }

    internal static string SetLabel(Localizer language, RestoreBackupSet set) =>
        string.IsNullOrWhiteSpace(set.Name) ? FormatType(language, set.Type) : set.Name;

    /// <summary>Maps one statement's STATS percent onto the overall progress bar.</summary>
    internal static TextBlock Label(Localizer language, string key)
    {
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, key));
        return text;
    }

    internal static TextBlock Caption(Localizer language, string key)
    {
        var text = Label(language, key);
        text.FontWeight = FontWeight.SemiBold;
        return text;
    }

    internal static Button MakeButton(Localizer language, string name, string key)
    {
        var button = new Button { Name = name, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, key));
        return button;
    }

    internal static string FormatType(Localizer language, RestoreBackupType type) => language[type switch
    {
        RestoreBackupType.Full => "RestoreTypeFull",
        RestoreBackupType.Differential => "RestoreTypeDifferential",
        RestoreBackupType.TransactionLog => "RestoreTypeLog",
        RestoreBackupType.File => "RestoreTypeFile",
        RestoreBackupType.FileDifferential => "RestoreTypeFileDifferential",
        RestoreBackupType.Partial => "RestoreTypePartial",
        _ => "RestoreTypePartialDifferential"
    }];

    internal static string FormatDate(DateTime value) =>
        value == default ? string.Empty : value.ToString("G", CultureInfo.CurrentCulture);

    internal static string FormatSize(long bytes) =>
        (bytes / 1024d / 1024d).ToString("0.##", CultureInfo.CurrentCulture) + " MB";

    internal static string FormatLsn(decimal lsn) => lsn.ToString("0", CultureInfo.InvariantCulture);

    internal static string PlanErrorMessage(Localizer language, RestorePlanError error) => language[error switch
    {
        RestorePlanError.NoBackupSelected => "RestorePlanNoBackupSelected",
        RestorePlanError.NoFullBackup => "RestorePlanNoFullBackup",
        RestorePlanError.MultipleFullBackups => "RestorePlanMultipleFullBackups",
        RestorePlanError.DifferentialNotBasedOnFull => "RestorePlanDifferentialNotBasedOnFull",
        RestorePlanError.LogChainBroken => "RestorePlanLogChainBroken",
        _ => "RestorePlanUnsupportedComponent"
    }];
}

/// <summary>General page: Source (Database history or Device), Destination (with Timeline...)
/// and the Restore plan grid (P2-012 §4, §5).</summary>
internal sealed class RestoreDatabaseGeneralPage : Grid
{
    /// <summary>Documented backup set columns (P2-012 §5) with their widths.</summary>
    internal static readonly (string Key, double Width)[] Columns =
    [
        ("RestoreColumnRestore", 60), ("RestoreColumnName", 180), ("RestoreColumnComponent", 90),
        ("RestoreColumnType", 110), ("RestoreColumnServer", 110), ("RestoreColumnDatabase", 110),
        ("RestoreColumnPosition", 70), ("RestoreColumnFirstLsn", 160), ("RestoreColumnLastLsn", 160),
        ("RestoreColumnCheckpointLsn", 160), ("RestoreColumnFullLsn", 160), ("RestoreColumnStartDate", 150),
        ("RestoreColumnFinishDate", 150), ("RestoreColumnSize", 90), ("RestoreColumnUserName", 110),
        ("RestoreColumnExpiration", 150)
    ];

    private readonly Localizer _language;
    private readonly RestoreDatabaseModel _model;
    private readonly string _server;
    private readonly Func<Func<IRestoreDatabaseSession, CancellationToken, Task>, Task> _run;
    private readonly Func<Window> _owner;
    private readonly RadioButton _databaseSource = new() { Name = "RestoreSourceFromDatabase", GroupName = "RestoreSource" };
    private readonly ComboBox _historyDatabase = new() { Name = "RestoreHistoryDatabase", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly RadioButton _deviceSource = new() { Name = "RestoreSourceFromDevice", GroupName = "RestoreSource" };
    private readonly TextBox _device = new() { Name = "RestoreDevicePath", IsReadOnly = true };
    private readonly Button _browse = new() { Name = "RestoreDeviceBrowse", Content = "...", MinWidth = 32 };
    private readonly ComboBox _sourceDatabase = new() { Name = "RestoreSourceDatabase", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _destination = new() { Name = "RestoreDestinationDatabase", IsEditable = true, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _restoreTo = new() { Name = "RestoreToValue", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _timeline;
    private readonly TextBlock _banner = new() { Name = "RestorePlanBanner", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Grid _sets = new() { Name = "RestoreBackupSets" };
    private readonly Button _verify;
    private readonly List<CheckBox> _checks = [];
    private IReadOnlyList<RestoreBackupSet> _shownSets = [];
    private string? _filesFor;
    private bool _updating;

    public RestoreDatabaseGeneralPage(Localizer language, RestoreDatabaseModel model, string server,
        Func<Func<IRestoreDatabaseSession, CancellationToken, Task>, Task> run, Func<Window> owner)
    {
        _language = language;
        _model = model;
        _server = server;
        _run = run;
        _owner = owner;
        RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*,Auto");
        RowSpacing = 6;

        _banner.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("ErrorForegroundBrush"));
        AutomationProperties.SetLiveSetting(_banner, AutomationLiveSetting.Assertive);
        AddRow(_banner, 0);

        _databaseSource.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "RestoreSourceDatabaseOption"));
        _deviceSource.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "RestoreSourceDeviceOption"));
        AutomationProperties.SetName(_historyDatabase, language["RestoreHistoryDatabaseName"]);
        AutomationProperties.SetName(_device, language["RestoreSourceDeviceOption"]);
        AutomationProperties.SetName(_browse, language["RestoreBrowseDevices"]);
        ToolTip.SetTip(_browse, language["RestoreBrowseDevices"]);
        AutomationProperties.SetName(_sourceDatabase, language["RestoreSourceDatabaseName"]);

        _databaseSource.IsCheckedChanged += async (_, _) =>
        {
            if (_updating || _databaseSource.IsChecked != true)
                return;
            _model.SourceMode = RestoreSourceMode.Database;
            await LoadFilesAsync(ignoreFileListErrors: true);
        };
        _deviceSource.IsCheckedChanged += async (_, _) =>
        {
            if (_updating || _deviceSource.IsChecked != true)
                return;
            _model.SourceMode = RestoreSourceMode.Device;
            await LoadFilesAsync();
        };
        _historyDatabase.SelectionChanged += async (_, _) =>
        {
            if (_updating || _historyDatabase.SelectedItem is not string name)
                return;
            await LoadHistoryDatabaseAsync(name);
        };
        _browse.Click += async (_, _) => await BrowseDevicesAsync();
        _sourceDatabase.SelectionChanged += async (_, _) =>
        {
            if (_updating || _sourceDatabase.SelectedItem is not string name)
                return;
            _model.SourceDatabase = name;
            await LoadFilesAsync();
        };

        var source = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8, RowSpacing = 6 };
        source.RowDefinitions = new RowDefinitions("Auto,Auto,Auto");
        Place(source, _databaseSource, 0, 0);
        Place(source, _historyDatabase, 0, 1);
        Place(source, _deviceSource, 1, 0);
        Place(source, _device, 1, 1);
        Place(source, _browse, 1, 2);
        var sourceDatabaseLabel = RestoreDatabaseDialog.Label(language, "RestoreDatabaseLabel");
        sourceDatabaseLabel.Margin = new Thickness(24, 0, 0, 0);
        Place(source, sourceDatabaseLabel, 2, 0);
        Place(source, _sourceDatabase, 2, 1);
        AddRow(Section("RestoreSourceSection", source), 1);

        AutomationProperties.SetName(_destination, language["RestoreDestinationDatabaseName"]);
        _destination.PropertyChanged += (_, args) =>
        {
            if (!_updating && args.Property == ComboBox.TextProperty)
                _model.DestinationDatabase = _destination.Text ?? string.Empty;
        };
        _timeline = RestoreDatabaseDialog.MakeButton(language, "RestoreTimeline", "RestoreTimeline");
        _timeline.Click += async (_, _) => await OpenTimelineAsync();
        var destination = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8, RowSpacing = 6 };
        destination.RowDefinitions = new RowDefinitions("Auto,Auto");
        Place(destination, RestoreDatabaseDialog.Label(language, "RestoreDatabaseLabel"), 0, 0);
        Place(destination, _destination, 0, 1);
        Place(destination, RestoreDatabaseDialog.Label(language, "RestoreToLabel"), 1, 0);
        Place(destination, _restoreTo, 1, 1);
        Place(destination, _timeline, 1, 2);
        AddRow(Section("RestoreDestinationSection", destination), 2);

        AddRow(RestoreDatabaseDialog.Caption(language, "RestorePlanSection"), 3);
        AddRow(RestoreDatabaseDialog.Label(language, "RestoreBackupSetsLabel"), 4);
        AutomationProperties.SetName(_sets, language["RestoreBackupSetsLabel"]);
        var scroller = new ScrollViewer
        {
            Name = "RestoreBackupSetsScroller",
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _sets,
            MinHeight = 120
        };
        var outline = new Border { BorderThickness = new Thickness(1), Child = scroller };
        outline.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        AddRow(outline, 6);

        _verify = RestoreDatabaseDialog.MakeButton(language, "RestoreVerifyMedia", "RestoreVerifyMedia");
        _verify.HorizontalAlignment = HorizontalAlignment.Right;
        _verify.Click += async (_, _) => await VerifyAsync();
        AddRow(_verify, 7);

        _model.Changed += (_, _) => Refresh();
        Refresh();
    }

    public async Task LoadAsync(IRestoreDatabaseSession session, CancellationToken cancellationToken)
    {
        var databases = await session.ListDatabasesAsync(cancellationToken);
        var historyDatabases = await session.ListBackupHistoryDatabasesAsync(cancellationToken);
        var (dataFolder, logFolder) = await session.LoadDefaultFileFoldersAsync(cancellationToken);
        _model.SetExistingDatabases(databases);
        _model.SetHistoryDatabases(historyDatabases);
        _model.SetDefaultFolders(dataFolder, logFolder);
        _updating = true;
        _destination.ItemsSource = databases;
        _destination.Text = _model.DestinationDatabase;
        _updating = false;

        if (!string.IsNullOrWhiteSpace(_model.InitialDatabase) &&
            historyDatabases.FirstOrDefault(db => string.Equals(db, _model.InitialDatabase, StringComparison.OrdinalIgnoreCase)) is { } initialHistory)
        {
            var sets = await session.ReadBackupHistoryAsync(initialHistory, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _filesFor = null;
            _model.SetHistoryBackupSets(initialHistory, sets);
            await LoadFilesAsync(session, cancellationToken, ignoreFileListErrors: true);
        }
    }

    public string? Validate()
    {
        if (_model.PlanError is { } error)
            return RestoreDatabaseDialog.PlanErrorMessage(_language, error);
        return string.IsNullOrWhiteSpace(_model.DestinationDatabase) ? _language["RestoreDestinationRequired"] : null;
    }

    public void FocusInvalid()
    {
        if (_model.PlanError is RestorePlanError.NoBackupSelected && _model.BackupSets.Count == 0)
            (_model.SourceMode == RestoreSourceMode.Database ? (Control)_historyDatabase : _browse).Focus();
        else if (_model.PlanError is not null && _checks.Count > 0)
            _checks[0].Focus();
        else
            _destination.Focus();
    }

    private async Task LoadHistoryDatabaseAsync(string databaseName) => await _run(async (session, token) =>
    {
        var sets = await session.ReadBackupHistoryAsync(databaseName, token);
        token.ThrowIfCancellationRequested();
        _filesFor = null;
        _model.SetHistoryBackupSets(databaseName, sets);
        await LoadFilesAsync(session, token, ignoreFileListErrors: true);
    });

    private async Task BrowseDevicesAsync() => await _run(async (session, token) =>
    {
        var directory = await session.LoadDefaultBackupDirectoryAsync(token);
        var dialog = new RestoreSelectDevicesDialog(_language, _server, _model.Devices, directory, session);
        var devices = await dialog.ShowDialog<IReadOnlyList<string>?>(_owner());
        if (devices is null)
            return;

        var loaded = new List<(string, IReadOnlyList<RestoreBackupSet>)>();
        foreach (var device in devices)
            loaded.Add((device, await session.ReadBackupSetsAsync(device, token)));
        token.ThrowIfCancellationRequested();
        _filesFor = null;
        _model.SetDevices(loaded);
        await LoadFilesAsync(session, token, ignoreFileListErrors: false);
    });

    private async Task OpenTimelineAsync()
    {
        if (_model.TimelineRange is not { } range)
            return;
        var dialog = new RestoreTimelineDialog(_language, _model.SourceDatabase, _model.BackupSets, range, _model.TargetTime);
        var selection = await dialog.ShowDialog<RestoreTimelineSelection?>(_owner());
        if (selection is null)
            return;
        _model.TargetTime = selection.TargetTime;
        await LoadFilesAsync(ignoreFileListErrors: _model.SourceMode == RestoreSourceMode.Database);
    }

    private Task LoadFilesAsync(bool ignoreFileListErrors = false) =>
        _run((session, token) => LoadFilesAsync(session, token, ignoreFileListErrors));

    private async Task LoadFilesAsync(IRestoreDatabaseSession session, CancellationToken token, bool ignoreFileListErrors)
    {
        var full = _model.CheckedSets.FirstOrDefault(set => set.Type == RestoreBackupType.Full) ??
            _model.BackupSets.FirstOrDefault(set => set.Type == RestoreBackupType.Full);
        var key = full is null ? null : full.DevicePath + "\n" + full.Position.ToString(CultureInfo.InvariantCulture);
        if (key == _filesFor)
            return;
        _filesFor = key;
        if (full is null)
        {
            _model.SetFiles([]);
            return;
        }

        try
        {
            _model.SetFiles(await session.ReadFileListAsync(full, token));
        }
        catch (Exception error) when (ignoreFileListErrors && error is not OperationCanceledException)
        {
            // A history entry's backup file may have been moved or removed; keep the history grid usable
            // so the user can inspect sets or run Verify Backup Media.
            _model.SetFiles([]);
        }
    }

    private async Task VerifyAsync() => await _run(async (session, token) =>
    {
        var lines = new List<string>();
        foreach (var set in _model.CheckedSets)
        {
            var result = await session.VerifyAsync(set, token);
            token.ThrowIfCancellationRequested();
            var name = string.IsNullOrWhiteSpace(set.Name) ? FormatTypeOf(set) : set.Name;
            lines.Add(result.IsValid
                ? _language.Format("RestoreVerifyValid", name, set.Position, set.DevicePath)
                : _language.Format("RestoreVerifyInvalid", name, set.Position, set.DevicePath, result.Message));
        }

        await RestoreDatabaseDialog.ShowNoticeAsync(_owner(), _language, "RestoreVerifyReport",
            string.Join(Environment.NewLine, lines));
    });

    private string FormatTypeOf(RestoreBackupSet set) => RestoreDatabaseDialog.FormatType(_language, set.Type);

    private void Refresh()
    {
        _updating = true;
        var isDatabaseMode = _model.SourceMode == RestoreSourceMode.Database;
        _databaseSource.IsChecked = isDatabaseMode;
        _deviceSource.IsChecked = !isDatabaseMode;
        _historyDatabase.IsEnabled = isDatabaseMode;
        _device.IsEnabled = !isDatabaseMode;
        _browse.IsEnabled = !isDatabaseMode;
        _sourceDatabase.IsEnabled = !isDatabaseMode;

        var historyDatabases = _model.HistoryDatabases;
        if (!(_historyDatabase.ItemsSource is IReadOnlyList<string> shownHistory && shownHistory.SequenceEqual(historyDatabases)))
            _historyDatabase.ItemsSource = historyDatabases;
        _historyDatabase.SelectedItem = _model.HistoryDatabase;

        _device.Text = string.Join("; ", _model.Devices);
        var databases = _model.SourceDatabases;
        if (!(_sourceDatabase.ItemsSource is IReadOnlyList<string> shown && shown.SequenceEqual(databases)))
            _sourceDatabase.ItemsSource = databases;
        _sourceDatabase.SelectedItem = isDatabaseMode ? null : _model.SourceDatabase;
        if (!string.Equals(_destination.Text ?? string.Empty, _model.DestinationDatabase, StringComparison.Ordinal))
            _destination.Text = _model.DestinationDatabase;
        _updating = false;

        var sets = _model.BackupSets;
        if (!sets.SequenceEqual(_shownSets))
            BuildRows(sets);
        for (var index = 0; index < _checks.Count; index++)
            _checks[index].IsChecked = _model.IsChecked(_shownSets[index]);

        _restoreTo.Text = _model.TargetTime is { } target
            ? _language.Format("RestoreToSpecificTime", RestoreDatabaseDialog.FormatDate(target))
            : _model.LastPlannedSet is { } last
                ? _language.Format("RestoreToLastBackup", RestoreDatabaseDialog.FormatDate(last.FinishDate))
                : _language["RestoreToLastBackupNone"];
        _timeline.IsEnabled = _model.TimelineRange is not null;
        _verify.IsEnabled = _model.CheckedSets.Count > 0;

        var error = _model.BackupSets.Count == 0 ? null : _model.PlanError;
        _banner.Text = error is { } planError ? RestoreDatabaseDialog.PlanErrorMessage(_language, planError) : null;
        _banner.IsVisible = error is not null;
    }

    private void BuildRows(IReadOnlyList<RestoreBackupSet> sets)
    {
        _shownSets = sets;
        _checks.Clear();
        _sets.Children.Clear();
        _sets.RowDefinitions.Clear();
        _sets.ColumnDefinitions = new ColumnDefinitions(string.Join(",",
            Columns.Select(column => column.Width.ToString(CultureInfo.InvariantCulture))));
        _sets.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var column = 0; column < Columns.Length; column++)
        {
            var header = RestoreDatabaseDialog.Caption(_language, Columns[column].Key);
            header.Name = Columns[column].Key;
            header.Margin = new Thickness(4, 2);
            header.TextTrimming = TextTrimming.CharacterEllipsis;
            Place(_sets, header, 0, column);
        }

        for (var index = 0; index < sets.Count; index++)
        {
            var set = sets[index];
            var row = index + 1;
            _sets.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var check = new CheckBox { Name = "RestoreSetCheck", HorizontalAlignment = HorizontalAlignment.Center };
            var label = set.Name ?? RestoreDatabaseDialog.FormatType(_language, set.Type);
            AutomationProperties.SetName(check, _language.Format("RestoreSetCheckName", label, set.Position));
            check.IsCheckedChanged += (_, _) =>
            {
                if (!_updating)
                    _model.SetChecked(set, check.IsChecked == true);
            };
            _checks.Add(check);
            Place(_sets, check, row, 0);
            string[] cells =
            [
                set.Name ?? string.Empty,
                _language[set.IsFileComponent ? "RestoreComponentFile" : "RestoreComponentDatabase"],
                RestoreDatabaseDialog.FormatType(_language, set.Type),
                set.ServerName,
                set.DatabaseName,
                set.Position.ToString(CultureInfo.CurrentCulture),
                RestoreDatabaseDialog.FormatLsn(set.FirstLsn),
                RestoreDatabaseDialog.FormatLsn(set.LastLsn),
                RestoreDatabaseDialog.FormatLsn(set.CheckpointLsn),
                RestoreDatabaseDialog.FormatLsn(set.DatabaseBackupLsn),
                RestoreDatabaseDialog.FormatDate(set.StartDate),
                RestoreDatabaseDialog.FormatDate(set.FinishDate),
                RestoreDatabaseDialog.FormatSize(set.Size),
                set.UserName,
                set.Expiration is { } expiration ? RestoreDatabaseDialog.FormatDate(expiration) : string.Empty
            ];
            for (var column = 0; column < cells.Length; column++)
            {
                var cell = new TextBlock
                {
                    Name = "RestoreSetCell",
                    Text = cells[column],
                    Margin = new Thickness(4, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                ToolTip.SetTip(cell, cells[column]);
                Place(_sets, cell, row, column + 1);
            }
        }
    }

    private Control Section(string key, Control content)
    {
        var panel = new StackPanel { Spacing = 6, Children = { RestoreDatabaseDialog.Caption(_language, key) } };
        content.Margin = new Thickness(12, 0, 0, 6);
        panel.Children.Add(content);
        return panel;
    }

    private void AddRow(Control control, int row)
    {
        SetRow(control, row);
        Children.Add(control);
    }

    private static void Place(Grid grid, Control control, int row, int column)
    {
        SetRow(control, row);
        SetColumn(control, column);
        grid.Children.Add(control);
    }
}

/// <summary>Select backup devices (P2-012 §5): media type File, list with Add (server file picker),
/// Remove and Contents. Closes with the device paths, or null on Cancel.</summary>
internal sealed class RestoreSelectDevicesDialog : Window
{
    internal static ServerFileFilter[] BackupFilters(Localizer language) =>
    [
        new(language["RestoreFilterBackupFiles"], "*.bak"),
        new(language["RestoreFilterLogBackupFiles"], "*.trn")
    ];

    private readonly Localizer _language;
    private readonly string _server;
    private readonly string _startDirectory;
    private readonly IRestoreDatabaseSession _session;
    private readonly ListBox _media = new() { Name = "RestoreDevicesList", SelectionMode = SelectionMode.Single };
    private readonly List<string> _paths;
    private readonly Button _ok;
    private readonly Button _remove;
    private readonly Button _contents;
    private CancellationTokenSource? _busy;

    public RestoreSelectDevicesDialog(Localizer language, string server, IReadOnlyList<string> devices,
        string startDirectory, IRestoreDatabaseSession session)
    {
        _language = language;
        _server = server;
        _startDirectory = startDirectory;
        _session = session;
        _paths = [.. devices];
        Name = "RestoreSelectDevices";
        Title = language["RestoreSelectDevicesTitle"];
        Width = 560;
        Height = 380;
        MinWidth = 420;
        MinHeight = 300;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var mediaType = new ComboBox
        {
            Name = "RestoreDevicesMediaType",
            ItemsSource = new[] { language["RestoreMediaTypeFile"] },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(mediaType, language["RestoreMediaTypeLabel"]);
        AutomationProperties.SetName(_media, language["RestoreBackupMediaLabel"]);
        _media.SelectionChanged += (_, _) => UpdateButtons();

        var add = RestoreDatabaseDialog.MakeButton(language, "RestoreDevicesAdd", "RestoreDevicesAdd");
        add.Click += async (_, _) => await AddAsync();
        _remove = RestoreDatabaseDialog.MakeButton(language, "RestoreDevicesRemove", "RestoreDevicesRemove");
        _remove.Click += (_, _) =>
        {
            if (_media.SelectedItem is string path)
            {
                _paths.Remove(path);
                Rebind();
            }
        };
        _contents = RestoreDatabaseDialog.MakeButton(language, "RestoreDevicesContents", "RestoreDevicesContents");
        _contents.Click += async (_, _) => await ShowContentsAsync();
        _ok = RestoreDatabaseDialog.MakeButton(language, "RestoreDevicesOK", "ErrorOk");
        _ok.IsDefault = true;
        _ok.Click += (_, _) => Close((IReadOnlyList<string>)_paths.ToList());
        var cancel = RestoreDatabaseDialog.MakeButton(language, "RestoreDevicesCancel", "WizardCancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);

        var mediaRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        mediaRow.Children.Add(RestoreDatabaseDialog.Label(language, "RestoreMediaTypeLabel"));
        Grid.SetColumn(mediaType, 1);
        mediaRow.Children.Add(mediaType);
        var buttons = new StackPanel { Spacing = 6, Children = { add, _remove, _contents } };
        var list = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        var outline = new Border { BorderThickness = new Thickness(1), Child = _media };
        outline.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        list.Children.Add(outline);
        Grid.SetColumn(buttons, 1);
        list.Children.Add(buttons);
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { _ok, cancel }
        };
        var layout = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 8 };
        Add(layout, mediaRow, 0);
        Add(layout, RestoreDatabaseDialog.Label(language, "RestoreBackupMediaLabel"), 1);
        Add(layout, list, 2);
        Add(layout, footer, 3);
        Content = layout;
        Closed += (_, _) => _busy?.Cancel();
        Rebind();
    }

    internal IReadOnlyList<string> Paths => _paths;

    /// <summary>Test hook replacing the server file picker.</summary>
    internal Func<Task<string?>>? PickFile { get; set; }

    internal async Task AddAsync()
    {
        string? path;
        if (PickFile is { } pick)
        {
            path = await pick();
        }
        else
        {
            var location = ServerPath.Parse(_startDirectory) ?? ServerPath.Parse(NewDatabaseDefaults.FallbackPath)!;
            _busy = new CancellationTokenSource();
            var picker = new ServerPathPicker(_language, _server, location, _session.ListDirectoryAsync, BackupFilters(_language));
            path = await picker.PickAsync(this, _busy.Token);
        }

        if (string.IsNullOrWhiteSpace(path) || _paths.Contains(path, StringComparer.Ordinal))
            return;
        _paths.Add(path);
        Rebind();
        _media.SelectedItem = path;
    }

    private async Task ShowContentsAsync()
    {
        if (_media.SelectedItem is not string path)
            return;
        string text;
        try
        {
            _busy = new CancellationTokenSource();
            var sets = await _session.ReadBackupSetsAsync(path, _busy.Token);
            text = sets.Count == 0
                ? _language["RestoreDevicesContentsEmpty"]
                : string.Join(Environment.NewLine, sets.Select(set => _language.Format("RestoreDevicesContentsLine",
                    set.Position, set.Name ?? string.Empty, RestoreDatabaseDialog.FormatType(_language, set.Type),
                    set.DatabaseName, RestoreDatabaseDialog.FormatDate(set.FinishDate))));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await new ErrorDialog(Title, _language["TaskError"], Tsdm.Data.OperationErrors.Capture(error)).ShowDialog(this);
            return;
        }

        await RestoreDatabaseDialog.ShowNoticeAsync(this, _language, "RestoreDevicesContentsReport", text);
    }

    private void Rebind()
    {
        _media.ItemsSource = _paths.ToList();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _remove.IsEnabled = _media.SelectedItem is string;
        _contents.IsEnabled = _media.SelectedItem is string;
        _ok.IsEnabled = _paths.Count > 0;
    }

    private static void Add(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }
}
