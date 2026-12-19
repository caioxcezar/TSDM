using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public partial class RestoreDatabaseModelTests
{
    private const string Device = "/var/opt/mssql/data/Sales.bak";

    private static RestoreBackupSet Set(int position, RestoreBackupType type, decimal first, decimal last,
        decimal checkpoint, decimal databaseBackupLsn, string database = "Sales", int hour = 0, string device = Device) =>
        new(device, position, $"Sales-{type}-{position}", type, "srv01", database, first, last, checkpoint,
            databaseBackupLsn, new DateTime(2026, 11, 15, hour, 0, 0), new DateTime(2026, 11, 15, hour, 0, 4),
            3_145_728, "sa", null);

    // Chain: full1 (cp 100) → diff on full1 → full2 (cp 300) → diff2a/diff2b on full2 → logs.
    private static readonly RestoreBackupSet Full1 = Set(1, RestoreBackupType.Full, 90, 110, 100, 0, hour: 1);
    private static readonly RestoreBackupSet Diff1 = Set(2, RestoreBackupType.Differential, 150, 160, 150, 100, hour: 2);
    private static readonly RestoreBackupSet Full2 = Set(3, RestoreBackupType.Full, 290, 310, 300, 150, hour: 3);
    private static readonly RestoreBackupSet Diff2a = Set(4, RestoreBackupType.Differential, 390, 410, 400, 300, hour: 4);
    private static readonly RestoreBackupSet Diff2b = Set(5, RestoreBackupType.Differential, 490, 510, 500, 300, hour: 5);
    private static readonly RestoreBackupSet Log1 = Set(6, RestoreBackupType.TransactionLog, 290, 505, 500, 300, hour: 6);
    private static readonly RestoreBackupSet Log2 = Set(7, RestoreBackupType.TransactionLog, 505, 600, 500, 300, hour: 7);
    private static readonly RestoreBackupSet Log3 = Set(8, RestoreBackupType.TransactionLog, 600, 700, 500, 300, hour: 8);

    private static readonly RestoreBackupSet[] All = [Full1, Diff1, Full2, Diff2a, Diff2b, Log1, Log2, Log3];

    [Fact]
    public void P2012_2_ProposesNewestFullNewestDifferentialOnItThenLogChain()
    {
        // Log1 ends before Diff2b's last LSN, so the chain continues from Log2.
        Assert.Equal([Full2, Diff2b, Log2, Log3], RestorePlan.Propose(All));
    }

    [Fact]
    public void P2012_2_ProposesFullAndLogsWhenNoDifferentialExists()
    {
        Assert.Equal([Full2, Log1, Log2, Log3], RestorePlan.Propose([Full1, Full2, Log1, Log2, Log3]));
        Assert.Empty(RestorePlan.Propose([Diff2a, Log1]));
    }

    [Fact]
    public void P2012_2_ProposedPlanIsValid()
    {
        Assert.Null(RestorePlan.Validate(RestorePlan.Propose(All)));
        Assert.Null(RestorePlan.Validate([Log3, Log2, Diff2b, Full2])); // validation orders the sets
    }

    [Theory]
    [MemberData(nameof(InvalidPlans))]
    public void P2012_5_InvalidCombinationsReportBannerError(RestoreBackupSet[] sets, RestorePlanError expected)
    {
        Assert.Equal(expected, RestorePlan.Validate(sets));
    }

    public static TheoryData<RestoreBackupSet[], RestorePlanError> InvalidPlans() => new()
    {
        { [], RestorePlanError.NoBackupSelected },
        { [Diff2a], RestorePlanError.NoFullBackup },
        { [Full1, Full2], RestorePlanError.MultipleFullBackups },
        { [Full1, Diff2a], RestorePlanError.DifferentialNotBasedOnFull },
        { [Full2, Diff2a, Diff2b], RestorePlanError.DifferentialNotBasedOnFull },
        { [Full2, Log2], RestorePlanError.LogChainBroken },
        { [Full2, Log1, Log3], RestorePlanError.LogChainBroken },
        { [Full2, Set(9, RestoreBackupType.File, 1, 2, 1, 0)], RestorePlanError.UnsupportedComponent }
    };

    [Fact]
    public void P2012_7_3_RestoreBatchesUseNoRecoveryExceptLastAndStats5()
    {
        var other = Log2 with { DevicePath = "/backups/it's.trn" };
        var batches = RestorePlan.BuildRestoreBatches("Sales]copy", [other, Full2, Diff2b]);

        Assert.Equal(
            [
                "RESTORE DATABASE [Sales]]copy] FROM DISK = N'/var/opt/mssql/data/Sales.bak' WITH FILE = 3, NORECOVERY, STATS = 5;",
                "RESTORE DATABASE [Sales]]copy] FROM DISK = N'/var/opt/mssql/data/Sales.bak' WITH FILE = 5, NORECOVERY, STATS = 5;",
                "RESTORE LOG [Sales]]copy] FROM DISK = N'/backups/it''s.trn' WITH FILE = 7, RECOVERY, STATS = 5;"
            ],
            batches);
        Assert.Equal(["RESTORE DATABASE [Sales] FROM DISK = N'/var/opt/mssql/data/Sales.bak' WITH FILE = 3, RECOVERY, STATS = 5;"],
            RestorePlan.BuildRestoreBatches("Sales", [Full2]));
    }

    [Fact]
    public void P2012_9_DeviceAndVerifyStatementsMatchSpec()
    {
        Assert.Equal("RESTORE HEADERONLY FROM DISK = N'/var/opt/mssql/data/Sales.bak';", RestorePlan.BuildHeaderOnlyStatement(Device));
        Assert.Equal("RESTORE FILELISTONLY FROM DISK = N'/var/opt/mssql/data/Sales.bak' WITH FILE = 3;",
            RestorePlan.BuildFileListOnlyStatement(Device, 3));
        Assert.Equal("RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/data/Sales.bak' WITH FILE = 4;", RestorePlan.BuildVerifyStatement(Diff2a));
    }

    [Theory]
    [InlineData("10 percent processed.", 10)]
    [InlineData("100 percent processed.", 100)]
    [InlineData("Processed 352 pages for database 'Sales', file 'Sales' on file 1.", null)]
    public void P2012_7_3_ParsesStatsMessages(string message, int? expected)
    {
        Assert.Equal(expected, RestorePlan.ParseStatsPercent(message));
    }

    [Fact]
    public void P2012_7_3_OverallProgressSpansAllSteps()
    {
        Assert.Equal(0, RestorePlan.OverallPercent(0, 2, 0));
        Assert.Equal(25, RestorePlan.OverallPercent(0, 2, 50));
        Assert.Equal(75, RestorePlan.OverallPercent(1, 2, 50));
        Assert.Equal(100, RestorePlan.OverallPercent(2, 2, 0));
    }

    [Fact]
    public void P2012_2_SelectingDevicesPicksSourceDatabaseAndProposesPlan()
    {
        var model = new RestoreDatabaseModel("Sales");
        var otherDb = Set(1, RestoreBackupType.Full, 1, 2, 1, 0, database: "Archive", device: "/b/archive.bak");
        var changes = 0;
        model.Changed += (_, _) => changes++;

        model.SetDevices([(Device, All), ("/b/archive.bak", [otherDb])]);

        Assert.True(changes > 0);
        Assert.Equal([Device, "/b/archive.bak"], model.Devices);
        Assert.Equal(["Sales", "Archive"], model.SourceDatabases);
        Assert.Equal("Sales", model.SourceDatabase);
        Assert.Equal("Sales", model.DestinationDatabase);
        Assert.Equal(All, model.BackupSets);
        Assert.Equal([Full2, Diff2b, Log2, Log3], model.CheckedSets);
        Assert.Equal(Log3, model.LastPlannedSet);
        Assert.True(model.HasChanges);
        Assert.Null(model.PlanError);

        model.SourceDatabase = "Archive";
        Assert.Equal("Archive", model.DestinationDatabase); // follows the source until edited
        Assert.Equal([otherDb], model.CheckedSets);

        model.DestinationDatabase = "Archive_copy";
        model.SourceDatabase = "Sales";
        Assert.Equal("Archive_copy", model.DestinationDatabase);

        model.SetChecked(Full2, false);
        Assert.Equal(RestorePlanError.NoFullBackup, model.PlanError);
        Assert.Equal(3, model.BuildBatches().Count);
        Assert.Contains("RESTORE DATABASE [Archive_copy]", model.BuildScript(), StringComparison.Ordinal);
    }
}
