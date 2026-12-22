using Tsdm.Core;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.Scripting.Tests;

/// <summary>Issue #575: Streamed DataOnly replay produces the exact same SQL as materialized replay.</summary>
public sealed class GenerateScriptsDataReplayStreamingTests
{
    [Theory]
    [InlineData(GenerateScriptsDropAndCreate.ScriptCreate)]
    [InlineData(GenerateScriptsDropAndCreate.ScriptDrop)]
    [InlineData(GenerateScriptsDropAndCreate.ScriptDropAndCreate)]
    public void DLG009_7_StreamedDataOnlyReplayMatchesMaterializedOutput(GenerateScriptsDropAndCreate mode)
    {
        var units = new List<GenerateScriptsUnit>
        {
            new(GenerateScriptsUnitKind.DatabaseContext, "Database", null, "Shop", ["USE [Shop]"]),
            new(GenerateScriptsUnitKind.Object, "Table", "dbo", "O'Brien",
            [
                "SET IDENTITY_INSERT [dbo].[O'Brien] ON",
                "INSERT [dbo].[O'Brien] ([Id], [Name]) VALUES (1, N'Alice''s')\nINSERT [dbo].[O'Brien] ([Id], [Name]) VALUES (2, N'Bob')",
                "SET IDENTITY_INSERT [dbo].[O'Brien] OFF"
            ])
        };
        var options = new GenerateScriptsOptionsSnapshot(
            GenerateScriptsTargetKind.ScriptFile,
            GenerateScriptsFileMode.SingleFile,
            "script.sql",
            OverwriteExistingFile: true,
            GenerateScriptsFileEncoding.Utf8,
            new GenerateScriptsAdvancedOptions
            {
                ScriptDropAndCreate = mode,
                TypesOfDataToScript = GenerateScriptsDataTypes.DataOnly,
                ContinueScriptingOnError = false
            },
            GenerateScriptsSourceTargetInfo.Default);
        var configuration = GenerateScriptsOptionsMapper.ToSmo(options);

        var materialized = new GenerateScriptsGenerationResult("Shop", units)
        {
            ReplayUnits = GenerateScriptsDataReplay.BuildOutput(units, configuration)
        }.ToScript();

        using var sink = new GenerateScriptsInMemorySink();
        var header = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "O'Brien");
        sink.BeginPlan([header]);
        sink.SetDatabaseContext("Shop", "USE [Shop]");
        bool removesRows = mode != GenerateScriptsDropAndCreate.ScriptCreate;
        GenerateScriptsDataReplay.WriteReplayHeader(
            sink,
            header,
            [SmoTemplateGenerator.QuoteObjectName("dbo", "O'Brien")],
            removesRows);
        Assert.True(GenerateScriptsDataReplay.WriteReplayStep(sink, units[1].Batches, CancellationToken.None));
        GenerateScriptsDataReplay.WriteReplayFooter(sink);
        sink.CompleteUnit(header);

        Assert.Equal(materialized, sink.GetText());
    }
}
