using System.Text;
using System.Text.RegularExpressions;

namespace Tsdm.Core;

/// <summary>Resolved template SQL and connection target for an Object Explorer "New &lt;Type&gt;..."
/// command (OE-004 §6.4, §6.6–§6.11, §7.5; OE-006 §6, §9).</summary>
public sealed record NewObjectTemplateRequest(
    string CommandName,
    string Sql,
    string? DatabaseName,
    bool IsServerScoped);

/// <summary>Static CREATE templates for Object Explorer "New &lt;Type&gt;..." commands that open a
/// connected query editor instead of a dedicated designer or dialog (OE-004 §6.4, §6.6–§6.11, §7.5;
/// OE-006 §6, §7, §9).</summary>
public static partial class ObjectExplorerNewObjectTemplates
{
    public const string NewViewCommandName = "NewView";
    public const string NewTriggerCommandName = "NewTrigger";
    public const string NewDatabaseTriggerCommandName = "NewDatabaseTrigger";
    public const string NewStatisticsCommandName = "NewStatistics";
    public const string NewClusteredIndexCommandName = "NewClusteredIndex";
    public const string NewNonClusteredIndexCommandName = "NewNonClusteredIndex";
    public const string NewClusteredColumnstoreIndexCommandName = "NewClusteredColumnstoreIndex";
    public const string NewNonClusteredColumnstoreIndexCommandName = "NewNonClusteredColumnstoreIndex";
    public const string NewStoredProcedureCommandName = "NewStoredProcedure";
    public const string NewInlineTableValuedFunctionCommandName = "NewInlineTableValuedFunction";
    public const string NewMultiStatementTableValuedFunctionCommandName = "NewMultiStatementTableValuedFunction";
    public const string NewScalarValuedFunctionCommandName = "NewScalarValuedFunction";
    public const string NewSynonymCommandName = "NewSynonym";
    public const string NewUserDefinedDataTypeCommandName = "NewUserDefinedDataType";
    public const string NewUserDefinedTableTypeCommandName = "NewUserDefinedTableType";
    public const string NewSequenceCommandName = "NewSequence";
    public const string NewServerRoleCommandName = "NewServerRole";
    public const string NewUserCommandName = "NewUser";
    public const string NewDatabaseRoleCommandName = "NewDatabaseRole";
    public const string NewSchemaCommandName = "NewSchema";

    /// <summary>OE-004 §7.5: before P2-003 (Specify Values for Template Parameters, Ctrl+Shift+M)
    /// exists, placeholders in <c>&lt;name, type, default&gt;</c> form are replaced by their plain
    /// example names. Flip this constant once P2-003 lands.</summary>
    public const bool DefaultKeepPlaceholders = false;

    private const string SchemaSlot = "\u001F__TSDM_SCHEMA__\u001F";
    private const string TargetSlot = "\u001F__TSDM_TARGET__\u001F";

    /// <summary>Every Object Explorer "New &lt;Type&gt;..." command handled by a T-SQL editor template.</summary>
    public static IReadOnlyList<string> CommandNames { get; } =
    [
        NewViewCommandName,
        NewTriggerCommandName,
        NewDatabaseTriggerCommandName,
        NewStatisticsCommandName,
        NewClusteredIndexCommandName,
        NewNonClusteredIndexCommandName,
        NewClusteredColumnstoreIndexCommandName,
        NewNonClusteredColumnstoreIndexCommandName,
        NewStoredProcedureCommandName,
        NewInlineTableValuedFunctionCommandName,
        NewMultiStatementTableValuedFunctionCommandName,
        NewScalarValuedFunctionCommandName,
        NewSynonymCommandName,
        NewUserDefinedDataTypeCommandName,
        NewUserDefinedTableTypeCommandName,
        NewSequenceCommandName,
        NewServerRoleCommandName,
        NewUserCommandName,
        NewDatabaseRoleCommandName,
        NewSchemaCommandName
    ];

    private static readonly HashSet<string> KnownCommands = new(CommandNames, StringComparer.Ordinal);

    /// <summary>Returns true when <paramref name="commandName"/> is a template-backed Object Explorer
    /// "New &lt;Type&gt;..." command.</summary>
    public static bool IsKnownCommand(string? commandName) =>
        !string.IsNullOrEmpty(commandName) && KnownCommands.Contains(commandName);

