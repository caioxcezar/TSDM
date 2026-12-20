using System.Data.Common;
using System.Security.Authentication;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Live XEvent Profiler viewer tab: Start / Pause / Stop Session toolbar and the event grid
/// fed by the ring-buffer poller (P2-014 §4, §5, §9 †, OQ-047).</summary>
internal sealed class XEventViewerView : DockPanel, IDisposable
{
    private static readonly AppPaths Paths = AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    private readonly Localizer _language;
    private readonly IXEventSessionControl _control;
    private readonly DispatcherTimer _timer;
    private readonly CancellationTokenSource _closing = new();
    private long _lastSequence;
    private bool _polling;
    private bool _changingState;
    private bool _disposed;
    private string? _error;

    public XEventViewerView(Localizer language, ObjectExplorerNode serverRoot, IXEventSessionControl control,
        XEventProfilerSessionDefinition definition, XEventEventBuffer? buffer = null)
    {
        _language = language;
        _control = control;
        ServerRoot = serverRoot;
        Definition = definition;
        Buffer = buffer ?? new XEventEventBuffer();

        StartButton = ToolbarButton("XEventViewerStart", "XEventViewerStartName", () => _ = StartAsync());
        PauseButton = ToolbarButton("XEventViewerPause", "XEventViewerPauseName", Pause);
        StopButton = ToolbarButton("XEventViewerStop", "XEventViewerStopName", () => _ = StopSessionAsync());
        ClearButton = ToolbarButton("XEventViewerClear", "XEventViewerClearName", Clear);
        AutoScroll = new CheckBox
        {
            Name = "XEventViewerAutoScroll",
            IsChecked = true,
            Content = language["XEventViewerAutoScroll"],
            Margin = new Avalonia.Thickness(8, 0, 0, 0)
        };
        AutoScroll.IsCheckedChanged += (_, _) =>
        {
            if (AutoScroll.IsChecked == true)
                ScrollToNewest();
        };
        Status = new TextBlock
        {
            Name = "XEventViewerStatus",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(12, 0, 0, 0)
        };

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Avalonia.Thickness(6, 4),
            Children = { StartButton, PauseButton, StopButton, ClearButton, AutoScroll, Status }
        };

        var columns = definition.DefaultColumns.Select(column => new ResultColumn(column, "nvarchar", true)).ToArray();
        Grid = new ResultGrid(language, columns, ResultRowStore.Create(Paths, columns.Length), jsonInTextAsLink: false,
            readRowOverride: ReadRow, rowCountOverride: () => Buffer.Events.Count);
        Grid.Name = "XEventViewerEvents";
        AutomationProperties.SetName(Grid.Surface, language["XEventViewerEventsName"]);

        Grid.SelectionChanged += (_, _) => ShowDetails();

        // P2-014 §4: the lower Details pane lists every field of the selected event as Field / Value rows.
        Details = new ListBox
        {
            Name = "XEventViewerDetails",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<KeyValuePair<string, string>>((field, _) => DetailRow(field.Key, field.Value, FontWeight.Normal))
        };
        AutomationProperties.SetName(Details, language["XEventViewerDetailsName"]);
        var detailsTitle = new TextBlock
        {
            Text = language["XEventViewerDetails"],
            FontWeight = FontWeight.SemiBold,
            Margin = new Avalonia.Thickness(6, 4)
        };
        var detailsHeader = DetailRow(language["XEventViewerDetailsField"], language["XEventViewerDetailsValue"], FontWeight.SemiBold);
        detailsHeader.Margin = new Avalonia.Thickness(4, 0, 0, 0);
        var details = new DockPanel();
        DockPanel.SetDock(detailsTitle, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(detailsHeader, Avalonia.Controls.Dock.Top);
        details.Children.Add(detailsTitle);
        details.Children.Add(detailsHeader);
        details.Children.Add(Details);

        var panes = new Grid { RowDefinitions = new RowDefinitions("3*,Auto,2*") };
        panes.Children.Add(Grid);
        var splitter = new GridSplitter { Height = 4, ResizeDirection = GridResizeDirection.Rows };
        Avalonia.Controls.Grid.SetRow(splitter, 1);
        panes.Children.Add(splitter);
        Avalonia.Controls.Grid.SetRow(details, 2);
        panes.Children.Add(details);

        DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);
        Children.Add(panes);

