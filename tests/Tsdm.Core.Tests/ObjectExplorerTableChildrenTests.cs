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
}
