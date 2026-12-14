using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class DatabasePropertiesOptionsModelTests
{
    private static DatabaseOptionsSnapshot Snapshot(
        string containment = "NONE",
        bool containmentSupported = false,
        bool filestream = false,
        string databaseName = "Sales") => new(
        DatabaseName: databaseName,
        Collation: "SQL_Latin1_General_CP1_CI_AS",
        RecoveryModel: "FULL",
        CompatibilityLevel: 160,
        ContainmentType: containment,
        Collations: ["Latin1_General_100_CI_AS", "SQL_Latin1_General_CP1_CI_AS"],
        CompatibilityLevels: [100, 110, 120, 130, 140, 150, 160],
        ContainmentSupported: containmentSupported,
        Options: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DatabaseOptionIds.AutoClose] = "False",
            [DatabaseOptionIds.AutoShrink] = "False",
            [DatabaseOptionIds.AutoCreateStatistics] = "True",
            [DatabaseOptionIds.DefaultCursor] = "False",
            [DatabaseOptionIds.PageVerify] = "CHECKSUM",
            [DatabaseOptionIds.TargetRecoveryTime] = "60",
            [DatabaseOptionIds.MaxDop] = "0",
            [DatabaseOptionIds.MaxDopForSecondary] = "PRIMARY",
            [DatabaseOptionIds.ParameterSniffing] = "ON",
            [DatabaseOptionIds.RestrictAccess] = "MULTI_USER",
            [DatabaseOptionIds.Trustworthy] = "False",
            [DatabaseOptionIds.TwoDigitYearCutoff] = "",
            [DatabaseOptionIds.DefaultLanguage] = "",
            [DatabaseOptionIds.FilestreamNonTransactedAccess] = "OFF",
            [DatabaseOptionIds.FilestreamDirectoryName] = "Sales"
        },
        Languages: [new PropertyChoice("1033", "us_english"), new PropertyChoice("1031", "Deutsch")],
        FilestreamEnabled: filestream);

    private static DatabasePropertiesOptionsModel Loaded(DatabaseOptionsSnapshot? snapshot = null)
    {
        var model = new DatabasePropertiesOptionsModel(key => key);
        model.Load(snapshot ?? Snapshot());
        return model;
    }

    [Fact]
    public void DLG004_5_GridHasDocumentedCategoriesAndFilestreamOnlyWhenEnabled()
    {
        var model = Loaded();
        var categories = model.Entries.Select(entry => entry.Category.Id).Distinct().ToArray();
        Assert.Equal(
            ["Automatic", "Containment", "Cursor", "DatabaseScopedConfigurations", "Miscellaneous", "Recovery", "ServiceBroker", "State"],
            categories);

        var withFilestream = Loaded(Snapshot(filestream: true));
        Assert.Contains(withFilestream.Entries, entry => entry.Category.Id == "Filestream");
    }

    [Fact]
    public void DLG004_5_ReadOnlyRowsAndContainmentRowsFollowContainmentType()
    {
        var model = Loaded(Snapshot(containmentSupported: true));
        foreach (var id in new[]
                 {
                     DatabaseOptionIds.CrossDatabaseOwnershipChaining, DatabaseOptionIds.Trustworthy,
                     DatabaseOptionIds.VarDecimalStorageFormat, DatabaseOptionIds.ServiceBrokerIdentifier,
                     DatabaseOptionIds.DatabaseState
                 })
            Assert.Equal(PropertyEditorKind.ReadOnly, model.Entries.Single(entry => entry.Id == id).Editor);

        Assert.All(model.Entries.Where(entry => entry.Category.Id == "Containment"),
            entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.Equal("PropertyGridFalse", model.Entries.Single(entry => entry.Id == DatabaseOptionIds.Trustworthy).Value);

        model.ContainmentType = "PARTIAL";
        Assert.All(model.Entries.Where(entry => entry.Category.Id == "Containment"),
            entry => Assert.NotEqual(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.Equal(["Deutsch", "us_english"],
            model.Entries.Single(entry => entry.Id == DatabaseOptionIds.DefaultLanguage).Choices.Select(c => c.Label).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void DLG004_5_ContainmentCannotChangeWhenServerDisallowsContainedDatabases()
    {
        var model = Loaded();
        Assert.False(model.CanEditContainment);
        model.ContainmentType = "PARTIAL";
        Assert.Equal("NONE", model.ContainmentType);
        Assert.False(model.HasChanges);
    }

    [Fact]
    public void DLG004_6_RecoveryModelSimpleScriptsSetRecoverySimple()
    {
        var model = Loaded();
        Assert.False(model.HasChanges);

        model.RecoveryModel = "SIMPLE";

        Assert.True(model.HasChanges);
        var batch = Assert.Single(model.BuildBatches());
        Assert.Equal("ALTER DATABASE [Sales] SET RECOVERY SIMPLE WITH NO_WAIT;", batch);
    }

    [Fact]
    public void DLG004_7_OnlyChangedOptionsAreScripted()
    {
        var model = Loaded();
        Assert.Empty(model.BuildBatches());

        model.SetValue(DatabaseOptionIds.AutoShrink, "True");
        model.Entries.Single(entry => entry.Id == DatabaseOptionIds.PageVerify).Value = "TORN_PAGE_DETECTION";

        Assert.Equal(
        [
            "ALTER DATABASE [Sales] SET AUTO_SHRINK ON WITH NO_WAIT;",
            "ALTER DATABASE [Sales] SET PAGE_VERIFY TORN_PAGE_DETECTION WITH NO_WAIT;"
        ], model.BuildBatches());

        // Reverting a value removes it from the script again.
        model.SetValue(DatabaseOptionIds.AutoShrink, "False");
        model.SetValue(DatabaseOptionIds.PageVerify, "CHECKSUM");
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildBatches());
    }

    [Fact]
    public void DLG004_7_BatchesFollowDocumentedOrder()
    {
        var model = Loaded(Snapshot(containmentSupported: true, databaseName: "Sa]les"));
        model.SetValue(DatabaseOptionIds.MaxDop, "4");
        model.SetValue(DatabaseOptionIds.MaxDopForSecondary, "2");
        model.Collation = "Latin1_General_100_CI_AS";
        model.SetValue(DatabaseOptionIds.DefaultCursor, "True");
        model.CompatibilityLevel = 150;
        model.ContainmentType = "PARTIAL";
        model.SetValue(DatabaseOptionIds.TwoDigitYearCutoff, "2049");
        model.SetValue(DatabaseOptionIds.RestrictAccess, "SINGLE_USER");

        Assert.True(model.CollationChanged);
        Assert.True(model.SingleUserSelected);
        Assert.Equal(
        [
            "ALTER DATABASE [Sa]]les] SET CONTAINMENT = PARTIAL WITH NO_WAIT;",
            "ALTER DATABASE [Sa]]les] SET COMPATIBILITY_LEVEL = 150;",
            "ALTER DATABASE [Sa]]les] SET TWO_DIGIT_YEAR_CUTOFF = 2049 WITH NO_WAIT;",
            "ALTER DATABASE [Sa]]les] SET CURSOR_DEFAULT LOCAL WITH NO_WAIT;",
            "ALTER DATABASE [Sa]]les] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
            "ALTER DATABASE [Sa]]les] COLLATE Latin1_General_100_CI_AS;",
            "USE [Sa]]les];" + Environment.NewLine +
            "ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 4;" + Environment.NewLine +
            "ALTER DATABASE SCOPED CONFIGURATION FOR SECONDARY SET MAXDOP = 2;"
        ], model.BuildBatches());
    }

    [Fact]
    public void DLG004_7_UnlistedTokensAndCollationsAreRejected()
    {
        var model = Loaded();
        model.Collation = "Latin1; DROP DATABASE x";
        model.SetValue(DatabaseOptionIds.PageVerify, "CHECKSUM; DROP");
        model.SetValue(DatabaseOptionIds.AutoClose, "yes");
        model.RecoveryModel = "NONE";
        Assert.False(model.HasChanges);
    }

    [Fact]
    public void DLG004_5_NumericRowsAreValidated()
    {
        var model = Loaded();
        model.SetValue(DatabaseOptionIds.TargetRecoveryTime, "abc");
        var error = Assert.IsType<DatabaseOptionsValidationError>(model.Validate());
        Assert.Equal(DatabaseOptionIds.TargetRecoveryTime, error.OptionId);
        Assert.Throws<InvalidOperationException>(() => model.BuildBatches());

        model.SetValue(DatabaseOptionIds.TargetRecoveryTime, "120");
        model.SetValue(DatabaseOptionIds.MaxDopForSecondary, "primary");
        Assert.Null(model.Validate());
        Assert.Equal(["ALTER DATABASE [Sales] SET TARGET_RECOVERY_TIME = 120 SECONDS WITH NO_WAIT;"], model.BuildBatches());
    }

    [Fact]
    public void DLG004_7_6_OfflineDatabaseHasNoChanges()
    {
        var model = Loaded();
        model.RecoveryModel = "SIMPLE";
        model.IsOffline = true;
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildBatches());
    }

    [Theory]
    [InlineData(14, 160, new[] { 100, 110, 120, 130, 140, 160 })]
    [InlineData(16, 150, new[] { 100, 110, 120, 130, 140, 150, 160 })]
    [InlineData(17, 170, new[] { 100, 110, 120, 130, 140, 150, 160, 170 })]
    public void DLG004_5_CompatibilityLevelsAreThoseTheServerSupports(int major, int current, int[] expected)
    {
        Assert.Equal(expected, DatabaseCompatibilityLevels.Supported(major, current));
        Assert.Equal("SQL Server 2022 (160)", DatabaseCompatibilityLevels.FormatLabel(160));
    }

    [Fact]
    public void DLG004_7_FilestreamOptionsScriptOnlyWhenEnabled()
    {
        var model = Loaded(Snapshot(filestream: true));
        model.SetValue(DatabaseOptionIds.FilestreamNonTransactedAccess, "FULL");
        model.SetValue(DatabaseOptionIds.FilestreamDirectoryName, "Sales'Docs");
        Assert.Equal(
        [
            "ALTER DATABASE [Sales] SET FILESTREAM( DIRECTORY_NAME = N'Sales''Docs' ) WITH NO_WAIT;",
            "ALTER DATABASE [Sales] SET FILESTREAM( NON_TRANSACTED_ACCESS = FULL ) WITH NO_WAIT;"
        ], model.BuildBatches());

        var disabled = Loaded();
        disabled.SetValue(DatabaseOptionIds.FilestreamNonTransactedAccess, "FULL");
        Assert.Empty(disabled.BuildBatches());
    }

    [Fact]
    public void DLG004_7_SnapshotIsolationAndEncryptionOmitTerminationClause()
    {
        var model = Loaded();
        model.SetValue(DatabaseOptionIds.AllowSnapshotIsolation, "True");
        model.SetValue(DatabaseOptionIds.EncryptionEnabled, "True");
        Assert.Equal(
        [
            "ALTER DATABASE [Sales] SET ALLOW_SNAPSHOT_ISOLATION ON;",
            "ALTER DATABASE [Sales] SET ENCRYPTION ON;"
        ], model.BuildBatches());
    }

    [Fact]
    public void DLG004_7_ReadOnlyRunsAfterScopedConfigurationsAndReadWriteRunsFirst()
    {
        var model = Loaded();
        model.SetValue(DatabaseOptionIds.AutoShrink, "True");
        model.Collation = "Latin1_General_100_CI_AS";
        model.SetValue(DatabaseOptionIds.MaxDop, "4");
        model.SetValue(DatabaseOptionIds.DatabaseReadOnly, "True");

        Assert.Equal(
        [
            "ALTER DATABASE [Sales] SET AUTO_SHRINK ON WITH NO_WAIT;",
            "ALTER DATABASE [Sales] COLLATE Latin1_General_100_CI_AS;",
            "USE [Sales];" + Environment.NewLine +
            "ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 4;",
            "USE [master];" + Environment.NewLine +
            "ALTER DATABASE [Sales] SET READ_ONLY WITH NO_WAIT;"
        ], model.BuildBatches());

        // Switching an existing read-only database back to READ_WRITE runs before other writes.
        var baseSnapshot = Snapshot();
        var readOnlyOptions = new Dictionary<string, string>(baseSnapshot.Options, StringComparer.Ordinal)
        {
            [DatabaseOptionIds.DatabaseReadOnly] = "True"
        };
        var writable = Loaded(baseSnapshot with { Options = readOnlyOptions });
        writable.SetValue(DatabaseOptionIds.DatabaseReadOnly, "False");
        writable.SetValue(DatabaseOptionIds.MaxDop, "2");

        Assert.Equal(
        [
            "ALTER DATABASE [Sales] SET READ_WRITE WITH NO_WAIT;",
            "USE [Sales];" + Environment.NewLine +
            "ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 2;"
        ], writable.BuildBatches());
    }
}
