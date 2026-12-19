using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public partial class RestoreDatabaseModelTests
{
    private static readonly RestoreBackupFile DataFile = new("Sales", 'D', "/var/opt/mssql/data/Sales.mdf");
    private static readonly RestoreBackupFile SecondDataFile = new("Sales_2", 'D', "/var/opt/mssql/data/Sales_2.ndf");
    private static readonly RestoreBackupFile LogFile = new("Sales_log", 'L', "/var/opt/mssql/data/Sales_log.ldf");

    private static RestoreDatabaseModel OptionsModel(params RestoreBackupFile[] files)
    {
        var model = new RestoreDatabaseModel("Sales");
        model.SetDevices([(Device, [Full2, Diff2b])]);
        model.SetExistingDatabases(["Sales"]);
        model.SetDefaultFolders("/var/opt/mssql/data", "/var/opt/mssql/log");
        model.SetFiles(files.Length == 0 ? [DataFile, LogFile] : files);
        return model;
    }

    [Fact]
    public void P2012_3_NewDestinationNameRestoresFilesUnderNewNamesInDefaultFolders()
    {
        var model = OptionsModel(DataFile, SecondDataFile, LogFile);
        Assert.Empty(model.Moves); // same name: files keep their paths, no MOVE

        model.DestinationDatabase = "Sales_copy";
        Assert.True(model.IsRenamed);
        Assert.Equal("/var/opt/mssql/data/Sales_copy.mdf", model.RestoreAs(DataFile));
        Assert.Equal("/var/opt/mssql/data/Sales_copy_1.ndf", model.RestoreAs(SecondDataFile));
        Assert.Equal("/var/opt/mssql/log/Sales_copy_log.ldf", model.RestoreAs(LogFile));
        Assert.Empty(model.FilesCollidingWithSource);
        Assert.Null(model.FilesError);
    }

    [Fact]
    public void P2012_3_RelocateAllFilesMovesEveryFileIntoTheTwoFolders()
    {
        var model = OptionsModel();
        model.RelocateAllFiles = true;
        model.DataFileFolder = "/srv/data/";
        model.LogFileFolder = "/srv/log";
        Assert.Equal("/srv/data/Sales.mdf", model.RestoreAs(DataFile));
        Assert.Equal("/srv/log/Sales_log.ldf", model.RestoreAs(LogFile));

        model.DestinationDatabase = "Sales_copy";
        Assert.Equal("/srv/data/Sales_copy.mdf", model.RestoreAs(DataFile));

        model.LogFileFolder = " ";
        Assert.Equal(RestoreOptionsError.RelocateFolderRequired, model.FilesError);
    }

    [Fact]
    public void P2012_7_2_EditedRestoreAsWinsAndCollisionsAreReported()
    {
        var model = OptionsModel();
        model.DestinationDatabase = "Sales_copy";
        model.SetRestoreAs(DataFile, DataFile.PhysicalName);
        Assert.Equal(DataFile.PhysicalName, model.RestoreAs(DataFile));
        Assert.Equal([DataFile], model.FilesCollidingWithSource);

        model.SetRestoreAs(LogFile, DataFile.PhysicalName);
        Assert.Equal(RestoreOptionsError.RestoreAsDuplicate, model.FilesError);
        model.SetRestoreAs(LogFile, "  ");
        Assert.Equal(RestoreOptionsError.RestoreAsRequired, model.FilesError);
    }

    [Fact]
    public void P2012_10_BackupFromAWindowsHostStartsWithRelocationChecked()
    {
        var model = OptionsModel(new RestoreBackupFile("Sales", 'D', @"C:\Data\Sales.mdf"),
            new RestoreBackupFile("Sales_log", 'L', @"C:\Data\Sales_log.ldf"));
        Assert.True(model.RelocateAllFiles);
        Assert.Equal("/var/opt/mssql/data/Sales.mdf", model.RestoreAs(model.Files[0]));
        Assert.Equal("/var/opt/mssql/log/Sales_log.ldf", model.RestoreAs(model.Files[1]));

        Assert.False(OptionsModel().RelocateAllFiles);
    }

    [Fact]
    public void P2012_7_ScriptHasMoveClausesOnTheFirstStatementAndOptionsInPlace()
    {
        var model = OptionsModel();
        model.DestinationDatabase = "Sales_copy";
        model.Replace = true;
        model.RestrictedUser = true;
        model.KeepReplication = true;

        var batches = model.BuildBatches();
        Assert.Equal(2, batches.Count);
        var nl = Environment.NewLine;
        Assert.Equal(
            $"RESTORE DATABASE [Sales_copy] FROM DISK = N'{Device}' WITH FILE = 3,{nl}" +
            $"    MOVE N'Sales' TO N'/var/opt/mssql/data/Sales_copy.mdf',{nl}" +
            $"    MOVE N'Sales_log' TO N'/var/opt/mssql/log/Sales_copy_log.ldf', NORECOVERY, REPLACE, RESTRICTED_USER, STATS = 5;",
            batches[0]);
        Assert.Equal($"RESTORE DATABASE [Sales_copy] FROM DISK = N'{Device}' WITH FILE = 5, KEEP_REPLICATION, RECOVERY, STATS = 5;",
            batches[1]);
        Assert.Contains("MOVE N'Sales' TO", model.BuildScript(), StringComparison.Ordinal);
    }

    [Fact]
    public void P2012_6_RecoveryStateAppliesToTheLastStatement()
    {
        var model = OptionsModel();
        model.KeepReplication = true;
        model.RecoveryState = RestoreRecoveryState.NoRecovery;
        Assert.False(model.CanKeepReplication);
        Assert.False(model.KeepReplication);
        Assert.All(model.BuildBatches(), batch => Assert.Contains(", NORECOVERY, STATS = 5;", batch, StringComparison.Ordinal));

        model.RecoveryState = RestoreRecoveryState.Standby;
        Assert.Equal(RestoreOptionsError.StandbyFileRequired, model.OptionsError);
        model.StandbyFile = "/var/opt/mssql/backup/Sales_undo.tuf";
        Assert.Null(model.OptionsError);
        Assert.EndsWith(", KEEP_REPLICATION, STANDBY = N'/var/opt/mssql/backup/Sales_undo.tuf', STATS = 5;",
            model.BuildBatches()[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void P2012_5_CloseConnectionsRunsFirstOnlyForAnExistingDestination()
    {
        var model = OptionsModel();
        model.CloseExistingConnections = true;
        var steps = model.BuildSteps();
        Assert.Equal(3, steps.Count);
        Assert.Null(steps[0].Set);
        Assert.Equal("USE [master];" + Environment.NewLine + "ALTER DATABASE [Sales] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
            steps[0].Sql);
        Assert.Equal([Full2, Diff2b], steps.Skip(1).Select(step => step.Set));

        model.DestinationDatabase = "Brand_new";
        Assert.Equal(2, model.BuildSteps().Count);
    }

    [Theory]
    [InlineData("/var/opt/mssql/data/Sales.mdf", "Sales.mdf", "/var/opt/mssql/data")]
    [InlineData(@"C:\Data\Sales.mdf", "Sales.mdf", @"C:\Data")]
    [InlineData("/Sales.mdf", "Sales.mdf", "/")]
    public void ServerPathTextSplitsBothStyles(string path, string name, string directory)
    {
        Assert.Equal(name, ServerPathText.FileName(path));
        Assert.Equal(directory, ServerPathText.Directory(path));
        Assert.Equal(path, ServerPathText.Combine(directory, name));
    }
}
