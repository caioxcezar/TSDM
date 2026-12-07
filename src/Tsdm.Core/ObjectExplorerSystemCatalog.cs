namespace Tsdm.Core;

/// <summary>One entry of a static system list shipped with TSDM (OE-002 §7.6).</summary>
/// <param name="Name">Display text, as written in T-SQL.</param>
/// <param name="MinimumEngineMajorVersion">First engine major version that has the entry; older engines omit it.</param>
public sealed record ObjectExplorerSystemCatalogEntry(string Name, int MinimumEngineMajorVersion = ServerFacts.MinimumSupportedEngineMajorVersion);

/// <summary>A category folder of a static system list (OE-002 §7.6 †).</summary>
public sealed record ObjectExplorerSystemCatalogCategory(
    string Id,
    string LabelKey,
    string DefaultLabel,
    ObjectExplorerNodeKind ItemKind,
    IReadOnlyList<ObjectExplorerSystemCatalogEntry> Entries);

/// <summary>Static System Data Types and System Functions lists, grouped by category and filtered by engine
/// version (OE-002 §7.6 †). The lists live in one place so categories and entries are easy to change.</summary>
public static class ObjectExplorerSystemCatalog
{
    private const int Sql2019 = 15;
    private const int Sql2022 = 16;
    private const int Sql2025 = 17;

    private static ObjectExplorerSystemCatalogEntry[] Entries(params string[] names) =>
        names.Select(name => new ObjectExplorerSystemCatalogEntry(name)).ToArray();

    private static ObjectExplorerSystemCatalogEntry[] With(
        ObjectExplorerSystemCatalogEntry[] entries,
        params (string Name, int Version)[] versioned) =>
        entries.Concat(versioned.Select(entry => new ObjectExplorerSystemCatalogEntry(entry.Name, entry.Version))).ToArray();

    /// <summary>System Data Types categories in display order (OE-002 §7.6 †). Entries are the built-in
    /// types of <c>sys.types</c>; <c>json</c> and <c>vector</c> need SQL Server 2025 (17.x).</summary>
    public static IReadOnlyList<ObjectExplorerSystemCatalogCategory> DataTypeCategories { get; } =
    [
        new("ExactNumerics", "ObjectExplorerExactNumerics", "Exact Numerics", ObjectExplorerNodeKind.DataType,
            Entries("bigint", "bit", "decimal", "int", "money", "numeric", "smallint", "smallmoney", "tinyint")),
        new("ApproximateNumerics", "ObjectExplorerApproximateNumerics", "Approximate Numerics", ObjectExplorerNodeKind.DataType,
            Entries("float", "real")),
        new("DateAndTime", "ObjectExplorerDateAndTime", "Date and Time", ObjectExplorerNodeKind.DataType,
            Entries("date", "datetime", "datetime2", "datetimeoffset", "smalldatetime", "time")),
        new("CharacterStrings", "ObjectExplorerCharacterStrings", "Character Strings", ObjectExplorerNodeKind.DataType,
            Entries("char", "text", "varchar")),
        new("UnicodeCharacterStrings", "ObjectExplorerUnicodeCharacterStrings", "Unicode Character Strings", ObjectExplorerNodeKind.DataType,
            Entries("nchar", "ntext", "nvarchar")),
        new("BinaryStrings", "ObjectExplorerBinaryStrings", "Binary Strings", ObjectExplorerNodeKind.DataType,
            Entries("binary", "image", "varbinary")),
        new("OtherDataTypes", "ObjectExplorerOtherDataTypes", "Other Data Types", ObjectExplorerNodeKind.DataType,
            With(Entries("hierarchyid", "sql_variant", "sysname", "timestamp", "uniqueidentifier", "xml"),
                ("json", Sql2025), ("vector", Sql2025))),
        new("Spatial", "ObjectExplorerSpatialDataTypes", "Spatial", ObjectExplorerNodeKind.DataType,
            Entries("geography", "geometry"))
    ];

