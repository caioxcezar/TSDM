using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TablePropertiesModelTests
{
    private static readonly TableGeneralProperties SampleGeneral = new(
        Database: "Sales",
        Server: "sql-prod-01",
        User: "sa",
        CreatedDate: new DateTime(2026, 11, 16, 13, 50, 22),
        Name: "Customers",
        Schema: "dbo",
        IsSystemObject: false,
        AnsiNulls: true,
        QuotedIdentifier: true,
        LockEscalation: "TABLE",
        IsReplicated: false);

    private static readonly TableStorageProperties SampleNonPartitionedStorage = new(
        IsPartitioned: false,
        CompressionType: "PAGE",
        PageCompressedPartitions: [],
        UncompressedPartitions: [],
        RowCompressedPartitions: [],
        TextFilegroup: "PRIMARY",
        Filegroup: "PRIMARY",
        FilestreamFilegroup: null,
        IsVardecimalEnabled: false,
        RowCount: 4200,
        DataSpaceKb: 64,
        IndexSpaceKb: 24);

    private static readonly TableStorageProperties SamplePartitionedStorage = new(
        IsPartitioned: true,
        CompressionType: null,
        PageCompressedPartitions: [1, 2],
        UncompressedPartitions: [4],
        RowCompressedPartitions: [3],
        TextFilegroup: null,
        Filegroup: null,
        FilestreamFilegroup: null,
        IsVardecimalEnabled: false,
        RowCount: 150000,
        DataSpaceKb: 2048,
        IndexSpaceKb: 512,
        PartitionColumn: "OrderDate",
        PartitionScheme: "ps_OrderDate",
        NumberOfPartitions: 4,
        FilestreamPartitionScheme: null);

    [Fact]
    public void DLG006_1_PageResourceKeysMatchDocumentedOrder()
    {
        Assert.Equal(
            [
                "TablePropertiesPageGeneral",
                "TablePropertiesPagePermissions",
                "TablePropertiesPageChangeTracking",
                "TablePropertiesPageStorage",
                "TablePropertiesPageExtendedProperties"
            ],
            TablePropertiesModel.PageResourceKeys);
    }

    [Fact]
    public void DLG006_2_BuildGeneralEntriesIncludesAllRequiredFactsAndReadOnlyEditors()
    {
        var entries = TablePropertiesModel.BuildGeneralEntries(
            SampleGeneral,
            key => key,
            canEditLockEscalation: true,
            culture: CultureInfo.InvariantCulture);

        var byId = entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
        Assert.Equal("Sales", byId["Database"].Value);
        Assert.Equal("sql-prod-01", byId["Server"].Value);
        Assert.Equal("sa", byId["User"].Value);
        Assert.Equal("11/16/2026 13:50:22", byId["CreatedDate"].Value);
        Assert.Equal("Customers", byId["Name"].Value);
        Assert.Equal("dbo", byId["Schema"].Value);
        Assert.Equal("False", byId["SystemObject"].Value);
        Assert.Equal("True", byId["AnsiNulls"].Value);
        Assert.Equal("True", byId["QuotedIdentifier"].Value);
        Assert.Equal("TABLE", byId["LockEscalation"].Value);
        Assert.Equal("False", byId["IsReplicated"].Value);

        Assert.Equal(PropertyEditorKind.Choice, byId["LockEscalation"].Editor);
        Assert.Equal(["TABLE", "AUTO", "DISABLE"], byId["LockEscalation"].Choices.Select(c => c.Value));

        foreach (var entry in entries.Where(e => e.Id != "LockEscalation"))
            Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor);
    }

    [Fact]
    public void DLG006_3_And_4_BuildStorageEntriesForNonPartitionedTableShowsSpaceCompressionAndFilegroup()
    {
        var entries = TablePropertiesModel.BuildStorageEntries(
            SampleNonPartitionedStorage,
            key => key,
            CultureInfo.InvariantCulture);

        var byId = entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
        Assert.Equal("Page", byId["CompressionType"].Value);
        Assert.Equal("PRIMARY", byId["Filegroup"].Value);
        Assert.Equal("PRIMARY", byId["TextFilegroup"].Value);
        Assert.Equal("False", byId["IsPartitioned"].Value);
        Assert.Equal("False", byId["VardecimalEnabled"].Value);
        Assert.Equal("4200", byId["RowCount"].Value);
        Assert.Equal("0.063 MB", byId["DataSpace"].Value);
        Assert.Equal("0.023 MB", byId["IndexSpace"].Value);

        Assert.DoesNotContain("PartitionColumn", byId.Keys);
        Assert.DoesNotContain("PartitionScheme", byId.Keys);
        Assert.DoesNotContain("NumberOfPartitions", byId.Keys);
        Assert.DoesNotContain("FilestreamPartitionScheme", byId.Keys);
        Assert.DoesNotContain("PartitionsUsingPageCompression", byId.Keys);

        Assert.All(entries, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
    }

    [Fact]
    public void DLG006_5_BuildStorageEntriesForPartitionedTableShowsPartitioningAndPerCompressionLists()
    {
        var entries = TablePropertiesModel.BuildStorageEntries(
            SamplePartitionedStorage,
            key => key,
            CultureInfo.InvariantCulture);

        var byId = entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
        Assert.DoesNotContain("CompressionType", byId.Keys);
        Assert.Equal("1, 2", byId["PartitionsUsingPageCompression"].Value);
        Assert.Equal("4", byId["PartitionsNotCompressed"].Value);
        Assert.Equal("3", byId["PartitionsUsingRowCompression"].Value);
        Assert.Equal("True", byId["IsPartitioned"].Value);
        Assert.Equal("OrderDate", byId["PartitionColumn"].Value);
        Assert.Equal("ps_OrderDate", byId["PartitionScheme"].Value);
        Assert.Equal("4", byId["NumberOfPartitions"].Value);
        Assert.Equal(string.Empty, byId["FilestreamPartitionScheme"].Value);
        Assert.Equal("2.000 MB", byId["DataSpace"].Value);
        Assert.Equal("0.500 MB", byId["IndexSpace"].Value);
        Assert.Equal("150000", byId["RowCount"].Value);
    }

    [Fact]
    public void DLG006_GeneralModelBuildsLockEscalationAlterScriptOnlyWhenChanged()
    {
        var model = new TablePropertiesGeneralModel();
        model.Load(SampleGeneral);

        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildBatches());
        Assert.Null(TablePropertiesModel.FormatScript(model.BuildBatches()));

        model.LockEscalation = TablePropertiesGeneralModel.LockEscalationAuto;
        Assert.True(model.HasChanges);
        var batches = model.BuildBatches();
        Assert.Equal(2, batches.Count);
        Assert.Equal("USE [Sales];", batches[0]);
        Assert.Equal("ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);", batches[1]);

        var script = TablePropertiesModel.FormatScript(batches);
        Assert.NotNull(script);
        Assert.Contains("ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);", script, StringComparison.Ordinal);

        model.LockEscalation = TablePropertiesGeneralModel.LockEscalationTable;
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildBatches());
    }

    [Theory]
    [InlineData(0, "0.000 MB")]
    [InlineData(8, "0.008 MB")]
    [InlineData(24, "0.023 MB")]
    [InlineData(1024, "1.000 MB")]
    public void DLG006_FormatSpaceMbUsesThreeDecimals(long kb, string expected)
    {
        Assert.Equal(expected, TablePropertiesModel.FormatSpaceMb(kb, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void DLG006_ChangeTrackingModelBuildsEnableDisableAndTrackColumnsUpdatedStatements()
    {
        var model = new TablePropertiesChangeTrackingModel();
        model.Load(new TableChangeTrackingProperties(
            IsDatabaseEnabled: true,
            HasPrimaryKey: true,
            IsEnabled: false,
            TrackColumnsUpdated: false));

        Assert.True(model.CanEdit);
        Assert.False(model.CanEditTrackColumnsUpdated);
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildStatements("dbo", "Customers"));

        // Enable without tracking updated columns
        model.IsEnabled = true;
        Assert.True(model.CanEditTrackColumnsUpdated);
        Assert.True(model.HasChanges);
        Assert.Equal(
            ["ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = OFF);"],
            model.BuildStatements("dbo", "Customers"));

        // Enable with tracking updated columns
        model.TrackColumnsUpdated = true;
        Assert.Equal(
            ["ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);"],
            model.BuildStatements("dbo", "Customers"));

        // Disabling resets TrackColumnsUpdated and returns to no-changes
        model.IsEnabled = false;
        Assert.False(model.TrackColumnsUpdated);
        Assert.False(model.CanEditTrackColumnsUpdated);
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildStatements("dbo", "Customers"));

        // Already enabled -> toggling TrackColumnsUpdated emits a single atomic transactional reset batch
        model.Load(new TableChangeTrackingProperties(
            IsDatabaseEnabled: true,
            HasPrimaryKey: true,
            IsEnabled: true,
            TrackColumnsUpdated: false));
        model.TrackColumnsUpdated = true;
        Assert.True(model.HasChanges);
        var resetBatch = Assert.Single(model.BuildStatements("dbo", "Customers"));
        Assert.Contains("EXEC sys.sp_executesql N'", resetBatch, StringComparison.Ordinal);
        Assert.Contains("@@TRANCOUNT", resetBatch, StringComparison.Ordinal);
        Assert.Contains("SET XACT_ABORT ON;", resetBatch, StringComparison.Ordinal);
        Assert.Contains("SET XACT_ABORT OFF;", resetBatch, StringComparison.Ordinal);
        Assert.Contains("BEGIN TRANSACTION;", resetBatch, StringComparison.Ordinal);
        Assert.Contains("SAVE TRANSACTION [__tsdm_ct_reset];", resetBatch, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [dbo].[Customers] DISABLE CHANGE_TRACKING;", resetBatch, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);", resetBatch, StringComparison.Ordinal);
        Assert.Contains("COMMIT TRANSACTION;", resetBatch, StringComparison.Ordinal);
        Assert.Contains("ROLLBACK TRANSACTION;", resetBatch, StringComparison.Ordinal);
        Assert.Contains("ROLLBACK TRANSACTION [__tsdm_ct_reset];", resetBatch, StringComparison.Ordinal);
        Assert.Contains("XACT_STATE() = 1", resetBatch, StringComparison.Ordinal);
        Assert.True(
            resetBatch.IndexOf("DISABLE CHANGE_TRACKING", StringComparison.Ordinal) <
            resetBatch.IndexOf("ENABLE CHANGE_TRACKING", StringComparison.Ordinal));

        // Escapes single quotes inside the sp_executesql literal when identifiers contain apostrophes
        var quotedResetBatch = Assert.Single(model.BuildStatements("dbo", "O'Brien"));
        Assert.Contains("ALTER TABLE [dbo].[O''Brien] DISABLE CHANGE_TRACKING;", quotedResetBatch, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [dbo].[O''Brien] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);", quotedResetBatch, StringComparison.Ordinal);

        // Script keeps DISABLE and ENABLE inside the same batch without a GO separator between them
        var general = new TablePropertiesGeneralModel();
        general.Load(SampleGeneral);
        var script = TablePropertiesModel.FormatScript(TablePropertiesModel.BuildBatches(general, changeTracking: model));
        Assert.NotNull(script);
        var disableIdx = script.IndexOf("DISABLE CHANGE_TRACKING", StringComparison.Ordinal);
        var enableIdx = script.IndexOf("ENABLE CHANGE_TRACKING", StringComparison.Ordinal);
        Assert.True(disableIdx >= 0 && enableIdx > disableIdx);
        Assert.DoesNotContain("GO", script[disableIdx..enableIdx], StringComparison.OrdinalIgnoreCase);

        // Already enabled -> disabling emits DISABLE CHANGE_TRACKING
        model.IsEnabled = false;
        Assert.Equal(
            ["ALTER TABLE [dbo].[Customers] DISABLE CHANGE_TRACKING;"],
            model.BuildStatements("dbo", "Customers"));
    }

    [Fact]
    public void DLG006_ChangeTrackingOffOnTogglePreservesTrackColumnsUpdatedAndGeneratesNoSql()
    {
        var model = new TablePropertiesChangeTrackingModel();
        model.Load(new TableChangeTrackingProperties(
            IsDatabaseEnabled: true,
            HasPrimaryKey: true,
            IsEnabled: true,
            TrackColumnsUpdated: true));

        Assert.True(model.IsEnabled);
        Assert.True(model.TrackColumnsUpdated);
        Assert.False(model.HasChanges);
        Assert.False(model.RequiresResetConfirmation);

        // Toggle Change Tracking off, then back on before saving
        model.IsEnabled = false;
        Assert.False(model.TrackColumnsUpdated);
        Assert.True(model.HasChanges);
        Assert.False(model.RequiresResetConfirmation);

        model.IsEnabled = true;
        Assert.True(model.TrackColumnsUpdated);
        Assert.False(model.HasChanges);
        Assert.False(model.RequiresResetConfirmation);
        Assert.Empty(model.BuildStatements("dbo", "Customers"));
    }

    [Fact]
    public void DLG006_ChangeTrackingRequiresResetConfirmationOnlyWhenTogglingTrackColumnsOnAlreadyEnabledTable()
    {
        var model = new TablePropertiesChangeTrackingModel();

        // Newly enabling with TrackColumnsUpdated ON does not reset existing history
        model.Load(new TableChangeTrackingProperties(true, true, IsEnabled: false, TrackColumnsUpdated: false));
        model.IsEnabled = true;
        model.TrackColumnsUpdated = true;
        Assert.False(model.RequiresResetConfirmation);

        // Already enabled -> changing TrackColumnsUpdated requires reset confirmation
        model.Load(new TableChangeTrackingProperties(true, true, IsEnabled: true, TrackColumnsUpdated: false));
        Assert.False(model.RequiresResetConfirmation);
        model.TrackColumnsUpdated = true;
        Assert.True(model.RequiresResetConfirmation);

        // Reverting TrackColumnsUpdated clears confirmation
        model.TrackColumnsUpdated = false;
        Assert.False(model.RequiresResetConfirmation);

        // Disabling an already-enabled table does not require reset confirmation
        model.IsEnabled = false;
        Assert.False(model.RequiresResetConfirmation);
    }

    [Theory]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    public void DLG006_ChangeTrackingReadOnlyWhenUnavailable(bool dbEnabled, bool hasPk, bool isSystem, bool isMemoryOptimized)
    {
        var model = new TablePropertiesChangeTrackingModel();
        model.Load(new TableChangeTrackingProperties(
            IsDatabaseEnabled: dbEnabled,
            HasPrimaryKey: hasPk,
            IsEnabled: false,
            TrackColumnsUpdated: false,
            IsSystemObject: isSystem,
            IsMemoryOptimized: isMemoryOptimized));

        Assert.False(model.CanEdit);
        model.IsEnabled = true;
        Assert.False(model.IsEnabled);
        Assert.False(model.HasChanges);

        var entries = TablePropertiesModel.BuildChangeTrackingEntries(model, key => key);
        Assert.All(entries, e => Assert.Equal(PropertyEditorKind.ReadOnly, e.Editor));
    }

    [Fact]
    public void DLG006_6_ExtendedPropertiesModelBuildsAddUpdateAndDropStatements()
    {
        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "Customers",
            Properties:
            [
                new TableExtendedProperty("MS_Description", "Original"),
                new TableExtendedProperty("Owner", "DataTeam")
            ]));

        Assert.False(model.HasChanges);
        Assert.Equal(3, model.Rows.Count); // 2 existing + 1 placeholder
        Assert.True(model.Rows[^1].IsPlaceholder);

        // Add new property via placeholder row
        var newRow = model.Rows[^1];
        newRow.Name = "Category";
        newRow.Value = "Customer's Core";
        Assert.False(newRow.IsPlaceholder);
        Assert.Equal(4, model.Rows.Count);
        Assert.True(model.Rows[^1].IsPlaceholder);

        // Update existing property
        model.Rows[0].Value = "Updated description";

        // Delete existing property
        model.SelectedRow = model.Rows[1];
        Assert.True(model.CanDeleteSelected);
        Assert.True(model.DeleteSelected());

        Assert.True(model.HasChanges);
        var statements = model.BuildStatements();
        Assert.Equal(3, statements.Count);
        Assert.Equal(
            "EXEC sys.sp_dropextendedproperty @name=N'Owner', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';",
            statements[0]);
        Assert.Equal(
            "EXEC sys.sp_updateextendedproperty @name=N'MS_Description', @value=N'Updated description', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';",
            statements[1]);
        Assert.Equal(
            "EXEC sys.sp_addextendedproperty @name=N'Category', @value=N'Customer''s Core', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';",
            statements[2]);
    }

    [Fact]
    public void DLG006_ExtendedPropertiesValidationEnforcesNameAndValueLimitsAndDuplicates()
    {
        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("MS_Description", "Initial")]));

        // Value without name
        var row = model.Rows[^1];
        row.Value = "Orphan value";
        Assert.Equal("TablePropertiesExtendedPropertyNameRequired", model.Validate(k => k)?.Message);

        // Name > 128 chars
        row.Name = new string('A', 129);
        Assert.Equal("TablePropertiesExtendedPropertyNameTooLong", model.Validate(k => k)?.Message);

        // Duplicate name (case-insensitive)
        row.Name = "ms_description";
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", model.Validate(k => k)?.Message);

        // Value > 7,500 UTF-16 bytes (3,751 chars = 7,502 bytes)
        row.Name = "Notes";
        row.Value = new string('X', 3751);
        Assert.Equal("TablePropertiesExtendedPropertyValueTooLong", model.Validate(k => k)?.Message);

        // Exactly 7,500 UTF-16 bytes (3,750 chars) is valid
        row.Value = new string('X', 3750);
        Assert.Null(model.Validate(k => k));
    }

    [Fact]
    public void DLG006_ExtendedPropertiesValidationAllowsUnmodifiedPreExistingLongValueButRejectsModifiedLongValue()
    {
        var longAscii = new string('A', 4000); // 4,000 bytes as SQL varchar(4000), 8,000 bytes as UTF-16
        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("LongAscii", longAscii)]));

        // Zero-edit validation succeeds
        Assert.False(model.HasChanges);
        Assert.Null(model.Validate(k => k));

        // Adding an unrelated extended property succeeds without rejecting the unmodified pre-existing row
        var newRow = model.Rows[^1];
        newRow.Name = "Owner";
        newRow.Value = "DataTeam";
        Assert.Null(model.Validate(k => k));
        var statements = model.BuildStatements();
        var single = Assert.Single(statements);
        Assert.Contains("sp_addextendedproperty @name=N'Owner'", single, StringComparison.Ordinal);

        // Modifying the pre-existing row to a >7,500 UTF-16 byte value is rejected
        model.Rows[0].Value = new string('B', 4000);
        Assert.Equal("TablePropertiesExtendedPropertyValueTooLong", model.Validate(k => k)?.Message);

        // Reverting back to the unmodified value passes validation again
        model.Rows[0].Value = longAscii;
        Assert.Null(model.Validate(k => k));
    }

    [Fact]
    public async Task DLG006_ApplyAsyncReconcilesSucceededStepsOnPartialFailureSoRetryDoesNotReplayThem()
    {
        var general = new TablePropertiesGeneralModel();
        general.Load(SampleGeneral);
        general.LockEscalation = TablePropertiesGeneralModel.LockEscalationAuto;

        var changeTracking = new TablePropertiesChangeTrackingModel();
        changeTracking.Load(new TableChangeTrackingProperties(true, true, IsEnabled: true, TrackColumnsUpdated: false));
        changeTracking.TrackColumnsUpdated = true;

        var extended = new TablePropertiesExtendedPropertiesModel();
        extended.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("Owner", "DataTeam")]));
        extended.SelectedRow = extended.Rows[0];
        Assert.True(extended.DeleteSelected());
        extended.Rows[^1].Name = "Category";
        extended.Rows[0].Value = "Core";
        extended.Rows[^1].Name = "FailingProp";
        extended.Rows[1].Value = "WillFailOnce";

        var executed = new List<string>();
        var failFailingProp = true;
        var session = new StubApplySession(batch =>
        {
            executed.Add(batch);
            if (failFailingProp && batch.Contains("FailingProp", StringComparison.Ordinal))
            {
                failFailingProp = false;
                throw new InvalidOperationException("Simulated partial failure.");
            }
        });

        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TablePropertiesModel.ApplyAsync(session, general, changeTracking, extended, cancellationToken: token));

        // Already-succeeded steps were reconciled into their models
        Assert.False(general.HasChanges);
        Assert.Equal("AUTO", general.Initial!.LockEscalation);
        Assert.False(changeTracking.HasChanges);
        Assert.True(changeTracking.Initial!.IsEnabled);
        Assert.True(changeTracking.Initial.TrackColumnsUpdated);
        Assert.True(extended.HasChanges);
        Assert.True(extended.Rows.Single(r => r.Name == "Category").IsExisting);
        Assert.False(extended.Rows.Single(r => r.Name == "FailingProp").IsExisting);

        // Pending batches now contain ONLY USE + the failed step
        var remaining = TablePropertiesModel.BuildBatches(general, changeTracking, extended);
        Assert.Equal(2, remaining.Count);
        Assert.Equal("USE [Sales];", remaining[0]);
        Assert.Contains("sp_addextendedproperty @name=N'FailingProp'", remaining[1], StringComparison.Ordinal);

        // Retry applies only the remaining step without replaying succeeded batches
        executed.Clear();
        await TablePropertiesModel.ApplyAsync(session, general, changeTracking, extended, cancellationToken: token);
        Assert.Equal(2, executed.Count);
        Assert.Equal("USE [Sales];", executed[0]);
        Assert.Contains("sp_addextendedproperty @name=N'FailingProp'", executed[1], StringComparison.Ordinal);
        Assert.False(extended.HasChanges);
        Assert.True(extended.Rows.Single(r => r.Name == "FailingProp").IsExisting);
    }

    [Fact]
    public async Task DLG006_ApplyAsyncFailedChangeTrackingResetKeepsInitialStateAndQueuesFullAtomicReset()
    {
        var general = new TablePropertiesGeneralModel();
        general.Load(SampleGeneral);

        var changeTracking = new TablePropertiesChangeTrackingModel();
        changeTracking.Load(new TableChangeTrackingProperties(true, true, IsEnabled: true, TrackColumnsUpdated: false));
        changeTracking.TrackColumnsUpdated = true;

        var executed = new List<string>();
        var failReset = true;
        var session = new StubApplySession(batch =>
        {
            executed.Add(batch);
            if (failReset && batch.Contains("DISABLE CHANGE_TRACKING", StringComparison.Ordinal))
            {
                failReset = false;
                throw new InvalidOperationException("Simulated atomic reset failure.");
            }
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TablePropertiesModel.ApplyAsync(session, general, changeTracking, cancellationToken: TestContext.Current.CancellationToken));

        // Atomic reset rolled back, so initial state remains enabled with TrackColumnsUpdated = false
        Assert.True(changeTracking.Initial!.IsEnabled);
        Assert.False(changeTracking.Initial.TrackColumnsUpdated);
        Assert.True(changeTracking.IsEnabled);
        Assert.True(changeTracking.TrackColumnsUpdated);
        Assert.True(changeTracking.HasChanges);
        Assert.True(changeTracking.RequiresResetConfirmation);

        // Retry still emits the single atomic reset batch (DISABLE + ENABLE in one transaction)
        var retryBatch = Assert.Single(changeTracking.BuildStatements("dbo", "Customers"));
        Assert.Contains("EXEC sys.sp_executesql N'", retryBatch, StringComparison.Ordinal);
        Assert.Contains("BEGIN TRANSACTION;", retryBatch, StringComparison.Ordinal);
        Assert.Contains("SET IMPLICIT_TRANSACTIONS OFF;", retryBatch, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [dbo].[Customers] DISABLE CHANGE_TRACKING;", retryBatch, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);", retryBatch, StringComparison.Ordinal);
        Assert.Contains("ROLLBACK TRANSACTION;", retryBatch, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG006_ExtendedPropertiesCaseSensitiveCatalogAllowsCaseVariantsAndNoOpWhenBothPresent()
    {
        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "SalesCs",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("Status", "Active")],
            IsCaseSensitive: true));

        Assert.True(model.IsCaseSensitive);
        Assert.False(model.HasChanges);

        // Adding a case-variant name is valid in a case-sensitive catalog
        var newRow = model.Rows[^1];
        newRow.Name = "status";
        newRow.Value = "secondary";
        Assert.Null(model.Validate(k => k));
        Assert.True(model.HasChanges);

        var addStatements = model.BuildStatements();
        var addStatement = Assert.Single(addStatements);
        Assert.Contains("sp_addextendedproperty @name=N'status', @value=N'secondary'", addStatement, StringComparison.Ordinal);

        // Exact-case duplicate is still rejected and targets the Name field
        var dupRow = model.Rows[^1];
        dupRow.Name = "Status";
        dupRow.Value = "dup";
        var dupError = model.Validate(k => k);
        Assert.NotNull(dupError);
        Assert.Same(dupRow, dupError.Row);
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", dupError.Message);
        Assert.Equal(TableExtendedPropertyField.Name, dupError.Field);

        // Oversized value targets the Value field
        model.SelectedRow = dupRow;
        Assert.True(model.DeleteSelected());
        newRow.Value = new string('A', 3751);
        var valError = model.Validate(k => k);
        Assert.NotNull(valError);
        Assert.Same(newRow, valError.Row);
        Assert.Equal("TablePropertiesExtendedPropertyValueTooLong", valError.Message);
        Assert.Equal(TableExtendedPropertyField.Value, valError.Field);

        // Reopening with both Status and status present does not throw and reports no changes (DLG-006 #8)
        model.Load(new TableExtendedPropertiesData(
            Database: "SalesCs",
            Schema: "dbo",
            TableName: "Customers",
            Properties:
            [
                new TableExtendedProperty("Status", "Active"),
                new TableExtendedProperty("status", "secondary")
            ],
            IsCaseSensitive: true));

        Assert.False(model.HasChanges);
        Assert.Null(model.Validate(k => k));
        Assert.Empty(model.BuildStatements());

        // Updating and reconciling only affects the exact-case property
        model.Rows[1].Value = "updated";
        var updateStep = Assert.Single(model.BuildApplySteps());
        Assert.Contains("sp_updateextendedproperty @name=N'status', @value=N'updated'", updateStep.Batch, StringComparison.Ordinal);
        updateStep.Commit();
        Assert.False(model.HasChanges);

        // Dropping and reconciling only removes the exact-case property
        model.SelectedRow = model.Rows[1];
        Assert.True(model.DeleteSelected());
        var dropStep = Assert.Single(model.BuildApplySteps());
        Assert.Contains("sp_dropextendedproperty @name=N'status'", dropStep.Batch, StringComparison.Ordinal);
        dropStep.Commit();
        Assert.False(model.HasChanges);
        Assert.Single(model.Rows, r => !r.IsPlaceholder && r.Name == "Status");
    }

    [Fact]
    public void DLG006_ExtendedPropertiesTurkishCiAsCollationDistinguishesIAndLowercaseI()
    {
        // Turkish_100_CI_AS has LCID 1055 (tr-TR) and ComparisonStyle 196609 (IgnoreCase | IgnoreKanaType | IgnoreWidth).
        const int turkishLcid = 1055;
        const int ciAsComparisonStyle = 0x00030001;

        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "SalesTr",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("I", "UpperDotless")],
            IsCaseSensitive: false,
            CollationName: "Turkish_100_CI_AS",
            CollationLcid: turkishLcid,
            CollationComparisonStyle: ciAsComparisonStyle));

        // Adding 'i' alongside 'I' is valid under Turkish_100_CI_AS
        var newRow = model.Rows[^1];
        newRow.Name = "i";
        newRow.Value = "LowerDotted";
        Assert.Null(model.Validate(k => k));
        var addStep = Assert.Single(model.BuildApplySteps());
        Assert.Contains("sp_addextendedproperty @name=N'i', @value=N'LowerDotted'", addStep.Batch, StringComparison.Ordinal);

        // Adding 'ı' (Turkish lowercase of 'I') is still rejected as a duplicate
        var dupRow = model.Rows[^1];
        dupRow.Name = "ı";
        dupRow.Value = "Dup";
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", model.Validate(k => k)?.Message);

        // Reopening with both 'I' and 'i' saved passes zero-edit validation and produces no SQL
        model.Load(new TableExtendedPropertiesData(
            Database: "SalesTr",
            Schema: "dbo",
            TableName: "Customers",
            Properties:
            [
                new TableExtendedProperty("I", "UpperDotless"),
                new TableExtendedProperty("i", "LowerDotted")
            ],
            IsCaseSensitive: false,
            CollationName: "Turkish_100_CI_AS",
            CollationLcid: turkishLcid,
            CollationComparisonStyle: ciAsComparisonStyle));

        Assert.False(model.HasChanges);
        Assert.Null(model.Validate(k => k));
        Assert.Empty(model.BuildStatements());

        // Updating each property independently emits only its exact update statement
        model.Rows[0].Value = "UpperUpdated";
        var updateUpper = Assert.Single(model.BuildApplySteps());
        Assert.Contains("sp_updateextendedproperty @name=N'I', @value=N'UpperUpdated'", updateUpper.Batch, StringComparison.Ordinal);
        updateUpper.Commit();
        Assert.False(model.HasChanges);

        model.Rows[1].Value = "LowerUpdated";
        var updateLower = Assert.Single(model.BuildApplySteps());
        Assert.Contains("sp_updateextendedproperty @name=N'i', @value=N'LowerUpdated'", updateLower.Batch, StringComparison.Ordinal);
        updateLower.Commit();
        Assert.False(model.HasChanges);
    }

    [Fact]
    public void DLG006_ExtendedPropertiesDuplicateCheckFollowsCatalogTrailingSpaceAndContainmentRules()
    {
        // Binary collation still rejects trailing-space duplicates while keeping leading spaces, tabs, and case distinct.
        var binModel = new TablePropertiesExtendedPropertiesModel();
        binModel.Load(new TableExtendedPropertiesData(
            Database: "SalesBin2",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("Owner", "Initial")],
            IsCaseSensitive: true,
            CollationName: "Latin1_General_100_BIN2",
            CollationLcid: 1033,
            CollationComparisonStyle: 0));

        var trailingSpaceRow = binModel.Rows[^1];
        trailingSpaceRow.Name = "Owner ";
        trailingSpaceRow.Value = "Dup";
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", binModel.Validate(k => k)?.Message);

        // Trailing tab, leading space, and different case remain distinct under BIN2.
        trailingSpaceRow.Name = "Owner\t";
        Assert.Null(binModel.Validate(k => k));

        var leadingSpaceRow = binModel.Rows[^1];
        leadingSpaceRow.Name = " Owner";
        leadingSpaceRow.Value = "DistinctLeading";
        Assert.Null(binModel.Validate(k => k));

        var lowerCaseRow = binModel.Rows[^1];
        lowerCaseRow.Name = "owner";
        lowerCaseRow.Value = "DistinctCase";
        Assert.Null(binModel.Validate(k => k));

        // Duplicate between two newly added rows differing only by trailing space is rejected.
        var secondTrailingSpaceRow = binModel.Rows[^1];
        secondTrailingSpaceRow.Name = "owner  ";
        secondTrailingSpaceRow.Value = "DupNew";
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", binModel.Validate(k => k)?.Message);

        // Partially contained catalog collation (Latin1_General_100_CI_AS_KS_WS_SC) treats 'I' and 'i' as duplicates
        // and rejects trailing-space duplicates case-insensitively.
        const int enUsLcid = 1033;
        const int ciAsKsWsStyle = 0x00000001;
        var containedModel = new TablePropertiesExtendedPropertiesModel();
        containedModel.Load(new TableExtendedPropertiesData(
            Database: "SalesContainedTr",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("I", "Upper")],
            IsCaseSensitive: false,
            CollationName: "Latin1_General_100_CI_AS_KS_WS_SC",
            CollationLcid: enUsLcid,
            CollationComparisonStyle: ciAsKsWsStyle));

        var containedRow = containedModel.Rows[^1];
        containedRow.Name = "i";
        containedRow.Value = "DupInCatalogCollation";
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", containedModel.Validate(k => k)?.Message);

        containedRow.Name = "i ";
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", containedModel.Validate(k => k)?.Message);
    }

    [Fact]
    public void DLG006_ExtendedPropertiesSavedSingleSpaceNameAllowsZeroEditOkUpdateAndUnrelatedEdits()
    {
        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty(" ", "SpaceInitial")]));

        // Zero-edit reopen passes validation and produces no batches (DLG-006 #8)
        Assert.False(model.HasChanges);
        Assert.Null(model.Validate(k => k));
        Assert.Empty(model.BuildStatements());

        // Adding an unrelated property does not reject or drop the saved single-space property
        var unrelatedRow = model.Rows[^1];
        unrelatedRow.Name = "Owner";
        unrelatedRow.Value = "DataTeam";
        Assert.Null(model.Validate(k => k));
        var unrelatedStatements = model.BuildStatements();
        var onlyAdd = Assert.Single(unrelatedStatements);
        Assert.Contains("sp_addextendedproperty @name=N'Owner', @value=N'DataTeam'", onlyAdd, StringComparison.Ordinal);
        Assert.DoesNotContain("sp_dropextendedproperty", onlyAdd, StringComparison.Ordinal);

        // Removing the unsaved unrelated row and updating the saved single-space property's value emits update (not drop)
        model.SelectedRow = unrelatedRow;
        Assert.True(model.DeleteSelected());
        model.Rows[0].Value = "SpaceUpdated";
        Assert.Null(model.Validate(k => k));
        var updateStep = Assert.Single(model.BuildApplySteps());
        Assert.Equal(
            "EXEC sys.sp_updateextendedproperty @name=N' ', @value=N'SpaceUpdated', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';",
            updateStep.Batch);
        updateStep.Commit();
        Assert.False(model.HasChanges);
    }

    [Fact]
    public void DLG006_ExtendedPropertiesMemoryOptimizedTableIsReadOnlyWithoutNewRow()
    {
        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "MemTable",
            Properties: [],
            IsMemoryOptimized: true));

        Assert.True(model.IsMemoryOptimized);
        Assert.True(model.IsReadOnly);
        Assert.Empty(model.Rows);
        Assert.False(model.CanDeleteSelected);
        Assert.False(model.HasChanges);
        Assert.Null(model.Validate(k => k));
        Assert.Empty(model.BuildStatements());
    }

    [Fact]
    public void DLG006_ExtendedPropertiesAddingSingleSpaceNamePassesValidationAndScriptsAdd()
    {
        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "Customers",
            Properties: []));

        // Empty name with non-empty value is still rejected as required.
        var emptyNameRow = model.Rows[^1];
        emptyNameRow.Value = "MissingName";
        var missingError = model.Validate(k => k);
        Assert.NotNull(missingError);
        Assert.Same(emptyNameRow, missingError.Row);
        Assert.Equal("TablePropertiesExtendedPropertyNameRequired", missingError.Message);
        Assert.Equal(TableExtendedPropertyField.Name, missingError.Field);

        // Single ASCII space is a valid SQL Server extended property name.
        emptyNameRow.Name = " ";
        emptyNameRow.Value = "SpaceValue";
        Assert.True(model.HasChanges);
        Assert.Null(model.Validate(k => k));
        Assert.Null(model.Validate(k => k, checkDuplicates: false));

        var addStep = Assert.Single(model.BuildApplySteps());
        Assert.Equal(
            "EXEC sys.sp_addextendedproperty @name=N' ', @value=N'SpaceValue', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';",
            addStep.Batch);

        addStep.Commit();
        Assert.False(model.HasChanges);
        Assert.True(emptyNameRow.IsExisting);
        Assert.Empty(model.BuildStatements());

        // Adding a two-space name collides with the saved single-space name under trailing-space rules.
        var twoSpaceRow = model.Rows[^1];
        twoSpaceRow.Name = "  ";
        twoSpaceRow.Value = "DupSpace";
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", model.Validate(k => k)?.Message);
    }

    [Fact]
    public async Task DLG006_ExtendedPropertiesValidateDuplicatesOnServerDefersToCatalogComparison()
    {
        const int enUsLcid = 1033;
        const int ciAsStyle = 0x00000001;

        var model = new TablePropertiesExtendedPropertiesModel();
        model.Load(new TableExtendedPropertiesData(
            Database: "Sales",
            Schema: "dbo",
            TableName: "Customers",
            Properties: [new TableExtendedProperty("X\u2010Y", "Hyphen"), new TableExtendedProperty("XY", "Base")],
            IsCaseSensitive: false,
            CollationName: "SQL_Latin1_General_CP1_CI_AS",
            CollationLcid: enUsLcid,
            CollationComparisonStyle: ciAsStyle));

        // Add U+2011 (non-breaking hyphen), which Linux ICU equates with U+2010, but SQL Server treats as distinct.
        var distinctRow = model.Rows[^1];
        distinctRow.Name = "X\u2011Y";
        distinctRow.Value = "NonBreakingHyphen";

        // Local checkDuplicates: false does not block; server reports no duplicate.
        Assert.Null(model.Validate(k => k, checkDuplicates: false));
        IReadOnlyList<string>? capturedNames = null;
        int capturedFirstNew = -1;
        var allowSession = new StubApplySession(
            _ => { },
            onFindDuplicate: (names, firstNew, _) =>
            {
                capturedNames = names;
                capturedFirstNew = firstNew;
                return null;
            });

        var token = TestContext.Current.CancellationToken;
        Assert.Null(await model.ValidateDuplicatesOnServerAsync(allowSession, k => k, token));
        Assert.Equal(["X\u2010Y", "XY", "X\u2011Y"], capturedNames);
        Assert.Equal(2, capturedFirstNew);

        // Add U+1E9E (sharp S), which SQL Server equates with XY on SQL_Latin1_General_CP1_CI_AS.
        var dupRow = model.Rows[^1];
        dupRow.Name = "X\u1E9EY";
        dupRow.Value = "SharpS";

        var rejectSession = new StubApplySession(
            _ => { },
            onFindDuplicate: (_, _, _) => 3);

        var serverError = await model.ValidateDuplicatesOnServerAsync(rejectSession, k => k, token);
        Assert.NotNull(serverError);
        Assert.Same(dupRow, serverError.Row);
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", serverError.Message);
        Assert.Equal(TableExtendedPropertyField.Name, serverError.Field);
    }

    [Fact]
    public async Task DLG006_ExtendedPropertiesValidateDuplicatesOnServerChecksSingleNewRowAndPassesDeletedCatalogExclusions()
    {
        var token = TestContext.Current.CancellationToken;

        // 1. Single new row on an initially empty table must still query the server catalog.
        var emptyModel = new TablePropertiesExtendedPropertiesModel();
        emptyModel.Load(new TableExtendedPropertiesData("Sales", "dbo", "Customers", []));

        var singleNew = emptyModel.Rows[^1];
        singleNew.Name = "Owner";
        singleNew.Value = "TeamA";

        IReadOnlyList<string>? capturedNames = null;
        int capturedFirstNew = -1;
        IReadOnlyList<string>? capturedExcluded = null;
        var concurrentDupSession = new StubApplySession(
            _ => { },
            onFindDuplicate: (names, firstNew, excluded) =>
            {
                capturedNames = names;
                capturedFirstNew = firstNew;
                capturedExcluded = excluded;
                return 0;
            });

        var concurrentError = await emptyModel.ValidateDuplicatesOnServerAsync(concurrentDupSession, k => k, token);
        Assert.NotNull(concurrentError);
        Assert.Same(singleNew, concurrentError.Row);
        Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", concurrentError.Message);
        Assert.Equal(TableExtendedPropertyField.Name, concurrentError.Field);
        Assert.Equal(["Owner"], capturedNames);
        Assert.Equal(0, capturedFirstNew);
        Assert.NotNull(capturedExcluded);
        Assert.Empty(capturedExcluded);

        // 2. Deleting an existing property queues it for exclusion from the server catalog check.
        var loadedModel = new TablePropertiesExtendedPropertiesModel();
        loadedModel.Load(new TableExtendedPropertiesData(
            "Sales",
            "dbo",
            "Customers",
            [new TableExtendedProperty("Owner", "Old"), new TableExtendedProperty("KeepMe", "Stay")]));

        loadedModel.SelectedRow = loadedModel.Rows[0];
        Assert.True(loadedModel.DeleteSelected());

        var replacementRow = loadedModel.Rows[^1];
        replacementRow.Name = "owner";
        replacementRow.Value = "New";

        var allowReplacementSession = new StubApplySession(
            _ => { },
            onFindDuplicate: (names, firstNew, excluded) =>
            {
                capturedNames = names;
                capturedFirstNew = firstNew;
                capturedExcluded = excluded;
                return null;
            });

        Assert.Null(await loadedModel.ValidateDuplicatesOnServerAsync(allowReplacementSession, k => k, token));
        Assert.Equal(["KeepMe", "owner"], capturedNames);
        Assert.Equal(1, capturedFirstNew);
        Assert.Equal(["Owner"], capturedExcluded);
    }

    private sealed class StubApplySession(
        Action<string> onBatch,
        Func<IReadOnlyList<string>, int, IReadOnlyList<string>?, int?>? onFindDuplicate = null) : ITablePropertiesSession
    {
        public Task<TableGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TableStorageProperties> LoadStorageAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TableChangeTrackingProperties> LoadChangeTrackingAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TableExtendedPropertiesData> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int?> FindDuplicateExtendedPropertyIndexAsync(
            IReadOnlyList<string> names,
            int firstNewIndex,
            IReadOnlyList<string>? excludedCatalogNames = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(onFindDuplicate is not null
                ? onFindDuplicate(names, firstNewIndex, excludedCatalogNames)
                : TablePropertiesExtendedPropertiesModel.FindDuplicateNameIndex(names, firstNewIndex));

        public Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
        {
            foreach (var batch in batches)
                onBatch(batch);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public void DLG006_8_CombinedBuildBatchesReturnsEmptyWhenNoChangesAndSingleUseWhenChanged()
    {
        var general = new TablePropertiesGeneralModel();
        general.Load(SampleGeneral);

        var changeTracking = new TablePropertiesChangeTrackingModel();
        changeTracking.Load(new TableChangeTrackingProperties(true, true, false, false));

        var extended = new TablePropertiesExtendedPropertiesModel();
        extended.Load(new TableExtendedPropertiesData("Sales", "dbo", "Customers", []));

        // No changes -> empty batches, null script
        var emptyBatches = TablePropertiesModel.BuildBatches(general, changeTracking, extended);
        Assert.Empty(emptyBatches);
        Assert.Null(TablePropertiesModel.FormatScript(emptyBatches));

        // Edit all three
        general.LockEscalation = TablePropertiesGeneralModel.LockEscalationAuto;
        changeTracking.IsEnabled = true;
        changeTracking.TrackColumnsUpdated = true;
        extended.Rows[^1].Name = "MS_Description";
        extended.Rows[0].Value = "Primary customer table";

        var batches = TablePropertiesModel.BuildBatches(general, changeTracking, extended);
        Assert.Equal(4, batches.Count);
        Assert.Equal("USE [Sales];", batches[0]);
        Assert.Equal("ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);", batches[1]);
        Assert.Equal("ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);", batches[2]);
        Assert.Equal(
            "EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Primary customer table', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';",
            batches[3]);
    }
}
