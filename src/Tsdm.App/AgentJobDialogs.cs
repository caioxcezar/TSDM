using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Start Job at Step... picker shown when the job has several steps (P2-013 §7.6).</summary>
internal sealed class StartJobAtStepDialog : Window
{
    public StartJobAtStepDialog(Localizer language, string serverName, string jobName, IReadOnlyList<AgentJobStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        Name = "StartJobAtStepDialog";
        Title = language.Format("AgentStartJobAtStepTitle", serverName);
        Width = 460;
        Height = 340;
        MinWidth = 360;
        MinHeight = 260;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var heading = new TextBlock
        {
            Text = language.Format("AgentStartJobAtStepHeading", jobName),
            TextWrapping = TextWrapping.Wrap
        };
        var list = new ListBox
        {
            Name = "StartJobSteps",
            ItemsSource = steps.Select(step => step.DisplayText).ToArray(),
            SelectedIndex = steps.Count > 0 ? 0 : -1
        };
        list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AgentStartJobAtStepList"));
        var start = new Button
        {
            Name = "Start",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = true,
            Classes = { "accent" }
        };
        start.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentStartJobAtStepStart"));
        var cancel = new Button
        {
            Name = "Cancel",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsCancel = true
        };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));
        list.SelectionChanged += (_, _) => start.IsEnabled = list.SelectedIndex >= 0;
        list.DoubleTapped += (_, _) => Accept();
        start.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close(null);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { start, cancel }
        };
        var content = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        DockPanel.SetDock(heading, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        heading.Margin = new Thickness(0, 0, 0, 8);
        buttons.Margin = new Thickness(0, 12, 0, 0);
        content.Children.Add(heading);
        content.Children.Add(buttons);
        content.Children.Add(list);
        Content = content;
        Opened += (_, _) => list.Focus();

        void Accept()
        {
            if (list.SelectedIndex >= 0)
                Close(steps[list.SelectedIndex]);
        }
    }
}

/// <summary>Start Jobs / Stop Jobs progress dialog: one row per action with its status until the work
/// finishes or the dialog is closed. Closing only stops tracking; the job keeps running (P2-013 §7.6).</summary>
internal sealed class AgentJobProgressDialog : Window
{
    private readonly Localizer _language;
    private readonly TextBlock[] _statuses;
    private readonly TextBlock[] _messages;

    public AgentJobProgressDialog(
        Localizer language,
        string title,
        IReadOnlyList<string> actions,
        Func<Action<int, AgentJobActionStatus, string?>, CancellationToken, Task> run)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(run);
        _language = language;
        Name = "AgentJobProgressDialog";
        Title = title;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), RowDefinitions = new RowDefinitions("Auto") };
        AddCell(grid, new TextBlock { FontWeight = FontWeight.SemiBold }, 0, 0)
            .Bind(TextBlock.TextProperty, LocExtension.Bind(language, "WizardAction"));
        AddCell(grid, new TextBlock { FontWeight = FontWeight.SemiBold }, 0, 1)
            .Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AgentJobProgressStatus"));

        _statuses = new TextBlock[actions.Count];
        _messages = new TextBlock[actions.Count];
        for (var i = 0; i < actions.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var row = 1 + (i * 2);
            AddCell(grid, new TextBlock { Text = actions[i], TextWrapping = TextWrapping.Wrap }, row, 0);
            _statuses[i] = new TextBlock { Name = FormattableString.Invariant($"AgentJobStatus{i}") };
            AddCell(grid, _statuses[i], row, 1);
            _messages[i] = new TextBlock
            {
                Name = FormattableString.Invariant($"AgentJobMessage{i}"),
                TextWrapping = TextWrapping.Wrap,
                IsVisible = false,
                Opacity = 0.8
            };
            AddCell(grid, _messages[i], row + 1, 0);
            Grid.SetColumnSpan(_messages[i], 2);
            SetStatus(i, AgentJobActionStatus.Pending, null);
        }

        var progress = new ProgressBar { Name = "AgentJobProgress", IsIndeterminate = true };
        progress.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "WizardProgress"));
        var close = new Button
        {
            Name = "Close",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            IsCancel = true,
            IsDefault = true
        };
        close.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentJobProgressClose"));
        close.Click += (_, _) => Close();

        var tracking = new CancellationTokenSource();
        Closed += (_, _) => tracking.Cancel();
        Opened += async (_, _) =>
        {
            try
            {
                // The workflow reports from pool threads; rows are updated on the UI thread in order.
                await run((index, status, message) => Dispatcher.UIThread.Post(() => SetStatus(index, status, message)),
                    tracking.Token);
            }
            catch (OperationCanceledException) when (tracking.IsCancellationRequested)
            {
            }
            catch (Exception) when (!tracking.IsCancellationRequested)
            {
                // The failing row already shows the error; the dialog stays open so it can be read.
            }
            finally
            {
                // Runs after the status updates already posted by the workflow.
                Dispatcher.UIThread.Post(() =>
                {
                    progress.IsIndeterminate = false;
                    progress.Value = progress.Maximum;
                    IsComplete = true;
                    Completed?.Invoke(this, EventArgs.Empty);
                });
            }
        };

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children = { grid, progress, close }
        };
    }

    /// <summary>Raised after the run finishes, fails or is canceled.</summary>
    public event EventHandler? Completed;

    public bool IsComplete { get; private set; }

    public AgentJobActionStatus GetStatus(int index) => (AgentJobActionStatus)_statuses[index].Tag!;

    private void SetStatus(int index, AgentJobActionStatus status, string? message)
    {
        if (index < 0 || index >= _statuses.Length)
            return;
        _statuses[index].Tag = status;
        _statuses[index].Text = _language[status switch
        {
            AgentJobActionStatus.InProgress => "WizardInProgress",
            AgentJobActionStatus.Success => "WizardSuccess",
            AgentJobActionStatus.Error => "WizardError",
            AgentJobActionStatus.Stopped => "AgentJobStatusStopped",
            _ => "AgentJobStatusPending"
        }];
        _messages[index].Text = message ?? string.Empty;
        _messages[index].IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    private static Control AddCell(Grid grid, Control control, int row, int column)
    {
        control.Margin = new Thickness(0, 4, 12, 4);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
        return control;
    }
}
