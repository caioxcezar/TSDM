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
