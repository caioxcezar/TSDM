using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>D-36: Generate Scripts result assembly (DLG-009 §7, OE-006 §9).</summary>
public class GenerateScriptsGenerationTests
{
    [Fact]
    public void D36_ToScriptJoinsBatchesInOrderWithBatchSeparator()
    {
        var result = new GenerateScriptsGenerationResult("Shop",
        [
            new(GenerateScriptsUnitKind.DatabaseContext, "Database", null, "Shop", ["USE [Shop]"]),
            new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers", ["SET ANSI_NULLS ON", "\r\nCREATE TABLE [dbo].[Customers] (\r\n  [Id] int\r\n)\r\n"]),
            new(GenerateScriptsUnitKind.Object, "View", "dbo", "Empty", ["  "])
        ]);

        Assert.Equal(
            "USE [Shop]\nGO\n\nSET ANSI_NULLS ON\nGO\n\nCREATE TABLE [dbo].[Customers] (\n  [Id] int\n)\nGO\n",
            result.ToScript());
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void D36_FailedUnitMarksResultAsHavingErrors()
    {
        var unit = new GenerateScriptsUnit(GenerateScriptsUnitKind.Object, "StoredProcedure", "dbo", "uspSecret", [], "Encrypted");
        var result = new GenerateScriptsGenerationResult("Shop", [unit]);

        Assert.True(unit.Failed);
        Assert.Equal("dbo.uspSecret", unit.DisplayName);
        Assert.True(result.HasErrors);
        Assert.Equal(string.Empty, result.ToScript());
    }
}
