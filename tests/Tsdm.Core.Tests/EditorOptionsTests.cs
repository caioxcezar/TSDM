using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class EditorOptionsTests
{
    [Fact]
    public void QE002_5_EditorOptionsDefaultsHaveLineNumbersOnAndWrapAndWhitespaceOff()
    {
        var defaults = EditorOptions.Default;
        Assert.True(defaults.LineNumbers);
        Assert.False(defaults.WordWrap);
        Assert.False(defaults.ShowWhitespace);
        Assert.Same(defaults, EditorOptions.FromSettings(null));

        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var settings = new SettingsStore(paths, _ => { });
            Assert.Same(defaults, EditorOptions.FromSettings(settings));

            settings.Set(SettingsStore.EditorLineNumbers, false);
            settings.Set(SettingsStore.EditorWordWrap, true);
            settings.Set(SettingsStore.EditorShowWhitespace, true);
            var updated = EditorOptions.FromSettings(settings);
            Assert.False(updated.LineNumbers);
            Assert.True(updated.WordWrap);
            Assert.True(updated.ShowWhitespace);

            settings.Set(SettingsStore.EditorLineNumbers, true);
            settings.Set(SettingsStore.EditorWordWrap, false);
            settings.Set(SettingsStore.EditorShowWhitespace, false);
            Assert.Same(defaults, EditorOptions.FromSettings(settings));
        }
        finally
        {
            Directory.Delete(temp.FullName, recursive: true);
        }
    }

    [Fact]
    public void QE002_4_EditorZoomClampsStepsWheelAndScalesFontSize()
    {
        Assert.Equal([20, 50, 70, 100, 150, 200, 400], EditorZoom.Presets);
        Assert.Equal(100, EditorZoom.DefaultPercent);
        Assert.Equal(20, EditorZoom.Clamp(5));
        Assert.Equal(400, EditorZoom.Clamp(500));
        Assert.Equal("100 %", EditorZoom.FormatPercent(100));
        Assert.Equal("20 %", EditorZoom.FormatPercent(10));
        Assert.Equal("400 %", EditorZoom.FormatPercent(999));

        Assert.Equal(110, EditorZoom.StepWheel(100, 1.0));
        Assert.Equal(90, EditorZoom.StepWheel(100, -1.0));
        Assert.Equal(110, EditorZoom.StepWheel(100, 0.25));
        Assert.Equal(90, EditorZoom.StepWheel(100, -0.25));
        Assert.Equal(20, EditorZoom.StepWheel(20, -1.0));
        Assert.Equal(400, EditorZoom.StepWheel(400, 1.0));
        Assert.Equal(100, EditorZoom.StepWheel(100, 0));

        Assert.Equal(EditorZoom.DefaultFontSizeDip, EditorZoom.ScaleFontSize(EditorZoom.DefaultFontSizeDip, 100), 6);
        Assert.Equal(EditorZoom.DefaultFontSizeDip * 1.5, EditorZoom.ScaleFontSize(EditorZoom.DefaultFontSizeDip, 150), 6);
        Assert.Equal(EditorZoom.DefaultFontSizeDip * 0.2, EditorZoom.ScaleFontSize(EditorZoom.DefaultFontSizeDip, 10), 6);
        Assert.Equal(EditorZoom.DefaultFontSizeDip * 4.0, EditorZoom.ScaleFontSize(EditorZoom.DefaultFontSizeDip, 500), 6);
    }

    [Theory]
    [InlineData("1", 10, true, 1)]
    [InlineData("10", 10, true, 10)]
    [InlineData(" 5 ", 10, true, 5)]
    [InlineData("0", 10, false, 0)]
    [InlineData("11", 10, false, 0)]
    [InlineData("-1", 10, false, 0)]
    [InlineData("+2", 10, false, 0)]
    [InlineData("", 10, false, 0)]
    [InlineData("   ", 10, false, 0)]
    [InlineData(null, 10, false, 0)]
    [InlineData("abc", 10, false, 0)]
    [InlineData("3a", 10, false, 0)]
    [InlineData("1", 0, false, 0)]
    public void QE002_12_TryParseGoToLineAcceptsOnlyInRangePositiveIntegers(
        string? input, int maxLine, bool expectedValid, int expectedLine)
    {
        var valid = EditorNavigation.TryParseGoToLine(input, maxLine, out var line);
        Assert.Equal(expectedValid, valid);
        Assert.Equal(expectedLine, line);
    }
}
