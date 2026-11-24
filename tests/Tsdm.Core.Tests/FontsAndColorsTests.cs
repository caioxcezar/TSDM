using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class FontsAndColorsTests
{
    [Fact]
    public void DLG010_06_FontFamilyAndSizePersistAndResetToDefaults()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var store = new SettingsStore(paths, _ => { });
            var category = FontsAndColorsCatalog.TextEditor;

            Assert.Equal(FontsAndColorsCatalog.DefaultMonospaceFontFamily,
                FontsAndColorsCatalog.GetEffectiveFontFamily(store, category));
            Assert.Equal(10, FontsAndColorsCatalog.GetEffectiveFontSize(store, category));
            Assert.False(FontsAndColorsCatalog.IsCategoryModified(store, category, "Light"));

            FontsAndColorsCatalog.SetFontFamily(store, category, "DejaVu Sans Mono");
            FontsAndColorsCatalog.SetFontSize(store, category, 14);

            Assert.True(FontsAndColorsCatalog.IsCategoryModified(store, category, "Light"));
            Assert.Equal("DejaVu Sans Mono", FontsAndColorsCatalog.GetEffectiveFontFamily(store, category));
            Assert.Equal(14, FontsAndColorsCatalog.GetEffectiveFontSize(store, category));

            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            Assert.Equal("DejaVu Sans Mono", FontsAndColorsCatalog.GetEffectiveFontFamily(reloaded, category));
            Assert.Equal(14, FontsAndColorsCatalog.GetEffectiveFontSize(reloaded, category));

            // Out-of-range sizes clamp to 6..24.
            FontsAndColorsCatalog.SetFontSize(reloaded, category, 99);
            Assert.Equal(FontsAndColorsCatalog.MaxFontSize, FontsAndColorsCatalog.GetEffectiveFontSize(reloaded, category));
            FontsAndColorsCatalog.SetFontSize(reloaded, category, 2);
            Assert.Equal(FontsAndColorsCatalog.MinFontSize, FontsAndColorsCatalog.GetEffectiveFontSize(reloaded, category));

            FontsAndColorsCatalog.ResetCategory(reloaded, category, "Light");
            Assert.False(FontsAndColorsCatalog.IsCategoryModified(reloaded, category, "Light"));
            Assert.Equal(FontsAndColorsCatalog.DefaultMonospaceFontFamily,
                FontsAndColorsCatalog.GetEffectiveFontFamily(reloaded, category));
            Assert.Equal(10, FontsAndColorsCatalog.GetEffectiveFontSize(reloaded, category));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void DLG010_07_ColorOverridePersistsPerThemeAndResetRestoresDefaults()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var store = new SettingsStore(paths, _ => { });
            var category = FontsAndColorsCatalog.TextEditor;

            FontsAndColorsCatalog.SetColorOverride(store, category.Id, "Light", "Keyword",
                new SyntaxColorOverride(Foreground: "#800080", Bold: true));

            Assert.True(FontsAndColorsCatalog.IsCategoryModified(store, category, "Light"));
            Assert.False(FontsAndColorsCatalog.IsCategoryModified(store, category, "Dark"));

            var lightOverride = FontsAndColorsCatalog.GetColorOverride(store, category.Id, "Light", "Keyword");
            Assert.NotNull(lightOverride);
            Assert.Equal("#800080", lightOverride.Foreground);
            Assert.True(lightOverride.Bold);
            Assert.Null(FontsAndColorsCatalog.GetColorOverride(store, category.Id, "Dark", "Keyword"));

            FontsAndColorsCatalog.ResetCategory(store, category, "Light");
            Assert.False(FontsAndColorsCatalog.IsCategoryModified(store, category, "Light"));
            Assert.Null(FontsAndColorsCatalog.GetColorOverride(store, category.Id, "Light", "Keyword"));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void DLG010_FontsAndColors_ResetAllCategoriesClearsEveryCategory()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var store = new SettingsStore(paths, _ => { });

            FontsAndColorsCatalog.SetFontSize(store, FontsAndColorsCatalog.TextEditor, 13);
            FontsAndColorsCatalog.SetFontSize(store, FontsAndColorsCatalog.GridResults, 12);
            FontsAndColorsCatalog.SetColorOverride(store, FontsAndColorsCatalog.GridResultsId, "Light", "NullCell",
                new SyntaxColorOverride(Background: "#FFFF00"));

            Assert.True(FontsAndColorsCatalog.IsAnyCategoryModified(store, "Light"));

            FontsAndColorsCatalog.ResetAllCategories(store, "Light");

            Assert.False(FontsAndColorsCatalog.IsAnyCategoryModified(store, "Light"));
            Assert.Equal(10, FontsAndColorsCatalog.GetEffectiveFontSize(store, FontsAndColorsCatalog.TextEditor));
            Assert.Equal(9, FontsAndColorsCatalog.GetEffectiveFontSize(store, FontsAndColorsCatalog.GridResults));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void DLG010_FontsAndColors_FilterDisplayItemsMatchesLocalizedLabels()
    {
        var labels = new Dictionary<string, string>
        {
            ["FontsColorsItemPlainText"] = "Plain Text",
            ["FontsColorsItemKeyword"] = "Keyword",
            ["FontsColorsItemComment"] = "Comment"
        };

        var filtered = FontsAndColorsCatalog.FilterDisplayItems(
            FontsAndColorsCatalog.TextEditor,
            "key",
            key => labels.GetValueOrDefault(key, key));

        var match = Assert.Single(filtered);
        Assert.Equal("Keyword", match.Key);
    }

    [Theory]
    [InlineData("#800080", true, "#800080")]
    [InlineData("800080", true, "#800080")]
    [InlineData("#0fA", true, "#00FFAA")]
    [InlineData("not-a-color", false, "")]
    [InlineData("#12345", false, "")]
    [InlineData("", false, "")]
    public void DLG010_FontsAndColors_TryNormalizeHexColorValidatesAndNormalizes(
        string input, bool expectedValid, string expectedNormalized)
    {
        var valid = FontsAndColorsCatalog.TryNormalizeHexColor(input, out var normalized);
        Assert.Equal(expectedValid, valid);
        Assert.Equal(expectedNormalized, normalized);
    }

    [Fact]
    public void DLG010_FontsAndColors_ModifiedFilterIncludesFontsAndColorsWhenOverridden()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var store = new SettingsStore(paths, _ => { });
            var root = OptionsCatalog.BuildDefault();

            var emptyModified = OptionsCatalog.FilterTree(root, string.Empty, OptionsFilterMode.Modified, store, key => key);
            Assert.Null(OptionsCatalog.FindFilteredCategory(emptyModified, OptionsCatalog.EnvironmentFontsAndColorsId));

            FontsAndColorsCatalog.SetFontSize(store, FontsAndColorsCatalog.TextEditor, 16);

            var withModified = OptionsCatalog.FilterTree(root, string.Empty, OptionsFilterMode.Modified, store, key => key);
            Assert.NotNull(OptionsCatalog.FindFilteredCategory(withModified, OptionsCatalog.EnvironmentFontsAndColorsId));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
