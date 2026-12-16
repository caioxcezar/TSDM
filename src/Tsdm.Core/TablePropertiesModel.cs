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
    bool IsSystemObject = false,
    bool IsMemoryOptimized = false);

/// <summary>Single extended property on a table (DLG-006 §4, §5, §9).</summary>
public sealed record TableExtendedProperty(string Name, string Value);

/// <summary>Catalog facts shown on the Table Properties Extended Properties page (DLG-006 §4, §9).</summary>
public sealed record TableExtendedPropertiesData(
    string Database,
    string Schema,
    string TableName,
    IReadOnlyList<TableExtendedProperty> Properties,
    bool IsSystemObject = false,
    bool IsCaseSensitive = false,
    string? CollationName = null,
    int? CollationLcid = null,
    int? CollationComparisonStyle = null,
    bool IsMemoryOptimized = false);

/// <summary>Identifies the offending editor field on an invalid extended property row (DLG-002 §7.5, DLG-006 §5).</summary>
public enum TableExtendedPropertyField
{
    Name,
    Value
}

/// <summary>Validation failure for an extended property row (DLG-006 §5).</summary>
public sealed record TableExtendedPropertiesValidationError(
    TableExtendedPropertyRow Row,
    string Message,
    TableExtendedPropertyField Field = TableExtendedPropertyField.Name);

/// <summary>Single executable T-SQL batch paired with its post-success model reconciliation callback (DLG-006 §7.3).</summary>
public sealed class TablePropertiesApplyStep(string batch, Action? commit = null)
{
    public string Batch { get; } = !string.IsNullOrWhiteSpace(batch)
        ? batch
        : throw new ArgumentException("Batch is required.", nameof(batch));

    public void Commit() => commit?.Invoke();
}

