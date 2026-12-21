using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>New Job / Job Properties (P2-013 §4, §7.3, §7.4): General, Steps (with the step dialog),
/// Schedules (with the schedule dialogs), Alerts (with the alert dialog) and Notifications.</summary>
internal static class AgentJobPropertiesDialog
{
    private static readonly Uri GeneralHelpUri = new("https://learn.microsoft.com/ssms/agent/job-properties-new-job-general-page");
    private static readonly Uri StepsHelpUri = new("https://learn.microsoft.com/ssms/agent/job-properties-new-job-steps-page");
    private static readonly Uri SchedulesHelpUri = new("https://learn.microsoft.com/ssms/agent/job-properties-new-job-schedules-page");
    private static readonly Uri AlertsHelpUri = new("https://learn.microsoft.com/ssms/agent/job-properties-new-job-alerts-page");
    private static readonly Uri NotificationsHelpUri = new("https://learn.microsoft.com/ssms/agent/job-properties-new-job-notifications-page");

    /// <param name="jobName">Null for New Job.</param>
    /// <param name="onApplied">Called with the job's name after OK applied the changes.</param>
    public static TaskDialogWindow<IAgentJobSession> Create(
        Localizer language,
        string server,
        string login,
        string? jobName,
        Func<CancellationToken, Task<TaskDialogSession<IAgentJobSession>>> openSession,
        Action<string>? onApplied = null)
    {
        var model = new AgentJobModel();
        var general = new AgentJobGeneralPage(language, model);
        var steps = new AgentJobStepsPage(language, model);
        var schedules = new AgentJobSchedulesPage(language, model);
        var alerts = new AgentJobAlertsPage(language, model);
        var notifications = new AgentJobNotificationsPage(language, model);

        var workflow = new TaskDialogWorkflow<IAgentJobSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                progress.Report(0);
                var script = model.BuildScript();
                if (!string.IsNullOrEmpty(script))
                    await session.ExecuteAsync(script, cancellationToken);
                progress.Report(100);
            },
            hasChanges: () => model.HasChanges,
            refresh: () => onApplied?.Invoke(model.Name.Trim()),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(model.BuildScript());
            });

        var pages = new TaskDialogPage<IAgentJobSession>[]
        {
            new(
                Title: language["AgentJobPageGeneral"],
                Content: general,
                Load: async (session, cancellationToken) =>
                {
                    var defaults = await session.LoadDefaultsAsync(cancellationToken);
                    AgentJobRecord? record = null;
                    if (jobName is not null)
                    {
                        record = await session.LoadJobAsync(jobName, cancellationToken)
                            ?? throw new InvalidOperationException(language.Format("AgentJobNotFound", jobName));
                    }
                    model.Load(defaults, record);
                    general.Refresh();
                    steps.Refresh();
                    schedules.Refresh();
                    alerts.Refresh();
                    notifications.Refresh();
                },
                Validate: () => model.ValidateGeneral() is { } key ? language[key] : null,
                FocusInvalid: general.FocusName,
                HelpUri: GeneralHelpUri,
                LoadOnAccept: true),
            new(Title: language["AgentJobPageSteps"], Content: steps, HelpUri: StepsHelpUri),
            new(Title: language["AgentJobPageSchedules"], Content: schedules, HelpUri: SchedulesHelpUri),
            new(Title: language["AgentJobPageAlerts"], Content: alerts, HelpUri: AlertsHelpUri),
            new(Title: language["AgentJobPageNotifications"], Content: notifications,
                Validate: () => model.ValidateNotifications() is { } key ? language[key] : null,
                FocusInvalid: notifications.FocusInvalid,
                HelpUri: NotificationsHelpUri)
        };

        var window = new TaskDialogWindow<IAgentJobSession>(
            title: jobName is null ? language["AgentJobNewTitle"] : language.Format("AgentJobPropertiesTitle", jobName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
        window.Name = "AgentJobPropertiesDialog";
        steps.Owner = () => window;
        steps.Parse = async command =>
        {
            // RunPageActionAsync skips the action while another operation runs; that must not read as success.
            string? result = language["AgentStepParseBusy"];
            await window.RunPageActionAsync(async (session, token) => result = await session.ParseAsync(command, token));
            return result;
        };
        steps.Changed = window.RefreshActionState;
        schedules.Owner = () => window;
        schedules.Changed = window.RefreshActionState;
        schedules.LoadOwnerSchedules = async owner =>
        {
            IReadOnlyList<AgentJobScheduleRecord>? result = null;
            await window.RunPageActionAsync(async (session, token) => result = await session.LoadOwnerSchedulesAsync(owner, token));
            return result;
        };
        alerts.Owner = () => window;
        alerts.Changed = window.RefreshActionState;
        alerts.LoadAlertCatalog = async () =>
        {
            AgentAlertCatalog? result = null;
            await window.RunPageActionAsync(async (session, token) => result = await session.LoadAlertCatalogAsync(token));
            return result;
        };
        notifications.Changed = window.RefreshActionState;
        general.Changed = window.RefreshActionState;
        return window;
    }

    /// <summary>The On Success / On Failure text of a step (P2-013 §4 action lists).</summary>
    internal static string ActionText(Localizer language, AgentJobModel model, AgentJobStepAction action, AgentJobStepDefinition? target) =>
        action switch
        {
            AgentJobStepAction.QuitWithSuccess => language["AgentStepActionQuitSuccess"],
            AgentJobStepAction.QuitWithFailure => language["AgentStepActionQuitFailure"],
            AgentJobStepAction.GoToStep when target is not null && model.Steps.Contains(target) =>
                language.Format("AgentStepActionGoTo", model.StepId(target), target.Name),
            _ => language["AgentStepActionNextStep"]
        };

    internal static Grid LabeledRow(Localizer language, string labelKey, Control field)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("120,*"), Margin = new Thickness(0, 3) };
        var label = LoginDialog.Label(language, labelKey);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        Grid.SetColumn(field, 1);
        row.Children.Add(field);
        field.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
        return row;
    }
}

