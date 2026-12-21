using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class DatabasePropertiesQueryStoreModelTests
{
    private static readonly DatabaseQueryStoreSnapshot On = new(
        "Sales]1", "READ_WRITE", "READ_WRITE", 900, 60, 1000, 100, 200, "AUTO", "AUTO", 30, "ON", 400, CanEdit: true);

    private static DatabasePropertiesQueryStoreModel Load(DatabaseQueryStoreSnapshot snapshot)
    {
        var model = new DatabasePropertiesQueryStoreModel(key => key);
        model.Load(snapshot);
        return model;
    }

    [Fact]
    public void P2015_6_UnchangedPageScriptsNothing()
    {
        var model = Load(On);
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildBatches());
        Assert.Equal("15", model.Value(DatabaseQueryStoreOptionIds.DataFlushInterval));
        Assert.Equal((100, 300, 900), model.DiskUsage());
    }

    [Fact]
    public void P2015_9_ChangedOptionsGoIntoOneSetQueryStoreStatement()
    {
        var model = Load(On);
        model.SetValue(DatabaseQueryStoreOptionIds.WaitStatsCaptureMode, "OFF");
        model.SetValue(DatabaseQueryStoreOptionIds.StatisticsCollectionInterval, "15");
        model.SetValue(DatabaseQueryStoreOptionIds.SizeBasedCleanupMode, "OFF");
        model.SetValue(DatabaseQueryStoreOptionIds.OperationModeRequested, "READ_ONLY");

        Assert.Equal(
        [
            "ALTER DATABASE [Sales]]1] SET QUERY_STORE (OPERATION_MODE = READ_ONLY, INTERVAL_LENGTH_MINUTES = 15, " +
            "SIZE_BASED_CLEANUP_MODE = OFF, WAIT_STATS_CAPTURE_MODE = OFF);"
        ], model.BuildBatches());

        // Restoring a value removes it from the script.
        model.SetValue(DatabaseQueryStoreOptionIds.OperationModeRequested, "READ_WRITE");
        Assert.DoesNotContain("OPERATION_MODE", model.BuildBatches()[0], StringComparison.Ordinal);
    }

    [Fact]
    public void P2015_9_TurningQueryStoreOffScriptsOnlyOff()
    {
        var model = Load(On);
        model.SetValue(DatabaseQueryStoreOptionIds.MaxSize, "2000");
        model.SetValue(DatabaseQueryStoreOptionIds.OperationModeRequested, "OFF");

        Assert.Equal(["ALTER DATABASE [Sales]]1] SET QUERY_STORE = OFF;"], model.BuildBatches());
        Assert.All(model.Entries.Where(entry => entry.Id != DatabaseQueryStoreOptionIds.OperationModeRequested),
            entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.Null(model.Validate());
    }

    [Fact]
    public void P2015_6_ValidationRejectsNonPositiveAndNonNumericValues()
    {
        var model = Load(On);
        model.SetValue(DatabaseQueryStoreOptionIds.StaleQueryThreshold, "abc");
        Assert.Equal(new DatabaseQueryStoreValidationError(DatabaseQueryStoreOptionIds.StaleQueryThreshold, 1, int.MaxValue), model.Validate());
        model.SetValue(DatabaseQueryStoreOptionIds.StaleQueryThreshold, "-3");
        Assert.NotNull(model.Validate());
        model.SetValue(DatabaseQueryStoreOptionIds.StaleQueryThreshold, "7");
        model.SetValue(DatabaseQueryStoreOptionIds.DataFlushInterval, "40000000");
        Assert.Equal(DatabaseQueryStoreOptionIds.DataFlushInterval, model.Validate()?.OptionId);
    }

    [Fact]
    public void P2015_6_MasterAndCustomCaptureAreReadOnlyAndOffHasNothingToPurge()
    {
        var master = Load(On with { DatabaseName = "master", CanEdit = false });
        Assert.All(master.Entries, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.False(master.CanPurge);
        Assert.False(master.HasChanges);

        var custom = Load(On with { QueryCaptureMode = "CUSTOM", WaitStatsCaptureMode = null });
        var capture = custom.Entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.CaptureMode);
        Assert.Equal(PropertyEditorKind.ReadOnly, capture.Editor);
        Assert.Equal("DatabaseQueryStoreCaptureCustom", capture.Value);
        Assert.DoesNotContain(custom.Entries, entry => entry.Id == DatabaseQueryStoreOptionIds.WaitStatsCaptureMode);

        var off = Load(On with { ActualState = "OFF", DesiredState = "OFF" });
        Assert.False(off.CanPurge);
        Assert.True(Load(On).CanPurge);
        Assert.Equal("ALTER DATABASE [Sales]]1] SET QUERY_STORE CLEAR;", Load(On).BuildPurgeBatch());
    }

    [Fact]
    public void P2015_9_TurningQueryStoreOnEnablesItThenSetsTheMode()
    {
        var model = Load(On with { ActualState = "OFF", DesiredState = "OFF" });
        model.SetValue(DatabaseQueryStoreOptionIds.OperationModeRequested, "READ_WRITE");
        Assert.Equal(
        [
            "ALTER DATABASE [Sales]]1] SET QUERY_STORE = ON;",
            "ALTER DATABASE [Sales]]1] SET QUERY_STORE (OPERATION_MODE = READ_WRITE);"
        ], model.BuildBatches());
        Assert.Equal(PropertyEditorKind.Text,
            model.Entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.MaxSize).Editor);
    }

    [Fact]
    public void P2015_6_PurgeKeepsTheEditsAndTakesTheNewUsage()
    {
        var model = Load(On);
        model.SetValue(DatabaseQueryStoreOptionIds.MaxSize, "500");
        model.UpdateUsage(On with { CurrentStorageSizeMb = 0, MaxStorageSizeMb = 9999 });
        Assert.Equal("500", model.Value(DatabaseQueryStoreOptionIds.MaxSize));
        Assert.Equal((0, 400, 1000), model.DiskUsage());
        Assert.Single(model.BuildBatches());
    }
}
