using Tsdm.Core;
using Xunit;

namespace Tsdm.Scripting.Tests;

public class ScriptAssemblerTests
{
    [Fact]
    public void O26_DelimitedBatchesAreFollowedByTheBatchSeparator()
    {
        string script = ScriptAssembler.Join(["USE [Sales]", "SET ANSI_NULLS ON\r\n", "CREATE TABLE [dbo].[T]([Id] [int])"], ScriptingSettings.Default);
        Assert.Equal("USE [Sales]\nGO\n\nSET ANSI_NULLS ON\nGO\n\nCREATE TABLE [dbo].[T]([Id] [int])\nGO\n", script);
    }

    [Fact]
    public void O26_UndelimitedBatchesHaveNoSeparatorLines()
    {
        var settings = ScriptingSettings.Default with { DelimitStatements = false };
        Assert.Equal("USE [Sales]\n\nSELECT 1\n", ScriptAssembler.Join(["USE [Sales]", "SELECT 1"], settings));
    }

    [Fact]
    public void O26_CustomBatchSeparatorIsHonored()
    {
        var settings = ScriptingSettings.Default with { BatchSeparator = "RUN" };
        Assert.Equal("SELECT 1\nRUN\n", ScriptAssembler.Join(["SELECT 1"], settings));
    }

    [Fact]
    public void O26_EmptyBatchesAreSkipped()
    {
        Assert.Equal("SELECT 1\nGO\n", ScriptAssembler.Join(["", "\r\n", "SELECT 1"], ScriptingSettings.Default));
    }

    [Fact]
    public void O26_MultilineBodyKeepsInnerFormatting()
    {
        string body = "CREATE PROCEDURE p\r\nAS\r\n\r\n    -- keep\r\n    SELECT 1";
        Assert.Equal("CREATE PROCEDURE p\nAS\n\n    -- keep\n    SELECT 1\nGO\n", ScriptAssembler.Join([body], ScriptingSettings.Default));
    }
}
