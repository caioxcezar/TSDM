using System.Text.Json;

namespace Tsdm.Core;

public sealed class WindowLayoutStore(AppPaths paths, Action<string> report)
{
    private readonly string _file = Path.Combine(paths.Config, "window-layout.json");
    private const int Version = 1;
    private bool _preserveFile;

    public T? Load<T>(Func<string, T> restore) where T : class
    {
        try
        {
            using var file = File.OpenRead(_file);
            using var json = JsonDocument.Parse(file);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new JsonException(Localizer.CoreText("LayoutObject"));
            // Version zero stored the Dock serializer's root directly.
            if (root.TryGetProperty("version", out var version))
            {
                if (!version.TryGetInt32(out var number))
                    throw new JsonException(Localizer.CoreText("LayoutVersionInvalid"));
                if (number != Version)
                {
                    _preserveFile = true;
                    report(Localizer.CoreText("LayoutVersionUnsupported", number));
                    return null;
                }
                if (!root.TryGetProperty("dock", out root))
                    throw new JsonException(Localizer.CoreText("LayoutDockMissing"));
            }
            return restore(root.GetRawText());
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException)
        {
            File.Move(_file, _file + ".bad", overwrite: true);
            report(Localizer.CoreText("LayoutRecovery", _file, ex.Message));
            return null;
        }
    }

    public void Reset() => _preserveFile = false;

    public void Save(string layout)
    {
        if (_preserveFile)
            return;
        Directory.CreateDirectory(paths.Config);
        var temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var dock = JsonDocument.Parse(layout);
            using (var output = File.Create(temporary))
                JsonSerializer.Serialize(output, new { version = Version, dock = dock.RootElement });
            File.Move(temporary, _file, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