/// <summary>General page: Name, Owner, Category, Description, Enabled and the read-only dates (P2-013 §4).</summary>
internal sealed class AgentJobGeneralPage : UserControl
{
    private readonly Localizer _language;
    private readonly AgentJobModel _model;
    private bool _refreshing;

    internal AgentJobGeneralPage(Localizer language, AgentJobModel model)
    {
        _language = language;
        _model = model;
        NameInput = new TextBox { Name = "AgentJobName", MaxLength = AgentJobModel.MaximumNameLength };
        OwnerInput = new TextBox { Name = "AgentJobOwner" };
        CategoryInput = new ComboBox { Name = "AgentJobCategory", HorizontalAlignment = HorizontalAlignment.Stretch };
        DescriptionInput = new TextBox { Name = "AgentJobDescription", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 90 };
        EnabledInput = new CheckBox { Name = "AgentJobEnabled" };
        EnabledInput.Bind(ContentProperty, LocExtension.Bind(language, "AgentJobEnabled"));
        Info = new TextBlock { Name = "AgentJobInfo", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        var history = new HyperlinkButton { Name = "AgentJobViewHistory", IsEnabled = false, Padding = new Thickness(0) };
        history.Bind(ContentProperty, LocExtension.Bind(language, "AgentJobViewHistory"));

        NameInput.PropertyChanged += (_, args) => OnText(args, () => _model.Name = NameInput.Text ?? "");
        OwnerInput.PropertyChanged += (_, args) => OnText(args, () => _model.Owner = OwnerInput.Text ?? "");
        DescriptionInput.PropertyChanged += (_, args) => OnText(args, () => _model.Description = DescriptionInput.Text ?? "");
        CategoryInput.SelectionChanged += (_, _) => Update(() =>
        {
            if (CategoryInput.SelectedItem is string category)
                _model.Category = category;
        });
        EnabledInput.IsCheckedChanged += (_, _) => Update(() => _model.Enabled = EnabledInput.IsChecked == true);

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(4),
                Children =
                {
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentJobNameLabel", NameInput),
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentJobOwnerLabel", OwnerInput),
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentJobCategoryLabel", CategoryInput),
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentJobDescriptionLabel", DescriptionInput),
                    EnabledInput,
                    Info,
                    history
                }
            }
        };
    }

    internal TextBox NameInput { get; }
    internal TextBox OwnerInput { get; }
    internal ComboBox CategoryInput { get; }
    internal TextBox DescriptionInput { get; }
    internal CheckBox EnabledInput { get; }
    internal TextBlock Info { get; }
    internal Action? Changed { get; set; }

    internal void FocusName() => NameInput.Focus();

    internal void Refresh()
    {
        _refreshing = true;
        try
        {
            NameInput.Text = _model.Name;
            OwnerInput.Text = _model.Owner;
            var categories = _model.Categories.Contains(_model.Category, StringComparer.Ordinal)
                ? _model.Categories : [.. _model.Categories, _model.Category];
            CategoryInput.ItemsSource = categories;
            CategoryInput.SelectedItem = _model.Category;
            DescriptionInput.Text = _model.Description;
            EnabledInput.IsChecked = _model.Enabled;
            var record = _model.Record;
            Info.Text = _language.Format("AgentJobInfo",
                _language["AgentJobSourceLocal"],
                Date(record?.Created), Date(record?.Modified), Date(record?.LastExecuted));
        }
        finally
        {
            _refreshing = false;
        }
    }

    private string Date(DateTime? value) =>
        value is { } date ? date.ToString("G", _language.Culture) : _language["AgentJobNever"];

    private void OnText(AvaloniaPropertyChangedEventArgs args, Action apply)
    {
        if (args.Property == TextBox.TextProperty)
            Update(apply);
    }

    private void Update(Action apply)
    {
        if (_refreshing)
            return;
        apply();
        Changed?.Invoke();
    }
}

