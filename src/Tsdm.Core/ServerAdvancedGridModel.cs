using System.Globalization;

namespace Tsdm.Core;

/// <summary>How an Advanced page row is edited (DLG-003 §4 Advanced).</summary>
public enum ServerAdvancedEditor
{
    Number,
    Boolean,
    FilestreamAccessLevel,
    Language,
    FullTextLanguage,
    FullTextUpgradeOption,
    FilestreamShareName
}

/// <summary>One Advanced page row: resource ids, category and the backing <c>sys.configurations</c> name.</summary>
public sealed record ServerAdvancedProperty(string Id, string CategoryId, string? Option, ServerAdvancedEditor Editor);

/// <summary>
/// Builds the Advanced page property grid (DLG-003 §4 Advanced) from a <see cref="ServerConfigurationModel"/>
/// and writes edits back to it. Labels use <c>ServerAdvanced{Id}</c>, descriptions
/// <c>ServerAdvanced{Id}Description</c> and categories <c>ServerAdvancedCategory{CategoryId}</c>.
/// </summary>
public sealed class ServerAdvancedGridModel(ServerConfigurationModel model)
{
    /// <summary>Rows in the version 22 category and row order.</summary>
    public static readonly IReadOnlyList<ServerAdvancedProperty> Properties =
    [
        new("EnableContainedDatabases", "Containment", ServerConfigurationNames.ContainedDatabaseAuthentication, ServerAdvancedEditor.Boolean),
        new("FilestreamAccessLevel", "Filestream", ServerConfigurationNames.FilestreamAccessLevel, ServerAdvancedEditor.FilestreamAccessLevel),
        new("FilestreamShareName", "Filestream", null, ServerAdvancedEditor.FilestreamShareName),
        new("AllowTriggersToFireOthers", "Miscellaneous", ServerConfigurationNames.NestedTriggers, ServerAdvancedEditor.Boolean),
        new("BlockedProcessThreshold", "Miscellaneous", ServerConfigurationNames.BlockedProcessThreshold, ServerAdvancedEditor.Number),
        new("BoostPriority", "Miscellaneous", ServerConfigurationNames.PriorityBoost, ServerAdvancedEditor.Boolean),
        new("CursorThreshold", "Miscellaneous", ServerConfigurationNames.CursorThreshold, ServerAdvancedEditor.Number),
        new("DefaultFullTextLanguage", "Miscellaneous", ServerConfigurationNames.DefaultFullTextLanguage, ServerAdvancedEditor.FullTextLanguage),
        new("DefaultLanguage", "Miscellaneous", ServerConfigurationNames.DefaultLanguage, ServerAdvancedEditor.Language),
        new("FullTextUpgradeOption", "Miscellaneous", null, ServerAdvancedEditor.FullTextUpgradeOption),
        new("MaxTextReplicationSize", "Miscellaneous", ServerConfigurationNames.MaxTextReplicationSize, ServerAdvancedEditor.Number),
        new("OptimizeForAdHocWorkloads", "Miscellaneous", ServerConfigurationNames.OptimizeForAdHocWorkloads, ServerAdvancedEditor.Boolean),
        new("ScanForStartupProcs", "Miscellaneous", ServerConfigurationNames.ScanForStartupProcs, ServerAdvancedEditor.Boolean),
        new("TwoDigitYearCutoff", "Miscellaneous", ServerConfigurationNames.TwoDigitYearCutoff, ServerAdvancedEditor.Number),
        new("LightweightPooling", "Miscellaneous", ServerConfigurationNames.LightweightPooling, ServerAdvancedEditor.Boolean),
        new("NetworkPacketSize", "Network", ServerConfigurationNames.NetworkPacketSize, ServerAdvancedEditor.Number),
        new("RemoteLoginTimeout", "Network", ServerConfigurationNames.RemoteLoginTimeout, ServerAdvancedEditor.Number),
        new("CostThresholdForParallelism", "Parallelism", ServerConfigurationNames.CostThresholdForParallelism, ServerAdvancedEditor.Number),
        new("Locks", "Parallelism", ServerConfigurationNames.Locks, ServerAdvancedEditor.Number),
        new("MaxDegreeOfParallelism", "Parallelism", ServerConfigurationNames.MaxDegreeOfParallelism, ServerAdvancedEditor.Number),
        new("QueryWait", "Parallelism", ServerConfigurationNames.QueryWait, ServerAdvancedEditor.Number)
    ];

