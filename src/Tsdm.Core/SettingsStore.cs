using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tsdm.Core;

public sealed record Setting<T>(string Key, T DefaultValue);

public sealed class SettingsStore
{
    private readonly AppPaths _paths;
    private readonly Action<string> _reportRecovery;
    private readonly string _file;

    public SettingsStore(AppPaths paths, Action<string> reportRecovery)
        : this(paths, reportRecovery, "settings.json") { }

    internal SettingsStore(AppPaths paths, Action<string> reportRecovery, string fileName)
    {
        _paths = paths;
        _reportRecovery = reportRecovery;
        _file = Path.Combine(paths.Config, fileName);
    }

    public static readonly Setting<bool> InsertNewTabsToRight = new("environment.tabs.insertNewTabsToRight", false);

    /// <summary>DLG-010 Environment ▸ General "Auto Hide button affects active tool window only" (SH-006 §7, default off).</summary>
    public static readonly Setting<bool> AutoHideAffectsActiveToolOnly = new("environment.general.autoHideAffectsActiveToolOnly", false);

    /// <summary>SH-001 §7 Startup preference ("On startup, open", default Open Object Explorer).</summary>
    public static readonly Setting<StartupOption> Startup = new("environment.startup", StartupOption.OpenObjectExplorer);

    public static readonly Setting<bool> ShowStatusBar = new("environment.showStatusBar", true);

    public static readonly Setting<WindowPlacement?> MainWindowPlacement = new("environment.mainWindowPlacement", null);

    public static readonly Setting<bool> ShowStandardToolbar = new("environment.showStandardToolbar", true);

    public static readonly Setting<ToolbarPlacement?> StandardToolbarPlacement = new("environment.standardToolbarPlacement", null);

    /// <summary>Standard toolbar buttons unchecked in Add or Remove Buttons (SH-003 §5 control 12),
    /// as command names.</summary>
    public static readonly Setting<string[]> StandardToolbarRemovedButtons = new("environment.standardToolbarRemovedButtons", []);

    public static readonly Setting<string> Language = new("environment.language", "system");

    public static readonly Setting<bool> ConnectDialogOptionsExpanded = new("connection.connectDialog.optionsExpanded", false);

    /// <summary>DLG-010 Query Results ▸ Results to Grid "Display JSON as hyperlink" (RS-001 §5).</summary>
    public static readonly Setting<bool> DisplayJsonAsHyperlink = new("queryResults.grid.displayJsonAsHyperlink", true);

    public static readonly Setting<bool> ShowCompletionTime = new("queryResults.showCompletionTime", true);

    public static readonly Setting<bool> SuppressProviderMessageHeaders = new("queryResults.suppressProviderMessageHeaders", true);

    /// <summary>QE-001 §7 Closing 3 / QE-005 §7: check <c>@@TRANCOUNT</c> before closing or disconnecting a query connection (default on).</summary>
    public static readonly Setting<bool> CheckOpenTransactionsOnClose = new("queryExecution.checkOpenTransactionsOnClose", true);

    public static readonly Setting<bool> PropertyGridDescription = new("propertyGrid.showDescription", true);

    public static readonly Setting<bool> PropertyGridCategorized = new("propertyGrid.categorized", true);

    public static Setting<string[]> CollapsedPropertyCategories(string scope) =>
        new("propertyGrid." + scope + ".collapsedCategories", []);

    /// <summary>Per-theme Text Editor syntax color overrides keyed by category name
    /// (for example <c>Keyword</c>, <c>Comment</c>, <c>LineNumber</c>; DLG-010 §5).</summary>
    public static Setting<Dictionary<string, SyntaxColorOverride>> EditorColors(string themeName) =>
        FontsAndColorsColors(FontsAndColorsCatalog.TextEditorId, themeName);

    /// <summary>Per-category font family override for Environment ▸ Fonts and Colors (DLG-010 §5).
    /// Empty string means the category's default font.</summary>
    public static Setting<string> FontsAndColorsFontFamily(string categoryId) =>
        new(FontsAndColorsCatalog.SettingPrefix + categoryId + ".fontFamily", string.Empty);

