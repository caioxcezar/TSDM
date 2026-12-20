using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class ImportExportSourceTests
{
    [Fact]
    public void P2010_4_QuerySourceStreamsTheQueryExactlyAsWritten()
    {
        const string query = "SELECT Name, Total\nFROM Sales.Customer\nWHERE Total > 10 -- big ones\nORDER BY Name";
        var source = ImportExportSource.FromQuery(query);

        Assert.True(source.IsQuery);
        Assert.Equal(query, source.SelectStatement);
        Assert.Equal("[Query]", source.DisplayName);
        Assert.Throws<ArgumentException>(() => ImportExportSource.FromQuery("  "));
    }

    [Fact]
    public void P2010_TableSourceSelectsEveryColumnWithQuotedNames()
    {
        var source = ImportExportSource.FromTable(new ImportExportTable("Sales", "Order]Lines"));

        Assert.False(source.IsQuery);
        Assert.Equal("[Sales].[Order]]Lines]", source.DisplayName);
        Assert.Equal("SELECT * FROM [Sales].[Order]]Lines];", source.SelectStatement);
    }

    [Fact]
    public void P2010_DefaultDestinationReusesAnExistingTableOrNamesANewOne()
    {
        ImportExportTable[] destination = [new("dbo", "orders"), new("Sales", "vCustomer", IsView: true), new("dbo", "Query")];

        Assert.Equal("[dbo].[orders]",
            ImportExportSourceSelection.DefaultDestination(ImportExportSource.FromTable(new("dbo", "Orders")), destination));
        Assert.Equal("[Sales].[vCustomer]",
            ImportExportSourceSelection.DefaultDestination(ImportExportSource.FromTable(new("Sales", "vCustomer", true)), destination));
        Assert.Equal("[dbo].[Query]",
            ImportExportSourceSelection.DefaultDestination(ImportExportSource.FromQuery("SELECT 1 AS One"), destination));
        Assert.Equal("[dbo].[customers]",
            ImportExportSourceSelection.DefaultDestinationForFile("/home/me/data/customers.csv", destination));
        Assert.Equal("[dbo].[orders]", ImportExportSourceSelection.DefaultDestinationForFile("Orders.txt", destination));
    }

    [Fact]
    public void P2010_SelectSourceTablesNeedsACheckedRowWithATwoPartDestination_AQueryHasOne()
    {
        Assert.False(ImportExportSourceSelection.IsValid([new("[dbo].[A]", "[dbo].[A]", false)], query: false));
        Assert.True(ImportExportSourceSelection.IsValid(
            [new("[dbo].[A]", "[dbo].[A]", true), new("[dbo].[B]", "", false)], query: false));
        Assert.False(ImportExportSourceSelection.IsValid([new("[dbo].[A]", "A", true)], query: false));
        Assert.False(ImportExportSourceSelection.IsValid([new("[dbo].[A]", "[dbo].[A", true)], query: false));
        Assert.True(ImportExportSourceSelection.IsValid([new("[Query]", "dbo.Result", true)], query: true));
        Assert.False(ImportExportSourceSelection.IsValid(
            [new("[Query]", "[dbo].[A]", true), new("[Query]", "[dbo].[B]", true)], query: true));
    }

    [Theory]
    [InlineData("[dbo].[Orders]", "dbo", "Orders")]
    [InlineData("dbo.Orders", "dbo", "Orders")]
    [InlineData(" [Sales] . [Order]]Lines] ", "Sales", "Order]Lines")]
    [InlineData("[my.schema].[a.b]", "my.schema", "a.b")]
    [InlineData("Orders", null, null)]
    [InlineData("[dbo].", null, null)]
    [InlineData("a.b.c", null, null)]
    [InlineData("[dbo]x.[t]", null, null)]
    public void P2010_TwoPartDestinationNamesParse(string text, string? schema, string? name)
    {
        var table = ImportExportSourceSelection.TryParseTwoPart(text);
        Assert.Equal(schema, table?.Schema);
        Assert.Equal(name, table?.Name);
    }

    [Fact]
    public void P2010_ParseResultDistinguishesErrorsFromStatementsWithoutRows()
    {
        Assert.True(new ImportExportParseResult([new("Id", "int")]).Succeeded);
        Assert.False(ImportExportParseResult.Failed("Incorrect syntax near 'FROM'.").Succeeded);
        Assert.False(ImportExportParseResult.Failed("Incorrect syntax near 'FROM'.").HasNoResultSet);
        Assert.True(ImportExportParseResult.NoResultSet.HasNoResultSet);
        Assert.False(ImportExportParseResult.NoResultSet.Succeeded);
    }

    [Fact]
    public void P2010_PagesForAQueryCopyIncludeProvideASourceQuery()
    {
        Assert.Equal(
            [
                ImportExportPage.ChooseDataSource, ImportExportPage.ChooseDestination,
                ImportExportPage.SpecifyTableCopyOrQuery, ImportExportPage.ProvideSourceQuery,
                ImportExportPage.ConfigureFlatFileDestination, ImportExportPage.SaveAndRunPackage,
                ImportExportPage.CompleteWizard
            ],
            ImportExportWizard.Pages(false, ImportExportProvider.SqlServer, ImportExportProvider.FlatFile,
                ImportExportTransfer.Query));
    }

    [Fact]
    public void WizardNavigation_SkipsPagesThatAreNotIncluded()
    {
        var query = false;
        var queryValid = false;
        var navigation = new WizardNavigation([() => true, () => true, () => queryValid, () => true],
            included: [null, null, () => query, null]);

        navigation.Next();
        navigation.Next();
        Assert.Equal(3, navigation.Current);
        Assert.True(navigation.IsLastSetupStep);
        Assert.Equal(1, navigation.PreviousStep);
        // An excluded page is neither listed, visited nor validated.
        Assert.False(navigation.IsIncluded(2));
        Assert.False(navigation.CanVisit(2));
        Assert.True(navigation.CanFinish);

        query = true;
        Assert.True(navigation.IsIncluded(2));
        Assert.Equal(2, navigation.PreviousStep);
        Assert.False(navigation.CanFinish);
        navigation.Visit(navigation.PreviousStep);
        Assert.Equal(2, navigation.Current);
        Assert.False(navigation.CanNext);
        queryValid = true;
        navigation.Next();
        Assert.Equal(3, navigation.Current);
        Assert.True(navigation.CanFinish);
    }

    [Fact]
    public void WizardNavigation_RejectsAnInclusionListOfTheWrongLength() =>
        Assert.Throws<ArgumentException>(() => new WizardNavigation([() => true, () => true], included: [() => true]));
}