    /// <summary>FILESTREAM access levels by <c>filestream access level</c> value, with their resource keys.</summary>
    public static readonly IReadOnlyList<(int Value, string LabelKey)> FilestreamAccessLevels =
    [
        (0, "ServerAdvancedFilestreamDisabled"),
        (1, "ServerAdvancedFilestreamTransactSql"),
        (2, "ServerAdvancedFilestreamFull")
    ];

    /// <summary>Full-text upgrade options in the documented order (Import / Rebuild / Reset) by <c>upgrade_option</c> value.</summary>
    public static readonly IReadOnlyList<(int Value, string LabelKey)> FullTextUpgradeOptions =
    [
        (2, "ServerAdvancedFullTextImport"),
        (0, "ServerAdvancedFullTextRebuild"),
        (1, "ServerAdvancedFullTextReset")
    ];

    private readonly ServerConfigurationModel _model = model ?? throw new ArgumentNullException(nameof(model));
    private readonly Dictionary<string, string> _invalid = new(StringComparer.Ordinal);

    /// <summary>Builds the rows; running values and rows the server does not report are read-only.</summary>
    public IReadOnlyList<PropertyGridEntry> Build(Func<string, string> localize, bool running)
    {
        ArgumentNullException.ThrowIfNull(localize);
        var categories = new Dictionary<string, PropertyCategory>(StringComparer.Ordinal);
        var entries = new List<PropertyGridEntry>(Properties.Count);
        foreach (var property in Properties)
        {
            if (!categories.TryGetValue(property.CategoryId, out var category))
            {
                category = new PropertyCategory(property.CategoryId, localize("ServerAdvancedCategory" + property.CategoryId));
                categories[property.CategoryId] = category;
            }

            var (editor, choices) = EditorFor(property, localize);
            var editable = !running && editor != PropertyEditorKind.ReadOnly &&
                (property.Option is null || _model.GetOption(property.Option) is not null);
            var value = !running && _invalid.TryGetValue(property.Id, out var text) ? text : ValueText(property, running);
            if (!editable && choices is not null)
                value = choices.FirstOrDefault(choice => choice.Value == value)?.Label ?? value;
            else if (!editable && editor == PropertyEditorKind.Boolean)
                value = localize(value == "True" ? "PropertyGridTrue" : "PropertyGridFalse");

            var entry = new PropertyGridEntry(property.Id, localize("ServerAdvanced" + property.Id), category,
                localize("ServerAdvanced" + property.Id + "Description"), value,
                editable ? editor : PropertyEditorKind.ReadOnly,
                defaultValue: editable ? OriginalValueText(property) : null,
                choices: editable ? choices : null);
            if (editable)
                entry.PropertyChanged += (_, _) => Apply(property, entry.Value);
            entries.Add(entry);
        }

        return entries;
    }

    /// <summary>Validates typed text, then each changed option's range; null when valid.</summary>
    public string? Validate(Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(localize);
        foreach (var property in Properties)
        {
            if (_invalid.TryGetValue(property.Id, out var text))
            {
                return string.Format(CultureInfo.CurrentCulture, localize("ServerPropertiesValueNotNumber"),
                    text, localize("ServerAdvanced" + property.Id));
            }
        }

        return _model.Validate(ServerConfigurationNames.AdvancedPage, localize);
    }

