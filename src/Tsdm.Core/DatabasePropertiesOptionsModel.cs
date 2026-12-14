using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Tsdm.Core;

/// <summary>Stable option identifiers shared by the Options page model and the SqlClient loader (DLG-004 §4).</summary>
public static class DatabaseOptionIds
{
    public const string AutoClose = "AutoClose";
    public const string AutoCreateIncrementalStatistics = "AutoCreateIncrementalStatistics";
    public const string AutoCreateStatistics = "AutoCreateStatistics";
    public const string AutoShrink = "AutoShrink";
    public const string AutoUpdateStatistics = "AutoUpdateStatistics";
    public const string AutoUpdateStatisticsAsync = "AutoUpdateStatisticsAsync";

    public const string DefaultFulltextLanguageLcid = "DefaultFulltextLanguageLcid";
    public const string DefaultLanguage = "DefaultLanguage";
    public const string NestedTriggersEnabled = "NestedTriggersEnabled";
    public const string TransformNoiseWords = "TransformNoiseWords";
    public const string TwoDigitYearCutoff = "TwoDigitYearCutoff";

    public const string CloseCursorOnCommit = "CloseCursorOnCommit";
    public const string DefaultCursor = "DefaultCursor";

    public const string LegacyCardinalityEstimation = "LegacyCardinalityEstimation";
    public const string LegacyCardinalityEstimationForSecondary = "LegacyCardinalityEstimationForSecondary";
    public const string MaxDop = "MaxDop";
    public const string MaxDopForSecondary = "MaxDopForSecondary";
    public const string ParameterSniffing = "ParameterSniffing";
    public const string ParameterSniffingForSecondary = "ParameterSniffingForSecondary";
    public const string QueryOptimizerFixes = "QueryOptimizerFixes";
    public const string QueryOptimizerFixesForSecondary = "QueryOptimizerFixesForSecondary";

    public const string FilestreamDirectoryName = "FilestreamDirectoryName";
    public const string FilestreamNonTransactedAccess = "FilestreamNonTransactedAccess";

    public const string AllowSnapshotIsolation = "AllowSnapshotIsolation";
    public const string AnsiNullDefault = "AnsiNullDefault";
    public const string AnsiNullsEnabled = "AnsiNullsEnabled";
    public const string AnsiPaddingEnabled = "AnsiPaddingEnabled";
    public const string AnsiWarningsEnabled = "AnsiWarningsEnabled";
    public const string ArithmeticAbortEnabled = "ArithmeticAbortEnabled";
    public const string ConcatenateNullYieldsNull = "ConcatenateNullYieldsNull";
    public const string CrossDatabaseOwnershipChaining = "CrossDatabaseOwnershipChaining";
    public const string DateCorrelationOptimization = "DateCorrelationOptimization";
    public const string DelayedDurability = "DelayedDurability";
    public const string ReadCommittedSnapshot = "ReadCommittedSnapshot";
    public const string NumericRoundAbort = "NumericRoundAbort";
    public const string Parameterization = "Parameterization";
    public const string QuotedIdentifiers = "QuotedIdentifiers";
    public const string RecursiveTriggers = "RecursiveTriggers";
    public const string Trustworthy = "Trustworthy";
    public const string VarDecimalStorageFormat = "VarDecimalStorageFormat";

    public const string PageVerify = "PageVerify";
    public const string TargetRecoveryTime = "TargetRecoveryTime";

    public const string BrokerEnabled = "BrokerEnabled";
    public const string HonorBrokerPriority = "HonorBrokerPriority";
    public const string ServiceBrokerIdentifier = "ServiceBrokerIdentifier";

    public const string DatabaseReadOnly = "DatabaseReadOnly";
    public const string DatabaseState = "DatabaseState";
    public const string EncryptionEnabled = "EncryptionEnabled";
    public const string RestrictAccess = "RestrictAccess";
}

/// <summary>Options page snapshot loaded on first visit (DLG-004 §4, §5, §9).</summary>
/// <param name="Options">Canonical values keyed by <see cref="DatabaseOptionIds"/>: <c>True</c>/<c>False</c>,
/// enumeration tokens (for example <c>CHECKSUM</c>), or invariant numbers. Missing keys load as empty.</param>
public sealed record DatabaseOptionsSnapshot(
    string DatabaseName,
    string Collation,
    string RecoveryModel,
    int CompatibilityLevel,
    string ContainmentType,
    IReadOnlyList<string> Collations,
    IReadOnlyList<int> CompatibilityLevels,
    bool ContainmentSupported,
    IReadOnlyDictionary<string, string> Options,
    IReadOnlyList<PropertyChoice> Languages,
    bool FilestreamEnabled,
    int? InheritedCompatibilityLevel = null,
    bool IsNewDatabase = false);