/// <summary>Dedicated database session for the Table Properties task dialog (DLG-006 §7, §9).</summary>
public interface ITablePropertiesSession : IAsyncDisposable, IObjectPermissionsSession
{
    Task<TableGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default);

    Task<TableStorageProperties> LoadStorageAsync(CancellationToken cancellationToken = default);

    Task<TableChangeTrackingProperties> LoadChangeTrackingAsync(CancellationToken cancellationToken = default);

    Task<TableExtendedPropertiesData> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default);

    Task<int?> FindDuplicateExtendedPropertyIndexAsync(
        IReadOnlyList<string> names,
        int firstNewIndex,
        IReadOnlyList<string>? excludedCatalogNames = null,
        CancellationToken cancellationToken = default);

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

    public TablePropertiesApplyStep? BuildApplyStep()
    {
        if (BuildStatement() is not { } statement)
            return null;

        var targetLockEscalation = _lockEscalation;
        return new TablePropertiesApplyStep(statement, () => CommitLockEscalation(targetLockEscalation));
    }

    public void CommitLockEscalation(string lockEscalation)
    {
        if (_initial is null)
            return;

        var normalized = NormalizeLockEscalation(lockEscalation);
        _initial = _initial with { LockEscalation = normalized };
        OnPropertyChanged(nameof(Initial));
        OnPropertyChanged(nameof(HasChanges));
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
    /// and the table has a primary key, or change tracking is already enabled and can be disabled; disallowed
    /// on system and memory-optimized tables).</summary>
    public bool CanEdit =>
        _initial is { IsSystemObject: false, IsMemoryOptimized: false } &&
        ((_initial.IsDatabaseEnabled && _initial.HasPrimaryKey) || _initial.IsEnabled);

    public bool CanEditTrackColumnsUpdated => CanEdit && _isEnabled;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!CanEdit || _isEnabled == value)
                return;

            var previousTrackColumns = TrackColumnsUpdated;
            _isEnabled = value;
            if (TrackColumnsUpdated != previousTrackColumns)
                OnPropertyChanged(nameof(TrackColumnsUpdated));

            OnPropertyChanged();
            OnPropertyChanged(nameof(CanEditTrackColumnsUpdated));
            OnPropertyChanged(nameof(HasChanges));
            OnPropertyChanged(nameof(RequiresResetConfirmation));
        }
    }

    public bool TrackColumnsUpdated
    {
        get => _isEnabled && _trackColumnsUpdated;
        set
        {
            if (!CanEditTrackColumnsUpdated || _trackColumnsUpdated == value)
                return;

            _trackColumnsUpdated = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
            OnPropertyChanged(nameof(RequiresResetConfirmation));
        }
    }

    public bool HasChanges =>
        _initial is not null &&
        CanEdit &&
        (_isEnabled != _initial.IsEnabled ||
         (_isEnabled && _trackColumnsUpdated != _initial.TrackColumnsUpdated));

    /// <summary>True when applying Change Tracking changes must disable and re-enable change tracking,
    /// which clears the table's change tracking history and may require clients with older sync versions to reinitialize.</summary>
    public bool RequiresResetConfirmation =>
        _initial is not null &&
        CanEdit &&
        _initial.IsEnabled &&
        _isEnabled &&
        _trackColumnsUpdated != _initial.TrackColumnsUpdated;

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
        OnPropertyChanged(nameof(RequiresResetConfirmation));
    }

    public IReadOnlyList<string> BuildStatements(string schema, string tableName) =>
        BuildApplySteps(schema, tableName).Select(s => s.Batch).ToArray();

    public IReadOnlyList<TablePropertiesApplyStep> BuildApplySteps(string schema, string tableName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        if (!HasChanges || _initial is null)
            return [];

        var target = $"{TablePropertiesModel.QuoteIdentifier(schema)}.{TablePropertiesModel.QuoteIdentifier(tableName)}";
        if (_initial.IsEnabled && !_isEnabled)
        {
            return
            [
                new TablePropertiesApplyStep(
                    $"ALTER TABLE {target} DISABLE CHANGE_TRACKING;",
                    () => CommitState(isEnabled: false, trackColumnsUpdated: false))
            ];
        }

        var targetTrackColumns = _trackColumnsUpdated;
        var trackColumns = targetTrackColumns ? "ON" : "OFF";
        if (!_initial.IsEnabled && _isEnabled)
        {
            return
            [
                new TablePropertiesApplyStep(
                    $"ALTER TABLE {target} ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = {trackColumns});",
                    () => CommitState(isEnabled: true, trackColumnsUpdated: targetTrackColumns))
            ];
        }

        // SQL Server does not support altering TRACK_COLUMNS_UPDATED in place; disable and re-enable atomically
        // in a single batch without rolling back a caller's outer transaction or leaving XACT_ABORT /
        // IMPLICIT_TRANSACTIONS altered. Running inside sys.sp_executesql scopes SET XACT_ABORT and
        // SET IMPLICIT_TRANSACTIONS to the nested frame so SQL Server restores the caller's session options
        // automatically on both success and THROW — preserving an outer transaction even when the caller
        // entered with XACT_ABORT ON.
        var escapedTarget = target.Replace("'", "''", StringComparison.Ordinal);
        var resetBatch =
            $"""
            EXEC sys.sp_executesql N'
            DECLARE @__tsdm_trancount int = @@TRANCOUNT;
            DECLARE @__tsdm_savepoint_set bit = 0;
            BEGIN TRY
                IF @__tsdm_trancount = 0
                BEGIN
                    SET IMPLICIT_TRANSACTIONS OFF;
                    SET XACT_ABORT ON;
                    BEGIN TRANSACTION;
                END
                ELSE
                BEGIN
                    SET XACT_ABORT OFF;
                    SAVE TRANSACTION [__tsdm_ct_reset];
                    SET @__tsdm_savepoint_set = 1;
                END;

                ALTER TABLE {escapedTarget} DISABLE CHANGE_TRACKING;
                ALTER TABLE {escapedTarget} ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = {trackColumns});

                IF @__tsdm_trancount = 0
                    COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF @__tsdm_trancount = 0
                BEGIN
                    IF @@TRANCOUNT > 0
                        ROLLBACK TRANSACTION;
                END
                ELSE IF @__tsdm_savepoint_set = 1 AND XACT_STATE() = 1
                BEGIN
                    ROLLBACK TRANSACTION [__tsdm_ct_reset];
                END;
                THROW;
            END CATCH;';
            """;

        return
        [
            new TablePropertiesApplyStep(
                resetBatch,
                () => CommitState(isEnabled: true, trackColumnsUpdated: targetTrackColumns))
        ];
    }

    public void CommitState(bool isEnabled, bool trackColumnsUpdated)
    {
        if (_initial is null)
            return;

        _initial = _initial with
        {
            IsEnabled = isEnabled,
            TrackColumnsUpdated = isEnabled && trackColumnsUpdated
        };
        OnPropertyChanged(nameof(Initial));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanEditTrackColumnsUpdated));
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(RequiresResetConfirmation));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Editable row in the Table Properties Extended Properties grid (DLG-006 §5).</summary>
public sealed class TableExtendedPropertyRow : INotifyPropertyChanged
{
    private string _name;
    private string _value;
    private bool _isExisting;
    private bool _isPlaceholder;

