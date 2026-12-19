using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Files page (P2-012 §4, §5, §7.2): relocate all files to two folders, or edit each
/// Restore As path, with a banner when a copy would reuse the source database's files.</summary>
internal sealed class RestoreDatabaseFilesPage : Grid
{
    private static readonly string[] HeaderKeys =
        ["RestoreFilesLogicalName", "RestoreFilesFileType", "RestoreFilesOriginalName", "RestoreFilesRestoreAs"];

    private readonly Localizer _language;
    private readonly RestoreDatabaseModel _model;
    private readonly string _server;
    private readonly Func<Func<IRestoreDatabaseSession, CancellationToken, Task>, Task> _run;
    private readonly Func<Window> _owner;
    private readonly TextBlock _banner = new() { Name = "RestoreFilesBanner", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly CheckBox _relocate = new() { Name = "RestoreRelocateAll" };
    private readonly TextBox _dataFolder = new() { Name = "RestoreDataFolder" };
    private readonly TextBox _logFolder = new() { Name = "RestoreLogFolder" };
    private readonly Button _dataBrowse = new() { Name = "RestoreDataFolderBrowse", Content = "...", MinWidth = 32 };
    private readonly Button _logBrowse = new() { Name = "RestoreLogFolderBrowse", Content = "...", MinWidth = 32 };
    private readonly Grid _files = new() { Name = "RestoreFiles", ColumnDefinitions = new ColumnDefinitions("110,80,*,1.4*,Auto") };
    private readonly List<TextBox> _restoreAs = [];
    private IReadOnlyList<RestoreBackupFile> _shownFiles = [];
    private bool _updating;

    public RestoreDatabaseFilesPage(Localizer language, RestoreDatabaseModel model, string server,
        Func<Func<IRestoreDatabaseSession, CancellationToken, Task>, Task> run, Func<Window> owner)
    {
        _language = language;
        _model = model;
        _server = server;
        _run = run;
        _owner = owner;
        RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*");
        RowSpacing = 8;

        _banner.Bind(TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("ErrorForegroundBrush"));
        AutomationProperties.SetLiveSetting(_banner, AutomationLiveSetting.Polite);
        Add(this, _banner, 0, 0);

        _relocate.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "RestoreRelocateAll"));
        _relocate.IsCheckedChanged += (_, _) =>
        {
            if (!_updating)
                _model.RelocateAllFiles = _relocate.IsChecked == true;
        };
        Add(this, _relocate, 1, 0);

        var folders = new Grid
        {
            Margin = new Thickness(24, 0, 0, 0),
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 6
        };
        AddFolderRow(folders, 0, "RestoreDataFolderLabel", _dataFolder, _dataBrowse, value => _model.DataFileFolder = value);
        AddFolderRow(folders, 1, "RestoreLogFolderLabel", _logFolder, _logBrowse, value => _model.LogFileFolder = value);
        _dataBrowse.Click += async (_, _) => await BrowseFolderAsync(_model.DataFileFolder, path => _model.DataFileFolder = path);
        _logBrowse.Click += async (_, _) => await BrowseFolderAsync(_model.LogFileFolder, path => _model.LogFileFolder = path);
        Add(this, folders, 2, 0);

        AutomationProperties.SetName(_files, language["RestoreDatabasePageFiles"]);
        var scroller = new ScrollViewer { Content = _files, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Add(this, scroller, 3, 0);
        _model.Changed += (_, _) => Refresh();
        Refresh();
    }

    public IReadOnlyList<RestoreBackupFile> Files => _model.Files;

    public string? Validate() => _model.FilesError switch
    {
        RestoreOptionsError.RelocateFolderRequired => _language["RestoreFilesFolderRequired"],
        RestoreOptionsError.RestoreAsRequired => _language["RestoreFilesRestoreAsRequired"],
        RestoreOptionsError.RestoreAsDuplicate => _language["RestoreFilesRestoreAsDuplicate"],
        _ => null
    };

