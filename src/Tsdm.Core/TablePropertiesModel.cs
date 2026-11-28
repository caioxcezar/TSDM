using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Tsdm.Core;

/// <summary>Catalog facts shown on the Table Properties General page (DLG-006 §4, §9).</summary>
public sealed record TableGeneralProperties(
    string Database,
    string Server,
    string User,
    DateTime? CreatedDate,
    string Name,
    string Schema,
    bool IsSystemObject,
    bool AnsiNulls,
    bool QuotedIdentifier,
    string LockEscalation,
    bool IsReplicated);

/// <summary>Catalog facts shown on the Table Properties Storage page (DLG-006 §4, §9).</summary>
public sealed record TableStorageProperties(
    bool IsPartitioned,
    string? CompressionType,
    IReadOnlyList<int> PageCompressedPartitions,
    IReadOnlyList<int> UncompressedPartitions,
    IReadOnlyList<int> RowCompressedPartitions,
    string? TextFilegroup,
    string? Filegroup,
    string? FilestreamFilegroup,
    bool IsVardecimalEnabled,
    long RowCount,
    long DataSpaceKb,
    long IndexSpaceKb,
    string? PartitionColumn = null,
    string? PartitionScheme = null,
    int? NumberOfPartitions = null,
    string? FilestreamPartitionScheme = null);

/// <summary>Dedicated database session for the Table Properties task dialog (DLG-006 §7, §9).</summary>
public interface ITablePropertiesSession : IAsyncDisposable
{
    Task<TableGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default);

    Task<TableStorageProperties> LoadStorageAsync(CancellationToken cancellationToken = default);

    Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default);
}

/// <summary>Tracks editable General-page state (Lock Escalation) for the Table Properties dialog (DLG-006 §4, §5, §7, §9).</summary>
public sealed class TablePropertiesGeneralModel : INotifyPropertyChanged
{
    public const string LockEscalationTable = "TABLE";
    public const string LockEscalationAuto = "AUTO";
    public const string LockEscalationDisable = "DISABLE";

    public static readonly IReadOnlyList<string> LockEscalationValues =
    [
        LockEscalationTable,
        LockEscalationAuto,
        LockEscalationDisable
    ];

    private TableGeneralProperties? _initial;
    private string _lockEscalation = LockEscalationTable;

    public event PropertyChangedEventHandler? PropertyChanged;

    public TableGeneralProperties? Initial => _initial;

