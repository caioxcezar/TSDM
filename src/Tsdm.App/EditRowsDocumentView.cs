using System.Data.Common;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>The read-only browsing stage of the Edit Top Rows document (OE-007).</summary>
internal sealed class EditRowsDocumentView : DockPanel
{
    private static readonly AppPaths Paths = AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    private readonly Localizer _language;
    private readonly SettingsStore _settings;
    private readonly DispatcherTimer _refresh = new() { Interval = QueryDocument.GridRefreshInterval };
    private readonly StackPanel _navigation = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        Margin = new Thickness(6, 4)
    };
    private readonly TextBox _position = new() { Name = "EditRowsPosition", Width = 62 };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new()
    {
        Name = "EditRowsStatus",
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly Button _first;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _last;
    private readonly Button _stop;
    private CancellationTokenSource? _loading;
    private Task? _stopRequest;
    private LoadedRows? _loaded;
    private bool _closed;
    private int _rowCount;
    private string? _statusKey;
    private string? _error;

    public EditRowsDocumentView(Localizer language, SettingsStore settings)
    {
        _language = language;
        _settings = settings;
        _first = AddButton("EditRowsFirst", "M1 1 H3 V11 H1 Z M11 1 L4 6 L11 11 Z", () => MoveTo(0));
        _previous = AddButton("EditRowsPrevious", "M10 1 L3 6 L10 11 Z", () => MoveTo(CurrentRow - 1));
        _position.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditRowsPosition"));
        _position.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            if (int.TryParse(_position.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int position))
                MoveTo(Math.Clamp(position, 1, Math.Max(1, _rowCount)) - 1);
            else
                UpdatePosition();
            e.Handled = true;
        };
        _position.LostFocus += (_, _) => UpdatePosition();
        _navigation.Children.Add(_position);
        _navigation.Children.Add(_count);
        _next = AddButton("EditRowsNext", "M2 1 L9 6 L2 11 Z", () => MoveTo(CurrentRow + 1));
        _last = AddButton("EditRowsLast", "M1 1 L8 6 L1 11 Z M9 1 H11 V11 H9 Z", () => MoveTo(_rowCount - 1));
        _stop = AddButton("EditRowsStop", "M1 1 H11 V11 H1 Z", Stop);
        _navigation.Children.Add(_status);
        SetDock(_navigation, Avalonia.Controls.Dock.Bottom);
        Children.Add(_navigation);
        _refresh.Tick += (_, _) => RefreshRows();
        _language.PropertyChanged += OnLanguageChanged;
        UpdateNavigation();
    }

    internal ResultGrid? Rows { get; private set; }

    private int CurrentRow => (Rows?.Selection.ActiveCell ?? Rows?.Surface.CurrentCell)?.Row ?? 0;

    internal async Task LoadAsync(IServerSession server, string database, string sql)
    {
        using var loading = new CancellationTokenSource();
        _loading = loading;
        SetStatus("EditRowsLoading");
        UpdateNavigation();
        _refresh.Start();

        string? diagnostic = null;
        var options = QueryGridResultOptions.FromDefaults(_settings);
        var binaryText = _language["EditRowsBinary"];
        int timeout = _settings.Get(SettingsStore.QueryExecutionTimeoutSeconds);
        try
        {
            var result = await Task.Run(async () =>
            {
                await using var session = await server.OpenQuerySessionAsync(database, loading.Token).ConfigureAwait(false);
                session.CommandTimeoutSeconds = timeout;
                return await session.ExecuteAsync(sql, Receive, loading.Token).ConfigureAwait(false);
            });
            if (!loading.IsCancellationRequested && result.Outcome != BatchOutcome.Succeeded)
                SetStatus("EditRowsLoadFailed", diagnostic);
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is DbException or IOException or UnauthorizedAccessException
            or InvalidOperationException or CertificateValidationException or EntraSignInException
            or KerberosAuthenticationException or NotSupportedException)
        {
            if (!loading.IsCancellationRequested)
                SetStatus("EditRowsLoadFailed", error.Message);
        }
        finally
        {
            if (_stopRequest != null)
                await _stopRequest;
            _loading = null;
            _refresh.Stop();
            if (_closed)
            {
                if (Rows is { } grid)
                    grid.Dispose();
                else
                    _loaded?.Store.Dispose();
            }
            else
            {
                RefreshRows();
                if (Rows is { } grid)
                {
                    grid.Surface.PlaceholderRow = _rowCount;
                    grid.Store.Append(new string?[grid.Columns.Count]);
                    grid.Refresh();
                }
                if (loading.IsCancellationRequested)
                    SetStatus("EditRowsStopped");
                else if (_statusKey == "EditRowsLoading")
                    SetStatus(null);
                UpdateNavigation();
            }
        }

        void Receive(BatchEvent item)
        {
            if (loading.IsCancellationRequested)
                return;
            switch (item)
            {
                case BatchEvent.Columns { Set: 0 } columns:
                    var store = ResultRowStore.Create(Paths, columns.Items.Count);
                    Volatile.Write(ref _loaded, new LoadedRows(columns.Items, store));
                    break;
                case BatchEvent.Row { Set: 0 } row when _loaded is { } rows:
                    var cells = options.ApplyRowLimits(row.Cells, rows.Types);
                    if (rows.BinaryColumns.Length > 0)
                    {
                        var display = cells.ToArray();
                        foreach (int column in rows.BinaryColumns)
                        {
                            if (display[column] != null)
                                display[column] = binaryText;
                        }
                        cells = display;
                    }
                    rows.Store.Append(cells);
                    break;
                case BatchEvent.Diagnostic { Severity: >= 11 } error:
                    diagnostic ??= error.Text;
                    break;
            }
        }
    }

    internal void Close()
    {
        if (_closed)
            return;
        _closed = true;
        _language.PropertyChanged -= OnLanguageChanged;
        _refresh.Stop();
        // The reader can still be writing to the store during cancellation.
        if (_loading != null)
            Stop();
        else
            Rows?.Dispose();
    }

    private void Stop()
    {
        if (_loading is { } loading)
            _stopRequest ??= loading.CancelAsync();
        UpdateNavigation();
    }

    private void RefreshRows()
    {
        if (_closed || Volatile.Read(ref _loaded) is not { } rows)
            return;
        if (Rows == null)
        {
            Rows = new ResultGrid(_language, rows.Columns, rows.Store, settings: _settings, editRows: true);
            Rows.SelectionChanged += (_, _) => UpdateNavigation();
            Children.Add(Rows);
        }
        // Use the same count for the grid and strip even if another row arrives during refresh.
        Rows.Refresh();
        _rowCount = Rows.RowCount;
        UpdateNavigation();
    }

    private void MoveTo(int row)
    {
        if (_rowCount == 0 || Rows is not { } grid)
            return;
        grid.Surface.MoveCurrentCell(Math.Clamp(row, 0, _rowCount - 1), grid.Surface.CurrentCell?.Column ?? 0);
        grid.Surface.Focus();
    }

    private void UpdateNavigation()
    {
        int row = CurrentRow;
        _first.IsEnabled = _previous.IsEnabled = _rowCount > 0 && row > 0;
        _next.IsEnabled = _last.IsEnabled = row < _rowCount - 1;
        _position.IsEnabled = _rowCount > 0;
        if (!_position.IsFocused)
            UpdatePosition();
        _count.Text = _language.Format("EditRowsCount", _rowCount);
        _stop.IsEnabled = !_closed && _loading is { IsCancellationRequested: false };
    }

    private void UpdatePosition() =>
        _position.Text = CurrentRow < _rowCount
            ? (CurrentRow + 1).ToString(CultureInfo.CurrentCulture)
            : string.Empty;

    private Button AddButton(string key, string geometry, Action action)
    {
        var button = new Button
        {
            Name = key,
            Padding = new Thickness(6),
            Content = new PathIcon { Width = 10, Height = 10, Data = Geometry.Parse(geometry) }
        };
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, key));
        button.Click += (_, _) => action();
        _navigation.Children.Add(button);
        return button;
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != "Item[]")
            return;
        UpdateNavigation();
        SetStatus(_statusKey, _error);
    }

    private void SetStatus(string? key, string? error = null)
    {
        _statusKey = key;
        _error = error;
        _status.Text = key switch
        {
            null => string.Empty,
            "EditRowsLoadFailed" when !string.IsNullOrWhiteSpace(error) => _language.Format("EditRowsLoadError", error),
            _ => _language[key]
        };
        ToolTip.SetTip(_status, _status.Text);
    }

    private sealed class LoadedRows(IReadOnlyList<ResultColumn> columns, ResultRowStore store)
    {
        public IReadOnlyList<ResultColumn> Columns { get; } = columns;
        public ResultRowStore Store { get; } = store;
        public string[] Types { get; } = [.. columns.Select(column => column.SqlType)];
        public int[] BinaryColumns { get; } =
            [.. columns.Select((column, index) => (column, index))
                .Where(item => item.column.SqlType is "binary" or "varbinary" or "image" or "rowversion" or "timestamp")
                .Select(item => item.index)];
    }
}
