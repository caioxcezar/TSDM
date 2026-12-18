using System.Globalization;

namespace Tsdm.Core;

/// <summary>Folder types that share one Object Explorer Details column and sort choice (OE-008 §5 Columns).</summary>
public enum ObjectExplorerDetailsFolderType
{
    Generic,
    Databases,
    Tables,
    Views,
    StoredProcedures,
    Columns,
    Indexes,
    Logins,
    Users
}

/// <summary>One column the Object Explorer Details list can show. <paramref name="Id"/> is stable and
/// persisted; <paramref name="LabelKey"/> is the ResX key of the header text.</summary>
public sealed record ObjectExplorerDetailsColumn(string Id, string LabelKey, bool IsDefault);

/// <summary>Persisted display choice for one folder type (OE-008 §5 Columns, §7.3).</summary>
public sealed record ObjectExplorerDetailsViewState(string[] Columns, string SortColumn, bool SortDescending);

/// <summary>One row of optional column values read for the children of a folder (OE-008 §9). Rows match
/// list items by <paramref name="ObjectId"/> when it is set, otherwise by <paramref name="Name"/>.</summary>
public sealed record ObjectExplorerDetailsRow(string Name, int? ObjectId, IReadOnlyDictionary<string, object?> Values);

/// <summary>What the Object Explorer Details property pane shows (OE-008 §7.5).</summary>
public enum ObjectExplorerDetailsPaneKind
{
    /// <summary>No folder is shown.</summary>
    Empty,

    /// <summary>No row is selected: the current folder and its item count.</summary>
    Summary,

    /// <summary>One row is selected: its properties.</summary>
    Single,

    /// <summary>Several rows are selected: only their count.</summary>
    Multiple,

    /// <summary>The result count while the search view is displayed.</summary>
    Search
}

/// <summary>One name/value line of the property pane. <paramref name="LabelKey"/> is the ResX key of the name.</summary>
public sealed record ObjectExplorerDetailsProperty(string Id, string LabelKey, string Value);

/// <summary>Property pane content (OE-008 §4, §7.5). <paramref name="Node"/> is the selected row for
/// <see cref="ObjectExplorerDetailsPaneKind.Single"/> and the current folder for
/// <see cref="ObjectExplorerDetailsPaneKind.Summary"/>; <paramref name="Count"/> is the folder's item count or
/// the number of selected rows.</summary>
public sealed record ObjectExplorerDetailsPane(
    ObjectExplorerDetailsPaneKind Kind,
    ObjectExplorerNode? Node,
    int Count,
    IReadOnlyList<ObjectExplorerDetailsProperty> Properties)
{
    public static ObjectExplorerDetailsPane Empty { get; } = new(ObjectExplorerDetailsPaneKind.Empty, null, 0, []);

    /// <summary>Clipboard text for property pane copy commands (OE-008 §6, §8): the value, or the name and the
    /// value separated by a tab; several properties go on separate lines.</summary>
    public static string FormatForCopy(IEnumerable<(string Name, string Value)> properties, bool withNames)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return string.Join(Environment.NewLine,
            properties.Select(property => withNames ? property.Name + "\t" + property.Value : property.Value));
    }
}

/// <summary>Default and optional columns per folder type (OE-008 §5 Columns; C-OED-HEADER; OQ-016).</summary>
public static class ObjectExplorerDetailsColumns
{
    public const string Name = "name";
    public const string Schema = "schema";
    public const string CreateDate = "createDate";
    public const string Owner = "owner";
    public const string RowCount = "rowCount";

    private static readonly Dictionary<ObjectExplorerDetailsFolderType, ObjectExplorerDetailsColumn[]> Catalog = new()
    {
        [ObjectExplorerDetailsFolderType.Generic] = Build([Name], []),
        [ObjectExplorerDetailsFolderType.Columns] = Build([Name], []),
        [ObjectExplorerDetailsFolderType.Databases] = Build(
            [Name, "recoveryModel", "compatibilityLevel", "collation", Owner, "containmentType"],
            ["dateCreated", "id", "lastBackupDate", "lastLogBackupDate", "sizeMb", "spaceAvailableKb",
             "dataSpaceUsedKb", "indexSpaceUsedKb", "systemDatabase", "readOnly", "defaultFileGroup",
             "primaryFilePath", "caseSensitive", "ownershipChaining", "trustworthyEnabled", "brokerEnabled",
             "fullTextEnabled", "autoCloseEnabled", "autoShrinkEnabled", "autoCreateStatisticsEnabled",
             "autoUpdateStatisticsEnabled", "ansiNullDefault", "ansiNullEnabled", "ansiPaddingEnabled",
             "ansiWarningsEnabled", "arithabortEnabled", "quotedIdentifiers", "guid"]),
        [ObjectExplorerDetailsFolderType.Tables] = Build(
            [Name, Schema, CreateDate],
            ["systemObject", RowCount, "dataSpaceUsedKb", "indexSpaceUsedKb", "fileGroup", Owner, "replicated",
             "memoryOptimized", "durability", "isPartitioned", "hasCompressedPartitions"]),
        [ObjectExplorerDetailsFolderType.Views] = Build(
            [Name, Schema, CreateDate, Owner],
            ["dateLastModified", "encrypted"]),
        [ObjectExplorerDetailsFolderType.StoredProcedures] = Build(
            [Name, Schema, CreateDate, Owner],
            ["dateLastModified", "markedForReplication", "encrypted", "systemObject", "recompile",
             "nativelyCompiled", "schemaBound", "assemblyName", "className"]),
        [ObjectExplorerDetailsFolderType.Indexes] = Build(
            [Name],
            ["fileGroup", "fillFactor", "indexType", "systemNamed", "unique", "spaceUsedKb", "memoryOptimized",
             "isPartitioned", "hasCompressedPartitions", "compressionDelay"]),
        [ObjectExplorerDetailsFolderType.Logins] = Build(
            [Name, CreateDate],
            ["defaultDatabase", "disabled", "locked", "passwordExpired", "systemObject", "loginType",
             "windowsLoginAccessType"]),
        [ObjectExplorerDetailsFolderType.Users] = Build(
            [Name, Schema, CreateDate],
            ["login", "loginType", "dateLastModified", "defaultSchema"])
    };

