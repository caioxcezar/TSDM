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

    [Fact]
    public void D23_EditorOptionsReadsAllTextEditorSettingsAndResetsToDefault()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var settings = new SettingsStore(paths, _ => { });
            Assert.Same(EditorOptions.Default, EditorOptions.FromSettings(settings));

            settings.Set(SettingsStore.EditorDragDropEditing, false);
            settings.Set(SettingsStore.EditorCutCopyWholeLine, false);
            settings.Set(SettingsStore.EditorAutomaticDelimiterHighlighting, false);
            settings.Set(SettingsStore.EditorTrackChanges, false);
            settings.Set(SettingsStore.EditorHighlightCurrentLine, false);
            settings.Set(SettingsStore.EditorLineSpacing, EditorLineSpacingOption.OnePointFive);
            settings.Set(SettingsStore.EditorVirtualSpace, true);
            settings.Set(SettingsStore.EditorSingleClickUrlNavigation, false);
            settings.Set(SettingsStore.EditorCutCopyBlankLines, false);
            settings.Set(SettingsStore.EditorAutoListMembers, false);
            settings.Set(SettingsStore.EditorIndenting, EditorIndentingOption.Smart);
            settings.Set(SettingsStore.EditorTabSize, 2);
            settings.Set(SettingsStore.EditorIndentSize, 3);
            settings.Set(SettingsStore.EditorTabCharacter, EditorTabCharacterOption.InsertSpaces);
            settings.Set(SettingsStore.EditorShowHorizontalScrollBar, false);
            settings.Set(SettingsStore.EditorShowVerticalScrollBar, false);

            var updated = EditorOptions.FromSettings(settings);
            Assert.False(updated.DragDropEditing);
            Assert.False(updated.CutCopyWholeLine);
            Assert.False(updated.AutomaticDelimiterHighlighting);
            Assert.False(updated.TrackChanges);
            Assert.False(updated.HighlightCurrentLine);
            Assert.Equal(EditorLineSpacingOption.OnePointFive, updated.LineSpacing);
            Assert.Equal(1.5, EditorLineSpacing.ToFactor(updated.LineSpacing));
            Assert.True(updated.VirtualSpace);
            Assert.False(updated.SingleClickUrlNavigation);
            Assert.False(updated.CutCopyBlankLines);
            Assert.False(updated.AutoListMembers);
            Assert.Equal(EditorIndentingOption.Smart, updated.Indenting);
            Assert.Equal(2, updated.TabSize);
            Assert.Equal(3, updated.IndentSize);
            Assert.True(updated.InsertSpaces);
            Assert.False(updated.ShowHorizontalScrollBar);
            Assert.False(updated.ShowVerticalScrollBar);

            settings.ResetAll();
            Assert.Same(EditorOptions.Default, EditorOptions.FromSettings(settings));
        }
        finally
        {
            Directory.Delete(temp.FullName, recursive: true);
        }
    }

    [Fact]
    public void D23_ComputeAutoIndentRespectsNoneBlockAndSmartIndenting()
    {
        var none = EditorOptions.Default with { Indenting = EditorIndentingOption.None };
        Assert.Equal(string.Empty, SqlTextTransforms.ComputeAutoIndent("    BEGIN", none));

        var block = EditorOptions.Default with { Indenting = EditorIndentingOption.Block };
        Assert.Equal("    ", SqlTextTransforms.ComputeAutoIndent("    BEGIN", block));

        var smartTabs = EditorOptions.Default with { Indenting = EditorIndentingOption.Smart, InsertSpaces = false, TabSize = 4, IndentSize = 4 };
        Assert.Equal("  \t", SqlTextTransforms.ComputeAutoIndent("  BEGIN", smartTabs));
        Assert.Equal("  \t", SqlTextTransforms.ComputeAutoIndent("  IF 1 = 1 BEGIN -- start", smartTabs));
        Assert.Equal("  ", SqlTextTransforms.ComputeAutoIndent("  SELECT 1", smartTabs));
        Assert.Equal("  ", SqlTextTransforms.ComputeAutoIndent("  SELECT mybegin", smartTabs));

        var smartSpaces = EditorOptions.Default with { Indenting = EditorIndentingOption.Smart, InsertSpaces = true, IndentSize = 2 };
        Assert.Equal("    ", SqlTextTransforms.ComputeAutoIndent("  begin", smartSpaces));
    }

    [Fact]
    public void D23_QueryTabTitleFormatterRespectsIndividualTabTextFlags()
    {
        static string Localize(string key) => key switch
        {
            "QueryTabDisconnectedNoFile" => "not connected",
            "QueryTabExecutingNoFile" => "Executing...",
            _ => key
        };

        static string Format(string key, object[] args) => key switch
        {
            "QueryTabConnected" => $"{args[0]} - {args[1]}.{args[2]} ({args[3]} ({args[4]}))",
            "QueryTabDisconnected" => $"{args[0]} - not connected",
            "QueryTabExecuting" => $"{args[0]} - Executing...",
            _ => key
        };

        Assert.Equal(
            "SQLQuery1.sql - srv01.Sales (sa (57))",
            QueryTabTitleFormatter.FormatConnected("SQLQuery1.sql", "srv01", "Sales", "sa", 57, EditorTabTextOptions.Default, Format));

        Assert.Equal(
            "SQLQuery1.sql - Sales (sa (57))",
            QueryTabTitleFormatter.FormatConnected("SQLQuery1.sql", "srv01", "Sales", "sa", 57,
                EditorTabTextOptions.Default with { IncludeServerName = false }, Format));

        Assert.Equal(
            "SQLQuery1.sql - srv01",
            QueryTabTitleFormatter.FormatConnected("SQLQuery1.sql", "srv01", "Sales", "sa", 57,
                EditorTabTextOptions.Default with { IncludeDatabaseName = false, IncludeLoginName = false }, Format));

        Assert.Equal(
            "srv01.Sales (sa (57))",
            QueryTabTitleFormatter.FormatConnected("SQLQuery1.sql", "srv01", "Sales", "sa", 57,
                EditorTabTextOptions.Default with { IncludeFileName = false }, Format));

        Assert.Equal(
            "SQLQuery1.sql",
            QueryTabTitleFormatter.FormatConnected("SQLQuery1.sql", "srv01", "Sales", "sa", 57,
                new EditorTabTextOptions { IncludeFileName = false, IncludeServerName = false, IncludeDatabaseName = false, IncludeLoginName = false }, Format));

        Assert.Equal("not connected",
            QueryTabTitleFormatter.FormatDisconnected("SQLQuery1.sql", EditorTabTextOptions.Default with { IncludeFileName = false }, Localize, Format));
        Assert.Equal("Executing...",
            QueryTabTitleFormatter.FormatExecuting("SQLQuery1.sql", EditorTabTextOptions.Default with { IncludeFileName = false }, Localize, Format));
    }

    [Fact]
    public void D23_EditorStatusBarOptionsFormatsElapsedAndEndTimeAndResolvesPaletteColors()
    {
        var elapsed = new TimeSpan(0, 1, 23);
        var completed = new DateTimeOffset(2026, 12, 4, 14, 5, 9, TimeSpan.Zero);

        Assert.Equal("00:01:23", EditorStatusBarOptions.FormatExecutionTime(elapsed, completed, StatusBarExecutionTimeOption.Elapsed));
        Assert.Equal(completed.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
            EditorStatusBarOptions.FormatExecutionTime(elapsed, completed, StatusBarExecutionTimeOption.End));
        Assert.Equal("00:01:23", EditorStatusBarOptions.FormatExecutionTime(elapsed, null, StatusBarExecutionTimeOption.End));

        Assert.Equal("#F0E68C", StatusBarColorPalette.TryResolveHex("Khaki"));
        Assert.Equal("#FFC0CB", StatusBarColorPalette.TryResolveHex("Pink"));
        Assert.Equal("#ADD8E6", StatusBarColorPalette.TryResolveHex("LightBlue"));
        Assert.Equal("#112233", StatusBarColorPalette.TryResolveHex("#112233"));
    }

    [Fact]
    public void QE007_12_ToOneBasedGridPositionMapsNullAndNegativeToZeroAndValidCellsToOneBased()
    {
        Assert.Equal((0, 0), EditorStatusBarOptions.ToOneBasedGridPosition(null));
        Assert.Equal((0, 0), EditorStatusBarOptions.ToOneBasedGridPosition(new GridCell(-1, 0)));
        Assert.Equal((0, 0), EditorStatusBarOptions.ToOneBasedGridPosition(new GridCell(0, -1)));
        Assert.Equal((1, 1), EditorStatusBarOptions.ToOneBasedGridPosition(new GridCell(0, 0)));
        Assert.Equal((3, 2), EditorStatusBarOptions.ToOneBasedGridPosition(new GridCell(2, 1)));
    }

    [Theory]
    [InlineData(true, ConnectionEncryption.Optional, true)]
    [InlineData(true, null, true)]
    [InlineData(false, ConnectionEncryption.Mandatory, false)]
    [InlineData(false, ConnectionEncryption.Optional, false)]
    [InlineData(false, null, false)]
    [InlineData(null, ConnectionEncryption.Mandatory, true)]
    [InlineData(null, ConnectionEncryption.Strict, true)]
    public void QE007_11_IsConnectionEncryptedPrefersSessionFactAndFallsBackToMandatoryOrStrict(
        bool? sessionEncrypted, ConnectionEncryption? requestedEncryption, bool expected)
    {
        Assert.Equal(expected, EditorStatusBarOptions.IsConnectionEncrypted(sessionEncrypted, requestedEncryption));
    }

    [Theory]
    [InlineData(ConnectionEncryption.Optional)]
    [InlineData(null)]
    public void QE007_11_UnknownTransportEncryptionHidesLockWhenClientModeDoesNotGuaranteeEncryption(
        ConnectionEncryption? requestedEncryption)
    {
        Assert.False(EditorStatusBarOptions.IsConnectionEncrypted(sessionEncrypted: null, requestedEncryption));
    }

    [Fact]
    public void D23_TextFileDefaultsAndAutoDetectUtf8WithoutSignatureControlDecodeAndNewFileFormat()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var settings = new SettingsStore(paths, _ => { });

            Assert.Equal(TextFileFormat.Default, TextFileDefaults.GetDefaultFormat(settings));
            Assert.Equal(TextFileEncoding.Windows1252, TextFileDefaults.GetFallbackEncoding(settings));
            Assert.True(TextFileDefaults.GetAutoDetectUtf8WithoutSignature(settings));

            settings.Set(SettingsStore.EditorDefaultFileEncoding, DefaultFileEncodingOption.Utf8);
            settings.Set(SettingsStore.EditorDefaultLineEndings, DefaultLineEndingOption.CrLf);
            settings.Set(SettingsStore.EditorFallbackFileEncoding, FallbackFileEncodingOption.Iso88591);
            settings.Set(SettingsStore.EditorAutoDetectUtf8WithoutSignature, false);

            var format = TextFileDefaults.GetDefaultFormat(settings);
            Assert.Equal(TextFileEncoding.Utf8, format.Encoding);
            Assert.Equal(LineEndingStyle.CrLf, format.LineEnding);
            Assert.Equal(TextFileEncoding.Iso88591, TextFileDefaults.GetFallbackEncoding(settings));
            Assert.False(TextFileDefaults.GetAutoDetectUtf8WithoutSignature(settings));

            // Plain ASCII/UTF-8 bytes without BOM use fallback encoding when auto-detect is disabled.
            var bytes = "SELECT 1;"u8.ToArray();
            var detected = TextFileCodec.Decode(bytes, TextFileEncoding.Iso88591, LineEndingStyle.CrLf, autoDetectUtf8WithoutSignature: true);
            Assert.Equal(TextFileEncoding.Utf8, detected.Format.Encoding);

            var skipped = TextFileCodec.Decode(bytes, TextFileEncoding.Iso88591, LineEndingStyle.CrLf, autoDetectUtf8WithoutSignature: false);
            Assert.Equal(TextFileEncoding.Iso88591, skipped.Format.Encoding);
            Assert.Equal(LineEndingStyle.CrLf, skipped.Format.LineEnding);
        }
        finally
        {
            Directory.Delete(temp.FullName, recursive: true);
        }
    }
}
