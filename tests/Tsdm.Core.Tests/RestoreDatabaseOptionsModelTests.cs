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
        Assert.Equal(4, steps.Count);
        Assert.Null(steps[0].Set);
        Assert.Equal("USE [master];" + Environment.NewLine + "ALTER DATABASE [Sales] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
            steps[0].Sql);
        Assert.Equal([Full2, Diff2b], steps.Skip(1).Take(2).Select(step => step.Set));
        Assert.Equal(new RestoreStep(
            "USE [master];" + Environment.NewLine +
            "IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'Sales' AND user_access = 1 AND state = 0)" + Environment.NewLine +
            "    ALTER DATABASE [Sales] SET MULTI_USER;", null, Cleanup: true), steps[3]);
        Assert.EndsWith("SET MULTI_USER;" + Environment.NewLine + "GO", model.BuildScript(), StringComparison.Ordinal);

        model.DestinationDatabase = "Brand_new";
        Assert.Equal(2, model.BuildSteps().Count);
    }

    [Fact]
    public async Task P2012_9_MultiUserCleanupRunsAfterAFailedRestoreAndTheRestoreErrorWins()
    {
        var model = OptionsModel();
        model.CloseExistingConnections = true;
        var steps = model.BuildSteps();
        var session = new FailingRestoreSession(failAt: 1);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RestorePlan.RunStepsAsync(session, steps, new Progress<int>(), null, TestContext.Current.CancellationToken));
        Assert.Equal("restore failed", error.Message);
        Assert.Equal([steps[0].Sql, steps[1].Sql, steps[3].Sql], session.Executed);

        // A cleanup error after a failure is dropped; after a successful run it is reported.
        var both = new FailingRestoreSession(failAt: 1, failCleanup: true);
        error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RestorePlan.RunStepsAsync(both, steps, new Progress<int>(), null, TestContext.Current.CancellationToken));
        Assert.Equal("restore failed", error.Message);
        var cleanupOnly = new FailingRestoreSession(failAt: -1, failCleanup: true);
        error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RestorePlan.RunStepsAsync(cleanupOnly, steps, new Progress<int>(), null, TestContext.Current.CancellationToken));
        Assert.Equal("cleanup failed", error.Message);

        // Stopping at the prompt still runs the cleanup.
        var stopped = new FailingRestoreSession(failAt: -1);
        var stoppedBefore = await RestorePlan.RunStepsAsync(stopped, steps, new Progress<int>(),
            (_, restored) => Task.FromResult(restored == 0), TestContext.Current.CancellationToken);
        Assert.Equal(Diff2b, stoppedBefore);
        Assert.Equal([steps[0].Sql, steps[1].Sql, steps[3].Sql], stopped.Executed);
    }

    private sealed class FailingRestoreSession(int failAt, bool failCleanup = false) : IRestoreDatabaseSession
    {
        public List<string> Executed { get; } = [];

        public Task RestoreAsync(IReadOnlyList<string> batches, IProgress<int> progress, CancellationToken cancellationToken = default)
        {
            var index = Executed.Count;
            Executed.AddRange(batches);
            if (index == failAt)
                throw new InvalidOperationException("restore failed");
            if (failCleanup && batches[0].Contains("MULTI_USER", StringComparison.Ordinal))
                throw new InvalidOperationException("cleanup failed");
            return Task.CompletedTask;
        }

        public Task<string> LoadDefaultBackupDirectoryAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<RestoreBackupSet>> ReadBackupSetsAsync(string devicePath, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RestoreBackupFile>> ReadFileListAsync(RestoreBackupSet set, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RestoreVerifyResult> VerifyAsync(RestoreBackupSet set, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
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