    /// <summary>System Functions categories in display order (OE-002 §7.6 †).</summary>
    public static IReadOnlyList<ObjectExplorerSystemCatalogCategory> FunctionCategories { get; } =
    [
        new("AggregateFunctions", "ObjectExplorerSystemAggregateFunctions", "Aggregate Functions", ObjectExplorerNodeKind.AggregateFunction,
            With(Entries("AVG", "CHECKSUM_AGG", "COUNT", "COUNT_BIG", "GROUPING", "GROUPING_ID", "MAX", "MIN",
                    "STDEV", "STDEVP", "STRING_AGG", "SUM", "VAR", "VARP"),
                ("APPROX_COUNT_DISTINCT", Sql2019), ("APPROX_PERCENTILE_CONT", Sql2022), ("APPROX_PERCENTILE_DISC", Sql2022))),
        new("ConfigurationFunctions", "ObjectExplorerConfigurationFunctions", "Configuration Functions", ObjectExplorerNodeKind.ScalarFunction,
            Entries("@@DATEFIRST", "@@DBTS", "@@LANGID", "@@LANGUAGE", "@@LOCK_TIMEOUT", "@@MAX_CONNECTIONS",
                "@@MAX_PRECISION", "@@NESTLEVEL", "@@OPTIONS", "@@REMSERVER", "@@SERVERNAME", "@@SERVICENAME",
                "@@SPID", "@@TEXTSIZE", "@@VERSION")),
        new("CursorFunctions", "ObjectExplorerCursorFunctions", "Cursor Functions", ObjectExplorerNodeKind.ScalarFunction,
            Entries("@@CURSOR_ROWS", "@@FETCH_STATUS", "CURSOR_STATUS")),
        new("DateAndTimeFunctions", "ObjectExplorerDateAndTimeFunctions", "Date and Time Functions", ObjectExplorerNodeKind.ScalarFunction,
            With(Entries("CURRENT_TIMESTAMP", "DATEADD", "DATEDIFF", "DATEDIFF_BIG", "DATEFROMPARTS", "DATENAME",
                    "DATEPART", "DATETIME2FROMPARTS", "DATETIMEFROMPARTS", "DATETIMEOFFSETFROMPARTS", "DAY", "EOMONTH",
                    "GETDATE", "GETUTCDATE", "ISDATE", "MONTH", "SMALLDATETIMEFROMPARTS", "SWITCHOFFSET", "SYSDATETIME",
                    "SYSDATETIMEOFFSET", "SYSUTCDATETIME", "TIMEFROMPARTS", "TODATETIMEOFFSET", "YEAR"),
                ("DATE_BUCKET", Sql2022), ("DATETRUNC", Sql2022), ("CURRENT_DATE", Sql2025))),
        new("LogicalFunctions", "ObjectExplorerLogicalFunctions", "Logical Functions", ObjectExplorerNodeKind.ScalarFunction,
            With(Entries("CHOOSE", "IIF"), ("GREATEST", Sql2022), ("LEAST", Sql2022))),
        new("MathematicalFunctions", "ObjectExplorerMathematicalFunctions", "Mathematical Functions", ObjectExplorerNodeKind.ScalarFunction,
            Entries("ABS", "ACOS", "ASIN", "ATAN", "ATN2", "CEILING", "COS", "COT", "DEGREES", "EXP", "FLOOR", "LOG",
                "LOG10", "PI", "POWER", "RADIANS", "RAND", "ROUND", "SIGN", "SIN", "SQRT", "SQUARE", "TAN")),
        new("MetadataFunctions", "ObjectExplorerMetadataFunctions", "Metadata Functions", ObjectExplorerNodeKind.ScalarFunction,
            Entries("@@PROCID", "APP_NAME", "COL_LENGTH", "COL_NAME", "COLUMNPROPERTY", "DATABASEPROPERTYEX", "DB_ID",
                "DB_NAME", "FILE_ID", "FILE_NAME", "FILEGROUP_ID", "FILEGROUP_NAME", "FULLTEXTCATALOGPROPERTY",
                "INDEX_COL", "INDEXKEY_PROPERTY", "INDEXPROPERTY", "OBJECT_DEFINITION", "OBJECT_ID", "OBJECT_NAME",
                "OBJECT_SCHEMA_NAME", "OBJECTPROPERTY", "OBJECTPROPERTYEX", "SCHEMA_ID", "SCHEMA_NAME",
                "SERVERPROPERTY", "STATS_DATE", "TYPE_ID", "TYPE_NAME", "TYPEPROPERTY")),
        new("OtherFunctions", "ObjectExplorerOtherFunctions", "Other Functions", ObjectExplorerNodeKind.ScalarFunction,
            With(Entries("@@ERROR", "@@IDENTITY", "@@ROWCOUNT", "@@TRANCOUNT", "BINARY_CHECKSUM", "CHECKSUM", "COMPRESS",
                    "CONNECTIONPROPERTY", "CONTEXT_INFO", "CURRENT_REQUEST_ID", "CURRENT_TRANSACTION_ID", "DECOMPRESS",
                    "ERROR_LINE", "ERROR_MESSAGE", "ERROR_NUMBER", "ERROR_PROCEDURE", "ERROR_SEVERITY", "ERROR_STATE",
                    "FORMATMESSAGE", "GET_FILESTREAM_TRANSACTION_CONTEXT", "GETANSINULL", "HOST_ID", "HOST_NAME",
                    "ISJSON", "ISNULL", "ISNUMERIC", "JSON_MODIFY", "JSON_QUERY", "JSON_VALUE", "MIN_ACTIVE_ROWVERSION",
                    "NEWID", "NEWSEQUENTIALID", "ROWCOUNT_BIG", "SESSION_CONTEXT", "XACT_STATE"),
                ("JSON_ARRAY", Sql2022), ("JSON_OBJECT", Sql2022), ("JSON_PATH_EXISTS", Sql2022))),
        new("RowsetFunctions", "ObjectExplorerRowsetFunctions", "Rowset Functions", ObjectExplorerNodeKind.TableValuedFunction,
            With(Entries("OPENDATASOURCE", "OPENJSON", "OPENQUERY", "OPENROWSET", "OPENXML", "STRING_SPLIT"),
                ("GENERATE_SERIES", Sql2022))),
        new("SecurityFunctions", "ObjectExplorerSecurityFunctions", "Security Functions", ObjectExplorerNodeKind.ScalarFunction,
            Entries("CERTENCODED", "CERTPRIVATEKEY", "CURRENT_USER", "DATABASE_PRINCIPAL_ID", "HAS_DBACCESS",
                "HAS_PERMS_BY_NAME", "IS_MEMBER", "IS_ROLEMEMBER", "IS_SRVROLEMEMBER", "LOGINPROPERTY",
                "ORIGINAL_LOGIN", "PERMISSIONS", "PWDCOMPARE", "PWDENCRYPT", "SESSION_USER", "SUSER_ID", "SUSER_NAME",
                "SUSER_SID", "SUSER_SNAME", "SYSTEM_USER", "USER_ID", "USER_NAME")),
        new("StringFunctions", "ObjectExplorerStringFunctions", "String Functions", ObjectExplorerNodeKind.ScalarFunction,
            With(Entries("ASCII", "CHAR", "CHARINDEX", "CONCAT", "CONCAT_WS", "DIFFERENCE", "FORMAT", "LEFT", "LEN",
                    "LOWER", "LTRIM", "NCHAR", "PATINDEX", "QUOTENAME", "REPLACE", "REPLICATE", "REVERSE", "RIGHT",
                    "RTRIM", "SOUNDEX", "SPACE", "STR", "STRING_ESCAPE", "STUFF", "SUBSTRING", "TRANSLATE", "TRIM",
                    "UNICODE", "UPPER"),
                ("UNISTR", Sql2025))),
        new("SystemStatisticalFunctions", "ObjectExplorerSystemStatisticalFunctions", "System Statistical Functions", ObjectExplorerNodeKind.ScalarFunction,
            Entries("@@CONNECTIONS", "@@CPU_BUSY", "@@IDLE", "@@IO_BUSY", "@@PACK_RECEIVED", "@@PACK_SENT",
                "@@PACKET_ERRORS", "@@TIMETICKS", "@@TOTAL_ERRORS", "@@TOTAL_READ", "@@TOTAL_WRITE")),
        new("TextAndImageFunctions", "ObjectExplorerTextAndImageFunctions", "Text and Image Functions", ObjectExplorerNodeKind.ScalarFunction,
            Entries("TEXTPTR", "TEXTVALID"))
    ];