/// <summary>Validation errors for the Options page grid (DLG-004 §5).</summary>
public sealed record DatabaseOptionsValidationError(string OptionId, long Minimum, long Maximum, bool AllowsPrimary);

/// <summary>Product names used to label compatibility levels as <c>&lt;product version name&gt; (&lt;level&gt;)</c> (DLG-004 §5).</summary>
public static class DatabaseCompatibilityLevels
{
    public const int Minimum = 100;

    private static readonly Dictionary<int, string> ProductNames = new()
    {
        [100] = "SQL Server 2008",
        [110] = "SQL Server 2012",
        [120] = "SQL Server 2014",
        [130] = "SQL Server 2016",
        [140] = "SQL Server 2017",
        [150] = "SQL Server 2019",
        [160] = "SQL Server 2022",
        [170] = "SQL Server 2025"
    };

    /// <summary>Levels 100 through the engine's own level (major version × 10), plus the current level if outside.</summary>
    public static IReadOnlyList<int> Supported(int productMajorVersion, int currentLevel)
    {
        var levels = new SortedSet<int>();
        for (var level = Minimum; level <= productMajorVersion * 10; level += 10)
            levels.Add(level);
        if (currentLevel > 0)
            levels.Add(currentLevel);
        return levels.ToArray();
    }

    public static string FormatLabel(int level) =>
        ProductNames.TryGetValue(level, out var name)
            ? string.Create(CultureInfo.InvariantCulture, $"{name} ({level})")
            : level.ToString(CultureInfo.InvariantCulture);
}

/// <summary>State and T-SQL generator for the Database Properties Options page (DLG-004 §4, §5, §7, §9).</summary>
public sealed class DatabasePropertiesOptionsModel : INotifyPropertyChanged
{
    public const string RecoveryFull = "FULL";
    public const string RecoveryBulkLogged = "BULK_LOGGED";
    public const string RecoverySimple = "SIMPLE";
    public const string ContainmentNone = "NONE";
    public const string ContainmentPartial = "PARTIAL";

    private const string True = "True";
    private const string False = "False";
    private const string SingleUser = "SINGLE_USER";

    private static readonly PropertyChoice[] OnOffChoices =
    [
        new("ON", "DatabaseOptionsValueOn"),
        new("OFF", "DatabaseOptionsValueOff")
    ];

    private static readonly PropertyChoice[] SecondaryChoices =
    [
        new("PRIMARY", "DatabaseOptionsValuePrimary"),
        new("ON", "DatabaseOptionsValueOn"),
        new("OFF", "DatabaseOptionsValueOff")
    ];

