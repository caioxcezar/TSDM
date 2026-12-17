namespace Tsdm.Core;

public sealed record WindowToolbarLayout(ToolbarPlacement StandardPlacement, bool StandardVisible,
    ToolbarPlacement SqlEditorPlacement, bool? SqlEditorVisibilityOverride, bool TextEditorVisible);

public sealed record NamedWindowLayout(string Name, string Dock, WindowToolbarLayout Toolbars);

public sealed class NamedWindowLayouts
{
    private static readonly Setting<NamedWindowLayout[]> Layouts = new("layouts", []);
    private readonly SettingsStore _store;

    internal NamedWindowLayouts(SettingsStore store) => _store = store;

    public IReadOnlyList<NamedWindowLayout> Read()
    {
        _store.Reload();
        return ReadValidLayouts(_store.Get(Layouts));
    }

    public bool TryReplace(IReadOnlyList<NamedWindowLayout> original, IReadOnlyList<NamedWindowLayout> updated)
    {
        var replaced = false;
        _store.Update(Layouts, current =>
        {
            replaced = ReadValidLayouts(current).SequenceEqual(original);
            return replaced ? updated.ToArray() : current;
        });
        return replaced;
    }

    private static NamedWindowLayout[] ReadValidLayouts(NamedWindowLayout[]? layouts) =>
        layouts?.Where(layout => layout is { Toolbars: not null } &&
            !string.IsNullOrWhiteSpace(layout.Name) && !string.IsNullOrWhiteSpace(layout.Dock)).ToArray() ?? [];

    public static string? ValidateName(string name, IEnumerable<NamedWindowLayout> existing)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "WindowLayoutNameRequired";
        return existing.Any(layout => string.Equals(layout.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? "WindowLayoutNameDuplicate" : null;
    }
}
