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

public class ThemeS36Tests
{
    // SH-001 §7 Themes table, rows 1–14.
    private static readonly string[] MenuOrder =
    [
        "Light", "Dark", "Amethyst", "Apricot", "Citrine", "Ember", "Evergreen", "Glacier", "Graphite",
        "Harbor", "Linen", "Midnight", "Petal", "Use system setting"
    ];

    private static readonly Dictionary<string, (string Base, string Accent, string Shell)> SpecPalettes = new()
    {
        ["Light"] = ("Light", "#3B5BDB", "#F3F3F5"),
        ["Dark"] = ("Dark", "#8EA2FF", "#1F1F23"),
        ["Amethyst"] = ("Dark", "#C4A8F0", "#3A2559"),
        ["Apricot"] = ("Light", "#9A4A12", "#F7D9B8"),
        ["Citrine"] = ("Light", "#6E5A0E", "#F2E7B6"),
        ["Ember"] = ("Dark", "#FF9E8A", "#5A1A14"),
        ["Evergreen"] = ("Dark", "#9AD8A8", "#1C3A26"),
        ["Glacier"] = ("Light", "#22646E", "#D3E9EC"),
        ["Graphite"] = ("Dark", "#B9C3D1", "#2E3540"),
        ["Harbor"] = ("Light", "#24506B", "#C9DCEA"),
        ["Linen"] = ("Light", "#7D4E42", "#F3E8E3"),
        ["Midnight"] = ("Dark", "#9CC0EE", "#13263F"),
        ["Petal"] = ("Light", "#9C1F52", "#F8C6DA"),
    };

    [AvaloniaFact]
    public void S36_ThemeMenu_ListsFourteenRowsInTableOrderWithFramedSwatchOrSystemBullet()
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
            Assert.Equal(MenuOrder, items.Select(Label));

            var harbor = app.Palettes.Single(palette => palette.Name == "Harbor");
            app.SelectTheme(harbor.Variant);
            Open(window, tools, theme);
            var framed = items[..^1].Where(item => Assert.IsType<Border>(item.Icon).Classes.Contains("selected")).Select(Label);
            Assert.Equal(["Harbor"], framed);
            Assert.False(Assert.Single(Assert.IsType<Panel>(items[^1].Icon).Children.OfType<Ellipse>()).IsVisible);
            Close(window, tools, theme);