    /// <summary>Returns true when <paramref name="commandName"/> creates a server-scoped object rather
    /// than a database-scoped object (no <c>USE [&lt;db&gt;]</c> batch; connects to default database).</summary>
    public static bool IsServerScoped(string? commandName) =>
        string.Equals(commandName, NewServerRoleCommandName, StringComparison.Ordinal);

    /// <summary>Resolves <c>&lt;name, type, default&gt;</c> template parameter tokens to their plain
    /// example default values (OE-004 §7.5, P2-003).</summary>
    public static string ResolvePlaceholders(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return TemplatePlaceholderPattern().Replace(template, static match => match.Groups[3].Value.Trim());
    }

    /// <summary>Resolves the database name of <paramref name="node"/> by walking up the tree.</summary>
    public static string? ResolveDatabaseName(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (var current = node; current != null; current = current.Parent)
        {
            if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                return current.DatabaseName;
        }
        return null;
    }

    /// <summary>Builds a complete open request (SQL plus target database and scope) for
    /// <paramref name="commandName"/> in the context of <paramref name="node"/>.</summary>
    public static NewObjectTemplateRequest? TryCreateOpenRequest(
        string commandName,
        ObjectExplorerNode node,
        ScriptingSettings? settings = null,
        bool? keepPlaceholders = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        var isServerScoped = IsServerScoped(commandName);
        var databaseName = isServerScoped ? null : ResolveDatabaseName(node);
        var sql = TryBuildTemplate(commandName, node, settings, keepPlaceholders);
        if (string.IsNullOrEmpty(sql))
            return null;

        return new NewObjectTemplateRequest(commandName, sql, databaseName, isServerScoped);
    }

    /// <summary>Builds the template for <paramref name="commandName"/> in the context of the selected
    /// Object Explorer <paramref name="node"/>: its database and, for table-scoped objects (triggers,
    /// indexes, statistics), the owning table or view.</summary>
    public static string? TryBuildTemplate(
        string commandName,
        ObjectExplorerNode node,
        ScriptingSettings? settings = null,
        bool? keepPlaceholders = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        var databaseName = ResolveDatabaseName(node);
        var owner = node.FolderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View
            ? node
            : ObjectExplorerContextMenuBuilder.FindParentTableOrView(node);
        var ownerName = owner == null
            ? null
            : !string.IsNullOrWhiteSpace(owner.ObjectName) ? owner.ObjectName : owner.BaseText;

        return TryBuildTemplate(
            commandName,
            databaseName,
            owner?.SchemaName,
            ownerName,
            owner?.FolderKind == ObjectExplorerFolderKind.View,
            settings,
            keepPlaceholders);
    }

    /// <summary>Builds a T-SQL CREATE template for <paramref name="commandName"/>, or returns null when
    /// the command does not correspond to a template-backed object type. Table-scoped templates use
    /// <paramref name="tableSchema"/>.<paramref name="tableName"/>, or a placeholder table when unknown.</summary>
    public static string? TryBuildTemplate(
        string commandName,
        string? databaseName = null,
        string? tableSchema = null,
        string? tableName = null,
        bool tableIsView = false,
        ScriptingSettings? settings = null,
        bool? keepPlaceholders = null)
    {
        var effectiveSettings = settings ?? ScriptingSettings.Default;
        var preservePlaceholders = keepPlaceholders ?? DefaultKeepPlaceholders;

        var rawBatches = GetTemplateBatches(commandName, tableIsView);
        if (rawBatches == null)
            return null;

        var escapedSchema = !string.IsNullOrWhiteSpace(tableSchema)
            ? ObjectExplorerCommands.EscapeBracketIdentifier(tableSchema)
            : preservePlaceholders
                ? "[<Schema_Name, sysname, dbo>]"
                : "[dbo]";
        var escapedTable = !string.IsNullOrWhiteSpace(tableName)
            ? ObjectExplorerCommands.EscapeBracketIdentifier(tableName)
            : preservePlaceholders
                ? "[<Table_Name, sysname, TableName>]"
                : "[TableName]";
        var escapedTarget = $"{escapedSchema}.{escapedTable}";

        var batches = new List<string>(rawBatches.Length + 1);
        if (!IsServerScoped(commandName)
            && effectiveSettings.ScriptUseDatabase
            && !string.IsNullOrWhiteSpace(databaseName))
        {
            var escapedDb = ObjectExplorerCommands.EscapeBracketIdentifier(databaseName);
            batches.Add($"USE {escapedDb}");
        }

        foreach (var rawBatch in rawBatches)
        {
            var rendered = preservePlaceholders ? rawBatch : ResolvePlaceholders(rawBatch);
            rendered = rendered
                .Replace(SchemaSlot, escapedSchema, StringComparison.Ordinal)
                .Replace(TargetSlot, escapedTarget, StringComparison.Ordinal);
            batches.Add(rendered);
        }

        return JoinBatches(batches, effectiveSettings);
    }

