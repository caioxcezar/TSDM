using System.Text;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Column metadata extracted from SMO for DML template generation (OE-006 §9).</summary>
public sealed record SmoTemplateColumn(
    string Name,
    string TypeDisplay,
    bool IsIdentity = false,
    bool IsComputed = false,
    bool IsRowVersion = false,
    bool IsGeneratedAlways = false)
{
    /// <summary>True when a column accepts explicit values in INSERT and UPDATE statements.</summary>
    public bool IsWritable => !IsIdentity && !IsComputed && !IsRowVersion && !IsGeneratedAlways;
}

/// <summary>Parameter metadata extracted from SMO for EXECUTE and function SELECT templates (OE-006 §9).</summary>
public sealed record SmoTemplateParameter(
    string Name,
    string TypeDisplay,
    bool IsOutput = false,
    bool IsReadOnly = false);

/// <summary>Builds DML (SELECT, INSERT, UPDATE, DELETE) and EXECUTE T-SQL templates from SMO metadata
/// (OE-006 §7, §9, §11 #7–#9, #12, #14).</summary>
public static class SmoTemplateGenerator
{
    /// <summary>Quotes a SQL Server identifier with brackets, doubling embedded <c>]</c> characters.</summary>
    public static string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    /// <summary>Formats a schema-qualified or unqualified bracket-quoted object name.</summary>
    public static string QuoteObjectName(string? schemaName, string objectName, bool schemaQualify = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(objectName);
        if (schemaQualify && !string.IsNullOrWhiteSpace(schemaName))
            return $"{QuoteIdentifier(schemaName)}.{QuoteIdentifier(objectName)}";
        return QuoteIdentifier(objectName);
    }

