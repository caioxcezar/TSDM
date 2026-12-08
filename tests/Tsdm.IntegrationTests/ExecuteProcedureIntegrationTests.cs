using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>O-22: Execute Stored Procedure reads live parameter metadata and its generated EXEC batch runs
/// on SQL Server 2017/2022/2025 (OE-004 §6.8).</summary>
public class ExecuteProcedureIntegrationTests
{
    private static async Task<ObjectExplorerSession> OpenExplorerAsync(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O22_LoadsParametersAndGeneratedExecBatchRunsWithOutputsAndReturnValue(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorerSession = await OpenExplorerAsync(port);
        var dbName = $"tsdm_o22_{Guid.NewGuid():N}";

        await using (var setup = await explorerSession.OpenQuerySessionAsync("master", ct))
            await setup.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, ct);

        try
        {
            await using (var seed = await explorerSession.OpenQuerySessionAsync(dbName, ct))
            {
                await seed.ExecuteAsync("CREATE TYPE dbo.IdList AS TABLE (Id int NOT NULL);", _ => { }, ct);
                await seed.ExecuteAsync("CREATE TYPE dbo.Phone FROM nvarchar(20) NULL;", _ => { }, ct);
                var created = await seed.ExecuteAsync("""
                    CREATE PROCEDURE dbo.[Get]]Orders]
                        @CustomerId int,
                        @From datetime = NULL,
                        @Note nvarchar(50) = N'none',
                        @Phone dbo.Phone = NULL,
                        @Items dbo.IdList READONLY,
                        @Count int OUTPUT
                    AS
                    BEGIN
                        SET @Count = @CustomerId + ISNULL(@Count, 0) + (SELECT COUNT(*) FROM @Items);
                        SELECT @Note AS Note, @Phone AS Phone, @From AS [From];
                        RETURN 7;
                    END
                    """, _ => { }, ct);
                Assert.Equal(BatchOutcome.Succeeded, created.Outcome);
            }

            var model = new ObjectExplorerModel();
            var (serverRoot, _) = model.ConnectServer(explorerSession);
            var databases = serverRoot.Children[0];
            await model.RefreshNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, c => c.DatabaseName == dbName);
            await model.RefreshNodeAsync(dbNode);
            var programmability = Assert.Single(dbNode.Children, c => c.FolderKind == ObjectExplorerFolderKind.Programmability);
            await model.RefreshNodeAsync(programmability);
            var procedures = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
            await model.RefreshNodeAsync(procedures);
            var procedure = Assert.Single(procedures.Children, c => c.ObjectName == "Get]Orders");

            var parameters = await explorerSession.LoadProcedureParametersAsync(procedure, ct);
            Assert.Equal(["@CustomerId", "@From", "@Note", "@Phone", "@Items", "@Count"], parameters.Select(p => p.Name));
            Assert.Equal(["int", "datetime", "nvarchar(50)", "[dbo].[Phone]", "[dbo].[IdList]", "int"], parameters.Select(p => p.DataType));
            Assert.Equal("nvarchar", parameters[3].BaseTypeName);
            Assert.Equal([false, false, false, false, false, true], parameters.Select(p => p.IsOutput));
            Assert.Equal([false, false, false, false, true, false], parameters.Select(p => p.IsTableType));
            Assert.Equal([false, true, true, true, false, false], parameters.Select(p => p.HasDefault));

            var rows = parameters.Select(p => new ExecuteProcedureParameterValue(p)).ToArray();
            rows[0].Value = "40";
            rows[2].Value = "O'Brien";
            rows[3].Value = "555";
            rows[5].Value = "2";
            var script = ExecuteProcedureScript.Build(procedure.DatabaseName, procedure.SchemaName, procedure.ObjectName!, rows);
            Assert.Contains("EXEC @return_value = [dbo].[Get]]Orders]", script, StringComparison.Ordinal);

            await using var querySession = await explorerSession.OpenQuerySessionAsync("master", ct);
            var columns = new List<string>();
            var cells = new List<string?>();
            foreach (var batch in BatchSplitter.Split(script))
            {
                var result = await querySession.ExecuteAsync(batch.Text, ev =>
                {
                    if (ev is BatchEvent.Columns cols)
                        columns.AddRange(cols.Items.Select(c => c.Name));
                    else if (ev is BatchEvent.Row row)
                        cells.AddRange(row.Cells);
                }, ct);
                Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
            }

            Assert.Equal(["Note", "Phone", "From", "@Count", "Return Value"], columns);
            Assert.Equal(["O'Brien", "555", null, "42", "7"], cells);
        }
        finally
        {
            await using var cleanup = await explorerSession.OpenQuerySessionAsync("master", ct);
            SqlPools.ClearBeforeRollbackImmediate();
            await cleanup.ExecuteAsync($"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """, _ => { }, ct);
        }
    }
}
