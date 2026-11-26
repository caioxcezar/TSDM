using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerTableChildrenTests
{
    [Fact]
    public void OE002_6_7_ColumnLabelsIncludeSqlTypeAndNullabilityInOrdinalOrder()
    {
        var nullableName = new ColumnCatalogEntry("AName", 2, "nvarchar", null, 100, 0, 0,
            IsTypedXml: false, IsNullable: true, IsPrimaryKey: false, IsForeignKey: false, IsComputed: false);
        var primaryKey = nullableName with
        {
            Name = "ZId",
            Ordinal = 1,
            TypeName = "int",
            MaxLength = 4,
            IsNullable = false,
            IsPrimaryKey = true
        };

        var columns = ObjectExplorerTableChildren.CreateColumns([nullableName, primaryKey]).ToArray();

        Assert.Equal(["ZId (PK, int, not null)", "AName (nvarchar(50), null)"], columns.Select(column => column.Text));
        Assert.Equal(ObjectExplorerNodeKind.PrimaryKeyColumn, columns[0].Kind);
        Assert.Equal(ObjectExplorerNodeKind.Column, columns[1].Kind);
    }

    [Fact]
    public void OE002_5_TableTriggersSortCaseInsensitivelyAndMapDisabledState()
    {
        var entries = new[]
        {
            new TriggerCatalogEntry("TR_Order_Update", 102, IsDisabled: true),
            new TriggerCatalogEntry("tr_order_delete", 103, IsDisabled: false),
            new TriggerCatalogEntry("TR_Order_Insert", 101, IsDisabled: false)
        };

        var nodes = ObjectExplorerTableChildren.CreateTriggers(entries, "Sales", "dbo").ToArray();

        Assert.Equal(["tr_order_delete", "TR_Order_Insert", "TR_Order_Update"], nodes.Select(node => node.Text));
        Assert.Equal(
            [ObjectExplorerNodeKind.Trigger, ObjectExplorerNodeKind.Trigger, ObjectExplorerNodeKind.DisabledTrigger],
            nodes.Select(node => node.Kind));
        Assert.All(nodes, node =>
        {
            Assert.Equal("Sales", node.DatabaseName);
            Assert.Equal("dbo", node.SchemaName);
            Assert.Equal(node.Text, node.ObjectName);
        });
        Assert.Equal(102, nodes[2].ObjectId);
    }

    [Fact]
    public void OE002_5_TableIndexesFormatLabelsSortCaseInsensitivelyAndMapIcons()
    {
        var entries = new[]
        {
            new IndexCatalogEntry("UQ_Customer_Email", 2, 2, "NONCLUSTERED", IsUnique: true, IsPrimaryKey: false, IsUniqueConstraint: true, IsDisabled: false),
            new IndexCatalogEntry("PK_Customer", 1, 1, "CLUSTERED", IsUnique: true, IsPrimaryKey: true, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("IX_Customer_Status", 3, 2, "NONCLUSTERED", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: true),
            new IndexCatalogEntry("ix_customer_name", 4, 2, "NONCLUSTERED", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("CCI_Customer", 5, 5, "CLUSTERED COLUMNSTORE", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("NCCI_Customer", 6, 6, "NONCLUSTERED COLUMNSTORE", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("IX_Customer_UniqueClustered", 7, 1, "CLUSTERED", IsUnique: true, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("IX_Customer_NonUniqueClustered", 8, 1, "CLUSTERED", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("PXML_Customer", 9, 3, "XML", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("SIX_Customer", 10, 4, "SPATIAL", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("HIX_Customer", 11, 7, "NONCLUSTERED HASH", IsUnique: true, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
            new IndexCatalogEntry("VIX_Customer", 12, 8, "VECTOR", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false)
        };

        var nodes = ObjectExplorerTableChildren.CreateIndexes(entries, "Sales", "dbo").ToArray();

        Assert.Equal(
            [
                "CCI_Customer (Clustered, Columnstore)",
                "HIX_Customer (Unique, Non-Clustered, Hash)",
                "ix_customer_name (Non-Unique, Non-Clustered)",
                "IX_Customer_NonUniqueClustered (Non-Unique, Clustered)",
                "IX_Customer_Status (Non-Unique, Non-Clustered)",
                "IX_Customer_UniqueClustered (Unique, Clustered)",
                "NCCI_Customer (Non-Clustered, Columnstore)",
                "PK_Customer (Clustered)",
                "PXML_Customer (XML)",
                "SIX_Customer (Spatial)",
                "UQ_Customer_Email (Unique, Non-Clustered)",
                "VIX_Customer (VECTOR)"
            ],
            nodes.Select(node => node.Text));

        Assert.Equal(ObjectExplorerNodeKind.ColumnStoreIndex, nodes.Single(n => n.ObjectName == "CCI_Customer").Kind);
        Assert.Equal(ObjectExplorerNodeKind.ColumnStoreIndex, nodes.Single(n => n.ObjectName == "NCCI_Customer").Kind);
        Assert.Equal(ObjectExplorerNodeKind.ClusteredIndex, nodes.Single(n => n.ObjectName == "PK_Customer").Kind);
        Assert.Equal(ObjectExplorerNodeKind.DisabledIndex, nodes.Single(n => n.ObjectName == "IX_Customer_Status").Kind);
        Assert.Equal(ObjectExplorerNodeKind.Index, nodes.Single(n => n.ObjectName == "UQ_Customer_Email").Kind);
        Assert.Equal(ObjectExplorerNodeKind.Index, nodes.Single(n => n.ObjectName == "ix_customer_name").Kind);
        Assert.Equal("ObjectExplorerIndexClustered", nodes.Single(n => n.ObjectName == "PK_Customer").LabelKey);
        Assert.Equal("ObjectExplorerIndexUniqueNonClustered", nodes.Single(n => n.ObjectName == "UQ_Customer_Email").LabelKey);
        Assert.Equal("ObjectExplorerIndexNonUniqueNonClustered", nodes.Single(n => n.ObjectName == "ix_customer_name").LabelKey);
    }

    [Fact]
    public void OE002_5_TableStatisticsSortCaseInsensitivelyAndUseStatisticsIcon()
    {
        var entries = new[]
        {
            new StatisticsCatalogEntry("ST_Order_Total", 3),
            new StatisticsCatalogEntry("_WA_Sys_00000002_12345678", 2),
            new StatisticsCatalogEntry("PK_Order", 1)
        };

        var nodes = ObjectExplorerTableChildren.CreateStatistics(entries, "Sales", "dbo").ToArray();

        Assert.Equal(["PK_Order", "ST_Order_Total", "_WA_Sys_00000002_12345678"], nodes.Select(node => node.Text));
        Assert.All(nodes, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Statistics, node.Kind);
            Assert.Equal("Sales", node.DatabaseName);
            Assert.Equal("dbo", node.SchemaName);
            Assert.Equal(node.Text, node.ObjectName);
        });
    }
}