    /// <summary>Normalizes a T-SQL parameter name so it always starts with <c>@</c>.</summary>
    public static string NormalizeParameterName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return name.StartsWith('@') ? name : "@" + name;
    }

    /// <summary>Formats an SMO <see cref="DataType"/> into a T-SQL type declaration suitable for
    /// <c>DECLARE</c> statements and template placeholders.</summary>
    public static string FormatDataType(DataType dataType)
    {
        ArgumentNullException.ThrowIfNull(dataType);

        return dataType.SqlDataType switch
        {
            SqlDataType.VarChar => dataType.MaximumLength < 0 ? "varchar(max)" : $"varchar({dataType.MaximumLength})",
            SqlDataType.VarCharMax => "varchar(max)",
            SqlDataType.NVarChar => dataType.MaximumLength < 0 ? "nvarchar(max)" : $"nvarchar({dataType.MaximumLength})",
            SqlDataType.NVarCharMax => "nvarchar(max)",
            SqlDataType.Char => $"char({dataType.MaximumLength})",
            SqlDataType.NChar => $"nchar({dataType.MaximumLength})",
            SqlDataType.Binary => $"binary({dataType.MaximumLength})",
            SqlDataType.VarBinary => dataType.MaximumLength < 0 ? "varbinary(max)" : $"varbinary({dataType.MaximumLength})",
            SqlDataType.VarBinaryMax => "varbinary(max)",
            SqlDataType.Decimal => $"decimal({dataType.NumericPrecision},{dataType.NumericScale})",
            SqlDataType.Numeric => $"numeric({dataType.NumericPrecision},{dataType.NumericScale})",
            SqlDataType.DateTime2 => $"datetime2({dataType.NumericScale})",
            SqlDataType.DateTimeOffset => $"datetimeoffset({dataType.NumericScale})",
            SqlDataType.Time => $"time({dataType.NumericScale})",
            SqlDataType.Float => dataType.NumericPrecision is > 0 and not 53
                ? $"float({dataType.NumericPrecision})"
                : "float",
            SqlDataType.SysName => "sysname",
            SqlDataType.Timestamp => "timestamp",
            SqlDataType.Variant => "sql_variant",
            SqlDataType.UserDefinedDataType or SqlDataType.UserDefinedTableType or SqlDataType.UserDefinedType =>
                FormatUserDefinedType(dataType),
            _ => string.IsNullOrWhiteSpace(dataType.Name) ? dataType.SqlDataType.ToString().ToLowerInvariant() : dataType.Name
        };
    }

    /// <summary>Extracts template column metadata from an SMO <see cref="Column"/>.</summary>
    public static SmoTemplateColumn ExtractColumn(Column column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new SmoTemplateColumn(
            Name: column.Name,
            TypeDisplay: FormatDataType(column.DataType),
            IsIdentity: column.Identity,
            IsComputed: column.Computed,
            IsRowVersion: column.DataType.SqlDataType == SqlDataType.Timestamp,
            IsGeneratedAlways: column.GeneratedAlwaysType != GeneratedAlwaysType.None);
    }

    /// <summary>Extracts template parameter metadata from an SMO <see cref="StoredProcedureParameter"/>.</summary>
    public static SmoTemplateParameter ExtractParameter(StoredProcedureParameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        return new SmoTemplateParameter(
            Name: NormalizeParameterName(parameter.Name),
            TypeDisplay: FormatDataType(parameter.DataType),
            IsOutput: parameter.IsOutputParameter,
            IsReadOnly: parameter.IsReadOnly);
    }

    /// <summary>Extracts template parameter metadata from an SMO <see cref="UserDefinedFunctionParameter"/>.</summary>
    public static SmoTemplateParameter ExtractParameter(UserDefinedFunctionParameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        return new SmoTemplateParameter(
            Name: NormalizeParameterName(parameter.Name),
            TypeDisplay: FormatDataType(parameter.DataType),
            IsOutput: false,
            IsReadOnly: parameter.IsReadOnly);
    }

    /// <summary>Generates a <c>SELECT</c> template for a table or view (OE-006 §9, §11 #7).</summary>
    public static string GenerateSelect(
        string databaseName,
        string? schemaName,
        string objectName,
        IReadOnlyList<SmoTemplateColumn> columns,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(settings);

        string target = QuoteObjectName(schemaName, objectName, settings.SchemaQualify);
        var body = new StringBuilder();
        AppendSelectColumns(body, columns);
        body.Append("  FROM ").Append(target);

        return Assemble(databaseName, body.ToString(), settings);
    }

    /// <summary>Generates a <c>SELECT</c> template for a scalar user-defined function (OE-006 §5, §9).</summary>
    public static string GenerateSelectScalarFunction(
        string databaseName,
        string? schemaName,
        string functionName,
        IReadOnlyList<SmoTemplateParameter> parameters,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(settings);

        // SQL Server requires schema qualification when invoking scalar UDFs.
        string target = QuoteObjectName(schemaName, functionName, schemaQualify: true);
        var body = new StringBuilder();
        body.Append("SELECT ").Append(target).Append(' ');
        AppendFunctionArguments(body, parameters);

        return Assemble(databaseName, body.ToString(), settings);
    }

    /// <summary>Generates a <c>SELECT</c> template for a table-valued user-defined function (OE-006 §5, §9).</summary>
    public static string GenerateSelectTableValuedFunction(
        string databaseName,
        string? schemaName,
        string functionName,
        IReadOnlyList<SmoTemplateColumn> columns,
        IReadOnlyList<SmoTemplateParameter> parameters,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(settings);

        string target = QuoteObjectName(schemaName, functionName, settings.SchemaQualify);
        var body = new StringBuilder();
        AppendSelectColumns(body, columns);
        body.Append("  FROM ").Append(target).Append(' ');
        AppendFunctionArguments(body, parameters);

        return Assemble(databaseName, body.ToString(), settings);
    }

    /// <summary>Generates an <c>INSERT</c> template for a table or view, omitting identity, computed,
    /// rowversion and generated-always columns (OE-006 §9, §11 #8).</summary>
    public static string GenerateInsert(
        string databaseName,
        string? schemaName,
        string objectName,
        IReadOnlyList<SmoTemplateColumn> columns,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(settings);

        string target = QuoteObjectName(schemaName, objectName, settings.SchemaQualify);
        var writable = columns.Where(c => c.IsWritable).ToList();
        var body = new StringBuilder();

        if (writable.Count == 0)
        {
            body.Append("INSERT INTO ").Append(target).Append(" DEFAULT VALUES");
            return Assemble(databaseName, body.ToString(), settings);
        }

        body.Append("INSERT INTO ").Append(target).Append('\n');
        for (int i = 0; i < writable.Count; i++)
        {
            string prefix = i == 0 ? "           (" : "           ,";
            string suffix = i == writable.Count - 1 ? ")" : string.Empty;
            body.Append(prefix).Append(QuoteIdentifier(writable[i].Name)).Append(suffix).Append('\n');
        }

        body.Append("     VALUES\n");
        for (int i = 0; i < writable.Count; i++)
        {
            string prefix = i == 0 ? "           (" : "           ,";
            string suffix = i == writable.Count - 1 ? ")" : string.Empty;
            body.Append(prefix)
                .Append('<').Append(writable[i].Name).Append(", ").Append(writable[i].TypeDisplay).Append(",>")
                .Append(suffix);
            if (i < writable.Count - 1)
                body.Append('\n');
        }

        return Assemble(databaseName, body.ToString(), settings);
    }

    /// <summary>Generates an <c>UPDATE</c> template for a table or view, omitting non-writable columns
    /// (OE-006 §9).</summary>
    public static string GenerateUpdate(
        string databaseName,
        string? schemaName,
        string objectName,
        IReadOnlyList<SmoTemplateColumn> columns,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(settings);

        string target = QuoteObjectName(schemaName, objectName, settings.SchemaQualify);
        var writable = columns.Where(c => c.IsWritable).ToList();
        var body = new StringBuilder();
        body.Append("UPDATE ").Append(target).Append('\n');

        if (writable.Count == 0)
        {
            body.Append("   SET <Column Name, sysname,> = <Value,,>\n");
        }
        else
        {
            for (int i = 0; i < writable.Count; i++)
            {
                string prefix = i == 0 ? "   SET " : "      ,";
                body.Append(prefix)
                    .Append(QuoteIdentifier(writable[i].Name))
                    .Append(" = <").Append(writable[i].Name).Append(", ").Append(writable[i].TypeDisplay).Append(",>\n");
            }
        }

        body.Append(" WHERE <Search Conditions,,>");
        return Assemble(databaseName, body.ToString(), settings);
    }

    /// <summary>Generates a <c>DELETE</c> template for a table or view (OE-006 §9).</summary>
    public static string GenerateDelete(
        string databaseName,
        string? schemaName,
        string objectName,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentNullException.ThrowIfNull(settings);

        string target = QuoteObjectName(schemaName, objectName, settings.SchemaQualify);
        string body = $"DELETE FROM {target}\n      WHERE <Search Conditions,,>";
        return Assemble(databaseName, body, settings);
    }

    /// <summary>Generates an <c>EXECUTE</c> template for a stored procedure, declaring <c>@RC</c> and
    /// every parameter and passing each parameter to <c>EXECUTE</c> (OE-006 §9, §11 #9).</summary>
    public static string GenerateExecute(
        string databaseName,
        string? schemaName,
        string procedureName,
        IReadOnlyList<SmoTemplateParameter> parameters,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(settings);

        string target = QuoteObjectName(schemaName, procedureName, settings.SchemaQualify);
        var body = new StringBuilder();
        body.Append("DECLARE @RC int\n");

        foreach (var param in parameters)
        {
            body.Append("DECLARE ")
                .Append(NormalizeParameterName(param.Name))
                .Append(' ')
                .Append(param.TypeDisplay)
                .Append('\n');
        }

        body.Append("\n-- TODO: Set parameter values here.\n\n");
        body.Append("EXECUTE @RC = ").Append(target);

        for (int i = 0; i < parameters.Count; i++)
        {
            string prefix = i == 0 ? "\n   " : "\n  ,";
            body.Append(prefix).Append(NormalizeParameterName(parameters[i].Name));
            if (parameters[i].IsOutput)
                body.Append(" OUTPUT");
        }

        return Assemble(databaseName, body.ToString(), settings);
    }

    private static void AppendSelectColumns(StringBuilder body, IReadOnlyList<SmoTemplateColumn> columns)
    {
        if (columns.Count == 0)
        {
            body.Append("SELECT *\n");
            return;
        }

        for (int i = 0; i < columns.Count; i++)
        {
            string prefix = i == 0 ? "SELECT " : "      ,";
            body.Append(prefix).Append(QuoteIdentifier(columns[i].Name)).Append('\n');
        }
    }

    private static void AppendFunctionArguments(StringBuilder body, IReadOnlyList<SmoTemplateParameter> parameters)
    {
        if (parameters.Count == 0)
        {
            body.Append("()");
            return;
        }

        body.Append("(\n");
        for (int i = 0; i < parameters.Count; i++)
        {
            string prefix = i == 0 ? "   " : "  ,";
            string suffix = i == parameters.Count - 1 ? ")" : "\n";
            body.Append(prefix)
                .Append('<').Append(NormalizeParameterName(parameters[i].Name)).Append(", ").Append(parameters[i].TypeDisplay).Append(",>")
                .Append(suffix);
        }
    }

    private static string FormatUserDefinedType(DataType dataType)
    {
        if (string.Equals(dataType.Name, "sysname", StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(dataType.Schema) || string.Equals(dataType.Schema, "sys", StringComparison.OrdinalIgnoreCase)))
        {
            return "sysname";
        }

        return QuoteObjectName(dataType.Schema, dataType.Name, schemaQualify: !string.IsNullOrWhiteSpace(dataType.Schema));
    }

    private static string Assemble(string databaseName, string body, ScriptingSettings settings)
    {
        var batches = new List<string>(2);
        if (settings.ScriptUseDatabase)
            batches.Add($"USE {QuoteIdentifier(databaseName)}");
        batches.Add(body);
        return ScriptAssembler.Join(batches, settings);
    }
}
