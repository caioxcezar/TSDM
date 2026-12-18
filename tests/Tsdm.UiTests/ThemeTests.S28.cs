using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ThemeS28Tests
{
    [AvaloniaFact]
    public void SH002_ToolsMenuShowsSnippetsSeparatorThemeEditorAppearanceOptions()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var tools = ToolsMenu(window);
            var shape = tools.Items.Cast<Control>().Select(item => item switch
            {
                Separator => "---",
                MenuItem menuItem => Label(menuItem),
                _ => item.GetType().Name
            });
            Assert.Equal(["Code Snippets Manager...", "---", "Theme", "Editor Appearance", "Options..."], shape);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SH001_ThemeDark_SwitchesShellAndOpenEditorWithoutRestart()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Flush(window);
            var editor = Assert.IsType<QueryDocumentView>(window.GetVisualDescendants().OfType<QueryDocumentView>().First()).Editor;
            var items = ThemeItems(window);

            items.Single(item => Label(item) == "Light").Command!.Execute(null);
            Flush(window);
            Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
            Assert.Equal(ThemeVariant.Light, editor.ActualThemeVariant);
            var lightKeyword = KeywordColor(editor);
            var lightLineBackground = Assert.IsAssignableFrom<ISolidColorBrush>(editor.TextArea.TextView.CurrentLineBackground).Color;

            items.Single(item => Label(item) == "Dark").Command!.Execute(null);
            Flush(window);
            Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
            Assert.Equal(ThemeVariant.Dark, editor.ActualThemeVariant);
            Assert.Equal(PaletteColor(app, ThemeVariant.Dark, "SqlKeywordBrush"), KeywordColor(editor));
            Assert.NotEqual(lightKeyword, KeywordColor(editor));
            Assert.NotEqual(lightLineBackground,
                Assert.IsAssignableFrom<ISolidColorBrush>(editor.TextArea.TextView.CurrentLineBackground).Color);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public void SH001_ThemeMenu_FramesCurrentSwatchOrBulletsUseSystemSetting()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        var window = new MainWindow();
        window.Show();
        try
        {
            var tools = ToolsMenu(window);
            var theme = Assert.Single(tools.Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu");
            Assert.Empty(theme.Items.OfType<Separator>());
            var items = theme.Items.Cast<MenuItem>().ToArray();
            Assert.Equal(app.Palettes.Count + 1, items.Length);
            Assert.Equal(["Light", "Dark"], items.Take(2).Select(Label));
            Assert.Equal("Use system setting", Label(items[^1]));
            Assert.All(items[..^1], item => Assert.Contains("themeSwatch", Assert.IsType<Border>(item.Icon).Classes));
            Assert.IsType<Panel>(items[^1].Icon);

            app.SelectTheme(ThemeVariant.Dark);
            Open(window, tools, theme);
            Assert.Equal([false, true], items.Take(2).Select(item => Assert.IsType<Border>(item.Icon).Classes.Contains("selected")));
            Assert.False(SystemBullet(items[^1]).IsVisible);
            // The radio glyph stays hidden so the swatch frame is the only mark.
            Assert.True(items[1].IsChecked);
            Assert.False(ToggleGlyph(items[1]).IsVisible);
            Close(window, tools, theme);

            app.SelectTheme(ThemeVariant.Default);
            Open(window, tools, theme);
            Assert.All(items[..^1], item => Assert.DoesNotContain("selected", Assert.IsType<Border>(item.Icon).Classes));
            Assert.True(SystemBullet(items[^1]).IsVisible);
            Assert.False(ToggleGlyph(items[^1]).IsVisible);
            Close(window, tools, theme);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public void SH002_EditorAppearanceExtraContrast_UsesItsOwnPaletteOnTheMatchingBase()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Flush(window);
            var view = window.GetVisualDescendants().OfType<QueryDocumentView>().First();

            window.Commands["EditorLight"].Execute(null);
            Flush(window);
            var light = KeywordColor(view.Editor);

            window.Commands["EditorLightContrast"].Execute(null);
            Flush(window);
            var lightContrast = view.EditorThemeScope.RequestedThemeVariant!;
            Assert.Equal(DesktopApp.LightExtraContrastPalette, lightContrast.Key);
            Assert.Equal(ThemeVariant.Light, lightContrast.InheritVariant);
            Assert.Equal(PaletteColor(app, lightContrast, "SqlKeywordBrush"), KeywordColor(view.Editor));
            Assert.NotEqual(light, KeywordColor(view.Editor));

            window.Commands["EditorDark"].Execute(null);
            Flush(window);
            var dark = KeywordColor(view.Editor);

            window.Commands["EditorDarkContrast"].Execute(null);
            Flush(window);
            var darkContrast = view.EditorThemeScope.RequestedThemeVariant!;
            Assert.Equal(DesktopApp.DarkExtraContrastPalette, darkContrast.Key);
            Assert.Equal(ThemeVariant.Dark, darkContrast.InheritVariant);
            Assert.Equal(PaletteColor(app, darkContrast, "SqlKeywordBrush"), KeywordColor(view.Editor));
            Assert.NotEqual(dark, KeywordColor(view.Editor));

            // Extra contrast palettes are editor-only: they never appear under Tools ▸ Theme.
            Assert.DoesNotContain(app.Palettes, palette => palette.Name.EndsWith("ExtraContrast", StringComparison.Ordinal));

            window.Commands["MatchTheme"].Execute(null);
            Flush(window);
            // Match Theme gives the editor the shell theme's Light or Dark base (SH-001 §7).
            Assert.Equal(ThemeCatalog.BaseVariant(view.ActualThemeVariant), view.EditorThemeScope.RequestedThemeVariant);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static MenuItem ToolsMenu(Window window)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
        return Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ToolsMenu");
    }

    private static MenuItem[] ThemeItems(Window window) =>
        Assert.Single(ToolsMenu(window).Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu").Items.Cast<MenuItem>().ToArray();

    private static string Label(MenuItem item) => (item.Header?.ToString() ?? string.Empty).Replace("_", string.Empty, StringComparison.Ordinal);

    private static Color KeywordColor(SqlEditor editor) =>
        Assert.IsAssignableFrom<ISolidColorBrush>(editor.ColorPalette.GetColor(SqlTokenKind.Keyword)!.Foreground!.GetBrush(null)).Color;

    private static Color PaletteColor(DesktopApp app, ThemeVariant variant, string key)
    {
        Assert.True(app.TryGetResource(key, variant, out var value));
        return Assert.IsAssignableFrom<ISolidColorBrush>(value).Color;
    }

    private static Ellipse SystemBullet(MenuItem item) =>
        Assert.Single(Assert.IsType<Panel>(item.Icon).Children.OfType<Ellipse>());

    private static Control ToggleGlyph(MenuItem item) =>
        Assert.Single(item.GetVisualDescendants().OfType<ContentControl>(), control => control.Name == "PART_ToggleIconPresenter");

    private static void Open(Window window, MenuItem tools, MenuItem theme)
    {
        tools.IsSubMenuOpen = true;
        Flush(window);
        theme.IsSubMenuOpen = true;
        Flush(window);
    }

    private static void Close(Window window, MenuItem tools, MenuItem theme)
    {
        theme.IsSubMenuOpen = false;
        tools.IsSubMenuOpen = false;
        Flush(window);
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
