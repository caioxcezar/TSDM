using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tsdm.Core;

/// <summary>SH-001 §7 Startup preference ("On startup, open" / "At startup", DLG-010 §5).</summary>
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