    public TableExtendedPropertyRow(string name, string value, bool isExisting, bool isPlaceholder = false)
    {
        _name = name ?? string.Empty;
        _value = value ?? string.Empty;
        _isExisting = isExisting;
        _isPlaceholder = isPlaceholder;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsExisting
    {
        get => _isExisting;
        internal set
        {
            if (_isExisting == value)
                return;

            _isExisting = value;
            OnPropertyChanged();
        }
    }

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
    private StringComparer _nameComparer = new TrailingSpaceIgnoringComparer(StringComparer.OrdinalIgnoreCase);
    private TableExtendedPropertyRow? _selectedRow;
    private bool _suppressRowEvents;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<TableExtendedPropertyRow> Rows { get; } = [];

    public bool IsLoaded { get; private set; }

    public string Database { get; private set; } = string.Empty;

    public string Schema { get; private set; } = string.Empty;

    public string TableName { get; private set; } = string.Empty;

    public bool IsSystemObject { get; private set; }

    public bool IsMemoryOptimized { get; private set; }

    public bool IsReadOnly => IsSystemObject || IsMemoryOptimized;

    public bool IsCaseSensitive { get; private set; }

    public string? CollationName { get; private set; }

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

    public bool CanDeleteSelected => !IsReadOnly && _selectedRow is { IsPlaceholder: false };

    public bool HasChanges
    {
        get
        {
            if (!IsLoaded || IsReadOnly)
                return false;

            var current = GetEffectiveRows();
            var initialByName = BuildInitialMap();

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in current)
            {
                if (!seen.Add(row.Name))
                    return true;

                if (!initialByName.TryGetValue(row.Name, out var initialValue))
                    return true;

                if (!string.Equals(initialValue, row.Value, StringComparison.Ordinal))
                    return true;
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
            IsMemoryOptimized = data.IsMemoryOptimized;
            IsCaseSensitive = data.IsCaseSensitive;
            CollationName = data.CollationName;
            _nameComparer = BuildNameComparer(data);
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
        OnPropertyChanged(nameof(IsMemoryOptimized));
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(IsCaseSensitive));
        OnPropertyChanged(nameof(CollationName));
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

    public TableExtendedPropertiesValidationError? Validate(Func<string, string> localize, bool checkDuplicates = true)
    {
        ArgumentNullException.ThrowIfNull(localize);

        if (!IsLoaded || IsReadOnly)
            return null;

        var initialByName = BuildInitialMap();
        var effectiveRows = GetEffectiveRows().ToArray();
        var existingNames = checkDuplicates ? new HashSet<string>(_nameComparer) : null;
        if (existingNames is not null)
        {
            foreach (var existing in effectiveRows.Where(r => r.IsExisting))
                existingNames.Add(existing.Name);
        }

        var seenNew = checkDuplicates ? new HashSet<string>(_nameComparer) : null;
        foreach (var row in effectiveRows)
        {
            if (!row.IsExisting && string.IsNullOrEmpty(row.Name))
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyNameRequired"), TableExtendedPropertyField.Name);

            if (row.Name.Length > MaxNameLength)
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyNameTooLong"), TableExtendedPropertyField.Name);

            // Pre-existing sql_variant values (e.g. varchar(4000)) can be valid within SQL Server's 7,500-byte
            // limit while exceeding 7,500 bytes when decoded as UTF-16; only enforce the UTF-16 byte limit on
            // added or modified values that will be written as nvarchar literals.
            var isUnmodified = initialByName.TryGetValue(row.Name, out var initialValue) &&
                string.Equals(initialValue, row.Value, StringComparison.Ordinal);

            if (!isUnmodified && Encoding.Unicode.GetByteCount(row.Value) > MaxValueBytes)
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyValueTooLong"), TableExtendedPropertyField.Value);

            if (checkDuplicates && !row.IsExisting && (existingNames!.Contains(row.Name) || !seenNew!.Add(row.Name)))
                return new TableExtendedPropertiesValidationError(row, localize("TablePropertiesExtendedPropertyDuplicateName"), TableExtendedPropertyField.Name);
        }

        return null;
    }

    public async Task<TableExtendedPropertiesValidationError?> ValidateDuplicatesOnServerAsync(
        ITablePropertiesSession session,
        Func<string, string> localize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(localize);

        if (!IsLoaded || IsReadOnly)
            return null;

        var effectiveRows = GetEffectiveRows().ToArray();
        var existingRows = effectiveRows.Where(r => r.IsExisting).ToArray();
        var newRows = effectiveRows.Where(r => !r.IsExisting && !string.IsNullOrEmpty(r.Name)).ToArray();
        if (newRows.Length == 0)
            return null;

        var names = new string[existingRows.Length + newRows.Length];
        for (var i = 0; i < existingRows.Length; i++)
            names[i] = existingRows[i].Name;
        for (var i = 0; i < newRows.Length; i++)
            names[existingRows.Length + i] = newRows[i].Name;

        // Exclude initial properties that are no longer kept as existing rows:
        // - if not re-typed verbatim, BuildApplySteps drops them before adding new properties;
        // - if re-typed verbatim, BuildApplySteps updates them in place rather than calling sp_addextendedproperty,
        //   while any second colliding new row is still caught by comparing submitted names against earlier entries.
        var keptExistingNames = new HashSet<string>(existingRows.Select(r => r.Name), StringComparer.Ordinal);
        var excludedCatalogNames = _initial
            .Where(p => !keptExistingNames.Contains(p.Name))
            .Select(p => p.Name)
            .ToArray();

        var duplicateIndex = await session.FindDuplicateExtendedPropertyIndexAsync(
            names,
            existingRows.Length,
            excludedCatalogNames,
            cancellationToken);

        if (duplicateIndex is { } idx && idx >= existingRows.Length && idx < names.Length)
        {
            return new TableExtendedPropertiesValidationError(
                newRows[idx - existingRows.Length],
                localize("TablePropertiesExtendedPropertyDuplicateName"),
                TableExtendedPropertyField.Name);
        }

        return null;
    }

    public static int? FindDuplicateNameIndex(
        IReadOnlyList<string> names,
        int firstNewIndex,
        TableExtendedPropertiesData? collationData = null)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count <= 1 || firstNewIndex >= names.Count)
            return null;

        var comparer = collationData is not null
            ? BuildNameComparer(collationData)
            : new TrailingSpaceIgnoringComparer(StringComparer.OrdinalIgnoreCase);

        var start = Math.Max(0, firstNewIndex);
        var seen = new HashSet<string>(comparer);
        for (var i = 0; i < start; i++)
            seen.Add(names[i]);

        for (var i = start; i < names.Count; i++)
        {
            if (!seen.Add(names[i]))
                return i;
        }

        return null;
    }

