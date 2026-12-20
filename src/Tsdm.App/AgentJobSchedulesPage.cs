using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Schedules page: the schedule list with New... / Pick... / Edit... / Remove (P2-013 §4, §7.4).</summary>
internal sealed class AgentJobSchedulesPage : UserControl
{
    private static readonly string[] Columns = ["50", "1.2*", "70", "3*"];
    private readonly Localizer _language;
    private readonly AgentJobModel _model;

    internal AgentJobSchedulesPage(Localizer language, AgentJobModel model)
    {
        _language = language;
        _model = model;
        List = new ListBox
        {
            Name = "AgentJobScheduleList",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<AgentJobScheduleEntry>((entry, _) => entry == null ? null : Row(entry))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentJobScheduleListLabel"));
        List.SelectionChanged += (_, _) => UpdateButtons();
        List.DoubleTapped += (_, _) => _ = EditAsync();
        List.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && List.SelectedItem != null)
            {
                _ = EditAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete && List.SelectedItem != null)
            {
                Remove();
                e.Handled = true;
            }
        };

        NewButton = Button("AgentJobScheduleNew");
        PickButton = Button("AgentJobSchedulePick");
        EditButton = Button("AgentJobScheduleEdit");
        RemoveButton = Button("AgentJobScheduleRemove");
        NewButton.Click += (_, _) => _ = NewAsync();
        PickButton.Click += (_, _) => _ = PickAsync();
        EditButton.Click += (_, _) => _ = EditAsync();
        RemoveButton.Click += (_, _) => Remove();
        Status = new TextBlock { Name = "AgentJobScheduleStatus", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

        var header = ColumnsGrid();
        foreach (var (key, index) in new[] { "AgentJobScheduleColumnId", "AgentJobScheduleColumnName",
                     "AgentJobScheduleColumnEnabled", "AgentJobScheduleColumnDescription" }.Select((key, index) => (key, index)))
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

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { NewButton, PickButton, EditButton, RemoveButton }
        };
        var footer = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(Status);