    public void FocusInvalid()
    {
        if (_model.FilesError == RestoreOptionsError.RelocateFolderRequired)
        {
            (string.IsNullOrWhiteSpace(_model.DataFileFolder) ? _dataFolder : _logFolder).Focus();
            return;
        }

        var paths = _model.Files.Select(file => _model.RestoreAs(file).Trim()).ToList();
        var index = paths.FindIndex(path => path.Length == 0 ||
            paths.Count(other => string.Equals(other, path, StringComparison.OrdinalIgnoreCase)) > 1);
        if (index >= 0 && index < _restoreAs.Count)
            _restoreAs[index].Focus();
    }

    private void Refresh()
    {
        _updating = true;
        _relocate.IsChecked = _model.RelocateAllFiles;
        SetText(_dataFolder, _model.DataFileFolder);
        SetText(_logFolder, _model.LogFileFolder);
        _dataFolder.IsEnabled = _dataBrowse.IsEnabled = _model.RelocateAllFiles;
        _logFolder.IsEnabled = _logBrowse.IsEnabled = _model.RelocateAllFiles;
        if (!_model.Files.SequenceEqual(_shownFiles))
            BuildRows(_model.Files);
        for (var index = 0; index < _restoreAs.Count; index++)
            SetText(_restoreAs[index], _model.RestoreAs(_shownFiles[index]));
        _updating = false;

        var colliding = _model.FilesCollidingWithSource;
        _banner.Text = colliding.Count == 0
            ? null
            : _language.Format("RestoreFilesCollideWithSource", _model.SourceDatabase, colliding[0].PhysicalName);
        _banner.IsVisible = colliding.Count > 0;
    }

    private void BuildRows(IReadOnlyList<RestoreBackupFile> files)
    {
        _shownFiles = files;
        _restoreAs.Clear();
        _files.Children.Clear();
        _files.RowDefinitions.Clear();
        _files.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var column = 0; column < HeaderKeys.Length; column++)
        {
            var header = RestoreDatabaseDialog.Caption(_language, HeaderKeys[column]);
            header.Margin = new Thickness(4, 2);
            Add(_files, header, 0, column);
        }