/// <summary>Steps page: the job step list, Move step, Start step and New / Insert / Edit / Delete (P2-013 §4, §7.3).</summary>
internal sealed class AgentJobStepsPage : UserControl
{
    private static readonly string[] Columns = ["40", "1.1*", "1.4*", "1.3*", "1.3*"];
    private readonly Localizer _language;
    private readonly AgentJobModel _model;
    private bool _refreshing;

    internal AgentJobStepsPage(Localizer language, AgentJobModel model)
    {
        _language = language;
        _model = model;
        List = new ListBox
        {
            Name = "AgentJobStepList",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<AgentJobStepDefinition>((step, _) => step == null ? null : Row(step))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentJobStepListLabel"));
        List.SelectionChanged += (_, _) => UpdateButtons();
        List.DoubleTapped += (_, _) => _ = EditAsync();
        List.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && List.SelectedItem != null)
            {
                _ = EditAsync();
                e.Handled = true;
            }
        };

        StartStep = new ComboBox { Name = "AgentJobStartStep", MinWidth = 220 };
        StartStep.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentJobStartStepLabel"));
        StartStep.SelectionChanged += (_, _) =>
        {
            if (_refreshing || StartStep.SelectedIndex < 0 || StartStep.SelectedIndex >= _model.Steps.Count)
                return;
            _model.StartStep = _model.Steps[StartStep.SelectedIndex];
            Changed?.Invoke();
        };
        MoveUp = Button("AgentJobStepMoveUp", "AgentJobStepMoveUp", "↑");
        MoveDown = Button("AgentJobStepMoveDown", "AgentJobStepMoveDown", "↓");
        NewButton = Button("AgentJobStepNew", "AgentJobStepNew");
        InsertButton = Button("AgentJobStepInsert", "AgentJobStepInsert");
        EditButton = Button("AgentJobStepEdit", "AgentJobStepEdit");
        DeleteButton = Button("AgentJobStepDelete", "AgentJobStepDelete");
        MoveUp.Click += (_, _) => Move(-1);
        MoveDown.Click += (_, _) => Move(1);
        NewButton.Click += (_, _) => _ = AddAsync(insert: false);
        InsertButton.Click += (_, _) => _ = AddAsync(insert: true);
        EditButton.Click += (_, _) => _ = EditAsync();
        DeleteButton.Click += (_, _) => Delete();