        var layout = new DockPanel { Margin = new Thickness(4) };
        var title = LoginDialog.Label(language, "AgentJobScheduleListLabel");
        DockPanel.SetDock(title, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);
        layout.Children.Add(title);
        layout.Children.Add(footer);
        layout.Children.Add(frame);
        Content = layout;
        UpdateButtons();
    }

    internal ListBox List { get; }
    internal Button NewButton { get; }
    internal Button PickButton { get; }
    internal Button EditButton { get; }
    internal Button RemoveButton { get; }
    internal TextBlock Status { get; }
    internal Action? Changed { get; set; }
    internal Func<Window?>? Owner { get; set; }

    /// <summary>Reads the schedules the job owner owns, or null when the read failed or was skipped.</summary>
    internal Func<string, Task<IReadOnlyList<AgentJobScheduleRecord>?>>? LoadOwnerSchedules { get; set; }

    /// <summary>Today, for a new schedule's dates; replaceable in tests.</summary>
    internal Func<DateOnly> Today { get; set; } = () => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>Shows the schedule dialog and returns true on OK; replaceable in tests.</summary>
    internal Func<AgentScheduleDialog, Task<bool>>? ShowScheduleDialog { get; set; }

    /// <summary>Shows Pick Schedule for Job and returns true on OK; replaceable in tests.</summary>
    internal Func<AgentPickScheduleDialog, Task<bool>>? ShowPickDialog { get; set; }

    internal void Refresh()
    {
        var selected = List.SelectedItem;
        List.ItemsSource = null;
        List.ItemsSource = _model.Schedules.ToList();
        if (selected is AgentJobScheduleEntry entry && _model.Schedules.Contains(entry))
            List.SelectedItem = entry;
        UpdateButtons();
    }

    internal async Task NewAsync()
    {
        var dialog = new AgentScheduleDialog(_language, AgentScheduleDefinition.CreateDefault(Today()), isNew: true,
            readOnly: false, Today());
        if (!await ShowAsync(dialog))
            return;
        var entry = _model.AddSchedule(dialog.Definition.ToRecord());
        Refresh();
        List.SelectedItem = entry;
        Changed?.Invoke();
    }

    internal async Task EditAsync()
    {
        if (List.SelectedItem is not AgentJobScheduleEntry entry)
            return;
        var today = Today();
        var dialog = new AgentScheduleDialog(_language, AgentScheduleDefinition.FromRecord(entry.Schedule, today), isNew: false,
            readOnly: false, today);
        if (!await ShowAsync(dialog))
            return;
        _model.EditSchedule(entry, dialog.Definition.ToRecord());
        Refresh();
        Changed?.Invoke();
    }

    internal async Task PickAsync()
    {
        if (LoadOwnerSchedules is null)
            return;
        Status.Text = "";
        var owner = _model.Owner.Trim();
        var schedules = await LoadOwnerSchedules(owner);
        if (schedules is null)
            return;
        var listed = _model.Schedules.Where(entry => !entry.IsNew).Select(entry => entry.Schedule.Id).ToHashSet();
        var available = schedules.Where(schedule => !listed.Contains(schedule.Id)).ToList();
        if (available.Count == 0)
        {
            Status.Text = _language.Format("AgentPickScheduleNone", owner);
            return;
        }
        var dialog = new AgentPickScheduleDialog(_language, available, Today());
        dialog.ShowProperties = ShowScheduleDialog;
        bool accepted;
        if (ShowPickDialog is { } show)
            accepted = await show(dialog);
        else
            accepted = Owner?.Invoke() is { } window && await dialog.ShowDialog<bool>(window);
        if (!accepted || dialog.Selected is not { } picked)
            return;
        var entry = _model.PickSchedule(picked);
        Refresh();
        List.SelectedItem = entry;
        Changed?.Invoke();
    }

    internal void Remove()
    {
        if (List.SelectedItem is not AgentJobScheduleEntry entry)
            return;
        var index = List.SelectedIndex;
        _model.RemoveSchedule(entry);
        Refresh();
        if (_model.Schedules.Count > 0)
            List.SelectedIndex = Math.Min(index, _model.Schedules.Count - 1);
        Changed?.Invoke();
    }

    private async Task<bool> ShowAsync(AgentScheduleDialog dialog)
    {
        if (ShowScheduleDialog is { } show)
            return await show(dialog);
        return Owner?.Invoke() is { } owner && await dialog.ShowDialog<bool>(owner);
    }

    private void UpdateButtons()
    {
        var hasSelection = List.SelectedItem is AgentJobScheduleEntry;
        EditButton.IsEnabled = hasSelection;
        RemoveButton.IsEnabled = hasSelection;
    }

    private Control Row(AgentJobScheduleEntry entry)
    {
        var schedule = entry.Schedule;
        var grid = ColumnsGrid();
        string[] cells =
        [
            entry.IsNew ? "" : schedule.Id.ToString(CultureInfo.InvariantCulture),
            schedule.Name,
            _language[schedule.Enabled ? "AgentJobScheduleYes" : "AgentJobScheduleNo"],
            AgentScheduleDescription.Describe(_language, schedule)
        ];
        for (var index = 0; index < cells.Length; index++)
        {
            var cell = Cell(cells[index]);
            if (index == 3)
                ToolTip.SetTip(cell, cells[index]);
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }

    internal static Grid ColumnsGrid(IReadOnlyList<string>? columns = null) =>
        new() { ColumnDefinitions = new ColumnDefinitions(string.Join(',', columns ?? Columns)) };

    internal static TextBlock Cell(string text) => new()
    {
        Text = text,
        Margin = new Thickness(4, 1),
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    private Button Button(string key)
    {
        var button = new Button { Name = key, MinWidth = 80 };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        return button;
    }
}

/// <summary>New Job Schedule / Job Schedule Properties (P2-013 §4). Edits a copy of the schedule; OK leaves the
/// result in <see cref="Definition"/>.</summary>
internal sealed class AgentScheduleDialog : Window
{
    private static readonly AgentScheduleType[] Types =
        [AgentScheduleType.AgentStart, AgentScheduleType.Idle, AgentScheduleType.Recurring, AgentScheduleType.OneTime];
    private static readonly AgentScheduleSubdayUnit[] Units =
        [AgentScheduleSubdayUnit.Hours, AgentScheduleSubdayUnit.Minutes, AgentScheduleSubdayUnit.Seconds];
    private static readonly AgentScheduleRelativeDay[] RelativeDays =
    [
        AgentScheduleRelativeDay.Monday, AgentScheduleRelativeDay.Tuesday, AgentScheduleRelativeDay.Wednesday,
        AgentScheduleRelativeDay.Thursday, AgentScheduleRelativeDay.Friday, AgentScheduleRelativeDay.Saturday,
        AgentScheduleRelativeDay.Sunday, AgentScheduleRelativeDay.Day, AgentScheduleRelativeDay.Weekday,
        AgentScheduleRelativeDay.WeekendDay
    ];

    private readonly Localizer _language;
    private readonly bool _readOnly;
    private readonly DateOnly _today;
    private readonly Dictionary<AgentScheduleDays, CheckBox> _days = [];
    private readonly List<Control> _oneTimeFields = [];
    private readonly List<Control> _recurringFields = [];
    private bool _syncing;

    internal AgentScheduleDialog(Localizer language, AgentScheduleDefinition definition, bool isNew, bool readOnly, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _language = language;
        _readOnly = readOnly;
        _today = today;
        Definition = definition.Clone();
        Name = "AgentScheduleDialog";
        Title = isNew ? language["AgentScheduleNewTitle"] : language.Format("AgentSchedulePropertiesTitle", definition.Name);
        Width = 700;
        Height = 660;
        MinWidth = 600;
        MinHeight = 480;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Validation = new TextBlock { Name = "AgentScheduleValidation", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        Validation.Bind(TextBlock.ForegroundProperty, Validation.GetResourceObservable("SystemErrorTextColor"));
        ScheduleName = new TextBox { Name = "AgentScheduleName", MaxLength = AgentScheduleDefinition.MaximumNameLength };
        ScheduleType = Combo("AgentScheduleType", Types.Select(type => language["AgentScheduleType" + type]), "AgentScheduleTypeLabel");
        ScheduleType.MinWidth = 340;
        EnabledInput = AgentAlertDialog.Check(language, "AgentScheduleEnabled", "AgentScheduleEnabled");

        OneTimeDate = DatePicker("AgentScheduleOneTimeDate", "AgentScheduleOneTimeDateName");
        OneTimeTime = TimePicker("AgentScheduleOneTimeTime", "AgentScheduleOneTimeTimeName");

        Frequency = Combo("AgentScheduleFrequency",
            new[] { "AgentScheduleFrequencyDaily", "AgentScheduleFrequencyWeekly", "AgentScheduleFrequencyMonthly" }.Select(key => language[key]),
            "AgentScheduleOccursLabel");
        DailyInterval = Number("AgentScheduleDailyInterval", 1, 100, "AgentScheduleDailyIntervalName");
        WeeklyInterval = Number("AgentScheduleWeeklyInterval", 1, 100, "AgentScheduleWeeklyIntervalName");
        MonthDay = Number("AgentScheduleMonthDay", 1, 31, "AgentScheduleMonthDayName");
        MonthInterval = Number("AgentScheduleMonthInterval", 1, 100, "AgentScheduleMonthIntervalName");
        RelativeOrdinal = Combo("AgentScheduleRelativeOrdinal",
            Enum.GetValues<AgentScheduleOrdinal>().Select(ordinal => language[AgentScheduleDescription.OrdinalKey(ordinal)]),
            "AgentScheduleRelativeOrdinalName");
        RelativeDay = Combo("AgentScheduleRelativeDayInput",
            RelativeDays.Select(day => language[AgentScheduleDescription.RelativeDayKey(day)]), "AgentScheduleRelativeDayName");
        RelativeMonthInterval = Number("AgentScheduleRelativeMonthInterval", 1, 100, "AgentScheduleMonthIntervalName");
        MonthlyDayChoice = Radio("AgentScheduleMonthlyDayChoice", "AgentScheduleMonthlyDay", "AgentScheduleMonthly");
        MonthlyRelativeChoice = Radio("AgentScheduleMonthlyRelativeChoice", "AgentScheduleMonthlyThe", "AgentScheduleMonthly");

        OnceChoice = Radio("AgentScheduleOnceChoice", "AgentScheduleOccursOnceAt", "AgentScheduleDaily");
        EveryChoice = Radio("AgentScheduleEveryChoice", "AgentScheduleOccursEvery", "AgentScheduleDaily");
        OnceTime = TimePicker("AgentScheduleOnceTime", "AgentScheduleOccursOnceAt");
        SubdayInterval = Number("AgentScheduleSubdayInterval", 1, 86400, "AgentScheduleSubdayIntervalName");
        SubdayUnit = Combo("AgentScheduleSubdayUnit", Units.Select(unit => language["AgentScheduleUnit" + unit]),
            "AgentScheduleSubdayUnitName");
        StartingAt = TimePicker("AgentScheduleStartingAt", "AgentScheduleStartingAt");
        EndingAt = TimePicker("AgentScheduleEndingAt", "AgentScheduleEndingAt");

        StartDate = DatePicker("AgentScheduleStartDate", "AgentScheduleStartDateLabel");
        EndDateChoice = Radio("AgentScheduleEndDateChoice", "AgentScheduleEndDate", "AgentScheduleDuration");
        NoEndDateChoice = Radio("AgentScheduleNoEndDateChoice", "AgentScheduleNoEndDate", "AgentScheduleDuration");
        EndDate = DatePicker("AgentScheduleEndDateInput", "AgentScheduleEndDate");

        Summary = new TextBox
        {
            Name = "AgentScheduleSummary",
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            MinHeight = 48
        };

        DailyPanel = Line(Text("AgentScheduleRecursEveryLabel"), DailyInterval, Text("AgentScheduleDaysUnit"));
        var weekdays = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var day in AgentScheduleDescription.WeekDays)
        {
            var check = AgentAlertDialog.Check(language, "AgentScheduleDay" + day, AgentScheduleDescription.DayKey(day));
            check.MinWidth = 110;
            check.IsCheckedChanged += (_, _) => OnChanged();
            _days[day] = check;
            weekdays.Children.Add(check);
        }
        WeeklyPanel = new StackPanel
        {
            Spacing = 4,
            Children = { Line(Text("AgentScheduleRecursEveryLabel"), WeeklyInterval, Text("AgentScheduleWeeksOnUnit")), weekdays }
        };
        MonthlyPanel = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                Line(MonthlyDayChoice, MonthDay, Text("AgentScheduleOfEvery"), MonthInterval, Text("AgentScheduleMonthsUnit")),
                Line(MonthlyRelativeChoice, RelativeOrdinal, RelativeDay, Text("AgentScheduleOfEvery"), RelativeMonthInterval,
                    Text("AgentScheduleMonthsUnit"))
            }
        };

        var oneTime = Section("AgentScheduleOneTimeSection",
            Line(Text("AgentScheduleDateLabel"), OneTimeDate, Text("AgentScheduleTimeLabel"), OneTimeTime));
        _oneTimeFields.AddRange([OneTimeDate, OneTimeTime]);
        var frequency = Section("AgentScheduleFrequencySection",
            Line(Text("AgentScheduleOccursLabel"), Frequency), DailyPanel, WeeklyPanel, MonthlyPanel);
        var daily = Section("AgentScheduleDailySection",
            Line(OnceChoice, OnceTime),
            Line(EveryChoice, SubdayInterval, SubdayUnit),
            Line(Text("AgentScheduleStartingAt"), StartingAt, Text("AgentScheduleEndingAt"), EndingAt));
        var duration = Section("AgentScheduleDurationSection",
            Line(Text("AgentScheduleStartDateLabel"), StartDate),
            Line(EndDateChoice, EndDate),
            NoEndDateChoice);
        _recurringFields.AddRange([Frequency, DailyInterval, WeeklyInterval, MonthDay, MonthInterval, RelativeOrdinal, RelativeDay,
            RelativeMonthInterval, MonthlyDayChoice, MonthlyRelativeChoice, OnceChoice, EveryChoice, OnceTime, SubdayInterval,
            SubdayUnit, StartingAt, EndingAt, StartDate, EndDateChoice, NoEndDateChoice, EndDate]);
        _recurringFields.AddRange(_days.Values);
        var summaryLabel = LoginDialog.Label(language, "AgentScheduleDescriptionLabel");
        Summary.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentScheduleDescriptionLabel"));
        var summary = Section("AgentScheduleSummarySection", summaryLabel, Summary);

        var typeRow = new Grid { ColumnDefinitions = new ColumnDefinitions("120,Auto,*"), Margin = new Thickness(0, 3) };
        var typeLabel = LoginDialog.Label(language, "AgentScheduleTypeLabel");
        typeLabel.VerticalAlignment = VerticalAlignment.Center;
        EnabledInput.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(ScheduleType, 1);
        Grid.SetColumn(EnabledInput, 2);
        typeRow.Children.Add(typeLabel);
        typeRow.Children.Add(ScheduleType);
        typeRow.Children.Add(EnabledInput);

        var body = new StackPanel
        {
            Margin = new Thickness(10),
            Spacing = 4,
            Children =
            {
                AgentJobPropertiesDialog.LabeledRow(language, "AgentScheduleNameLabel", ScheduleName),
                typeRow,
                oneTime,
                frequency,
                daily,
                duration,
                summary
            }
        };

        OkButton = new Button { Name = "Ok", IsDefault = true, MinWidth = 80, IsEnabled = !readOnly };
        OkButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        OkButton.Click += (_, _) => Accept();
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { OkButton, cancel } };
        var footer = new DockPanel { Margin = new Thickness(10, 6, 10, 10) };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(Validation);
        var root = new DockPanel();
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = body });
        Content = root;

        Load(Definition);
        ScheduleName.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                OnChanged();
        };
        Opened += (_, _) => ScheduleName.Focus();
    }

    /// <summary>The schedule with the dialog's values; read it after OK.</summary>
    internal AgentScheduleDefinition Definition { get; private set; }

    internal TextBox ScheduleName { get; }
    internal ComboBox ScheduleType { get; }
    internal CheckBox EnabledInput { get; }
    internal CalendarDatePicker OneTimeDate { get; }
    internal TimePicker OneTimeTime { get; }
    internal ComboBox Frequency { get; }
    internal Control DailyPanel { get; }
    internal Control WeeklyPanel { get; }
    internal Control MonthlyPanel { get; }
    internal NumericUpDown DailyInterval { get; }
    internal NumericUpDown WeeklyInterval { get; }
    internal NumericUpDown MonthDay { get; }
    internal NumericUpDown MonthInterval { get; }
    internal ComboBox RelativeOrdinal { get; }
    internal ComboBox RelativeDay { get; }
    internal NumericUpDown RelativeMonthInterval { get; }
    internal RadioButton MonthlyDayChoice { get; }
    internal RadioButton MonthlyRelativeChoice { get; }
    internal RadioButton OnceChoice { get; }
    internal RadioButton EveryChoice { get; }
    internal TimePicker OnceTime { get; }
    internal NumericUpDown SubdayInterval { get; }
    internal ComboBox SubdayUnit { get; }
    internal TimePicker StartingAt { get; }
    internal TimePicker EndingAt { get; }
    internal CalendarDatePicker StartDate { get; }
    internal RadioButton EndDateChoice { get; }
    internal RadioButton NoEndDateChoice { get; }
    internal CalendarDatePicker EndDate { get; }
    internal TextBox Summary { get; }
    internal TextBlock Validation { get; }
    internal Button OkButton { get; }

    internal CheckBox DayCheck(AgentScheduleDays day) => _days[day];

    /// <summary>Validates and keeps the values; closes with true when the schedule is valid.</summary>
    internal bool Accept()
    {
        if (_readOnly)
            return false;
        var definition = Read();
        var error = definition.Validate();
        Validation.Text = error is null ? "" : _language[error];
        if (error is not null)
        {
            if (error.StartsWith("AgentScheduleName", StringComparison.Ordinal))
                ScheduleName.Focus();
            return false;
        }
        Definition = definition;
        Close(true);
        return true;
    }

    private void Load(AgentScheduleDefinition definition)
    {
        _syncing = true;
        try
        {
            ScheduleName.Text = definition.Name;
            ScheduleType.SelectedIndex = Array.IndexOf(Types, definition.Type);
            EnabledInput.IsChecked = definition.Enabled;
            OneTimeDate.SelectedDate = definition.OneTimeDate.ToDateTime(TimeOnly.MinValue);
            OneTimeTime.SelectedTime = definition.OneTimeTime;
            Frequency.SelectedIndex = (int)definition.Frequency;
            DailyInterval.Value = definition.DailyInterval;
            WeeklyInterval.Value = definition.WeeklyInterval;
            foreach (var (day, check) in _days)
                check.IsChecked = definition.WeekDays.HasFlag(day);
            MonthlyDayChoice.IsChecked = !definition.MonthlyRelative;
            MonthlyRelativeChoice.IsChecked = definition.MonthlyRelative;
            MonthDay.Value = definition.MonthDay;
            MonthInterval.Value = definition.MonthInterval;
            RelativeOrdinal.SelectedIndex = Array.IndexOf(Enum.GetValues<AgentScheduleOrdinal>(), definition.RelativeOrdinal);
            RelativeDay.SelectedIndex = Array.IndexOf(RelativeDays, definition.RelativeDay);
            RelativeMonthInterval.Value = definition.RelativeMonthInterval;
            var once = definition.SubdayUnit == AgentScheduleSubdayUnit.Once;
            OnceChoice.IsChecked = once;
            EveryChoice.IsChecked = !once;
            OnceTime.SelectedTime = definition.StartTime;
            SubdayUnit.SelectedIndex = once ? 0 : Array.IndexOf(Units, definition.SubdayUnit);
            SubdayInterval.Value = definition.SubdayInterval;
            StartingAt.SelectedTime = definition.StartTime;
            EndingAt.SelectedTime = definition.EndTime;
            StartDate.SelectedDate = definition.StartDate.ToDateTime(TimeOnly.MinValue);
            EndDateChoice.IsChecked = definition.EndDate is not null;
            NoEndDateChoice.IsChecked = definition.EndDate is null;
            EndDate.SelectedDate = (definition.EndDate ?? definition.StartDate).ToDateTime(TimeOnly.MinValue);
        }
        finally
        {
            _syncing = false;
        }
        UpdateState();
    }

    /// <summary>The fields as a schedule definition.</summary>
    private AgentScheduleDefinition Read()
    {
        var definition = Definition.Clone();
        definition.Name = ScheduleName.Text?.Trim() ?? "";
        definition.Type = Types[Math.Max(0, ScheduleType.SelectedIndex)];
        definition.Enabled = EnabledInput.IsChecked == true;
        definition.OneTimeDate = Date(OneTimeDate, _today);
        definition.OneTimeTime = Time(OneTimeTime);
        definition.Frequency = (AgentScheduleFrequency)Math.Max(0, Frequency.SelectedIndex);
        definition.DailyInterval = (int)(DailyInterval.Value ?? 1);
        definition.WeeklyInterval = (int)(WeeklyInterval.Value ?? 1);
        definition.WeekDays = _days.Where(pair => pair.Value.IsChecked == true)
            .Aggregate(AgentScheduleDays.None, (days, pair) => days | pair.Key);
        definition.MonthlyRelative = MonthlyRelativeChoice.IsChecked == true;
        definition.MonthDay = (int)(MonthDay.Value ?? 1);
        definition.MonthInterval = (int)(MonthInterval.Value ?? 1);
        definition.RelativeOrdinal = Enum.GetValues<AgentScheduleOrdinal>()[Math.Max(0, RelativeOrdinal.SelectedIndex)];
        definition.RelativeDay = RelativeDays[Math.Max(0, RelativeDay.SelectedIndex)];
        definition.RelativeMonthInterval = (int)(RelativeMonthInterval.Value ?? 1);
        var once = OnceChoice.IsChecked == true;
        definition.SubdayUnit = once ? AgentScheduleSubdayUnit.Once : Units[Math.Max(0, SubdayUnit.SelectedIndex)];
        definition.SubdayInterval = (int)(SubdayInterval.Value ?? 1);
        definition.StartTime = once ? Time(OnceTime) : Time(StartingAt);
        definition.EndTime = Time(EndingAt);
        definition.StartDate = Date(StartDate, _today);
        definition.EndDate = EndDateChoice.IsChecked == true ? Date(EndDate, definition.StartDate) : null;
        return definition;
    }

    private void OnChanged()
    {
        if (_syncing)
            return;
        Validation.Text = "";
        UpdateState();
    }

    /// <summary>Enables the sections the schedule type uses, shows the frequency's panel and refreshes the summary.</summary>
    private void UpdateState()
    {
        var type = Types[Math.Max(0, ScheduleType.SelectedIndex)];
        var frequency = (AgentScheduleFrequency)Math.Max(0, Frequency.SelectedIndex);
        DailyPanel.IsVisible = frequency == AgentScheduleFrequency.Daily;
        WeeklyPanel.IsVisible = frequency == AgentScheduleFrequency.Weekly;
        MonthlyPanel.IsVisible = frequency == AgentScheduleFrequency.Monthly;
        ScheduleName.IsReadOnly = _readOnly;
        ScheduleType.IsEnabled = !_readOnly;
        EnabledInput.IsEnabled = !_readOnly;
        foreach (var field in _oneTimeFields)
            field.IsEnabled = !_readOnly && type == AgentScheduleType.OneTime;
        var recurring = !_readOnly && type == AgentScheduleType.Recurring;
        foreach (var field in _recurringFields)
            field.IsEnabled = recurring;
        if (recurring)
        {
            var relative = MonthlyRelativeChoice.IsChecked == true;
            MonthDay.IsEnabled = MonthInterval.IsEnabled = !relative;
            RelativeOrdinal.IsEnabled = RelativeDay.IsEnabled = RelativeMonthInterval.IsEnabled = relative;
            var once = OnceChoice.IsChecked == true;
            OnceTime.IsEnabled = once;
            SubdayInterval.IsEnabled = SubdayUnit.IsEnabled = StartingAt.IsEnabled = EndingAt.IsEnabled = !once;
            EndDate.IsEnabled = EndDateChoice.IsChecked == true;
            // msdb accepts 1–24 hours, 1–1440 minutes and 10–86400 seconds.
            var unit = Units[Math.Max(0, SubdayUnit.SelectedIndex)];
            var (minimum, maximum) = unit switch
            {
                AgentScheduleSubdayUnit.Hours => (1, 24),
                AgentScheduleSubdayUnit.Minutes => (1, 1440),
                _ => (10, 86400)
            };
            var syncing = _syncing;
            _syncing = true;
            SubdayInterval.Minimum = minimum;
            SubdayInterval.Maximum = maximum;
            SubdayInterval.Value = Math.Clamp(SubdayInterval.Value ?? minimum, minimum, maximum);
            _syncing = syncing;
        }
        Summary.Text = AgentScheduleDescription.Describe(_language, Read().ToRecord());
    }

    private static DateOnly Date(CalendarDatePicker picker, DateOnly fallback) =>
        picker.SelectedDate is { } date ? DateOnly.FromDateTime(date) : fallback;

    private static TimeSpan Time(TimePicker picker) =>
        picker.SelectedTime is { } time ? new TimeSpan(time.Hours, time.Minutes, time.Seconds) : TimeSpan.Zero;

    private ComboBox Combo(string name, IEnumerable<string> items, string nameKey)
    {
        var combo = new ComboBox { Name = name, ItemsSource = items.ToList(), MinWidth = 110 };
        combo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, nameKey));
        combo.SelectionChanged += (_, _) => OnChanged();
        return combo;
    }

    private NumericUpDown Number(string name, int minimum, int maximum, string nameKey)
    {
        var number = new NumericUpDown
        {
            Name = name,
            Minimum = minimum,
            Maximum = maximum,
            Value = minimum,
            Increment = 1,
            FormatString = "0",
            Width = 120
        };
        number.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, nameKey));
        number.ValueChanged += (_, _) => OnChanged();
        return number;
    }

    private RadioButton Radio(string name, string key, string group)
    {
        var radio = new RadioButton { Name = name, GroupName = group + GetHashCode().ToString(CultureInfo.InvariantCulture), MinWidth = 120 };
        radio.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        radio.IsCheckedChanged += (_, _) => OnChanged();
        return radio;
    }

    private CalendarDatePicker DatePicker(string name, string nameKey)
    {
        var picker = new CalendarDatePicker { Name = name, Width = 160 };
        picker.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, nameKey));
        // SelectedDateChanged only fires once the template is applied; the property change always does.
        picker.PropertyChanged += (_, args) =>
        {
            if (args.Property == CalendarDatePicker.SelectedDateProperty)
                OnChanged();
        };
        return picker;
    }

    private TimePicker TimePicker(string name, string nameKey)
    {
        var picker = new TimePicker
        {
            Name = name,
            ClockIdentifier = "24HourClock",
            UseSeconds = true,
            MinuteIncrement = 1,
            SecondIncrement = 1,
            MinWidth = 0,
            Width = 190
        };
        picker.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, nameKey));
        picker.SelectedTimeChanged += (_, _) => OnChanged();
        return picker;
    }

    private TextBlock Text(string key)
    {
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return text;
    }

    private static StackPanel Line(params Control[] controls)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 2) };
        foreach (var control in controls)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(control);
        }
        return line;
    }

    private Control Section(string key, params Control[] children)
    {
        var title = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) };
        title.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        var content = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
        foreach (var child in children)
            content.Children.Add(child);
        return new StackPanel { Children = { title, content } };
    }
}

