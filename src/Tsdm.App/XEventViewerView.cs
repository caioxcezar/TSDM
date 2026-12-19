using System.Data.Common;
using System.Security.Authentication;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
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
            Children = { StartButton, PauseButton, StopButton, ClearButton, Status }
        };

        var columns = definition.DefaultColumns.Select(column => new ResultColumn(column, "nvarchar", true)).ToArray();
        Grid = new ResultGrid(language, columns, ResultRowStore.Create(Paths, columns.Length), jsonInTextAsLink: false,
            readRowOverride: ReadRow, rowCountOverride: () => Buffer.Events.Count);
        Grid.Name = "XEventViewerEvents";
        AutomationProperties.SetName(Grid.Surface, language["XEventViewerEventsName"]);

        DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);
        Children.Add(Grid);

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