            app.SelectTheme(ThemeVariant.Default);
            Open(window, tools, theme);
            Assert.All(items[..^1], item => Assert.DoesNotContain("selected", Assert.IsType<Border>(item.Icon).Classes));
            Assert.True(Assert.Single(Assert.IsType<Panel>(items[^1].Icon).Children.OfType<Ellipse>()).IsVisible);
            Close(window, tools, theme);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public void S36_ThemeMenu_SwatchShowsShellBackgroundWithItsLightOrDarkEditorInset()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var window = new MainWindow();
        window.Show();
        try
        {
            var theme = Assert.Single(ToolsMenu(window).Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu");
            foreach (var (item, palette) in theme.Items.Cast<MenuItem>().Zip(app.Palettes))
            {
                var swatch = Assert.IsType<Border>(item.Icon);
                Assert.Equal(Color.Parse(SpecPalettes[palette.Name].Shell), Assert.IsAssignableFrom<ISolidColorBrush>(swatch.Background).Color);
                var editorBase = app.Palettes.Single(other => other.Name == SpecPalettes[palette.Name].Base);
                Assert.Equal(Brush(editorBase.Resources, "SurfaceBrush"),
                    Assert.IsAssignableFrom<ISolidColorBrush>(Assert.IsType<Border>(swatch.Child).Background).Color);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void S36_DroppedPaletteFile_JoinsTheMenuListUnderItsOwnName()
    {
        var shipped = System.IO.Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var file in Directory.EnumerateFiles(shipped, "*.json"))
                File.Copy(file, System.IO.Path.Combine(folder.FullName, System.IO.Path.GetFileName(file)));
            var harbor = File.ReadAllText(System.IO.Path.Combine(shipped, "Harbor.json"));
            File.WriteAllText(System.IO.Path.Combine(folder.FullName, "Copy.json"),
                harbor.Replace("\"Name\": \"Harbor\"", "\"Name\": \"Driftwood\"", StringComparison.Ordinal));

            var themes = ThemeCatalog.Load(folder.FullName);
            Assert.Equal([.. MenuOrder[..^1].Take(5), "Driftwood", .. MenuOrder[5..^1]], themes.Select(palette => palette.Name));
            var added = themes.Single(palette => palette.Name == "Driftwood");
            Assert.Equal(ThemeVariant.Light, added.Variant.InheritVariant);
            Assert.Null(ThemeCatalog.LabelKey(added.Name));
            Assert.All(themes.Where(palette => palette != added), palette => Assert.NotNull(ThemeCatalog.LabelKey(palette.Name)));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void S36_EachColorTheme_RestylesShellWithoutRestartAndMatchThemeGivesItsBaseEditor()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Flush(window);
            Assert.Equal(EditorAppearanceOption.MatchTheme, settings.Get(SettingsStore.EditorAppearance));
            var view = window.GetVisualDescendants().OfType<QueryDocumentView>().First();
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>());
            var items = Assert.Single(ToolsMenu(window).Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu")
                .Items.Cast<MenuItem>().ToArray();

            foreach (var name in MenuOrder[..^1])
            {
                var palette = app.Palettes.Single(p => p.Name == name);
                var spec = SpecPalettes[name];
                items.Single(item => Label(item) == name).Command!.Execute(null);
                Flush(window);

                Assert.Equal(palette.Variant, window.ActualThemeVariant);
                Assert.Equal(Brush(palette.Resources, "SurfaceBrush"), Assert.IsAssignableFrom<ISolidColorBrush>(tree.Background).Color);
                Assert.Equal(Color.Parse(spec.Accent), Brush(palette.Resources, "AccentBrush"));
                Assert.Equal(Color.Parse(spec.Shell), Brush(palette.Resources, "ShellBrush"));

                var editorBase = spec.Base == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
                Assert.Equal(editorBase, view.EditorThemeScope.RequestedThemeVariant);
                Assert.Equal(editorBase, view.Editor.ActualThemeVariant);
                var baseKeyword = Brush(app.Palettes.Single(p => p.Variant == editorBase).Resources, "SqlKeywordBrush");
                Assert.Equal(baseKeyword, Assert.IsAssignableFrom<ISolidColorBrush>(
                    view.Editor.ColorPalette.GetColor(SqlTokenKind.Keyword)!.Foreground!.GetBrush(null)).Color);
            }
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void S36_VisualExperienceThemeSettings_ListAllThirteenNamedThemes()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Flush(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<OptionsDocumentView>());
            view.SelectCategory(OptionsCatalog.EnvironmentVisualExperienceId);
            Flush(window);

            string[] Choices(string key) => Assert.Single(view.GetVisualDescendants().OfType<ComboBox>(), combo => combo.Name == $"Setting_{key}")
                .Items.Select(item => item!.ToString()!).ToArray();

            Assert.Equal(["Use system setting", .. MenuOrder[..^1]], Choices(SettingsStore.Theme.Key));
            Assert.Equal(MenuOrder[..^1], Choices(SettingsStore.SystemLightTheme.Key));
            Assert.Equal(MenuOrder[..^1], Choices(SettingsStore.SystemDarkTheme.Key));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void S36_FontsAndColors_TintedThemeShowsAndStoresItsBaseThemeColors()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Flush(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<OptionsDocumentView>());
            view.SelectCategory(OptionsCatalog.EnvironmentFontsAndColorsId);
            Flush(window);
            var fonts = Assert.Single(view.GetVisualDescendants().OfType<FontsAndColorsView>());

            app.SelectTheme(app.Palettes.Single(p => p.Name == "Midnight").Variant);
            Flush(window);
            Assert.Equal("Showing settings for the Dark theme", fonts.ThemeCaptionText);

            app.SelectTheme(app.Palettes.Single(p => p.Name == "Glacier").Variant);
            Flush(window);
            Assert.Equal("Showing settings for the Light theme", fonts.ThemeCaptionText);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public void S36_ShippedPalettes_KeepReadableTextAndAccentContrast()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        foreach (var palette in app.Palettes)
        {
            var text = Brush(palette.Resources, "TextBrush");
            foreach (var background in new[] { "ShellBrush", "SurfaceBrush", "SelectionBrush", "HoverBrush", "HeaderBrush" })
                Assert.True(Contrast(text, Brush(palette.Resources, background)) >= 4.5, $"{palette.Name}: text on {background}");
            Assert.True(Contrast(Brush(palette.Resources, "AccentBrush"), Brush(palette.Resources, "ShellBrush")) >= 3,
                $"{palette.Name}: accent on shell");
        }
    }

    private static Color Brush(IResourceDictionary resources, string key) =>
        Assert.IsAssignableFrom<ISolidColorBrush>(resources[key]).Color;

    private static double Contrast(Color a, Color b)
    {
        static double Luminance(Color c)
        {
            static double Channel(byte value)
            {
                var v = value / 255.0;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
        }
        var (high, low) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (high + 0.05) / (low + 0.05);
    }

    private static MenuItem ToolsMenu(Window window)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
        return Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ToolsMenu");
    }

    private static string Label(MenuItem item) => (item.Header?.ToString() ?? string.Empty).Replace("_", string.Empty, StringComparison.Ordinal);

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