    public string LockEscalation
    {
        get => _lockEscalation;
        set
        {
            var normalized = NormalizeLockEscalation(value);
            if (string.Equals(_lockEscalation, normalized, StringComparison.Ordinal))
                return;

            _lockEscalation = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool HasChanges =>
        _initial is not null &&
        !_initial.IsSystemObject &&
        !string.Equals(NormalizeLockEscalation(_initial.LockEscalation), _lockEscalation, StringComparison.Ordinal);

    public void Load(TableGeneralProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        _initial = properties;
        _lockEscalation = NormalizeLockEscalation(properties.LockEscalation);
        OnPropertyChanged(nameof(Initial));
        OnPropertyChanged(nameof(LockEscalation));
        OnPropertyChanged(nameof(HasChanges));
    }

    public IReadOnlyList<string> BuildBatches()
    {
        if (!HasChanges || _initial is null)
            return [];

        return
        [
            $"USE {QuoteIdentifier(_initial.Database)};",
            $"ALTER TABLE {QuoteIdentifier(_initial.Schema)}.{QuoteIdentifier(_initial.Name)} SET (LOCK_ESCALATION = {_lockEscalation});"
        ];
    }

    public static string NormalizeLockEscalation(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
        return normalized switch
        {
            LockEscalationAuto => LockEscalationAuto,
            LockEscalationDisable => LockEscalationDisable,
            _ => LockEscalationTable
        };
    }

    private static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Formatting and property-grid construction for the Table Properties dialog (DLG-006 §4, §7, §11).</summary>
public static class TablePropertiesModel
{
    /// <summary>Phase 1 page title resource keys in the exact DLG-006 §4 / AC #1 order
    /// (Security Predicates is out of scope; FileTable is phase-1 could for FileTables only).</summary>
    public static readonly IReadOnlyList<string> PageResourceKeys =
    [
        "TablePropertiesPageGeneral",
        "TablePropertiesPagePermissions",
        "TablePropertiesPageChangeTracking",
        "TablePropertiesPageStorage",
        "TablePropertiesPageExtendedProperties"
    ];

    public static bool IsTableNode(ObjectExplorerNodeKind kind) => kind is
        ObjectExplorerNodeKind.Table
        or ObjectExplorerNodeKind.SystemTable
        or ObjectExplorerNodeKind.TemporalTable
        or ObjectExplorerNodeKind.ExternalTable
        or ObjectExplorerNodeKind.GraphTable;

    public static string? FormatScript(IReadOnlyList<string> batches)
    {
        ArgumentNullException.ThrowIfNull(batches);
        if (batches.Count == 0)
            return null;

        var sb = new StringBuilder();
        for (var i = 0; i < batches.Count; i++)
        {
            if (i > 0)
                sb.AppendLine();
            sb.AppendLine(batches[i]);
            sb.AppendLine("GO");
        }

        return sb.ToString();
    }

    public static string FormatBoolean(bool value) => value ? "True" : "False";

    public static string FormatCreatedDate(DateTime? createdDate, string unavailable = "", CultureInfo? culture = null) =>
        createdDate is { } date
            ? date.ToString("G", culture ?? CultureInfo.CurrentCulture)
            : unavailable;

    /// <summary>Formats space in KB as MB with 3 decimal places (DLG-006 §4, D-TABLEPROPS).</summary>
    public static string FormatSpaceMb(long spaceKb, CultureInfo? culture = null)
    {
        var mb = Math.Max(0L, spaceKb) / 1024m;
        return string.Format(culture ?? CultureInfo.InvariantCulture, "{0:F3} MB", mb);
    }

    public static string FormatRowCount(long rowCount) =>
        Math.Max(0L, rowCount).ToString(CultureInfo.InvariantCulture);

    public static string FormatCompressionType(string? compressionDesc)
    {
        var normalized = (compressionDesc ?? string.Empty).Trim().ToUpperInvariant();
        return normalized switch
        {
            "" or "NONE" => "None",
            "ROW" => "Row",
            "PAGE" => "Page",
            "COLUMNSTORE" => "Columnstore",
            "COLUMNSTORE_ARCHIVE" => "Columnstore Archive",
            _ => compressionDesc?.Trim() ?? "None"
        };
    }

    public static string FormatPartitionList(IReadOnlyList<int>? partitions)
    {
        if (partitions is null || partitions.Count == 0)
            return string.Empty;

        return string.Join(", ", partitions.Order().Select(p => p.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Builds the General page property-grid entries (DLG-006 §4, §5, AC #2, AC #7).</summary>
    public static IReadOnlyList<PropertyGridEntry> BuildGeneralEntries(
        TableGeneralProperties properties,
        Func<string, string> localize,
        bool canEditLockEscalation = true,
        CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(localize);

        var connectionCategory = new PropertyCategory("Connection", localize("TablePropertiesCategoryConnection"));
        var descriptionCategory = new PropertyCategory("Description", localize("TablePropertiesCategoryDescription"));
        var optionsCategory = new PropertyCategory("Options", localize("TablePropertiesCategoryOptions"));
        var replicationCategory = new PropertyCategory("Replication", localize("TablePropertiesCategoryReplication"));
        var unavailable = localize("TaskDetailUnavailable");

        var lockEscalationValue = TablePropertiesGeneralModel.NormalizeLockEscalation(properties.LockEscalation);
        var lockEscalationEditor = canEditLockEscalation && !properties.IsSystemObject
            ? PropertyEditorKind.Choice
            : PropertyEditorKind.ReadOnly;
        var lockEscalationChoices = lockEscalationEditor == PropertyEditorKind.Choice
            ? TablePropertiesGeneralModel.LockEscalationValues
                .Select(v => new PropertyChoice(v, v))
                .ToArray()
            : null;

        return
        [
            ReadOnlyEntry("Database", connectionCategory, "TablePropertiesGeneralDatabase", "TablePropertiesGeneralDatabaseDescription",
                properties.Database),
            ReadOnlyEntry("Server", connectionCategory, "TablePropertiesGeneralServer", "TablePropertiesGeneralServerDescription",
                properties.Server),
            ReadOnlyEntry("User", connectionCategory, "TablePropertiesGeneralUser", "TablePropertiesGeneralUserDescription",
                properties.User),
            ReadOnlyEntry("CreatedDate", descriptionCategory, "TablePropertiesGeneralCreatedDate", "TablePropertiesGeneralCreatedDateDescription",
                FormatCreatedDate(properties.CreatedDate, unavailable, culture)),
            ReadOnlyEntry("Name", descriptionCategory, "TablePropertiesGeneralName", "TablePropertiesGeneralNameDescription",
                properties.Name),
            ReadOnlyEntry("Schema", descriptionCategory, "TablePropertiesGeneralSchema", "TablePropertiesGeneralSchemaDescription",
                properties.Schema),
            ReadOnlyEntry("SystemObject", descriptionCategory, "TablePropertiesGeneralSystemObject", "TablePropertiesGeneralSystemObjectDescription",
                FormatBoolean(properties.IsSystemObject)),
            ReadOnlyEntry("AnsiNulls", optionsCategory, "TablePropertiesGeneralAnsiNulls", "TablePropertiesGeneralAnsiNullsDescription",
                FormatBoolean(properties.AnsiNulls)),
            ReadOnlyEntry("QuotedIdentifier", optionsCategory, "TablePropertiesGeneralQuotedIdentifier", "TablePropertiesGeneralQuotedIdentifierDescription",
                FormatBoolean(properties.QuotedIdentifier)),
            new PropertyGridEntry(
                id: "LockEscalation",
                label: localize("TablePropertiesGeneralLockEscalation"),
                category: optionsCategory,
                description: localize("TablePropertiesGeneralLockEscalationDescription"),
                value: lockEscalationValue,
                editor: lockEscalationEditor,
                defaultValue: TablePropertiesGeneralModel.LockEscalationTable,
                choices: lockEscalationChoices),
            ReadOnlyEntry("IsReplicated", replicationCategory, "TablePropertiesGeneralIsReplicated", "TablePropertiesGeneralIsReplicatedDescription",
                FormatBoolean(properties.IsReplicated))
        ];

        PropertyGridEntry ReadOnlyEntry(string id, PropertyCategory category, string labelKey, string descriptionKey, string value) =>
            new(id, localize(labelKey), category, localize(descriptionKey), value, PropertyEditorKind.ReadOnly);
    }

    /// <summary>Builds the Storage page property-grid entries (DLG-006 §4, AC #3, AC #4, AC #5, AC #7).</summary>
    public static IReadOnlyList<PropertyGridEntry> BuildStorageEntries(
        TableStorageProperties properties,
        Func<string, string> localize,
        CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(localize);

        var compressionCategory = new PropertyCategory("Compression", localize("TablePropertiesCategoryCompression"));
        var filegroupCategory = new PropertyCategory("Filegroup", localize("TablePropertiesCategoryFilegroup"));
        var generalCategory = new PropertyCategory("General", localize("TablePropertiesCategoryGeneral"));

        var entries = new List<PropertyGridEntry>();

        if (!properties.IsPartitioned)
        {
            entries.Add(ReadOnlyEntry(
                "CompressionType",
                compressionCategory,
                "TablePropertiesStorageCompressionType",
                "TablePropertiesStorageCompressionTypeDescription",
                FormatCompressionType(properties.CompressionType)));
        }
        else
        {
            entries.Add(ReadOnlyEntry(
                "PartitionsUsingPageCompression",
                compressionCategory,
                "TablePropertiesStoragePartitionsPageCompression",
                "TablePropertiesStoragePartitionsPageCompressionDescription",
                FormatPartitionList(properties.PageCompressedPartitions)));
            entries.Add(ReadOnlyEntry(
                "PartitionsNotCompressed",
                compressionCategory,
                "TablePropertiesStoragePartitionsNotCompressed",
                "TablePropertiesStoragePartitionsNotCompressedDescription",
                FormatPartitionList(properties.UncompressedPartitions)));
            entries.Add(ReadOnlyEntry(
                "PartitionsUsingRowCompression",
                compressionCategory,
                "TablePropertiesStoragePartitionsRowCompression",
                "TablePropertiesStoragePartitionsRowCompressionDescription",
                FormatPartitionList(properties.RowCompressedPartitions)));
        }

        entries.Add(ReadOnlyEntry(
            "TextFilegroup",
            filegroupCategory,
            "TablePropertiesStorageTextFilegroup",
            "TablePropertiesStorageTextFilegroupDescription",
            properties.TextFilegroup ?? string.Empty));
        entries.Add(ReadOnlyEntry(
            "Filegroup",
            filegroupCategory,
            "TablePropertiesStorageFilegroup",
            "TablePropertiesStorageFilegroupDescription",
            properties.Filegroup ?? string.Empty));
        entries.Add(ReadOnlyEntry(
            "IsPartitioned",
            filegroupCategory,
            "TablePropertiesStorageIsPartitioned",
            "TablePropertiesStorageIsPartitionedDescription",
            FormatBoolean(properties.IsPartitioned)));
        entries.Add(ReadOnlyEntry(
            "FilestreamFilegroup",
            filegroupCategory,
            "TablePropertiesStorageFilestreamFilegroup",
            "TablePropertiesStorageFilestreamFilegroupDescription",
            properties.FilestreamFilegroup ?? string.Empty));

        entries.Add(ReadOnlyEntry(
            "VardecimalEnabled",
            generalCategory,
            "TablePropertiesStorageVardecimalEnabled",
            "TablePropertiesStorageVardecimalEnabledDescription",
            FormatBoolean(properties.IsVardecimalEnabled)));
        entries.Add(ReadOnlyEntry(
            "IndexSpace",
            generalCategory,
            "TablePropertiesStorageIndexSpace",
            "TablePropertiesStorageIndexSpaceDescription",
            FormatSpaceMb(properties.IndexSpaceKb, culture)));
        entries.Add(ReadOnlyEntry(
            "RowCount",
            generalCategory,
            "TablePropertiesStorageRowCount",
            "TablePropertiesStorageRowCountDescription",
            FormatRowCount(properties.RowCount)));
        entries.Add(ReadOnlyEntry(
            "DataSpace",
            generalCategory,
            "TablePropertiesStorageDataSpace",
            "TablePropertiesStorageDataSpaceDescription",
            FormatSpaceMb(properties.DataSpaceKb, culture)));

        if (properties.IsPartitioned)
        {
            var partitioningCategory = new PropertyCategory("Partitioning", localize("TablePropertiesCategoryPartitioning"));
            entries.Add(ReadOnlyEntry(
                "PartitionColumn",
                partitioningCategory,
                "TablePropertiesStoragePartitionColumn",
                "TablePropertiesStoragePartitionColumnDescription",
                properties.PartitionColumn ?? string.Empty));
            entries.Add(ReadOnlyEntry(
                "PartitionScheme",
                partitioningCategory,
                "TablePropertiesStoragePartitionScheme",
                "TablePropertiesStoragePartitionSchemeDescription",
                properties.PartitionScheme ?? string.Empty));
            entries.Add(ReadOnlyEntry(
                "NumberOfPartitions",
                partitioningCategory,
                "TablePropertiesStorageNumberOfPartitions",
                "TablePropertiesStorageNumberOfPartitionsDescription",
                Math.Max(0, properties.NumberOfPartitions ?? 0).ToString(CultureInfo.InvariantCulture)));
            entries.Add(ReadOnlyEntry(
                "FilestreamPartitionScheme",
                partitioningCategory,
                "TablePropertiesStorageFilestreamPartitionScheme",
                "TablePropertiesStorageFilestreamPartitionSchemeDescription",
                properties.FilestreamPartitionScheme ?? string.Empty));
        }

        return entries;

        PropertyGridEntry ReadOnlyEntry(string id, PropertyCategory category, string labelKey, string descriptionKey, string value) =>
            new(id, localize(labelKey), category, localize(descriptionKey), value, PropertyEditorKind.ReadOnly);
    }
}
