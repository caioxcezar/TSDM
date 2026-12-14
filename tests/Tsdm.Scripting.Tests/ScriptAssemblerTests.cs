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

    [Fact]
    public void OE006_7_3_ConcatenateSeparatesScriptsWithGoInOrderWithoutDuplicatingTrailingSeparator()
    {
        string first = "USE [Sales]\nGO\n\nCREATE TABLE [dbo].[Orders]([Id] [int])\nGO\n";
        string second = "USE [Sales]\nGO\n\nCREATE TABLE [dbo].[Customer]([Id] [int])\nGO\n";
        string third = "USE [Sales]\nGO\n\nCREATE TABLE [dbo].[AuditLog]([Id] [int])\nGO\n";

        string combined = ScriptAssembler.Concatenate([first, second, third], ScriptingSettings.Default);

        Assert.Equal(
            "USE [Sales]\nGO\n\nCREATE TABLE [dbo].[Orders]([Id] [int])\nGO\n\n" +
            "USE [Sales]\nGO\n\nCREATE TABLE [dbo].[Customer]([Id] [int])\nGO\n\n" +
            "USE [Sales]\nGO\n\nCREATE TABLE [dbo].[AuditLog]([Id] [int])\nGO\n",
            combined);
        Assert.DoesNotContain("GO\nGO", combined, StringComparison.Ordinal);
    }

    [Fact]
    public void OE006_7_3_ConcatenateInsertsBatchSeparatorWhenScriptsLackTrailingGo()
    {
        string combined = ScriptAssembler.Concatenate(
            ["CREATE TABLE [dbo].[A](Id int)", "CREATE TABLE [dbo].[B](Id int)"],
            ScriptingSettings.Default);

        Assert.Equal("CREATE TABLE [dbo].[A](Id int)\nGO\n\nCREATE TABLE [dbo].[B](Id int)", combined);

        var custom = ScriptingSettings.Default with { BatchSeparator = "RUN" };
        Assert.Equal(
            "SELECT 1\nRUN\n\nSELECT 2",
            ScriptAssembler.Concatenate(["SELECT 1", "", "SELECT 2"], custom));
    }
}