    /// <summary>Columns offered for <paramref name="type"/> in check-list order; defaults come first.</summary>
    public static IReadOnlyList<ObjectExplorerDetailsColumn> For(ObjectExplorerDetailsFolderType type) => Catalog[type];

    /// <summary>The folder type whose column choice applies to the children of <paramref name="node"/>.
    /// Function folders share the Stored Procedures columns (OE-008 §5 †).</summary>
    public static ObjectExplorerDetailsFolderType ResolveFolderType(ObjectExplorerNode? node) => node?.FolderKind switch
    {
        ObjectExplorerFolderKind.Databases or ObjectExplorerFolderKind.SystemDatabases
            or ObjectExplorerFolderKind.DatabaseSnapshots => ObjectExplorerDetailsFolderType.Databases,
        ObjectExplorerFolderKind.Tables or ObjectExplorerFolderKind.SystemTables or ObjectExplorerFolderKind.FileTables
            or ObjectExplorerFolderKind.ExternalTables or ObjectExplorerFolderKind.GraphTables =>
            ObjectExplorerDetailsFolderType.Tables,
        ObjectExplorerFolderKind.Views or ObjectExplorerFolderKind.SystemViews => ObjectExplorerDetailsFolderType.Views,
        ObjectExplorerFolderKind.StoredProcedures or ObjectExplorerFolderKind.SystemStoredProcedures
            or ObjectExplorerFolderKind.TableValuedFunctions or ObjectExplorerFolderKind.ScalarValuedFunctions
            or ObjectExplorerFolderKind.AggregateFunctions => ObjectExplorerDetailsFolderType.StoredProcedures,
        ObjectExplorerFolderKind.Columns => ObjectExplorerDetailsFolderType.Columns,
        ObjectExplorerFolderKind.Indexes => ObjectExplorerDetailsFolderType.Indexes,
        ObjectExplorerFolderKind.Logins => ObjectExplorerDetailsFolderType.Logins,
        ObjectExplorerFolderKind.Users => ObjectExplorerDetailsFolderType.Users,
        _ => ObjectExplorerDetailsFolderType.Generic
    };

    /// <summary>The default view: default columns, sorted by Name ascending (OE-008 §6 Reset View).</summary>
    public static ObjectExplorerDetailsViewState DefaultState(ObjectExplorerDetailsFolderType type) =>
        new([.. Catalog[type].Where(column => column.IsDefault).Select(column => column.Id)], Name, false);

    /// <summary>Settings key segment for <paramref name="type"/>.</summary>
    public static string SettingsKey(ObjectExplorerDetailsFolderType type) =>
        type.ToString().ToLowerInvariant();

    /// <summary>Formats a column value for display. Dates and numbers use the culture in effect when TSDM
    /// started (OE-008 §7.8, §10).</summary>
    public static string Format(object? value) => value switch
    {
        null or DBNull => string.Empty,
        bool flag => flag ? bool.TrueString : bool.FalseString,
        DateTime date => date.ToString("d", CultureInfo.CurrentCulture),
        DateTimeOffset date => date.ToString("d", CultureInfo.CurrentCulture),
        decimal number => number.ToString("0.00", CultureInfo.CurrentCulture),
        double number => number.ToString("0.00", CultureInfo.CurrentCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
        _ => value.ToString() ?? string.Empty
    };

    /// <summary>Formats a value for the property pane: like <see cref="Format"/>, but dates include the time
    /// (OE-008 §4 layout).</summary>
    public static string FormatProperty(object? value) => value switch
    {
        DateTime date => date.ToString("g", CultureInfo.CurrentCulture),
        DateTimeOffset date => date.ToString("g", CultureInfo.CurrentCulture),
        _ => Format(value)
    };

    /// <summary>Orders two column values: missing values first, then by the natural order of the type.</summary>
    public static int CompareValues(object? left, object? right)
    {
        left = left is DBNull ? null : left;
        right = right is DBNull ? null : right;
        if (left is null || right is null)
            return left is null ? (right is null ? 0 : -1) : 1;
        if (left is string leftText && right is string rightText)
            return StringComparer.OrdinalIgnoreCase.Compare(leftText, rightText);
        if (left.GetType() == right.GetType() && left is IComparable comparable)
            return comparable.CompareTo(right);
        if (IsNumber(left) && IsNumber(right))
            return Convert.ToDecimal(left, CultureInfo.InvariantCulture)
                .CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture));
        return StringComparer.OrdinalIgnoreCase.Compare(Format(left), Format(right));
    }

    private static bool IsNumber(object value) =>
        value is byte or short or int or long or decimal or double or float;

    private static ObjectExplorerDetailsColumn[] Build(string[] defaults, string[] optional) =>
    [
        .. defaults.Select(id => new ObjectExplorerDetailsColumn(id, LabelKeyFor(id), true)),
        .. optional.Select(id => new ObjectExplorerDetailsColumn(id, LabelKeyFor(id), false))
    ];

    private static string LabelKeyFor(string id) =>
        "ObjectExplorerDetailsColumn" + char.ToUpperInvariant(id[0]) + id[1..];
}
