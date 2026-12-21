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

/// <summary>Alerts page of Job Properties: alerts that run this job, with Add... / Edit... / Remove (P2-013 §4).</summary>
internal sealed class AgentJobAlertsPage : UserControl
{
    private static readonly string[] Columns = ["1.8*", "2.2*", "70"];
    private readonly Localizer _language;
    private readonly AgentJobModel _model;
    private AgentAlertCatalog? _catalog;

    internal AgentJobAlertsPage(Localizer language, AgentJobModel model)
    {
        _language = language;
        _model = model;
        List = new ListBox
        {
            Name = "AgentJobAlertList",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<AgentJobAlertEntry>((entry, _) => entry == null ? null : Row(entry))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentJobAlertListLabel"));
        List.SelectionChanged += (_, _) => UpdateButtons();
        List.DoubleTapped += (_, _) => _ = EditAsync();
        List.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && List.SelectedItem != null && _model.CanAlterAlerts)
            {
                _ = EditAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete && List.SelectedItem != null && _model.CanAlterAlerts)
            {
                Remove();
                e.Handled = true;
            }
        };

        AddButton = Button("AgentJobAlertAdd");
        EditButton = Button("AgentJobAlertEdit");
        RemoveButton = Button("AgentJobAlertRemove");
        AddButton.Click += (_, _) => _ = AddAsync();
        EditButton.Click += (_, _) => _ = EditAsync();
        RemoveButton.Click += (_, _) => Remove();

