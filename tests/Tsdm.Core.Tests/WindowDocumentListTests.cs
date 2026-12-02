using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class WindowDocumentListTests
{
    [Fact]
    public void SH002_ElideMiddle_ReturnsShortTitlesUnchanged()
    {
        Assert.Equal("SQLQuery1.sql", WindowDocumentList.ElideMiddle("SQLQuery1.sql"));
        Assert.Equal(string.Empty, WindowDocumentList.ElideMiddle(string.Empty));
        Assert.Equal(string.Empty, WindowDocumentList.ElideMiddle(null));
    }

    [Fact]
    public void SH002_ElideMiddle_ElidesLongTitleInMiddleWithEllipsis()
    {
        const string title = @"SQLQuery1.sql - DESKTOP-9OIGKR1.master (DESKTOP-9OIGKR1\VMUser (56))";
        var elided = WindowDocumentList.ElideMiddle(title, 60);

        Assert.Equal(60, elided.Length);
        Assert.Contains("...", elided, StringComparison.Ordinal);
        Assert.StartsWith("SQLQuery1.sql - DESKTOP-9OIG", elided, StringComparison.Ordinal);
        Assert.EndsWith(@"DESKTOP-9OIGKR1\VMUser (56))", elided, StringComparison.Ordinal);
    }

    [Fact]
    public void SH002_FormatMenuHeader_AddsSingleDigitMnemonicAndEscapesUnderscores()
    {
        Assert.Equal("_1 my__query__1.sql", WindowDocumentList.FormatMenuHeader(1, "my_query_1.sql"));
        Assert.Equal("_9 report.sql", WindowDocumentList.FormatMenuHeader(9, "report.sql"));
        Assert.Equal("10 tenth__file.sql", WindowDocumentList.FormatMenuHeader(10, "tenth_file.sql"));
    }

    [Fact]
    public void SH002_SelectMenuItems_RespectsMaxCountAndClampsBounds()
    {
        var items = Enumerable.Range(1, 30).Select(i => $"Doc{i}.sql").ToArray();

        Assert.Equal(10, WindowDocumentList.SelectMenuItems(items, 10).Count);
        Assert.Equal(["Doc1.sql", "Doc2.sql", "Doc3.sql"], WindowDocumentList.SelectMenuItems(items, 3));
        Assert.Single(WindowDocumentList.SelectMenuItems(items, 0));
        Assert.Equal(24, WindowDocumentList.SelectMenuItems(items, 100).Count);
    }

    [Fact]
    public void SH002_SortDialogItems_SortsByNameAndPathAscendingAndDescending()
    {
        WindowDocumentItem[] items =
        [
            new("1", "b.sql", "/z/b.sql", false, false, true, 0),
            new("2", "a.sql", "/m/a.sql", true, true, true, 1),
            new("3", "c.sql", "/a/c.sql", false, false, true, 2)
        ];

        Assert.Equal(["a.sql", "b.sql", "c.sql"],
            WindowDocumentList.SortDialogItems(items, WindowDocumentSortColumn.Name, descending: false).Select(i => i.Name));
        Assert.Equal(["c.sql", "b.sql", "a.sql"],
            WindowDocumentList.SortDialogItems(items, WindowDocumentSortColumn.Name, descending: true).Select(i => i.Name));
        Assert.Equal(["/a/c.sql", "/m/a.sql", "/z/b.sql"],
            WindowDocumentList.SortDialogItems(items, WindowDocumentSortColumn.Path, descending: false).Select(i => i.Path));
        Assert.Equal(["/z/b.sql", "/m/a.sql", "/a/c.sql"],
            WindowDocumentList.SortDialogItems(items, WindowDocumentSortColumn.Path, descending: true).Select(i => i.Path));
    }

    [Fact]
    public void SH002_ComputeButtonState_EnablesActivateForSingleSaveForSavableCloseForAny()
    {
        var savable = new WindowDocumentItem("1", "SQLQuery1.sql", "", true, true, CanSave: true, 0);
        var nonSavable = new WindowDocumentItem("2", "Options", "", false, false, CanSave: false, 1);

        var none = WindowDocumentList.ComputeButtonState([]);
        Assert.False(none.CanActivate);
        Assert.False(none.CanSave);
        Assert.False(none.CanClose);

        var singleSavable = WindowDocumentList.ComputeButtonState([savable]);
        Assert.True(singleSavable.CanActivate);
        Assert.True(singleSavable.CanSave);
        Assert.True(singleSavable.CanClose);

        var singleNonSavable = WindowDocumentList.ComputeButtonState([nonSavable]);
        Assert.True(singleNonSavable.CanActivate);
        Assert.False(singleNonSavable.CanSave);
        Assert.True(singleNonSavable.CanClose);

        var multiMixed = WindowDocumentList.ComputeButtonState([savable, nonSavable]);
        Assert.False(multiMixed.CanActivate);
        Assert.True(multiMixed.CanSave);
        Assert.True(multiMixed.CanClose);
    }
}
