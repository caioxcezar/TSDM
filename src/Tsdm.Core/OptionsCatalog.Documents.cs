using static Tsdm.Core.OptionsSettingDescriptor;

namespace Tsdm.Core;

public static partial class OptionsCatalog
{
    public const string EnvironmentDocumentsId = "environment.documents";

    /// <summary>DLG-010 §5 Environment ▸ Documents, in the captured order (QE-001 §7).</summary>
    private static OptionsCategory BuildDocumentsCategory() =>
        new(
            EnvironmentDocumentsId,
            "OptionsPageDocuments",
            settings:
            [
                Boolean(
                    SettingsStore.DocumentsDetectExternalChanges,
                    "OptionsSettingDetectExternalChanges"),
                Boolean(
                    SettingsStore.DocumentsAutoReloadUnmodified,
                    "OptionsSettingAutoReloadUnmodified",
                    isIndented: true,
                    isEnabled: store => store.Get(SettingsStore.DocumentsDetectExternalChanges)),
                Boolean(
                    SettingsStore.DocumentsAllowEditingReadOnly,
                    "OptionsSettingAllowEditingReadOnly"),
                Boolean(
                    SettingsStore.DocumentsOpenUsingActiveDirectory,
                    "OptionsSettingOpenUsingActiveDirectory"),
                Boolean(
                    SettingsStore.DocumentsCheckLineEndings,
                    "OptionsSettingCheckLineEndings"),
                Boolean(
                    SettingsStore.DocumentsSaveAsUnicodeWhenNeeded,
                    "OptionsSettingSaveAsUnicodeWhenNeeded"),
                Boolean(
                    SettingsStore.DocumentsSaveWithSpecificEncoding,
                    "OptionsSettingSaveWithSpecificEncoding"),
                StringChoice(
                    SettingsStore.DocumentsSaveEncoding,
                    "OptionsSettingSaveEncoding",
                    TextEncodingCatalog.GetAvailableOptions()
                        .Select(option => new OptionsChoiceOption(TextEncodingCatalog.ToSettingValue(option.Encoding), null)
                        {
                            DisplayValue = option.DisplayName
                        })
                        .ToArray(),
                    isIndented: true,
                    isEnabled: store => store.Get(SettingsStore.DocumentsSaveWithSpecificEncoding))
            ]);
}
