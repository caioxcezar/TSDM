using Avalonia.Controls;
using Avalonia.Input;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-001 §6 / C-EDITOR right-click menu for the T-SQL query editor.</summary>
internal sealed class QueryEditorContextMenu : ContextMenu
{
    private readonly MenuItem _resultsTo;
    private readonly List<MenuItem> _toggleItems = [];
    private readonly Func<ResultDestination> _getDestination;
    private readonly Func<string, bool> _isToggled;
    private readonly KeyBindingMap? _keyMap;
    private readonly List<(MenuItem Item, string Command, KeyGesture? FallbackGesture)> _shortcutItems = [];

    protected override Type StyleKeyOverride => typeof(ContextMenu);

    internal QueryEditorContextMenu(
        Localizer language,
        CommandRegistry commands,
        SqlEditor editor,
        Func<ResultDestination> getDestination,
        KeyBindingMap? keyMap = null,
        Func<string, bool>? isToggled = null)
    {
        _getDestination = getDestination;
        _isToggled = isToggled ?? (_ => false);
        _keyMap = keyMap;

        var connection = Branch("QueryConnectionMenu",
            Action("ConnectQuery"),
            Action("DisconnectQuery"),
            Action("DisconnectAllQueries"),
            Action("ChangeConnection"));

        var resultsTo = Branch("ResultsToMenu",
            Destination("ResultsText", "Ctrl+T", ResultDestination.Text),
            Destination("ResultsGrid", "Ctrl+D", ResultDestination.Grid),
            Destination("ResultsFile", "Ctrl+Shift+F", ResultDestination.File));
        _resultsTo = resultsTo;
        resultsTo.SubmenuOpened += (_, _) => SyncState();

        Control[] items =
        [
            Action("Cut", "Ctrl+X"),
            Action("Copy", "Ctrl+C"),
            Action("Paste", "Ctrl+V"),
            new Separator(),
            Action("FormatSql"),
            new Separator(),
            Action("InsertSnippet"),
            Action("SurroundWith"),
            new Separator(),
            connection,
            Action("OpenServerInExplorer", "Alt+F8"),
            new Separator(),
            Action("ExecuteQuery", "F5"),
            Action("EstimatedPlan", "Ctrl+L"),
            ToggleAction("IntelliSenseEnabled"),
            new Separator(),
            ToggleAction("ActualPlan", "Ctrl+M"),
            ToggleAction("LiveStatistics"),
            ToggleAction("ClientStatistics", "Shift+Alt+S"),
            new Separator(),
            resultsTo,
            new Separator(),
            Action("PropertiesWindow", "F4"),
            new Separator(),
            Action("QueryOptions")
        ];

        foreach (var item in items)
            Items.Add(item);

        void PrepareForOpen()
        {
            if (!editor.TextArea.IsFocused)
                editor.TextArea.Focus();
            commands.Refresh();
            SyncState();
        }

        Opening += (_, _) => PrepareForOpen();
        Opened += (_, _) => PrepareForOpen();

        SyncState();

        MenuItem Branch(string key, params Control[] children)
        {
            var item = new MenuItem { Name = key };
            item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, key));
            foreach (var child in children)
                item.Items.Add(child);
            return item;
        }

        MenuItem Destination(string key, string gesture, ResultDestination destination)
        {
            var item = Action(key, gesture);
            item.ToggleType = MenuItemToggleType.Radio;
            item.GroupName = "EditorResultsTo";
            item.Tag = destination;
            item.Icon = ShellMenu.CreateFramedQueryIcon(key);
            return item;
        }

        MenuItem ToggleAction(string key, string? gesture = null)
        {
            var item = Action(key, gesture);
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.Icon = ShellMenu.CreateFramedQueryIcon(key);
            _toggleItems.Add(item);
            return item;
        }

        MenuItem Action(string key, string? gesture = null)
        {
            var item = new MenuItem { Name = key, Command = commands[key] };
            item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, key));
            var fallback = gesture == null ? null : KeyGesture.Parse(gesture);
            item.InputGesture = fallback;
            _shortcutItems.Add((item, key, fallback));
            if (ShellMenu.TryCreateQueryIcon(key) is { } icon)
                item.Icon = icon;
            return item;
        }
    }

    /// <summary>Synchronizes the Results To radio checkmarks, icon frames and shortcuts.</summary>
    internal void SyncState()
    {
        foreach (var item in _toggleItems)
        {
            var on = item.Name is { } name && _isToggled(name);
            item.IsChecked = on;
            if (item.Icon is Border toggleFrame)
                toggleFrame.Classes.Set("selected", on);
        }
        var current = _getDestination();
        foreach (var item in _resultsTo.Items.OfType<MenuItem>())
        {
            var selected = item.Tag is ResultDestination destination && destination == current;
            item.IsChecked = selected;
            if (item.Icon is Border frame)
                frame.Classes.Set("selected", selected);
        }

        if (_keyMap != null)
        {
            foreach (var (item, command, fallback) in _shortcutItems)
                item.InputGesture = KeyStrokeAdapter.ResolveMenuGesture(_keyMap, command, fallback);
        }
    }
}