/// <summary>Pick Schedule for Job: the schedules the job owner owns that the job does not use yet (P2-013 §4).</summary>
internal sealed class AgentPickScheduleDialog : Window
{
    private static readonly string[] Columns = ["1.3*", "70", "3*", "110"];
    private readonly Localizer _language;
    private readonly DateOnly _today;

    internal AgentPickScheduleDialog(Localizer language, IReadOnlyList<AgentJobScheduleRecord> schedules, DateOnly today)
    {
        _language = language;
        _today = today;
        Name = "AgentPickScheduleDialog";
        Title = language["AgentPickScheduleTitle"];
        Width = 760;
        Height = 420;
        MinWidth = 520;
        MinHeight = 300;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        List = new ListBox
        {
            Name = "AgentPickScheduleList",
            SelectionMode = SelectionMode.Single,
            ItemsSource = schedules,
            ItemTemplate = new FuncDataTemplate<AgentJobScheduleRecord>((schedule, _) => schedule == null ? null : Row(schedule))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentPickScheduleHeading"));
        var header = AgentJobSchedulesPage.ColumnsGrid(Columns);
        foreach (var (key, index) in new[] { "AgentJobScheduleColumnName", "AgentJobScheduleColumnEnabled",
                     "AgentJobScheduleColumnDescription", "AgentPickScheduleColumnJobs" }.Select((key, index) => (key, index)))
        {
            var cell = AgentJobSchedulesPage.Cell(language[key]);
            cell.FontWeight = FontWeight.SemiBold;
            Grid.SetColumn(cell, index);
            header.Children.Add(cell);
        }
        var table = new DockPanel();
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        table.Children.Add(header);
        table.Children.Add(List);

        PropertiesButton = new Button { Name = "AgentPickScheduleProperties", MinWidth = 80, IsEnabled = false };
        PropertiesButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentPickScheduleProperties"));
        PropertiesButton.Click += (_, _) => _ = ShowSelectedAsync();
        OkButton = new Button { Name = "Ok", IsDefault = true, MinWidth = 80, IsEnabled = false };
        OkButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        OkButton.Click += (_, _) => Accept();
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));
        cancel.Click += (_, _) => Close(false);
        List.SelectionChanged += (_, _) => OkButton.IsEnabled = PropertiesButton.IsEnabled = List.SelectedItem is not null;
        List.DoubleTapped += (_, _) => Accept();

