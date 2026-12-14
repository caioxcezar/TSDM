using System.Text;

namespace Tsdm.Core;

/// <summary>One parameter of a stored procedure as read for the Execute Stored Procedure dialog
/// (OE-004 §6.8). <paramref name="DataType"/> is the display and DECLARE type;
/// <paramref name="BaseTypeName"/> is the system type that decides how a typed value is quoted.</summary>
public sealed record ExecuteProcedureParameter(
    string Name,
    string DataType,
    string BaseTypeName,
    bool IsOutput,
    bool IsTableType = false,
    bool HasDefault = false)
{
    /// <summary>Builds a parameter from a <c>sys.all_parameters</c> row; <paramref name="baseTypeName"/> is the
    /// system type of an alias type (null for system types).</summary>
    public static ExecuteProcedureParameter FromCatalog(
        ParameterCatalogEntry entry,
        string? baseTypeName,
        bool isTableType,
        bool hasDefault)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var dataType = entry.IsTypedXml
            ? "xml"
            : ObjectExplorerTableChildren.FormatType(
                entry.TypeName, entry.QualifiedUserType, entry.MaxLength, entry.Precision, entry.Scale, entry.IsTypedXml);
        return new ExecuteProcedureParameter(
            entry.Name,
            dataType,
            string.IsNullOrWhiteSpace(baseTypeName) ? entry.TypeName : baseTypeName,
            entry.IsOutput,
            isTableType,
            hasDefault || entry.HasDefaultValue);
    }
}

/// <summary>Editable dialog row: the parameter plus the Pass Null Value check and the Value text.</summary>
public sealed class ExecuteProcedureParameterValue(ExecuteProcedureParameter parameter)
{
    public ExecuteProcedureParameter Parameter { get; } = parameter ?? throw new ArgumentNullException(nameof(parameter));

    public bool PassNull { get; set; }

    public string Value { get; set; } = string.Empty;

    /// <summary>Table-valued parameters take no typed value: the script declares an empty table variable.</summary>
    public bool CanEditValue => !Parameter.IsTableType && !PassNull;
}

/// <summary>Generates the EXEC batch for the Execute Stored Procedure dialog (OE-004 §6.8).</summary>
public static class ExecuteProcedureScript
{
    /// <summary>Variable that receives the procedure's return code.</summary>
    public const string ReturnValueVariable = "@return_value";

    private const string Indent = "    ";

    /// <summary>System types whose typed value is wrapped in an N'…' literal †.</summary>
    private static readonly HashSet<string> UnicodeTextTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "nchar", "nvarchar", "ntext", "sysname", "xml"
    };

    /// <summary>System types whose typed value is wrapped in a '…' literal †.</summary>
    private static readonly HashSet<string> QuotedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "char", "varchar", "text",
        "date", "time", "datetime", "datetime2", "datetimeoffset", "smalldatetime",
        "uniqueidentifier", "sql_variant", "hierarchyid", "geography", "geometry"
    };

    /// <summary>Formats the literal passed for a parameter, or null when the argument is omitted so the
    /// procedure's default applies (OE-004 §6.8 †): Pass Null Value → <c>NULL</c>; a blank value → omitted;
    /// text, date/time and GUID types → a quoted literal with embedded quotes doubled; other types → the
    /// typed text as is.</summary>
    public static string? FormatValue(ExecuteProcedureParameterValue row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.PassNull)
            return "NULL";
        if (string.IsNullOrEmpty(row.Value))
            return null;

        var escaped = row.Value.Replace("'", "''", StringComparison.Ordinal);
        if (UnicodeTextTypes.Contains(row.Parameter.BaseTypeName))
            return "N'" + escaped + "'";
        if (QuotedTypes.Contains(row.Parameter.BaseTypeName))
            return "'" + escaped + "'";
        return row.Value.Trim();
    }

    /// <summary>Builds the batch: <c>USE</c> the database, declare <c>@return_value</c> and one variable per
    /// output or table-valued parameter, <c>EXEC</c> the procedure with named arguments, then select each
    /// output value and the return value.</summary>
    public static string Build(
        string? databaseName,
        string? schemaName,
        string procedureName,
        IReadOnlyList<ExecuteProcedureParameterValue> rows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        ArgumentNullException.ThrowIfNull(rows);

        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(databaseName))
        {
            sb.Append("USE ").AppendLine(ObjectExplorerCommands.EscapeBracketIdentifier(databaseName));
            sb.AppendLine("GO");
            sb.AppendLine();
        }

        var declared = rows.Where(row => row.Parameter.IsOutput || row.Parameter.IsTableType).ToArray();
        sb.Append("DECLARE ").Append(ReturnValueVariable).Append(" int");
        foreach (var row in declared)
            sb.AppendLine(",").Append(Indent).Append(Indent).Append(row.Parameter.Name).Append(' ').Append(row.Parameter.DataType);
        sb.AppendLine();
        sb.AppendLine();

        var initialized = false;
        foreach (var row in declared.Where(row => row.Parameter.IsOutput && !row.Parameter.IsTableType))
        {
            if (FormatValue(row) is not { } value)
                continue;
            sb.Append("SELECT ").Append(row.Parameter.Name).Append(" = ").AppendLine(value);
            initialized = true;
        }
        if (initialized)
            sb.AppendLine();

        sb.Append("EXEC ").Append(ReturnValueVariable).Append(" = ");
        if (!string.IsNullOrWhiteSpace(schemaName))
            sb.Append(ObjectExplorerCommands.EscapeBracketIdentifier(schemaName)).Append('.');
        sb.Append(ObjectExplorerCommands.EscapeBracketIdentifier(procedureName));

        var arguments = new List<string>();
        foreach (var row in rows)
        {
            var name = row.Parameter.Name;
            if (row.Parameter.IsOutput)
                arguments.Add($"{name} = {name} OUTPUT");
            else if (row.Parameter.IsTableType)
                arguments.Add($"{name} = {name}");
            else if (FormatValue(row) is { } value)
                arguments.Add($"{name} = {value}");
        }
        for (var i = 0; i < arguments.Count; i++)
        {
            sb.AppendLine(i == 0 ? string.Empty : ",");
            sb.Append(Indent).Append(Indent).Append(arguments[i]);
        }
        sb.AppendLine();
        sb.AppendLine();

        foreach (var row in rows.Where(row => row.Parameter.IsOutput))
        {
            var name = row.Parameter.Name;
            sb.Append("SELECT ").Append(name).Append(" AS N'").Append(name.Replace("'", "''", StringComparison.Ordinal)).AppendLine("'");
            sb.AppendLine();
        }

        sb.Append("SELECT 'Return Value' = ").AppendLine(ReturnValueVariable);
        sb.AppendLine();
        sb.AppendLine("GO");
        return sb.ToString();
    }
}
