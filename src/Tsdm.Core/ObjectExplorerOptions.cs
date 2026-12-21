using System.Text;

namespace Tsdm.Core;

/// <summary>Trace level values for Output Window drop-down channels (DLG-010 §5, † / OQ-048).</summary>
public enum OutputLogLevelOption
{
    None,
    Critical,
    Error,
    Warning,
    Information,
    Verbose
}

/// <summary>Helpers that propagate Object Explorer ▸ Commands options into menu labels, generated
/// scripts, and drag-and-drop object names (DLG-010 §5, OE-004, OE-007).</summary>
public static class ObjectExplorerCommands
{
    /// <summary>Maximum allowed row count for Select Top / Edit Top options.</summary>
    public const int MaxTopRowsLimit = 1_000_000_000;

    /// <summary>Separator between column names when dragging a Columns folder into an editor (OE-001 §7, † / OQ-048).</summary>
    public const string ColumnsDragSeparator = ", ";

    /// <summary>Formats the table/view context menu label for Select Top &lt;n&gt; Rows (OE-007 §7).</summary>
    public static string FormatSelectTopMenuLabel(
        int rowLimit,
        Func<string, string> localize,
        Func<string, object[], string> format)
    {
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(format);
        return rowLimit <= 0
            ? localize("ObjectExplorerSelectAllRows")
            : format("ObjectExplorerSelectTopRows", [rowLimit]);
    }

    /// <summary>Formats the table/view context menu label for Edit Top &lt;n&gt; Rows (OE-007 §7).</summary>
    public static string FormatEditTopMenuLabel(
        int rowLimit,
        Func<string, string> localize,
        Func<string, object[], string> format)
    {
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(format);
        return rowLimit <= 0
            ? localize("ObjectExplorerEditAllRows")
            : format("ObjectExplorerEditTopRows", [rowLimit]);
    }

    /// <summary>Builds the row browsing query for a connection already opened in the object's database.</summary>
    public static string BuildEditTopQuery(string schemaName, string objectName, int rowLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);