    /// <summary>Every grid row from DLG-004 §4 in table order; the order is also the scripting order.</summary>
    internal static readonly IReadOnlyList<OptionDefinition> Definitions =
    [
        // Automatic
        Bool(DatabaseOptionIds.AutoClose, "Automatic", v => $"AUTO_CLOSE {OnOff(v)}"),
        new(DatabaseOptionIds.AutoCreateIncrementalStatistics, "Automatic", PropertyEditorKind.Boolean, OptionStage.Set, null),
        new(DatabaseOptionIds.AutoCreateStatistics, "Automatic", PropertyEditorKind.Boolean, OptionStage.Set, null),
        Bool(DatabaseOptionIds.AutoShrink, "Automatic", v => $"AUTO_SHRINK {OnOff(v)}"),
        Bool(DatabaseOptionIds.AutoUpdateStatistics, "Automatic", v => $"AUTO_UPDATE_STATISTICS {OnOff(v)}"),
        Bool(DatabaseOptionIds.AutoUpdateStatisticsAsync, "Automatic", v => $"AUTO_UPDATE_STATISTICS_ASYNC {OnOff(v)}"),

        // Containment (editable only when containment is not None)
        Number(DatabaseOptionIds.DefaultFulltextLanguageLcid, "Containment", 0, int.MaxValue, v => $"DEFAULT_FULLTEXT_LANGUAGE = {v}") with { ContainmentOnly = true },
        new(DatabaseOptionIds.DefaultLanguage, "Containment", PropertyEditorKind.Choice, OptionStage.Set, v => $"DEFAULT_LANGUAGE = {v}") { ContainmentOnly = true, UsesLanguages = true },
        Bool(DatabaseOptionIds.NestedTriggersEnabled, "Containment", v => $"NESTED_TRIGGERS = {OnOff(v)}") with { ContainmentOnly = true },
        Bool(DatabaseOptionIds.TransformNoiseWords, "Containment", v => $"TRANSFORM_NOISE_WORDS = {OnOff(v)}") with { ContainmentOnly = true },
        Number(DatabaseOptionIds.TwoDigitYearCutoff, "Containment", 1753, 9999, v => $"TWO_DIGIT_YEAR_CUTOFF = {v}") with { ContainmentOnly = true },

        // Cursor
        Bool(DatabaseOptionIds.CloseCursorOnCommit, "Cursor", v => $"CURSOR_CLOSE_ON_COMMIT {OnOff(v)}"),
        // DLG-004 §4: Default Cursor True = LOCAL, False = GLOBAL.
        Bool(DatabaseOptionIds.DefaultCursor, "Cursor", v => v == True ? "CURSOR_DEFAULT LOCAL" : "CURSOR_DEFAULT GLOBAL"),

        // Database Scoped Configurations
        Choice(DatabaseOptionIds.LegacyCardinalityEstimation, "DatabaseScopedConfigurations", OnOffChoices, v => $"SET LEGACY_CARDINALITY_ESTIMATION = {v}", OptionStage.Scoped),
        Choice(DatabaseOptionIds.LegacyCardinalityEstimationForSecondary, "DatabaseScopedConfigurations", SecondaryChoices, v => $"FOR SECONDARY SET LEGACY_CARDINALITY_ESTIMATION = {v}", OptionStage.Scoped),
        Number(DatabaseOptionIds.MaxDop, "DatabaseScopedConfigurations", 0, 32767, v => $"SET MAXDOP = {v}", OptionStage.Scoped),
        Number(DatabaseOptionIds.MaxDopForSecondary, "DatabaseScopedConfigurations", 0, 32767, v => $"FOR SECONDARY SET MAXDOP = {v}", OptionStage.Scoped) with { AllowsPrimary = true },
        Choice(DatabaseOptionIds.ParameterSniffing, "DatabaseScopedConfigurations", OnOffChoices, v => $"SET PARAMETER_SNIFFING = {v}", OptionStage.Scoped),
        Choice(DatabaseOptionIds.ParameterSniffingForSecondary, "DatabaseScopedConfigurations", SecondaryChoices, v => $"FOR SECONDARY SET PARAMETER_SNIFFING = {v}", OptionStage.Scoped),
        Choice(DatabaseOptionIds.QueryOptimizerFixes, "DatabaseScopedConfigurations", OnOffChoices, v => $"SET QUERY_OPTIMIZER_HOTFIXES = {v}", OptionStage.Scoped),
        Choice(DatabaseOptionIds.QueryOptimizerFixesForSecondary, "DatabaseScopedConfigurations", SecondaryChoices, v => $"FOR SECONDARY SET QUERY_OPTIMIZER_HOTFIXES = {v}", OptionStage.Scoped),

        // FILESTREAM (only when FILESTREAM is enabled on the server)
        new(DatabaseOptionIds.FilestreamDirectoryName, "Filestream", PropertyEditorKind.Text, OptionStage.Set, v => $"FILESTREAM( DIRECTORY_NAME = N{QuoteString(v)} )") { FilestreamOnly = true },
        Choice(DatabaseOptionIds.FilestreamNonTransactedAccess, "Filestream",
            [new("OFF", "DatabaseOptionsValueFilestreamOff"), new("READ_ONLY", "DatabaseOptionsValueFilestreamReadOnly"), new("FULL", "DatabaseOptionsValueFilestreamFull")],
            v => $"FILESTREAM( NON_TRANSACTED_ACCESS = {v} )") with { FilestreamOnly = true },

        // Miscellaneous
        Bool(DatabaseOptionIds.AllowSnapshotIsolation, "Miscellaneous", v => $"ALLOW_SNAPSHOT_ISOLATION {OnOff(v)}") with { NoTermination = true },
        Bool(DatabaseOptionIds.AnsiNullDefault, "Miscellaneous", v => $"ANSI_NULL_DEFAULT {OnOff(v)}"),
        Bool(DatabaseOptionIds.AnsiNullsEnabled, "Miscellaneous", v => $"ANSI_NULLS {OnOff(v)}"),
        Bool(DatabaseOptionIds.AnsiPaddingEnabled, "Miscellaneous", v => $"ANSI_PADDING {OnOff(v)}"),
        Bool(DatabaseOptionIds.AnsiWarningsEnabled, "Miscellaneous", v => $"ANSI_WARNINGS {OnOff(v)}"),
        Bool(DatabaseOptionIds.ArithmeticAbortEnabled, "Miscellaneous", v => $"ARITHABORT {OnOff(v)}"),
        Bool(DatabaseOptionIds.ConcatenateNullYieldsNull, "Miscellaneous", v => $"CONCAT_NULL_YIELDS_NULL {OnOff(v)}"),
        ReadOnly(DatabaseOptionIds.CrossDatabaseOwnershipChaining, "Miscellaneous", isBoolean: true),
        Bool(DatabaseOptionIds.DateCorrelationOptimization, "Miscellaneous", v => $"DATE_CORRELATION_OPTIMIZATION {OnOff(v)}"),
        Choice(DatabaseOptionIds.DelayedDurability, "Miscellaneous",
            [new("DISABLED", "DatabaseOptionsValueDisabled"), new("ALLOWED", "DatabaseOptionsValueAllowed"), new("FORCED", "DatabaseOptionsValueForced")],
            v => $"DELAYED_DURABILITY = {v}"),
        Bool(DatabaseOptionIds.ReadCommittedSnapshot, "Miscellaneous", v => $"READ_COMMITTED_SNAPSHOT {OnOff(v)}"),
        Bool(DatabaseOptionIds.NumericRoundAbort, "Miscellaneous", v => $"NUMERIC_ROUNDABORT {OnOff(v)}"),
        Choice(DatabaseOptionIds.Parameterization, "Miscellaneous",
            [new("SIMPLE", "DatabaseOptionsValueSimple"), new("FORCED", "DatabaseOptionsValueForced")],
            v => $"PARAMETERIZATION {v}"),
        Bool(DatabaseOptionIds.QuotedIdentifiers, "Miscellaneous", v => $"QUOTED_IDENTIFIER {OnOff(v)}"),
        Bool(DatabaseOptionIds.RecursiveTriggers, "Miscellaneous", v => $"RECURSIVE_TRIGGERS {OnOff(v)}"),
        ReadOnly(DatabaseOptionIds.Trustworthy, "Miscellaneous", isBoolean: true),
        ReadOnly(DatabaseOptionIds.VarDecimalStorageFormat, "Miscellaneous", isBoolean: true),

        // Recovery
        Choice(DatabaseOptionIds.PageVerify, "Recovery",
            [new("NONE", "DatabaseOptionsValuePageVerifyNone"), new("TORN_PAGE_DETECTION", "DatabaseOptionsValueTornPageDetection"), new("CHECKSUM", "DatabaseOptionsValueChecksum")],
            v => $"PAGE_VERIFY {v}"),
        Number(DatabaseOptionIds.TargetRecoveryTime, "Recovery", 0, int.MaxValue, v => $"TARGET_RECOVERY_TIME = {v} SECONDS"),

        // Service Broker
        Bool(DatabaseOptionIds.BrokerEnabled, "ServiceBroker", v => v == True ? "ENABLE_BROKER" : "DISABLE_BROKER"),
        Bool(DatabaseOptionIds.HonorBrokerPriority, "ServiceBroker", v => $"HONOR_BROKER_PRIORITY {OnOff(v)}"),
        ReadOnly(DatabaseOptionIds.ServiceBrokerIdentifier, "ServiceBroker"),

        // State
        Bool(DatabaseOptionIds.DatabaseReadOnly, "State", v => v == True ? "READ_ONLY" : "READ_WRITE"),
        ReadOnly(DatabaseOptionIds.DatabaseState, "State"),
        Bool(DatabaseOptionIds.EncryptionEnabled, "State", v => $"ENCRYPTION {OnOff(v)}") with { NoTermination = true, ExistingDatabaseOnly = true },
        Choice(DatabaseOptionIds.RestrictAccess, "State",
            [new("MULTI_USER", "DatabaseOptionsValueMultiUser"), new(SingleUser, "DatabaseOptionsValueSingleUser"), new("RESTRICTED_USER", "DatabaseOptionsValueRestrictedUser")],
            v => v)
    ];

