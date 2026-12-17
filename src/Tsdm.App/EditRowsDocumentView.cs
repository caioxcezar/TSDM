using System.Data.Common;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>The Edit Top Rows document view with inline cell editing, row commit, NULL entry, and conflict handling (OE-007).</summary>
internal sealed class EditRowsDocumentView : DockPanel
{
    private static readonly AppPaths Paths = AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    private readonly Localizer _language;
    private readonly SettingsStore _settings;
    private readonly Lock _stateSync = new();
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
    private readonly Button _newRow;
    private readonly Button _stop;

    private readonly record struct InlineCellOrigin(GridCell Cell, bool WasModified, bool WasNull, string? DisplayText);

    private IServerSession? _server;
    private string? _database;
    private string? _schema;
    private string? _table;
    private string? _fallbackSql;
    private IEditRowsSession? _session;
    private EditRowsState? _state;
    private CancellationTokenSource? _loading;
    private Task? _stopRequest;
    private LoadedRows? _loaded;
    private TextBox? _cellEditor;
    private GridCell? _editingCell;
    private InlineCellOrigin? _inlineEditOrigin;
    private bool _editorDirty;
    private bool _suppressEditorTextChanged;
    private bool _closingEditor;
    private bool _isCommitting;
    private bool _isPopupOpen;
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
        _newRow = AddButton("EditRowsNewRow", "M1 1 L7 6 L1 11 Z M9 3 H10 V5 H12 V6 H10 V8 H9 V6 H7 V5 H9 Z",
            () =>
            {
                if (Rows?.Surface.PlaceholderRow is int row && Rows.Surface.CanEditPlaceholder && _state is { } state)
                    MoveTo(row, Enumerable.Range(0, state.Metadata.Columns.Count).FirstOrDefault(column => !state.IsCellReadOnly(row, column)));
            });
        _stop = AddButton("EditRowsStop", "M1 1 H11 V11 H1 Z", Stop);
        _navigation.Children.Add(_status);
        SetDock(_navigation, Avalonia.Controls.Dock.Bottom);
        Children.Add(_navigation);
        _refresh.Tick += (_, _) => RefreshRows();
        _language.PropertyChanged += OnLanguageChanged;
        UpdateNavigation();
    }

    internal event EventHandler? ModifiedChanged;

    internal ResultGrid? Rows { get; private set; }

    internal EditRowsState? EditState => _state;

    internal TextBox? ActiveCellEditor => _editingCell.HasValue ? _cellEditor : null;

    internal bool HasPendingRowEdit => _state?.HasPendingRowEdit == true;

    internal bool IsCommitting => _isCommitting;

    private int CurrentRow => (Rows?.Selection.ActiveCell ?? Rows?.Surface.CurrentCell)?.Row ?? 0;

    internal Task LoadAsync(IServerSession server, string database, string sql) =>
        LoadAsync(server, database, schema: null, table: null, sql);

    internal async Task LoadAsync(IServerSession server, string database, string? schema, string? table, string sql)
    {
        _server = server;
        _database = database;
        _schema = schema;
        _table = table;
        _fallbackSql = sql;

        CloseInlineEditor(commitToState: false);
        await DisposeSessionAsync();
        ResetGridForReload();

        using var loading = new CancellationTokenSource();
        _loading = loading;
        SetStatus("EditRowsLoading");
        UpdateNavigation();
        _refresh.Start();

        string? diagnostic = null;
        var options = QueryGridResultOptions.FromDefaults(_settings);
        var binaryText = _language["EditRowsBinary"];
        var unableToReadText = _language["EditRowsUnableToRead"];
        int timeout = _settings.Get(SettingsStore.QueryExecutionTimeoutSeconds);
        int rowLimit = _settings.Get(SettingsStore.ObjectExplorerEditTopRows);

        try
        {
            IEditRowsSession? editSession = null;
            if (!string.IsNullOrWhiteSpace(schema) && !string.IsNullOrWhiteSpace(table))
                editSession = await server.OpenEditRowsSessionAsync(database, schema, table, loading.Token);

            if (editSession != null)
            {
                _session = editSession;
                editSession.CommandTimeoutSeconds = timeout;
                await Task.Run(async () =>
                {
                    var metadata = await editSession.LoadMetadataAsync(loading.Token).ConfigureAwait(false);
                    var resultColumns = metadata.Columns
                        .Select(c => new ResultColumn(c.Name, c.SqlType, c.IsNullable))
                        .ToArray();
                    var store = ResultRowStore.Create(Paths, metadata.Columns.Count);
                    EditRowsState state;
                    try
                    {
                        state = new EditRowsState(metadata, Paths, store);
                    }
                    catch
                    {
                        store.Dispose();
                        throw;
                    }
                    lock (_stateSync)
                        _state = state;
                    Volatile.Write(ref _loaded, new LoadedRows(resultColumns, store, state));

                    await editSession.LoadRowsAsync(metadata, rowLimit, snapshot =>
                    {
                        if (loading.IsCancellationRequested)
                            return;
                        var localized = LocalizeSnapshot(metadata, snapshot, binaryText, unableToReadText);
                        lock (_stateSync)
                            state.AppendRow(localized);
                    }, loading.Token).ConfigureAwait(false);
                });
            }
            else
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
            {
                await _stopRequest;
                _stopRequest = null;
            }
            _loading = null;
            _refresh.Stop();
            if (_closed)
            {
                await DisposeSessionAsync();
                if (Rows is { } grid)
                    grid.Dispose();
                else
                    _loaded?.Store.Dispose();
                _state?.Dispose();
            }
            else
            {
                RefreshRows(showPlaceholder: true);
                if (loading.IsCancellationRequested)
                    SetStatus("EditRowsStopped");
                else if (_statusKey == "EditRowsLoading")
                    SetStatus(null);
                UpdateNavigation();
                SyncModified();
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
                    Volatile.Write(ref _loaded, new LoadedRows(columns.Items, store, state: null));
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

    internal bool PrepareToClose()
    {
        CommitInlineEditorToState();
        return HasPendingRowEdit;
    }

    internal async Task<bool> ConfirmCloseAsync()
    {
        if (!PrepareToClose())
            return true;

        var choice = await ShowSavePromptAsync();
        return choice switch
        {
            SaveChangesChoice.Save => await CommitPendingEditAsync(),
            SaveChangesChoice.Discard => DiscardAndReturnTrue(),
            _ => false
        };

        bool DiscardAndReturnTrue()
        {
            _state?.DiscardPendingRowEdit();
            _editorDirty = false;
            SyncModified();
            Rows?.Surface.InvalidateVisual();
            return true;
        }
    }

    internal async Task<bool> CommitPendingEditAsync()
    {
        CommitInlineEditorToState();
        if (_isCommitting)
            return false;
        if (_state == null || _session == null || !_state.HasPendingRowEdit)
            return true;

        int rowIndex = _state.EditingRowIndex!.Value;
        _isCommitting = true;
        bool reloadAfterCommit = false;
        try
        {
            if (!_state.TryBuildPendingUpdates(out var updates, out var validationError))
            {
                Rows?.Surface.InvalidateVisual();
                await ShowErrorAsync(_language["EditRowsCommitErrorHeading"], [], validationError);
                FocusRowCell(rowIndex, Rows?.Surface.CurrentCell?.Column ?? 0);
                return false;
            }

            bool overwrite = false;
            var binaryText = _language["EditRowsBinary"];
            var unableToReadText = _language["EditRowsUnableToRead"];

            while (true)
            {
                EditRowCommitResult result;
                try
                {
                    result = rowIndex == _state.RowCount
                        ? await _session.InsertRowAsync(_state.Metadata, updates)
                        : await _session.UpdateRowAsync(_state.Metadata, _state.GetRow(rowIndex), updates, overwrite);
                }
                catch (Exception ex) when (ex is DbException or IOException or InvalidOperationException)
                {
                    result = EditRowCommitResult.ServerError(ex.Message, OperationErrors.Capture(ex));
                }

                switch (result.Outcome)
                {
                    case EditRowCommitOutcome.Committed:
                        reloadAfterCommit = result.RefreshedRow is not { } committedRow || !TryApplySnapshot(committedRow, out _);
                        if (reloadAfterCommit)
                        {
                            // The transaction already committed. Rebuild the grid if an in-place refresh is unsafe.
                            lock (_stateSync)
                                _state.DiscardPendingRowEdit();
                        }
                        _editorDirty = false;
                        RefreshRows(showPlaceholder: true);
                        SetStatus("EditRowsRowCommitted");
                        SyncModified();
                        Rows?.Surface.InvalidateVisual();
                        return true;

                    case EditRowCommitOutcome.MultipleRowsMatched:
                        _state.MarkCommitError();
                        Rows?.Surface.InvalidateVisual();
                        await ShowErrorAsync(
                            _language["EditRowsCommitErrorHeading"],
                            [],
                            _language["EditRowsMultipleRowsError"]);
                        FocusRowCell(rowIndex, Rows?.Surface.CurrentCell?.Column ?? 0);
                        return false;

                    case EditRowCommitOutcome.ValidationError:
                    case EditRowCommitOutcome.ServerError:
                        _state.MarkCommitError();
                        Rows?.Surface.InvalidateVisual();
                        await ShowErrorAsync(
                            _language["EditRowsCommitErrorHeading"],
                            result.Errors ?? [],
                            result.ErrorMessage);
                        FocusRowCell(rowIndex, Rows?.Surface.CurrentCell?.Column ?? 0);
                        return false;

                    case EditRowCommitOutcome.ConcurrencyConflict:
                        var choice = await ShowConflictDialogAsync(
                            canOverwrite: !result.RowDeletedOnServer && _state.Metadata.HasKey,
                            canRefresh: result.RefreshedRow != null || result.RowDeletedOnServer,
                            rowDeleted: result.RowDeletedOnServer);
                        if (choice == EditRowConflictChoice.Overwrite && !result.RowDeletedOnServer && _state.Metadata.HasKey)
                        {
                            overwrite = true;
                            continue;
                        }
                        if (choice == EditRowConflictChoice.Refresh)
                        {
                            if (result.RefreshedRow is { } serverRow)
                            {
                                if (!TryApplySnapshot(serverRow, out var refreshError))
                                {
                                    await ShowErrorAsync(_language["EditRowsLoadFailed"], [], refreshError);
                                    FocusRowCell(rowIndex, Rows?.Surface.CurrentCell?.Column ?? 0);
                                    return false;
                                }
                                _editorDirty = false;
                                SetStatus(null);
                                SyncModified();
                                Rows?.Surface.InvalidateVisual();
                                return true;
                            }
                            if (result.RowDeletedOnServer)
                            {
                                lock (_stateSync)
                                    _state.RemoveRow(rowIndex);
                                _editorDirty = false;
                                SetStatus(null);
                                Rows?.Refresh(showPlaceholder: true);
                                _rowCount = Rows?.RowCount ?? _state.RowCount;
                                UpdateNavigation();
                                SyncModified();
                                Rows?.Surface.InvalidateVisual();
                                return true;
                            }
                        }
                        // Keep Editing: leave pending edits intact and remain on the row.
                        Rows?.Surface.InvalidateVisual();
                        FocusRowCell(rowIndex, Rows?.Surface.CurrentCell?.Column ?? 0);
                        return false;

                    default:
                        return false;
                }
            }

            bool TryApplySnapshot(EditRowSnapshot snapshot, out string? error)
            {
                try
                {
                    var localized = LocalizeSnapshot(_state.Metadata, snapshot, binaryText, unableToReadText);
                    lock (_stateSync)
                        _state.ApplyCommittedRow(rowIndex, localized);
                    error = null;
                    return true;
                }
                catch (IOException ex)
                {
                    error = ex.Message;
                    return false;
                }
            }
        }
        finally
        {
            _isCommitting = false;
            UpdateNavigation();
            SyncModified();
            if (reloadAfterCommit && !_closed && _server != null && _database != null && _fallbackSql != null)
            {
                await LoadAsync(_server, _database, _schema, _table, _fallbackSql);
                if (!_closed)
                {
                    if (_statusKey == null)
                        SetStatus("EditRowsRowCommitted");
                    Rows?.Surface.Focus();
                }
            }
        }
    }

    internal async Task ReloadAsync()
    {
        if (_closed || _server == null || _database == null || _fallbackSql == null || _loading != null || _isCommitting || _isPopupOpen)
            return;
        CommitInlineEditorToState();
        if (HasPendingRowEdit && !await ConfirmDiscardForReloadAsync())
        {
            Rows?.Surface.Focus();
            return;
        }
        if (_closed)
            return;
        await LoadAsync(_server, _database, _schema, _table, _fallbackSql);
        if (!_closed)
            Rows?.Surface.Focus();
    }

    internal void Close()
    {
        if (_closed)
            return;
        _closed = true;
        CloseInlineEditor(commitToState: false);
        _language.PropertyChanged -= OnLanguageChanged;
        _refresh.Stop();
        // The reader can still be writing to the store during cancellation.
        if (_loading != null)
        {
            Stop();
        }
        else
        {
            if (Rows is { } grid)
                grid.Dispose();
            else
                _loaded?.Store.Dispose();
            _state?.Dispose();
            _ = DisposeSessionAsync();
        }
    }

    private void Stop()
    {
        if (_loading is { } loading)
            _stopRequest ??= loading.CancelAsync();
        UpdateNavigation();
    }

    private void ResetGridForReload()
    {
        DetachInlineEditor();
        if (Rows is { } existing)
        {
            Children.Remove(existing);
            existing.Dispose();
            Rows = null;
        }
        else
        {
            _loaded?.Store.Dispose();
        }
        _loaded = null;
        lock (_stateSync)
        {
            _state?.Dispose();
            _state = null;
        }
        _rowCount = 0;
        _editorDirty = false;
        _inlineEditOrigin = null;
        SyncModified();
    }

    private void DetachInlineEditor()
    {
        if (_cellEditor?.Parent is Panel parent)
            parent.Children.Remove(_cellEditor);
    }

    private async Task DisposeSessionAsync()
    {
        var session = Interlocked.Exchange(ref _session, null);
        if (session != null)
        {
            try
            {
                await session.DisposeAsync();
            }
            catch (Exception ex) when (ex is DbException or IOException or ObjectDisposedException)
            {
            }
        }
    }

    private void RefreshRows(bool showPlaceholder = false)
    {
        if (_closed || Volatile.Read(ref _loaded) is not { } rows)
            return;
        if (Rows == null)
        {
            Func<int, IReadOnlyList<string?>>? readOverride = rows.State is { } state
                ? rowIndex => ReadStateDisplayRow(state, rowIndex)
                : null;
            Func<int>? rowCountOverride = rows.State is { } countState
                ? () => ReadStateRowCount(countState)
                : null;
            Rows = new ResultGrid(_language, rows.Columns, rows.Store, settings: _settings, editRows: true,
                readRowOverride: readOverride, rowCountOverride: rowCountOverride);
            Rows.SelectionChanged += (_, _) =>
            {
                UpdateNavigation();
                Rows.Surface.InvalidateVisual();
            };
            WireEditGridEvents(Rows);
            Children.Add(Rows);
        }
        Rows.Surface.CanEditPlaceholder = rows.State?.CanInsert == true;
        // Use the same count for the grid and strip even if another row arrives during refresh.
        Rows.Refresh(showPlaceholder);
        _rowCount = Rows.RowCount;
        UpdateNavigation();
    }

    private IReadOnlyList<string?> ReadStateDisplayRow(EditRowsState state, int rowIndex)
    {
        lock (_stateSync)
            return state.GetDisplayRow(rowIndex);
    }

    private int ReadStateRowCount(EditRowsState state)
    {
        lock (_stateSync)
            return state.RowCount;
    }

    private void WireEditGridEvents(ResultGrid grid)
    {
        grid.Surface.IsCellReadOnly = (row, col) => _state?.IsCellReadOnly(row, col) ?? false;
        grid.Surface.GetRowHeaderState = row => _state != null
            ? _state.GetRowHeaderState(row, (grid.Selection.ActiveCell ?? grid.Surface.CurrentCell)?.Row, grid.Surface.PlaceholderRow)
            : row == grid.Surface.PlaceholderRow
                ? EditRowHeaderState.Placeholder
                : row == (grid.Selection.ActiveCell ?? grid.Surface.CurrentCell)?.Row
                    ? EditRowHeaderState.Current
                    : EditRowHeaderState.None;
        grid.Surface.InterceptRowChange = InterceptRowChange;
        grid.Surface.EditCellRequested += (_, cell) => BeginCellEdit(cell);
        grid.Surface.TextInputEditRequested += (_, args) => BeginCellEdit(args.Cell, args.Text);
        grid.Surface.CancelEditRequested += (_, cell) => CancelEdit(cell);
        grid.Surface.SetNullRequested += (_, cell) => SetCellNull(cell);
        grid.Surface.TabNavigationRequested += (_, args) => HandleTabNavigation(args.Cell, args.Backward);
        grid.Surface.CommitRowKeyRequested += (_, cell) => HandleEnterCommit(cell);
        grid.Surface.ReloadRequested += (_, _) => _ = ReloadAsync();
        grid.Surface.PasteRequested += (_, _) => _ = PasteAsync();
        grid.Surface.DeleteRowsRequested += (_, _) => _ = DeleteRowsAsync();
        grid.Surface.OffsetsChanged += (_, _) => PositionInlineEditor();
        grid.Surface.SizeChanged += (_, _) => PositionInlineEditor();
        grid.RegisterEditRowsActions(
            onReload: () => _ = ReloadAsync(),
            onSetNull: () =>
            {
                if (grid.Surface.CurrentCell is { } current)
                    SetCellNull(current);
            },
            canSetNull: () =>
                _state != null && _loading == null && !_isCommitting &&
                grid.Surface.CurrentCell is { } current &&
                _state.CanSetCellNull(current.Row, current.Column),
            onPaste: () => _ = PasteAsync(),
            canPaste: () => CanPaste(grid),
            onDelete: () => _ = DeleteRowsAsync(),
            canDelete: () => CanMutate && grid.Selection.SelectedWholeRows().Any());
    }

    private bool CanMutate => !_closed && _state != null && _session != null &&
        _loading == null && !_isCommitting && !_isPopupOpen;

    private bool CanPaste(ResultGrid grid) =>
        CanMutate && grid.Surface.CurrentCell is { } cell &&
        (grid.Selection.IsWholeRowSelected(cell.Row) || _state?.IsCellReadOnly(cell.Row, cell.Column) == false);

    private async Task DeleteRowsAsync()
    {
        if (!CanMutate || Rows is not { } grid || _state is not { } state ||
            _session is not { } session || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        int rowCount = state.RowCount;
        int[] selected = [.. grid.Selection.SelectedWholeRows()];
        if (selected.Length == 0)
            return;
        if (HasPendingRowEdit && !await CommitPendingEditAsync())
            return;
        if (!CanMutate || !ReferenceEquals(state, _state) || state.RowCount != rowCount ||
            !selected.SequenceEqual(grid.Selection.SelectedWholeRows()))
            return;

        _isCommitting = true;
        bool reload = false;
        try
        {
            if (!await new EditRowsDeleteDialog(_language, selected.Length).ShowDialog<bool>(owner))
                return;

            var snapshots = selected.Select(state.GetRow).ToArray();
            var overwrite = new HashSet<int>();
            while (true)
            {
                EditRowsDeleteResult deletion;
                try
                {
                    deletion = await session.DeleteRowsAsync(state.Metadata, snapshots, overwriteRowIndices: overwrite);
                }
                catch (Exception ex) when (ex is DbException or IOException or InvalidOperationException)
                {
                    deletion = new(EditRowCommitResult.ServerError(ex.Message, OperationErrors.Capture(ex)));
                }
                if (deletion.Result.Outcome == EditRowCommitOutcome.Committed)
                    break;

                if (deletion.Result.Outcome == EditRowCommitOutcome.ConcurrencyConflict &&
                    deletion.FailedRowIndex is int conflictingIndex)
                {
                    int row = selected[conflictingIndex];
                    var choice = await ShowMutationConflictAsync(state.Metadata, deletion.Result, row + 1);
                    if (choice == EditRowConflictChoice.Overwrite)
                    {
                        overwrite.Add(conflictingIndex);
                        continue;
                    }
                    if (choice == EditRowConflictChoice.Refresh)
                    {
                        reload = !TryApplyMutationSnapshot(state, row, deletion.Result.RefreshedRow);
                        if (!reload)
                            grid.Surface.InvalidateVisual();
                    }
                    return;
                }

                string error = MutationError(deletion.Result);
                if (deletion.FailedRowIndex is int failure)
                    error = _language.Format("EditRowsRowFailure", selected[failure] + 1, error);
                await ShowErrorAsync(_language["EditRowsDeleteFailed"], [], error);
                return;
            }

            lock (_stateSync)
            {
                foreach (int row in selected.Reverse())
                    state.RemoveRow(row);
            }
            RefreshRows(showPlaceholder: true);
            FocusRowCell(Math.Min(selected[0], Math.Max(0, state.RowCount - 1)), 0);
        }
        finally
        {
            _isCommitting = false;
            UpdateNavigation();
            if (reload)
                await ReloadAsync();
            else
                Rows?.Surface.Focus();
        }
    }

    private async Task PasteAsync()
    {
        if (Rows is not { } grid || !CanPaste(grid) || grid.Surface.CurrentCell is not { } cell ||
            _state is not { } previousState ||
            TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;

        bool wholeRow = grid.Selection.IsWholeRowSelected(cell.Row);
        bool insert = cell.Row == grid.Surface.PlaceholderRow;
        int[] selected = wholeRow && !insert ? [.. grid.Selection.SelectedWholeRows()] : [];
        int previousRowCount = previousState.RowCount;
        if (HasPendingRowEdit && !await CommitPendingEditAsync())
            return;
        if (!CanMutate || Rows is not { } currentGrid || _state is not { } state || _session is not { } session)
            return;

        _isCommitting = true;
        bool reload = false;
        try
        {
            // The placeholder is a logical destination and can be rebound after draft readback reloads the grid.
            // Existing selections are positional and cannot be reused after an unordered reload.
            if (insert ? currentGrid.Surface.PlaceholderRow == null || !currentGrid.Surface.CanEditPlaceholder :
                !ReferenceEquals(previousState, state) || state.RowCount != previousRowCount)
            {
                await ShowErrorAsync(_language["EditRowsPasteFailed"], [], _language["EditRowsPasteTargetChanged"]);
                return;
            }

            string? text = await clipboard.TryGetTextAsync();
            if (string.IsNullOrEmpty(text))
                return;

            // A single plain-text cell may start with a literal quote.
            var clipboardRows = !wholeRow && text.AsSpan().IndexOfAny('\t', '\r', '\n') < 0
                ? new IReadOnlyList<string>[] { new[] { text } }
                : EditRowsClipboard.ReadRows(text);
            var failures = new List<string>();
            int inputRow = 0;
            foreach (var fields in clipboardRows)
            {
                inputRow++;
                if (fields == null)
                {
                    failures.Add(_language.Format("EditRowsRowFailure", inputRow, _language["EditRowsPasteMalformed"]));
                    continue;
                }

                int row = state.RowCount;
                if (!insert && selected.Length <= 1)
                    row = cell.Row + inputRow - 1;
                else if (!insert && inputRow <= selected.Length)
                    row = selected[inputRow - 1];
                string? error;
                if (!insert && row >= state.RowCount)
                    error = _language["EditRowsPasteOutsideGrid"];
                else if (state.TryBuildPastedUpdates(row, wholeRow ? 0 : cell.Column, fields, wholeRow,
                    out var values, out error))
                {
                    if (insert || values.Count > 0)
                    {
                        var result = await CommitPastedRowAsync(session, state, row, insert, values);
                        while (!insert && result.Outcome == EditRowCommitOutcome.ConcurrencyConflict)
                        {
                            var choice = await ShowMutationConflictAsync(state.Metadata, result, inputRow, paste: true);
                            if (choice == EditRowConflictChoice.Overwrite)
                            {
                                result = await CommitPastedRowAsync(session, state, row, insert, values, overwrite: true);
                                continue;
                            }
                            if (choice == EditRowConflictChoice.Refresh)
                                reload |= !TryApplyMutationSnapshot(state, row, result.RefreshedRow);
                            break;
                        }
                        if (result.Outcome == EditRowCommitOutcome.Committed)
                            reload |= !TryApplyMutationSnapshot(state, row, result.RefreshedRow);
                        else
                            error = MutationError(result);
                    }
                }

                if (error != null)
                    failures.Add(_language.Format("EditRowsRowFailure", inputRow, error));
            }

            RefreshRows(showPlaceholder: true);
            currentGrid.Surface.InvalidateVisual();
            if (failures.Count > 0)
                await ShowErrorAsync(_language["EditRowsPasteFailed"], [], string.Join(Environment.NewLine, failures));
        }
        finally
        {
            _isCommitting = false;
            UpdateNavigation();
            if (reload)
                await ReloadAsync();
            else
                Rows?.Surface.Focus();
        }
    }

    private static async Task<EditRowCommitResult> CommitPastedRowAsync(
        IEditRowsSession session, EditRowsState state, int row, bool insert, IReadOnlyList<EditRowCellUpdate> values,
        bool overwrite = false)
    {
        try
        {
            return insert
                ? await session.InsertRowAsync(state.Metadata, values)
                : await session.UpdateRowAsync(state.Metadata, state.GetRow(row), values, overwrite);
        }
        catch (Exception ex) when (ex is DbException or IOException or InvalidOperationException)
        {
            return EditRowCommitResult.ServerError(ex.Message, OperationErrors.Capture(ex));
        }
    }

    private bool TryApplyMutationSnapshot(EditRowsState state, int row, EditRowSnapshot? snapshot)
    {
        if (snapshot == null)
            return false;
        try
        {
            var localized = LocalizeSnapshot(state.Metadata, snapshot, _language["EditRowsBinary"],
                _language["EditRowsUnableToRead"]);
            lock (_stateSync)
                state.ApplyCommittedRow(row, localized);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private async Task<EditRowConflictChoice> ShowMutationConflictAsync(
        EditRowsTableMetadata metadata, EditRowCommitResult result, int rowNumber, bool paste = false)
    {
        string message = _language.Format(
            paste ? "EditRowsPasteConflictMessage" : "EditRowsDeleteConflictMessage", rowNumber);
        return await ShowConflictDialogAsync(canOverwrite: metadata.HasKey && result.RefreshedRow != null,
            canRefresh: true, rowDeleted: result.RowDeletedOnServer, message);
    }

    private string MutationError(EditRowCommitResult result) => result.Outcome switch
    {
        EditRowCommitOutcome.MultipleRowsMatched => _language["EditRowsMultipleRowsError"],
        EditRowCommitOutcome.ConcurrencyConflict => _language["EditRowsStaleRow"],
        _ => result.ErrorMessage ?? _language["EditRowsCommitErrorHeading"]
    };

    private bool InterceptRowChange(int targetRow, Action<ResultGridSurface, int> replay)
    {
        if (_isCommitting || _isPopupOpen)
            return true;
        if (_state == null)
            return false;

        CommitInlineEditorToState();
        if (!_state.HasPendingRowEdit || _state.EditingRowIndex == targetRow)
            return false;

        _ = CommitAndReplaySelectionAsync(targetRow, replay);
        return true;
    }

    private async Task CommitAndReplaySelectionAsync(int targetRow, Action<ResultGridSurface, int> replay)
    {
        if (await CommitAndLocateDestinationAsync(targetRow) is not { } destination || Rows is not { } grid)
            return;
        grid.Surface.Focus();
        replay(grid.Surface, destination - targetRow);
    }

    private async Task<int?> CommitAndLocateDestinationAsync(int targetRow)
    {
        var previousGrid = Rows;
        var previousState = _state;
        int? editingRow = previousState?.EditingRowIndex;
        int previousRowCount = _rowCount;
        bool isPlaceholder = previousGrid?.Surface.PlaceholderRow == targetRow;
        var destination = previousState != null && targetRow < previousState.RowCount
            ? previousState.GetRow(targetRow)
            : null;

        if (!await CommitPendingEditAsync() || _closed || Rows is not { } grid || grid.Selection.RowCount == 0)
            return null;
        if (!ReferenceEquals(grid, previousGrid))
            grid.UpdateLayout();
        if (isPlaceholder)
            return grid.Surface.PlaceholderRow;
        if (ReferenceEquals(grid, previousGrid))
            return _rowCount < previousRowCount && editingRow < targetRow ? targetRow - 1 : targetRow;

        // An unordered reload can move a destination or drop it from the TOP window.
        return destination != null && _state != null && previousState != null
            ? _state.FindMatchingRow(previousState.Metadata, destination)
            : null;
    }

    private void BeginCellEdit(GridCell cell, string? initialTypedText = null)
    {
        if (_state == null || _loading != null || _isCommitting || _isPopupOpen || Rows is not { EditorOverlay: { } overlay })
            return;

        if (_state.IsCellReadOnly(cell.Row, cell.Column))
        {
            SetStatus("EditRowsCellReadOnly");
            return;
        }

        if (_editingCell is { } previous && previous != cell)
            CommitInlineEditorToState();

        if (_state.HasPendingRowEdit && _state.EditingRowIndex != cell.Row)
        {
            _ = CommitAndEditAsync(cell, initialTypedText);
            return;
        }

        string? currentText = _state.GetCellDisplayText(cell.Row, cell.Column);
        if (EditRowValueParser.RequiresPopupEditor(currentText) || EditRowValueParser.RequiresPopupEditor(initialTypedText))
        {
            _ = EditCellInPopupAsync(cell, initialTypedText ?? currentText, cellChangedInSession: initialTypedText != null);
            return;
        }

        _cellEditor ??= CreateInlineEditor();
        if (!ReferenceEquals(_cellEditor.Parent, overlay))
        {
            DetachInlineEditor();
            overlay.Children.Add(_cellEditor);
        }

        _inlineEditOrigin = new InlineCellOrigin(
            cell,
            WasModified: _state.IsCellModified(cell.Row, cell.Column),
            WasNull: _state.IsPendingCellNull(cell.Row, cell.Column),
            DisplayText: currentText);
        _editingCell = cell;
        _editorDirty = initialTypedText != null;

        _suppressEditorTextChanged = true;
        try
        {
            _cellEditor.Text = initialTypedText ?? currentText ?? string.Empty;
        }
        finally
        {
            _suppressEditorTextChanged = false;
        }

        overlay.IsVisible = true;
        PositionInlineEditor();
        _cellEditor.Focus();
        if (initialTypedText != null)
        {
            _cellEditor.CaretIndex = _cellEditor.Text?.Length ?? 0;
            ApplyInlineEditorTextToState(cell, _cellEditor.Text ?? string.Empty);
        }
        else
        {
            _cellEditor.SelectAll();
        }
    }

    private async Task CommitAndEditAsync(GridCell cell, string? initialTypedText)
    {
        if (await CommitAndLocateDestinationAsync(cell.Row) is not { } row || Rows is not { } grid)
            return;
        var target = new GridCell(row, cell.Column);
        grid.Surface.ApplyMoveCurrentCell(target.Row, target.Column);
        BeginCellEdit(target, initialTypedText);
    }

    private async Task EditCellInPopupAsync(GridCell cell, string? currentText, bool cellChangedInSession)
    {
        if (_state == null || _isPopupOpen || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        var column = _state.Metadata.Columns[cell.Column];
        var dialog = new EditCellTextDialog(_language, column.Name, currentText, column.IsNullable);
        EditCellTextResult? result;
        _isPopupOpen = true;
        try
        {
            result = await dialog.ShowDialog<EditCellTextResult?>(owner);
        }
        finally
        {
            _isPopupOpen = false;
        }

        if (_closed || _state == null)
            return;

        if (result is { Accepted: true })
        {
            if (result.SetNull)
                SetCellNull(cell);
            else
                ApplyInlineEditorTextToState(cell, result.Text);
            Rows?.Surface.Focus();
            return;
        }

        if (result is { CancelledByEscape: true })
        {
            bool editedPopupText = !string.Equals(result.Text, currentText ?? string.Empty, StringComparison.Ordinal);
            bool cellWasChanged = _state.IsCellModified(cell.Row, cell.Column) || cellChangedInSession || editedPopupText;
            if (!cellWasChanged || _state.IsCellModified(cell.Row, cell.Column))
                CancelEdit(cell);
        }

        Rows?.Surface.Focus();
    }

    private TextBox CreateInlineEditor()
    {
        var editor = new TextBox
        {
            Name = "EditRowsCellEditor",
            Padding = new Thickness(4, 0),
            MinWidth = 0,
            MinHeight = 0,
            AcceptsReturn = true,
            VerticalContentAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1)
        };
        editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "EditRowsCellEditorName"));
        editor.TextChanged += (_, _) =>
        {
            if (_suppressEditorTextChanged || _editingCell is not { } cell)
                return;
            string currentText = editor.Text ?? string.Empty;
            // Avalonia can raise TextChanged after the initial editor text has already been set.
            if (!_editorDirty && string.Equals(currentText, _inlineEditOrigin?.DisplayText ?? string.Empty, StringComparison.Ordinal))
                return;
            if (EditRowValueParser.RequiresPopupEditor(currentText))
            {
                PromoteInlineEditorToPopup(cell, currentText);
                return;
            }
            _editorDirty = true;
            ApplyInlineEditorTextToState(cell, currentText);
        };
        editor.AddHandler(InputElement.KeyDownEvent, OnInlineEditorKeyDown, RoutingStrategies.Tunnel);
        editor.LostFocus += (_, _) =>
        {
            if (!_closingEditor && _editingCell.HasValue)
                CloseInlineEditor(commitToState: true);
        };
        return editor;
    }

    private void PromoteInlineEditorToPopup(GridCell cell, string promotedText)
    {
        var origin = _inlineEditOrigin;
        CloseInlineEditor(commitToState: false);
        if (_state != null && origin is { } saved && saved.Cell == cell)
        {
            if (!saved.WasModified)
                _state.RestoreSingleCell(cell.Row, cell.Column);
            else if (saved.WasNull)
                _state.SetCellNull(cell.Row, cell.Column);
            else
                _state.SetCellText(cell.Row, cell.Column, saved.DisplayText ?? string.Empty);

            SetStatus(_state.HasPendingRowEdit ? "EditRowsCellModified" : null);
            SyncModified();
            Rows?.Surface.InvalidateVisual();
        }
        _ = EditCellInPopupAsync(cell, promotedText, cellChangedInSession: true);
    }

    private void OnInlineEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (_editingCell is not { } cell)
            return;

        bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (alt)
            return;

        if (e.Key == Key.R && control && !shift)
        {
            _ = ReloadAsync();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && !control && !shift)
        {
            CloseInlineEditor(commitToState: true);
            CancelEdit(cell);
            Rows?.Surface.Focus();
            e.Handled = true;
            return;
        }

        if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && control && !shift)
        {
            if (_state?.CanSetCellNull(cell.Row, cell.Column) == true)
            {
                CloseInlineEditor(commitToState: false);
                SetCellNull(cell);
                Rows?.Surface.Focus();
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab && !control)
        {
            CloseInlineEditor(commitToState: true);
            HandleTabNavigation(cell, shift);
            Rows?.Surface.Focus();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && !control && !shift)
        {
            CloseInlineEditor(commitToState: true);
            HandleEnterCommit(cell);
            Rows?.Surface.Focus();
            e.Handled = true;
            return;
        }

        if ((e.Key == Key.Up || e.Key == Key.Down) && !control && !shift)
        {
            CloseInlineEditor(commitToState: true);
            int targetRow = Math.Clamp(cell.Row + (e.Key == Key.Down ? 1 : -1), 0, Math.Max(0, (Rows?.Selection.RowCount ?? 0) - 1));
            if (targetRow != cell.Row)
                Rows?.Surface.MoveCurrentCell(targetRow, cell.Column);
            Rows?.Surface.Focus();
            e.Handled = true;
        }
    }

    private void ApplyInlineEditorTextToState(GridCell cell, string text)
    {
        if (_state == null)
            return;
        if (_state.SetCellText(cell.Row, cell.Column, text))
        {
            SetStatus(_state.HasPendingRowEdit ? "EditRowsCellModified" : null);
            SyncModified();
            Rows?.Surface.InvalidateVisual();
        }
    }

    private void CommitInlineEditorToState()
    {
        if (_editingCell is not { } cell || _cellEditor == null)
            return;
        CloseInlineEditor(commitToState: true);
    }

    private void CloseInlineEditor(bool commitToState)
    {
        if (_closingEditor)
            return;
        _closingEditor = true;
        try
        {
            if (commitToState && _editingCell is { } cell && _cellEditor != null)
            {
                // An action can close the editor before Avalonia delivers TextChanged.
                string currentText = _cellEditor.Text ?? string.Empty;
                if (_editorDirty || !string.Equals(currentText, _inlineEditOrigin?.DisplayText ?? string.Empty, StringComparison.Ordinal))
                    ApplyInlineEditorTextToState(cell, currentText);
            }

            _editingCell = null;
            _inlineEditOrigin = null;
            _editorDirty = false;
            if (Rows?.EditorOverlay is { } overlay)
                overlay.IsVisible = false;
        }
        finally
        {
            _closingEditor = false;
        }
    }

    private void PositionInlineEditor()
    {
        if (_editingCell is not { } cell || _cellEditor == null || Rows is not { EditorOverlay: { } overlay } grid)
            return;
        var bounds = grid.Surface.GetCellBounds(cell.Row, cell.Column);
        if (bounds is not { } rect)
        {
            _cellEditor.IsVisible = false;
            return;
        }

        _cellEditor.IsVisible = true;
        _cellEditor.FontFamily = grid.Surface.FontFamily;
        _cellEditor.FontSize = grid.Surface.FontSize;
        Canvas.SetLeft(_cellEditor, rect.X);
        Canvas.SetTop(_cellEditor, rect.Y);
        _cellEditor.Width = Math.Max(20, rect.Width);
        _cellEditor.Height = Math.Max(18, rect.Height);
        overlay.IsVisible = true;
    }

    private void CancelEdit(GridCell cell)
    {
        if (_state == null || _loading != null || _isCommitting)
            return;
        var outcome = _state.CancelCellOrRowEdit(cell.Row, cell.Column);
        if (outcome == EditCancelOutcome.None)
            return;
        _editorDirty = false;
        SetStatus(_state.HasPendingRowEdit ? "EditRowsCellModified" : null);
        SyncModified();
        Rows?.Surface.InvalidateVisual();
    }

    private void SetCellNull(GridCell cell)
    {
        if (_state == null || _loading != null || _isCommitting)
            return;
        if (_state.IsCellReadOnly(cell.Row, cell.Column))
        {
            SetStatus("EditRowsCellReadOnly");
            return;
        }
        if (!_state.CanSetCellNull(cell.Row, cell.Column))
            return;
        if (_state.HasPendingRowEdit && _state.EditingRowIndex != cell.Row)
            return;

        if (_state.SetCellNull(cell.Row, cell.Column))
        {
            SetStatus(_state.HasPendingRowEdit ? "EditRowsCellModified" : null);
            SyncModified();
            Rows?.Surface.InvalidateVisual();
        }
    }

    private void HandleTabNavigation(GridCell cell, bool backward)
    {
        if (Rows is not { } grid || grid.Columns.Count == 0 || grid.Selection.RowCount == 0)
            return;

        int nextColumn = cell.Column + (backward ? -1 : 1);
        int nextRow = cell.Row;
        if (nextColumn >= grid.Columns.Count)
        {
            nextColumn = 0;
            nextRow = Math.Min(grid.Selection.RowCount - 1, cell.Row + 1);
        }
        else if (nextColumn < 0)
        {
            nextColumn = grid.Columns.Count - 1;
            nextRow = Math.Max(0, cell.Row - 1);
        }

        if (nextRow == cell.Row && nextColumn == cell.Column)
            return;
        grid.Surface.MoveCurrentCell(nextRow, nextColumn);
    }

    private void HandleEnterCommit(GridCell cell)
    {
        if (Rows is not { } grid || grid.Selection.RowCount == 0 || _loading != null || _isCommitting)
            return;
        if (cell.Row + 1 < grid.Selection.RowCount)
            grid.Surface.MoveCurrentCell(cell.Row + 1, cell.Column);
        else if (_state?.HasPendingRowEdit == true)
            _ = CommitPendingEditAsync();
    }

    private void FocusRowCell(int row, int column)
    {
        if (Rows is not { } grid || grid.Selection.RowCount == 0)
            return;
        grid.Surface.ApplyMoveCurrentCell(row,
            Math.Clamp(column, 0, Math.Max(0, grid.Columns.Count - 1)));
        grid.Surface.Focus();
    }

    private void SyncModified() => ModifiedChanged?.Invoke(this, EventArgs.Empty);

    private async Task ShowErrorAsync(string heading, IReadOnlyList<OperationError> errors, string? detail)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return;
        var dialog = new ErrorDialog(_language["EditRowsCommitErrorTitle"], heading, errors, detail);
        await dialog.ShowDialog(owner);
    }

    private async Task<EditRowConflictChoice> ShowConflictDialogAsync(
        bool canOverwrite, bool canRefresh, bool rowDeleted, string? message = null)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return EditRowConflictChoice.KeepEditing;
        var dialog = new EditRowConflictDialog(_language, canOverwrite, canRefresh, rowDeleted, message);
        return await dialog.ShowDialog<EditRowConflictChoice>(owner);
    }

    private async Task<SaveChangesChoice> ShowSavePromptAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return SaveChangesChoice.Cancel;
        var dialog = new EditRowSavePromptDialog(_language);
        return await dialog.ShowDialog<SaveChangesChoice>(owner);
    }

    private async Task<bool> ConfirmDiscardForReloadAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return false;

        _isPopupOpen = true;
        try
        {
            var dialog = new EditRowSavePromptDialog(_language, reload: true);
            return await dialog.ShowDialog<SaveChangesChoice>(owner) == SaveChangesChoice.Discard;
        }
        finally
        {
            _isPopupOpen = false;
        }
    }

    private static EditRowSnapshot LocalizeSnapshot(
        EditRowsTableMetadata metadata,
        EditRowSnapshot snapshot,
        string binaryText,
        string unableToReadText)
    {
        bool needsCopy = false;
        for (int i = 0; i < metadata.Columns.Count; i++)
        {
            if (snapshot.DisplayValues[i] != null &&
                (metadata.Columns[i].IsBinary || metadata.Columns[i].IsRowVersion || snapshot.IsCellUnreadable(i)))
            {
                needsCopy = true;
                break;
            }
        }
        if (!needsCopy)
            return snapshot;

        var localized = snapshot.DisplayValues.ToArray();
        for (int i = 0; i < metadata.Columns.Count; i++)
        {
            if (localized[i] == null)
                continue;
            if (metadata.Columns[i].IsBinary || metadata.Columns[i].IsRowVersion || localized[i] == "<Binary data>")
                localized[i] = binaryText;
            else if (snapshot.IsCellUnreadable(i))
                localized[i] = unableToReadText;
        }
        return new EditRowSnapshot(localized, snapshot.OriginalValues, snapshot.UnreadableColumns);
    }

    private void MoveTo(int row, int? column = null)
    {
        if (Rows is not { } grid || grid.Selection.RowCount == 0)
            return;
        grid.Surface.MoveCurrentCell(row, column ?? grid.Surface.CurrentCell?.Column ?? 0);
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
        _newRow.IsEnabled = CanMutate && Rows?.Surface.CanEditPlaceholder == true;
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

    private sealed class LoadedRows(IReadOnlyList<ResultColumn> columns, ResultRowStore store, EditRowsState? state)
    {
        public IReadOnlyList<ResultColumn> Columns { get; } = columns;
        public ResultRowStore Store { get; } = store;
        public EditRowsState? State { get; } = state;
        public string[] Types { get; } = [.. columns.Select(column => column.SqlType)];
        public int[] BinaryColumns { get; } =
            [.. columns.Select((column, index) => (column, index))
                .Where(item => item.column.SqlType is "binary" or "varbinary" or "image" or "rowversion" or "timestamp")
                .Select(item => item.index)];
    }
}
