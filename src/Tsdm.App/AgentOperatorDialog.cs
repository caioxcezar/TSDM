using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>New Operator / Operator Properties (P2-013 Operator Properties): General and Notifications pages on
/// <see cref="TaskDialogWindow{TSession}"/>. OK runs <c>sp_add_operator</c> or <c>sp_update_operator</c> plus the
/// alert notification procedures in one transaction; Script writes the same T-SQL.</summary>
internal static class AgentOperatorDialog
{
    private static readonly Uri GeneralHelpUri = new("https://learn.microsoft.com/ssms/agent/operator-properties-new-operator-general-page");
    private static readonly Uri NotificationsHelpUri =
        new("https://learn.microsoft.com/ssms/agent/operator-properties-new-operator-notifications-page");

    /// <summary>Creates the dialog; <paramref name="operatorName"/> null opens <c>New Operator</c>.</summary>
    public static TaskDialogWindow<IAgentOperatorSession> Create(
        Localizer language,
        string server,
        string login,
        string? operatorName,
        Func<CancellationToken, Task<TaskDialogSession<IAgentOperatorSession>>> openSession,
        Action<string>? onApplied = null)
    {
        var general = new AgentOperatorGeneralPage(language);
        var notifications = new AgentOperatorNotificationsPage(language);
        AgentOperatorDefinition? original = null;
        var baseline = new AgentOperatorDefinition();
        var loaded = false;

        AgentOperatorDefinition Current() => notifications.Apply(general.Apply(baseline));

        async Task EnsureLoadedAsync(IAgentOperatorSession session, CancellationToken token)
        {
            if (loaded)
                return;
            var alerts = await session.LoadAlertNamesAsync(token);
            if (operatorName is not null)
            {
                original = await session.LoadOperatorAsync(operatorName, token)
                    ?? throw new InvalidOperationException(language.Format("AgentOperatorNotFound", operatorName));
                baseline = original;
            }
            general.Load(baseline);
            notifications.Load(alerts, baseline);
            loaded = true;
        }

        string? Validate() => loaded && AgentOperators.Validate(Current()) is { } key ? language[key] : null;

        var workflow = new TaskDialogWorkflow<IAgentOperatorSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                progress.Report(10);
                var edited = Current();
                await session.ExecuteAsync(AgentOperators.BuildScript(original, edited), cancellationToken);
                original = baseline = edited;
                onApplied?.Invoke(edited.Name);
                progress.Report(100);
            },
            hasChanges: () => loaded && (original is null || !Current().Equals(original)),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(AgentOperators.BuildScript(original, Current()));
            });

        var pages = new TaskDialogPage<IAgentOperatorSession>[]
        {
            new(language["AgentOperatorPageGeneral"], general,
                Load: async (session, token) =>
                {
                    await EnsureLoadedAsync(session, token);
                    general.FocusFirst();
                },
                Validate: Validate, FocusInvalid: general.FocusFirst, HelpUri: GeneralHelpUri),
            new(language["AgentOperatorPageNotifications"], notifications, Load: EnsureLoadedAsync, HelpUri: NotificationsHelpUri)
        };

        var window = new TaskDialogWindow<IAgentOperatorSession>(
            title: operatorName is null ? language["AgentOperatorNewTitle"] : language.Format("AgentOperatorPropertiesTitle", operatorName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
        general.Changed += window.RefreshActionState;
        notifications.Changed += window.RefreshActionState;
        return window;
    }
}

/// <summary>General page: Name, Enabled, e-mail and pager addresses and the pager on-duty schedule.</summary>
internal sealed class AgentOperatorGeneralPage : ScrollViewer
{
    private static readonly AgentPagerDays[] Weekdays =
        [AgentPagerDays.Monday, AgentPagerDays.Tuesday, AgentPagerDays.Wednesday, AgentPagerDays.Thursday, AgentPagerDays.Friday];

    private readonly TextBox _name = new() { Name = "AgentOperatorName", MaxLength = 128 };
    private readonly CheckBox _enabled;
    private readonly TextBox _email = new() { Name = "AgentOperatorEmail", MaxLength = 100 };
    private readonly TextBox _pager = new() { Name = "AgentOperatorPager", MaxLength = 100 };
    private readonly Dictionary<AgentPagerDays, CheckBox> _days = [];
    private readonly TimePicker _weekdayBegin = Time("AgentOperatorWeekdayBegin");
    private readonly TimePicker _weekdayEnd = Time("AgentOperatorWeekdayEnd");
    private readonly TimePicker _saturdayBegin = Time("AgentOperatorSaturdayBegin");
    private readonly TimePicker _saturdayEnd = Time("AgentOperatorSaturdayEnd");
    private readonly TimePicker _sundayBegin = Time("AgentOperatorSundayBegin");
    private readonly TimePicker _sundayEnd = Time("AgentOperatorSundayEnd");
    private bool _syncing;