    private (PropertyEditorKind Editor, IReadOnlyList<PropertyChoice>? Choices) EditorFor(
        ServerAdvancedProperty property, Func<string, string> localize)
    {
        switch (property.Editor)
        {
            case ServerAdvancedEditor.Boolean:
                return (PropertyEditorKind.Boolean, null);
            case ServerAdvancedEditor.FilestreamAccessLevel:
                return (PropertyEditorKind.Choice, FilestreamAccessLevels
                    .Select(level => new PropertyChoice(Invariant(level.Value), localize(level.LabelKey))).ToArray());
            case ServerAdvancedEditor.FullTextUpgradeOption:
                return (_model.Advanced.FullTextUpgradeOption is null ? PropertyEditorKind.ReadOnly : PropertyEditorKind.Choice,
                    FullTextUpgradeOptions.Select(option => new PropertyChoice(Invariant(option.Value), localize(option.LabelKey))).ToArray());
            case ServerAdvancedEditor.Language:
                return LanguageChoices(_model.Advanced.Languages, property.Option!);
            case ServerAdvancedEditor.FullTextLanguage:
                return LanguageChoices(_model.Advanced.FullTextLanguages, property.Option!);
            case ServerAdvancedEditor.FilestreamShareName:
                return (PropertyEditorKind.ReadOnly, null);
            default:
                return (PropertyEditorKind.Text, null);
        }
    }

    private (PropertyEditorKind, IReadOnlyList<PropertyChoice>?) LanguageChoices(IReadOnlyList<ServerLanguage> languages, string option)
    {
        if (languages.Count == 0)
            return (PropertyEditorKind.Text, null);

        var choices = languages.Select(language => new PropertyChoice(Invariant(language.Id), language.Name)).ToList();
        // Keep a configured value the list does not name selectable as its number.
        foreach (var value in new[] { _model.GetValue(option), _model.GetRunningValue(option) })
        {
            var text = Invariant(value);
            if (choices.All(choice => choice.Value != text))
                choices.Add(new PropertyChoice(text, text));
        }

        return (PropertyEditorKind.Choice, choices);
    }

    private string ValueText(ServerAdvancedProperty property, bool running)
    {
        switch (property.Editor)
        {
            case ServerAdvancedEditor.FilestreamShareName:
                return _model.Advanced.FilestreamShareName ?? string.Empty;
            case ServerAdvancedEditor.FullTextUpgradeOption:
                var option = running ? _model.Advanced.FullTextUpgradeOption : _model.FullTextUpgradeOption;
                return option is { } upgrade ? Invariant(upgrade) : string.Empty;
        }

        var value = running ? _model.GetRunningValue(property.Option!) : _model.GetValue(property.Option!);
        return property.Editor == ServerAdvancedEditor.Boolean ? (value != 0 ? "True" : "False") : Invariant(value);
    }

    private string OriginalValueText(ServerAdvancedProperty property)
    {
        if (property.Editor == ServerAdvancedEditor.FullTextUpgradeOption)
            return _model.Advanced.FullTextUpgradeOption is { } upgrade ? Invariant(upgrade) : string.Empty;

        var value = _model.GetOption(property.Option!)?.Value ?? 0;
        return property.Editor == ServerAdvancedEditor.Boolean ? (value != 0 ? "True" : "False") : Invariant(value);
    }

    private void Apply(ServerAdvancedProperty property, string text)
    {
        switch (property.Editor)
        {
            case ServerAdvancedEditor.Boolean:
                _model.SetValue(property.Option!, text == "True" ? 1 : 0);
                return;
            case ServerAdvancedEditor.FullTextUpgradeOption:
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var upgrade))
                    _model.FullTextUpgradeOption = upgrade;
                return;
        }

        if (long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            _invalid.Remove(property.Id);
            _model.SetValue(property.Option!, number);
        }
        else
        {
            _invalid[property.Id] = text;
        }
    }

    private static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);
}
