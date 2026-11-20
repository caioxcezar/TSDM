using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Tsdm.App;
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
            var theme = Assert.IsType<MenuItem>(Assert.Single(tools.Items));
            var items = theme.Items.Cast<MenuItem>().ToArray();
            Assert.Equal("Light", items[0].Header);
            Assert.Equal("Dark", items[1].Header);
            Assert.Equal("Use system setting", items[^1].Header);

            Window? dialog = null;
            try
            {
                items[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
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

                items[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
                Assert.Equal(ThemeVariant.Dark, dialog.ActualThemeVariant);
                Assert.NotEqual(lightWell, Assert.IsAssignableFrom<ISolidColorBrush>(well.Background).Color);
                Assert.NotEqual(lightTree, Assert.IsAssignableFrom<ISolidColorBrush>(tree.Background).Color);

                items[^1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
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

    private sealed class TemporaryThemeFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