        var header = ColumnsGrid();
        foreach (var (key, index) in new[] { "AgentJobStepColumnStep", "AgentJobStepColumnName", "AgentJobStepColumnType",
                     "AgentJobStepColumnOnSuccess", "AgentJobStepColumnOnFailure" }.Select((key, index) => (key, index)))
        {
            var cell = Cell(language[key]);
            cell.FontWeight = FontWeight.SemiBold;
            Grid.SetColumn(cell, index);
            header.Children.Add(cell);
        }

        var table = new DockPanel();
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        table.Children.Add(header);
        table.Children.Add(List);
        var frame = new Border { Classes = { "listFrame" }, Child = table };

        var moveRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        moveRow.Children.Add(Label("AgentJobMoveStepLabel"));
        moveRow.Children.Add(MoveUp);
        moveRow.Children.Add(MoveDown);
        var startRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        startRow.Children.Add(Label("AgentJobStartStepLabel"));
        startRow.Children.Add(StartStep);
        var under = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 6, 0, 0) };
        under.Children.Add(moveRow);
        Grid.SetColumn(startRow, 1);
        under.Children.Add(startRow);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { NewButton, InsertButton, EditButton, DeleteButton }
        };

        var layout = new DockPanel { Margin = new Thickness(4) };
        var title = Label("AgentJobStepListLabel");
        DockPanel.SetDock(title, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        DockPanel.SetDock(under, Avalonia.Controls.Dock.Bottom);
        layout.Children.Add(title);
        layout.Children.Add(buttons);
        layout.Children.Add(under);
        layout.Children.Add(frame);
        Content = layout;
        UpdateButtons();
    }

    internal ListBox List { get; }
    internal ComboBox StartStep { get; }
    internal Button MoveUp { get; }
    internal Button MoveDown { get; }
    internal Button NewButton { get; }
    internal Button InsertButton { get; }
    internal Button EditButton { get; }
    internal Button DeleteButton { get; }
    internal Action? Changed { get; set; }
    internal Func<Window?>? Owner { get; set; }
    internal Func<string, Task<string?>>? Parse { get; set; }

    /// <summary>Shows the step dialog and returns true on OK; replaceable in tests.</summary>
    internal Func<AgentJobStepDialog, Task<bool>>? ShowStepDialog { get; set; }

    internal void Refresh()
    {
        _refreshing = true;
        try
        {
            var selected = List.SelectedItem;
            List.ItemsSource = null;
            List.ItemsSource = _model.Steps.ToList();
            if (selected is AgentJobStepDefinition step && _model.Steps.Contains(step))
                List.SelectedItem = step;
            StartStep.ItemsSource = _model.Steps.Select(item => _language.Format("AgentJobStartStepItem", _model.StepId(item), item.Name)).ToList();
            StartStep.SelectedIndex = _model.StartStep is { } start ? _model.Steps.IndexOf(start) : -1;
        }
        finally
        {
            _refreshing = false;
        }
        UpdateButtons();
    }

    internal async Task AddAsync(bool insert)
    {
        var step = new AgentJobStepDefinition { DatabaseName = _model.Databases.Contains("master") ? "master" : _model.Databases.FirstOrDefault() ?? "" };
        if (!await ShowAsync(step, isNew: true))
            return;
        var index = List.SelectedIndex >= 0 ? List.SelectedIndex : (int?)null;
        if (insert)
            _model.InsertStep(step, index);
        else
            _model.AddStep(step, index);
        Refresh();
        List.SelectedItem = step;
        Changed?.Invoke();
    }

    internal async Task EditAsync()
    {
        if (List.SelectedItem is not AgentJobStepDefinition step)
            return;
        var copy = step.Clone();
        if (!await ShowAsync(copy, isNew: false, original: step))
            return;
        step.CopyFrom(copy);
        Refresh();
        Changed?.Invoke();
    }

    private async Task<bool> ShowAsync(AgentJobStepDefinition step, bool isNew, AgentJobStepDefinition? original = null)
    {
        var dialog = new AgentJobStepDialog(_language, _model, step, isNew, original, Parse);
        if (ShowStepDialog is { } show)
            return await show(dialog);
        return Owner?.Invoke() is { } owner && await dialog.ShowDialog<bool>(owner);
    }

    private void Move(int offset)
    {
        if (List.SelectedIndex < 0)
            return;
        var step = _model.Steps[List.SelectedIndex];
        _model.MoveStep(List.SelectedIndex, offset);
        Refresh();
        List.SelectedItem = step;
        Changed?.Invoke();
    }

    private void Delete()
    {
        if (List.SelectedIndex < 0)
            return;
        var index = List.SelectedIndex;
        _model.DeleteStep(index);
        Refresh();
        if (_model.Steps.Count > 0)
            List.SelectedIndex = Math.Min(index, _model.Steps.Count - 1);
        Changed?.Invoke();
    }

    private void UpdateButtons()
    {
        var index = List.SelectedIndex;
        var hasSelection = index >= 0;
        MoveUp.IsEnabled = hasSelection && index > 0;
        MoveDown.IsEnabled = hasSelection && index < _model.Steps.Count - 1;
        EditButton.IsEnabled = hasSelection;
        DeleteButton.IsEnabled = hasSelection;
        StartStep.IsEnabled = _model.Steps.Count > 0;
    }

    private Control Row(AgentJobStepDefinition step)
    {
        var grid = ColumnsGrid();
        string[] cells =
        [
            _model.StepId(step).ToString(CultureInfo.InvariantCulture),
            step.Name,
            _language[AgentJobSubsystems.LabelKey(step.Subsystem)],
            AgentJobPropertiesDialog.ActionText(_language, _model, step.OnSuccessAction, step.OnSuccessStep),
            AgentJobPropertiesDialog.ActionText(_language, _model, step.OnFailAction, step.OnFailStep)
        ];
        for (var index = 0; index < cells.Length; index++)
        {
            var cell = Cell(cells[index]);
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static Grid ColumnsGrid() => new() { ColumnDefinitions = new ColumnDefinitions(string.Join(',', Columns)) };

    private static TextBlock Cell(string text) => new()
    {
        Text = text,
        Margin = new Thickness(4, 1),
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    private TextBlock Label(string key)
    {
        var label = LoginDialog.Label(_language, key);
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private Button Button(string name, string key, string? glyph = null)
    {
        var button = new Button { Name = name, MinWidth = glyph is null ? 80 : 32 };
        if (glyph is null)
            button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        else
            button.Content = glyph;
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        ToolTip.SetTip(button, _language[key]);
        return button;
    }
}

/// <summary>New Job Step / Job Step Properties with the General and Advanced pages (P2-013 §4).</summary>
internal sealed class AgentJobStepDialog : Window
{
    private readonly Localizer _language;
    private readonly AgentJobModel _model;
    private readonly AgentJobStepDefinition _step;
    private readonly AgentJobStepDefinition? _original;
    private readonly IReadOnlyList<AgentJobStepDefinition> _targets;

    internal AgentJobStepDialog(Localizer language, AgentJobModel model, AgentJobStepDefinition step, bool isNew,
        AgentJobStepDefinition? original, Func<string, Task<string?>>? parse)
    {
        _language = language;
        _model = model;
        _step = step;
        _original = original;
        _targets = model.Steps.Where(other => other != original).ToList();
        Name = "AgentJobStepDialog";
        Title = isNew ? language["AgentStepNewTitle"] : language.Format("AgentStepPropertiesTitle", original?.Name ?? step.Name);
        Width = 640;
        Height = 560;
        MinWidth = 520;
        MinHeight = 440;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var readOnly = step.IsReadOnly;
        StepName = new TextBox { Name = "AgentStepName", Text = step.Name, MaxLength = AgentJobModel.MaximumNameLength };
        var types = readOnly ? [step.Subsystem] : AgentJobSubsystems.Creatable.ToList();
        StepType = new ComboBox
        {
            Name = "AgentStepType",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = types.Select(type => language[AgentJobSubsystems.LabelKey(type)]).ToList(),
            SelectedIndex = Math.Max(0, types.FindIndex(type => string.Equals(type, step.Subsystem, StringComparison.OrdinalIgnoreCase))),
            IsEnabled = !readOnly
        };
        RunAs = new ComboBox { Name = "AgentStepRunAs", HorizontalAlignment = HorizontalAlignment.Stretch };
        RunAs.ItemsSource = new[] { language["AgentStepRunAsAgentAccount"] }.Concat(model.CmdExecProxies).ToList();
        RunAs.SelectedIndex = Math.Max(0, model.CmdExecProxies.ToList().IndexOf(step.ProxyName) + 1);
        Database = new ComboBox
        {
            Name = "AgentStepDatabase",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = model.Databases.Contains(step.DatabaseName, StringComparer.Ordinal) || string.IsNullOrEmpty(step.DatabaseName)
                ? model.Databases : [.. model.Databases, step.DatabaseName]
        };
        Database.SelectedItem = step.DatabaseName;
        Command = new TextBox
        {
            Name = "AgentStepCommand",
            Text = step.Command,
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("monospace"),
            IsReadOnly = readOnly,
            MinHeight = 180
        };
        Command.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentStepCommandLabel"));
        ParseResult = new TextBlock { Name = "AgentStepParseResult", TextWrapping = TextWrapping.Wrap };
        var selectAll = SmallButton("AgentStepSelectAll");
        selectAll.Click += (_, _) => Command.SelectAll();
        var copy = SmallButton("AgentStepCopy");
        copy.Click += (_, _) => Command.Copy();
        var paste = SmallButton("AgentStepPaste");
        paste.Click += (_, _) => Command.Paste();
        ParseButton = SmallButton("AgentStepParse");
        ParseButton.IsEnabled = parse is not null;
        ParseButton.Click += async (_, _) =>
        {
            if (parse is null)
                return;
            var error = await parse(Command.Text ?? "");
            ParseResult.Text = error is null ? language["AgentStepParseSucceeded"] : error;
        };

        var commandButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { selectAll, copy, paste, ParseButton } };
        var commandLabel = LoginDialog.Label(language, "AgentStepCommandLabel");
        var commandArea = new DockPanel();
        DockPanel.SetDock(commandLabel, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(ParseResult, Avalonia.Controls.Dock.Bottom);
        DockPanel.SetDock(commandButtons, Avalonia.Controls.Dock.Bottom);
        commandArea.Children.Add(commandLabel);
        commandArea.Children.Add(ParseResult);
        commandArea.Children.Add(commandButtons);
        commandArea.Children.Add(Command);
        var generalFields = new StackPanel
        {
            Children =
            {
                AgentJobPropertiesDialog.LabeledRow(language, "AgentStepNameLabel", StepName),
                AgentJobPropertiesDialog.LabeledRow(language, "AgentStepTypeLabel", StepType),
                AgentJobPropertiesDialog.LabeledRow(language, "AgentStepRunAsLabel", RunAs),
                AgentJobPropertiesDialog.LabeledRow(language, "AgentStepDatabaseLabel", Database)
            }
        };
        var generalPage = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(generalFields, Avalonia.Controls.Dock.Top);
        generalPage.Children.Add(generalFields);
        generalPage.Children.Add(commandArea);

        OnSuccess = ActionCombo("AgentStepOnSuccess", step.OnSuccessAction, step.OnSuccessStep);
        OnFailure = ActionCombo("AgentStepOnFailure", step.OnFailAction, step.OnFailStep);
        RetryAttempts = new NumericUpDown { Name = "AgentStepRetryAttempts", Minimum = 0, Maximum = 9999, Value = step.RetryAttempts, FormatString = "0", Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        RetryInterval = new NumericUpDown { Name = "AgentStepRetryInterval", Minimum = 0, Maximum = 9999, Value = step.RetryInterval, FormatString = "0", Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        OutputFile = new TextBox { Name = "AgentStepOutputFile", Text = step.OutputFileName };
        AppendOutput = Check("AgentStepAppendOutput", AgentJobStepFlags.AppendOutputFile);
        LogToTable = Check("AgentStepLogToTable", AgentJobStepFlags.LogToTable);
        AppendToTable = Check("AgentStepAppendToTable", AgentJobStepFlags.AppendToTableLog);
        IncludeInHistory = Check("AgentStepIncludeInHistory", AgentJobStepFlags.IncludeStepOutputInHistory);
        RunAsUser = new TextBox { Name = "AgentStepRunAsUser", Text = step.DatabaseUserName };
        SuccessCode = new NumericUpDown { Name = "AgentStepSuccessCode", Minimum = int.MinValue, Maximum = int.MaxValue, Value = step.CmdExecSuccessCode, FormatString = "0", Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        TypeOptions = new TextBlock { Name = "AgentStepTypeOptions", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 2) };
        var advancedPage = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(8),
                Children =
                {
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentStepOnSuccessLabel", OnSuccess),
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentStepRetryAttemptsLabel", RetryAttempts),
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentStepRetryIntervalLabel", RetryInterval),
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentStepOnFailureLabel", OnFailure),
                    TypeOptions,
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentStepOutputFileLabel", OutputFile),
                    AppendOutput,
                    LogToTable,
                    AppendToTable,
                    IncludeInHistory,
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentStepRunAsUserLabel", RunAsUser),
                    AgentJobPropertiesDialog.LabeledRow(language, "AgentStepSuccessCodeLabel", SuccessCode)
                }
            }
        };

        Pages = new TabControl
        {
            Name = "AgentStepPages",
            Items =
            {
                new TabItem { Name = "AgentStepGeneralPage", Header = language["AgentStepPageGeneral"], Content = generalPage },
                new TabItem { Name = "AgentStepAdvancedPage", Header = language["AgentStepPageAdvanced"], Content = advancedPage }
            }
        };
        Validation = new TextBlock { Name = "AgentStepValidation", TextWrapping = TextWrapping.Wrap };
        Validation.Bind(TextBlock.ForegroundProperty, Validation.GetResourceObservable("SystemErrorTextColor"));
        OkButton = new Button { Name = "Ok", IsDefault = true, MinWidth = 80, IsEnabled = !readOnly };
        OkButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        OkButton.Click += (_, _) => Accept();
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(false);
        var footer = new DockPanel { Margin = new Thickness(8) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { OkButton, cancel } };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(Validation);
        var root = new DockPanel();
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(Pages);
        Content = root;

        StepType.SelectionChanged += (_, _) => UpdateTypeFields();
        UpdateTypeFields();
    }

    internal TabControl Pages { get; }
    internal TextBox StepName { get; }
    internal ComboBox StepType { get; }
    internal ComboBox RunAs { get; }
    internal ComboBox Database { get; }
    internal TextBox Command { get; }
    internal Button ParseButton { get; }
    internal TextBlock ParseResult { get; }
    internal ComboBox OnSuccess { get; }
    internal ComboBox OnFailure { get; }
    internal NumericUpDown RetryAttempts { get; }
    internal NumericUpDown RetryInterval { get; }
    internal TextBlock TypeOptions { get; }
    internal TextBox OutputFile { get; }
    internal CheckBox AppendOutput { get; }
    internal CheckBox LogToTable { get; }
    internal CheckBox AppendToTable { get; }
    internal CheckBox IncludeInHistory { get; }
    internal TextBox RunAsUser { get; }
    internal NumericUpDown SuccessCode { get; }
    internal TextBlock Validation { get; }
    internal Button OkButton { get; }

    private string SelectedSubsystem => _step.IsReadOnly
        ? _step.Subsystem
        : AgentJobSubsystems.Creatable[Math.Max(0, StepType.SelectedIndex)];

    /// <summary>Validates and copies the fields into the step; closes with true when it is valid.</summary>
    internal bool Accept()
    {
        var name = StepName.Text?.Trim() ?? "";
        string? error = null;
        if (name.Length == 0)
            error = _language["AgentStepNameRequired"];
        else if (!_model.IsStepNameAvailable(name, _original))
            error = _language.Format("AgentStepNameTaken", name);
        else if (string.Equals(SelectedSubsystem, AgentJobSubsystems.TSql, StringComparison.OrdinalIgnoreCase) && Database.SelectedItem is not string)
            error = _language["AgentStepDatabaseRequired"];
        Validation.Text = error ?? "";
        if (error is not null)
        {
            Pages.SelectedIndex = 0;
            StepName.Focus();
            return false;
        }

        var tsql = string.Equals(SelectedSubsystem, AgentJobSubsystems.TSql, StringComparison.OrdinalIgnoreCase);
        _step.Name = name;
        _step.Subsystem = SelectedSubsystem;
        _step.Command = Command.Text ?? "";
        _step.DatabaseName = tsql ? Database.SelectedItem as string ?? "" : "";
        _step.DatabaseUserName = tsql ? RunAsUser.Text?.Trim() ?? "" : "";
        _step.ProxyName = !tsql && RunAs.SelectedIndex > 0 ? _model.CmdExecProxies[RunAs.SelectedIndex - 1] : "";
        (_step.OnSuccessAction, _step.OnSuccessStep) = SelectedAction(OnSuccess);
        (_step.OnFailAction, _step.OnFailStep) = SelectedAction(OnFailure);
        _step.RetryAttempts = (int)(RetryAttempts.Value ?? 0);
        _step.RetryInterval = (int)(RetryInterval.Value ?? 0);
        _step.OutputFileName = OutputFile.Text?.Trim() ?? "";
        var flags = AgentJobStepFlags.None;
        foreach (var check in new[] { AppendOutput, LogToTable, AppendToTable, IncludeInHistory })
        {
            if (check.IsChecked == true && check.IsEnabled)
                flags |= (AgentJobStepFlags)check.Tag!;
        }
        _step.Flags = flags;
        _step.CmdExecSuccessCode = tsql ? 0 : (int)(SuccessCode.Value ?? 0);
        Close(true);
        return true;
    }

    private void UpdateTypeFields()
    {
        var tsql = string.Equals(SelectedSubsystem, AgentJobSubsystems.TSql, StringComparison.OrdinalIgnoreCase);
        Database.IsEnabled = tsql && !_step.IsReadOnly;
        RunAs.IsEnabled = !tsql && !_step.IsReadOnly;
        ParseButton.IsVisible = tsql;
        TypeOptions.Text = _language[AgentJobSubsystems.LabelKey(SelectedSubsystem)];
        LogToTable.IsEnabled = tsql;
        AppendToTable.IsEnabled = tsql;
        IncludeInHistory.IsEnabled = tsql;
        RunAsUser.IsEnabled = tsql;
        SuccessCode.IsEnabled = !tsql;
    }

    private ComboBox ActionCombo(string name, AgentJobStepAction action, AgentJobStepDefinition? target)
    {
        var items = new List<string>
        {
            _language["AgentStepActionNextStep"],
            _language["AgentStepActionQuitSuccess"],
            _language["AgentStepActionQuitFailure"]
        };
        items.AddRange(_targets.Select(other => _language.Format("AgentStepActionGoTo", _model.StepId(other), other.Name)));
        var combo = new ComboBox { Name = name, HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = items };
        combo.SelectedIndex = action switch
        {
            AgentJobStepAction.QuitWithSuccess => 1,
            AgentJobStepAction.QuitWithFailure => 2,
            AgentJobStepAction.GoToStep when target is not null && _targets.Contains(target) => 3 + _targets.ToList().IndexOf(target),
            _ => 0
        };
        return combo;
    }

    private (AgentJobStepAction, AgentJobStepDefinition?) SelectedAction(ComboBox combo) => combo.SelectedIndex switch
    {
        1 => (AgentJobStepAction.QuitWithSuccess, null),
        2 => (AgentJobStepAction.QuitWithFailure, null),
        >= 3 when combo.SelectedIndex - 3 < _targets.Count => (AgentJobStepAction.GoToStep, _targets[combo.SelectedIndex - 3]),
        _ => (AgentJobStepAction.GoToNextStep, null)
    };

    private CheckBox Check(string key, AgentJobStepFlags flag)
    {
        var check = new CheckBox { Name = key, Tag = flag, IsChecked = _step.Flags.HasFlag(flag) };
        check.Bind(ContentProperty, LocExtension.Bind(_language, key));
        return check;
    }

    private Button SmallButton(string key)
    {
        var button = new Button { Name = key };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }
}