    public AgentOperatorGeneralPage(Localizer language)
    {
        Name = "AgentOperatorGeneralPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _enabled = AgentAlertDialog.Check(language, "AgentOperatorEnabled", "AgentOperatorEnabled");
        LoginDialog.Named(language, _name, "AgentOperatorNameLabel");
        LoginDialog.Named(language, _email, "AgentOperatorEmailLabel");
        LoginDialog.Named(language, _pager, "AgentOperatorPagerLabel");
        foreach (var (picker, key) in new[]
        {
            (_weekdayBegin, "AgentOperatorWeekdayBegin"), (_weekdayEnd, "AgentOperatorWeekdayEnd"),
            (_saturdayBegin, "AgentOperatorSaturdayBegin"), (_saturdayEnd, "AgentOperatorSaturdayEnd"),
            (_sundayBegin, "AgentOperatorSundayBegin"), (_sundayEnd, "AgentOperatorSundayEnd")
        })
        {
            LoginDialog.Named(language, picker, key);
            picker.SelectedTimeChanged += (_, _) => OnChanged();
        }

        var top = AgentAlertDialog.Form("Auto,Auto");
        LoginDialog.Place(top, LoginDialog.Label(language, "AgentOperatorNameLabel"), 0, 0);
        LoginDialog.Place(top, _name, 0, 1);
        LoginDialog.Place(top, _enabled, 1, 1);

        var addresses = AgentAlertDialog.Form("Auto,Auto");
        LoginDialog.Place(addresses, LoginDialog.Label(language, "AgentOperatorEmailLabel"), 0, 0);
        LoginDialog.Place(addresses, _email, 0, 1);
        LoginDialog.Place(addresses, LoginDialog.Label(language, "AgentOperatorPagerLabel"), 1, 0);
        LoginDialog.Place(addresses, _pager, 1, 1);

        var schedule = new Grid
        {
            Name = "AgentOperatorSchedule",
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto"),
            ColumnSpacing = 16,
            RowSpacing = 6,
            Margin = new Thickness(4)
        };
        LoginDialog.Place(schedule, LoginDialog.Label(language, "AgentOperatorWorkdayBegin"), 0, 1);
        LoginDialog.Place(schedule, LoginDialog.Label(language, "AgentOperatorWorkdayEnd"), 0, 2);
        var row = 1;
        foreach (var (day, key) in new[]
        {
            (AgentPagerDays.Monday, "AgentOperatorMonday"), (AgentPagerDays.Tuesday, "AgentOperatorTuesday"),
            (AgentPagerDays.Wednesday, "AgentOperatorWednesday"), (AgentPagerDays.Thursday, "AgentOperatorThursday"),
            (AgentPagerDays.Friday, "AgentOperatorFriday")
        })
        {
            LoginDialog.Place(schedule, DayCheck(language, day, key), row++, 0);
        }
        var weekdays = LoginDialog.Label(language, "AgentOperatorMondayToFriday");
        weekdays.Margin = new Thickness(24, 0, 0, 0);
        LoginDialog.Place(schedule, weekdays, row, 0);
        LoginDialog.Place(schedule, _weekdayBegin, row, 1);
        LoginDialog.Place(schedule, _weekdayEnd, row++, 2);
        LoginDialog.Place(schedule, DayCheck(language, AgentPagerDays.Saturday, "AgentOperatorSaturday"), row, 0);
        LoginDialog.Place(schedule, _saturdayBegin, row, 1);
        LoginDialog.Place(schedule, _saturdayEnd, row++, 2);
        LoginDialog.Place(schedule, DayCheck(language, AgentPagerDays.Sunday, "AgentOperatorSunday"), row, 0);
        LoginDialog.Place(schedule, _sundayBegin, row, 1);
        LoginDialog.Place(schedule, _sundayEnd, row, 2);

        Content = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                top,
                AgentAlertGeneralPage.Section(language, "AgentOperatorNotificationOptions", addresses, "AgentOperatorAddresses"),
                AgentAlertGeneralPage.Section(language, "AgentOperatorPagerSchedule", schedule, "AgentOperatorScheduleSection")
            }
        };

        _name.TextChanged += (_, _) => OnChanged();
        _enabled.IsCheckedChanged += (_, _) => OnChanged();
        _email.TextChanged += (_, _) => OnChanged();
        _pager.TextChanged += (_, _) => OnChanged();
        UpdateState();
    }

    public event Action? Changed;

    public void Load(AgentOperatorDefinition definition)
    {
        _syncing = true;
        try
        {
            _name.Text = definition.Name;
            _enabled.IsChecked = definition.Enabled;
            _email.Text = definition.EmailAddress;
            _pager.Text = definition.PagerAddress;
            foreach (var (day, check) in _days)
                check.IsChecked = definition.PagerDays.HasFlag(day);
            _weekdayBegin.SelectedTime = definition.WeekdayBegin;
            _weekdayEnd.SelectedTime = definition.WeekdayEnd;
            _saturdayBegin.SelectedTime = definition.SaturdayBegin;
            _saturdayEnd.SelectedTime = definition.SaturdayEnd;
            _sundayBegin.SelectedTime = definition.SundayBegin;
            _sundayEnd.SelectedTime = definition.SundayEnd;
        }
        finally
        {
            _syncing = false;
        }
        UpdateState();
    }

    public AgentOperatorDefinition Apply(AgentOperatorDefinition definition) => definition with
    {
        Name = (_name.Text ?? string.Empty).Trim(),
        Enabled = _enabled.IsChecked == true,
        EmailAddress = (_email.Text ?? string.Empty).Trim(),
        PagerAddress = (_pager.Text ?? string.Empty).Trim(),
        PagerDays = _days.Where(pair => pair.Value.IsChecked == true).Aggregate(AgentPagerDays.None, (days, pair) => days | pair.Key),
        WeekdayBegin = _weekdayBegin.SelectedTime ?? definition.WeekdayBegin,
        WeekdayEnd = _weekdayEnd.SelectedTime ?? definition.WeekdayEnd,
        SaturdayBegin = _saturdayBegin.SelectedTime ?? definition.SaturdayBegin,
        SaturdayEnd = _saturdayEnd.SelectedTime ?? definition.SaturdayEnd,
        SundayBegin = _sundayBegin.SelectedTime ?? definition.SundayBegin,
        SundayEnd = _sundayEnd.SelectedTime ?? definition.SundayEnd
    };

    public void FocusFirst() => _name.Focus();

    private CheckBox DayCheck(Localizer language, AgentPagerDays day, string key)
    {
        var check = AgentAlertDialog.Check(language, $"AgentOperatorDay{day}", key);
        check.IsCheckedChanged += (_, _) => OnChanged();
        _days[day] = check;
        return check;
    }

    private static TimePicker Time(string name) =>
        new() { Name = name, ClockIdentifier = "24HourClock", MinuteIncrement = 1, MinWidth = 0, Width = 140 };

    private void OnChanged()
    {
        if (_syncing)
            return;
        UpdateState();
        Changed?.Invoke();
    }

    // The begin / end times apply to the days that are checked.
    private void UpdateState()
    {
        var anyWeekday = Weekdays.Any(day => _days.TryGetValue(day, out var check) && check.IsChecked == true);
        _weekdayBegin.IsEnabled = _weekdayEnd.IsEnabled = anyWeekday;
        _saturdayBegin.IsEnabled = _saturdayEnd.IsEnabled = _days.TryGetValue(AgentPagerDays.Saturday, out var saturday) && saturday.IsChecked == true;
        _sundayBegin.IsEnabled = _sundayEnd.IsEnabled = _days.TryGetValue(AgentPagerDays.Sunday, out var sunday) && sunday.IsChecked == true;
    }
}

