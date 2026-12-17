namespace Tsdm.Core;

/// <summary>How a SQL Editor toolbar control is drawn (SH-004 §5 Type column).</summary>
public enum SqlEditorToolbarItemKind
{
    /// <summary>Icon-only button.</summary>
    Button,
    /// <summary>Icon and text label (Execute).</summary>
    TextButton,
    /// <summary>Stateful toggle button.</summary>
    ToggleButton,
    /// <summary>Mutually exclusive destination toggle button (Results to Text/Grid/File).</summary>
    RadioToggleButton,
    /// <summary>Available Databases drop-down list (control 3).</summary>
    DatabaseSelector
}

/// <summary>One SQL Editor toolbar control (SH-004 §4, §5).</summary>
public sealed record SqlEditorToolbarItem(
    string Command,
    string LabelKey,
    string? Shortcut,
    int Group,
    SqlEditorToolbarItemKind Kind,
    bool ShowShortcut = true);

/// <summary>The 20 SQL Editor toolbar controls in documented order with group separators (SH-004 §4, §5).</summary>
public static class SqlEditorToolbarLayout
{
    /// <summary>The SH-004 §5 table in exact toolbar order (controls 1–20).</summary>
    public static IReadOnlyList<SqlEditorToolbarItem> Items { get; } =
    [
        new("ConnectQuery", "ToolbarConnect", null, 0, SqlEditorToolbarItemKind.Button, ShowShortcut: false),
        new("ChangeConnection", "ToolbarChangeConnection", null, 0, SqlEditorToolbarItemKind.Button, ShowShortcut: false),
        new("AvailableDatabases", "AvailableDatabases", null, 1, SqlEditorToolbarItemKind.DatabaseSelector, ShowShortcut: false),
        new("ExecuteQuery", "ExecuteQuery", "F5", 2, SqlEditorToolbarItemKind.TextButton),
        new("CancelQuery", "CancelQuery", "Alt+Break", 2, SqlEditorToolbarItemKind.Button),
        new("ParseQuery", "ParseQuery", "Ctrl+F5", 2, SqlEditorToolbarItemKind.Button),
        new("EstimatedPlan", "EstimatedPlan", "Ctrl+L", 2, SqlEditorToolbarItemKind.Button),
        new("QueryOptions", "ToolbarQueryOptions", null, 2, SqlEditorToolbarItemKind.Button, ShowShortcut: false),
        new("IntelliSenseEnabled", "IntelliSenseEnabled", "Ctrl+B, Ctrl+I", 2, SqlEditorToolbarItemKind.ToggleButton),
        new("ActualPlan", "ActualPlan", "Ctrl+M", 3, SqlEditorToolbarItemKind.ToggleButton),
        new("LiveStatistics", "LiveStatistics", null, 3, SqlEditorToolbarItemKind.ToggleButton, ShowShortcut: false),
        new("ClientStatistics", "ClientStatistics", "Shift+Alt+S", 3, SqlEditorToolbarItemKind.ToggleButton),
        new("ResultsText", "ResultsText", "Ctrl+T", 4, SqlEditorToolbarItemKind.RadioToggleButton),
        new("ResultsGrid", "ResultsGrid", "Ctrl+D", 4, SqlEditorToolbarItemKind.RadioToggleButton),
        new("ResultsFile", "ResultsFile", "Ctrl+Shift+F", 4, SqlEditorToolbarItemKind.RadioToggleButton),
        new("CommentSelection", "ToolbarCommentSelection", "Ctrl+K, Ctrl+C", 5, SqlEditorToolbarItemKind.Button),
        new("UncommentSelection", "ToolbarUncommentSelection", "Ctrl+K, Ctrl+U", 5, SqlEditorToolbarItemKind.Button),
        new("DecreaseIndent", "ToolbarDecreaseIndent", null, 6, SqlEditorToolbarItemKind.Button, ShowShortcut: false),
        new("IncreaseIndent", "ToolbarIncreaseIndent", null, 6, SqlEditorToolbarItemKind.Button, ShowShortcut: false),
        new("TemplateParameters", "ToolbarTemplateParameters", "Ctrl+Shift+M", 7, SqlEditorToolbarItemKind.Button)
    ];

    /// <summary>Controls left on the toolbar after Add or Remove Buttons unchecked
    /// <paramref name="removed"/> (command names; unknown names are ignored).</summary>
    public static IReadOnlyList<SqlEditorToolbarItem> Shown(IEnumerable<string>? removed)
    {
        var hidden = removed?.ToHashSet(StringComparer.Ordinal) ?? [];
        return [.. Items.Where(item => !hidden.Contains(item.Command))];
    }

    /// <summary>The removed-control list after toggling <paramref name="command"/> in
    /// Add or Remove Buttons, in toolbar order and without unknown names.</summary>
    public static string[] Toggle(IEnumerable<string>? removed, string command)
    {
        var hidden = removed?.ToHashSet(StringComparer.Ordinal) ?? [];
        if (!hidden.Remove(command))
            hidden.Add(command);
        return [.. Items.Select(item => item.Command).Where(hidden.Contains)];
    }

    /// <summary>True when the control at <paramref name="index"/> in <paramref name="shown"/> is
    /// preceded by a separator because the previous shown control belongs to another group.</summary>
    public static bool StartsGroup(IReadOnlyList<SqlEditorToolbarItem> shown, int index) =>
        index > 0 && shown[index].Group != shown[index - 1].Group;
}

/// <summary>Tracks automatic and manual visibility of the SQL Editor toolbar (SH-004 §4, §7.6, SH-001 #8).</summary>
public sealed class SqlEditorToolbarVisibility
{
    public bool? ManualOverride { get; private set; }
    private bool _hasActiveDocument;
    private bool _hasActiveQuery;

    /// <summary>Whether the SQL Editor toolbar is currently shown.</summary>
    public bool IsVisible { get; private set; }

    /// <summary>Updates visibility when the active document changes.</summary>
    public bool SetActiveDocument(bool hasActiveDocument, bool isQueryEditor)
    {
        _hasActiveDocument = hasActiveDocument;
        _hasActiveQuery = isQueryEditor;
        return Update();
    }

    /// <summary>Toggles manual visibility from View ▸ Toolbars ▸ SQL Editor or the toolbar context menu.</summary>
    public bool ToggleManual()
    {
        ManualOverride = !IsVisible;
        return Update();
    }

    /// <summary>Restores automatic visibility (for Reset Window Layout).</summary>
    public bool Reset() => Restore(null);

    public bool Restore(bool? manualOverride)
    {
        ManualOverride = manualOverride;
        IsVisible = false;
        return Update();
    }

    private bool Update()
    {
        IsVisible = ManualOverride switch
        {
            true => true,
            false => false,
            null => _hasActiveQuery || (IsVisible && _hasActiveDocument)
        };
        return IsVisible;
    }
}
