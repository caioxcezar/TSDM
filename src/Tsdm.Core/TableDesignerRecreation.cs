namespace Tsdm.Core;

/// <summary>Why the designer cannot rebuild a table without losing part of its definition (DLG-008 §7 Save 3).</summary>
public enum TableDesignerRecreationBlocker
{
    None,
    Partitioned,
    UnsupportedIndex,
    FullTextIndex,
    ChangeTracking,
    Replication,
    UnscriptableTrigger,
    BoundDefaultOrRule,
    SchemaBoundReference
}

/// <summary>A key, included column or index key column, by its current name.</summary>
public sealed record TableDesignerIndexColumn(string Name, bool IsDescending = false, bool IsIncluded = false);

/// <summary>A rowstore index, primary key or unique constraint on the table.</summary>
public sealed record TableDesignerIndexDefinition(
    string Name,
    IReadOnlyList<TableDesignerIndexColumn> Columns,
    bool IsPrimaryKey = false,
    bool IsUniqueConstraint = false,
    bool IsUnique = false,
    bool IsClustered = false,
    string? Filter = null,
    int FillFactor = 0,
    bool IsPadded = false,
    bool IgnoreDuplicateKeys = false,
    bool AllowRowLocks = true,
    bool AllowPageLocks = true,
    bool IsDisabled = false,
    string? DataSpace = null,
    string Compression = TableDesignerRecreationSource.NoCompression,
    bool StatisticsNoRecompute = false,
    string Description = "");

/// <summary>A check constraint on the table, with its stored definition.</summary>
public sealed record TableDesignerCheckConstraint(
    string Name,
    string Definition,
    bool IsDisabled = false,
    bool IsNotTrusted = false,
    bool IsNotForReplication = false,
    string Description = "");

/// <summary>A foreign key on the table or one that references it.</summary>
public sealed record TableDesignerForeignKey(
    string Name,
    string ParentSchema,
    string ParentTable,
    IReadOnlyList<string> Columns,
    string ReferencedSchema,
    string ReferencedTable,
    IReadOnlyList<string> ReferencedColumns,
    string DeleteAction = "NO_ACTION",
    string UpdateAction = "NO_ACTION",
    bool IsDisabled = false,
    bool IsNotTrusted = false,
    bool IsNotForReplication = false,
    string Description = "");

/// <summary>A First or Last firing order for one trigger event, e.g. (<c>First</c>, <c>INSERT</c>).</summary>
public sealed record TableDesignerTriggerOrder(string Order, string Event);

/// <summary>A T-SQL DML trigger and the SET options it was created with.</summary>
public sealed record TableDesignerTrigger(
    string Name,
    string Definition,
    bool IsDisabled = false,
    bool UsesAnsiNulls = true,
    bool UsesQuotedIdentifier = true,
    IReadOnlyList<TableDesignerTriggerOrder>? Orders = null);

/// <summary>An object or column permission, where <see cref="State"/> is GRANT, DENY or GRANT_WITH_GRANT_OPTION.</summary>
public sealed record TableDesignerPermission(string State, string Permission, string Grantee, string? Column = null);

/// <summary>An extended property on the table or one of its columns, indexes, constraints or triggers.</summary>
public sealed record TableDesignerExtendedProperty(
    string Schema,
    string Table,
    string Name,
    string? Value,
    string? Level2Type = null,
    string? Level2Name = null);

/// <summary>What a rebuild must recreate around the table's columns (DLG-008 §7 Save 3, §9 Re-creation).</summary>
public sealed record TableDesignerRecreationSource(
    TableDesignerRecreationBlocker Blocker = TableDesignerRecreationBlocker.None,
    string? DataSpace = null,
    string Compression = TableDesignerRecreationSource.NoCompression,
    string LockEscalation = TableDesignerRecreationSource.DefaultLockEscalation,
    IReadOnlyList<TableDesignerIndexDefinition>? Indexes = null,
    IReadOnlyList<TableDesignerCheckConstraint>? CheckConstraints = null,
    IReadOnlyList<TableDesignerForeignKey>? ForeignKeys = null,
    IReadOnlyList<TableDesignerTrigger>? Triggers = null,
    IReadOnlyList<TableDesignerPermission>? Permissions = null,
    IReadOnlyList<TableDesignerExtendedProperty>? ExtendedProperties = null)
{
    public const string NoCompression = "NONE";
    public const string DefaultLockEscalation = "TABLE";

    /// <summary>The prefix of the table that receives the data before it takes the original name.</summary>
    public const string TemporaryTablePrefix = "Tmp_";
}
