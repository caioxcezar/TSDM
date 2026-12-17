using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TableDesignerIndexTests
{
    [Fact]
    public void D33_RevertingAnIndexDialogPrimaryKeyEditRestoresTheGridKey()
    {
        var model = TableDesignerModel.OpenExisting("srv", "Sales", "dbo", "Customers",
            new([new("OriginalId", "int", AllowNulls: false), new("AlternateId", "int", AllowNulls: false)],
                [], "PK_Customers", ["OriginalId"]));
        var original = new TableDesignerIndexDefinition("PK_Customers", [new("OriginalId")],
            IsPrimaryKey: true, IsUnique: true, IsClustered: true);
        var draft = original with { Columns = [new("AlternateId")] };
        model.SetIndexChanges([new(original, draft)], []);
        Assert.Equal("AlternateId", Assert.Single(model.PrimaryKeyColumns).ColumnName);

        model.SetIndexChanges([], []);
        Assert.Equal("OriginalId", Assert.Single(model.PrimaryKeyColumns).ColumnName);
        Assert.Empty(TableDesignerScript.PlanChanges(model).Batches);
    }
}
