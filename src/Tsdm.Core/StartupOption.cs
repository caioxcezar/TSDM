using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tsdm.Core;

/// <summary>SH-001 §7 Startup: the four "On startup, open" check boxes (DLG-010 Environment ▸ General
/// ▸ Startup). <see cref="OpenActivityMonitor"/> applies only while <see cref="OpenObjectExplorer"/>
/// is checked.</summary>
public sealed record StartupPlan(
    bool OpenMostRecentSolution,
    bool OpenQueryWindow,
    bool OpenObjectExplorer,
    bool OpenActivityMonitor)
{
    /// <summary>The reference defaults: only Open Object Explorer is checked.</summary>
    public static StartupPlan Default { get; } = new(
        SettingsStore.StartupOpenMostRecentSolution.DefaultValue,
        SettingsStore.StartupOpenQueryWindow.DefaultValue,
        SettingsStore.StartupOpenObjectExplorer.DefaultValue,
        SettingsStore.StartupOpenActivityMonitor.DefaultValue);

    /// <summary>True when startup shows the one Connect dialog (OQ-048 †).</summary>
    public bool ShowsConnectDialog => OpenQueryWindow || OpenObjectExplorer;

    public static StartupPlan From(SettingsStore settings)
    {
        var objectExplorer = settings.Get(SettingsStore.StartupOpenObjectExplorer);
        return new(
            settings.Get(SettingsStore.StartupOpenMostRecentSolution),
            settings.Get(SettingsStore.StartupOpenQueryWindow),
            objectExplorer,
            objectExplorer && settings.Get(SettingsStore.StartupOpenActivityMonitor));
    }

    /// <summary>The check boxes equivalent to a legacy <c>environment.startup</c> value.</summary>
    public static StartupPlan FromLegacy(StartupOption option) => option switch
    {
        StartupOption.OpenNewQueryWindow => new(false, true, false, false),
        StartupOption.OpenObjectExplorerAndQueryWindow => new(false, true, true, false),
        StartupOption.OpenObjectExplorerAndActivityMonitor => new(false, false, true, true),
        StartupOption.EmptyEnvironment => new(false, false, false, false),
        _ => Default
    };
}

/// <summary>The legacy single-choice <c>environment.startup</c> value (version 21 "At startup").
/// <see cref="SettingsStore"/> maps it to the <see cref="StartupPlan"/> check boxes when it reads
/// settings.</summary>
[JsonConverter(typeof(StartupOptionJsonConverter))]
public enum StartupOption
{
    OpenObjectExplorer,
    OpenNewQueryWindow,
    OpenObjectExplorerAndQueryWindow,
    OpenObjectExplorerAndActivityMonitor,
    EmptyEnvironment
}

internal sealed class StartupOptionJsonConverter : JsonConverter<StartupOption>
{
    public override StartupOption Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected a string for environment.startup.");

        var value = reader.GetString()?.Trim();
        if (string.IsNullOrEmpty(value))
            throw new JsonException("Empty environment.startup value.");

        if (Enum.TryParse<StartupOption>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            return parsed;

        return value.ToUpperInvariant() switch
        {
            "OPEN OBJECT EXPLORER" => StartupOption.OpenObjectExplorer,
            "OPEN NEW QUERY WINDOW" or "OPEN QUERY WINDOW" => StartupOption.OpenNewQueryWindow,
            "OPEN OBJECT EXPLORER AND QUERY WINDOW" => StartupOption.OpenObjectExplorerAndQueryWindow,
            "OPEN OBJECT EXPLORER AND ACTIVITY MONITOR" => StartupOption.OpenObjectExplorerAndActivityMonitor,
            "EMPTY ENVIRONMENT" or "OPEN EMPTY ENVIRONMENT" or "OPENEMPTYENVIRONMENT" => StartupOption.EmptyEnvironment,
            _ => throw new JsonException($"Unrecognized startup option '{value}'.")
        };
    }

    public override void Write(Utf8JsonWriter writer, StartupOption value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
