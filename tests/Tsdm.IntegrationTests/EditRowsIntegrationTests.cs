using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class EditRowsIntegrationTests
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
    public async Task OE007_04_08_09_10_13_SqlEditRowsSessionUpdatesValidatesNullsAndDetectsConflicts(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var tableName = $"tsdm_edit_o36_{Guid.NewGuid():N}";
        var escaped = ObjectExplorerCommands.EscapeBracketIdentifier(tableName);

        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{escaped} (
                    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    Name nvarchar(50) NOT NULL,
                    Location nvarchar(50) NULL,
                    Score int NOT NULL CONSTRAINT [CK_{tableName}_Score] CHECK (Score >= 0),
                    DisplayLabel AS (Name + N' (' + ISNULL(Location, N'none') + N')'),
                    RowVer rowversion NOT NULL
                );
                INSERT INTO dbo.{escaped} (Name, Location, Score)
                VALUES (N'Orlando', N'Australia', 10),
                       (N'Keith', N'India', 20);
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);

            await using var editSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", tableName, ct);
            Assert.NotNull(editSession);

            // OE-007 #9: Metadata discovers PK and marks identity, computed, and rowversion columns read-only.
            var metadata = await editSession.LoadMetadataAsync(ct);
            Assert.Equal([0], metadata.KeyColumnIndices);
            Assert.True(metadata.Columns[0].IsIdentity);
            Assert.True(metadata.Columns[0].IsReadOnly);
            Assert.False(metadata.Columns[1].IsReadOnly);
            Assert.False(metadata.Columns[2].IsReadOnly);
            Assert.True(metadata.Columns[2].IsNullable);
            Assert.True(metadata.Columns[4].IsComputed);
            Assert.True(metadata.Columns[4].IsReadOnly);
            Assert.True(metadata.Columns[5].IsRowVersion);
            Assert.True(metadata.Columns[5].IsReadOnly);

            var rows = new List<EditRowSnapshot>();
            await editSession.LoadRowsAsync(metadata, 200, rows.Add, ct);
            Assert.Equal(2, rows.Count);

            // OE-007 #4: Changing a cell updates exactly that row and re-reads computed/rowversion values.
            var updateResult = await editSession.UpdateRowAsync(
                metadata,
                rows[0],
                [new EditRowCellUpdate(1, IsNull: false, "Orlando Updated", "Orlando Updated")],
                overwriteConcurrencyConflict: false,
                ct);
            Assert.Equal(EditRowCommitOutcome.Committed, updateResult.Outcome);
            Assert.NotNull(updateResult.RefreshedRow);
            Assert.Equal("Orlando Updated", updateResult.RefreshedRow.DisplayValues[1]);
            Assert.Equal("Orlando Updated (Australia)", updateResult.RefreshedRow.DisplayValues[4]);
            rows[0] = updateResult.RefreshedRow;

            // OE-007 #8: CHECK constraint violation returns ServerError and does not modify the server row.
            var violation = await editSession.UpdateRowAsync(
                metadata,
                rows[0],
                [new EditRowCellUpdate(3, IsNull: false, -5, "-5")],
                overwriteConcurrencyConflict: false,
                ct);
            Assert.Equal(EditRowCommitOutcome.ServerError, violation.Outcome);
            Assert.Contains($"CK_{tableName}_Score", violation.ErrorMessage, StringComparison.Ordinal);

            // OE-007 #10: Setting NULL stores SQL NULL; setting "Null" stores the literal string "Null".
            var setNull = await editSession.UpdateRowAsync(
                metadata,
                rows[0],
                [new EditRowCellUpdate(2, IsNull: true, null, null)],
                overwriteConcurrencyConflict: false,
                ct);
            Assert.Equal(EditRowCommitOutcome.Committed, setNull.Outcome);
            Assert.Null(setNull.RefreshedRow!.DisplayValues[2]);
            Assert.Equal("Orlando Updated (none)", setNull.RefreshedRow.DisplayValues[4]);
            rows[0] = setNull.RefreshedRow;

            var setMixedCaseNull = await editSession.UpdateRowAsync(
                metadata,
                rows[0],
                [new EditRowCellUpdate(2, IsNull: false, "Null", "Null")],
                overwriteConcurrencyConflict: false,
                ct);
            Assert.Equal(EditRowCommitOutcome.Committed, setMixedCaseNull.Outcome);
            Assert.Equal("Null", setMixedCaseNull.RefreshedRow!.DisplayValues[2]);
            Assert.Equal("Orlando Updated (Null)", setMixedCaseNull.RefreshedRow.DisplayValues[4]);

            // OE-007 #13: Another session modifies row 2 -> optimistic concurrency detects conflict and returns current server row.
            var externalUpdate = await setup.ExecuteAsync(
                $"UPDATE dbo.{escaped} SET Name = N'Keith External' WHERE Id = 2;", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, externalUpdate.Outcome);

            var conflict = await editSession.UpdateRowAsync(
                metadata,
                rows[1],
                [new EditRowCellUpdate(1, IsNull: false, "Keith Mine", "Keith Mine")],
                overwriteConcurrencyConflict: false,
                ct);
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, conflict.Outcome);
            Assert.False(conflict.RowDeletedOnServer);
            Assert.NotNull(conflict.RefreshedRow);
            Assert.Equal("Keith External", conflict.RefreshedRow.DisplayValues[1]);

            // Overwrite commits over the other session's change.
            var overwrite = await editSession.UpdateRowAsync(
                metadata,
                rows[1],
                [new EditRowCellUpdate(1, IsNull: false, "Keith Mine", "Keith Mine")],
                overwriteConcurrencyConflict: true,
                ct);
            Assert.Equal(EditRowCommitOutcome.Committed, overwrite.Outcome);
            Assert.Equal("Keith Mine", overwrite.RefreshedRow!.DisplayValues[1]);
        }
        finally
        {
            await setup.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{escaped};", _ => { }, ct);
        }
    }
}