        // P2-014 §8: F6 switches between the grid and the Details pane.
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.F6 || e.KeyModifiers != KeyModifiers.None)
                return;
            if (Details.IsKeyboardFocusWithin)
                Grid.Surface.Focus();
            else
                Details.Focus();
            e.Handled = true;
        };

        _timer = new DispatcherTimer { Interval = XEventProfiler.PollInterval };
        _timer.Tick += (_, _) => _ = PollAsync();
        UpdateState();
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal XEventProfilerSessionDefinition Definition { get; }
    internal XEventEventBuffer Buffer { get; }
    internal Button StartButton { get; }
    internal Button PauseButton { get; }
    internal Button StopButton { get; }
    internal Button ClearButton { get; }
    internal TextBlock Status { get; }
    internal ResultGrid Grid { get; }
    internal CheckBox AutoScroll { get; }
    internal ListBox Details { get; }

    /// <summary>The event behind the grid's current row, or null.</summary>
    internal XEventRecord? SelectedEvent =>
        Grid.Surface.CurrentCell is { } cell && cell.Row >= 0 && cell.Row < Buffer.Events.Count ? Buffer.Events[cell.Row] : null;

    /// <summary>Every field of <paramref name="record"/> as the Details pane lists them: name, timestamp, then the
    /// event's fields and actions in their order.</summary>
    internal static IReadOnlyList<KeyValuePair<string, string>> DetailFields(XEventRecord record) =>
    [
        new(XEventProfiler.NameColumn, record.Name),
        new(XEventProfiler.TimestampColumn, record.GetValue(XEventProfiler.TimestampColumn)),
        .. record.Fields
    ];

    /// <summary>True while the data feed is polling the session.</summary>
    internal bool IsFeeding => _timer.IsEnabled;

    /// <summary>False once Stop Session stopped the server session or the poll found it stopped.</summary>
    internal bool IsSessionRunning { get; private set; } = true;

    /// <summary>Raised after the viewer started or stopped the server session.</summary>
    internal event EventHandler? SessionStateChanged;

    /// <summary>Begins feeding events of a session the caller has just launched.</summary>
    internal void BeginFeed()
    {
        IsSessionRunning = true;
        _timer.Start();
        UpdateState();
        _ = PollAsync();
    }

    /// <summary>Start (▶): resumes the feed, restarting the session first if it was stopped (P2-014 §5;
    /// option "Toolbar commands stop and restart the session", on).</summary>
    internal async Task StartAsync()
    {
        if (_disposed || _changingState)
            return;
        if (!IsSessionRunning)
        {
            if (!await ChangeSessionStateAsync(start: true))
                return;
        }
        BeginFeed();
    }

    /// <summary>Pause (⏸): freezes the grid while the session keeps running (P2-014 §5).</summary>
    internal void Pause()
    {
        _timer.Stop();
        UpdateState();
    }

    /// <summary>Stop (■): stops the event session on the server (P2-014 §5).</summary>
    internal async Task StopSessionAsync()
    {
        if (_disposed || _changingState || !IsSessionRunning)
            return;
        _timer.Stop();
        await ChangeSessionStateAsync(start: false);
        UpdateState();
    }

    /// <summary>Clear: empties the grid; the session is unaffected (P2-014 §5).</summary>
    internal void Clear()
    {
        Buffer.Clear();
        Grid.Refresh();
        ShowDetails();
        UpdateState();
    }

    /// <summary>Reads the new events once; the timer calls this every <see cref="XEventProfiler.PollInterval"/>.</summary>
    internal async Task PollAsync()
    {
        if (_disposed || _polling || !_timer.IsEnabled)
            return;
        _polling = true;
        try
        {
            var result = await _control.PollEventsAsync(Definition.SessionName, _lastSequence, _closing.Token);
            if (_disposed || !_timer.IsEnabled)
                return;
            _error = null;
            _lastSequence = result.LastSequence;
            if (!result.IsRunning)
            {
                IsSessionRunning = false;
                _timer.Stop();
            }
            else if (result.Events.Count > 0)
            {
                Buffer.Append(result.Events);
                Grid.Refresh();
                if (AutoScroll.IsChecked == true)
                    ScrollToNewest();
                ShowDetails();
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception error) when (IsSessionError(error))
        {
            _error = error.Message;
        }
        finally
        {
            _polling = false;
            if (!_disposed)
                UpdateState();
        }
    }

    /// <summary>Stops feeding when the tab closes; returns true when the session should be stopped too.</summary>
    internal bool Close()
    {
        if (_disposed)
            return false;
        var wasRunning = IsSessionRunning;
        Dispose();
        return wasRunning;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _timer.Stop();
        _closing.Cancel();
        _closing.Dispose();
        Grid.Dispose();
        Grid.Store.Dispose();
    }

    private async Task<bool> ChangeSessionStateAsync(bool start)
    {
        _changingState = true;
        UpdateState();
        try
        {
            await _control.SetSessionStateAsync(Definition.SessionName, start, _closing.Token);
            _error = null;
            IsSessionRunning = start;
            if (start)
                _lastSequence = 0;
            SessionStateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception error) when (IsSessionError(error))
        {
            _error = error.Message;
            return false;
        }
        finally
        {
            _changingState = false;
            if (!_disposed)
                UpdateState();
        }
    }

    /// <summary>Auto Scroll: keeps the newest (bottom) row visible (P2-014 §5).</summary>
    private void ScrollToNewest()
    {
        if (Buffer.Events.Count > 0)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Grid.Surface.FirstRow = Grid.Surface.MaxFirstRow,
                Avalonia.Threading.DispatcherPriority.Background);
    }

    private void ShowDetails()
    {
        var fields = SelectedEvent is { } record ? DetailFields(record) : [];
        if (Details.ItemsSource is IReadOnlyList<KeyValuePair<string, string>> shown && shown.SequenceEqual(fields))
            return;
        Details.ItemsSource = fields;
    }

    private static Grid DetailRow(string field, string value, FontWeight weight)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*") };
        var name = new TextBlock { Text = field, FontWeight = weight, Margin = new Avalonia.Thickness(4, 1), TextTrimming = TextTrimming.CharacterEllipsis };
        var text = new SelectableTextBlock { Text = value, FontWeight = weight, Margin = new Avalonia.Thickness(4, 1), TextWrapping = TextWrapping.Wrap };
        Avalonia.Controls.Grid.SetColumn(text, 1);
        row.Children.Add(name);
        row.Children.Add(text);
        return row;
    }

    private IReadOnlyList<string?> ReadRow(int row)
    {
        var record = Buffer.Events[row];
        return [.. Definition.DefaultColumns.Select(record.GetValue)];
    }

    private void UpdateState()
    {
        if (_disposed)
            return;
        StartButton.IsEnabled = !_changingState && !_timer.IsEnabled;
        PauseButton.IsEnabled = !_changingState && _timer.IsEnabled;
        StopButton.IsEnabled = !_changingState && IsSessionRunning;
        var count = Buffer.Events.Count;
        var state = _error != null ? _language.Format("XEventViewerStatusError", _error)
            : !IsSessionRunning ? _language.Format("XEventViewerStatusStopped", count)
            : _timer.IsEnabled ? _language.Format("XEventViewerStatusRunning", count)
            : _language.Format("XEventViewerStatusPaused", count);
        Status.Text = Buffer.Dropped > 0
            ? state + " " + _language.Format("XEventViewerStatusDropped", Buffer.Dropped)
            : state;
    }

    private Button ToolbarButton(string labelKey, string nameKey, Action click)
    {
        var button = new Button { Name = labelKey, Content = _language[labelKey] };
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, nameKey));
        button.Click += (_, _) => click();
        return button;
    }

    internal static bool IsSessionError(Exception error) =>
        error is DbException or InvalidOperationException or NotSupportedException or IOException
            or AuthenticationException or CertificateValidationException or EntraSignInException
            or KerberosAuthenticationException;
}
