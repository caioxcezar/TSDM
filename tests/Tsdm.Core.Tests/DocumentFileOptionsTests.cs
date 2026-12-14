using Xunit;

namespace Tsdm.Core.Tests;

public sealed class DocumentFileOptionsTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("tsdm-d44-");

    public void Dispose() => _home.Delete(recursive: true);

    private SettingsStore CreateStore()
    {
        var store = new SettingsStore(AppPaths.Resolve(_home.FullName, _ => null), _ => { });
        store.Reload();
        return store;
    }

    [Fact]
    public void DLG010_DocumentsPage_ListsCapturedRowsInOrderWithDocumentedDefaults()
    {
        var store = CreateStore();
        var page = OptionsCatalog.FindCategory(OptionsCatalog.BuildDefault(), OptionsCatalog.EnvironmentDocumentsId)!;

        Assert.Equal("OptionsPageDocuments", page.TitleKey);
        Assert.Equal(
            [
                "OptionsSettingDetectExternalChanges",
                "OptionsSettingAutoReloadUnmodified",
                "OptionsSettingAllowEditingReadOnly",
                "OptionsSettingOpenUsingActiveDirectory",
                "OptionsSettingCheckLineEndings",
                "OptionsSettingSaveAsUnicodeWhenNeeded",
                "OptionsSettingSaveWithSpecificEncoding",
                "OptionsSettingSaveEncoding"
            ],
            page.Settings.Select(setting => setting.LabelKey).ToArray());
        Assert.Equal(
            [true, true, true, true, true, false, false, "1252"],
            page.Settings.Select(setting => setting.ReadValue(store)).ToArray());
        Assert.Equal(
            [false, true, false, false, false, false, false, true],
            page.Settings.Select(setting => setting.IsIndented).ToArray());

        var saveEncoding = page.Settings[^1];
        Assert.Equal(OptionsEditorKind.Choice, saveEncoding.Kind);
        Assert.Contains(saveEncoding.Choices, choice =>
            choice.Value == "1252" && choice.DisplayValue == "Western European (Windows) - Codepage 1252");
        Assert.Contains(saveEncoding.Choices, choice => choice.Value == "65001-bom");
    }

    [Fact]
    public void DLG010_DocumentsPage_SubOptionsAreEnabledOnlyWhenTheirParentIsOn()
    {
        var store = CreateStore();
        var page = OptionsCatalog.FindCategory(OptionsCatalog.BuildDefault(), OptionsCatalog.EnvironmentDocumentsId)!;
        var reload = page.Settings[1];
        var saveEncoding = page.Settings[^1];

        Assert.True(reload.IsEnabled(store));
        Assert.False(saveEncoding.IsEnabled(store));

        store.Set(SettingsStore.DocumentsDetectExternalChanges, false);
        store.Set(SettingsStore.DocumentsSaveWithSpecificEncoding, true);

        Assert.False(reload.IsEnabled(store));
        Assert.True(saveEncoding.IsEnabled(store));
        Assert.Null(saveEncoding.WriteValue(store, "65001"));
        Assert.Equal(TextFileEncoding.Utf8, DocumentFileOptions.FromSettings(store).SaveEncoding);
        Assert.Equal("OptionsInvalidChoice", saveEncoding.WriteValue(store, "not-an-encoding"));
    }

    [Fact]
    public void DLG010_DocumentsSettings_PersistAcrossRestart()
    {
        var store = CreateStore();
        store.Set(SettingsStore.DocumentsCheckLineEndings, false);
        store.Set(SettingsStore.DocumentsSaveWithSpecificEncoding, true);
        store.Set(SettingsStore.DocumentsSaveEncoding, "1200");

        var restarted = CreateStore();
        var options = DocumentFileOptions.FromSettings(restarted);

        Assert.False(options.CheckLineEndingsOnLoad);
        Assert.Equal(TextFileEncoding.Utf16Le, options.SaveEncoding);
    }

    [Fact]
    public void DLG010_Defaults_MatchTheDocumentsTable()
    {
        var options = DocumentFileOptions.Defaults;

        Assert.True(options.DetectExternalChanges);
        Assert.True(options.AutoReloadUnmodified);
        Assert.True(options.AllowEditingReadOnly);
        Assert.True(options.OpenUsingActiveDocumentDirectory);
        Assert.True(options.CheckLineEndingsOnLoad);
        Assert.False(options.SaveAsUnicodeWhenNeeded);
        Assert.Null(options.SaveEncoding);
    }

    [Theory]
    [InlineData(true, true, false, ExternalChangeHandling.Reload)]
    [InlineData(true, true, true, ExternalChangeHandling.Prompt)]
    [InlineData(true, false, false, ExternalChangeHandling.Prompt)]
    [InlineData(false, true, false, ExternalChangeHandling.Ignore)]
    [InlineData(false, false, true, ExternalChangeHandling.Ignore)]
    public void QE001_ExternalChange_FollowsDetectAndReloadSettings(
        bool detect, bool autoReload, bool unsaved, ExternalChangeHandling expected)
    {
        var options = DocumentFileOptions.Defaults with { DetectExternalChanges = detect, AutoReloadUnmodified = autoReload };
        Assert.Equal(expected, options.GetExternalChangeHandling(unsaved));
    }

    [Fact]
    public void QE001_OpenFile_StartsInActiveDocumentFolderWhenEnabled()
    {
        var options = DocumentFileOptions.Defaults;

        Assert.Equal("/work/sql", options.ResolveOpenDirectory("/work/sql/a.sql", "/last"));
        Assert.Equal("/last", options.ResolveOpenDirectory(null, "/last"));
        Assert.Equal("/last", (options with { OpenUsingActiveDocumentDirectory = false })
            .ResolveOpenDirectory("/work/sql/a.sql", "/last"));
    }

    [Fact]
    public void QE001_LineEndingCheck_PromptsOnlyForMixedEndingsWhenEnabled()
    {
        var mixed = new TextFileFormat(TextFileEncoding.Utf8, LineEndingStyle.CrLf, HasMixedLineEndings: true);
        var consistent = new TextFileFormat(TextFileEncoding.Utf8, LineEndingStyle.CrLf);

        Assert.True(DocumentFileOptions.Defaults.ShouldPromptForLineEndings(mixed));
        Assert.False(DocumentFileOptions.Defaults.ShouldPromptForLineEndings(consistent));
        Assert.False((DocumentFileOptions.Defaults with { CheckLineEndingsOnLoad = false }).ShouldPromptForLineEndings(mixed));
    }

    [Fact]
    public void QE001_NormalizeLineEndings_ConvertsOnlyCrLfCrAndLf()
    {
        Assert.Equal("a\r\nb\r\nc\r\nd\fe", TextFileCodec.NormalizeLineEndings("a\rb\nc\r\nd\fe", LineEndingStyle.CrLf));
        Assert.Equal("a\nb\nc\n", TextFileCodec.NormalizeLineEndings("a\r\nb\rc\n", LineEndingStyle.Lf));
        Assert.Equal("a\rb\r", TextFileCodec.NormalizeLineEndings("a\nb\r\n", LineEndingStyle.Cr));
    }

    [Fact]
    public void QE001_SaveFormat_UsesSpecificEncodingWhenSet()
    {
        var current = new TextFileFormat(TextFileEncoding.Utf8Bom, LineEndingStyle.CrLf);
        var options = DocumentFileOptions.Defaults with { SaveEncoding = TextFileEncoding.Utf16Le };

        var decision = options.ResolveSaveFormat(current, "SELECT 1;");

        Assert.False(decision.RequiresUnicodeConfirmation);
        Assert.Equal(new TextFileFormat(TextFileEncoding.Utf16Le, LineEndingStyle.CrLf), decision.Format);
        Assert.Equal(current, DocumentFileOptions.Defaults.ResolveSaveFormat(current, "SELECT 1;").Format);
    }

    [Fact]
    public void QE001_SaveFormat_UnencodableTextNeedsConfirmationOrSwitchesToUnicode()
    {
        var current = new TextFileFormat(TextFileEncoding.Windows1252, LineEndingStyle.Lf);
        const string text = "SELECT N'日本';";

        var ask = DocumentFileOptions.Defaults.ResolveSaveFormat(current, text);
        Assert.True(ask.RequiresUnicodeConfirmation);
        Assert.Equal(current, ask.Format);
        Assert.Equal(new TextFileFormat(TextFileEncoding.Utf8Bom, LineEndingStyle.Lf), ask.UnicodeFormat);

        var automatic = (DocumentFileOptions.Defaults with { SaveAsUnicodeWhenNeeded = true }).ResolveSaveFormat(current, text);
        Assert.False(automatic.RequiresUnicodeConfirmation);
        Assert.Equal(TextFileEncoding.Utf8Bom, automatic.Format.Encoding);

        Assert.False(DocumentFileOptions.Defaults.ResolveSaveFormat(current, "SELECT 'café';").RequiresUnicodeConfirmation);
    }

    [Fact]
    public void QE001_SaveEncodingSettingValue_RoundTripsEveryOfferedEncoding()
    {
        foreach (var option in TextEncodingCatalog.GetAvailableOptions())
            Assert.Equal(option.Encoding, TextEncodingCatalog.FromSettingValue(TextEncodingCatalog.ToSettingValue(option.Encoding)));
        Assert.Equal("65001-bom", TextEncodingCatalog.ToSettingValue(TextFileEncoding.Utf8Bom));
        Assert.Equal("65001", TextEncodingCatalog.ToSettingValue(TextFileEncoding.Utf8));
        Assert.Null(TextEncodingCatalog.FromSettingValue("bogus"));
    }

    [Fact]
    public void QE001_ReadOnlyFile_IsDetectedAndCanBeMadeWritable()
    {
        if (OperatingSystem.IsWindows())
            return;
        var path = Path.Combine(_home.FullName, "locked.sql");
        File.WriteAllText(path, "SELECT 1;");
        File.SetUnixFileMode(path, UnixFileMode.UserRead);

        Assert.True(DocumentFileOptions.IsReadOnlyFile(path));
        Assert.True(DocumentFileOptions.Defaults.AllowEditingReadOnly);
        Assert.False(DocumentFileOptions.Defaults.ShouldOpenReadOnly(path));
        Assert.True((DocumentFileOptions.Defaults with { AllowEditingReadOnly = false }).ShouldOpenReadOnly(path));

        DocumentFileOptions.MakeWritable(path);

        Assert.False(DocumentFileOptions.IsReadOnlyFile(path));
        Assert.False(DocumentFileOptions.IsReadOnlyFile(Path.Combine(_home.FullName, "missing.sql")));
        Assert.False(DocumentFileOptions.IsReadOnlyFile(_home.FullName));
    }
}
