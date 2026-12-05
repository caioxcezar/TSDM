using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class FileFormatCommandsTests
{
    private static readonly string[] All =
    [
        FileFormatCommands.CrLf, FileFormatCommands.Lf, FileFormatCommands.Tabs, FileFormatCommands.Spaces,
        FileFormatCommands.Utf8Bom, FileFormatCommands.Utf8, FileFormatCommands.Utf16Le,
        FileFormatCommands.Utf16Be, FileFormatCommands.Windows1252
    ];

    [Fact]
    public void SH002_AdvancedFormatMenus_MarkExactlyTheDocumentsChoices()
    {
        var format = new TextFileFormat(TextFileEncoding.Windows1252, LineEndingStyle.CrLf);
        Assert.Equal(
            [FileFormatCommands.CrLf, FileFormatCommands.Spaces, FileFormatCommands.Windows1252],
            All.Where(command => FileFormatCommands.IsChecked(command, format, usesSpaces: true)));

        Assert.Equal(
            [FileFormatCommands.Lf, FileFormatCommands.Tabs, FileFormatCommands.Utf8Bom],
            All.Where(command => FileFormatCommands.IsChecked(command, TextFileFormat.Default, usesSpaces: false)));
    }

    [Fact]
    public void SH002_AdvancedFormatMenus_LeaveLineEndingsUncheckedWhileMixedOrCr()
    {
        var mixed = new TextFileFormat(TextFileEncoding.Utf8, LineEndingStyle.CrLf, HasMixedLineEndings: true);
        Assert.False(FileFormatCommands.IsChecked(FileFormatCommands.CrLf, mixed, usesSpaces: false));
        Assert.False(FileFormatCommands.IsChecked(FileFormatCommands.Lf, mixed, usesSpaces: false));
        Assert.True(FileFormatCommands.IsChecked(FileFormatCommands.Utf8, mixed, usesSpaces: false));

        var cr = new TextFileFormat(new TextFileEncoding(1200, false), LineEndingStyle.Cr);
        Assert.Equal(
            [FileFormatCommands.Tabs, FileFormatCommands.Utf16Le],
            All.Where(command => FileFormatCommands.IsChecked(command, cr, usesSpaces: false)));
    }

    [Fact]
    public void SH002_AdvancedFormatMenus_RecognizeOnlyTheirCommands()
    {
        Assert.All(All, command => Assert.True(FileFormatCommands.IsFormatCommand(command)));
        Assert.False(FileFormatCommands.IsFormatCommand("IncreaseIndent"));
    }
}
