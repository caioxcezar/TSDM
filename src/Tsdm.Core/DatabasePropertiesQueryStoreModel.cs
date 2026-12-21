using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>Query Store page snapshot read from <c>sys.database_query_store_options</c> (DLG-004 §4; P2-015 §6).</summary>
/// <param name="ActualState">Server token of <c>actual_state_desc</c>: <c>OFF</c>, <c>READ_ONLY</c>, <c>READ_WRITE</c> or <c>ERROR</c>.</param>
/// <param name="DesiredState">Server token of <c>desired_state_desc</c>.</param>
/// <param name="WaitStatsCaptureMode"><c>ON</c> / <c>OFF</c>, or null when the server does not report it.</param>
/// <param name="CanEdit">False for databases that cannot use Query Store (master, tempdb).</param>
public sealed record DatabaseQueryStoreSnapshot(
    string DatabaseName,
    string ActualState,
    string DesiredState,
    long FlushIntervalSeconds,
    long IntervalLengthMinutes,
    long MaxStorageSizeMb,
    long CurrentStorageSizeMb,
    long MaxPlansPerQuery,
    string QueryCaptureMode,
    string SizeBasedCleanupMode,
    long StaleQueryThresholdDays,
    string? WaitStatsCaptureMode,
    double DatabaseSizeMb,
    bool CanEdit);

/// <summary>A Query Store page value that is not a whole number in its allowed range.</summary>
public sealed record DatabaseQueryStoreValidationError(string OptionId, long Minimum, long Maximum);

/// <summary>Stable ids of the Query Store page rows (DLG-004 Query Store page †).</summary>
public static class DatabaseQueryStoreOptionIds
{
    public const string OperationModeActual = "OperationModeActual";
    public const string OperationModeRequested = "OperationModeRequested";
    public const string DataFlushInterval = "DataFlushInterval";
    public const string StatisticsCollectionInterval = "StatisticsCollectionInterval";
    public const string MaxPlansPerQuery = "MaxPlansPerQuery";
    public const string MaxSize = "MaxSize";
    public const string CaptureMode = "CaptureMode";
    public const string SizeBasedCleanupMode = "SizeBasedCleanupMode";
    public const string StaleQueryThreshold = "StaleQueryThreshold";
    public const string WaitStatsCaptureMode = "WaitStatsCaptureMode";
}

/// <summary>State and T-SQL generator for the Database Properties Query Store page (DLG-004 §4; P2-015 §6, §9). OK and
/// Script emit only the changed <c>SET QUERY_STORE</c> options; <c>Purge Query Data</c> runs
/// <see cref="BuildPurgeBatch"/> on its own.</summary>
public sealed class DatabasePropertiesQueryStoreModel : INotifyPropertyChanged
{
    public const string Off = "OFF";
    public const string ReadOnly = "READ_ONLY";
    public const string ReadWrite = "READ_WRITE";
    public const string Custom = "CUSTOM";

    private static readonly (string Value, string Label)[] OperationModes =
        [(Off, "DatabaseQueryStoreModeOff"), (ReadOnly, "DatabaseQueryStoreModeReadOnly"), (ReadWrite, "DatabaseQueryStoreModeReadWrite")];

    /// <summary>INTERVAL_LENGTH_MINUTES accepts these values only.</summary>
    private static readonly (string Value, string Label)[] CollectionIntervals =
    [
        ("1", "DatabaseQueryStoreInterval1Minute"), ("5", "DatabaseQueryStoreInterval5Minutes"),
        ("10", "DatabaseQueryStoreInterval10Minutes"), ("15", "DatabaseQueryStoreInterval15Minutes"),
        ("30", "DatabaseQueryStoreInterval30Minutes"), ("60", "DatabaseQueryStoreInterval1Hour"),
        ("1440", "DatabaseQueryStoreInterval1Day")
    ];

    private static readonly (string Value, string Label)[] CaptureModes =
        [("ALL", "DatabaseQueryStoreCaptureAll"), ("AUTO", "DatabaseQueryStoreCaptureAuto"), ("NONE", "DatabaseQueryStoreCaptureNone")];

    private static readonly (string Value, string Label)[] CleanupModes =
        [(Off, "DatabaseQueryStoreValueOff"), ("AUTO", "DatabaseQueryStoreCleanupAuto")];

    private static readonly (string Value, string Label)[] OnOff =
        [("ON", "DatabaseQueryStoreValueOn"), (Off, "DatabaseQueryStoreValueOff")];