        var header = ColumnsGrid();
        foreach (var (key, index) in new[] { "AgentJobAlertColumnName", "AgentJobAlertColumnType",
                     "AgentJobAlertColumnEnabled" }.Select((key, index) => (key, index)))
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
            Margin = new Thickness(0, 6, 0, 0),
            Children = { AddButton, EditButton, RemoveButton }
        };

        var layout = new DockPanel { Margin = new Thickness(4) };
        var title = LoginDialog.Label(language, "AgentJobAlertListLabel");
        DockPanel.SetDock(title, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        layout.Children.Add(title);
        layout.Children.Add(buttons);
        layout.Children.Add(frame);
        Content = layout;
        UpdateButtons();
    }

    internal ListBox List { get; }
    internal Button AddButton { get; }
    internal Button EditButton { get; }
    internal Button RemoveButton { get; }
    internal Action? Changed { get; set; }
    internal Func<Window?>? Owner { get; set; }

    /// <summary>Loads the Alert dialog catalog lazily on first Add... / Edit... click.</summary>
    internal Func<Task<AgentAlertCatalog?>>? LoadAlertCatalog { get; set; }

    /// <summary>Shows the modal alert editor and returns true on OK; replaceable in tests.</summary>
    internal Func<AgentJobAlertDialog, Task<bool>>? ShowAlertDialog { get; set; }

    internal void Refresh()
    {
        var selected = List.SelectedItem;
        List.ItemsSource = null;
        List.ItemsSource = _model.Alerts.ToList();
        if (selected is AgentJobAlertEntry entry && _model.Alerts.Contains(entry))
            List.SelectedItem = entry;
        UpdateButtons();
    }

    internal async Task AddAsync()
    {
        if (!_model.CanAlterAlerts)
            return;
        var catalog = await EnsureCatalogAsync();
        if (catalog is null)
            return;
        var dialog = new AgentJobAlertDialog(_language, _model, catalog, new AgentAlertDefinition(), isNew: true, originalEntry: null);
        if (!await ShowAsync(dialog) || dialog.Result is not { } created)
            return;
        var entry = _model.AddAlert(created);
        Refresh();
        List.SelectedItem = entry;
        Changed?.Invoke();
    }

    internal async Task EditAsync()
    {
        if (!_model.CanAlterAlerts || List.SelectedItem is not AgentJobAlertEntry entry)
            return;
        var catalog = await EnsureCatalogAsync();
        if (catalog is null)
            return;
        var dialog = new AgentJobAlertDialog(_language, _model, catalog, entry.Alert, isNew: false, originalEntry: entry);
        if (!await ShowAsync(dialog) || dialog.Result is not { } edited)
            return;
        _model.EditAlert(entry, edited);
        Refresh();
        Changed?.Invoke();
    }

    internal void Remove()
    {
        if (!_model.CanAlterAlerts || List.SelectedItem is not AgentJobAlertEntry entry)
            return;
        var index = List.SelectedIndex;
        _model.RemoveAlert(entry);
        Refresh();
        if (_model.Alerts.Count > 0)
            List.SelectedIndex = Math.Min(index, _model.Alerts.Count - 1);
        Changed?.Invoke();
    }

    private async Task<AgentAlertCatalog?> EnsureCatalogAsync()
    {
        if (_catalog is not null)
            return _catalog;
        if (LoadAlertCatalog is null)
            return new AgentAlertCatalog(_model.Databases, [], _model.Operators, []);
        _catalog = await LoadAlertCatalog();
        return _catalog;
    }

    private async Task<bool> ShowAsync(AgentJobAlertDialog dialog)
    {
        if (ShowAlertDialog is { } show)
            return await show(dialog);
        return Owner?.Invoke() is { } owner && await dialog.ShowDialog<bool>(owner);
    }

    private void UpdateButtons()
    {
        var hasSelection = List.SelectedIndex >= 0;
        AddButton.IsEnabled = _model.CanAlterAlerts;
        EditButton.IsEnabled = _model.CanAlterAlerts && hasSelection;
        RemoveButton.IsEnabled = _model.CanAlterAlerts && hasSelection;
    }

    private Control Row(AgentJobAlertEntry entry)
    {
        var grid = ColumnsGrid();
        string[] cells =
        [
            entry.Alert.Name,
            _language[entry.Alert.Type == AgentAlertType.Event ? "AgentAlertTypeEvent" : "AgentAlertTypePerformance"],
            _language[entry.Alert.Enabled ? "AgentJobScheduleYes" : "AgentJobScheduleNo"]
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

    private Button Button(string key)
    {
        var button = new Button { Name = key, MinWidth = 80 };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        return button;
    }
}

/// <summary>Modal New Alert / Alert Properties editor opened from Job Properties ▸ Alerts (P2-013 §4).</summary>
internal sealed class AgentJobAlertDialog : Window
{
    private readonly Localizer _language;
    private readonly AgentJobModel _model;
    private readonly AgentAlertDefinition _baseline;
    private readonly AgentJobAlertEntry? _originalEntry;

    internal AgentJobAlertDialog(Localizer language, AgentJobModel model, AgentAlertCatalog catalog,
        AgentAlertDefinition alert, bool isNew, AgentJobAlertEntry? originalEntry)
    {
        _language = language;
        _model = model;
        _baseline = alert;
        _originalEntry = originalEntry;

        Name = "AgentJobAlertDialog";
        Title = isNew ? language["AgentAlertNewTitle"] : language.Format("AgentAlertPropertiesTitle", alert.Name);
        Width = 640;
        Height = 560;
        MinWidth = 520;
        MinHeight = 440;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        General = new AgentAlertGeneralPage(language);
        Response = new AgentAlertResponsePage(language);
        Options = new AgentAlertOptionsPage(language);
        var jobLabel = !string.IsNullOrWhiteSpace(model.Name) ? model.Name.Trim() : language["AgentJobNewTitle"];
        General.Load(catalog, alert);
        Response.Load(catalog, alert, lockedJobName: jobLabel);
        Options.Load(alert);

        Pages = new TabControl
        {
            Name = "AgentJobAlertPages",
            Items =
            {
                new TabItem { Name = "AgentJobAlertGeneralTab", Header = language["AgentAlertPageGeneral"], Content = General },
                new TabItem { Name = "AgentJobAlertResponseTab", Header = language["AgentAlertPageResponse"], Content = Response },
                new TabItem { Name = "AgentJobAlertOptionsTab", Header = language["AgentAlertPageOptions"], Content = Options }
            }
        };

        Validation = new TextBlock { Name = "AgentJobAlertValidation", TextWrapping = TextWrapping.Wrap };
        Validation.Bind(TextBlock.ForegroundProperty, Validation.GetResourceObservable("SystemErrorTextColor"));
        OkButton = new Button { Name = "Ok", IsDefault = true, MinWidth = 80 };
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
    }

    internal TabControl Pages { get; }
    internal AgentAlertGeneralPage General { get; }
    internal AgentAlertResponsePage Response { get; }
    internal AgentAlertOptionsPage Options { get; }
    internal TextBlock Validation { get; }
    internal Button OkButton { get; }
    internal AgentAlertDefinition? Result { get; private set; }

    /// <summary>Validates and stores the edited alert; closes with true when valid.</summary>
    internal bool Accept()
    {
        var edited = Options.Apply(Response.Apply(General.Apply(_baseline)));
        string? error = null;
        var invalidPage = 0;
        if (AgentAlerts.Validate(edited) is { } key)
        {
            error = _language[key];
            if (key == "AgentAlertDelayRange")
                invalidPage = 2;
        }
        else if (!_model.IsAlertNameAvailable(edited.Name, _originalEntry))
        {
            error = _language.Format("AgentJobAlertNameTaken", edited.Name.Trim());
        }

        Validation.Text = error ?? "";
        if (error is not null)
        {
            Pages.SelectedIndex = invalidPage;
            if (invalidPage == 0)
                General.FocusFirst();
            return false;
        }

        Result = edited;
        Close(true);
        return true;
    }
}

/// <summary>Notifications page of Job Properties: E-mail, Page, Windows Application event log and
/// Automatically delete job (P2-013 §4, D-JOBPROPS).</summary>
internal sealed class AgentJobNotificationsPage : ScrollViewer
{
    private readonly Localizer _language;
    private readonly AgentJobModel _model;
    private bool _refreshing;

    internal AgentJobNotificationsPage(Localizer language, AgentJobModel model)
    {
        _language = language;
        _model = model;
        Name = "AgentJobNotificationsPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

        var conditions = new[]
        {
            language["AgentJobNotifyWhenSucceeds"],
            language["AgentJobNotifyWhenFails"],
            language["AgentJobNotifyWhenCompletes"]
        };

        EmailCheck = AgentAlertDialog.Check(language, "AgentJobNotifyEmailCheck", "AgentJobNotifyEmail");
        EmailOperator = OperatorCombo(language, "AgentJobNotifyEmailOperator", "AgentJobNotifyEmailOperator");
        EmailLevel = ConditionCombo(language, "AgentJobNotifyEmailLevel", "AgentJobNotifyEmailCondition", conditions, defaultIndex: 1);

        PageCheck = AgentAlertDialog.Check(language, "AgentJobNotifyPageCheck", "AgentJobNotifyPage");
        PageOperator = OperatorCombo(language, "AgentJobNotifyPageOperator", "AgentJobNotifyPageOperator");
        PageLevel = ConditionCombo(language, "AgentJobNotifyPageLevel", "AgentJobNotifyPageCondition", conditions, defaultIndex: 1);

        EventLogCheck = AgentAlertDialog.Check(language, "AgentJobNotifyEventLogCheck", "AgentJobNotifyEventLog");
        EventLogLevel = ConditionCombo(language, "AgentJobNotifyEventLogLevel", "AgentJobNotifyEventLogCondition", conditions, defaultIndex: 1);

        DeleteCheck = AgentAlertDialog.Check(language, "AgentJobNotifyDeleteCheck", "AgentJobNotifyDelete");
        DeleteLevel = ConditionCombo(language, "AgentJobNotifyDeleteLevel", "AgentJobNotifyDeleteCondition", conditions, defaultIndex: 0);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8
        };
        LoginDialog.Place(grid, EmailCheck, 0, 0);
        LoginDialog.Place(grid, EmailOperator, 0, 1);
        LoginDialog.Place(grid, EmailLevel, 0, 2);

        LoginDialog.Place(grid, PageCheck, 1, 0);
        LoginDialog.Place(grid, PageOperator, 1, 1);
        LoginDialog.Place(grid, PageLevel, 1, 2);

        LoginDialog.Place(grid, EventLogCheck, 2, 0, 2);
        LoginDialog.Place(grid, EventLogLevel, 2, 2);

        LoginDialog.Place(grid, DeleteCheck, 3, 0, 2);
        LoginDialog.Place(grid, DeleteLevel, 3, 2);

        Content = new StackPanel
        {
            Margin = new Thickness(4),
            Spacing = 10,
            Children =
            {
                LoginDialog.Label(language, "AgentJobNotificationsHeader"),
                grid
            }
        };

        EmailCheck.IsCheckedChanged += (_, _) => OnToggle(EmailCheck, EmailOperator);
        EmailOperator.SelectionChanged += (_, _) => OnChanged();
        EmailLevel.SelectionChanged += (_, _) => OnChanged();

        PageCheck.IsCheckedChanged += (_, _) => OnToggle(PageCheck, PageOperator);
        PageOperator.SelectionChanged += (_, _) => OnChanged();
        PageLevel.SelectionChanged += (_, _) => OnChanged();

        EventLogCheck.IsCheckedChanged += (_, _) => OnChanged();
        EventLogLevel.SelectionChanged += (_, _) => OnChanged();

        DeleteCheck.IsCheckedChanged += (_, _) => OnChanged();
        DeleteLevel.SelectionChanged += (_, _) => OnChanged();
        UpdateEnabled();
    }

    internal CheckBox EmailCheck { get; }
    internal ComboBox EmailOperator { get; }
    internal ComboBox EmailLevel { get; }
    internal CheckBox PageCheck { get; }
    internal ComboBox PageOperator { get; }
    internal ComboBox PageLevel { get; }
    internal CheckBox EventLogCheck { get; }
    internal ComboBox EventLogLevel { get; }
    internal CheckBox DeleteCheck { get; }
    internal ComboBox DeleteLevel { get; }
    internal Action? Changed { get; set; }

    internal void Refresh()
    {
        _refreshing = true;
        try
        {
            FillOperators(EmailOperator, _model.EmailOperator);
            FillOperators(PageOperator, _model.PageOperator);

            EmailCheck.IsChecked = _model.NotifyLevelEmail is >= 1 and <= 3;
            EmailLevel.SelectedIndex = LevelToIndex(_model.NotifyLevelEmail, defaultIndex: 1);
            EmailOperator.SelectedItem = !string.IsNullOrEmpty(_model.EmailOperator) ? _model.EmailOperator : null;

            PageCheck.IsChecked = _model.NotifyLevelPage is >= 1 and <= 3;
            PageLevel.SelectedIndex = LevelToIndex(_model.NotifyLevelPage, defaultIndex: 1);
            PageOperator.SelectedItem = !string.IsNullOrEmpty(_model.PageOperator) ? _model.PageOperator : null;

            EventLogCheck.IsChecked = _model.NotifyLevelEventLog is >= 1 and <= 3;
            EventLogLevel.SelectedIndex = LevelToIndex(_model.NotifyLevelEventLog, defaultIndex: 1);

            DeleteCheck.IsChecked = _model.DeleteLevel is >= 1 and <= 3;
            DeleteLevel.SelectedIndex = LevelToIndex(_model.DeleteLevel, defaultIndex: 0);
        }
        finally
        {
            _refreshing = false;
        }
        UpdateEnabled();
    }

    internal void FocusInvalid()
    {
        if (_model.NotifyLevelEmail != 0 && string.IsNullOrWhiteSpace(_model.EmailOperator))
            EmailOperator.Focus();
        else
            PageOperator.Focus();
    }

    private void FillOperators(ComboBox combo, string current)
    {
        var items = !string.IsNullOrEmpty(current) && !_model.Operators.Contains(current, StringComparer.Ordinal)
            ? [current, .. _model.Operators]
            : _model.Operators;
        combo.ItemsSource = items;
    }

    private void OnToggle(CheckBox check, ComboBox operatorCombo)
    {
        if (_refreshing)
            return;
        if (check.IsChecked == true && operatorCombo.SelectedItem is null && operatorCombo.ItemCount > 0)
        {
            _refreshing = true;
            try { operatorCombo.SelectedIndex = 0; }
            finally { _refreshing = false; }
        }
        OnChanged();
    }

    private void OnChanged()
    {
        if (_refreshing)
            return;
        UpdateEnabled();
        _model.NotifyLevelEmail = EmailCheck.IsChecked == true ? IndexToLevel(EmailLevel.SelectedIndex, defaultLevel: 2) : 0;
        _model.EmailOperator = EmailCheck.IsChecked == true ? EmailOperator.SelectedItem as string ?? "" : "";
        _model.NotifyLevelPage = PageCheck.IsChecked == true ? IndexToLevel(PageLevel.SelectedIndex, defaultLevel: 2) : 0;
        _model.PageOperator = PageCheck.IsChecked == true ? PageOperator.SelectedItem as string ?? "" : "";
        _model.NotifyLevelEventLog = EventLogCheck.IsChecked == true ? IndexToLevel(EventLogLevel.SelectedIndex, defaultLevel: 2) : 0;
        _model.DeleteLevel = DeleteCheck.IsChecked == true ? IndexToLevel(DeleteLevel.SelectedIndex, defaultLevel: 1) : 0;
        Changed?.Invoke();
    }

    private void UpdateEnabled()
    {
        var email = EmailCheck.IsChecked == true;
        EmailOperator.IsEnabled = email;
        EmailLevel.IsEnabled = email;

        var page = PageCheck.IsChecked == true;
        PageOperator.IsEnabled = page;
        PageLevel.IsEnabled = page;

        EventLogLevel.IsEnabled = EventLogCheck.IsChecked == true;
        DeleteLevel.IsEnabled = DeleteCheck.IsChecked == true;
    }

    private static int LevelToIndex(int level, int defaultIndex) => level is >= 1 and <= 3 ? level - 1 : defaultIndex;

    private static int IndexToLevel(int index, int defaultLevel) => index is >= 0 and <= 2 ? index + 1 : defaultLevel;

    private static ComboBox OperatorCombo(Localizer language, string name, string labelKey)
    {
        var combo = new ComboBox { Name = name, HorizontalAlignment = HorizontalAlignment.Stretch };
        LoginDialog.Named(language, combo, labelKey);
        return combo;
    }

    private static ComboBox ConditionCombo(Localizer language, string name, string labelKey, string[] items, int defaultIndex)
    {
        var combo = new ComboBox
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = items,
            SelectedIndex = defaultIndex
        };
        LoginDialog.Named(language, combo, labelKey);
        return combo;
    }
}
