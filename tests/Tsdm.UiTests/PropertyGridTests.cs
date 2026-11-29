using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class PropertyGridTests
{
    private static readonly PropertyCategory Connection = new("connection", "Connection");
    private static readonly PropertyCategory General = new("general", "General");

    [AvaloniaFact]
    public void SH008_SwitchingSortReordersRowsAndKeepsSelection()
    {
        var grid = CreateGrid();
        var server = new PropertyGridEntry("server", "Server", Connection, "Server name.", "localhost");
        var name = new PropertyGridEntry("name", "Name", General, "Database name.", "Sales");
        grid.SetProperties([name, server]);
        var window = Show(grid);
        try
        {
            var list = Find<ListBox>(grid);
            Assert.Equal(new object[] { Connection, server, General, name }, list.Items);
            list.SelectedItem = server;
            Click(window, grid.GetVisualDescendants().OfType<RadioButton>().Single(button => Equals(button.Content, "Alphabetical")));
            Assert.Equal(new[] { name, server }, list.Items.Cast<PropertyGridEntry>());
            Assert.Same(server, grid.SelectedProperty);
            Assert.Contains(grid.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == server.Description);

            Click(window, grid.GetVisualDescendants().OfType<RadioButton>().Single(button => Equals(button.Content, "Categorized")));
            Assert.Equal(new object[] { Connection, server, General, name }, list.Items);
            Assert.Same(server, grid.SelectedProperty);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH008_DescriptionMenuHidesPaneAndPersistsAcrossRestart()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var store = new SettingsStore(paths, _ => { });
            var grid = CreateGrid(store);
            var entry = new PropertyGridEntry("name", "Name", General, "Database name.", "Sales");
            grid.SetProperties([entry]);
            var window = Show(grid);
            try
            {
                var list = Find<ListBox>(grid);
                list.SelectedItem = entry;
                var description = grid.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == entry.Description);
                Assert.True(description.IsEffectivelyVisible);

                Click(window, Find<TextBox>(grid), MouseButton.Right);
                var menu = list.ContextMenu!;
                Assert.True(menu.IsOpen);
                var item = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Description"));
                Assert.True(item.IsChecked);
                item.Focus();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Assert.False(item.IsChecked);
                Assert.False(description.IsEffectivelyVisible);
            }
            finally { window.Close(); }

            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            var restored = CreateGrid(reloaded);
            restored.SetProperties([entry]);
            var restoredWindow = Show(restored);
            try
            {
                Find<ListBox>(restored).SelectedItem = entry;
                Assert.False(restored.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => text.Text == entry.Description).IsEffectivelyVisible);
            }
            finally { restoredWindow.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public async Task SH008_ReadOnlyValueIsGrayRejectsTypingAndCopiesOnCtrlC()
    {
        var grid = CreateGrid();
        var server = new PropertyGridEntry("server", "Server", Connection, "Server name.", "localhost");
        var name = new PropertyGridEntry("name", "Name", Connection, "Connection name.", "Development", PropertyEditorKind.Text);
        grid.SetProperties([server, name]);
        var window = Show(grid);
        try
        {
            var editor = grid.GetVisualDescendants().OfType<TextBox>().Single(text => AutomationProperties.GetName(text) == "Server");
            var editable = grid.GetVisualDescendants().OfType<TextBox>().Single(text => AutomationProperties.GetName(text) == "Name");
            Assert.True(editor.IsReadOnly);
            var gray = Assert.IsAssignableFrom<ISolidColorBrush>(editor.Foreground).Color;
            Assert.Equal(gray.R, gray.G);
            Assert.Equal(gray.G, gray.B);
            Assert.NotEqual(gray, Assert.IsAssignableFrom<ISolidColorBrush>(editable.Foreground).Color);

            Click(window, editor);
            Assert.Same(server, grid.SelectedProperty);
            window.KeyTextInput("X");
            Assert.Equal("localhost", editor.Text);
            Assert.Equal("localhost", server.Value);

            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
            Assert.Equal("localhost", await window.Clipboard!.TryGetTextAsync());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH008_EditorsUpdatePropertiesAndResetRestoresDefault()
    {
        var grid = new PropertyGrid(((DesktopApp)Application.Current!).Language)
        {
            EditInDialog = _ => Task.FromResult<string?>("Archive")
        };
        var name = new PropertyGridEntry("name", "Name", General, "Database name.", "Sales",
            PropertyEditorKind.Text, defaultValue: "Sales");
        var mode = new PropertyGridEntry("mode", "Mode", General, "", "simple", PropertyEditorKind.Choice,
            choices: [new("simple", "Simple"), new("full", "Full")]);
        var enabled = new PropertyGridEntry("enabled", "Enabled", General, "", "False", PropertyEditorKind.Boolean);
        var target = new PropertyGridEntry("target", "Target", General, "", "Primary", PropertyEditorKind.Dialog);
        grid.SetProperties([name, mode, enabled, target]);
        var window = Show(grid);
        try
        {
            var text = grid.GetVisualDescendants().OfType<TextBox>().Single(box => AutomationProperties.GetName(box) == "Name");
            Click(window, text);
            text.SelectAll();
            window.KeyTextInput("Support");
            Assert.Equal("Support", name.Value);

            var combos = grid.GetVisualDescendants().OfType<ComboBox>().ToArray();
            combos.Single(combo => AutomationProperties.GetName(combo) == "Mode").SelectedIndex = 1;
            combos.Single(combo => AutomationProperties.GetName(combo) == "Enabled").SelectedIndex = 0;
            Assert.Equal("full", mode.Value);
            Assert.Equal("True", enabled.Value);

            Click(window, grid.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == "Target"));
            Assert.Equal("Archive", target.Value);

            var list = Find<ListBox>(grid);
            list.SelectedItem = name;
            var menu = list.ContextMenu!;
            menu.Open(list);
            var reset = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Reset"));
            Assert.True(reset.IsEnabled);
            reset.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Equal("Sales", name.Value);
            Assert.Equal("Sales", text.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH008_CategoryExpansionAndSortAreRestored()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var server = new PropertyGridEntry("server", "Server", Connection, "", "localhost");
            var grid = CreateGrid(settings);
            grid.SetProperties([server]);
            var window = Show(grid);
            try
            {
                Click(window, grid.GetVisualDescendants().OfType<Button>().Single(button =>
                    AutomationProperties.GetName(button) == "Connection"));
                Assert.Equal(new object[] { Connection }, Find<ListBox>(grid).Items);
                Click(window, grid.GetVisualDescendants().OfType<RadioButton>().Single(button => Equals(button.Content, "Alphabetical")));
            }
            finally { window.Close(); }

            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            var restored = CreateGrid(reloaded);
            restored.SetProperties([server]);
            var restoredWindow = Show(restored);
            try
            {
                Assert.Equal(new object[] { server }, Find<ListBox>(restored).Items);
                Click(restoredWindow, restored.GetVisualDescendants().OfType<RadioButton>()
                    .Single(button => Equals(button.Content, "Categorized")));
                Assert.Equal(new object[] { Connection }, Find<ListBox>(restored).Items);
            }
            finally { restoredWindow.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public void SH008_ColumnSplitterResizesTheValueColumnAcrossRows()
    {
        var grid = CreateGrid();
        grid.SetProperties([
            new("name", "Name", General, "", "Sales"),
            new("owner", "Owner", General, "", "Reporting")
        ]);
        var window = Show(grid);
        try
        {
            var splitter = Find<GridSplitter>(grid);
            var origin = splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, 45), window)!.Value;
            var fields = grid.GetVisualDescendants().OfType<TextBox>().ToArray();
            var startingWidth = fields[0].Bounds.Width;
            var destination = origin + new Vector(35, 0);
            window.MouseDown(origin, MouseButton.Left);
            window.MouseMove(destination, RawInputModifiers.LeftMouseButton);
            window.MouseUp(destination, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.InRange(startingWidth - fields[0].Bounds.Width, 34, 36);
            Assert.Equal(fields[0].Bounds.Width, fields[1].Bounds.Width);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ChildEntriesFollowTheirParentInBothSortModes()
    {
        var grid = CreateGrid();
        var spec = new PropertyGridEntry("spec", "Identity Specification", General, "", "Yes");
        var seed = new PropertyGridEntry("seed", "Identity Seed", General, "", "1", parentId: "spec");
        var flag = new PropertyGridEntry("flag", "(Is Identity)", General, "", "Yes", parentId: "spec");
        var alpha = new PropertyGridEntry("alpha", "Alpha", General, "", "a");
        var zulu = new PropertyGridEntry("zulu", "Zulu", General, "", "z");
        var orphan = new PropertyGridEntry("orphan", "Orphan", General, "", "o", parentId: "missing");
        grid.SetProperties([zulu, seed, spec, alpha, flag, orphan]);
        var window = Show(grid);
        try
        {
            var list = Find<ListBox>(grid);
            Assert.Equal(new object[] { General, alpha, spec, flag, seed, orphan, zulu }, list.Items.Cast<object>());

            grid.GetVisualDescendants().OfType<RadioButton>().Last().IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new object[] { alpha, spec, flag, seed, orphan, zulu }, list.Items.Cast<object>());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CommitTextOnLostFocusWritesOnEnterOrFocusLossOnly()
    {
        var grid = new PropertyGrid(((DesktopApp)Application.Current!).Language) { CommitTextOnLostFocus = true };
        var name = new PropertyGridEntry("name", "Name", General, "", "Sales", PropertyEditorKind.Text);
        var other = new PropertyGridEntry("other", "Other", General, "", "x", PropertyEditorKind.Text);
        grid.SetProperties([name, other]);
        var window = Show(grid);
        try
        {
            var boxes = grid.GetVisualDescendants().OfType<TextBox>().ToArray();
            var text = boxes.Single(box => AutomationProperties.GetName(box) == "Name");
            Click(window, text);
            text.SelectAll();
            window.KeyTextInput("Support");
            Assert.Equal("Sales", name.Value);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal("Support", name.Value);

            text.SelectAll();
            window.KeyTextInput("Archive");
            Assert.Equal("Support", name.Value);
            Click(window, boxes.Single(box => AutomationProperties.GetName(box) == "Other"));
            Assert.Equal("Archive", name.Value);
        }
        finally { window.Close(); }
    }

    private static PropertyGrid CreateGrid(SettingsStore? settings = null) =>
        new(((DesktopApp)Application.Current!).Language, settings);

    private static T Find<T>(PropertyGrid grid) where T : Control => Assert.Single(grid.GetVisualDescendants().OfType<T>());

    private static Window Show(PropertyGrid grid)
    {
        var window = new Window { Width = 400, Height = 420, Content = grid };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window;
    }

    private static void Click(Window window, Control control, MouseButton button = MouseButton.Left)
    {
        var position = control.TranslatePoint(new Point(Math.Min(30, control.Bounds.Width / 2), control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(position, button);
        window.MouseUp(position, button);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
