using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal sealed partial class TableDesignerDocument
{
    private bool _editingRelationships;

    private void RegisterRelationshipCommands(CommandScope commands) =>
        commands.Register("Relationships", async () => await OpenRelationshipsAsync(), () => CanEdit && !_editingRelationships);

    internal async Task OpenRelationshipsAsync(bool addNew = false)
    {
        if (!CanEdit || _editingRelationships)
            return;
        _validationFailed = false;
        _view.CommitFocusedEditor();
        if (_validationFailed)
            return;

        _editingRelationships = true;
        _view.IsEnabled = false;
        _refreshCommands();
        try
        {
            await using var session = await OpenSessionAsync();
            var tables = await session.LoadRelationshipTablesAsync();
            var source = _model.IsNewTable ? null : await session.LoadRecreationSourceAsync(_model.SchemaName, _model.TableName)
                ?? throw new InvalidOperationException(_language.Format("TableDesignerTableUnavailable", _model.TableName));
            if (_closed)
                return;

            var dialog = new TableDesignerRelationshipsDialog(_language, _model, tables, source, addNew);
            await dialog.ShowDialog(_owner);
            _model.SetRelationshipChanges(dialog.Changes, source?.ExtendedProperties ?? []);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (!_closed)
                await new ErrorDialog(_language["TableDesignerRelationshipsTitle"], _language["TableDesignerRelationshipsLoadFailed"],
                    OperationErrors.Capture(error)).ShowDialog(_owner);
        }
        finally
        {
            _editingRelationships = false;
            _view.IsEnabled = true;
            _refreshCommands();
        }
    }
}