        for (var index = 0; index < files.Count; index++)
        {
            var file = files[index];
            var row = index + 1;
            _files.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            string[] cells =
            [
                file.LogicalName,
                _language[file.Type switch
                {
                    'L' => "RestoreFileTypeLog",
                    'S' => "RestoreFileTypeFilestream",
                    'F' => "RestoreFileTypeFullText",
                    _ => "RestoreFileTypeData"
                }],
                file.PhysicalName
            ];
            for (var column = 0; column < cells.Length; column++)
            {
                var cell = new TextBlock
                {
                    Name = "RestoreFileCell",
                    Text = cells[column],
                    Margin = new Thickness(4, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                ToolTip.SetTip(cell, cells[column]);
                Add(_files, cell, row, column);
            }

            var restoreAs = new TextBox { Name = "RestoreAsPath", Margin = new Thickness(4, 2) };
            AutomationProperties.SetName(restoreAs, _language.Format("RestoreAsPathName", file.LogicalName));
            restoreAs.PropertyChanged += (_, args) =>
            {
                if (!_updating && args.Property == TextBox.TextProperty)
                    _model.SetRestoreAs(file, restoreAs.Text ?? string.Empty);
            };
            _restoreAs.Add(restoreAs);
            Add(_files, restoreAs, row, 3);
            var browse = new Button { Name = "RestoreAsBrowse", Content = "...", MinWidth = 32, Margin = new Thickness(0, 2) };
            var browseName = _language.Format("RestoreAsBrowseName", file.LogicalName);
            AutomationProperties.SetName(browse, browseName);
            ToolTip.SetTip(browse, browseName);
            browse.Click += async (_, _) =>
            {
                var current = _model.RestoreAs(file);
                await BrowseFolderAsync(ServerPathText.Directory(current),
                    folder => _model.SetRestoreAs(file, ServerPathText.Combine(folder, ServerPathText.FileName(current))));
            };
            Add(_files, browse, row, 4);
        }
    }

    private void AddFolderRow(Grid grid, int row, string labelKey, TextBox box, Button browse, Action<string> apply)
    {
        Add(grid, RestoreDatabaseDialog.Label(_language, labelKey), row, 0);
        AutomationProperties.SetName(box, _language[labelKey]);
        box.PropertyChanged += (_, args) =>
        {
            if (!_updating && args.Property == TextBox.TextProperty)
                apply(box.Text ?? string.Empty);
        };
        Add(grid, box, row, 1);
        AutomationProperties.SetName(browse, _language.Format("RestoreBrowseFolderName", _language[labelKey]));
        Add(grid, browse, row, 2);
    }

    private Task BrowseFolderAsync(string start, Action<string> apply) => _run(async (session, token) =>
    {
        var location = ServerPath.Parse(start) ??
            ServerPath.Parse(_model.DefaultDataFolder) ?? ServerPath.Parse(NewDatabaseDefaults.FallbackPath)!;
        var picker = new ServerPathPicker(_language, _server, location, session.ListDirectoryAsync);
        if (await picker.PickAsync(_owner(), token) is { Length: > 0 } path)
            apply(path);
    });

    private static void SetText(TextBox box, string text)
    {
        if (!string.Equals(box.Text ?? string.Empty, text, StringComparison.Ordinal))
            box.Text = text;
    }

    private static void Add(Grid grid, Control control, int row, int column)
    {
        SetRow(control, row);
        SetColumn(control, column);
        grid.Children.Add(control);
    }
}

/// <summary>Options page (P2-012 §4, §5): restore options, recovery state, server connections and
/// the per-backup prompt. Tail-log backup before restore is a later, optional feature.</summary>
internal sealed class RestoreDatabaseOptionsPage : StackPanel
{
    private readonly Localizer _language;
    private readonly RestoreDatabaseModel _model;
    private readonly string _server;
    private readonly Func<Func<IRestoreDatabaseSession, CancellationToken, Task>, Task> _run;
    private readonly Func<Window> _owner;
    private readonly CheckBox _replace = new() { Name = "RestoreReplace" };
    private readonly CheckBox _keepReplication = new() { Name = "RestoreKeepReplication" };
    private readonly CheckBox _restrictedUser = new() { Name = "RestoreRestrictedUser" };
    private readonly ComboBox _recovery = new() { Name = "RestoreRecoveryState", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _standby = new() { Name = "RestoreStandbyFile" };
    private readonly Button _standbyBrowse = new() { Name = "RestoreStandbyFileBrowse", Content = "...", MinWidth = 32 };
    private readonly CheckBox _closeConnections = new() { Name = "RestoreCloseConnections" };
    private readonly CheckBox _prompt = new() { Name = "RestorePromptEachBackup" };
    private bool _updating;

    public RestoreDatabaseOptionsPage(Localizer language, RestoreDatabaseModel model, string server,
        Func<Func<IRestoreDatabaseSession, CancellationToken, Task>, Task> run, Func<Window> owner)
    {
        _language = language;
        _model = model;
        _server = server;
        _run = run;
        _owner = owner;
        Spacing = 6;

        Children.Add(RestoreDatabaseDialog.Caption(language, "RestoreOptionsSection"));
        Bind(_replace, "RestoreReplace", value => _model.Replace = value);
        Bind(_keepReplication, "RestoreKeepReplication", value => _model.KeepReplication = value);
        Bind(_restrictedUser, "RestoreRestrictedUser", value => _model.RestrictedUser = value);
        Children.Add(Indent(_replace));
        Children.Add(Indent(_keepReplication));
        Children.Add(Indent(_restrictedUser));

        _recovery.ItemsSource = new[]
        {
            language["RestoreRecoveryWithRecovery"],
            language["RestoreRecoveryWithNoRecovery"],
            language["RestoreRecoveryWithStandby"]
        };
        AutomationProperties.SetName(_recovery, language["RestoreRecoveryStateLabel"]);
        _recovery.SelectionChanged += (_, _) =>
        {
            if (!_updating && _recovery.SelectedIndex >= 0)
                _model.RecoveryState = (RestoreRecoveryState)_recovery.SelectedIndex;
        };
        AutomationProperties.SetName(_standby, language["RestoreStandbyFileLabel"]);
        _standby.PropertyChanged += (_, args) =>
        {
            if (!_updating && args.Property == TextBox.TextProperty)
                _model.StandbyFile = _standby.Text ?? string.Empty;
        };
        AutomationProperties.SetName(_standbyBrowse, language.Format("RestoreBrowseFolderName", language["RestoreStandbyFileLabel"]));
        _standbyBrowse.Click += async (_, _) => await BrowseStandbyAsync();
        var recovery = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 6
        };
        Place(recovery, RestoreDatabaseDialog.Label(language, "RestoreRecoveryStateLabel"), 0, 0);
        Place(recovery, _recovery, 0, 1);
        Place(recovery, RestoreDatabaseDialog.Label(language, "RestoreStandbyFileLabel"), 1, 0);
        Place(recovery, _standby, 1, 1);
        Place(recovery, _standbyBrowse, 1, 2);
        Children.Add(Indent(recovery));

        Children.Add(RestoreDatabaseDialog.Caption(language, "RestoreTailLogSection"));
        var tailLog = new CheckBox { Name = "RestoreTailLog", IsEnabled = false };
        tailLog.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "RestoreTailLog"));
        ToolTip.SetTip(tailLog, language["RestoreTailLogUnavailable"]);
        Children.Add(Indent(tailLog));

