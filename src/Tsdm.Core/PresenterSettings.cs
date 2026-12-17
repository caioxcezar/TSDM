namespace Tsdm.Core;

public sealed record PresenterSettings(string EnvironmentFontFamily, int EnvironmentFontSize,
    string EditorFontFamily, int EditorFontSize)
{
    public const string DefaultJson = """
        {
          "environmentFontFamily": "Selawik",
          "environmentFontSize": 14,
          "editorFontFamily": "Cascadia Mono",
          "editorFontSize": 18
        }
        """;

    private static readonly Setting<string> EnvironmentFamily = new("environmentFontFamily", "Selawik");
    private static readonly Setting<int> EnvironmentSize = new("environmentFontSize", 14);
    private static readonly Setting<string> EditorFamily = new("editorFontFamily", "Cascadia Mono");
    private static readonly Setting<int> EditorSize = new("editorFontSize", 18);

    public static PresenterSettings Read(SettingsStore store) => new(
        ReadFamily(store, EnvironmentFamily), ReadSize(store, EnvironmentSize),
        ReadFamily(store, EditorFamily), ReadSize(store, EditorSize));

    private static string ReadFamily(SettingsStore store, Setting<string> setting) =>
        store.Get(setting)?.Trim() is { Length: > 0 } family ? family : setting.DefaultValue;

    private static int ReadSize(SettingsStore store, Setting<int> setting) =>
        store.Get(setting) is >= 6 and <= 72 and var size ? size : setting.DefaultValue;
}
