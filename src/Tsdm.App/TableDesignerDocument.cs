using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Document controller for a Table Designer tab (DLG-008 §4, §6, §7).</summary>
internal sealed partial class TableDesignerDocument
{
    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly Document _tab;
    private readonly TableDesignerView _view;
    private readonly TableDesignerModel _model;
    private readonly SettingsStore? _settings;
    private readonly Func<string, CancellationToken, Task<ITableDesignerSession>>? _openSession;
    private readonly Action<TableDesignerModel>? _onTableCreated;
    private Action _refreshCommands = () => { };
    private bool _closed;
    private bool _previewing;
    private bool _validationFailed;

    internal static readonly AttachedProperty<TableDesignerDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<TableDesignerDocument, Document, TableDesignerDocument?>("State");

    internal TableDesignerModel Model => _model;
    internal TableDesignerView View => _view;

    /// <summary>True while a save is running; the tab cannot close meanwhile.</summary>
    internal bool IsSaving { get; private set; }

    /// <summary>The item text shown in the Save changes prompt (T-SAVEPROMPT).</summary>
    internal string SavePromptItem => _language.Format("ModifiedDocumentName", _model.Title);

    internal TableDesignerDocument(
        Window owner,
        Localizer language,
        Document tab,
        TableDesignerView view,
        SettingsStore? settings = null,
        Func<string, CancellationToken, Task<ITableDesignerSession>>? openSession = null,
        Action<TableDesignerModel>? onTableCreated = null)
    {
        _owner = owner;
        _language = language;
        _tab = tab;
        _view = view;
        _model = view.Model;
        _settings = settings;
        _openSession = openSession;
        _onTableCreated = onTableCreated;
    }

    internal void Initialize(CommandScope commands, Action refreshCommands)
    {
        _refreshCommands = refreshCommands;
        _tab.SetValue(StateProperty, this);
        _tab.SetValue(MainWindow.IsTableDesignerProperty, true);
        UpdateTitle();
        UpdateModified();

        _model.PropertyChanged += OnModelPropertyChanged;
        _model.ModifiedChanged += OnModifiedChanged;
        _view.ValidationFailed += OnValidationFailed;
        RegisterRelationshipCommands(commands);

        RegisterDefinitionCommands(commands);
        commands.Register("InsertColumn", () =>
        {
            _view.InsertColumnAtActiveRow();
            _refreshCommands();
        }, () => CanEdit);
        commands.Register("DeleteColumn", () =>
        {
            _view.DeleteSelectedColumns();
            _refreshCommands();
        }, () => CanEdit && _model.CanDeleteSelectedColumns());
        commands.Register("PrimaryKey", async () => await TogglePrimaryKeyAsync(), () => CanEdit && _model.CanTogglePrimaryKey());
        commands.Register("GenerateChangeScript", async () => await GenerateChangeScriptAsync(), () => CanGenerateScript);
        commands.Register("SaveDocument", async () => await SaveAsync(), () => CanSave);
    }

    private bool CanEdit => !_closed && !IsSaving && !_previewing && !_model.IsReadOnly;

    private bool CanGenerateScript => CanEdit && _model.IsModified && _model.HasNamedColumns;

    internal bool CanSave => CanEdit;

