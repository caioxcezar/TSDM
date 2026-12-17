using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>Renders Table Designer columns as T-SQL in the layout of DLG-008 §9.</summary>
public static partial class TableDesignerScript
{
    /// <summary>Formats the planned batches as a transaction for use in the SQL editor.</summary>
    public static string FormatPreview(string database, IReadOnlyList<string> batches)
    {
        if (batches.Count == 0)
            return string.Empty;

        var script = new StringBuilder();
        script.Append("USE ").Append(DelimitedIdentifier(database)).AppendLine(";");
        script.AppendLine("""
            SET XACT_ABORT ON;
            SET QUOTED_IDENTIFIER ON;
            SET ARITHABORT ON;
            SET NUMERIC_ROUNDABORT OFF;
            SET CONCAT_NULL_YIELDS_NULL ON;
            SET ANSI_NULLS ON;
            SET ANSI_PADDING ON;
            SET ANSI_WARNINGS ON;

            BEGIN TRY
                BEGIN TRANSACTION;
            """);
        foreach (var batch in batches)
        {
            // Trigger creation can require SET options to persist across the planned batches.
            if (batch.StartsWith("SET ANSI_NULLS ", StringComparison.Ordinal))
                script.AppendLine(batch.TrimEnd());
            else
                script.Append("    EXEC sys.sp_executesql ").Append(UnicodeLiteral(batch.TrimEnd())).AppendLine(";");
        }
        script.AppendLine("""
                COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
                THROW;
            END CATCH;
            """);
        return script.ToString();
    }

    /// <summary>Filegroup appended to <c>CREATE TABLE</c> until table properties are editable (DLG-008 §9).</summary>
    public const string DefaultFilegroup = "PRIMARY";

    /// <summary>Formats an identifier, bracket-quoting it only when it is not a regular identifier.</summary>
    public static string Identifier(string name) =>
        name.StartsWith('@') || name.StartsWith('#') ? DelimitedIdentifier(name)
            : SqlIdentifierQuoting.FormatForInsertion(name, vocabulary: SqlVocabulary.Latest);

    private static string DelimitedIdentifier(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    /// <summary>Default constraint name used for a column default: <c>DF_&lt;table&gt;_&lt;column&gt;</c>.</summary>
    public static string DefaultConstraintName(string tableName, string columnName) =>
        $"DF_{tableName}_{columnName}";

    /// <summary>One column definition, e.g. <c>CustomerId int NOT NULL IDENTITY (1, 1)</c>
    /// (DLG-008 §9, §11 #6).</summary>
    public static string ColumnDefinition(TableDesignerColumn column, string tableName)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return ColumnDefinitionWithDefault(column, DefaultConstraintName(tableName, column.ColumnName));
    }

    private static string ColumnDefinitionWithDefault(TableDesignerColumn column, string? defaultConstraint)
    {
        var sb = new StringBuilder(Identifier(column.ColumnName));
        if (column.IsComputed)
        {
            sb.Append(" AS (").Append(column.ComputedFormula).Append(')');
            if (column.IsPersisted)
                sb.Append(" PERSISTED");
            return sb.ToString();
        }

        sb.Append(' ').Append(TypeAndCollation(column));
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
            if (defaultConstraint is not null)
                sb.Append(" CONSTRAINT ").Append(Identifier(defaultConstraint));
            sb.Append(" DEFAULT ").Append(column.DefaultValue);
        }

        return sb.ToString();
    }

    /// <summary>The <c>CREATE TABLE</c> statement for the designer's defined columns (DLG-008 §9).</summary>
    public static string CreateTable(TableDesignerModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var sb = new StringBuilder();
        sb.Append("CREATE TABLE ").Append(QualifiedName(model)).Append('\n');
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

    /// <summary>Primary key constraint name: <c>PK_&lt;table&gt;</c> (DLG-008 §6 Indexes/Keys, §9).</summary>
    public static string PrimaryKeyConstraintName(string tableName) => $"PK_{tableName}";

    /// <summary>The primary key statement for the designer's key columns, or null without a key (DLG-008 §9).</summary>
    public static string? AddPrimaryKey(TableDesignerModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var columns = model.PrimaryKeyColumns;
        if (columns.Count == 0)
            return null;

        return $"ALTER TABLE {QualifiedName(model)} ADD CONSTRAINT {Identifier(PrimaryKeyConstraintName(model.TableName))} " +
               $"PRIMARY KEY CLUSTERED ({string.Join(", ", columns.Select(column => Identifier(column.ColumnName)))})\n";
    }

    /// <summary>The <c>MS_Description</c> extended property statement for one column (DLG-008 §5 Description).</summary>
    public static string AddColumnDescription(TableDesignerModel model, TableDesignerColumn column)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(column);
        return "EXECUTE sp_addextendedproperty N'MS_Description', " +
               $"{UnicodeLiteral(column.Description)}, N'SCHEMA', {UnicodeLiteral(model.SchemaName)}, " +
               $"N'TABLE', {UnicodeLiteral(model.TableName)}, N'COLUMN', {UnicodeLiteral(column.ColumnName)}\n";
    }

    /// <summary>The batches that create a new table: <c>CREATE TABLE</c>, then the primary key and column
    /// descriptions, each as its own batch (DLG-008 §7 New table, §9, §11 #7).</summary>
    public static IReadOnlyList<string> NewTableBatches(TableDesignerModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var batches = new List<string> { CreateTable(model) };
        if (!model.HasEditedPrimaryKey && AddPrimaryKey(model) is { } primaryKey)
            batches.Add(primaryKey);
        AddEditedIndexesAndChecks(model, batches);
        foreach (var column in model.DefinedColumns)
        {
            if (column.ColumnName.Length > 0 && column.Description.Length > 0)
                batches.Add(AddColumnDescription(model, column));
        }

        AddRelationshipChanges(model, batches);
        return batches;
    }

    /// <summary>The new-table script in the reference layout, batches separated by <c>GO</c> (DLG-008 §9).</summary>
    public static string NewTableScript(TableDesignerModel model) =>
        string.Concat(NewTableBatches(model).Select(batch => batch + "GO\n"));

    private static string QualifiedName(TableDesignerModel model) =>
        $"{Identifier(model.SchemaName)}.{Identifier(model.TableName)}";

    private static string UnicodeLiteral(string value) => $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";

    private static string TypeAndCollation(TableDesignerColumn column) =>
        column.Collation is { } collation
            ? $"{DataTypeText(column)} COLLATE {Identifier(collation)}"
            : DataTypeText(column);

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