    /// <summary>True for an entry of a static system list or one of its category folders. These nodes offer
    /// Refresh only: no Script As, Delete or Properties (OE-004 §6.11).</summary>
    public static bool IsStaticSystemNode(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind is ObjectExplorerFolderKind.SystemDataTypeCategory or ObjectExplorerFolderKind.SystemFunctionCategory
            || node.Parent?.FolderKind is ObjectExplorerFolderKind.SystemDataTypeCategory or ObjectExplorerFolderKind.SystemFunctionCategory;
    }

    /// <summary>Returns the System Data Types category folders (OE-002 §7.6 †).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateDataTypeCategoryFolders(string databaseName, int? engineMajorVersion) =>
        CreateCategoryFolders(DataTypeCategories, ObjectExplorerFolderKind.SystemDataTypeCategory, "SystemDataTypeCategory", databaseName, engineMajorVersion);

    /// <summary>Returns the System Functions category folders (OE-002 §7.6 †).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateFunctionCategoryFolders(string databaseName, int? engineMajorVersion) =>
        CreateCategoryFolders(FunctionCategories, ObjectExplorerFolderKind.SystemFunctionCategory, "SystemFunctionCategory", databaseName, engineMajorVersion);

    /// <summary>Returns the entries of one category folder available on <paramref name="engineMajorVersion"/>,
    /// sorted by the OE-002 §5 comparer. An unknown version is treated as the minimum supported one.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateCategoryEntries(
        ObjectExplorerFolderKind categoryFolderKind,
        string categoryId,
        string? databaseName,
        int? engineMajorVersion)
    {
        var categories = categoryFolderKind switch
        {
            ObjectExplorerFolderKind.SystemDataTypeCategory => DataTypeCategories,
            ObjectExplorerFolderKind.SystemFunctionCategory => FunctionCategories,
            _ => throw new ArgumentOutOfRangeException(nameof(categoryFolderKind))
        };
        var category = categories.FirstOrDefault(candidate => string.Equals(candidate.Id, categoryId, StringComparison.Ordinal));
        if (category is null)
            return [];

        var keyPrefix = categoryFolderKind == ObjectExplorerFolderKind.SystemDataTypeCategory ? "SystemDataType" : "SystemFunction";
        return Available(category, engineMajorVersion)
            .Select(entry => new ObjectExplorerNodeDescriptor(
                Key: $"{keyPrefix}:{entry.Name}",
                Text: entry.Name,
                Kind: category.ItemKind,
                DatabaseName: databaseName,
                ObjectName: entry.Name))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns the category id stored in a category folder's node key, or null for other nodes.</summary>
    public static string? GetCategoryId(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.FolderKind is not (ObjectExplorerFolderKind.SystemDataTypeCategory or ObjectExplorerFolderKind.SystemFunctionCategory))
            return null;
        var separator = node.NodeKey.IndexOf(':', StringComparison.Ordinal);
        return separator >= 0 ? node.NodeKey[(separator + 1)..] : null;
    }

    private static IEnumerable<ObjectExplorerSystemCatalogEntry> Available(ObjectExplorerSystemCatalogCategory category, int? engineMajorVersion)
    {
        var version = engineMajorVersion ?? ServerFacts.MinimumSupportedEngineMajorVersion;
        return category.Entries.Where(entry => entry.MinimumEngineMajorVersion <= version);
    }

    private static ObjectExplorerNodeDescriptor[] CreateCategoryFolders(
        IReadOnlyList<ObjectExplorerSystemCatalogCategory> categories,
        ObjectExplorerFolderKind folderKind,
        string keyPrefix,
        string databaseName,
        int? engineMajorVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return categories
            .Where(category => Available(category, engineMajorVersion).Any())
            .Select(category => new ObjectExplorerNodeDescriptor(
                Key: $"{keyPrefix}:{category.Id}",
                Text: category.DefaultLabel,
                Kind: ObjectExplorerNodeKind.Folder,
                FolderKind: folderKind,
                LabelKey: category.LabelKey,
                HasLazyChildren: true,
                DatabaseName: databaseName))
            .ToArray();
    }
}