/// <summary>Notifications page: <c>(•) Alerts ( ) Jobs</c> and a Name | E-mail | Pager list. Alert rows are
/// edited here; job rows are shown read-only because each job picks its operators itself.</summary>
internal sealed class AgentOperatorNotificationsPage : ScrollViewer
{
    private readonly Localizer _language;
    private readonly RadioButton _alerts = new() { Name = "AgentOperatorShowAlerts", GroupName = "AgentOperatorNotifications", IsChecked = true };
    private readonly RadioButton _jobs = new() { Name = "AgentOperatorShowJobs", GroupName = "AgentOperatorNotifications" };
    private readonly Grid _alertList = List("AgentOperatorAlertList");
    private readonly Grid _jobList = List("AgentOperatorJobList");
    private readonly TextBlock _jobsNote;
    private readonly List<(string Name, CheckBox Email, CheckBox Pager)> _alertRows = [];
    private bool _syncing;

    public AgentOperatorNotificationsPage(Localizer language)
    {
        _language = language;
        Name = "AgentOperatorNotificationsPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _alerts.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentOperatorShowAlerts"));
        _jobs.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentOperatorShowJobs"));
        _jobsNote = LoginDialog.Label(language, "AgentOperatorJobsReadOnly");
        _jobsNote.Opacity = 0.75;

        var border = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            Child = new StackPanel { Children = { _alertList, _jobList } }
        };
        border[!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush");
        Content = new StackPanel
        {
            Margin = new Thickness(4),
            Spacing = 8,
            Children =
            {
                LoginDialog.Label(language, "AgentOperatorNotificationsSentTo"),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _alerts, _jobs } },
                border,
                _jobsNote
            }
        };
        _alerts.IsCheckedChanged += (_, _) => UpdateState();
        UpdateState();
    }

    public event Action? Changed;

    public void Load(IReadOnlyList<string> alertNames, AgentOperatorDefinition definition)
    {
        _syncing = true;
        try
        {
            var current = definition.ActiveAlertNotifications.ToDictionary(item => item.Name, StringComparer.OrdinalIgnoreCase);
            var names = alertNames.Concat(current.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            _alertRows.Clear();
            Fill(_alertList, "AgentOperatorAlertColumn", "AgentOperatorNoAlerts",
                names.Select(name => current.TryGetValue(name, out var item) ? item : new AgentOperatorNotification(name, false, false)).ToArray(),
                editable: true);
            Fill(_jobList, "AgentOperatorJobColumn", "AgentOperatorNoJobs", definition.JobNotifications, editable: false);
        }
        finally
        {
            _syncing = false;
        }
    }

    public AgentOperatorDefinition Apply(AgentOperatorDefinition definition) => definition with
    {
        AlertNotifications = _alertRows
            .Select(row => new AgentOperatorNotification(row.Name, row.Email.IsChecked == true, row.Pager.IsChecked == true)).ToArray()
    };

    private void Fill(Grid list, string nameColumnKey, string emptyKey, IReadOnlyList<AgentOperatorNotification> rows, bool editable)
    {
        list.Children.Clear();
        list.RowDefinitions.Clear();
        list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Header(list, nameColumnKey, 0);
        Header(list, "AgentAlertEmailColumn", 1);
        Header(list, "AgentAlertPagerColumn", 2);
        if (rows.Count == 0)
        {
            list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var empty = LoginDialog.Label(_language, emptyKey);
            empty.Opacity = 0.75;
            LoginDialog.Place(list, empty, 1, 0, 3);
            return;
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var prefix = editable ? "AgentOperatorAlert" : "AgentOperatorJob";
            var email = new CheckBox
            {
                Name = $"{prefix}Email{i}",
                IsChecked = row.Email,
                IsEnabled = editable,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var pager = new CheckBox
            {
                Name = $"{prefix}Pager{i}",
                IsChecked = row.Pager,
                IsEnabled = editable,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Avalonia.Automation.AutomationProperties.SetName(email, _language.Format("AgentAlertEmailFor", row.Name));
            Avalonia.Automation.AutomationProperties.SetName(pager, _language.Format("AgentAlertPagerFor", row.Name));
            LoginDialog.Place(list, new TextBlock { Text = row.Name, VerticalAlignment = VerticalAlignment.Center }, i + 1, 0);
            LoginDialog.Place(list, email, i + 1, 1);
            LoginDialog.Place(list, pager, i + 1, 2);
            if (!editable)
                continue;
            email.IsCheckedChanged += (_, _) => OnChanged();
            pager.IsCheckedChanged += (_, _) => OnChanged();
            _alertRows.Add((row.Name, email, pager));
        }
    }

    private void Header(Grid list, string key, int column)
    {
        var header = LoginDialog.Label(_language, key);
        header.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        if (column > 0)
            header.HorizontalAlignment = HorizontalAlignment.Center;
        LoginDialog.Place(list, header, 0, column);
    }

    private static Grid List(string name) => new()
    {
        Name = name,
        ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
        ColumnSpacing = 16,
        RowSpacing = 4
    };

    private void OnChanged()
    {
        if (!_syncing)
            Changed?.Invoke();
    }

    private void UpdateState()
    {
        var alerts = _alerts.IsChecked == true;
        _alertList.IsVisible = alerts;
        _jobList.IsVisible = !alerts;
        _jobsNote.IsVisible = !alerts;
    }
}
