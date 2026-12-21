using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class DatabasePropertiesModelTests
{
    private static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DatabasePropertiesCategoryBackup"] = "Backup",
        ["DatabasePropertiesCategoryDatabase"] = "Database",
        ["DatabasePropertiesCategoryMaintenance"] = "Maintenance",
        ["DatabasePropertiesBackupNone"] = "None",
        ["TaskDetailUnavailable"] = "Unavailable",
        ["DatabasePropertiesGeneralLastBackup"] = "Last Database Backup",
        ["DatabasePropertiesGeneralLastBackupDescription"] = "Last full backup",
        ["DatabasePropertiesGeneralLastLogBackup"] = "Last Database Log Backup",
        ["DatabasePropertiesGeneralLastLogBackupDescription"] = "Last log backup",
        ["DatabasePropertiesGeneralName"] = "Name",
        ["DatabasePropertiesGeneralNameDescription"] = "Database name",
        ["DatabasePropertiesGeneralStatus"] = "Status",
        ["DatabasePropertiesGeneralStatusDescription"] = "Status",
        ["DatabasePropertiesGeneralOwner"] = "Owner",
        ["DatabasePropertiesGeneralOwnerDescription"] = "Owner",
        ["DatabasePropertiesGeneralDateCreated"] = "Date Created",
        ["DatabasePropertiesGeneralDateCreatedDescription"] = "Date created",
        ["DatabasePropertiesGeneralSize"] = "Size",
        ["DatabasePropertiesGeneralSizeDescription"] = "Size",
        ["DatabasePropertiesGeneralSpaceAvailable"] = "Space Available",
        ["DatabasePropertiesGeneralSpaceAvailableDescription"] = "Space available",
        ["DatabasePropertiesGeneralNumberOfUsers"] = "Number of Users",
        ["DatabasePropertiesGeneralNumberOfUsersDescription"] = "Number of users",
        ["DatabasePropertiesGeneralCollationName"] = "Collation Name",
        ["DatabasePropertiesGeneralCollationNameDescription"] = "Collation name"
    };

    private static DatabaseFilesSnapshot CreateSampleFilesSnapshot(bool ownerReadOnly = false) => new(
        DatabaseName: "Sales",
        Owner: "sa",
        Files:
        [
            new DatabaseFileSnapshot(
                FileId: 1,
                LogicalName: "Sales",
                FileType: DatabaseFileType.Data,
                Filegroup: "PRIMARY",
                SizeMb: 512,
                Autogrowth: DatabaseFileAutogrowth.DefaultData,
                Path: "/var/opt/mssql/data",
                FileName: "Sales.mdf",
                IsPrimaryData: true,
                IsPrimaryLog: false),
            new DatabaseFileSnapshot(
                FileId: 2,
                LogicalName: "Sales_log",
                FileType: DatabaseFileType.Log,
                Filegroup: null,
                SizeMb: 64,
                Autogrowth: DatabaseFileAutogrowth.DefaultLog,
                Path: "/var/opt/mssql/data",
                FileName: "Sales_log.ldf",
                IsPrimaryData: false,
                IsPrimaryLog: true),
            new DatabaseFileSnapshot(
                FileId: 3,
                LogicalName: "Sales_extra",
                FileType: DatabaseFileType.Data,
                Filegroup: "PRIMARY",
                SizeMb: 16,
                Autogrowth: DatabaseFileAutogrowth.DefaultData,
                Path: "/var/opt/mssql/data",
                FileName: "Sales_extra.ndf",
                IsPrimaryData: false,
                IsPrimaryLog: false)
        ],
        Filegroups: ["PRIMARY", "ARCHIVE"],
        DefaultDataPath: "/var/opt/mssql/data",
        DefaultLogPath: "/var/opt/mssql/data",
        DefaultNewDataSizeMb: 8,
        DefaultNewDataAutogrowth: DatabaseFileAutogrowth.DefaultData,
        DefaultNewLogSizeMb: 8,
        DefaultNewLogAutogrowth: DatabaseFileAutogrowth.DefaultLog,
        IsOwnerReadOnly: ownerReadOnly);

    [Fact]
    public void DLG004_1_BuildGeneralEntriesMatchesDocumentedCategoriesAndRows()
    {
        var created = new DateTime(2026, 11, 16, 13, 50, 22);
        var props = new DatabaseGeneralProperties(
            Name: "Sales",
            Status: "Normal",
            Owner: "sa",
            DateCreated: created,
            SizeMb: 512m,
            SpaceAvailableMb: 120.5m,
            NumberOfUsers: 5,
            CollationName: "SQL_Latin1_General_CP1_CI_AS",
            LastDatabaseBackup: null,
            LastDatabaseLogBackup: null,
            IsOffline: false);

        var entries = DatabasePropertiesModel.BuildGeneralEntries(props, key => Labels[key], CultureInfo.InvariantCulture);

        Assert.Equal(10, entries.Count);
        Assert.All(entries, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.Equal(
        [
            "Backup", "Backup",
            "Database", "Database", "Database", "Database", "Database", "Database", "Database",
            "Maintenance"
        ], entries.Select(e => e.Category.Label).ToArray());

        Assert.Equal(
        [
            "Last Database Backup",
            "Last Database Log Backup",
            "Name",
            "Status",
            "Owner",
            "Date Created",
            "Size",
            "Space Available",
            "Number of Users",
            "Collation Name"
        ], entries.Select(e => e.Label).ToArray());

        var byId = entries.ToDictionary(e => e.Id, e => e.Value, StringComparer.Ordinal);
        Assert.Equal("None", byId["LastDatabaseBackup"]);
        Assert.Equal("None", byId["LastDatabaseLogBackup"]);
        Assert.Equal("Sales", byId["Name"]);
        Assert.Equal("Normal", byId["Status"]);
        Assert.Equal("sa", byId["Owner"]);
        Assert.Equal(created.ToString("G", CultureInfo.InvariantCulture), byId["DateCreated"]);
        Assert.Equal("512.00 MB", byId["Size"]);
        Assert.Equal("120.50 MB", byId["SpaceAvailable"]);
        Assert.Equal("5", byId["NumberOfUsers"]);
        Assert.Equal("SQL_Latin1_General_CP1_CI_AS", byId["CollationName"]);
    }

    [Fact]
    public void DLG004_10_PageResourceKeysOmitMirroringLogShippingAndAzure()
    {
        Assert.Equal(
        [
            "DatabasePropertiesPageGeneral",
            "DatabasePropertiesPageFiles",
            "DatabasePropertiesPageFilegroups",
            "DatabasePropertiesPageOptions",
            "DatabasePropertiesPageChangeTracking",
            "DatabasePropertiesPagePermissions",
            "DatabasePropertiesPageExtendedProperties",
            "DatabasePropertiesPageQueryStore"
        ], DatabasePropertiesModel.PageResourceKeys);
    }

    [Fact]
    public void DLG004_SplitServerFilePathHandlesLinuxAndWindowsPaths()
    {
        Assert.Equal(("/var/opt/mssql/data", "Sales.mdf"),
            DatabasePropertiesModel.SplitServerFilePath("/var/opt/mssql/data/Sales.mdf"));
        Assert.Equal((@"C:\Program Files\MSSQL\DATA", "Sales.mdf"),
            DatabasePropertiesModel.SplitServerFilePath(@"C:\Program Files\MSSQL\DATA\Sales.mdf"));
        Assert.Equal((@"C:\", "Sales.mdf"),
            DatabasePropertiesModel.SplitServerFilePath(@"C:\Sales.mdf"));
    }

    [Fact]
    public void DLG004_FormatStatusHandlesOnlineModifiersAndOfflineStates()
    {
        Assert.Equal("Normal", DatabasePropertiesModel.FormatStatus("ONLINE", false, "MULTI_USER"));
        Assert.Equal("Normal, Read-Only", DatabasePropertiesModel.FormatStatus("ONLINE", true, "MULTI_USER"));
        Assert.Equal("Normal, Single User", DatabasePropertiesModel.FormatStatus("ONLINE", false, "SINGLE_USER"));
        Assert.Equal("Offline", DatabasePropertiesModel.FormatStatus("OFFLINE", false, "MULTI_USER"));
        Assert.Equal("Restoring", DatabasePropertiesModel.FormatStatus("RESTORING", false, "MULTI_USER"));
    }

    [Fact]
    public void DLG004_4_PrimaryDataAndPrimaryLogFilesCannotBeRemoved()
    {
        var model = new DatabasePropertiesFilesModel();
        model.Load(CreateSampleFilesSnapshot());

        // Primary data file (index 0)
        model.SelectedFile = model.Files[0];
        Assert.False(model.CanRemoveSelectedFile);
        Assert.False(model.RemoveSelectedFile());
        Assert.Equal(3, model.Files.Count);

        // Primary log file (index 1)
        model.SelectedFile = model.Files[1];
        Assert.False(model.CanRemoveSelectedFile);
        Assert.False(model.RemoveSelectedFile());
        Assert.Equal(3, model.Files.Count);

        // Secondary existing data file (index 2) can be removed
        model.SelectedFile = model.Files[2];
        Assert.True(model.CanRemoveSelectedFile);
        Assert.True(model.RemoveSelectedFile());
        Assert.Equal(2, model.Files.Count);
        Assert.Contains("Sales_extra", model.RemovedExistingFiles);
        Assert.True(model.HasChanges);
    }

    [Fact]
    public void DLG004_3_BuildBatchesScriptsOnlyChangedValuesInDocumentedOrder()
    {
        var model = new DatabasePropertiesFilesModel();
        model.Load(CreateSampleFilesSnapshot());

        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildBatches());
        Assert.Null(model.BuildScript());

        // Owner change
        model.Owner = "app_owner";

        // Add a new data file
        var added = model.AddFile();
        added.LogicalName = "Sales2";
        added.Filegroup = "ARCHIVE";
        added.SizeMb = 16;

        // Grow primary data file
        model.Files[0].SizeMb = 1024;

        // Remove secondary existing file
        model.SelectedFile = model.Files[2];
        Assert.True(model.RemoveSelectedFile());

        Assert.Null(model.Validate());
        var batches = model.BuildBatches();
        Assert.Equal(4, batches.Count);

        Assert.Equal("ALTER AUTHORIZATION ON DATABASE::[Sales] TO [app_owner];", batches[0]);
        Assert.Contains("ALTER DATABASE [Sales] ADD FILE", batches[1], StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales2'", batches[1], StringComparison.Ordinal);
        Assert.Contains("FILENAME = N'/var/opt/mssql/data/Sales2.ndf'", batches[1], StringComparison.Ordinal);
        Assert.Contains("SIZE = 16384KB", batches[1], StringComparison.Ordinal);
        Assert.Contains("TO FILEGROUP [ARCHIVE]", batches[1], StringComparison.Ordinal);
        Assert.Equal("ALTER DATABASE [Sales] MODIFY FILE ( NAME = N'Sales', SIZE = 1048576KB );", batches[2]);
        Assert.Equal("ALTER DATABASE [Sales] REMOVE FILE [Sales_extra];", batches[3]);

        var script = model.BuildScript();
        Assert.NotNull(script);
        Assert.Contains("GO", script, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG004_5_ShrinkingExistingFileFailsValidationWithUseShrinkError()
    {
        var model = new DatabasePropertiesFilesModel();
        model.Load(CreateSampleFilesSnapshot());

        model.Files[0].SizeMb = 256;
        var error = model.Validate();
        Assert.NotNull(error);
        Assert.Equal(DatabasePropertiesValidationErrorKind.SizeSmallerThanCurrent, error.Kind);
        Assert.Equal(0, error.RowIndex);
        Assert.Equal(512, error.MinSizeMb);
    }

    [Fact]
    public void DLG004_5_ExistingFilePathAndTypeAreReadOnly()
    {
        var model = new DatabasePropertiesFilesModel();
        model.Load(CreateSampleFilesSnapshot());

        var primary = model.Files[0];
        Assert.False(primary.CanEditFileType);
        Assert.False(primary.CanEditFilegroup);
        Assert.False(primary.CanEditPathAndFileName);

        primary.Path = "/tmp/other";
        primary.FileName = "other.mdf";
        primary.FileType = DatabaseFileType.Log;
        primary.Filegroup = "ARCHIVE";

        Assert.Equal("/var/opt/mssql/data", primary.Path);
        Assert.Equal("Sales.mdf", primary.FileName);
        Assert.Equal(DatabaseFileType.Data, primary.FileType);
        Assert.Equal("PRIMARY", primary.Filegroup);
        Assert.False(model.HasChanges);
    }
}
