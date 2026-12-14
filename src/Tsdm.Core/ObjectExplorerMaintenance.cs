namespace Tsdm.Core;

public enum ObjectExplorerMaintenanceAction
{
    RebuildIndex,
    ReorganizeIndex,
    DisableIndex,
    EnableTrigger,
    DisableTrigger
}

/// <summary>A maintenance operation on a table child. A null name targets all indexes on the table.</summary>
public sealed record ObjectExplorerMaintenanceTarget(
    ObjectExplorerMaintenanceAction Action,
    string Database,
    string Schema,
    string Table,
    string? Name,
    string? TriggerSchema)
{
    public static ObjectExplorerMaintenanceTarget? TryResolve(
        ObjectExplorerNode? node, ObjectExplorerMaintenanceAction action, bool allIndexes = false)
    {
        var folder = allIndexes ? node : node?.Parent;
        if (folder?.Parent is not
            {
                FolderKind: ObjectExplorerFolderKind.Table,
                DatabaseName: { Length: > 0 } database, SchemaName: { Length: > 0 } schema,
                ObjectName: { Length: > 0 } table
            })
        {
            return null;
        }

        var applicable = action switch
        {
            ObjectExplorerMaintenanceAction.RebuildIndex or ObjectExplorerMaintenanceAction.ReorganizeIndex
                or ObjectExplorerMaintenanceAction.DisableIndex when allIndexes =>
                folder.FolderKind == ObjectExplorerFolderKind.Indexes,
            ObjectExplorerMaintenanceAction.RebuildIndex =>
                folder.FolderKind == ObjectExplorerFolderKind.Indexes &&
                node?.Kind is ObjectExplorerNodeKind.Index or ObjectExplorerNodeKind.ClusteredIndex
                    or ObjectExplorerNodeKind.ColumnStoreIndex or ObjectExplorerNodeKind.DisabledIndex,
            ObjectExplorerMaintenanceAction.ReorganizeIndex or ObjectExplorerMaintenanceAction.DisableIndex =>
                folder.FolderKind == ObjectExplorerFolderKind.Indexes &&
                node?.Kind is ObjectExplorerNodeKind.Index or ObjectExplorerNodeKind.ClusteredIndex
                    or ObjectExplorerNodeKind.ColumnStoreIndex,
            ObjectExplorerMaintenanceAction.EnableTrigger =>
                !allIndexes && folder.FolderKind == ObjectExplorerFolderKind.Triggers && node?.Kind == ObjectExplorerNodeKind.DisabledTrigger,
            ObjectExplorerMaintenanceAction.DisableTrigger =>
                !allIndexes && folder.FolderKind == ObjectExplorerFolderKind.Triggers && node?.Kind == ObjectExplorerNodeKind.Trigger,
            _ => false
        };

        if (!applicable || (!allIndexes && string.IsNullOrWhiteSpace(node?.ObjectName)))
            return null;

        return new(action, database, schema, table, allIndexes ? null : node!.ObjectName,
            folder.FolderKind == ObjectExplorerFolderKind.Triggers ? node?.SchemaName ?? schema : null);
    }
}
