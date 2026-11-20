using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tsdm.Core;

public sealed record Setting<T>(string Key, T DefaultValue);

public sealed class SettingsStore(AppPaths paths, Action<string> reportRecovery)
{
    public static readonly Setting<bool> ShowStatusBar = new("environment.showStatusBar", true);

    public static readonly Setting<WindowPlacement?> MainWindowPlacement = new("environment.mainWindowPlacement", null);

    public static readonly Setting<string> Language = new("environment.language", "system");

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    private readonly string _file = Path.Combine(paths.Config, "settings.json");
    private JsonObject _values = new();

    public void Reload()
    {
        using var lease = OpenLock();
        _values = ReadOverrides();
    }

    public T Get<T>(Setting<T> setting)
    {
        if (!_values.TryGetPropertyValue(setting.Key, out var value))
            return setting.DefaultValue;

        if (value is null)
            return default(T) is null ? default! : setting.DefaultValue;

        try
        {
            return value.Deserialize<T>()!;
        }
        catch (JsonException)
        {
            return setting.DefaultValue;
        }
    }

    public void Set<T>(Setting<T> setting, T value)
    {
        using var lease = OpenLock();
        var overrides = ReadOverrides();
        var node = JsonSerializer.SerializeToNode(value);
        if (JsonNode.DeepEquals(node, JsonSerializer.SerializeToNode(setting.DefaultValue)))
            overrides.Remove(setting.Key);
        else
            overrides[setting.Key] = node;

        var temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, overrides, Format);
            File.Move(temporary, _file, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        _values = overrides;
    }

    private FileStream OpenLock()
    {
        Directory.CreateDirectory(paths.Config);
        return new FileStream(_file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private JsonObject ReadOverrides()
    {
        try
        {
            using var input = File.OpenRead(_file);
            return JsonNode.Parse(input, documentOptions: new() { AllowDuplicateProperties = false }) as JsonObject
                ?? throw new JsonException(Localizer.CoreText("SettingsObject"));
        }
        catch (FileNotFoundException)
        {
            return new JsonObject();
        }
        catch (JsonException)
        {
            var backup = _file + ".bad";
            if (File.Exists(backup))
                backup = _file + "." + Guid.NewGuid().ToString("N") + ".bad";
            File.Move(_file, backup);
            reportRecovery(Localizer.CoreText("SettingsRecovery", backup));
            return new JsonObject();
        }
    }
}