    private static string[]? GetTemplateBatches(string commandName, bool tableIsView) => commandName switch
    {
        NewViewCommandName =>
        [
            "SET ANSI_NULLS ON",
            "SET QUOTED_IDENTIFIER ON",
            """
            CREATE VIEW [<Schema_Name, sysname, dbo>].[<View_Name, sysname, ViewName>]
            AS
            SELECT 1 AS [<Column_Name, sysname, Column1>];
            """
        ],
        NewTriggerCommandName =>
        [
            "SET ANSI_NULLS ON",
            "SET QUOTED_IDENTIFIER ON",
            $"""
            CREATE TRIGGER {SchemaSlot}.[<Trigger_Name, sysname, TriggerName>]
                ON {TargetSlot}
                {(tableIsView ? "INSTEAD OF INSERT" : "AFTER INSERT, UPDATE, DELETE")}
            AS
            BEGIN
                SET NOCOUNT ON;
            END
            """
        ],
        NewDatabaseTriggerCommandName =>
        [
            "SET ANSI_NULLS ON",
            "SET QUOTED_IDENTIFIER ON",
            """
            CREATE TRIGGER [<Trigger_Name, sysname, DatabaseTriggerName>]
                ON DATABASE
                FOR <Event_Type, , DROP_TABLE, ALTER_TABLE>
            AS
            BEGIN
                SET NOCOUNT ON;
            END
            """
        ],
        NewStatisticsCommandName =>
        [
            $"""
            CREATE STATISTICS [<Statistics_Name, sysname, StatisticsName>]
                ON {TargetSlot} ([<Column_Name, sysname, ColumnName>]);
            """
        ],
        NewClusteredIndexCommandName =>
        [
            $"""
            CREATE {(tableIsView ? "UNIQUE CLUSTERED" : "CLUSTERED")} INDEX [<Index_Name, sysname, IndexName>]
                ON {TargetSlot} ([<Column_Name, sysname, ColumnName>] ASC);
            """
        ],
        NewNonClusteredIndexCommandName =>
        [
            $"""
            CREATE NONCLUSTERED INDEX [<Index_Name, sysname, IndexName>]
                ON {TargetSlot} ([<Column_Name, sysname, ColumnName>] ASC);
            """
        ],
        NewClusteredColumnstoreIndexCommandName =>
        [
            $"""
            CREATE CLUSTERED COLUMNSTORE INDEX [<Index_Name, sysname, IndexName>]
                ON {TargetSlot};
            """
        ],
        NewNonClusteredColumnstoreIndexCommandName =>
        [
            $"""
            CREATE NONCLUSTERED COLUMNSTORE INDEX [<Index_Name, sysname, IndexName>]
                ON {TargetSlot} ([<Column_Name, sysname, ColumnName>]);
            """
        ],
        NewStoredProcedureCommandName =>
        [
            "SET ANSI_NULLS ON",
            "SET QUOTED_IDENTIFIER ON",
            """
            CREATE PROCEDURE [<Schema_Name, sysname, dbo>].[<Procedure_Name, sysname, ProcedureName>]
                <@Param1, sysname, @Param1> <Data_Type_For_Param1, , int> = <Default_Value_For_Param1, , 0>
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT <@Param1, sysname, @Param1> AS [Result];
            END
            """
        ],
        NewInlineTableValuedFunctionCommandName =>
        [
            "SET ANSI_NULLS ON",
            "SET QUOTED_IDENTIFIER ON",
            """
            CREATE FUNCTION [<Schema_Name, sysname, dbo>].[<Function_Name, sysname, InlineTableValuedFunctionName>]
            (
                <@Param1, sysname, @Param1> <Data_Type_For_Param1, , int>
            )
            RETURNS TABLE
            AS
            RETURN
            (
                SELECT <@Param1, sysname, @Param1> AS [Result]
            );
            """
        ],
        NewMultiStatementTableValuedFunctionCommandName =>
        [
            "SET ANSI_NULLS ON",
            "SET QUOTED_IDENTIFIER ON",
            """
            CREATE FUNCTION [<Schema_Name, sysname, dbo>].[<Function_Name, sysname, MultiStatementTableValuedFunctionName>]
            (
                <@Param1, sysname, @Param1> <Data_Type_For_Param1, , int>
            )
            RETURNS <@Table_Variable_Name, sysname, @Result> TABLE
            (
                [<Column_Name, sysname, Id>] <Data_Type_For_Column, , int>
            )
            AS
            BEGIN
                INSERT INTO <@Table_Variable_Name, sysname, @Result> ([<Column_Name, sysname, Id>])
                VALUES (<@Param1, sysname, @Param1>);

                RETURN;
            END
            """
        ],
        NewScalarValuedFunctionCommandName =>
        [
            "SET ANSI_NULLS ON",
            "SET QUOTED_IDENTIFIER ON",
            """
            CREATE FUNCTION [<Schema_Name, sysname, dbo>].[<Function_Name, sysname, ScalarValuedFunctionName>]
            (
                <@Param1, sysname, @Param1> <Data_Type_For_Param1, , int>
            )
            RETURNS <Function_Data_Type, , int>
            AS
            BEGIN
                RETURN <@Param1, sysname, @Param1>;
            END
            """
        ],
        NewSynonymCommandName =>
        [
            """
            CREATE SYNONYM [<Schema_Name, sysname, dbo>].[<Synonym_Name, sysname, SynonymName>]
                FOR [<Target_Schema, sysname, dbo>].[<Target_Object, sysname, TargetObject>];
            """
        ],
        NewUserDefinedDataTypeCommandName =>
        [
            """
            CREATE TYPE [<Schema_Name, sysname, dbo>].[<Type_Name, sysname, UserDefinedDataTypeName>]
                FROM <Base_Type, , nvarchar(100)> <Nullability, , NULL>;
            """
        ],
        NewUserDefinedTableTypeCommandName =>
        [
            """
            CREATE TYPE [<Schema_Name, sysname, dbo>].[<Type_Name, sysname, UserDefinedTableTypeName>] AS TABLE
            (
                [<Column_Name, sysname, Id>] <Data_Type, , int> NOT NULL
            );
            """
        ],
        NewSequenceCommandName =>
        [
            """
            CREATE SEQUENCE [<Schema_Name, sysname, dbo>].[<Sequence_Name, sysname, SequenceName>]
                AS <Data_Type, , bigint>
                START WITH <Start_Value, , 1>
                INCREMENT BY <Increment_Value, , 1>;
            """
        ],
        NewServerRoleCommandName =>
        [
            """
            CREATE SERVER ROLE [<Server_Role_Name, sysname, ServerRoleName>];
            """
        ],
        NewUserCommandName =>
        [
            """
            CREATE USER [<User_Name, sysname, UserName>] FOR LOGIN [<Login_Name, sysname, LoginName>]
                WITH DEFAULT_SCHEMA = [<Default_Schema, sysname, dbo>];
            """
        ],
        NewDatabaseRoleCommandName =>
        [
            """
            CREATE ROLE [<Role_Name, sysname, DatabaseRoleName>];
            """
        ],
        NewSchemaCommandName =>
        [
            """
            CREATE SCHEMA [<Schema_Name, sysname, SchemaName>];
            """
        ],
        _ => null
    };

    private static string JoinBatches(IEnumerable<string> batches, ScriptingSettings settings)
    {
        var separator = string.IsNullOrWhiteSpace(settings.BatchSeparator)
            ? BatchSplitter.DefaultSeparator
            : settings.BatchSeparator.Trim();
        var text = new StringBuilder();
        foreach (var batch in batches)
        {
            var body = batch.ReplaceLineEndings("\n").Trim('\n');
            if (body.Trim().Length == 0)
                continue;
            if (text.Length > 0)
                text.Append('\n');
            text.Append(body).Append('\n');
            if (settings.DelimitStatements)
                text.Append(separator).Append('\n');
        }
        return text.ToString();
    }

    [GeneratedRegex(@"<([^<>,\r\n]+),([^<>,\r\n]*),([^<>\r\n]*)>", RegexOptions.CultureInvariant)]
    private static partial Regex TemplatePlaceholderPattern();
}
