using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public partial class BackupDatabaseModelTests
{
    private static readonly BackupDatabaseDefaults Defaults = new(
    [
        new BackupDatabaseInfo("master", "SIMPLE"),
        new BackupDatabaseInfo("Sales", "FULL"),
        new BackupDatabaseInfo("Staging", "SIMPLE")
    ], "/var/opt/mssql/backup");

    private static BackupDatabaseModel Loaded(string database = "Sales")
    {
        var model = new BackupDatabaseModel();
        model.Load(Defaults, database);
        return model;
    }

    [Fact]
    public void P2011_1_DefaultDestinationIsBackupDirectoryDatabaseBak()
    {
        var model = Loaded();

        var destination = Assert.Single(model.Destinations);
        Assert.Equal(new BackupDestination(BackupDestinationKind.File, "/var/opt/mssql/backup/Sales.bak"), destination);
        Assert.Equal(@"C:\Backup\Sales.bak", BackupDatabaseModel.DefaultDestinationPath(@"C:\Backup", "Sales"));
        Assert.Equal("/var/opt/mssql/data/Sales.bak", BackupDatabaseModel.DefaultDestinationPath("", "Sales"));
    }

    [Fact]
    public void P2011_2_FullRecoveryOffersFullDifferentialAndTransactionLog()
    {
        Assert.Equal([BackupType.Full, BackupType.Differential, BackupType.TransactionLog], Loaded().AvailableTypes);
    }

    [Fact]
    public void P2011_2_SimpleRecoveryHidesTransactionLog()
    {
        var model = Loaded();
        model.BackupType = BackupType.TransactionLog;

        model.SelectDatabase("Staging");

        Assert.Equal("SIMPLE", model.RecoveryModel);
        Assert.Equal([BackupType.Full, BackupType.Differential], model.AvailableTypes);
        Assert.Equal(BackupType.Full, model.BackupType);
    }

    [Fact]
    public void P2011_2_MasterOffersOnlyFull()
    {
        Assert.Equal([BackupType.Full], Loaded("master").AvailableTypes);
    }

    [Fact]
    public void P2011_ChangingDatabaseReloadsRecoveryModelNameAndUntouchedDestination()
    {
        var model = Loaded();
        Assert.Equal("Sales-Full Database Backup", model.BackupSetName);

        model.SelectDatabase("Staging");

        Assert.Equal("Staging-Full Database Backup", model.BackupSetName);
        Assert.Equal("/var/opt/mssql/backup/Staging.bak", Assert.Single(model.Destinations).Value);

        model.AddDestination(new BackupDestination(BackupDestinationKind.File, "/backups/extra.bak"));
        model.SelectDatabase("Sales");
        Assert.Equal(["/var/opt/mssql/backup/Staging.bak", "/backups/extra.bak"], model.Destinations.Select(d => d.Value));
    }

    [Fact]
    public void P2011_CopyOnlyIsDisabledForDifferential()
    {
        var model = Loaded();
        model.CopyOnly = true;

        model.BackupType = BackupType.Differential;

        Assert.False(model.CanCopyOnly);
        Assert.False(model.CopyOnly);
        model.CopyOnly = true;
        Assert.False(model.CopyOnly);
    }

    [Fact]
    public void P2011_4_DefaultScriptIsBackupDatabaseToDiskWithStats()
    {
        Assert.Equal(
            "BACKUP DATABASE [Sales] TO DISK = N'/var/opt/mssql/backup/Sales.bak'\n" +
            "WITH NOFORMAT, NOINIT, NAME = N'Sales-Full Database Backup', SKIP, STATS = 10;",
            Loaded().BuildScript().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void P2011_4_ScriptReflectsTypeCopyOnlyAndDestinations()
    {
        var model = Loaded();
        model.BackupType = BackupType.Differential;
        model.AddDestination(new BackupDestination(BackupDestinationKind.File, "/backups/O'Brien.bak"));
        model.AddDestination(new BackupDestination(BackupDestinationKind.Device, "Nightly]Disk"));

        var differential = model.BuildScript().ReplaceLineEndings("\n");
        Assert.Equal(
            "BACKUP DATABASE [Sales] TO DISK = N'/var/opt/mssql/backup/Sales.bak', DISK = N'/backups/O''Brien.bak', [Nightly]]Disk]\n" +
            "WITH DIFFERENTIAL, NOFORMAT, NOINIT, NAME = N'Sales-Differential Database Backup', SKIP, STATS = 10;",
            differential);

        model.BackupType = BackupType.TransactionLog;
        model.CopyOnly = true;
        var log = model.BuildScript();
        Assert.StartsWith("BACKUP LOG [Sales] TO ", log, StringComparison.Ordinal);
        Assert.Contains("WITH COPY_ONLY, NOFORMAT, NOINIT, NAME = N'Sales-Transaction Log Database Backup'", log, StringComparison.Ordinal);
        Assert.DoesNotContain("NOREWIND", log, StringComparison.Ordinal);
        Assert.DoesNotContain("NOUNLOAD", log, StringComparison.Ordinal);
    }

    [Fact]
    public void P2011_DestinationsAreLimitedTo64AndDeduplicated()
    {
        var model = Loaded();
        Assert.False(model.AddDestination(model.Destinations[0]));
        for (var index = 1; index < BackupDatabaseModel.MaxDestinations; index++)
            Assert.True(model.AddDestination(new BackupDestination(BackupDestinationKind.File, $"/b/{index}.bak")));

        Assert.False(model.CanAddDestination);
        Assert.False(model.AddDestination(new BackupDestination(BackupDestinationKind.File, "/b/extra.bak")));
        Assert.Equal(BackupDatabaseModel.MaxDestinations, model.Destinations.Count);
    }

    [Fact]
    public void P2011_ValidationRequiresADestination()
    {
        var model = Loaded();
        Assert.Null(model.Validate());

        model.RemoveDestination(model.Destinations[0]);

        Assert.Equal("BackupValidationDestination", model.Validate());
        Assert.Equal("BackupValidationDatabase", new BackupDatabaseModel().Validate());
    }

    [Theory]
    [InlineData(3211, "10 percent processed.", true, 10)]
    [InlineData(3211, "100 percent processed.", true, 100)]
    [InlineData(3014, "BACKUP DATABASE successfully processed 1 pages.", false, 0)]
    [InlineData(3211, "processed.", false, 0)]
    public void P2011_3_ProgressMessagesReportPercent(int number, string message, bool parsed, int percent)
    {
        Assert.Equal(parsed, BackupProgress.TryParsePercent(number, message, out var value));
        Assert.Equal(percent, value);
    }

    [Fact]
    public void ServerPathMatchesSemicolonSeparatedPatterns()
    {
        var path = ServerPath.Parse("/var/opt/mssql/backup")!;

        Assert.True(path.Matches(BackupDatabaseModel.BackupFilePattern, "Sales.bak"));
        Assert.True(path.Matches(BackupDatabaseModel.BackupFilePattern, "Sales.trn"));
        Assert.False(path.Matches(BackupDatabaseModel.BackupFilePattern, "Sales.mdf"));
    }
}
