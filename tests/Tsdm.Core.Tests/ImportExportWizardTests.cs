using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class ImportExportWizardTests
{
    [Fact]
    public void P2010_1_ExportPreselectsDatabaseAsSourceAndImportAsDestination()
    {
        var profile = new ConnectionProfile("srv01,1433", "sa") { Authentication = ConnectionAuthentication.SqlLogin };
        var export = new ImportExportOrigin(ImportExportDirection.Export, profile, "srv01,1433", "Sales");
        Assert.Equal(ImportExportProvider.SqlServer, export.DefaultSource);
        Assert.Equal(ImportExportProvider.FlatFile, export.DefaultDestination);
        Assert.Equal(new ImportExportServerOptions("srv01,1433", ConnectionAuthentication.SqlLogin, "sa", "Sales"),
            export.ServerOptions);

        var import = export with { Direction = ImportExportDirection.Import };
        Assert.Equal(ImportExportProvider.FlatFile, import.DefaultSource);
        Assert.Equal(ImportExportProvider.SqlServer, import.DefaultDestination);
    }

    [Fact]
    public void P2010_4_PagesFollowDocumentedOrderAndShownWhenRules()
    {
        Assert.Equal(
            [
                ImportExportPage.Welcome, ImportExportPage.ChooseDataSource, ImportExportPage.ChooseDestination,
                ImportExportPage.SpecifyTableCopyOrQuery, ImportExportPage.ConfigureFlatFileDestination,
                ImportExportPage.SaveAndRunPackage, ImportExportPage.CompleteWizard
            ],
            ImportExportWizard.Pages(true, ImportExportProvider.SqlServer, ImportExportProvider.FlatFile));
        Assert.Equal(
            [
                ImportExportPage.ChooseDataSource, ImportExportPage.ChooseDestination,
                ImportExportPage.SpecifyTableCopyOrQuery, ImportExportPage.ProvideSourceQuery,
                ImportExportPage.SelectSourceTables, ImportExportPage.ReviewDataTypeMapping,
                ImportExportPage.SaveAndRunPackage, ImportExportPage.CompleteWizard
            ],
            ImportExportWizard.Pages(false, ImportExportProvider.SqlServer, ImportExportProvider.SqlServer,
                ImportExportTransfer.Query, mappingMayFail: true));
        // A flat-file source has no table-copy-or-query choice; a query choice is ignored.
        Assert.Equal(
            [
                ImportExportPage.Welcome, ImportExportPage.ChooseDataSource, ImportExportPage.ChooseDestination,
                ImportExportPage.SelectSourceTables, ImportExportPage.SaveAndRunPackage, ImportExportPage.CompleteWizard
            ],
            ImportExportWizard.Pages(true, ImportExportProvider.FlatFile, ImportExportProvider.SqlServer,
                ImportExportTransfer.Query));
    }

    [Theory]
    [InlineData(ImportExportProvider.FlatFile, ImportExportProvider.SqlServer, true)]
    [InlineData(ImportExportProvider.SqlServer, ImportExportProvider.FlatFile, true)]
    [InlineData(ImportExportProvider.SqlServer, ImportExportProvider.SqlServer, true)]
    [InlineData(ImportExportProvider.FlatFile, ImportExportProvider.FlatFile, false)]
    public void P2010_4_FileToFileIsNotOffered(ImportExportProvider source, ImportExportProvider destination, bool supported) =>
        Assert.Equal(supported, ImportExportWizard.IsSupportedPair(source, destination));

    [Fact]
    public void P2010_7_2_DataSourceNeedsExistingReadableFile_DestinationNeedsFileInExistingFolder()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-import-export-");
        try
        {
            var file = Path.Combine(directory.FullName, "customers.csv");
            File.WriteAllText(file, "Id\n1\n");
            Assert.True(ImportExportWizard.IsReadableFile(file));
            Assert.False(ImportExportWizard.IsReadableFile(Path.Combine(directory.FullName, "missing.csv")));
            Assert.False(ImportExportWizard.IsReadableFile(directory.FullName));
            Assert.False(ImportExportWizard.IsReadableFile(" "));

            Assert.True(ImportExportWizard.IsWritableFileName(Path.Combine(directory.FullName, "out.csv")));
            Assert.True(ImportExportWizard.IsWritableFileName(file));
            Assert.False(ImportExportWizard.IsWritableFileName(directory.FullName));
            Assert.False(ImportExportWizard.IsWritableFileName(Path.Combine(directory.FullName, "missing", "out.csv")));
            Assert.False(ImportExportWizard.IsWritableFileName(""));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void P2010_4_SqlServerOptionsNeedServerAndLoginBeforeListingDatabases()
    {
        Assert.False(ImportExportWizard.HasLoginInfo(new("", ConnectionAuthentication.Kerberos, "")));
        Assert.True(ImportExportWizard.HasLoginInfo(new("srv01", ConnectionAuthentication.Kerberos, "")));
        Assert.False(ImportExportWizard.HasLoginInfo(new("srv01", ConnectionAuthentication.SqlLogin, " ")));
        Assert.True(ImportExportWizard.HasLoginInfo(new("srv01", ConnectionAuthentication.SqlLogin, "sa")));
        Assert.True(ImportExportWizard.UsesPassword(ConnectionAuthentication.SqlLogin));
        Assert.False(ImportExportWizard.UsesPassword(ConnectionAuthentication.Kerberos));
        Assert.False(ImportExportWizard.UsesLogin(ConnectionAuthentication.EntraDefault));

        var profile = new ConnectionProfile("SRV01", "sa") { Authentication = ConnectionAuthentication.SqlLogin };
        Assert.True(new ImportExportServerOptions(" srv01", ConnectionAuthentication.SqlLogin, "SA", "x").MatchesProfile(profile));
        Assert.False(new ImportExportServerOptions("srv02", ConnectionAuthentication.SqlLogin, "sa").MatchesProfile(profile));
        Assert.False(new ImportExportServerOptions("srv01", ConnectionAuthentication.EntraMfa, "sa").MatchesProfile(profile));
    }
}