        var top = rowLimit > 0 ? FormattableString.Invariant($"TOP ({rowLimit}) ") : string.Empty;
        return $"SELECT {top}* FROM {EscapeBracketIdentifier(schemaName)}.{EscapeBracketIdentifier(objectName)}";
    }

    /// <summary>Generates the Select Top &lt;n&gt; Rows query text (OE-007 §9). When
    /// <paramref name="rowLimit"/> is 0 or negative, the TOP clause is omitted.</summary>
    public static string BuildSelectTopScript(
        string? databaseName,
        string? schemaName,
        string objectName,
        IReadOnlyList<string>? columnNames,
        int rowLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);

        var sb = new StringBuilder();
        sb.AppendLine("/****** Script for Select Top Rows command ******/");

        var selectPrefix = rowLimit > 0 ? $"SELECT TOP ({rowLimit}) " : "SELECT ";
        if (columnNames is { Count: > 0 })
        {
            sb.Append(selectPrefix).AppendLine(EscapeBracketIdentifier(columnNames[0]));
            for (var i = 1; i < columnNames.Count; i++)
                sb.Append("      ,").AppendLine(EscapeBracketIdentifier(columnNames[i]));
        }
        else
        {
            sb.Append(selectPrefix).AppendLine("*");
        }

        sb.Append("  FROM ");
        if (!string.IsNullOrWhiteSpace(databaseName))
        {
            sb.Append(EscapeBracketIdentifier(databaseName)).Append('.');
            sb.Append(EscapeBracketIdentifier(string.IsNullOrWhiteSpace(schemaName) ? "dbo" : schemaName)).Append('.');
        }
        else if (!string.IsNullOrWhiteSpace(schemaName))
        {
            sb.Append(EscapeBracketIdentifier(schemaName)).Append('.');
        }

        sb.AppendLine(EscapeBracketIdentifier(objectName));
        return sb.ToString();
    }

    /// <summary>Formats an object name dragged from Object Explorer according to the Drag/Drop
    /// options (DLG-010 §5). Names with whitespace or closing brackets are always bracket-escaped.</summary>
    public static string FormatDraggedObjectName(
        string? schemaName,
        string objectName,
        bool prependSchema,
        bool surroundWithBrackets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);

        var formattedObject = FormatIdentifier(objectName, surroundWithBrackets);
        if (!prependSchema || string.IsNullOrWhiteSpace(schemaName))
            return formattedObject;

        return $"{FormatIdentifier(schemaName, surroundWithBrackets)}.{formattedObject}";
    }

    /// <summary>Formats column names dragged from a Columns folder (OE-001 §7, † / OQ-048).</summary>
    public static string? FormatDraggedColumnNames(
        IEnumerable<string>? columnNames,
        bool surroundWithBrackets)
    {
        if (columnNames == null)
            return null;

        List<string>? formatted = null;
        foreach (var columnName in columnNames)
        {
            if (string.IsNullOrWhiteSpace(columnName))
                continue;
            formatted ??= [];
            formatted.Add(FormatIdentifier(columnName, surroundWithBrackets));
        }

        return formatted is { Count: > 0 }
            ? string.Join(ColumnsDragSeparator, formatted)
            : null;
    }

    /// <summary>Returns true when <paramref name="node"/> can be dragged from Object Explorer into a query editor (OE-001 §7).</summary>
    public static bool CanDragNode(ObjectExplorerNode? node)
    {
        if (node == null)
            return false;

        if (node.FolderKind == ObjectExplorerFolderKind.Columns)
            return NeedsLazyColumnsLoadForDrag(node) || HasLoadedColumns(node);

        return TryGetDraggedObjectParts(node, out _, out _, out _);
    }

    /// <summary>Returns true when dragging <paramref name="node"/> requires loading its table/view columns on drop,
    /// because the folder has not finished a complete load (never expanded, still loading, or stopped/failed with a
    /// partial list). OE-001 §7 inserts all column names, so the cached children are used only after a complete load.</summary>
    public static bool NeedsLazyColumnsLoadForDrag(ObjectExplorerNode? node) =>
        node is
        {
            FolderKind: ObjectExplorerFolderKind.Columns,
            HasLazyChildren: true,
            Parent: not null
        } &&
        (!node.HasCompletedLoad || node.Overflowed) &&
        node.ServerRoot.Connection != null;

    /// <summary>Formats the text to insert when dragging <paramref name="node"/> into a query editor (OE-001 §7),
    /// or <c>null</c> when the node is not draggable or requires an async column load first.</summary>
    public static string? FormatDraggedNode(
        ObjectExplorerNode? node,
        bool prependSchema,
        bool surroundWithBrackets)
    {
        if (node == null)
            return null;

        if (node.FolderKind == ObjectExplorerFolderKind.Columns)
        {
            return NeedsLazyColumnsLoadForDrag(node)
                ? null
                : FormatDraggedColumnNames(GetLoadedColumnNames(node), surroundWithBrackets);
        }

        if (!TryGetDraggedObjectParts(node, out var schemaName, out var objectName, out var preserveVerbatim))
            return null;

        return preserveVerbatim
            ? objectName
            : FormatDraggedObjectName(schemaName, objectName, prependSchema, surroundWithBrackets);
    }

    /// <summary>Formats the text to insert when dragging <paramref name="node"/> into a query editor,
    /// loading column names from the server when dragging an unexpanded Columns folder (OE-001 §7).</summary>
    public static async Task<string?> FormatDraggedNodeAsync(
        ObjectExplorerNode? node,
        bool prependSchema,
        bool surroundWithBrackets,
        CancellationToken cancellationToken = default)
    {
        if (FormatDraggedNode(node, prependSchema, surroundWithBrackets) is { } immediate)
            return immediate;

        if (!NeedsLazyColumnsLoadForDrag(node))
            return null;

        var connection = node!.ServerRoot.Connection!;
        var columns = await connection.LoadColumnNamesAsync(node.Parent!, cancellationToken).ConfigureAwait(false);
        return FormatDraggedColumnNames(columns, surroundWithBrackets);
    }

    private static bool HasLoadedColumns(ObjectExplorerNode folder)
    {
        foreach (var child in folder.Children)
        {
            if (IsColumnNode(child) && !string.IsNullOrWhiteSpace(GetColumnIdentifier(child)))
                return true;
        }
        return false;
    }

    private static IEnumerable<string> GetLoadedColumnNames(ObjectExplorerNode folder)
    {
        foreach (var child in folder.Children)
        {
            if (!IsColumnNode(child))
                continue;
            var name = GetColumnIdentifier(child);
            if (!string.IsNullOrWhiteSpace(name))
                yield return name;
        }
    }

    private static bool IsColumnNode(ObjectExplorerNode node) =>
        node.Kind is ObjectExplorerNodeKind.Column
            or ObjectExplorerNodeKind.PrimaryKeyColumn
            or ObjectExplorerNodeKind.ForeignKeyColumn
            or ObjectExplorerNodeKind.ComputedColumn;

    private static string? GetColumnIdentifier(ObjectExplorerNode node) =>
        !string.IsNullOrWhiteSpace(node.ObjectName) ? node.ObjectName : node.NodeKey;

    private static bool TryGetDraggedObjectParts(
        ObjectExplorerNode node,
        out string? schemaName,
        out string objectName,
        out bool preserveVerbatim)
    {
        schemaName = null;
        objectName = string.Empty;
        preserveVerbatim = false;

        switch (node.Kind)
        {
            case ObjectExplorerNodeKind.Unknown:
            case ObjectExplorerNodeKind.Server:
            case ObjectExplorerNodeKind.DisconnectedServer:
            case ObjectExplorerNodeKind.Folder:
            case ObjectExplorerNodeKind.FilteredFolder:
            case ObjectExplorerNodeKind.Loading:
            case ObjectExplorerNodeKind.ErrorLog:
            case ObjectExplorerNodeKind.AgentErrorLog:
            case ObjectExplorerNodeKind.QueryStoreReport:
            case ObjectExplorerNodeKind.Agent:
            case ObjectExplorerNodeKind.StoppedAgent:
            case ObjectExplorerNodeKind.AgentJob:
            case ObjectExplorerNodeKind.DisabledAgentJob:
            case ObjectExplorerNodeKind.ReturnValue:
                return false;

            case ObjectExplorerNodeKind.Database:
            case ObjectExplorerNodeKind.SystemDatabase:
            case ObjectExplorerNodeKind.DatabaseSnapshot:
            case ObjectExplorerNodeKind.OfflineDatabase:
            case ObjectExplorerNodeKind.RestoringDatabase:
            case ObjectExplorerNodeKind.DatabaseWarning:
            case ObjectExplorerNodeKind.ReadOnlyDatabase:
            case ObjectExplorerNodeKind.SingleUserDatabase:
                objectName = !string.IsNullOrWhiteSpace(node.DatabaseName)
                    ? node.DatabaseName
                    : node.ObjectName ?? string.Empty;
                return !string.IsNullOrWhiteSpace(objectName);

            case ObjectExplorerNodeKind.Parameter:
            case ObjectExplorerNodeKind.OutputParameter:
                objectName = node.ObjectName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(objectName))
                    return false;
                preserveVerbatim = objectName.StartsWith('@');
                return true;

            case ObjectExplorerNodeKind.Table:
            case ObjectExplorerNodeKind.SystemTable:
            case ObjectExplorerNodeKind.TemporalTable:
            case ObjectExplorerNodeKind.ExternalTable:
            case ObjectExplorerNodeKind.GraphTable:
            case ObjectExplorerNodeKind.FileTable:
            case ObjectExplorerNodeKind.View:
            case ObjectExplorerNodeKind.Synonym:
            case ObjectExplorerNodeKind.StoredProcedure:
            case ObjectExplorerNodeKind.ScalarFunction:
            case ObjectExplorerNodeKind.TableValuedFunction:
            case ObjectExplorerNodeKind.AggregateFunction:
            case ObjectExplorerNodeKind.DataType:
            case ObjectExplorerNodeKind.TableType:
            case ObjectExplorerNodeKind.Sequence:
            case ObjectExplorerNodeKind.Trigger:
            case ObjectExplorerNodeKind.DisabledTrigger:
                schemaName = node.SchemaName;
                objectName = node.ObjectName ?? string.Empty;
                return !string.IsNullOrWhiteSpace(objectName);

            case ObjectExplorerNodeKind.PrimaryKey:
            case ObjectExplorerNodeKind.UniqueKey:
            case ObjectExplorerNodeKind.ForeignKey:
            case ObjectExplorerNodeKind.CheckConstraint:
            case ObjectExplorerNodeKind.DefaultConstraint:
                objectName = !string.IsNullOrWhiteSpace(node.NodeKey)
                    ? node.NodeKey
                    : node.ObjectName ?? string.Empty;
                return !string.IsNullOrWhiteSpace(objectName);

            default:
                objectName = !string.IsNullOrWhiteSpace(node.ObjectName)
                    ? node.ObjectName
                    : node.NodeKey;
                return !string.IsNullOrWhiteSpace(objectName);
        }
    }

    private static string FormatIdentifier(string identifier, bool surroundWithBrackets)
    {
        if (surroundWithBrackets || NeedsBracketEscaping(identifier))
            return EscapeBracketIdentifier(identifier);
        return identifier;
    }

    private static bool NeedsBracketEscaping(string identifier)
    {
        foreach (var ch in identifier)
        {
            if (char.IsWhiteSpace(ch) || ch == ']')
                return true;
        }
        return false;
    }

    public static string EscapeBracketIdentifier(string identifier) =>
        $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
}
