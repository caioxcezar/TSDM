using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal sealed partial class TableDesignerDocument
{
    private bool _editingDefinitions;

    private void RegisterDefinitionCommands(CommandScope commands)
    {
        commands.Register("IndexesKeys", async () => await OpenDefinitionsAsync(openIndexes: true), () => CanEdit && !_editingDefinitions);
        commands.Register("CheckConstraints", async () => await OpenDefinitionsAsync(openIndexes: false), () => CanEdit && !_editingDefinitions);
    }

    internal async Task OpenDefinitionsAsync(bool openIndexes, bool addNewCheck = false)
    {
        if (!CanEdit || _editingDefinitions)
            return;
        _validationFailed = false;
        _view.CommitFocusedEditor();
        if (_validationFailed)
            return;
        _editingDefinitions = true;
        _view.IsEnabled = false;
        _refreshCommands();
        try
        {
            TableDesignerRecreationSource? source = null;
            if (!_model.IsNewTable)
            {
                await using var session = await OpenSessionAsync();
                source = await session.LoadRecreationSourceAsync(_model.SchemaName, _model.TableName)
                    ?? throw new InvalidOperationException(_language.Format("TableDesignerTableUnavailable", _model.TableName));
            }

            if (_closed)
                return;
            if (openIndexes)
            {
                var indexes = TableDesignerIndexAndCheckDialogs.Indexes(_language, _model, source);
                await indexes.ShowDialog(_owner);
                _model.SetIndexChanges(indexes.Changes.Select(change =>
                    new TableDesignerIndexChange(change.Original, change.Draft)).ToArray(), source?.ExtendedProperties ?? []);
            }
            else
            {
                var checks = TableDesignerIndexAndCheckDialogs.Checks(_language, _model, source, addNewCheck);
                await checks.ShowDialog(_owner);
                _model.SetCheckChanges(checks.Changes.Select(change =>
                    new TableDesignerCheckChange(change.Original, change.Draft)).ToArray(), source?.ExtendedProperties ?? []);
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (!_closed)
                await new ErrorDialog(_language[openIndexes ? "DesignerIndexesTitle" : "DesignerChecksTitle"],
                    _language["DesignerDefinitionLoadFailed"], OperationErrors.Capture(error)).ShowDialog(_owner);
        }
        finally
        {
            _editingDefinitions = false;
            _view.IsEnabled = true;
            _refreshCommands();
        }
    }
}