    public IReadOnlyList<string> BuildStatements(string? schema = null, string? tableName = null) =>
        BuildApplySteps(schema, tableName).Select(s => s.Batch).ToArray();

    public IReadOnlyList<TablePropertiesApplyStep> BuildApplySteps(string? schema = null, string? tableName = null)
    {
        if (!HasChanges)
            return [];

        var targetSchema = string.IsNullOrWhiteSpace(schema) ? Schema : schema;
        var targetTable = string.IsNullOrWhiteSpace(tableName) ? TableName : tableName;
        if (string.IsNullOrWhiteSpace(targetSchema) || string.IsNullOrWhiteSpace(targetTable))
            return [];

        var currentRows = GetEffectiveRows()
            .Where(r => r.IsExisting || !string.IsNullOrEmpty(r.Name))
            .ToArray();
        var currentByName = new Dictionary<string, TableExtendedPropertyRow>(StringComparer.Ordinal);
        foreach (var row in currentRows)
            currentByName.TryAdd(row.Name, row);

        var initialByName = BuildInitialMap();
        var steps = new List<TablePropertiesApplyStep>();

        foreach (var initial in _initial)
        {
            if (!currentByName.ContainsKey(initial.Name))
            {
                var droppedName = initial.Name;
                steps.Add(new TablePropertiesApplyStep(
                    $"EXEC sys.sp_dropextendedproperty @name=N'{EscapeSqlLiteral(droppedName)}', @level0type=N'SCHEMA', @level0name=N'{EscapeSqlLiteral(targetSchema)}', @level1type=N'TABLE', @level1name=N'{EscapeSqlLiteral(targetTable)}';",
                    () => CommitDropped(droppedName)));
            }
        }

        foreach (var row in currentRows)
        {
            var name = row.Name;
            var value = row.Value;
            if (initialByName.TryGetValue(name, out var initialValue))
            {
                if (!string.Equals(initialValue, value, StringComparison.Ordinal))
                {
                    steps.Add(new TablePropertiesApplyStep(
                        $"EXEC sys.sp_updateextendedproperty @name=N'{EscapeSqlLiteral(name)}', @value=N'{EscapeSqlLiteral(value)}', @level0type=N'SCHEMA', @level0name=N'{EscapeSqlLiteral(targetSchema)}', @level1type=N'TABLE', @level1name=N'{EscapeSqlLiteral(targetTable)}';",
                        () => CommitSaved(name, value)));
                }
            }
            else
            {
                steps.Add(new TablePropertiesApplyStep(
                    $"EXEC sys.sp_addextendedproperty @name=N'{EscapeSqlLiteral(name)}', @value=N'{EscapeSqlLiteral(value)}', @level0type=N'SCHEMA', @level0name=N'{EscapeSqlLiteral(targetSchema)}', @level1type=N'TABLE', @level1name=N'{EscapeSqlLiteral(targetTable)}';",
                    () => CommitSaved(name, value)));
            }
        }

        return steps;
    }