    // The numeric rows and their allowed ranges (whole numbers).
    private static readonly Dictionary<string, (long Minimum, long Maximum)> Ranges = new(StringComparer.Ordinal)
    {
        [DatabaseQueryStoreOptionIds.DataFlushInterval] = (1, int.MaxValue / 60),
        [DatabaseQueryStoreOptionIds.MaxPlansPerQuery] = (1, int.MaxValue),
        [DatabaseQueryStoreOptionIds.MaxSize] = (1, int.MaxValue),
        [DatabaseQueryStoreOptionIds.StaleQueryThreshold] = (1, int.MaxValue)
    };

    private readonly Func<string, string> _localize;
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _original = new(StringComparer.Ordinal);
    private DatabaseQueryStoreSnapshot? _snapshot;
    private IReadOnlyList<PropertyGridEntry> _entries = [];
    private bool _isOffline;

    public DatabasePropertiesQueryStoreModel(Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(localize);
        _localize = localize;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public DatabaseQueryStoreSnapshot? Snapshot => _snapshot;

    public bool IsLoaded => _snapshot is not null;

    public bool IsOffline
    {
        get => _isOffline;
        set
        {
            if (_isOffline == value)
                return;
            _isOffline = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    /// <summary>Property-grid rows for the current state; rebuilt when the requested operation mode turns Query Store
    /// on or off, since the other rows are editable only while it is on.</summary>
    public IReadOnlyList<PropertyGridEntry> Entries => _entries;

    /// <summary>Purge Query Data needs data to purge: Query Store must be on.</summary>
    public bool CanPurge =>
        !_isOffline && _snapshot is { CanEdit: true } s && !string.Equals(s.ActualState, Off, StringComparison.Ordinal);

    public bool HasChanges =>
        !_isOffline && _snapshot is { CanEdit: true } && _values.Any(pair => IsChanged(pair.Key));

    public void Load(DatabaseQueryStoreSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
        _values.Clear();
        // An ERROR state is requested back as the desired state when the user saves other changes.
        var requested = OperationModes.Any(mode => mode.Value == snapshot.DesiredState) ? snapshot.DesiredState : ReadWrite;
        _values[DatabaseQueryStoreOptionIds.OperationModeRequested] = requested;
        _values[DatabaseQueryStoreOptionIds.DataFlushInterval] = Number(Math.Max(1, snapshot.FlushIntervalSeconds / 60));
        _values[DatabaseQueryStoreOptionIds.StatisticsCollectionInterval] = Number(snapshot.IntervalLengthMinutes);
        _values[DatabaseQueryStoreOptionIds.MaxPlansPerQuery] = Number(snapshot.MaxPlansPerQuery);
        _values[DatabaseQueryStoreOptionIds.MaxSize] = Number(snapshot.MaxStorageSizeMb);
        _values[DatabaseQueryStoreOptionIds.CaptureMode] = snapshot.QueryCaptureMode;
        _values[DatabaseQueryStoreOptionIds.SizeBasedCleanupMode] = snapshot.SizeBasedCleanupMode;
        _values[DatabaseQueryStoreOptionIds.StaleQueryThreshold] = Number(snapshot.StaleQueryThresholdDays);
        if (snapshot.WaitStatsCaptureMode is { } wait)
            _values[DatabaseQueryStoreOptionIds.WaitStatsCaptureMode] = wait;
        _original.Clear();
        foreach (var pair in _values)
            _original[pair.Key] = pair.Value;
        OnPropertyChanged(nameof(Snapshot));
        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(CanPurge));
        RebuildEntries();
    }

    /// <summary>After Purge Query Data: takes the new state and disk usage but keeps the edits on the page.</summary>
    public void UpdateUsage(DatabaseQueryStoreSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (_snapshot is not { } current)
        {
            Load(snapshot);
            return;
        }
        _snapshot = current with
        {
            ActualState = snapshot.ActualState,
            CurrentStorageSizeMb = snapshot.CurrentStorageSizeMb,
            DatabaseSizeMb = snapshot.DatabaseSizeMb
        };
        OnPropertyChanged(nameof(Snapshot));
        OnPropertyChanged(nameof(CanPurge));
        RebuildEntries();
    }

    /// <summary>Current canonical value of one row: a server token or an invariant whole number.</summary>
    public string Value(string optionId) => _values.TryGetValue(optionId, out var value) ? value : string.Empty;

    /// <summary>Sets one editable row by its canonical value (also used by the grid through its entries).</summary>
    public void SetValue(string optionId, string value)
    {
        if (!_values.ContainsKey(optionId))
            throw new ArgumentException($"Unknown Query Store option '{optionId}'.", nameof(optionId));
        var next = (value ?? string.Empty).Trim();
        if (string.Equals(_values[optionId], next, StringComparison.Ordinal))
            return;
        var wasOn = IsOn;
        _values[optionId] = next;
        OnPropertyChanged(nameof(HasChanges));
        if (wasOn != IsOn)
            RebuildEntries();
    }

    /// <summary>True when the requested operation mode keeps Query Store on.</summary>
    public bool IsOn => !string.Equals(Value(DatabaseQueryStoreOptionIds.OperationModeRequested), Off, StringComparison.Ordinal);

    /// <summary>Checks the numeric rows that will be scripted.</summary>
    public DatabaseQueryStoreValidationError? Validate()
    {
        if (!HasChanges || !IsOn)
            return null;
        foreach (var (id, (minimum, maximum)) in Ranges)
        {
            if (!IsChanged(id))
                continue;
            if (!long.TryParse(Value(id), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
                number < minimum || number > maximum)
                return new DatabaseQueryStoreValidationError(id, minimum, maximum);
        }
        return null;
    }

    /// <summary>Builds the batches for the changed rows (P2-015 §9): <c>SET QUERY_STORE = OFF</c> when turned off;
    /// <c>SET QUERY_STORE = ON</c> before the options when turned on; then one <c>SET QUERY_STORE (…)</c> with the
    /// changed options.</summary>
    public IReadOnlyList<string> BuildBatches()
    {
        if (!HasChanges || _snapshot is not { } snapshot)
            return [];
        var target = "ALTER DATABASE " + QuoteIdentifier(snapshot.DatabaseName) + " SET QUERY_STORE";
        if (!IsOn)
            return [target + " = OFF;"];

        var batches = new List<string>();
        var wasOff = string.Equals(_original[DatabaseQueryStoreOptionIds.OperationModeRequested], Off, StringComparison.Ordinal);
        if (wasOff)
            batches.Add(target + " = ON;");
        var settings = new List<string>();
        Add(DatabaseQueryStoreOptionIds.OperationModeRequested, v => "OPERATION_MODE = " + v, always: wasOff);
        Add(DatabaseQueryStoreOptionIds.DataFlushInterval,
            v => "DATA_FLUSH_INTERVAL_SECONDS = " + Number(long.Parse(v, CultureInfo.InvariantCulture) * 60));
        Add(DatabaseQueryStoreOptionIds.StatisticsCollectionInterval, v => "INTERVAL_LENGTH_MINUTES = " + v);
        Add(DatabaseQueryStoreOptionIds.MaxSize, v => "MAX_STORAGE_SIZE_MB = " + v);
        Add(DatabaseQueryStoreOptionIds.CaptureMode, v => "QUERY_CAPTURE_MODE = " + v);
        Add(DatabaseQueryStoreOptionIds.SizeBasedCleanupMode, v => "SIZE_BASED_CLEANUP_MODE = " + v);
        Add(DatabaseQueryStoreOptionIds.StaleQueryThreshold, v => "CLEANUP_POLICY = (STALE_QUERY_THRESHOLD_DAYS = " + v + ")");
        Add(DatabaseQueryStoreOptionIds.MaxPlansPerQuery, v => "MAX_PLANS_PER_QUERY = " + v);
        Add(DatabaseQueryStoreOptionIds.WaitStatsCaptureMode, v => "WAIT_STATS_CAPTURE_MODE = " + v);
        if (settings.Count > 0)
            batches.Add(target + " (" + string.Join(", ", settings) + ");");
        return batches;

        void Add(string id, Func<string, string> format, bool always = false)
        {
            if (_values.TryGetValue(id, out var value) && (always || IsChanged(id)))
                settings.Add(format(value));
        }
    }

    /// <summary>Purge Query Data: <c>ALTER DATABASE … SET QUERY_STORE CLEAR</c> (P2-015 §9).</summary>
    public string BuildPurgeBatch()
    {
        var snapshot = _snapshot ?? throw new InvalidOperationException("The Query Store page is not loaded.");
        return "ALTER DATABASE " + QuoteIdentifier(snapshot.DatabaseName) + " SET QUERY_STORE CLEAR;";
    }

    /// <summary>Current Disk Usage pies: Query Store against the rest of the database, and Query Store used against
    /// the rest of its maximum size (megabytes).</summary>
    public (double QueryStoreMb, double OtherDatabaseMb, double AvailableMb) DiskUsage()
    {
        if (_snapshot is not { } s)
            return (0, 0, 0);
        var used = Math.Max(0, s.CurrentStorageSizeMb);
        return (used, Math.Max(0, s.DatabaseSizeMb - used), Math.Max(0, s.MaxStorageSizeMb - used));
    }

    private bool IsChanged(string id) =>
        _values.TryGetValue(id, out var value) &&
        (!_original.TryGetValue(id, out var original) || !string.Equals(value, original, StringComparison.Ordinal));

    private void RebuildEntries()
    {
        if (_snapshot is not { } snapshot)
            return;
        var general = Category("General");
        var monitoring = Category("Monitoring");
        var retention = Category("Retention");
        var wait = Category("WaitStatistics");
        var canEdit = snapshot.CanEdit && !_isOffline;
        var on = canEdit && IsOn;
        var entries = new List<PropertyGridEntry>
        {
            ReadOnlyEntry(DatabaseQueryStoreOptionIds.OperationModeActual, general, ActualStateLabel(snapshot.ActualState)),
            Entry(DatabaseQueryStoreOptionIds.OperationModeRequested, general, canEdit, OperationModes),
            Entry(DatabaseQueryStoreOptionIds.DataFlushInterval, monitoring, on),
            Entry(DatabaseQueryStoreOptionIds.StatisticsCollectionInterval, monitoring, on, CollectionIntervals),
            Entry(DatabaseQueryStoreOptionIds.MaxPlansPerQuery, retention, on),
            Entry(DatabaseQueryStoreOptionIds.MaxSize, retention, on),
            Entry(DatabaseQueryStoreOptionIds.CaptureMode, retention, on, CaptureModes),
            Entry(DatabaseQueryStoreOptionIds.SizeBasedCleanupMode, retention, on, CleanupModes),
            Entry(DatabaseQueryStoreOptionIds.StaleQueryThreshold, retention, on)
        };
        if (_values.ContainsKey(DatabaseQueryStoreOptionIds.WaitStatsCaptureMode))
            entries.Add(Entry(DatabaseQueryStoreOptionIds.WaitStatsCaptureMode, wait, on, OnOff));
        _entries = entries;
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(HasChanges));
    }

    private PropertyCategory Category(string id) => new(id, _localize("DatabaseQueryStoreCategory" + id));

    private PropertyGridEntry ReadOnlyEntry(string id, PropertyCategory category, string value) =>
        new(id, _localize("DatabaseQueryStore" + id), category, _localize("DatabaseQueryStore" + id + "Description"), value);

    private PropertyGridEntry Entry(string id, PropertyCategory category, bool editable, (string Value, string Label)[]? choices = null)
    {
        var value = Value(id);
        // A value the drop-down does not offer (for example a Custom capture policy) is shown read-only.
        var known = choices == null || choices.Any(choice => choice.Value == value);
        var label = _localize("DatabaseQueryStore" + id);
        var description = _localize("DatabaseQueryStore" + id + "Description");
        if (!editable || !known)
            return new(id, label, category, description, DisplayValue(value, choices));
        var entry = new PropertyGridEntry(id, label, category, description, value,
            choices == null ? PropertyEditorKind.Text : PropertyEditorKind.Choice,
            defaultValue: _original.TryGetValue(id, out var original) ? original : null,
            choices: choices?.Select(choice => new PropertyChoice(choice.Value, _localize(choice.Label))).ToArray());
        entry.PropertyChanged += (_, _) => SetValue(id, entry.Value);
        return entry;
    }

    private string DisplayValue(string value, (string Value, string Label)[]? choices)
    {
        if (choices?.FirstOrDefault(choice => choice.Value == value) is { Label: not null } match)
            return _localize(match.Label);
        return string.Equals(value, Custom, StringComparison.Ordinal) ? _localize("DatabaseQueryStoreCaptureCustom") : value;
    }

    private string ActualStateLabel(string state) => state switch
    {
        Off => _localize("DatabaseQueryStoreModeOff"),
        ReadOnly => _localize("DatabaseQueryStoreModeReadOnly"),
        ReadWrite => _localize("DatabaseQueryStoreModeReadWrite"),
        "ERROR" => _localize("DatabaseQueryStoreModeError"),
        _ => state
    };

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
