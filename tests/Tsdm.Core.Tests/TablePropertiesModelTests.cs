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
}