    public void CommitDropped(string name)
    {
        var removed = _initial.RemoveAll(p => string.Equals(p.Name, name, StringComparison.Ordinal));
        if (removed > 0)
            OnPropertyChanged(nameof(HasChanges));
    }

    public void CommitSaved(string name, string value)
    {
        var index = _initial.FindIndex(p => string.Equals(p.Name, name, StringComparison.Ordinal));
        var saved = new TableExtendedProperty(name, value);
        if (index >= 0)
            _initial[index] = saved;
        else
            _initial.Add(saved);

        foreach (var row in Rows)
        {
            if (!row.IsPlaceholder && string.Equals(row.Name, name, StringComparison.Ordinal))
                row.IsExisting = true;
        }

        OnPropertyChanged(nameof(HasChanges));
    }

    private Dictionary<string, string> BuildInitialMap()
    {
        var map = new Dictionary<string, string>(_initial.Count, StringComparer.Ordinal);
        foreach (var prop in _initial)
            map.TryAdd(prop.Name, prop.Value);
        return map;
    }

    private static StringComparer BuildNameComparer(TableExtendedPropertiesData data)
    {
        StringComparer inner;
        if (!string.IsNullOrWhiteSpace(data.CollationName) &&
            data.CollationName.Contains("_BIN", StringComparison.OrdinalIgnoreCase))
        {
            inner = StringComparer.Ordinal;
        }
        else if (data.CollationLcid is { } lcid and > 0 && data.CollationComparisonStyle is { } style)
        {
            CultureInfo culture;
            try
            {
                culture = CultureInfo.GetCultureInfo(lcid);
            }
            catch (CultureNotFoundException)
            {
                culture = CultureInfo.InvariantCulture;
            }

            var options = CompareOptions.None;
            if ((style & 0x00000001) != 0)
                options |= CompareOptions.IgnoreCase;
            if ((style & 0x00000002) != 0)
                options |= CompareOptions.IgnoreNonSpace;
            if ((style & 0x00010000) != 0)
                options |= CompareOptions.IgnoreKanaType;
            if ((style & 0x00020000) != 0)
                options |= CompareOptions.IgnoreWidth;

            inner = culture.CompareInfo.GetStringComparer(options);
        }
        else
        {
            inner = data.IsCaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        }

        return new TrailingSpaceIgnoringComparer(inner);
    }

