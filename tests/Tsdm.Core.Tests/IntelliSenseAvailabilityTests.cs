using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class IntelliSenseAvailabilityTests
{
    [Theory]
    [InlineData(IntelliSenseMaximumScriptSize.Size100KB, 100L * 1024)]
    [InlineData(IntelliSenseMaximumScriptSize.Size500KB, 500L * 1024)]
    [InlineData(IntelliSenseMaximumScriptSize.Size1MB, 1024L * 1024)]
    [InlineData(IntelliSenseMaximumScriptSize.Size2MB, 2L * 1024 * 1024)]
    [InlineData(IntelliSenseMaximumScriptSize.Size5MB, 5L * 1024 * 1024)]
    public void QE004_MaximumScriptSizeChoicesMapToBytes(IntelliSenseMaximumScriptSize size, long bytes) =>
        Assert.Equal(bytes, IntelliSenseAvailability.GetLimitBytes(size));

    [Fact]
    public void QE004_UnlimitedHasNoLimit()
    {
        Assert.Null(IntelliSenseAvailability.GetLimitBytes(IntelliSenseMaximumScriptSize.Unlimited));
        Assert.True(IntelliSenseAvailability.IsWithinMaximumScriptSize(
            new string('x', 6 * 1024 * 1024), IntelliSenseMaximumScriptSize.Unlimited));
    }

    [Fact]
    public void QE004_DefaultMaximumScriptSizeIs1MB() =>
        Assert.Equal(IntelliSenseMaximumScriptSize.Size1MB, SettingsStore.IntelliSenseMaxScriptSize.DefaultValue);

    [Fact]
    public void QE004_SizeIsMeasuredInUtf8BytesAtTheBoundary()
    {
        const int limit = 100 * 1024;
        Assert.True(IntelliSenseAvailability.IsWithinMaximumScriptSize(new string('x', limit), IntelliSenseMaximumScriptSize.Size100KB));
        Assert.False(IntelliSenseAvailability.IsWithinMaximumScriptSize(new string('x', limit + 1), IntelliSenseMaximumScriptSize.Size100KB));
        // 'é' is two UTF-8 bytes, so half the characters already reach the limit.
        Assert.True(IntelliSenseAvailability.IsWithinMaximumScriptSize(new string('é', limit / 2), IntelliSenseMaximumScriptSize.Size100KB));
        Assert.False(IntelliSenseAvailability.IsWithinMaximumScriptSize(new string('é', limit / 2 + 1), IntelliSenseMaximumScriptSize.Size100KB));
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public void QE004_ActiveOnlyWhenEnabledConnectedAndNotSqlCmd(bool enabled, bool connected, bool sqlCmd, bool expected) =>
        Assert.Equal(expected, IntelliSenseAvailability.IsActive(enabled, connected, sqlCmd, "SELECT 1", IntelliSenseMaximumScriptSize.Size1MB));

    [Fact]
    public void QE004_10_InactiveAboveMaximumScriptSize() =>
        Assert.False(IntelliSenseAvailability.IsActive(true, true, false,
            new string('x', 100 * 1024 + 1), IntelliSenseMaximumScriptSize.Size100KB));

    [Fact]
    public void QE004_IntelliSenseOptionsPageListsEnableAndMaximumScriptSize()
    {
        var page = OptionsCatalog.FindCategory(OptionsCatalog.BuildDefault(), OptionsCatalog.TextEditorTransactSqlIntelliSenseId);
        Assert.NotNull(page);
        Assert.Equal(
            [
                SettingsStore.IntelliSenseEnabled.Key,
                SettingsStore.IntelliSenseUnderlineErrors.Key,
                SettingsStore.IntelliSenseOutlineStatements.Key,
                SettingsStore.IntelliSenseMaxScriptSize.Key,
                SettingsStore.IntelliSenseBuiltInFunctionCasing.Key
            ],
            page.Settings.Select(s => s.Key).ToArray());
        var size = page.Settings.Single(s => s.Key == SettingsStore.IntelliSenseMaxScriptSize.Key);
        Assert.True(size.IsIndented);
        Assert.Equal(
            ["Size100KB", "Size500KB", "Size1MB", "Size2MB", "Size5MB", "Unlimited"],
            size.Choices.Select(c => c.Value).ToArray());
    }

    [Fact]
    public void QE004_RefreshLocalCacheIsBoundToCtrlShiftR() =>
        Assert.Contains(DefaultKeyBindings.Entries, b =>
            b.Command == "RefreshCache" && b.Chord == KeyChord.Parse("Ctrl+Shift+R") && b.Scope == KeyBindingScopes.QueryEditor);
}