    private async Task GenerateChangeScriptAsync()
    {
        _validationFailed = false;
        _view.CommitFocusedEditor();
        if (_validationFailed || !CanGenerateScript)
            return;

        _previewing = true;
        _view.IsEnabled = false;
        _refreshCommands();
        try
        {
            IReadOnlyList<string> batches;
            if (_model.IsNewTable)
                batches = TableDesignerScript.NewTableBatches(_model);
            else
            {
                var plan = TableDesignerScript.PlanChanges(_model);
                batches = plan.Batches;
                if (plan.RequiresRecreation)
                {
                    await using var session = await OpenSessionAsync();
                    batches = await GetRecreationBatchesAsync(session, _model.TableName);
                }
            }

            if (!_closed)
                await ShowChangeScriptAsync(batches);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_closed)
                await new ErrorDialog(_language["TableDesignerChangeScriptTitle"],
                    _language["TableDesignerChangeScriptFailed"], OperationErrors.Capture(ex)).ShowDialog(_owner);
        }
        finally
        {
            _previewing = false;
            _view.IsEnabled = true;
            _refreshCommands();
        }
    }

    private async Task<IReadOnlyList<string>> GetRecreationBatchesAsync(ITableDesignerSession session, string name)
    {
        var source = await session.LoadRecreationSourceAsync(_model.SchemaName, name)
            ?? throw new InvalidOperationException(_language.Format("TableDesignerTableUnavailable", $"{_model.SchemaName}.{name}"));
        if (source.Blocker != TableDesignerRecreationBlocker.None)
            throw new InvalidOperationException(_language[RecreationBlockedKey(source.Blocker)]);
        return TableDesignerScript.PlanRecreation(_model, source);
    }

    private async Task ShowChangeScriptAsync(IReadOnlyList<string> batches)
    {
        var script = $"/* {_language["TableDesignerChangeScriptReview"]} */{Environment.NewLine}" +
            TableDesignerScript.FormatPreview(_model.DatabaseName, batches);
        var dialog = new TableDesignerChangeScriptDialog(_language, script, _settings);
        if (!await dialog.ShowDialog<bool>(_owner))
            return;

        var picker = (_owner as MainWindow)?.PickSaveFile ?? _owner.StorageProvider.SaveFilePickerAsync;
        var file = await picker(new FilePickerSaveOptions
        {
            Title = _language["TableDesignerChangeScriptTitle"],
            SuggestedFileName = _model.TableName + ".sql",
            DefaultExtension = "sql",
            FileTypeChoices = [new FilePickerFileType(_language["SqlFiles"]) { Patterns = ["*.sql"] }]
        });
        if (file == null)
            return;

        await using var stream = await file.OpenWriteAsync();
        stream.SetLength(0);
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(script);
    }

    /// <summary>Set Primary Key / Remove Primary Key (DLG-008 §6 item 1, §7 Save option 6, §11 #5).</summary>
    internal async Task TogglePrimaryKeyAsync()
    {
        if (!CanEdit || !_model.CanTogglePrimaryKey())
            return;
        var warn = _settings?.Get(SettingsStore.DesignerWarnOnNullPrimaryKeys)
            ?? SettingsStore.DesignerWarnOnNullPrimaryKeys.DefaultValue;
        if (warn && _model.NullablePrimaryKeyCandidates().Count > 0 &&
            !await ConfirmAsync("TableDesignerNullPrimaryKeyTitle", "TableDesignerNullPrimaryKeyMessage"))
            return;
        _model.TogglePrimaryKey();
        _refreshCommands();
    }

    /// <summary>Applies a new or existing table's design in a single transaction (DLG-008 §7).</summary>
    internal async Task<bool> SaveAsync()
    {
        if (!CanSave || _editingRelationships)
            return false;

        _validationFailed = false;
        _view.CommitFocusedEditor();
        if (_validationFailed)
            return false;

        var focused = _view.IsKeyboardFocusWithin ? _owner.FocusManager?.GetFocusedElement() : null;
        var creating = _model.IsNewTable;
        var previousName = _model.TableName;
        var name = previousName;
        IReadOnlyList<string> batches = [];
        ITableDesignerSession? session = null;
        async Task ReleaseSessionAsync()
        {
            if (session is { } open)
            {
                session = null;
                await open.DisposeAsync();
            }
        }

        IsSaving = true;
        _view.IsEnabled = false;
        _refreshCommands();
        try
        {
            if (_model.HasMissingIndexColumns)
            {
                await ShowErrorAsync(_language["DesignerIndexMissingColumn"], []);
                return false;
            }

            if (!_model.HasNamedColumns)
            {
                await ShowErrorAsync(_language["TableDesignerNoColumns"], []);
                return false;
            }

            if (_model.HasMissingRelationshipColumns)
            {
                await ShowErrorAsync(_language["TableDesignerRelationshipsMissingColumn"], []);
                return false;
            }

            var affectedTables = _model.RelationshipChanges.SelectMany(change => new[] { change.Original, change.Draft })
                .OfType<TableDesignerForeignKey>()
                .SelectMany(key => new[] { (key.ParentSchema, key.ParentTable), (key.ReferencedSchema, key.ReferencedTable) })
                .Select(table => (Schema: table.Item1, Table: table.Item2))
                .Where(table => table != (_model.SchemaName, _model.TableName))
                .Distinct()
                .Select(table => $"{table.Schema}.{table.Table}")
                .ToArray();
            var warnAffected = _settings?.Get(SettingsStore.DesignerWarnAboutTablesAffected)
                ?? SettingsStore.DesignerWarnAboutTablesAffected.DefaultValue;
            if (warnAffected && affectedTables.Length > 0 &&
                !await ConfirmAsync("TableDesignerRelationshipsAffectedTitle", "TableDesignerRelationshipsAffected",
                    string.Join(Environment.NewLine, affectedTables)))
                return false;

            if (creating)
            {
                var selectedName = await new ChooseNameDialog(_language, name).ShowDialog<string?>(_owner);
                if (string.IsNullOrWhiteSpace(selectedName) || _closed)
                    return false;
                name = selectedName;
                _model.TableName = name;
                batches = TableDesignerScript.NewTableBatches(_model);
            }
            else
            {
                var plan = TableDesignerScript.PlanChanges(_model);
                batches = plan.Batches;
                if (plan.RequiresRecreation)
                {
                    var prevent = _settings?.Get(SettingsStore.DesignerPreventSavingChangesRequiringTableRecreation)
                        ?? SettingsStore.DesignerPreventSavingChangesRequiringTableRecreation.DefaultValue;
                    if (prevent)
                    {
                        await ShowErrorAsync(_language["TableDesignerRecreationPrevented"], []);
                        return false;
                    }

                    session = await OpenSessionAsync();
                    var source = await session.LoadRecreationSourceAsync(_model.SchemaName, name)
                        ?? throw new InvalidOperationException(_language.Format("TableDesignerTableUnavailable",
                            $"{_model.SchemaName}.{name}"));
                    if (source.Blocker != TableDesignerRecreationBlocker.None)
                    {
                        await ReleaseSessionAsync();
                        await ShowErrorAsync(_language[RecreationBlockedKey(source.Blocker)], []);
                        return false;
                    }
                    batches = TableDesignerScript.PlanRecreation(_model, source);
                }
            }

            if (batches.Count > 0 && _settings?.Get(SettingsStore.DesignerAutoGenerateChangeScripts) == true)
                await ShowChangeScriptAsync(batches);

            IReadOnlyDictionary<string, string>? defaultConstraints = null;
            if (batches.Count > 0)
            {
                session ??= await OpenSessionAsync();
                var timeout = TableDesignerSaveOptions.CommandTimeoutSeconds(_settings);
                if (creating)
                    await session.ExecuteInTransactionAsync(batches, timeout);
                else
                    defaultConstraints = await session.SaveChangesAsync(_model.SchemaName, name, batches, timeout);
            }
            await ReleaseSessionAsync();
            _model.CompleteSave(name, defaultConstraints);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await ReleaseSessionAsync();
            if (creating)
            {
                _model.TableName = previousName;
                await ShowErrorAsync(_language.Format("TableDesignerSaveFailed", name),
                    OperationErrors.Capture(ex is TableDesignerBatchException batch ? batch.InnerException! : ex));
            }
            else
                await ShowChangeFailureAsync(name, batches, ex);
            return false;
        }
        finally
        {
            await ReleaseSessionAsync();
            _view.IsEnabled = true;
            IsSaving = false;
            _refreshCommands();
            focused?.Focus();
        }

        (_owner as MainWindow)?.Status.ShowItemsSaved();
        if (creating)
            _onTableCreated?.Invoke(_model);
        return true;
    }

    private static string RecreationBlockedKey(TableDesignerRecreationBlocker blocker) => blocker switch
    {
        TableDesignerRecreationBlocker.Partitioned => "TableDesignerRecreationBlockedPartitioned",
        TableDesignerRecreationBlocker.UnsupportedIndex => "TableDesignerRecreationBlockedUnsupportedIndex",
        TableDesignerRecreationBlocker.FullTextIndex => "TableDesignerRecreationBlockedFullTextIndex",
        TableDesignerRecreationBlocker.ChangeTracking => "TableDesignerRecreationBlockedChangeTracking",
        TableDesignerRecreationBlocker.Replication => "TableDesignerRecreationBlockedReplication",
        TableDesignerRecreationBlocker.UnscriptableTrigger => "TableDesignerRecreationBlockedUnscriptableTrigger",
        TableDesignerRecreationBlocker.BoundDefaultOrRule => "TableDesignerRecreationBlockedBoundDefaultOrRule",
        _ => "TableDesignerRecreationBlockedSchemaBoundReference"
    };

    private Task<ITableDesignerSession> OpenSessionAsync() =>
        _openSession?.Invoke(_model.DatabaseName, CancellationToken.None)
            ?? throw new NotSupportedException(_language["NewQueryConnectError"]);

    private async Task ShowChangeFailureAsync(string name, IReadOnlyList<string> batches, Exception error)
    {
        var details = new List<OperationError>();
        if (error is TableDesignerBatchException batch)
        {
            for (var index = 0; index < batches.Count; index++)
            {
                var key = index == batch.BatchIndex ? "TableDesignerSaveStepFailed"
                    : index < batch.BatchIndex ? "TableDesignerSaveStepRolledBack" : "TableDesignerSaveStepSkipped";
                details.Add(new OperationError(_language.Format(key, index + 1, batches[index].Trim())));
            }
            error = batch.InnerException!;
        }
        details.AddRange(OperationErrors.Capture(error));
        await new ErrorDialog(_language["TableDesignerPostSaveTitle"], _language.Format("TableDesignerChangeFailed", name),
            details).ShowDialog(_owner);
    }

    /// <summary>Closing a modified designer asks Save / Don't Save / Cancel (DLG-008 §7 Closing, §11 #12).</summary>
    internal async Task<bool> ConfirmCloseAsync()
    {
        var choice = await new SaveChangesDialog(_language, [SavePromptItem]).ShowDialog<SaveChangesChoice>(_owner);
        return choice == SaveChangesChoice.Discard || choice == SaveChangesChoice.Save && await SaveAsync();
    }

    internal void Close()
    {
        if (_closed)
            return;
        _closed = true;
        _model.PropertyChanged -= OnModelPropertyChanged;
        _model.ModifiedChanged -= OnModifiedChanged;
        _view.ValidationFailed -= OnValidationFailed;
        _view.Close();
    }

    private void OnModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TableDesignerModel.Title))
            UpdateTitle();
        else if (e.PropertyName is nameof(TableDesignerModel.ActiveRowIndex) or nameof(TableDesignerModel.ActiveRowIsPrimaryKey)
            or nameof(TableDesignerModel.IsNewTable))
            _refreshCommands();
    }

    private void OnModifiedChanged(object? sender, EventArgs e)
    {
        UpdateModified();
        _refreshCommands();
    }

    private async void OnValidationFailed(TableDesignerEditResult result)
    {
        if (_closed || result.Succeeded)
            return;

        _validationFailed = true;
        var message = result.ErrorKind switch
        {
            TableDesignerEditErrorKind.InvalidDataType => _language["TableDesignerInvalidDataType"],
            TableDesignerEditErrorKind.DuplicateColumnName =>
                _language.Format("TableDesignerDuplicateColumnName", result.ConflictingValue ?? string.Empty),
            TableDesignerEditErrorKind.EmptyColumnName => _language["TableDesignerEmptyColumnName"],
            TableDesignerEditErrorKind.ColumnNameTooLong =>
                _language.Format("TableDesignerColumnNameTooLong", TableDesignerModel.MaxColumnNameLength),
            TableDesignerEditErrorKind.IdentityNotAllowed =>
                _language.Format("TableDesignerIdentityNotAllowed", result.ConflictingValue ?? string.Empty),
            TableDesignerEditErrorKind.InvalidIdentityValue => _language["TableDesignerInvalidIdentityValue"],
            TableDesignerEditErrorKind.RowGuidNotAllowed => _language["TableDesignerRowGuidNotAllowed"],
            _ => _language["TableDesignerInvalidDataType"]
        };

        await new ErrorDialog(
            _language["TableDesignerValidationTitle"],
            message,
            [new OperationError(message)]).ShowDialog(_owner);
    }

    private async Task ShowErrorAsync(string message, IReadOnlyList<OperationError> details) =>
        await new ErrorDialog(_language["TableDesignerSaveTitle"], message,
            details.Count > 0 ? details : [new OperationError(message)]).ShowDialog(_owner);

    private async Task<bool> ConfirmAsync(string titleKey, string messageKey, string? detail = null)
    {
        var dialog = new Window
        {
            Name = "TableDesignerConfirmDialog",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            CanMinimize = false,
            CanMaximize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(_language, titleKey));
        var message = new TextBlock { Name = "ConfirmMessage", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        if (detail is null)
            message.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, messageKey));
        else
            message.Text = _language.Format(messageKey, detail);
        var yes = new Button { Name = "Yes", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        yes.Classes.Add("accent");
        yes.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ResetWindowLayoutYes"));
        yes.Click += (_, _) => dialog.Close(true);
        var no = new Button { Name = "No", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        no.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ResetWindowLayoutNo"));
        no.Click += (_, _) => dialog.Close(false);
        AutomationProperties.SetName(dialog, _language[titleKey]);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                message,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { yes, no }
                }
            }
        };
        return await dialog.ShowDialog<bool>(_owner);
    }

    private void UpdateTitle() => _tab.Title = _model.Title;
    private void UpdateModified() => _tab.IsModified = _model.IsModified;
}
