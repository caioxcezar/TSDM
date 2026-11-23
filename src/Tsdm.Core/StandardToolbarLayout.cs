namespace Tsdm.Core;

/// <summary>How a Standard toolbar control is drawn (SH-003 §5 Type column).</summary>
public enum ToolbarButtonKind
{
    /// <summary>Icon-only button.</summary>
    Button,
    /// <summary>Icon-only button with a drop-down arrow.</summary>
    SplitButton,
    /// <summary>Icon and text label.</summary>
    TextButton
}

/// <summary>One Standard toolbar control. <paramref name="Command"/> is the command registry
/// name, <paramref name="LabelKey"/> the App resource with its tooltip text,
/// <paramref name="Shortcut"/> the shortcut shown in parentheses and <paramref name="Group"/>
/// the wireframe group; a separator sits between adjacent groups.</summary>
public sealed record ToolbarButton(string Command, string LabelKey, string? Shortcut, int Group, ToolbarButtonKind Kind);

/// <summary>The version 22 Standard toolbar button set and order (SH-003 §4, §5).</summary>
public static class StandardToolbarLayout
{
    /// <summary>The SH-003 §5 table in toolbar order. Activity Monitor (control 10) is hidden
    /// in phase 1 and Start Window (11) is not carried over, so neither is listed.</summary>
    public static IReadOnlyList<ToolbarButton> Buttons { get; } =
    [
        new("NavigateBackward", "NavigateBackward", "Ctrl+-", 0, ToolbarButtonKind.SplitButton),
        new("NavigateForward", "NavigateForward", "Ctrl+Shift+-", 0, ToolbarButtonKind.Button),
        new("OpenFile", "ToolbarOpenFile", "Ctrl+O", 1, ToolbarButtonKind.SplitButton),
        new("SaveDocument", "SaveDocument", "Ctrl+S", 1, ToolbarButtonKind.Button),
        new("SaveAll", "SaveAll", "Ctrl+Shift+S", 1, ToolbarButtonKind.Button),
        new("NewQuery", "ToolbarNewQuery", "Ctrl+N", 2, ToolbarButtonKind.TextButton),
        new("DatabaseEngineQuery", "DatabaseEngineQuery", null, 2, ToolbarButtonKind.Button),
        new("Undo", "Undo", "Ctrl+Z", 3, ToolbarButtonKind.SplitButton),
        new("Redo", "Redo", "Ctrl+Y", 3, ToolbarButtonKind.SplitButton)
    ];

    /// <summary>Most entries listed in the Undo or Redo drop-down †.</summary>
    public const int MaxListedUndoSteps = 50;

    /// <summary>Buttons left on the toolbar after Add or Remove Buttons unchecked
    /// <paramref name="removed"/> (command names; unknown names are ignored).</summary>
    public static IReadOnlyList<ToolbarButton> Shown(IEnumerable<string>? removed)
    {
        var hidden = removed?.ToHashSet(StringComparer.Ordinal) ?? [];
        return [.. Buttons.Where(button => !hidden.Contains(button.Command))];
    }

    /// <summary>The removed-button list after toggling <paramref name="command"/> in
    /// Add or Remove Buttons, in toolbar order and without unknown names.</summary>
    public static string[] Toggle(IEnumerable<string>? removed, string command)
    {
        var hidden = removed?.ToHashSet(StringComparer.Ordinal) ?? [];
        if (!hidden.Remove(command))
            hidden.Add(command);
        return [.. Buttons.Select(button => button.Command).Where(hidden.Contains)];
    }

    /// <summary>True when the button at <paramref name="index"/> in <paramref name="shown"/> is
    /// preceded by a separator because the previous shown button belongs to another group.</summary>
    public static bool StartsGroup(IReadOnlyList<ToolbarButton> shown, int index) =>
        index > 0 && shown[index].Group != shown[index - 1].Group;
}
