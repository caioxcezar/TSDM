using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ThemeTests
{
    [AvaloniaFact]
    public void F24_ThemeMenuUpdatesExistingShellAndDockThenRestoresSystemTheme()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        var window = new MainWindow();
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var tools = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ToolsMenu");
            var theme = Assert.Single(tools.Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu");
            var items = theme.Items.Cast<MenuItem>().ToArray();
            Assert.Equal("Light", items[0].Header);
            Assert.Equal("Dark", items[1].Header);
            Assert.Equal("Use system setting", items[^1].Header);

            Window? dialog = null;
            try
            {
                items[0].Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var documents = Assert.Single(window.GetVisualDescendants().OfType<DocumentControl>());
                var well = Assert.Single(documents.GetVisualDescendants().OfType<Border>(), border =>
                    border.Name == "PART_Border" && ReferenceEquals(border.TemplatedParent, documents));
                var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>());
                dialog = new Window();
                dialog.Show(window);
                Assert.Equal(ThemeVariant.Light, dialog.ActualThemeVariant);
                Assert.Equal("Selawik", window.FontFamily.Name);
                var lightWell = Assert.IsAssignableFrom<ISolidColorBrush>(well.Background).Color;
                var lightTree = Assert.IsAssignableFrom<ISolidColorBrush>(tree.Background).Color;

                items[1].Command!.Execute(null);
                Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
                Assert.Equal(ThemeVariant.Dark, dialog.ActualThemeVariant);
                Assert.NotEqual(lightWell, Assert.IsAssignableFrom<ISolidColorBrush>(well.Background).Color);
                Assert.NotEqual(lightTree, Assert.IsAssignableFrom<ISolidColorBrush>(tree.Background).Color);

                items[^1].Command!.Execute(null);
                Assert.Equal(ThemeVariant.Default, app.RequestedThemeVariant);
            }
            finally
            {
                dialog?.Close();
            }
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public void F24_DiscoveryLoadsAnAddedPaletteThroughTheSameLoader()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        using var folder = new TemporaryThemeFolder();
        File.Copy(Path.Combine(shipped, "Light.json"), Path.Combine(folder.Path, "Light.json"));
        var dark = File.ReadAllText(Path.Combine(shipped, "Dark.json"));
        File.WriteAllText(Path.Combine(folder.Path, "Dark.json"), dark);
        File.WriteAllText(Path.Combine(folder.Path, "New.json"), dark.Replace("\"Name\": \"Dark\"", "\"Name\": \"Example\"", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder.Path, "Malformed.json"), "{}");

        var themes = ThemeCatalog.Load(folder.Path);
        Assert.Equal(new[] { "Light", "Dark", "Example" }, themes.Select(palette => palette.Name));
        Assert.Equal(ThemeVariant.Dark, themes[2].Variant.InheritVariant);
        Assert.IsAssignableFrom<IBrush>(themes[2].Resources["SqlKeywordBrush"]);
    }

    [Fact]
    public void F24_AuthoredViewsUseThemeResourcesForColorsAndFontSizes()
    {
        var assembly = typeof(ThemeTests).Assembly;
        const string prefix = "ThemeAudit.";
        var fileNames = assembly.GetManifestResourceNames().Where(name => name.StartsWith(prefix, StringComparison.Ordinal));
        Assert.Contains("ThemeAudit.MainWindow.cs", fileNames);
        foreach (var fileName in fileNames)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(fileName)!);
            var source = reader.ReadToEnd();
            Assert.DoesNotMatch(new Regex(
                """(?:["']#[0-9a-fA-F]{3,8}["']|\b(?:Colors|Brushes)\.|\bColor\.From(?:Argb|Rgb)\b|\bFontSize\s*=\s*["']?\d)"""), source);
        }
    }

    [AvaloniaTheory]
    [InlineData("UiFont", "Selawik", "Selawik", "selawk.ttf")]
    [InlineData("EditorFont", "Cascadia Mono", "CascadiaMono", "CascadiaMono-Regular.ttf")]
    public void F24_FontResourcesIncludeOriginalOflNotices(string key, string familyName, string folder, string fontName)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        Assert.True(app.TryGetResource(key, null, out var resource));
        Assert.Equal(familyName, Assert.IsType<FontFamily>(resource).Name);
        var location = new Uri($"avares://Tsdm.App/Assets/Fonts/{folder}/");
        using var font = AssetLoader.Open(new Uri(location, fontName));
        Assert.True(font.Length > 0);
        using var notice = new StreamReader(AssetLoader.Open(new Uri(location, "OFL.txt")));
        Assert.Contains("SIL Open Font License, Version 1.1", notice.ReadToEnd(), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void SH001_UserPalettes_ResolveUnderAppPathsConfigAfterShippedFolder()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        var paths = AppPaths.Resolve("/home/tester", key => key == "XDG_CONFIG_HOME" ? "/xdg-config" : null);

        Assert.Equal(Path.Combine("/xdg-config", "tsdm", "Themes", "Palettes"), ThemeCatalog.UserPalettesFolder(paths));
        Assert.Equal([shipped, ThemeCatalog.UserPalettesFolder(paths)], new DesktopApp(null, paths: paths).PaletteFolders());
        Assert.Equal([shipped], new DesktopApp(null).PaletteFolders());
    }

    [AvaloniaFact]
    public void SH001_UserPalettes_MissingDirectoryIsSilentlyIgnored()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        using var configRoot = new TemporaryThemeFolder();
        var missingUserFolder = Path.Combine(configRoot.Path, "Themes", "Palettes");
        var errors = new List<string>();

        var themes = ThemeCatalog.Load([shipped, missingUserFolder], reportError: errors.Add);

        Assert.Empty(errors);
        Assert.Equal(ThemeCatalog.Load(shipped).Select(p => p.Name), themes.Select(p => p.Name));
    }

    [AvaloniaFact]
    public void SH001_UserPalettes_MalformedJsonReportsErrorWithoutBlockingOtherPalettes()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        using var configRoot = new TemporaryThemeFolder();
        var userFolder = Directory.CreateDirectory(Path.Combine(configRoot.Path, "Themes", "Palettes")).FullName;
        var dark = File.ReadAllText(Path.Combine(shipped, "Dark.json"));
        var brokenSyntax = Path.Combine(userFolder, "01-BrokenSyntax.json");
        var missingFields = Path.Combine(userFolder, "02-MissingFields.json");
        File.WriteAllText(brokenSyntax, "{ not valid json");
        File.WriteAllText(missingFields, "{}");
        File.WriteAllText(Path.Combine(userFolder, "03-Ocean.json"),
            dark.Replace("\"Name\": \"Dark\"", "\"Name\": \"Ocean\"", StringComparison.Ordinal));

        var errors = new List<string>();
        var themes = ThemeCatalog.Load([shipped, userFolder], reportError: errors.Add);

        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, message => message.Contains(brokenSyntax, StringComparison.Ordinal));
        Assert.Contains(errors, message => message.Contains(missingFields, StringComparison.Ordinal));
        Assert.Contains(themes, palette => palette.Name == "Light" && palette.Variant == ThemeVariant.Light);
        Assert.Contains(themes, palette => palette.Name == "Dark" && palette.Variant == ThemeVariant.Dark);
        var ocean = Assert.Single(themes, palette => palette.Name == "Ocean");
        Assert.Equal(ThemeVariant.Dark, ocean.Variant.InheritVariant);
    }

    [AvaloniaFact]
    public void SH001_UserPalettes_DuplicatesAreRejectedAndShippedInvariantsStayIntact()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        using var configRoot = new TemporaryThemeFolder();
        var userFolder = Directory.CreateDirectory(Path.Combine(configRoot.Path, "Themes", "Palettes")).FullName;
        var shippedThemes = ThemeCatalog.Load(shipped);
        var shippedHarborShell = Assert.IsAssignableFrom<ISolidColorBrush>(
            shippedThemes.Single(p => p.Name == "Harbor").Resources["ShellBrush"]).Color;

        var harborJson = File.ReadAllText(Path.Combine(shipped, "Harbor.json"));
        var darkJson = File.ReadAllText(Path.Combine(shipped, "Dark.json"));
        var lightJson = File.ReadAllText(Path.Combine(shipped, "Light.json"));

        File.WriteAllText(Path.Combine(userFolder, "01-Light.json"), lightJson.Replace("#F3F3F5", "#112233", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(userFolder, "02-Dark.json"), darkJson.Replace("#1F1F23", "#223344", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(userFolder, "03-HarborDup.json"),
            harborJson.Replace("\"Name\": \"Harbor\"", "\"Name\": \"harbor\"", StringComparison.Ordinal)
                .Replace("#C9DCEA", "#334455", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(userFolder, "04-OceanA.json"),
            darkJson.Replace("\"Name\": \"Dark\"", "\"Name\": \"Ocean\"", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(userFolder, "05-OceanB.json"),
            darkJson.Replace("\"Name\": \"Dark\"", "\"Name\": \"ocean\"", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(userFolder, "06-Cedar.json"),
            harborJson.Replace("\"Name\": \"Harbor\"", "\"Name\": \"Cedar\"", StringComparison.Ordinal));

        var errors = new List<string>();
        var themes = ThemeCatalog.Load([shipped, shipped, userFolder], reportError: errors.Add);

        Assert.Equal(4, errors.Count);
        Assert.All(errors, message => Assert.Contains("Duplicate theme name", message, StringComparison.Ordinal));
        Assert.Equal(ThemeVariant.Light, themes.Single(p => p.Name == "Light").Variant);
        Assert.Equal(ThemeVariant.Dark, themes.Single(p => p.Name == "Dark").Variant);
        Assert.Equal(shippedHarborShell,
            Assert.IsAssignableFrom<ISolidColorBrush>(themes.Single(p => p.Name == "Harbor").Resources["ShellBrush"]).Color);
        Assert.Single(themes, p => p.Name == "Ocean");
        Assert.Single(themes, p => p.Name == "Cedar");
    }

    [AvaloniaFact]
    public void SH001_UserPalettes_AppearInThemeMenuAndOptionsGeneralVisualExperience()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var originalFolders = app.PaletteFolders();
        var originalTheme = app.SelectedTheme;
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        using var configRoot = new TemporaryThemeFolder();
        var paths = new AppPaths(configRoot.Path, configRoot.Path, configRoot.Path, configRoot.Path);
        var userFolder = Directory.CreateDirectory(ThemeCatalog.UserPalettesFolder(paths)).FullName;
        var harborJson = File.ReadAllText(Path.Combine(shipped, "Harbor.json"));
        File.WriteAllText(Path.Combine(userFolder, "Driftwood.json"),
            harborJson.Replace("\"Name\": \"Harbor\"", "\"Name\": \"Driftwood\"", StringComparison.Ordinal));

        var errors = new List<string>();
        app.LoadPalettes([shipped, userFolder], errors.Add);
        Assert.Empty(errors);
        Assert.Null(ThemeCatalog.LabelKey("Driftwood"));

        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var tools = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ToolsMenu");
            var theme = Assert.Single(tools.Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu");
            var items = theme.Items.Cast<MenuItem>().ToArray();
            var driftwoodItem = Assert.Single(items, item =>
                string.Equals(item.Header?.ToString(), "Driftwood", StringComparison.Ordinal));

            driftwoodItem.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal("Driftwood", window.ActualThemeVariant.Key);
            Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant.InheritVariant);

            window.Commands["Options"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var view = Assert.Single(window.GetVisualDescendants().OfType<OptionsDocumentView>());
            view.SelectCategory(OptionsCatalog.EnvironmentVisualExperienceId);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            string[] Choices(string key) => Assert.Single(view.GetVisualDescendants().OfType<ComboBox>(),
                combo => combo.Name == $"Setting_{key}").Items.Select(item => item!.ToString()!).ToArray();

            Assert.Contains("Driftwood", Choices(SettingsStore.Theme.Key));
            Assert.Contains("Driftwood", Choices(SettingsStore.SystemLightTheme.Key));
            Assert.Contains("Driftwood", Choices(SettingsStore.SystemDarkTheme.Key));
        }
        finally
        {
            window.Close();
            app.LoadPalettes(originalFolders);
            app.SelectTheme(originalTheme);
        }
    }

    [AvaloniaFact]
    public void SH001_UserPalettes_EditorPaletteNameCollisionIsRejectedAtStartup()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        var editorShipped = Path.Combine(AppContext.BaseDirectory, "Themes", "EditorPalettes");
        var shippedEditorPalettes = ThemeCatalog.Load(editorShipped);
        var shippedDarkSurface = Assert.IsAssignableFrom<ISolidColorBrush>(
            shippedEditorPalettes.Single(p => p.Name == DesktopApp.DarkExtraContrastPalette).Resources["SurfaceBrush"]).Color;
        var shippedLightSurface = Assert.IsAssignableFrom<ISolidColorBrush>(
            shippedEditorPalettes.Single(p => p.Name == DesktopApp.LightExtraContrastPalette).Resources["SurfaceBrush"]).Color;

        using var configRoot = new TemporaryThemeFolder();
        var paths = new AppPaths(configRoot.Path, configRoot.Path, configRoot.Path, configRoot.Path);
        var userFolder = Directory.CreateDirectory(ThemeCatalog.UserPalettesFolder(paths)).FullName;

        var darkExtraFile = Path.Combine(userFolder, "01-DarkExtraContrast.json");
        var lightExtraFile = Path.Combine(userFolder, "02-LightExtraContrast.json");
        var darkExtraJson = File.ReadAllText(Path.Combine(editorShipped, "DarkExtraContrast.json"));
        var lightExtraJson = File.ReadAllText(Path.Combine(editorShipped, "LightExtraContrast.json"));
        var harborJson = File.ReadAllText(Path.Combine(shipped, "Harbor.json"));

        File.WriteAllText(darkExtraFile,
            darkExtraJson.Replace("\"Surface\": \"#000000\"", "\"Surface\": \"#123456\"", StringComparison.Ordinal));
        File.WriteAllText(lightExtraFile,
            lightExtraJson.Replace("\"Name\": \"LightExtraContrast\"", "\"Name\": \"lightextracontrast\"", StringComparison.Ordinal)
                .Replace("\"Surface\": \"#FFFFFF\"", "\"Surface\": \"#654321\"", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(userFolder, "03-Driftwood.json"),
            harborJson.Replace("\"Name\": \"Harbor\"", "\"Name\": \"Driftwood\"", StringComparison.Ordinal));

        var errors = new List<string>();
        var startupApp = new DesktopApp(null, paths: paths, reportError: errors.Add);
        startupApp.Initialize();

        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, message => message.Contains(darkExtraFile, StringComparison.Ordinal) &&
            message.Contains("Duplicate theme name", StringComparison.Ordinal));
        Assert.Contains(errors, message => message.Contains(lightExtraFile, StringComparison.Ordinal) &&
            message.Contains("Duplicate theme name", StringComparison.Ordinal));

        Assert.DoesNotContain(startupApp.Palettes, p =>
            string.Equals(p.Name, DesktopApp.DarkExtraContrastPalette, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(startupApp.Palettes, p =>
            string.Equals(p.Name, DesktopApp.LightExtraContrastPalette, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(startupApp.Palettes, p => p.Name == "Driftwood");

        var darkVariant = startupApp.EditorVariant(EditorAppearanceOption.DarkHighContrast);
        var lightVariant = startupApp.EditorVariant(EditorAppearanceOption.LightHighContrast);
        Assert.Equal(DesktopApp.DarkExtraContrastPalette, darkVariant.Key);
        Assert.Equal(DesktopApp.LightExtraContrastPalette, lightVariant.Key);
        Assert.True(startupApp.TryGetResource("SurfaceBrush", darkVariant, out var darkSurface));
        Assert.True(startupApp.TryGetResource("SurfaceBrush", lightVariant, out var lightSurface));
        Assert.Equal(shippedDarkSurface, Assert.IsAssignableFrom<ISolidColorBrush>(darkSurface).Color);
        Assert.Equal(shippedLightSurface, Assert.IsAssignableFrom<ISolidColorBrush>(lightSurface).Color);
    }

    private sealed class TemporaryThemeFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