        Children.Add(RestoreDatabaseDialog.Caption(language, "RestoreConnectionsSection"));
        Bind(_closeConnections, "RestoreCloseConnections", value => _model.CloseExistingConnections = value);
        Children.Add(Indent(_closeConnections));

        Children.Add(RestoreDatabaseDialog.Caption(language, "RestorePromptSection"));
        Bind(_prompt, "RestorePromptEachBackup", value => _model.PromptBeforeEachBackup = value);
        Children.Add(Indent(_prompt));

        _model.Changed += (_, _) => Refresh();
        Refresh();
    }

    public string? Validate() =>
        _model.OptionsError == RestoreOptionsError.StandbyFileRequired ? _language["RestoreStandbyFileRequired"] : null;

    public void FocusInvalid() => _standby.Focus();

    private void Refresh()
    {
        _updating = true;
        _replace.IsChecked = _model.Replace;
        _keepReplication.IsEnabled = _model.CanKeepReplication;
        _keepReplication.IsChecked = _model.KeepReplication;
        _restrictedUser.IsChecked = _model.RestrictedUser;
        _recovery.SelectedIndex = (int)_model.RecoveryState;
        var standby = _model.RecoveryState == RestoreRecoveryState.Standby;
        _standby.IsEnabled = _standbyBrowse.IsEnabled = standby;
        if (!string.Equals(_standby.Text ?? string.Empty, _model.StandbyFile, StringComparison.Ordinal))
            _standby.Text = _model.StandbyFile;
        _closeConnections.IsChecked = _model.CloseExistingConnections;
        _prompt.IsChecked = _model.PromptBeforeEachBackup;
        _updating = false;
    }

    private void Bind(CheckBox box, string key, Action<bool> apply)
    {
        // A TextBlock keeps the underscores of WITH KEEP_REPLICATION visible (no access-key parsing).
        box.Content = RestoreDatabaseDialog.Label(_language, key);
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        box.IsCheckedChanged += (_, _) =>
        {
            if (!_updating)
                apply(box.IsChecked == true);
        };
    }

    private Task BrowseStandbyAsync() => _run(async (session, token) =>
    {
        var start = string.IsNullOrWhiteSpace(_model.StandbyFile)
            ? await session.LoadDefaultBackupDirectoryAsync(token)
            : ServerPathText.Directory(_model.StandbyFile);
        var location = ServerPath.Parse(start) ?? ServerPath.Parse(NewDatabaseDefaults.FallbackPath)!;
        var picker = new ServerPathPicker(_language, _server, location, session.ListDirectoryAsync,
            [new ServerFileFilter(_language["RestoreFilterStandbyFiles"], "*.tuf")]);
        if (await picker.PickAsync(_owner(), token) is { Length: > 0 } path)
            _model.StandbyFile = path;
    });

    private static Control Indent(Control control)
    {
        control.Margin = new Thickness(12, 0, 0, 0);
        return control;
    }

    private static void Place(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}