    /// <summary>Per-category font size in points (6–24) for Environment ▸ Fonts and Colors (DLG-010 §5).</summary>
    public static Setting<int> FontsAndColorsFontSize(string categoryId, int defaultSize) =>
        new(FontsAndColorsCatalog.SettingPrefix + categoryId + ".fontSize", defaultSize);

    /// <summary>Per-category, per-theme display item color/style overrides for Environment ▸ Fonts and Colors (DLG-010 §5).</summary>
    public static Setting<Dictionary<string, SyntaxColorOverride>> FontsAndColorsColors(string categoryId, string themeName) =>
        new(FontsAndColorsCatalog.SettingPrefix + categoryId + "." + themeName, []);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Line numbers" (QE-002 §5, default on).</summary>
    public static readonly Setting<bool> EditorLineNumbers = new("textEditor.transactSql.lineNumbers", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Word wrap" (QE-002 §5, default off).</summary>
    public static readonly Setting<bool> EditorWordWrap = new("textEditor.transactSql.wordWrap", false);

    /// <summary>DLG-010 Text Editor ▸ General ▸ Display "Show whitespace" (QE-002 §7, default off).</summary>
    public static readonly Setting<bool> EditorShowWhitespace = new("textEditor.showWhitespace", false);

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    private JsonObject _values = new();

    /// <summary>Full path to the backing settings JSON file.</summary>
    public string FilePath => _file;

    /// <summary>Raised after a setting is updated (with the setting key) or after <see cref="Reload"/>
    /// (with null) so open editors and tool windows apply changes immediately.</summary>
    public event EventHandler<string?>? Changed;

    public void Reload()
    {
        using var lease = OpenLock();
        _values = ReadOverrides();
        Changed?.Invoke(this, null);
    }

    /// <summary>Reads the raw JSON text of <see cref="FilePath"/>, or an empty JSON object if the
    /// file does not exist yet.</summary>
    public string ReadRawJson()
    {
        using var lease = OpenLock();
        return File.Exists(_file) ? File.ReadAllText(_file) : "{}\n";
    }

    /// <summary>Validates that <paramref name="json"/> is a valid JSON object without duplicate
    /// properties.</summary>
    public static bool TryValidateJsonObject(string json, out string? error)
    {
        try
        {
            if (JsonNode.Parse(json, documentOptions: new() { AllowDuplicateProperties = false }) is JsonObject)
            {
                error = null;
                return true;
            }

            error = Localizer.CoreText("SettingsObject");
            return false;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Validates and writes raw JSON text to <see cref="FilePath"/>, then updates the
    /// in-memory values and notifies listeners.</summary>
    public void SaveRawJson(string json)
    {
        var parsed = JsonNode.Parse(json, documentOptions: new() { AllowDuplicateProperties = false }) as JsonObject
            ?? throw new JsonException(Localizer.CoreText("SettingsObject"));

        using var lease = OpenLock();
        var temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, _file, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        _values = parsed;
        Changed?.Invoke(this, null);
    }

    /// <summary>Deletes the user settings file and restores all settings to their defaults
    /// (DLG-010 §7).</summary>
    public void ResetAll()
    {
        using var lease = OpenLock();
        if (File.Exists(_file))
            File.Delete(_file);
        _values = new JsonObject();
        Changed?.Invoke(this, null);
    }

    public T Get<T>(Setting<T> setting) => Get(_values, setting);

    /// <summary>Returns true if any persisted non-default setting key starts with <paramref name="prefix"/>.</summary>
    public bool HasKeyPrefix(string prefix)
    {
        foreach (var entry in _values)
        {
            if (entry.Key.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static T Get<T>(JsonObject values, Setting<T> setting)
    {
        if (!values.TryGetPropertyValue(setting.Key, out var value))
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

    public void Set<T>(Setting<T> setting, T value) => Update(setting, _ => value);

    internal void Update<T>(Setting<T> setting, Func<T, T> update)
    {
        using var lease = OpenLock();
        var overrides = ReadOverrides();
        var node = JsonSerializer.SerializeToNode(update(Get(overrides, setting)));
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
        Changed?.Invoke(this, setting.Key);
    }

    private FileStream OpenLock()
    {
        Directory.CreateDirectory(_paths.Config);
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
            _reportRecovery(Localizer.CoreText("SettingsRecovery", backup));
            return new JsonObject();
        }
    }
}