        var heading = LoginDialog.Label(language, "AgentPickScheduleHeading");
        heading.Margin = new Thickness(0, 0, 0, 4);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { OkButton, cancel } };
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { PropertiesButton } });
        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(heading, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(heading);
        root.Children.Add(footer);
        root.Children.Add(new Border { Classes = { "listFrame" }, Child = table });
        Content = root;
        Opened += (_, _) => List.Focus();
    }

    internal ListBox List { get; }
    internal Button PropertiesButton { get; }
    internal Button OkButton { get; }

    /// <summary>The schedule chosen with OK.</summary>
    internal AgentJobScheduleRecord? Selected { get; private set; }

    /// <summary>Shows a read-only schedule dialog for Properties; null shows it over this dialog.</summary>
    internal Func<AgentScheduleDialog, Task<bool>>? ShowProperties { get; set; }

    internal bool Accept()
    {
        if (List.SelectedItem is not AgentJobScheduleRecord schedule)
            return false;
        Selected = schedule;
        Close(true);
        return true;
    }

    internal async Task ShowSelectedAsync()
    {
        if (List.SelectedItem is not AgentJobScheduleRecord schedule)
            return;
        var dialog = new AgentScheduleDialog(_language, AgentScheduleDefinition.FromRecord(schedule, _today), isNew: false,
            readOnly: true, _today);
        if (ShowProperties is { } show)
            await show(dialog);
        else
            await dialog.ShowDialog<bool>(this);
    }

    private Control Row(AgentJobScheduleRecord schedule)
    {
        var grid = AgentJobSchedulesPage.ColumnsGrid(Columns);
        string[] cells =
        [
            schedule.Name,
            _language[schedule.Enabled ? "AgentJobScheduleYes" : "AgentJobScheduleNo"],
            AgentScheduleDescription.Describe(_language, schedule),
            schedule.JobCount.ToString(CultureInfo.InvariantCulture)
        ];
        for (var index = 0; index < cells.Length; index++)
        {
            var cell = AgentJobSchedulesPage.Cell(cells[index]);
            if (index == 2)
                ToolTip.SetTip(cell, cells[index]);
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }
}
