using System.Collections.ObjectModel;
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

/// <summary>Catalog facts shown on the Table Properties Change Tracking page (DLG-006 §4, §9).</summary>
public sealed record TableChangeTrackingProperties(
    bool IsDatabaseEnabled,
    bool HasPrimaryKey,
    bool IsEnabled,
    bool TrackColumnsUpdated,
    bool IsSystemObject = false);

/// <summary>Single extended property on a table (DLG-006 §4, §5, §9).</summary>
public sealed record TableExtendedProperty(string Name, string Value);

/// <summary>Catalog facts shown on the Table Properties Extended Properties page (DLG-006 §4, §9).</summary>
public sealed record TableExtendedPropertiesData(
    string Database,
    string Schema,
    string TableName,
    IReadOnlyList<TableExtendedProperty> Properties,
    bool IsSystemObject = false);

/// <summary>Validation failure for an extended property row (DLG-006 §5).</summary>
public sealed record TableExtendedPropertiesValidationError(TableExtendedPropertyRow Row, string Message);

/// <summary>Dedicated database session for the Table Properties task dialog (DLG-006 §7, §9).</summary>
public interface ITablePropertiesSession : IAsyncDisposable
{
    Task<TableGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default);

    Task<TableStorageProperties> LoadStorageAsync(CancellationToken cancellationToken = default);

    Task<TableChangeTrackingProperties> LoadChangeTrackingAsync(CancellationToken cancellationToken = default);

    Task<TableExtendedPropertiesData> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default);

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

    public string? BuildStatement()
    {
        if (!HasChanges || _initial is null)
            return null;

        return $"ALTER TABLE {TablePropertiesModel.QuoteIdentifier(_initial.Schema)}.{TablePropertiesModel.QuoteIdentifier(_initial.Name)} SET (LOCK_ESCALATION = {_lockEscalation});";
    }

    public IReadOnlyList<string> BuildBatches()
    {
        if (BuildStatement() is not { } statement || _initial is null)
            return [];

        return
        [
            $"USE {TablePropertiesModel.QuoteIdentifier(_initial.Database)};",
            statement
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

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Tracks editable Change Tracking state for the Table Properties dialog (DLG-006 §4, §5, §7, §9).</summary>
public sealed class TablePropertiesChangeTrackingModel : INotifyPropertyChanged
{
    private TableChangeTrackingProperties? _initial;
    private bool _isEnabled;
    private bool _trackColumnsUpdated;

    public event PropertyChangedEventHandler? PropertyChanged;

    public TableChangeTrackingProperties? Initial => _initial;

    public bool IsLoaded => _initial is not null;

    /// <summary>True when change tracking can be toggled on this table (database has change tracking enabled
    /// and the table has a primary key, or change tracking is already enabled and can be disabled).</summary>
    public bool CanEdit =>
        _initial is { IsSystemObject: false } &&
        ((_initial.IsDatabaseEnabled && _initial.HasPrimaryKey) || _initial.IsEnabled);

    public bool CanEditTrackColumnsUpdated => CanEdit && _isEnabled;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!CanEdit || _isEnabled == value)
                return;

            _isEnabled = value;
            if (!_isEnabled && _trackColumnsUpdated)
            {
                _trackColumnsUpdated = false;
                OnPropertyChanged(nameof(TrackColumnsUpdated));
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(CanEditTrackColumnsUpdated));
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool TrackColumnsUpdated
    {
        get => _trackColumnsUpdated;
        set
        {
            if (!CanEditTrackColumnsUpdated || _trackColumnsUpdated == value)
                return;

            _trackColumnsUpdated = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public bool HasChanges =>
        _initial is not null &&
        CanEdit &&
        (_isEnabled != _initial.IsEnabled ||
         (_isEnabled && _trackColumnsUpdated != _initial.TrackColumnsUpdated));

    public void Load(TableChangeTrackingProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        _initial = properties;
        _isEnabled = properties.IsEnabled;
        _trackColumnsUpdated = properties.IsEnabled && properties.TrackColumnsUpdated;
        OnPropertyChanged(nameof(Initial));
        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanEditTrackColumnsUpdated));
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(TrackColumnsUpdated));
        OnPropertyChanged(nameof(HasChanges));
    }

    public IReadOnlyList<string> BuildStatements(string schema, string tableName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        if (!HasChanges || _initial is null)
            return [];

        var target = $"{TablePropertiesModel.QuoteIdentifier(schema)}.{TablePropertiesModel.QuoteIdentifier(tableName)}";
        if (_initial.IsEnabled && !_isEnabled)
            return [$"ALTER TABLE {target} DISABLE CHANGE_TRACKING;"];

        var trackColumns = _trackColumnsUpdated ? "ON" : "OFF";
        if (!_initial.IsEnabled && _isEnabled)
            return [$"ALTER TABLE {target} ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = {trackColumns});"];

        // SQL Server does not support altering TRACK_COLUMNS_UPDATED in place; disable then re-enable.
        return
        [
            $"ALTER TABLE {target} DISABLE CHANGE_TRACKING;",
            $"ALTER TABLE {target} ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = {trackColumns});"
        ];
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Editable row in the Table Properties Extended Properties grid (DLG-006 §5).</summary>
public sealed class TableExtendedPropertyRow : INotifyPropertyChanged
{
    private string _name;
    private string _value;
    private bool _isPlaceholder;

    public TableExtendedPropertyRow(string name, string value, bool isExisting, bool isPlaceholder = false)
    {
        _name = name ?? string.Empty;
        _value = value ?? string.Empty;
        IsExisting = isExisting;
        _isPlaceholder = isPlaceholder;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsExisting { get; }

    public bool IsPlaceholder
    {
        get => _isPlaceholder;
        internal set
        {
            if (_isPlaceholder == value)
                return;

            _isPlaceholder = value;
            OnPropertyChanged();
        }
    }

    public string Name
    {
        get => _name;
        set
        {
            var next = value ?? string.Empty;
            if (IsExisting || string.Equals(_name, next, StringComparison.Ordinal))
                return;

            _name = next;
            OnPropertyChanged();
        }
    }

    public string Value
    {
        get => _value;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_value, next, StringComparison.Ordinal))
                return;

            _value = next;
            OnPropertyChanged();
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Tracks editable Extended Properties state for the Table Properties dialog (DLG-006 §4, §5, §7, §9).</summary>
public sealed class TablePropertiesExtendedPropertiesModel : INotifyPropertyChanged
{
    public const int MaxNameLength = 128;
    public const int MaxValueBytes = 7500;

    private readonly List<TableExtendedProperty> _initial = [];
    private TableExtendedPropertyRow? _selectedRow;
    private bool _suppressRowEvents;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<TableExtendedPropertyRow> Rows { get; } = [];

    public bool IsLoaded { get; private set; }

    public string Database { get; private set; } = string.Empty;

    public string Schema { get; private set; } = string.Empty;

    public string TableName { get; private set; } = string.Empty;

    public bool IsSystemObject { get; private set; }

    public TableExtendedPropertyRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (ReferenceEquals(_selectedRow, value))
                return;

            _selectedRow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanDeleteSelected));
        }
    }

    public bool CanDeleteSelected => !IsSystemObject && _selectedRow is { IsPlaceholder: false };

    public bool HasChanges
    {
        get
        {
            if (!IsLoaded || IsSystemObject)
                return false;

            var current = GetEffectiveRows();
            var initialByName = _initial.ToDictionary(p => p.Name, p => p.Value, StringComparer.OrdinalIgnoreCase);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in current)
            {
                if (!initialByName.TryGetValue(row.Name, out var initialValue))
                    return true;

                if (!string.Equals(initialValue, row.Value, StringComparison.Ordinal))
                    return true;

                seen.Add(row.Name);
            }

            return seen.Count != initialByName.Count;
        }
    }

    public void Load(TableExtendedPropertiesData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        _suppressRowEvents = true;
        try
        {
            foreach (var row in Rows)
                row.PropertyChanged -= OnRowPropertyChanged;

            Rows.Clear();
            _initial.Clear();

            Database = data.Database;
            Schema = data.Schema;
            TableName = data.TableName;
            IsSystemObject = data.IsSystemObject;
            IsLoaded = true;

            foreach (var prop in data.Properties)
            {
                _initial.Add(prop);
                AddRowInternal(new TableExtendedPropertyRow(prop.Name, prop.Value, isExisting: true, isPlaceholder: false));
            }

            EnsurePlaceholderRow();
            SelectedRow = Rows.FirstOrDefault(r => !r.IsPlaceholder);
        }
        finally
        {
            _suppressRowEvents = false;
        }

        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(Database));
        OnPropertyChanged(nameof(Schema));
        OnPropertyChanged(nameof(TableName));
        OnPropertyChanged(nameof(IsSystemObject));
        OnPropertyChanged(nameof(CanDeleteSelected));
        OnPropertyChanged(nameof(HasChanges));
    }

    public bool DeleteSelected()
    {
        if (!CanDeleteSelected || _selectedRow is null)
            return false;

        var index = Rows.IndexOf(_selectedRow);
        if (index < 0)
            return false;

        _selectedRow.PropertyChanged -= OnRowPropertyChanged;
        Rows.RemoveAt(index);

        EnsurePlaceholderRow();
        SelectedRow = index < Rows.Count && !Rows[index].IsPlaceholder
            ? Rows[index]
            : index > 0 && !Rows[index - 1].IsPlaceholder
                ? Rows[index - 1]
                : null;

        OnPropertyChanged(nameof(HasChanges));
        return true;
    }

    public TableExtendedPropertiesValidationError? Validate(Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(localize);

        if (!IsLoaded || IsSystemObject)
            return null;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in GetEffectiveRows())
        {
            if (string.IsNullOrWhiteSpace(row.Name))
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyNameRequired"));

            if (row.Name.Length > MaxNameLength)
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyNameTooLong"));

            if (Encoding.Unicode.GetByteCount(row.Value) > MaxValueBytes)
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyValueTooLong"));

            if (!seen.Add(row.Name))
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyDuplicateName"));
        }

        return null;
    }

    public IReadOnlyList<string> BuildStatements(string? schema = null, string? tableName = null)
    {
        if (!HasChanges)
            return [];

        var targetSchema = string.IsNullOrWhiteSpace(schema) ? Schema : schema;
        var targetTable = string.IsNullOrWhiteSpace(tableName) ? TableName : tableName;
        if (string.IsNullOrWhiteSpace(targetSchema) || string.IsNullOrWhiteSpace(targetTable))
            return [];

        var currentRows = GetEffectiveRows()
            .Where(r => !string.IsNullOrWhiteSpace(r.Name))
            .ToArray();
        var currentByName = new Dictionary<string, TableExtendedPropertyRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in currentRows)
            currentByName.TryAdd(row.Name, row);

        var initialByName = _initial.ToDictionary(p => p.Name, p => p.Value, StringComparer.OrdinalIgnoreCase);
        var statements = new List<string>();

        foreach (var initial in _initial)
        {
            if (!currentByName.ContainsKey(initial.Name))
            {
                statements.Add(
                    $"EXEC sys.sp_dropextendedproperty @name=N'{EscapeSqlLiteral(initial.Name)}', @level0type=N'SCHEMA', @level0name=N'{EscapeSqlLiteral(targetSchema)}', @level1type=N'TABLE', @level1name=N'{EscapeSqlLiteral(targetTable)}';");
            }
        }

        foreach (var row in currentRows)
        {
            if (initialByName.TryGetValue(row.Name, out var initialValue))
            {
                if (!string.Equals(initialValue, row.Value, StringComparison.Ordinal))
                {
                    statements.Add(
                        $"EXEC sys.sp_updateextendedproperty @name=N'{EscapeSqlLiteral(row.Name)}', @value=N'{EscapeSqlLiteral(row.Value)}', @level0type=N'SCHEMA', @level0name=N'{EscapeSqlLiteral(targetSchema)}', @level1type=N'TABLE', @level1name=N'{EscapeSqlLiteral(targetTable)}';");
                }
            }
            else
            {
                statements.Add(
                    $"EXEC sys.sp_addextendedproperty @name=N'{EscapeSqlLiteral(row.Name)}', @value=N'{EscapeSqlLiteral(row.Value)}', @level0type=N'SCHEMA', @level0name=N'{EscapeSqlLiteral(targetSchema)}', @level1type=N'TABLE', @level1name=N'{EscapeSqlLiteral(targetTable)}';");
            }
        }

        return statements;
    }

    private IEnumerable<TableExtendedPropertyRow> GetEffectiveRows() =>
        Rows.Where(r => !r.IsPlaceholder && (r.IsExisting || !string.IsNullOrEmpty(r.Name) || !string.IsNullOrEmpty(r.Value)));

    private void AddRowInternal(TableExtendedPropertyRow row)
    {
        row.PropertyChanged += OnRowPropertyChanged;
        Rows.Add(row);
    }

    private void EnsurePlaceholderRow()
    {
        if (Rows.Count == 0 || !Rows[^1].IsPlaceholder)
            AddRowInternal(new TableExtendedPropertyRow(string.Empty, string.Empty, isExisting: false, isPlaceholder: true));
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressRowEvents || sender is not TableExtendedPropertyRow row)
            return;

        if (row.IsPlaceholder &&
            (e.PropertyName == nameof(TableExtendedPropertyRow.Name) || e.PropertyName == nameof(TableExtendedPropertyRow.Value)) &&
            (!string.IsNullOrEmpty(row.Name) || !string.IsNullOrEmpty(row.Value)))
        {
            row.IsPlaceholder = false;
            EnsurePlaceholderRow();
            OnPropertyChanged(nameof(CanDeleteSelected));
        }

        OnPropertyChanged(nameof(HasChanges));
    }

    private static string EscapeSqlLiteral(string value) =>
        value.Replace("'", "''", StringComparison.Ordinal);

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

    public static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    /// <summary>Builds the ordered T-SQL batches across General, Change Tracking, and Extended Properties
    /// (DLG-006 §7.3, §9). Returns an empty list when there are no pending changes.</summary>
    public static IReadOnlyList<string> BuildBatches(
        TablePropertiesGeneralModel general,
        TablePropertiesChangeTrackingModel? changeTracking = null,
        TablePropertiesExtendedPropertiesModel? extendedProperties = null)
    {
        ArgumentNullException.ThrowIfNull(general);

        var database = general.Initial?.Database ?? extendedProperties?.Database;
        var schema = general.Initial?.Schema ?? extendedProperties?.Schema;
        var tableName = general.Initial?.Name ?? extendedProperties?.TableName;
        if (string.IsNullOrWhiteSpace(database) || string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(tableName))
            return [];

        var statements = new List<string>();
        if (general.BuildStatement() is { } lockStatement)
            statements.Add(lockStatement);

        if (changeTracking is not null)
            statements.AddRange(changeTracking.BuildStatements(schema, tableName));

        if (extendedProperties is not null)
            statements.AddRange(extendedProperties.BuildStatements(schema, tableName));

        if (statements.Count == 0)
            return [];

        var batches = new List<string>(statements.Count + 1)
        {
            $"USE {QuoteIdentifier(database)};"
        };
        batches.AddRange(statements);
        return batches;
    }

    /// <summary>Builds the Change Tracking page property-grid entries (DLG-006 §4, §5).</summary>
    public static IReadOnlyList<PropertyGridEntry> BuildChangeTrackingEntries(
        TablePropertiesChangeTrackingModel model,
        Func<string, string> localize,
        bool canAlter = true)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(localize);

        var category = new PropertyCategory("ChangeTracking", localize("TablePropertiesCategoryChangeTracking"));
        var canEditChangeTracking = canAlter && model.CanEdit;
        var canEditTrackColumns = canAlter && model.CanEditTrackColumnsUpdated;

        return
        [
            new PropertyGridEntry(
                id: "ChangeTracking",
                label: localize("TablePropertiesChangeTrackingEnabled"),
                category: category,
                description: localize("TablePropertiesChangeTrackingEnabledDescription"),
                value: FormatBoolean(model.IsEnabled),
                editor: canEditChangeTracking ? PropertyEditorKind.Boolean : PropertyEditorKind.ReadOnly,
                defaultValue: "False"),
            new PropertyGridEntry(
                id: "TrackColumnsUpdated",
                label: localize("TablePropertiesChangeTrackingTrackColumnsUpdated"),
                category: category,
                description: localize("TablePropertiesChangeTrackingTrackColumnsUpdatedDescription"),
                value: FormatBoolean(model.TrackColumnsUpdated),
                editor: canEditTrackColumns ? PropertyEditorKind.Boolean : PropertyEditorKind.ReadOnly,
                defaultValue: "False")
        ];
    }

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
