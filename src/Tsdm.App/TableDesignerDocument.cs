using Avalonia;
using Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Document controller for a Table Designer tab (DLG-008 §4, §6, §7).</summary>
internal sealed class TableDesignerDocument
{
    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly Document _tab;
    private readonly TableDesignerView _view;
    private readonly TableDesignerModel _model;
    private Action _refreshCommands = () => { };
    private bool _closed;

    internal static readonly AttachedProperty<TableDesignerDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<TableDesignerDocument, Document, TableDesignerDocument?>("State");

    internal TableDesignerModel Model => _model;
    internal TableDesignerView View => _view;

    internal TableDesignerDocument(Window owner, Localizer language, Document tab, TableDesignerView view)
    {
        _owner = owner;
        _language = language;
        _tab = tab;
        _view = view;
        _model = view.Model;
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

        commands.Register("InsertColumn", () =>
        {
            _view.InsertColumnAtActiveRow();
            _refreshCommands();
        });
        commands.Register("DeleteColumn", () =>
        {
            _view.DeleteSelectedColumns();
            _refreshCommands();
        }, () => _model.CanDeleteSelectedColumns());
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
        else if (e.PropertyName == nameof(TableDesignerModel.ActiveRowIndex))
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

    private void UpdateTitle() => _tab.Title = _model.Title;
    private void UpdateModified() => _tab.IsModified = _model.IsModified;
}
