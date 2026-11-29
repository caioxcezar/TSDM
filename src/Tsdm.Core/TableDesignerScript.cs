using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>Renders Table Designer columns as T-SQL in the layout of DLG-008 §9.</summary>
public static class TableDesignerScript
{
    /// <summary>Filegroup appended to <c>CREATE TABLE</c> until table properties are editable (DLG-008 §9).</summary>
    public const string DefaultFilegroup = "PRIMARY";

    /// <summary>Formats an identifier, bracket-quoting it only when it is not a regular identifier.</summary>
    public static string Identifier(string name) =>
        SqlIdentifierQuoting.FormatForInsertion(name, vocabulary: SqlVocabulary.Latest);

    /// <summary>Default constraint name used for a column default: <c>DF_&lt;table&gt;_&lt;column&gt;</c>.</summary>
    public static string DefaultConstraintName(string tableName, string columnName) =>
        $"DF_{tableName}_{columnName}";

    /// <summary>One column definition, e.g. <c>CustomerId int NOT NULL IDENTITY (1, 1)</c>
    /// (DLG-008 §9, §11 #6).</summary>
    public static string ColumnDefinition(TableDesignerColumn column, string tableName)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        var sb = new StringBuilder(Identifier(column.ColumnName));
        if (column.IsComputed)
        {
            sb.Append(" AS (").Append(column.ComputedFormula).Append(')');
            if (column.IsPersisted)
                sb.Append(" PERSISTED");
            return sb.ToString();
        }

        sb.Append(' ').Append(DataTypeText(column));
        if (column.Collation is { } collation)
            sb.Append(" COLLATE ").Append(collation);
        if (column.IsSparse)
            sb.Append(" SPARSE");
        sb.Append(column.AllowNulls ? " NULL" : " NOT NULL");
        if (column.IsIdentity)
        {
            sb.Append(string.Create(CultureInfo.InvariantCulture,
                $" IDENTITY ({column.IdentitySeed}, {column.IdentityIncrement})"));
        }

        if (column.IsRowGuid)
            sb.Append(" ROWGUIDCOL");
        if (column.DefaultValue.Length > 0)
        {
            sb.Append(" CONSTRAINT ").Append(Identifier(DefaultConstraintName(tableName, column.ColumnName)))
                .Append(" DEFAULT ").Append(column.DefaultValue);
        }

        return sb.ToString();
    }

    /// <summary>The <c>CREATE TABLE</c> statement for the designer's defined columns (DLG-008 §9).</summary>
    public static string CreateTable(TableDesignerModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var sb = new StringBuilder();
        sb.Append("CREATE TABLE ").Append(Identifier(model.SchemaName)).Append('.').Append(Identifier(model.TableName)).Append('\n');
        sb.Append("\t(\n");
        var columns = model.DefinedColumns.Where(column => column.ColumnName.Length > 0).ToArray();
        for (var i = 0; i < columns.Length; i++)
        {
            sb.Append('\t').Append(ColumnDefinition(columns[i], model.TableName));
            sb.Append(i < columns.Length - 1 ? ",\n" : "\n");
        }

        sb.Append("\t)  ON [").Append(DefaultFilegroup).Append("]\n");
        return sb.ToString();
    }

    private static string DataTypeText(TableDesignerColumn column)
    {
        if (column.DataTypeSpec is { IsUserDefined: true } udt)
        {
            var separator = udt.BaseType.IndexOf(TableDesignerDataTypeCatalog.UserDefinedTypeSeparator, StringComparison.Ordinal);
            return separator > 0
                ? $"{Identifier(udt.BaseType[(separator + 1)..])}.{Identifier(udt.BaseType[..separator])}"
                : Identifier(udt.BaseType);
        }

        return column.DataType;
    }
}