    /// <summary>Category resource keys in display order; FILESTREAM appears only when enabled on the server.</summary>
    public static readonly IReadOnlyList<string> CategoryIds =
    [
        "Automatic", "Containment", "Cursor", "DatabaseScopedConfigurations", "Filestream",
        "Miscellaneous", "Recovery", "ServiceBroker", "State"
    ];

    private readonly Dictionary<string, string> _original = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly Func<string, string> _localize;
    private DatabaseOptionsSnapshot? _snapshot;
    private string _collation = string.Empty;
    private string _recoveryModel = RecoveryFull;
    private int _compatibilityLevel;
    private string _containmentType = ContainmentNone;
    private bool _isOffline;
    private IReadOnlyList<PropertyGridEntry> _entries = [];

    public DatabasePropertiesOptionsModel(Func<string, string> localize)
    {
        _localize = localize ?? throw new ArgumentNullException(nameof(localize));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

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

    public string DatabaseName => _snapshot?.DatabaseName ?? string.Empty;

    public IReadOnlyList<string> Collations => _snapshot?.Collations ?? [];

    public IReadOnlyList<PropertyChoice> RecoveryModels =>
    [
        new(RecoveryFull, _localize("DatabaseOptionsRecoveryFull")),
        new(RecoveryBulkLogged, _localize("DatabaseOptionsRecoveryBulkLogged")),
        new(RecoverySimple, _localize("DatabaseOptionsRecoverySimple"))
    ];

    public IReadOnlyList<PropertyChoice> CompatibilityLevels =>
        (_snapshot?.CompatibilityLevels ?? [])
            .Select(level => new PropertyChoice(level.ToString(CultureInfo.InvariantCulture), DatabaseCompatibilityLevels.FormatLabel(level)))
            .ToArray();

    public IReadOnlyList<PropertyChoice> ContainmentTypes =>
    [
        new(ContainmentNone, _localize("DatabaseOptionsContainmentNone")),
        new(ContainmentPartial, _localize("DatabaseOptionsContainmentPartial"))
    ];

    /// <summary>DLG-004 §5: Partial is offered only when the server allows contained databases.</summary>
    public bool CanEditContainment =>
        _snapshot is { } s && (s.ContainmentSupported || IsPartial(s.ContainmentType));

    public string Collation
    {
        get => _collation;
        set
        {
            // Collation names are scripted unquoted, so only names the server listed are accepted.
            if (value is null || (_snapshot is { } s && value != s.Collation && !s.Collations.Contains(value, StringComparer.Ordinal)))
                return;
            SetHeader(ref _collation, value, nameof(CollationChanged));
        }
    }

    public string RecoveryModel
    {
        get => _recoveryModel;
        set
        {
            if (value is RecoveryFull or RecoveryBulkLogged or RecoverySimple)
                SetHeader(ref _recoveryModel, value);
        }
    }

    public int CompatibilityLevel
    {
        get => _compatibilityLevel;
        set
        {
            if (_compatibilityLevel == value)
                return;
            _compatibilityLevel = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChanges));
        }
    }

    public string ContainmentType
    {
        get => _containmentType;
        set
        {
            if (!CanEditContainment || value is not (ContainmentNone or ContainmentPartial))
                return;
            var wasPartial = IsPartial(_containmentType);
            SetHeader(ref _containmentType, value);
            if (wasPartial != IsPartial(_containmentType))
                RebuildEntries();
        }
    }

    /// <summary>DLG-004 §7.4: warn that a collation change needs exclusive access and affects only new objects.</summary>
    public bool CollationChanged =>
        _snapshot is { } s && _collation.Length > 0 && !string.Equals(_collation, s.Collation, StringComparison.Ordinal);

    /// <summary>DLG-004 §7.5: warn that switching to SINGLE_USER closes other connections.</summary>
    public bool SingleUserSelected =>
        IsChanged(DatabaseOptionIds.RestrictAccess) &&
        string.Equals(Value(DatabaseOptionIds.RestrictAccess), SingleUser, StringComparison.Ordinal);

    /// <summary>Property-grid rows for the current state; rebuilt when containment switches between None and Partial.</summary>
    public IReadOnlyList<PropertyGridEntry> Entries => _entries;

    public bool HasChanges =>
        !_isOffline && _snapshot is { } s &&
        (CollationChanged ||
         !string.Equals(_recoveryModel, s.RecoveryModel, StringComparison.Ordinal) ||
         _compatibilityLevel != s.CompatibilityLevel ||
         ContainmentChanged ||
         AutoCreateStatisticsChanged ||
         Definitions.Any(definition => IsScripted(definition)));

    private bool ContainmentChanged =>
        _snapshot is { } s && !string.Equals(_containmentType, s.ContainmentType, StringComparison.Ordinal);

    public void Load(DatabaseOptionsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
        _collation = snapshot.Collation;
        _recoveryModel = snapshot.RecoveryModel;
        _compatibilityLevel = snapshot.CompatibilityLevel;
        _containmentType = snapshot.ContainmentType;
        _original.Clear();
        _values.Clear();
        foreach (var definition in Definitions)
        {
            var value = snapshot.Options.TryGetValue(definition.Id, out var loaded) ? loaded ?? string.Empty : string.Empty;
            _original[definition.Id] = value;
            _values[definition.Id] = value;
        }

        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(DatabaseName));
        OnPropertyChanged(nameof(Collations));
        OnPropertyChanged(nameof(CompatibilityLevels));
        OnPropertyChanged(nameof(CanEditContainment));
        OnPropertyChanged(nameof(Collation));
        OnPropertyChanged(nameof(RecoveryModel));
        OnPropertyChanged(nameof(CompatibilityLevel));
        OnPropertyChanged(nameof(ContainmentType));
        RebuildEntries();
    }

    /// <summary>Current canonical value of one grid option.</summary>
    public string Value(string optionId) => _values.TryGetValue(optionId, out var value) ? value : string.Empty;

    /// <summary>Sets one grid option by its canonical value (also used by the grid through its entries).</summary>
    public void SetValue(string optionId, string value)
    {
        if (!_values.ContainsKey(optionId))
            throw new ArgumentException($"Unknown database option '{optionId}'.", nameof(optionId));

        var next = value ?? string.Empty;
        if (string.Equals(_values[optionId], next, StringComparison.Ordinal) || !IsAllowedValue(optionId, next))
            return;
        var coupledOption = (optionId, next) switch
        {
            (DatabaseOptionIds.AutoCreateIncrementalStatistics, True) => DatabaseOptionIds.AutoCreateStatistics,
            (DatabaseOptionIds.AutoCreateStatistics, False) => DatabaseOptionIds.AutoCreateIncrementalStatistics,
            _ => null
        };
        _values[optionId] = next;
        if (coupledOption is not null)
        {
            _values[coupledOption] = next;
            UpdateEntryValue(coupledOption, next);
        }

        UpdateEntryValue(optionId, next);
        OnPropertyChanged(nameof(HasChanges));
        if (optionId == DatabaseOptionIds.RestrictAccess)
            OnPropertyChanged(nameof(SingleUserSelected));
    }

    private void UpdateEntryValue(string optionId, string value)
    {
        if (_entries.FirstOrDefault(entry => entry.Id == optionId) is { } entry && entry.Editor != PropertyEditorKind.ReadOnly)
            entry.Value = value;
    }

    private bool AutoCreateStatisticsChanged =>
        IsChanged(DatabaseOptionIds.AutoCreateStatistics) || IsChanged(DatabaseOptionIds.AutoCreateIncrementalStatistics);

    public DatabaseOptionsValidationError? Validate()
    {
        if (_isOffline || _snapshot is null)
            return null;

        foreach (var definition in Definitions)
        {
            if (definition.Maximum is not { } max || !IsScripted(definition))
                continue;

            var text = Value(definition.Id).Trim();
            if (definition.AllowsPrimary && (text.Length == 0 || string.Equals(text, "PRIMARY", StringComparison.OrdinalIgnoreCase)))
                continue;
            if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ||
                number < definition.Minimum || number > max)
                return new DatabaseOptionsValidationError(definition.Id, definition.Minimum, max, definition.AllowsPrimary);
        }

        return null;
    }

    /// <summary>Builds ordered batches for only the changed values: SET options, collation, scoped configurations (DLG-004 §7.2, §9).</summary>
    public IReadOnlyList<string> BuildBatches()
    {
        if (!HasChanges || _snapshot is not { } snapshot)
            return [];
        return BuildBatchesCore(snapshot.DatabaseName, includeContainment: true, includeCollation: true, snapshot.CompatibilityLevel,
            deferReadOnly: false, emitDeferredReadOnly: false);
    }

    /// <summary>Builds post-<c>CREATE DATABASE</c> batches for a new database (DLG-005 §7.4, §9).
    /// Containment and collation are emitted in <c>CREATE DATABASE</c> itself and are excluded here.</summary>
    public IReadOnlyList<string> BuildPostCreateBatches(string databaseName) =>
        BuildPostCreateBatches(databaseName, emitDeferredReadOnly: true);

    internal IReadOnlyList<string> BuildPostCreateBatches(string databaseName, bool emitDeferredReadOnly)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        if (_isOffline || _snapshot is not { } snapshot)
            return [];
        var inheritedCompatibility = snapshot.InheritedCompatibilityLevel ?? snapshot.CompatibilityLevel;
        if (!HasChanges && _compatibilityLevel == inheritedCompatibility)
            return [];
        return BuildBatchesCore(databaseName.Trim(), includeContainment: false, includeCollation: false, inheritedCompatibility,
            deferReadOnly: true, emitDeferredReadOnly);
    }

    public bool SetsReadOnly =>
        !_isOffline && _snapshot is not null &&
        Value(DatabaseOptionIds.DatabaseReadOnly) == True && IsChanged(DatabaseOptionIds.DatabaseReadOnly);

    internal string? BuildDeferredReadOnlyBatch(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        if (!SetsReadOnly)
            return null;

        return "USE [master];" + Environment.NewLine +
               $"ALTER DATABASE {QuoteIdentifier(databaseName.Trim())} SET READ_ONLY WITH NO_WAIT;";
    }

    private IReadOnlyList<string> BuildBatchesCore(
        string databaseName,
        bool includeContainment,
        bool includeCollation,
        int baselineCompatibilityLevel,
        bool deferReadOnly,
        bool emitDeferredReadOnly)
    {
        if (_snapshot is not { } snapshot)
            return [];
        if (Validate() is not null)
            throw new InvalidOperationException("Database options must be validated before scripting.");

        var db = QuoteIdentifier(databaseName);
        var batches = new List<string>();

        // Containment first so that the containment rows that follow are valid.
        if (includeContainment && ContainmentChanged)
            batches.Add($"ALTER DATABASE {db} SET CONTAINMENT = {_containmentType} WITH NO_WAIT;");
        if (!string.Equals(_recoveryModel, snapshot.RecoveryModel, StringComparison.Ordinal))
            batches.Add($"ALTER DATABASE {db} SET RECOVERY {_recoveryModel} WITH NO_WAIT;");
        if (_compatibilityLevel != baselineCompatibilityLevel)
            batches.Add(string.Create(CultureInfo.InvariantCulture, $"ALTER DATABASE {db} SET COMPATIBILITY_LEVEL = {_compatibilityLevel};"));

        if (AutoCreateStatisticsChanged)
        {
            var setting = Value(DatabaseOptionIds.AutoCreateStatistics) == True
                ? $"ON (INCREMENTAL = {OnOff(Value(DatabaseOptionIds.AutoCreateIncrementalStatistics))})"
                : "OFF";
            batches.Add($"ALTER DATABASE {db} SET AUTO_CREATE_STATISTICS {setting} WITH NO_WAIT;");
        }

        foreach (var definition in Definitions.Where(d => d.Stage == OptionStage.Set && IsScripted(d)))
        {
            if (deferReadOnly &&
                definition.Id == DatabaseOptionIds.DatabaseReadOnly &&
                ScriptValue(definition) == True)
            {
                continue;
            }

            var clause = definition.Script!(ScriptValue(definition));
            if (definition.NoTermination)
            {
                batches.Add($"ALTER DATABASE {db} SET {clause};");
                continue;
            }

            var termination = definition.Id == DatabaseOptionIds.RestrictAccess && clause == SingleUser
                ? "WITH ROLLBACK IMMEDIATE"
                : "WITH NO_WAIT";
            batches.Add($"ALTER DATABASE {db} SET {clause} {termination};");
        }

        if (includeCollation && CollationChanged)
            batches.Add($"ALTER DATABASE {db} COLLATE {_collation};");

        var scoped = Definitions.Where(d => d.Stage == OptionStage.Scoped && IsScripted(d)).ToArray();
        if (scoped.Length > 0)
        {
            var sb = new StringBuilder();
            sb.Append("USE ").Append(db).Append(';');
            foreach (var definition in scoped)
                sb.AppendLine().Append("ALTER DATABASE SCOPED CONFIGURATION ").Append(definition.Script!(ScriptValue(definition))).Append(';');
            batches.Add(sb.ToString());
        }

        if (deferReadOnly && emitDeferredReadOnly && BuildDeferredReadOnlyBatch(databaseName) is { } readOnlyBatch)
            batches.Add(readOnlyBatch);

        return batches;
    }

    // Choice and Boolean values are scripted as keywords, so only their listed tokens are accepted.
    private bool IsAllowedValue(string optionId, string value)
    {
        var definition = Definitions.First(d => d.Id == optionId);
        if (definition.Editor == PropertyEditorKind.Boolean)
            return value is True or False;
        if (definition.UsesLanguages)
            return (_snapshot?.Languages ?? []).Any(language => language.Value == value);
        if (definition.Choices is { } choices)
            return choices.Any(choice => choice.Value == value);
        return true;
    }

    private bool IsChanged(string optionId)
    {
        var definition = Definitions.First(d => d.Id == optionId);
        var original = _original.TryGetValue(optionId, out var loaded) ? loaded : string.Empty;
        return !string.Equals(NormalizeValue(definition, Value(optionId)), NormalizeValue(definition, original),
            StringComparison.Ordinal);
    }

    private bool IsScripted(OptionDefinition definition) =>
        definition.Script is not null && IsApplicable(definition) && IsChanged(definition.Id);

    private bool IsApplicable(OptionDefinition definition) =>
        (!definition.ContainmentOnly || IsPartial(_containmentType)) &&
        (!definition.FilestreamOnly || _snapshot?.FilestreamEnabled == true) &&
        (!definition.ExistingDatabaseOnly || _snapshot?.IsNewDatabase != true);

    private string ScriptValue(OptionDefinition definition) =>
        NormalizeValue(definition, Value(definition.Id));

    private static string NormalizeValue(OptionDefinition definition, string raw)
    {
        var value = raw.Trim();
        return definition.AllowsPrimary && (value.Length == 0 || string.Equals(value, "PRIMARY", StringComparison.OrdinalIgnoreCase))
            ? "PRIMARY"
            : value;
    }

    private void RebuildEntries()
    {
        var categories = CategoryIds.ToDictionary(
            id => id,
            id => new PropertyCategory(id, _localize("DatabaseOptionsCategory" + id)),
            StringComparer.Ordinal);
        var entries = new List<PropertyGridEntry>();
        foreach (var definition in Definitions)
        {
            if (definition.FilestreamOnly && _snapshot?.FilestreamEnabled != true)
                continue;

            var editable = definition.Editor != PropertyEditorKind.ReadOnly && IsApplicable(definition);
            var editor = editable ? definition.Editor : PropertyEditorKind.ReadOnly;
            var value = Value(definition.Id);
            if (!editable)
                value = DisplayValue(definition, value);

            var choices = definition.UsesLanguages
                ? LanguageChoices(value)
                : definition.Choices?.Select(choice => new PropertyChoice(choice.Value, _localize(choice.Label))).ToArray();
            var original = _original.TryGetValue(definition.Id, out var o) ? o : string.Empty;
            var entry = new PropertyGridEntry(
                definition.Id,
                _localize("DatabaseOptions" + definition.Id),
                categories[definition.CategoryId],
                _localize("DatabaseOptions" + definition.Id + "Description"),
                value,
                editor,
                defaultValue: editable ? original : null,
                choices: choices);
            if (editable)
                entry.PropertyChanged += (_, _) => SetValue(definition.Id, entry.Value);
            entries.Add(entry);
        }

        _entries = entries;
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(HasChanges));
    }

    private PropertyChoice[] LanguageChoices(string current)
    {
        var languages = _snapshot?.Languages ?? [];
        if (current.Length == 0 || languages.Any(language => language.Value == current))
            return languages.ToArray();
        return [.. languages, new PropertyChoice(current, current)];
    }

    private string DisplayValue(OptionDefinition definition, string value)
    {
        if (definition.Editor == PropertyEditorKind.Boolean || definition.IsBooleanDisplay)
        {
            return value switch
            {
                True => _localize("PropertyGridTrue"),
                False => _localize("PropertyGridFalse"),
                _ => value
            };
        }

        if (definition.UsesLanguages)
            return _snapshot?.Languages.FirstOrDefault(language => language.Value == value)?.Label ?? value;

        return definition.Choices?.FirstOrDefault(choice => choice.Value == value) is { } choice
            ? _localize(choice.Label)
            : value;
    }

    private void SetHeader(ref string field, string value, string? alsoChanged = null, [CallerMemberName] string? propertyName = null)
    {
        if (string.Equals(field, value, StringComparison.Ordinal))
            return;
        field = value;
        OnPropertyChanged(propertyName);
        if (alsoChanged is not null)
            OnPropertyChanged(alsoChanged);
        OnPropertyChanged(nameof(HasChanges));
    }

    private static bool IsPartial(string? containment) =>
        string.Equals(containment, ContainmentPartial, StringComparison.OrdinalIgnoreCase);

    private static string OnOff(string value) => value == True ? "ON" : "OFF";

    private static string QuoteIdentifier(string identifier) =>
        "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static string QuoteString(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static OptionDefinition Bool(string id, string category, Func<string, string> script) =>
        new(id, category, PropertyEditorKind.Boolean, OptionStage.Set, script);

    private static OptionDefinition Choice(string id, string category, PropertyChoice[] choices, Func<string, string> script,
        OptionStage stage = OptionStage.Set) =>
        new(id, category, PropertyEditorKind.Choice, stage, script) { Choices = choices };

    private static OptionDefinition Number(string id, string category, long minimum, long maximum, Func<string, string> script,
        OptionStage stage = OptionStage.Set) =>
        new(id, category, PropertyEditorKind.Text, stage, script) { Minimum = minimum, Maximum = maximum };

    private static OptionDefinition ReadOnly(string id, string category, bool isBoolean = false) =>
        new(id, category, PropertyEditorKind.ReadOnly, OptionStage.Set, null) { IsBooleanDisplay = isBoolean };

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    internal enum OptionStage
    {
        Set,
        Scoped
    }

    internal sealed record OptionDefinition(
        string Id,
        string CategoryId,
        PropertyEditorKind Editor,
        OptionStage Stage,
        Func<string, string>? Script)
    {
        public IReadOnlyList<PropertyChoice>? Choices { get; init; }
        public bool ContainmentOnly { get; init; }
        public bool FilestreamOnly { get; init; }
        public bool ExistingDatabaseOnly { get; init; }
        public bool UsesLanguages { get; init; }
        public bool IsBooleanDisplay { get; init; }
        public bool AllowsPrimary { get; init; }
        public bool NoTermination { get; init; }
        public long Minimum { get; init; }
        public long? Maximum { get; init; }
    }
}
