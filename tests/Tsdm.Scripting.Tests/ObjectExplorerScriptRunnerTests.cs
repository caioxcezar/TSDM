using Tsdm.Core;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.Scripting.Tests;

public class ObjectExplorerScriptRunnerTests
{
    [Fact]
    public void ToSmoFamilyMapsEveryScriptAsObjectType()
    {
        foreach (var type in Enum.GetValues<ScriptAsObjectType>())
        {
            var expected = Enum.Parse<SmoObjectFamily>(type.ToString());
            Assert.Equal(expected, ObjectExplorerScriptRunner.ToSmoFamily(type));
        }
    }

    [Fact]
    public void ToSmoTargetPreservesDatabaseSchemaObjectAndParentMetadata()
    {
        var request = new ScriptAsRequest(
            ScriptAsObjectType.Trigger,
            DatabaseName: "Sales",
            ObjectName: "tr_Audit",
            ParentSchemaName: "dbo",
            ParentObjectName: "Orders");

        var target = ObjectExplorerScriptRunner.ToSmoTarget(request);

        Assert.Equal(SmoObjectFamily.Trigger, target.Family);
        Assert.Equal("Sales", target.DatabaseName);
        Assert.Equal("tr_Audit", target.ObjectName);
        Assert.Equal("dbo", target.ParentSchemaName);
        Assert.Equal("Orders", target.ParentObjectName);
        Assert.Equal("dbo.Orders.tr_Audit", target.DisplayName);
    }
}