    /// <summary>
    /// SQL Server catalog string equality ignores trailing ASCII spaces (U+0020) across all collations,
    /// including binary (<c>_BIN</c>/<c>_BIN2</c>) collations, while keeping leading spaces and other whitespace distinct.
    /// </summary>
    private sealed class TrailingSpaceIgnoringComparer(StringComparer inner) : StringComparer
    {
        public override int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
                return 0;
            if (x is null)
                return -1;
            if (y is null)
                return 1;

            return inner.Compare(x.TrimEnd(' '), y.TrimEnd(' '));
        }

        public override bool Equals(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
                return true;
            if (x is null || y is null)
                return false;

            return inner.Equals(x.TrimEnd(' '), y.TrimEnd(' '));
        }

        public override int GetHashCode(string obj)
        {
            ArgumentNullException.ThrowIfNull(obj);
            return inner.GetHashCode(obj.TrimEnd(' '));
        }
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
        if (IsReadOnly)
            return;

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
        TablePropertiesExtendedPropertiesModel? extendedProperties = null) =>
        BuildApplySteps(general, changeTracking, extendedProperties).Select(s => s.Batch).ToArray();

    /// <summary>Builds the ordered apply steps across General, Change Tracking, and Extended Properties,
    /// each paired with its post-success model reconciliation callback (DLG-006 §7.3, §9).</summary>
    public static IReadOnlyList<TablePropertiesApplyStep> BuildApplySteps(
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

        var statementSteps = new List<TablePropertiesApplyStep>();
        if (general.BuildApplyStep() is { } lockStep)
            statementSteps.Add(lockStep);

        if (changeTracking is not null)
            statementSteps.AddRange(changeTracking.BuildApplySteps(schema, tableName));

        if (extendedProperties is not null)
            statementSteps.AddRange(extendedProperties.BuildApplySteps(schema, tableName));

        if (statementSteps.Count == 0)
            return [];

        var steps = new List<TablePropertiesApplyStep>(statementSteps.Count + 1)
        {
            new($"USE {QuoteIdentifier(database)};")
        };
        steps.AddRange(statementSteps);
        return steps;
    }

    /// <summary>Applies pending Table Properties changes step-by-step and reconciles each succeeded step
    /// into its model so retries after a partial failure do not replay already-committed batches.</summary>
    public static async Task ApplyAsync(
        ITablePropertiesSession session,
        TablePropertiesGeneralModel general,
        TablePropertiesChangeTrackingModel? changeTracking = null,
        TablePropertiesExtendedPropertiesModel? extendedProperties = null,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(general);

        var steps = BuildApplySteps(general, changeTracking, extendedProperties);
        if (steps.Count == 0)
            return;

        for (var i = 0; i < steps.Count; i++)
        {
            progress?.Report((int)((i * 100L) / steps.Count));
            await session.ApplyBatchesAsync([steps[i].Batch], cancellationToken);
            steps[i].Commit();
        }

        progress?.Report(100);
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
