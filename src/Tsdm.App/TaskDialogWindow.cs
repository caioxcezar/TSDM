using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

public sealed record TaskDialogPage<TSession>(string Title, Control Content,
    Func<TSession, CancellationToken, Task>? Load = null, Func<string?>? Validate = null,
    Action? FocusInvalid = null, Uri? HelpUri = null, bool LoadOnAccept = true, Action<bool>? SetCanAlter = null);

public sealed class TaskDialogWindow<TSession> : Window where TSession : IAsyncDisposable
{
    private readonly Localizer _language = ((DesktopApp)Application.Current!).Language;
    private readonly TaskDialogWorkflow<TSession> _workflow;
    private readonly TaskDialogPage<TSession>[] _pages;
    private readonly bool[] _loaded;
    private readonly Uri _helpUri;
    private readonly ListBox _list = new() { Name = "TaskPages" };
    private readonly ContentControl _page = new() { Name = "TaskPageContent" };
    private readonly TextBlock _server = new() { Name = "TaskServerValue", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _login = new() { Name = "TaskLoginValue", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Name = "TaskStatus" };
    private readonly TextBlock _validation = new() { Name = "TaskValidation", TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _progress = new() { Name = "TaskProgressBar", IsVisible = false };
    private readonly HyperlinkButton _help = new() { Name = "TaskHelp" };
    private readonly HyperlinkButton _details = new() { Name = "TaskConnectionDetails", IsEnabled = false };
    private readonly HyperlinkButton _stop = new() { Name = "TaskStop", IsVisible = false };
    private readonly SplitButton _script = new() { Name = "TaskScript", IsEnabled = false };
    private readonly Button _ok;
    private TaskDialogSession<TSession>? _session;
    private CancellationTokenSource? _operation;
    private bool _isPageSwitchOperation;
    private bool _pendingPageSwitch;
    private bool _closed;

    /// <summary>Optional handler for Script Action to New Query Window; defaults to opening a query editor on the owner MainWindow.</summary>
    public Func<string, CancellationToken, Task>? OpenScriptInQueryWindow { get; set; }

    /// <summary>Optional save file picker override for Script Action to File; defaults to StorageProvider.SaveFilePickerAsync.</summary>
    public Func<FilePickerSaveOptions, Task<IStorageFile?>>? PickScriptFile { get; set; }

    /// <summary>Optional clipboard override for Script Action to Clipboard; defaults to the window clipboard.</summary>
    public Func<string, Task>? CopyScriptToClipboard { get; set; }

    /// <summary>Optional predicate deciding whether OK should close the dialog after Apply completes.
    /// Defaults to closing on completion; Delete Object returns false when any row failed (DLG-011 §7.4).</summary>
    public Func<bool>? ShouldCloseAfterApply { get; set; }

    /// <summary>Optional notice shown after Apply succeeds and before OK closes the dialog (for example,
    /// the Server Properties restart notice, DLG-003 §7.4).</summary>
    public Func<Task>? AfterApplyAsync { get; set; }

    /// <summary>Optional refresh after an apply attempt leaves the dialog open and page actions are available again.</summary>
    public Func<Task>? AfterIncompleteApplyAsync { get; set; }

    /// <summary>Optional server-side validation shared by OK and Script.</summary>
    public Func<TSession, CancellationToken, Task<TaskDialogValidation?>>? ValidateOnServerAsync { get; set; }

    /// <summary>Optional confirmation after validation and before any changes are applied.</summary>
    public Func<Task<bool>>? ConfirmApplyAsync { get; set; }

    internal void SelectPage(int index) => _list.SelectedIndex = index;

    /// <summary>Runs an interactive page command using the dialog's dedicated session.</summary>
    public Task RunPageActionAsync(Func<TSession, CancellationToken, Task> action) =>
        _operation is null && _session is { } session
            ? RunAsync(token => action(session.Connection, token), closeOnError: () => false, allowPageInteraction: true)
            : Task.CompletedTask;

    /// <summary>Optional extra predicate for enabling the OK button (for example, Delete Object requires at
    /// least one row not yet in Success state, DLG-011 §5).</summary>
    public Func<bool>? CanAccept { get; set; }

    /// <summary>Re-evaluates OK and Script button states when page state changes outside an active operation.</summary>
    public void RefreshActionState()
    {
        if (_operation is null && !_closed)
            SetBusy(false);
    }

    public TaskDialogWindow(string title, string server, string login,
        IEnumerable<TaskDialogPage<TSession>> pages, TaskDialogWorkflow<TSession> workflow, Uri helpUri,
        WindowIcon? icon = null)
    {
        _pages = pages.ToArray();
        if (_pages.Length == 0)
            throw new ArgumentException(null, nameof(pages));

        _loaded = new bool[_pages.Length];
        _workflow = workflow;
        _helpUri = helpUri;
        Title = title;
        Icon = icon;
        Width = 704;
        Height = 632;
        MinWidth = 600;
        MinHeight = 480;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _server.Text = server;
        _login.Text = login;

        _list.ItemsSource = _pages;
        _list.ItemTemplate = new FuncDataTemplate<TaskDialogPage<TSession>>((page, _) =>
            IconLabel("M17 3 L14 6 L18 10 L21 7 A6 6 0 0 1 13 14 L6 21 L3 18 L10 11 A6 6 0 0 1 17 3 Z", page.Title));
        _list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "TaskSelectPage"));
        _list.SelectedIndex = 0;
        _list.SelectionChanged += async (_, _) =>
        {
            if (_session is not { } session || _list.SelectedIndex < 0)
                return;

            if (_operation is null)
            {
                await SwitchToSelectedPageAsync(session);
            }
            else if (_isPageSwitchOperation)
            {
                _pendingPageSwitch = true;
                await _operation.CancelAsync();
            }
        };

        _help.Bind(ContentProperty, LocExtension.Bind(_language, "ErrorHelp"));
        _help.NavigateUri = _pages[0].HelpUri ?? _helpUri;
        var connectionLabel = Label("TaskViewConnection");
        connectionLabel.TextWrapping = TextWrapping.Wrap;
        _details.Content = connectionLabel;
        _details.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "TaskViewConnection"));
        _details.Click += (_, _) => ShowConnectionDetails();
        _stop.Bind(ContentProperty, LocExtension.Bind(_language, "TaskStop"));
        _stop.Click += async (_, _) =>
        {
            if (_operation is { } operation)
                await operation.CancelAsync();
        };
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(_validation, AutomationLiveSetting.Assertive);
        _validation.IsVisible = false;
        _progress.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "TaskProgress"));

        _ok = MakeButton("TaskOK", "ErrorOk");
        _ok.IsDefault = true;
        _ok.IsEnabled = false;
        _ok.Click += async (_, _) => await AcceptAsync();
        var cancel = MakeButton("TaskCancel", "WizardCancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();

        var scriptLabel = Label("TaskScript");
        _script.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new PathIcon { Width = 14, Height = 14, Data = Geometry.Parse("M4 2 H14 L18 6 V20 H4 Z M14 2 V6 H18 M7 10 H15 M7 14 H13") },
                scriptLabel
            }
        };
        _script.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "TaskScript"));
        _script.Click += async (_, _) => await ScriptAsync(TaskDialogScriptTarget.NewQueryWindow);
        _script.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            Items =
            {
                ScriptMenuItem("TaskScriptNewQuery", "TaskScriptToNewQueryWindow",
                    "M4 2 H14 L18 6 V20 H4 Z M14 2 V6 H18 M11 10 V16 M8 13 H14",
                    TaskDialogScriptTarget.NewQueryWindow),
                ScriptMenuItem("TaskScriptFile", "TaskScriptToFile",
                    "M4 3 H16 L20 7 V20 H4 Z M7 3 V9 H15 V3 M8 14 H16 V20 H8 Z",
                    TaskDialogScriptTarget.File),
                ScriptMenuItem("TaskScriptClipboard", "TaskScriptToClipboard",
                    "M8 3 H16 V6 H8 Z M6 5 H4 V21 H20 V5 H18 M8 11 H16 M8 15 H14",
                    TaskDialogScriptTarget.Clipboard)
            }
        };

        var sidebar = new Grid { Name = "TaskSidebar", RowDefinitions = new RowDefinitions("*,Auto,Auto") };
        AddRow(sidebar, Panel("TaskSelectPage", _list), 0);
        AddRow(sidebar, Panel("TaskConnection", new StackPanel
        {
            Margin = new Thickness(8),
            Spacing = 4,
            Children = { Label("TaskServer"), _server, Label("TaskLogin"), _login, _details }
        }), 1);
        AddRow(sidebar, Panel("TaskProgress", new StackPanel
        {
            Margin = new Thickness(8),
            Spacing = 6,
            Children = { _status, _progress, _stop }
        }), 2);

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        AddRow(right, new StackPanel
        {
            Name = "TaskToolbar",
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12, 8),
            Children = { _script, _help }
        }, 0);
        _validation.Margin = new Thickness(12, 0, 12, 8);
        AddRow(right, _validation, 1);
        _page.Margin = new Thickness(12, 0, 12, 12);
        AddRow(right, _page, 2);

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("190,*"), Children = { sidebar, right } };
        Grid.SetColumn(right, 1);
        var footer = new StackPanel
        {
            Name = "TaskFooter",
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12),
            Children = { _ok, cancel }
        };
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { body } };
        AddRow(layout, footer, 1);
        Content = layout;

        KeyDown += async (_, args) =>
        {
            if (!_script.IsEnabled || args.KeyModifiers != (KeyModifiers.Control | KeyModifiers.Shift))
                return;
            TaskDialogScriptTarget? target = args.Key switch
            {
                Key.N => TaskDialogScriptTarget.NewQueryWindow,
                Key.F => TaskDialogScriptTarget.File,
                Key.C => TaskDialogScriptTarget.Clipboard,
                _ => null
            };
            if (target is null)
                return;

            args.Handled = true;
            await ScriptAsync(target.Value);
        };
        Opened += async (_, _) => await RunAsync(async token =>
        {
            _session = await _workflow.OpenAsync(token);
            token.ThrowIfCancellationRequested();
            SetConnection(_session.Facts);
            await ShowPageAsync(_session, token);
        }, closeOnError: () => true);
        Closed += (_, _) =>
        {
            _closed = true;
            if (_operation is { } operation)
                operation.Cancel();
            else
                _ = DisposeSessionAsync();
        };
    }

    private async Task ShowPageAsync(TaskDialogSession<TSession> session, CancellationToken token)
    {
        var index = _list.SelectedIndex;
        var page = _pages[index];
        if (!_loaded[index])
        {
            _page.Content = null;
            if (page.Load is { } load)
                await load(session.Connection, token);
            token.ThrowIfCancellationRequested();
            _loaded[index] = true;
        }

        if (page.SetCanAlter is { } setCanAlter)
            setCanAlter(session.CanAlter);
        else
            page.Content.IsEnabled = session.CanAlter;
        _page.Content = page.Content;
        _help.NavigateUri = page.HelpUri ?? _helpUri;
    }

    private async Task AcceptAsync()
    {
        if (_operation is not null || _session is not { CanAlter: true } session)
            return;

        Action? focusInvalid = null;
        var loading = true;
        var applyStarted = false;
        string? finalStatus = null;
        await RunAsync(async token =>
        {
            var hasChanges = _workflow.HasChanges;
            if (hasChanges)
            {
                for (var index = 0; index < _pages.Length; index++)
                {
                    if (_loaded[index] || !_pages[index].LoadOnAccept)
                        continue;
                    if (_pages[index].Load is { } load)
                        await load(session.Connection, token);
                    token.ThrowIfCancellationRequested();
                    _loaded[index] = true;
                }
            }

            loading = false;
            // An unchanged dialog can validate initial values without fetching unvisited data.
            var invalid = _workflow.Validate(_pages.Select((page, index) =>
                (_loaded[index] || page.Load is null ? page.Validate : null) ?? (() => null)));
            if (invalid is null && hasChanges && ValidateOnServerAsync is { } validateOnServer)
                invalid = await validateOnServer(session.Connection, token);
            token.ThrowIfCancellationRequested();
            if (invalid is not null)
            {
                _list.SelectedIndex = invalid.PageIndex;
                await ShowPageAsync(session, token);
                _validation.Text = invalid.Message;
                _validation.IsVisible = true;
                focusInvalid = _pages[invalid.PageIndex].FocusInvalid;
                return;
            }

            if (!hasChanges)
            {
                Close();
                return;
            }

            _validation.IsVisible = false;
            if (ConfirmApplyAsync is { } confirm && !await confirm())
                return;
            token.ThrowIfCancellationRequested();
            _stop.IsVisible = true;
            var operation = _operation;
            var progress = new Progress<int>(percent =>
            {
                if (_closed || _operation is null || !ReferenceEquals(_operation, operation))
                    return;
                _progress.IsIndeterminate = false;
                _progress.Value = Math.Clamp(percent, 0, 100);
                _status.Text = _language.Format("TaskExecutingPercent", _progress.Value);
            });
            applyStarted = true;
            await _workflow.ApplyAsync(session, progress, token);
            token.ThrowIfCancellationRequested();
            if (AfterApplyAsync is { } afterApply)
                await afterApply();
            if (ShouldCloseAfterApply is null || ShouldCloseAfterApply())
                Close();
            else
                finalStatus = _language["TaskError"];
        }, closeOnError: () => loading, statusAfter: () => finalStatus);

        if (!_closed)
        {
            if (focusInvalid is not null)
            {
                UpdateLayout();
                focusInvalid();
            }

            if (applyStarted && AfterIncompleteApplyAsync is { } afterIncompleteApply)
                await afterIncompleteApply();
        }
    }

    private async Task ScriptAsync(TaskDialogScriptTarget target)
    {
        if (_operation is not null || _session is not { } session || !_workflow.CanScript)
            return;

        Action? focusInvalid = null;
        string? finalStatus = null;
        await RunAsync(async token =>
        {
            var hasChanges = _workflow.HasChanges;
            if (hasChanges)
            {
                for (var index = 0; index < _pages.Length; index++)
                {
                    if (_loaded[index] || !_pages[index].LoadOnAccept)
                        continue;
                    if (_pages[index].Load is { } load)
                        await load(session.Connection, token);
                    token.ThrowIfCancellationRequested();
                    _loaded[index] = true;
                }

                var invalid = _workflow.Validate(_pages.Select((page, index) =>
                    (_loaded[index] || page.Load is null ? page.Validate : null) ?? (() => null)));
                if (invalid is null && ValidateOnServerAsync is { } validateOnServer)
                    invalid = await validateOnServer(session.Connection, token);
                token.ThrowIfCancellationRequested();
                if (invalid is not null)
                {
                    _list.SelectedIndex = invalid.PageIndex;
                    await ShowPageAsync(session, token);
                    _validation.Text = invalid.Message;
                    _validation.IsVisible = true;
                    focusInvalid = _pages[invalid.PageIndex].FocusInvalid;
                    return;
                }
            }

            _validation.IsVisible = false;
            var result = await _workflow.GenerateScriptAsync(session, token);
            token.ThrowIfCancellationRequested();
            if (!result.HasAction)
            {
                finalStatus = _language["TaskNoActionToScript"];
                return;
            }

            await DeliverScriptAsync(target, result.Sql, token);
        }, closeOnError: () => false, statusAfter: () => finalStatus);

        if (!_closed && focusInvalid is not null)
        {
            UpdateLayout();
            focusInvalid();
        }
    }

    private async Task DeliverScriptAsync(TaskDialogScriptTarget target, string sql, CancellationToken token)
    {
        switch (target)
        {
            case TaskDialogScriptTarget.NewQueryWindow:
                if (OpenScriptInQueryWindow is { } openQuery)
                    await openQuery(sql, token);
                else if (Owner is MainWindow mainWindow)
                    await mainWindow.OpenScriptQueryAsync(sql);
                break;

            case TaskDialogScriptTarget.File:
                var picker = PickScriptFile ?? StorageProvider.SaveFilePickerAsync;
                var file = await picker(new FilePickerSaveOptions
                {
                    Title = _language["TaskSaveScriptTitle"],
                    SuggestedFileName = TaskDialogScriptFileName.Suggest(Title),
                    DefaultExtension = "sql",
                    FileTypeChoices =
                    [
                        new FilePickerFileType(_language["SqlFiles"]) { Patterns = ["*.sql"] },
                        new FilePickerFileType(_language["AllFiles"]) { Patterns = ["*"] }
                    ]
                });
                if (file is null)
                    return;
                await using (var stream = await file.OpenWriteAsync())
                    await TextFileCodec.WriteAsync(stream, sql, TextFileFormat.Default, false);
                break;

            case TaskDialogScriptTarget.Clipboard:
                if (CopyScriptToClipboard is { } copy)
                    await copy(sql);
                else if (Clipboard is { } clipboard)
                    await clipboard.SetTextAsync(sql);
                break;
        }
    }

    private async Task SwitchToSelectedPageAsync(TaskDialogSession<TSession> session)
    {
        do
        {
            _pendingPageSwitch = false;
            await RunAsync(token => ShowPageAsync(session, token), closeOnError: () => true, allowPageSwitch: true);
        }
        while (_pendingPageSwitch && !_closed && _session is not null && _list.SelectedIndex >= 0);
    }

    private async Task RunAsync(Func<CancellationToken, Task> run, Func<bool> closeOnError,
        Func<string?>? statusAfter = null, bool allowPageSwitch = false, bool allowPageInteraction = false)
    {
        using var operation = new CancellationTokenSource();
        _operation = operation;
        _isPageSwitchOperation = allowPageSwitch;
        SetBusy(true, allowPageSwitch: allowPageSwitch, allowPageInteraction: allowPageInteraction);
        var failed = false;
        try
        {
            await run(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            failed = true;
            if (!_closed)
            {
                _status.Text = _language["TaskError"];
                await new ErrorDialog(Title, _language["TaskError"], OperationErrors.Capture(error)).ShowDialog(this);
                if (closeOnError() && !_closed)
                    Close();
            }
        }
        finally
        {
            _operation = null;
            _isPageSwitchOperation = false;
            if (_closed)
                await DisposeSessionAsync();
            else
                SetBusy(false, failed, failed ? null : statusAfter?.Invoke());
        }
    }

    private async Task DisposeSessionAsync()
    {
        if (_session is { } session)
        {
            _session = null;
            await session.Connection.DisposeAsync();
        }
    }

    private void SetBusy(bool busy, bool failed = false, string? statusText = null, bool allowPageSwitch = false, bool allowPageInteraction = false)
    {
        _list.IsEnabled = !busy || allowPageSwitch;
        _page.IsEnabled = !busy || allowPageInteraction;
        _details.IsEnabled = !busy && _session is not null;
        _script.IsEnabled = !busy && _session is not null && _workflow.CanScript;
        _ok.IsEnabled = !busy && _session is { CanAlter: true } && (CanAccept?.Invoke() ?? true);
        _progress.IsVisible = busy;
        _progress.IsIndeterminate = busy;
        _progress.Value = 0;
        if (!busy)
            _stop.IsVisible = false;
        _status.Text = statusText ?? _language[busy ? "TaskExecuting" : failed ? "TaskError" : "ReadyStatus"];
    }

    private MenuItem ScriptMenuItem(string name, string textKey, string iconGeometry, TaskDialogScriptTarget target)
    {
        var item = new MenuItem
        {
            Name = name,
            Icon = new PathIcon { Width = 14, Height = 14, Data = Geometry.Parse(iconGeometry) }
        };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, textKey));
        item.Click += async (_, _) => await ScriptAsync(target);
        return item;
    }

    private void SetConnection(TaskDialogConnection connection)
    {
        _server.Text = connection.Server;
        _login.Text = connection.Login;
    }

    private void ShowConnectionDetails()
    {
        if (_session is not { Facts: var facts })
            return;

        var category = new PropertyCategory("connection", _language["TaskConnection"]);
        var grid = new PropertyGrid(_language);
        grid.SetProperties(
        [
            Entry("TaskDetailServer", facts.Server),
            Entry("TaskDetailLogin", facts.Login),
            Entry("TaskDetailVersion", facts.Version),
            Entry("TaskDetailEdition", facts.Edition),
            Entry("TaskDetailSpid", facts.Spid.ToString(CultureInfo.CurrentCulture)),
            Entry("TaskDetailAuthentication", facts.Authentication),
            Entry("TaskDetailEncryption", facts.Encryption ?? _language["TaskDetailUnavailable"]),
            Entry("TaskDetailCollation", facts.Collation)
        ]);
        var close = MakeButton("TaskDetailsOK", "ErrorOk");
        close.IsDefault = true;
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(12), Children = { grid } };
        AddRow(layout, close, 1);
        var details = new Window
        {
            Width = 500,
            Height = 440,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = layout
        };
        details.Bind(TitleProperty, LocExtension.Bind(_language, "TaskViewConnection"));
        close.Click += (_, _) => details.Close();
        _ = details.ShowDialog(this);

        PropertyGridEntry Entry(string key, string value) => new(key, _language[key], category, "", value);
    }

    private Border Panel(string key, Control content)
    {
        var caption = new Border { Padding = new Thickness(8, 4), Child = Label(key) };
        caption.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { caption } };
        AddRow(grid, content, 1);
        var border = new Border { Name = key, Child = grid, BorderThickness = new Thickness(0, 0, 1, 1) };
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return border;
    }

    private TextBlock Label(string key)
    {
        var text = new TextBlock();
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return text;
    }

    private Button MakeButton(string name, string key)
    {
        var button = new Button { Name = name, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }

    private static StackPanel IconLabel(string geometry, string text)
    {
        var label = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new PathIcon { Width = 14, Height = 14, Data = Geometry.Parse(geometry) },
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }
            }
        };
        AutomationProperties.SetName(label, text);
        return label;
    }

    private static void AddRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }
}
