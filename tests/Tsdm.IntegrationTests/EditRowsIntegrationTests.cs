using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class EditRowsIntegrationTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task OE007_06_InsertReadbackFollowsIdentityOrReloadsWhenTriggerReusesPrimaryKey(bool useView, bool hasIdentity)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(15422);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        string suffix = Guid.NewGuid().ToString("N");
        string table = $"tsdm_o37_insert_{suffix}";
        string view = $"tsdm_o37_insert_view_{suffix}";
        try
        {
            string identity = hasIdentity ? "Id int IDENTITY, " : "";
            await ExecuteAsync(setup, $"CREATE TABLE dbo.[{table}] ({identity}NaturalId int PRIMARY KEY, Name nvarchar(30) NOT NULL);", ct);
            await ExecuteAsync(setup, $"""
                CREATE TRIGGER dbo.[tsdm_o37_insert_trigger_{suffix}] ON dbo.[{table}] AFTER INSERT AS
                BEGIN
                    UPDATE target SET NaturalId = target.NaturalId + 1 FROM dbo.[{table}] AS target
                    JOIN inserted ON target.NaturalId = inserted.NaturalId;
                    INSERT INTO dbo.[{table}] (NaturalId, Name) SELECT NaturalId, N'Companion' FROM inserted;
                END;
                """, ct);
            string generatedId = hasIdentity ? "Id AS GeneratedId, " : "";
            await ExecuteAsync(setup, $"CREATE VIEW dbo.[{view}] AS SELECT {generatedId}NaturalId, Name FROM dbo.[{table}];", ct);

            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", useView ? view : table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            int keyIndex = hasIdentity ? 1 : 0;
            var inserted = await session.InsertRowAsync(metadata, [new(keyIndex, false, 10, "10"), new(keyIndex + 1, false, "Draft", "Draft")], ct);
            Assert.True(inserted.Outcome == EditRowCommitOutcome.Committed, inserted.ErrorMessage);
            if (hasIdentity)
                Assert.Equal(new object?[] { 1, 11, "Draft" }, inserted.RefreshedRow!.OriginalValues);
            else
            {
                Assert.Null(inserted.RefreshedRow);
                List<EditRowSnapshot> rows = [];
                await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
                Assert.Contains(rows, row => Equals(row.OriginalValues[0], 11) && Equals(row.OriginalValues[1], "Draft"));
            }
        }
        finally
        {
            await ExecuteAsync(setup, $"DROP VIEW IF EXISTS dbo.[{view}]; DROP TABLE IF EXISTS dbo.[{table}];", ct);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OE007_07_12_DeleteTriggerThatLeavesSelectedRowRollsBackTheSelection(bool keyed)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(15422);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        string suffix = Guid.NewGuid().ToString("N");
        string table = $"tsdm_o37_delete_{suffix}";
        string trigger = $"tsdm_o37_delete_trigger_{suffix}";
        try
        {
            string key = keyed ? " PRIMARY KEY" : "";
            await ExecuteAsync(setup, $"""
                CREATE TABLE dbo.[{table}] (Id int NOT NULL{key}, Name nvarchar(20) COLLATE Latin1_General_100_CI_AS NULL);
                INSERT INTO dbo.[{table}] VALUES (1, N'lower'), (2, NULL), (3, N'delete');
                """, ct);
            if (!keyed)
                await ExecuteAsync(setup, $"INSERT INTO dbo.[{table}] VALUES (1, N'LOWER');", ct);
            await ExecuteAsync(setup, $"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.[{table}] INSTEAD OF DELETE AS
                BEGIN
                    DELETE target FROM dbo.[{table}] AS target JOIN deleted ON deleted.Id = target.Id
                    WHERE deleted.Id <> 2;
                END;
                """, ct);

            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            List<EditRowSnapshot> rows = [];
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var selected = rows.Where(row => !Equals(row.OriginalValues[1], "LOWER"))
                .OrderBy(row => (int)row.OriginalValues[0]!).ToArray();
            var rejected = await session.DeleteRowsAsync(metadata, selected, ct);
            Assert.Equal(EditRowCommitOutcome.ServerError, rejected.Result.Outcome);
            Assert.Equal(1, rejected.FailedRowIndex);
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            int[] expected = keyed ? [1, 2, 3] : [1, 1, 2, 3];
            Assert.Equal(expected, rows.Select(row => (int)row.OriginalValues[0]!).Order());

            await ExecuteAsync(setup, $"DROP TRIGGER dbo.[{trigger}];", ct);
            Assert.Equal(EditRowCommitOutcome.Committed, (await session.DeleteRowsAsync(metadata, selected, ct)).Result.Outcome);
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            if (keyed)
                Assert.Empty(rows);
            else
                Assert.Equal("LOWER", Assert.Single(rows).OriginalValues[1]);
        }
        finally
        {
            await ExecuteAsync(setup, $"DROP TABLE IF EXISTS dbo.[{table}];", ct);
        }
    }

    [Fact]
    public async Task OE007_07_12_SelfReferencingSelectionDeletesTogetherAndIdentifiesAnUnselectedReference()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(15422);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        string table = $"tsdm_o37_self_{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE TABLE dbo.[{table}] (Id int PRIMARY KEY, ParentId int NULL REFERENCES dbo.[{table}](Id));
                INSERT INTO dbo.[{table}] VALUES (1, NULL), (2, 1), (3, 2);
                """, ct);

            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            List<EditRowSnapshot> rows = [];
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var parentFirst = rows.OrderBy(row => (int)row.OriginalValues[0]!).ToArray();
            var rejected = await session.DeleteRowsAsync(metadata, parentFirst[..2], ct);
            Assert.Equal(EditRowCommitOutcome.ServerError, rejected.Result.Outcome);
            Assert.Equal(1, rejected.FailedRowIndex);
            Assert.Contains(rejected.Result.Errors!, error => error.Server?.Number == 547);

            var deleted = await session.DeleteRowsAsync(metadata, parentFirst, ct);
            Assert.True(deleted.Result.Outcome == EditRowCommitOutcome.Committed, deleted.Result.ErrorMessage);
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.Empty(rows);
        }
        finally
        {
            await ExecuteAsync(setup, $"DROP TABLE IF EXISTS dbo.[{table}];", ct);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task OE007_12_DeleteNamesTheBlockedRowWhenTheForeignKeyCannotBeRead(bool useView, bool restrictChild)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var admin = await OpenExplorerAsync(15422);
        await using var setup = await admin.OpenQuerySessionAsync("tempdb", ct);
        string suffix = Guid.NewGuid().ToString("N");
        string parent = $"tsdm_o37_parent_{suffix}";
        string child = $"tsdm_o37_child_{suffix}";
        string view = $"tsdm_o37_view_{suffix}";
        string login = $"tsdm_o37_editor_{suffix}";
        string password = $"Tsdm!{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE TABLE dbo.[{parent}] (Id int PRIMARY KEY, Code int NOT NULL UNIQUE);
                CREATE TABLE dbo.[{child}] (Code int NOT NULL REFERENCES dbo.[{parent}](Code));
                INSERT INTO dbo.[{parent}] VALUES (1, 81), (2, 82), (3, 83);
                INSERT INTO dbo.[{child}] VALUES (82);
                """, ct);
            await ExecuteAsync(setup, $"CREATE VIEW dbo.[{view}] AS SELECT Id AS GridId FROM dbo.[{parent}];", ct);
            string target = useView ? view : parent;
            if (restrictChild)
            {
                await ExecuteAsync(setup, $"""
                    CREATE LOGIN [{login}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;
                    CREATE USER [{login}] FOR LOGIN [{login}];
                    GRANT SELECT, DELETE ON dbo.[{target}] TO [{login}];
                    DENY SELECT ON dbo.[{child}] TO [{login}];
                    """, ct);
            }

            await using var editor = restrictChild ? await OpenExplorerAsync(15422, login, password) : null;
            await using var session = await (editor ?? admin).OpenEditRowsSessionAsync("tempdb", "dbo", target, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            List<EditRowSnapshot> rows = [];
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var selection = rows.OrderBy(row => Assert.IsType<int>(row.OriginalValues[0])).ToArray();
            Assert.Equal(3, selection.Length);

            var result = await session.DeleteRowsAsync(metadata, selection, ct);
            Assert.Equal(EditRowCommitOutcome.ServerError, result.Result.Outcome);
            Assert.Contains(result.Result.Errors!, error => error.Server?.Number == 547);
            Assert.Equal(1, result.FailedRowIndex);

            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.Equal([1, 2, 3], rows.Select(row => Assert.IsType<int>(row.OriginalValues[0])).Order());
        }
        finally
        {
            await ExecuteAsync(setup, $"""
                DROP VIEW IF EXISTS dbo.[{view}];
                DROP TABLE IF EXISTS dbo.[{child}], dbo.[{parent}];
                DROP USER IF EXISTS [{login}];
                IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                """, ct);
        }
    }

    private static async Task ExecuteAsync(IQuerySession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, cancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static async Task<ObjectExplorerSession> OpenExplorerAsync(int port, string login = "sa", string? password = null)
    {
        password ??= Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), login)
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: login == "sa"),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_06_07_11_12_14_SqlSessionInsertsAndDeletesWithConcurrencyProtection(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        string suffix = Guid.NewGuid().ToString("N");
        string table = $"tsdm_o37_{suffix}";
        string child = $"tsdm_o37_child_{suffix}";
        string keyless = $"tsdm_o37_keyless_{suffix}";
        string trigger = $"tsdm_o37_trigger_{suffix}";
        string view = $"tsdm_o37_view_{suffix}";
        try
        {
            await ExecuteAsync($"""
                CREATE TABLE dbo.[{table}] (
                    Id int IDENTITY(100,1) PRIMARY KEY,
                    Name nvarchar(30) NOT NULL DEFAULT N'Default',
                    Note nvarchar(30) NULL DEFAULT N'Default note',
                    Label AS UPPER(Name));
                CREATE TABLE dbo.[{child}] (ParentId int NOT NULL REFERENCES dbo.[{table}](Id));
                CREATE TABLE dbo.[{keyless}] (Name nvarchar(30) NULL);
                INSERT INTO dbo.[{keyless}] VALUES (N'Duplicate'), (N'Duplicate');
                """);
            await ExecuteAsync($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.[{table}] AFTER INSERT AS
                BEGIN
                    SELECT N'Diagnostic result from trigger' AS Diagnostic;
                    UPDATE target SET Name = CONCAT(N'Trigger ', target.Name)
                    FROM dbo.[{table}] AS target JOIN inserted ON inserted.Id = target.Id;
                END;
                """);

            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            var first = await session.InsertRowAsync(metadata, [], ct);
            Assert.True(first.Outcome == EditRowCommitOutcome.Committed, first.ErrorMessage);
            Assert.Equal(new object?[] { 100, "Trigger Default", "Default note", "TRIGGER DEFAULT" },
                first.RefreshedRow!.OriginalValues);
            var second = await session.InsertRowAsync(metadata,
                [new(1, false, "Second", "Second"), new(2, true, null, null)], ct);
            Assert.True(second.Outcome == EditRowCommitOutcome.Committed, second.ErrorMessage);
            Assert.Equal(new object?[] { 101, "Trigger Second", null, "TRIGGER SECOND" },
                second.RefreshedRow!.OriginalValues);
            var third = await session.InsertRowAsync(metadata, [new(1, false, "Third", "Third")], ct);
            Assert.True(third.Outcome == EditRowCommitOutcome.Committed, third.ErrorMessage);

            await ExecuteAsync($"INSERT INTO dbo.[{child}] VALUES (101);");
            var rejected = await session.DeleteRowsAsync(metadata, [first.RefreshedRow, second.RefreshedRow, third.RefreshedRow!], ct);
            Assert.Equal(EditRowCommitOutcome.ServerError, rejected.Result.Outcome);
            Assert.Equal(1, rejected.FailedRowIndex);
            Assert.Contains(rejected.Result.Errors!, error => error.Server?.Number == 547);
            var persisted = new List<EditRowSnapshot>();
            await session.LoadRowsAsync(metadata, 0, persisted.Add, ct);
            Assert.Equal(new[] { 100, 101, 102 }, persisted.Select(row => Assert.IsType<int>(row.OriginalValues[0])).Order());

            // A concurrent edit aborts deletion of the entire selection.
            await ExecuteAsync($"UPDATE dbo.[{table}] SET Note = N'Changed' WHERE Id = 101;");
            var stale = await session.DeleteRowsAsync(metadata, [first.RefreshedRow, second.RefreshedRow], ct);
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, stale.Result.Outcome);
            Assert.Equal(1, stale.FailedRowIndex);
            Assert.False(stale.Result.RowDeletedOnServer);
            Assert.Equal("Changed", stale.Result.RefreshedRow!.OriginalValues[2]);

            await ExecuteAsync($"DELETE FROM dbo.[{child}]; UPDATE dbo.[{table}] SET Note = N'Also changed' WHERE Id = 102;");
            EditRowSnapshot[] selection = [first.RefreshedRow, second.RefreshedRow, third.RefreshedRow!];
            var secondConflict = await session.DeleteRowsAsync(metadata, selection, ct, new HashSet<int> { 1 });
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, secondConflict.Result.Outcome);
            Assert.Equal(2, secondConflict.FailedRowIndex);
            Assert.Equal("Also changed", secondConflict.Result.RefreshedRow!.OriginalValues[2]);
            persisted.Clear();
            await session.LoadRowsAsync(metadata, 0, persisted.Add, ct);
            Assert.Equal(new[] { 100, 101, 102 }, persisted.Select(row => Assert.IsType<int>(row.OriginalValues[0])).Order());

            var deleted = await session.DeleteRowsAsync(metadata, selection, ct, new HashSet<int> { 1, 2 });
            Assert.Equal(EditRowCommitOutcome.Committed, deleted.Result.Outcome);
            persisted.Clear();
            await session.LoadRowsAsync(metadata, 0, persisted.Add, ct);
            Assert.Empty(persisted);
            var missing = await session.DeleteRowsAsync(metadata, [first.RefreshedRow], ct);
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, missing.Result.Outcome);
            Assert.True(missing.Result.RowDeletedOnServer);
            Assert.Null(missing.Result.RefreshedRow);

            await ExecuteAsync($"CREATE VIEW dbo.[{view}] AS SELECT Id AS ViewId, Name, Note FROM dbo.[{table}];");
            await using var viewSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", view, ct);
            Assert.NotNull(viewSession);
            var viewMetadata = await viewSession.LoadMetadataAsync(ct);
            var viewInsert = await viewSession.InsertRowAsync(viewMetadata, [new(1, false, "View", "View")], ct);
            Assert.True(viewInsert.Outcome == EditRowCommitOutcome.Committed, viewInsert.ErrorMessage);
            Assert.Equal(new object?[] { 103, "Trigger View", "Default note" }, viewInsert.RefreshedRow!.OriginalValues);
            var secondViewInsert = await viewSession.InsertRowAsync(viewMetadata, [new(1, false, "Blocked", "Blocked")], ct);
            Assert.True(secondViewInsert.Outcome == EditRowCommitOutcome.Committed, secondViewInsert.ErrorMessage);
            await ExecuteAsync($"INSERT INTO dbo.[{child}] VALUES (104);");
            var viewSelection = new[] { viewInsert.RefreshedRow, secondViewInsert.RefreshedRow! };
            var viewRejected = await viewSession.DeleteRowsAsync(viewMetadata, viewSelection, ct);
            Assert.Equal(EditRowCommitOutcome.ServerError, viewRejected.Result.Outcome);
            Assert.Equal(1, viewRejected.FailedRowIndex);
            Assert.Contains(viewRejected.Result.Errors!, error => error.Server?.Number == 547);
            await ExecuteAsync($"DELETE FROM dbo.[{child}];");
            Assert.Equal(EditRowCommitOutcome.Committed,
                (await viewSession.DeleteRowsAsync(viewMetadata, viewSelection, ct)).Result.Outcome);

            await using var keylessSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", keyless, ct);
            Assert.NotNull(keylessSession);
            var keylessMetadata = await keylessSession.LoadMetadataAsync(ct);
            Assert.False(keylessMetadata.HasKey);
            persisted.Clear();
            await keylessSession.LoadRowsAsync(keylessMetadata, 0, persisted.Add, ct);
            Assert.Equal(EditRowCommitOutcome.MultipleRowsMatched,
                (await keylessSession.UpdateRowAsync(keylessMetadata, persisted[0], [new(0, false, "Changed", "Changed")],
                    cancellationToken: ct)).Outcome);
            Assert.Equal(EditRowCommitOutcome.MultipleRowsMatched,
                (await keylessSession.DeleteRowsAsync(keylessMetadata, [persisted[0]], ct, new HashSet<int> { 0 })).Result.Outcome);
            var keylessInsert = await keylessSession.InsertRowAsync(keylessMetadata, [new(0, false, "New", "New")], ct);
            Assert.Equal(EditRowCommitOutcome.Committed, keylessInsert.Outcome);
            Assert.Null(keylessInsert.RefreshedRow);
            persisted.Clear();
            await keylessSession.LoadRowsAsync(keylessMetadata, 0, persisted.Add, ct);
            Assert.Equal(new[] { "Duplicate", "Duplicate", "New" },
                persisted.Select(row => row.DisplayValues[0]).Order(StringComparer.Ordinal));
        }
        finally
        {
            await ExecuteAsync($"DROP VIEW IF EXISTS dbo.[{view}]; DROP TABLE IF EXISTS dbo.[{child}], dbo.[{table}], dbo.[{keyless}];");
        }

        async Task ExecuteAsync(string sql)
        {
            var result = await setup.ExecuteAsync(sql, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        }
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

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_04_13_WideDecimalPrimaryKeyCaseOnlyConflictAndKeyMovingTrigger(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var suffix = Guid.NewGuid().ToString("N");
        var wideTable = $"tsdm_widepk_{suffix}";
        var variantTable = $"tsdm_varpk_{suffix}";
        var caseTable = $"tsdm_caseci_{suffix}";
        var dtoTable = $"tsdm_dto_{suffix}";
        var trigTable = $"tsdm_trigpk_{suffix}";
        var trigResultTable = $"tsdm_trigres_{suffix}";
        var wideEsc = ObjectExplorerCommands.EscapeBracketIdentifier(wideTable);
        var variantEsc = ObjectExplorerCommands.EscapeBracketIdentifier(variantTable);
        var caseEsc = ObjectExplorerCommands.EscapeBracketIdentifier(caseTable);
        var dtoEsc = ObjectExplorerCommands.EscapeBracketIdentifier(dtoTable);
        var trigEsc = ObjectExplorerCommands.EscapeBracketIdentifier(trigTable);
        var trigResultEsc = ObjectExplorerCommands.EscapeBracketIdentifier(trigResultTable);

        try
        {
            // 1. Wide 28-digit decimal(38,0) PK must stay in the normal UPDATE predicate even though grid displays <Unable to read data>.
            var createWide = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{wideEsc} (
                    BigId decimal(38,0) NOT NULL PRIMARY KEY,
                    Name nvarchar(50) NOT NULL,
                    Fraction decimal(27,27) NOT NULL DEFAULT 0.123456789012345678901234567,
                    VariantFraction sql_variant NOT NULL DEFAULT CAST(-0.123456789012345678901234567 AS decimal(27,27))
                );
                INSERT INTO dbo.{wideEsc} (BigId, Name)
                VALUES (1234567890123456789012345678, N'Alpha'),
                       (1234567890123456789012345679, N'Beta');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, createWide.Outcome);

            await using (var wideSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", wideTable, ct))
            {
                Assert.NotNull(wideSession);
                var wideMeta = await wideSession.LoadMetadataAsync(ct);
                Assert.Equal([0], wideMeta.KeyColumnIndices);
                var wideRows = new List<EditRowSnapshot>();
                await wideSession.LoadRowsAsync(wideMeta, 200, wideRows.Add, ct);
                Assert.Equal(2, wideRows.Count);
                Assert.True(wideRows[0].IsCellUnreadable(0));
                var fractional = wideRows[0];
                Assert.False(fractional.IsCellUnreadable(2));
                Assert.False(fractional.IsCellUnreadable(3));
                Assert.Equal("0.123456789012345678901234567", fractional.DisplayValues[2]);
                Assert.Equal("-0.123456789012345678901234567", fractional.DisplayValues[3]);
                using var state = new EditRowsState(wideMeta);
                state.AppendRow(fractional);
                Assert.True(state.SetCellText(0, 2, "-0.123456789012345678901234567"));
                Assert.True(state.TryBuildPendingUpdates(out _, out _));

                // Swap names in another session so row B now has row A's original name.
                await setup.ExecuteAsync($"""
                    UPDATE dbo.{wideEsc} SET Name = N'Beta' WHERE BigId = 1234567890123456789012345678;
                    UPDATE dbo.{wideEsc} SET Name = N'Alpha' WHERE BigId = 1234567890123456789012345679;
                    """, _ => { }, ct);

                var rowA = Assert.Single(wideRows, r => r.DisplayValues[1] == "Alpha");
                var swapConflict = await wideSession.UpdateRowAsync(
                    wideMeta,
                    rowA,
                    [new EditRowCellUpdate(1, IsNull: false, "Gamma", "Gamma")],
                    overwriteConcurrencyConflict: false,
                    ct);
                Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, swapConflict.Outcome);
                Assert.NotNull(swapConflict.RefreshedRow);
                Assert.Equal("Beta", swapConflict.RefreshedRow.DisplayValues[1]);
            }

            // 1b. sql_variant primary key is discovered and included in predicates so swapped names never update the wrong row.
            var createVariant = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{variantEsc} (
                    VariantId sql_variant NOT NULL PRIMARY KEY,
                    Name nvarchar(50) NOT NULL
                );
                INSERT INTO dbo.{variantEsc} (VariantId, Name)
                VALUES (CAST(1 AS int), N'Alice'),
                       (CAST(2 AS int), N'Bob'),
                       (CAST(1234567890123456789012345678 AS decimal(38,0)), N'WideVariant');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, createVariant.Outcome);

            await using (var variantSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", variantTable, ct))
            {
                Assert.NotNull(variantSession);
                var variantMeta = await variantSession.LoadMetadataAsync(ct);
                Assert.Equal([0], variantMeta.KeyColumnIndices);
                var variantRows = new List<EditRowSnapshot>();
                await variantSession.LoadRowsAsync(variantMeta, 200, variantRows.Add, ct);
                Assert.Equal(3, variantRows.Count);

                // Swap Alice and Bob in another session, then attempt to commit an edit on row A (VariantId = 1).
                await setup.ExecuteAsync($"""
                    UPDATE dbo.{variantEsc} SET Name = N'Bob' WHERE VariantId = CAST(1 AS int);
                    UPDATE dbo.{variantEsc} SET Name = N'Alice' WHERE VariantId = CAST(2 AS int);
                    """, _ => { }, ct);

                var variantRowA = Assert.Single(variantRows, r => r.DisplayValues[1] == "Alice");
                var variantConflict = await variantSession.UpdateRowAsync(
                    variantMeta,
                    variantRowA,
                    [new EditRowCellUpdate(1, IsNull: false, "Alicia", "Alicia")],
                    overwriteConcurrencyConflict: false,
                    ct);
                Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, variantConflict.Outcome);
                Assert.NotNull(variantConflict.RefreshedRow);
                Assert.Equal("Bob", variantConflict.RefreshedRow.DisplayValues[1]);

                // Overwriting row A updates VariantId = 1 alone and leaves VariantId = 2 untouched as 'Alice'.
                var variantOverwrite = await variantSession.UpdateRowAsync(
                    variantMeta,
                    variantRowA,
                    [new EditRowCellUpdate(1, IsNull: false, "Alicia", "Alicia")],
                    overwriteConcurrencyConflict: true,
                    ct);
                Assert.Equal(EditRowCommitOutcome.Committed, variantOverwrite.Outcome);
                Assert.Equal("Alicia", variantOverwrite.RefreshedRow!.DisplayValues[1]);

                var refreshedVariantRows = new List<EditRowSnapshot>();
                await variantSession.LoadRowsAsync(variantMeta, 200, refreshedVariantRows.Add, ct);
                Assert.Contains(refreshedVariantRows, r => r.DisplayValues[0] == "2" && r.DisplayValues[1] == "Alice");

                // Wide 28-digit decimal stored inside sql_variant PK updates cleanly without overflow.
                var wideVariantRow = Assert.Single(refreshedVariantRows, r => r.DisplayValues[1] == "WideVariant");
                var wideVariantCommit = await variantSession.UpdateRowAsync(
                    variantMeta,
                    wideVariantRow,
                    [new EditRowCellUpdate(1, IsNull: false, "WideVariantUpdated", "WideVariantUpdated")],
                    overwriteConcurrencyConflict: false,
                    ct);
                Assert.Equal(EditRowCommitOutcome.Committed, wideVariantCommit.Outcome);
                Assert.Equal("WideVariantUpdated", wideVariantCommit.RefreshedRow!.DisplayValues[1]);
            }

            // 2. Optimistic concurrency detects case-only string edits under case-insensitive collation without rowversion.
            var createCase = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{caseEsc} (
                    Id int NOT NULL PRIMARY KEY,
                    Name nvarchar(50) COLLATE Latin1_General_CI_AS NOT NULL
                );
                INSERT INTO dbo.{caseEsc} (Id, Name) VALUES (1, N'Alice');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, createCase.Outcome);

            await using (var caseSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", caseTable, ct))
            {
                Assert.NotNull(caseSession);
                var caseMeta = await caseSession.LoadMetadataAsync(ct);
                var caseRows = new List<EditRowSnapshot>();
                await caseSession.LoadRowsAsync(caseMeta, 200, caseRows.Add, ct);

                await setup.ExecuteAsync($"UPDATE dbo.{caseEsc} SET Name = N'ALICE' WHERE Id = 1;", _ => { }, ct);

                var caseConflict = await caseSession.UpdateRowAsync(
                    caseMeta,
                    caseRows[0],
                    [new EditRowCellUpdate(1, IsNull: false, "Alicia", "Alicia")],
                    overwriteConcurrencyConflict: false,
                    ct);
                Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, caseConflict.Outcome);
                Assert.Equal("ALICE", caseConflict.RefreshedRow!.DisplayValues[1]);
            }

            // 2b. Optimistic concurrency detects offset-only datetimeoffset changes that share the same UTC instant.
            var createDto = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{dtoEsc} (
                    Id int NOT NULL PRIMARY KEY,
                    ScheduledAt datetimeoffset(0) NOT NULL
                );
                INSERT INTO dbo.{dtoEsc} (Id, ScheduledAt) VALUES (1, '2026-05-01 12:00:00 +00:00');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, createDto.Outcome);

            await using (var dtoSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", dtoTable, ct))
            {
                Assert.NotNull(dtoSession);
                var dtoMeta = await dtoSession.LoadMetadataAsync(ct);
                var dtoRows = new List<EditRowSnapshot>();
                await dtoSession.LoadRowsAsync(dtoMeta, 200, dtoRows.Add, ct);
                Assert.Single(dtoRows);

                // Session B changes 12:00 +00:00 to 09:00 -03:00 (equal in SQL UTC comparison, different offset).
                await setup.ExecuteAsync($"UPDATE dbo.{dtoEsc} SET ScheduledAt = '2026-05-01 09:00:00 -03:00' WHERE Id = 1;", _ => { }, ct);

                var newDto = DateTimeOffset.Parse("2026-05-01 15:00:00 +02:00", System.Globalization.CultureInfo.InvariantCulture);
                var dtoConflict = await dtoSession.UpdateRowAsync(
                    dtoMeta,
                    dtoRows[0],
                    [new EditRowCellUpdate(1, IsNull: false, newDto, "2026-05-01 15:00:00 +02:00")],
                    overwriteConcurrencyConflict: false,
                    ct);
                Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, dtoConflict.Outcome);
                Assert.NotNull(dtoConflict.RefreshedRow);
                Assert.Equal("2026-05-01 09:00:00 -03:00", dtoConflict.RefreshedRow.DisplayValues[1]);
            }

            // 3. AFTER UPDATE trigger that moves the primary key returns Committed with RefreshedRow == null (no stale synthetic row).
            var createTrig = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{trigEsc} (
                    Id int NOT NULL PRIMARY KEY,
                    Name nvarchar(50) NOT NULL
                );
                INSERT INTO dbo.{trigEsc} (Id, Name) VALUES (1, N'Original'), (2, N'Replacement');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, createTrig.Outcome);
            var addTrig = await setup.ExecuteAsync($"""
                CREATE TRIGGER dbo.[TR_{trigTable}_MoveKey]
                ON dbo.{trigEsc}
                AFTER UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    UPDATE t SET Id = t.Id + 100
                    FROM dbo.{trigEsc} AS t
                    JOIN inserted AS i ON i.Id = t.Id
                    WHERE t.Id = 1;
                    IF EXISTS (SELECT 1 FROM inserted WHERE Id = 1)
                        UPDATE dbo.{trigEsc} SET Id = 1 WHERE Id = 2;
                END
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, addTrig.Outcome);

            await using (var trigSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", trigTable, ct))
            {
                Assert.NotNull(trigSession);
                var trigMeta = await trigSession.LoadMetadataAsync(ct);
                var trigRows = new List<EditRowSnapshot>();
                await trigSession.LoadRowsAsync(trigMeta, 200, trigRows.Add, ct);

                var trigResult = await trigSession.UpdateRowAsync(
                    trigMeta,
                    Assert.Single(trigRows, row => row.DisplayValues[0] == "1"),
                    [new EditRowCellUpdate(1, IsNull: false, "Moved", "Moved")],
                    overwriteConcurrencyConflict: false,
                    ct);
                Assert.Equal(EditRowCommitOutcome.Committed, trigResult.Outcome);
                Assert.Null(trigResult.RefreshedRow);
                trigRows.Clear();
                await trigSession.LoadRowsAsync(trigMeta, 200, trigRows.Add, ct);
                Assert.Equal("Replacement", Assert.Single(trigRows, row => row.DisplayValues[0] == "1").DisplayValues[1]);
                Assert.Equal("Moved", Assert.Single(trigRows, row => row.DisplayValues[0] == "101").DisplayValues[1]);
            }

            // 4. AFTER UPDATE trigger that returns a scalar zero result set does not replace the UPDATE row count.
            var createTrigResult = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{trigResultEsc} (
                    Id int NOT NULL PRIMARY KEY,
                    Name nvarchar(50) NOT NULL
                );
                INSERT INTO dbo.{trigResultEsc} (Id, Name) VALUES (1, N'Initial');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, createTrigResult.Outcome);
            var addResultTrig = await setup.ExecuteAsync($"""
                CREATE TRIGGER dbo.[TR_{trigResultTable}_EmitZero]
                ON dbo.{trigResultEsc}
                AFTER UPDATE
                AS
                BEGIN
                    SELECT 0 AS TriggerResult;
                END
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, addResultTrig.Outcome);

            await using (var trigResSession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", trigResultTable, ct))
            {
                Assert.NotNull(trigResSession);
                var trigResMeta = await trigResSession.LoadMetadataAsync(ct);
                var trigResRows = new List<EditRowSnapshot>();
                await trigResSession.LoadRowsAsync(trigResMeta, 200, trigResRows.Add, ct);

                var trigResCommit = await trigResSession.UpdateRowAsync(
                    trigResMeta,
                    trigResRows[0],
                    [new EditRowCellUpdate(1, IsNull: false, "UpdatedDespiteTriggerSelect", "UpdatedDespiteTriggerSelect")],
                    overwriteConcurrencyConflict: false,
                    ct);
                Assert.Equal(EditRowCommitOutcome.Committed, trigResCommit.Outcome);
                Assert.Null(trigResCommit.RefreshedRow);
                trigResRows.Clear();
                await trigResSession.LoadRowsAsync(trigResMeta, 200, trigResRows.Add, ct);
                Assert.Equal("UpdatedDespiteTriggerSelect", Assert.Single(trigResRows).DisplayValues[1]);
            }
        }
        finally
        {
            await setup.ExecuteAsync($"""
                DROP TABLE IF EXISTS dbo.{wideEsc};
                DROP TABLE IF EXISTS dbo.{variantEsc};
                DROP TABLE IF EXISTS dbo.{caseEsc};
                DROP TABLE IF EXISTS dbo.{dtoEsc};
                DROP TABLE IF EXISTS dbo.{trigEsc};
                DROP TABLE IF EXISTS dbo.{trigResultEsc};
                """, _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_04_13_VariantKeysIdentifyTheOriginalCollation(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var table = $"tsdm_edit_variant_{Guid.NewGuid():N}";
        var escaped = ObjectExplorerCommands.EscapeBracketIdentifier(table);
        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{escaped} (Id sql_variant PRIMARY KEY, Name nvarchar(100) NOT NULL);
                INSERT INTO dbo.{escaped} (Id, Name) VALUES
                    (CONVERT(sql_variant, N'Same key' COLLATE DATABASE_DEFAULT), N'Same name'),
                    (CONVERT(sql_variant, N'Same key' COLLATE Cyrillic_General_CI_AS), N'Same name');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            Assert.Equal([0], metadata.KeyColumnIndices);
            var rows = new List<EditRowSnapshot>();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.Equal(2, rows.Count);
            static bool HasCyrillicCollation(EditRowSnapshot row) =>
                Assert.IsType<EditRowsVariantValue>(row.OriginalValues[0]).Properties.Contains("Cyrillic_General_CI_AS", StringComparison.Ordinal);

            var target = Assert.Single(rows, HasCyrillicCollation);

            var modified = await session.UpdateRowAsync(metadata, target,
                [new(1, false, "Target changed", "Target changed")], cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.Committed, modified.Outcome);
            Assert.True(HasCyrillicCollation(Assert.IsType<EditRowSnapshot>(modified.RefreshedRow)));

            var conflict = await session.UpdateRowAsync(metadata, target,
                [new(1, false, "Overwrite", "Overwrite")], cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, conflict.Outcome);
            Assert.Equal("Target changed", conflict.RefreshedRow!.DisplayValues[1]);

            var overwrite = await session.UpdateRowAsync(metadata, target,
                [new(1, false, "Overwrite", "Overwrite")], overwriteConcurrencyConflict: true, cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.Committed, overwrite.Outcome);
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.Equal("Overwrite", Assert.Single(rows, HasCyrillicCollation).DisplayValues[1]);
            Assert.Equal("Same name", Assert.Single(rows, row => !HasCyrillicCollation(row)).DisplayValues[1]);
        }
        finally
        {
            await setup.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{escaped};", _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_04_13_AnsiEditsRoundTripAndXmlChangesConflict(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var table = $"tsdm_edit_text_{Guid.NewGuid():N}";
        var escaped = ObjectExplorerCommands.EscapeBracketIdentifier(table);
        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{escaped} (
                    Id int PRIMARY KEY,
                    Name varchar(50) COLLATE Cyrillic_General_CI_AS,
                    FixedName char(3) COLLATE Cyrillic_General_CI_AS,
                    Payload xml
                );
                INSERT INTO dbo.{escaped} VALUES (1, 'Initial', 'Old', N'<old/>');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            var rows = new List<EditRowSnapshot>();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);

            var saved = await session.UpdateRowAsync(metadata, Assert.Single(rows),
                [new(1, false, "Ж", "Ж"), new(2, false, "Я", "Я")], cancellationToken: ct);
            Assert.True(saved.Outcome == EditRowCommitOutcome.Committed, saved.ErrorMessage ?? saved.Outcome.ToString());
            var original = Assert.IsType<EditRowSnapshot>(saved.RefreshedRow);
            Assert.Equal("Ж", original.DisplayValues[1]);
            Assert.Equal("Я  ", original.DisplayValues[2]);

            var changed = await setup.ExecuteAsync($"UPDATE dbo.{escaped} SET Payload = N'<other/>' WHERE Id = 1;", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, changed.Outcome);
            var xmlEdit = new EditRowCellUpdate(3, false, "<mine/>", "<mine/>");
            var conflict = await session.UpdateRowAsync(metadata, original, [xmlEdit], cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, conflict.Outcome);
            Assert.Equal("other", System.Xml.Linq.XElement.Parse(conflict.RefreshedRow!.DisplayValues[3]!).Name.LocalName);

            var retried = await session.UpdateRowAsync(metadata, conflict.RefreshedRow, [xmlEdit], cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.Committed, retried.Outcome);
            var latest = Assert.IsType<EditRowSnapshot>(retried.RefreshedRow);
            Assert.Equal("mine", System.Xml.Linq.XElement.Parse(latest.DisplayValues[3]!).Name.LocalName);

            var unrepresentable = await session.UpdateRowAsync(metadata, latest,
                [new(1, false, "漢", "漢")], cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.ServerError, unrepresentable.Outcome);
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.Equal("Ж", Assert.Single(rows).DisplayValues[1]);
        }
        finally
        {
            await setup.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{escaped};", _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_04_13_WideAnsiRowCommitsAtomicallyAndDetectsAConcurrentChange(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var table = $"tsdm_edit_wide_{Guid.NewGuid():N}";
        var escaped = ObjectExplorerCommands.EscapeBracketIdentifier(table);
        var columns = string.Join(", ", Enumerable.Range(1, 1000)
            .Select(i => FormattableString.Invariant($"[C{i}] varchar(1) NOT NULL DEFAULT 'a'")));
        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{escaped} (Id int PRIMARY KEY, {columns});
                INSERT INTO dbo.{escaped} (Id) VALUES (1), (2);
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            var rows = new List<EditRowSnapshot>();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var original = Assert.Single(rows, row => row.OriginalValues[0] is 1);
            using var state = new EditRowsState(metadata);
            state.AppendRow(original);
            for (int column = 1; column <= 550; column++)
                Assert.True(state.SetCellText(0, column, "b"));
            Assert.True(state.TryBuildPendingUpdates(out var changes, out _));

            var external = await setup.ExecuteAsync($"UPDATE dbo.{escaped} SET C1000 = 'c' WHERE Id = 1;", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, external.Outcome);
            var conflict = await session.UpdateRowAsync(metadata, original, changes, cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, conflict.Outcome);
            var current = Assert.IsType<EditRowSnapshot>(conflict.RefreshedRow);
            Assert.All(current.DisplayValues.Skip(1).Take(550), value => Assert.Equal("a", value));
            Assert.Equal("c", current.DisplayValues[1000]);

            var saved = await session.UpdateRowAsync(metadata, current, changes, cancellationToken: ct);
            Assert.True(saved.Outcome == EditRowCommitOutcome.Committed, saved.ErrorMessage);
            var committed = Assert.IsType<EditRowSnapshot>(saved.RefreshedRow);
            Assert.All(committed.DisplayValues.Skip(1).Take(550), value => Assert.Equal("b", value));
            Assert.Equal("c", committed.DisplayValues[1000]);
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.All(Assert.Single(rows, row => row.OriginalValues[0] is 2).DisplayValues.Skip(1),
                value => Assert.Equal("a", value));
        }
        finally
        {
            await setup.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{escaped};", _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_08_TemporalUpdatesReportRangeErrorsAndPreserveServerValues(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var table = $"tsdm_edit_temporal_{Guid.NewGuid():N}";
        var escaped = ObjectExplorerCommands.EscapeBracketIdentifier(table);
        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{escaped} (
                    Id int PRIMARY KEY, Legacy datetime, Small smalldatetime, Clock time(7),
                    ShortClock time(1), Stamp datetime2(2), Zoned datetimeoffset(0)
                );
                INSERT INTO dbo.{escaped} (Id, Legacy, Small, Clock) VALUES (1, '2020-01-01', '2020-01-01', '12:00:00');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            var rows = new List<EditRowSnapshot>();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var original = Assert.Single(rows);
            var invalid = new EditRowCellUpdate[]
            {
                new(1, false, new DateTime(1700, 1, 1), "1700-01-01"),
                new(2, false, new DateTime(1899, 12, 30), "1899-12-30"),
                new(2, false, new DateTime(2079, 6, 6, 23, 59, 30), "2079-06-06 23:59:30"),
                new(3, false, TimeSpan.FromDays(1), "1.00:00:00"),
                new(3, false, TimeSpan.FromTicks(-1), "-00:00:00.0000001")
            };
            foreach (var update in invalid)
            {
                var result = await session.UpdateRowAsync(metadata, original, [update], cancellationToken: ct);
                var expected = update.ColumnIndex == 3 ? EditRowCommitOutcome.ValidationError : EditRowCommitOutcome.ServerError;
                Assert.True(result.Outcome == expected, $"{update.RawText}: expected {expected}, got {result.Outcome}.");
                Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
            }
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.Equal(original.OriginalValues, Assert.Single(rows).OriginalValues);

            var saved = await session.UpdateRowAsync(metadata, original,
                [
                    new(1, false, new DateTime(9999, 12, 31, 23, 59, 59, 998), null),
                    new(2, false, new DateTime(1899, 12, 31, 23, 59, 59), null),
                    new(3, false, TimeSpan.FromDays(1) - TimeSpan.FromTicks(1), null)
                ], cancellationToken: ct);
            Assert.True(saved.Outcome == EditRowCommitOutcome.Committed, saved.ErrorMessage ?? saved.Outcome.ToString());
            var refreshed = Assert.IsType<EditRowSnapshot>(saved.RefreshedRow);
            Assert.Equal(new DateTime(9999, 12, 31, 23, 59, 59, 997), refreshed.OriginalValues[1]);
            Assert.Equal(new DateTime(1900, 1, 1), refreshed.OriginalValues[2]);
            Assert.Equal(TimeSpan.FromDays(1) - TimeSpan.FromTicks(1), refreshed.OriginalValues[3]);

            const string shortClock = "12:00:00.19";
            const string stamp = "2020-01-01 12:00:00.129";
            const string zoned = "2020-01-01 23:59:59.9999999 +05:30";
            using var state = new EditRowsState(metadata);
            state.AppendRow(refreshed);
            Assert.True(state.SetCellText(0, 4, shortClock));
            Assert.True(state.SetCellText(0, 5, stamp));
            Assert.True(state.SetCellText(0, 6, zoned));
            Assert.True(state.TryBuildPendingUpdates(out var updates, out _));
            var rounded = await session.UpdateRowAsync(metadata, refreshed, updates, cancellationToken: ct);
            Assert.True(rounded.Outcome == EditRowCommitOutcome.Committed, rounded.ErrorMessage);
            var roundedRow = Assert.IsType<EditRowSnapshot>(rounded.RefreshedRow);

            var direct = await setup.ExecuteAsync($"""
                INSERT INTO dbo.{escaped} (Id, ShortClock, Stamp, Zoned)
                VALUES (2, '{shortClock}', '{stamp}', '{zoned}');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, direct.Outcome);
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var directRow = Assert.Single(rows, row => row.OriginalValues[0] is 2);
            Assert.Equal(directRow.DisplayValues.Skip(4), roundedRow.DisplayValues.Skip(4));
        }
        finally
        {
            await setup.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{escaped};", _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_13_ChangesToSpatialAndOtherSerializedColumnsConflict(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var table = $"tsdm_edit_spatial_{Guid.NewGuid():N}";
        var escaped = ObjectExplorerCommands.EscapeBracketIdentifier(table);
        bool hasVector = port == 15425;
        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{escaped} (
                    Id int PRIMARY KEY, Name nvarchar(30), Shape geometry, Place geography, Photo image
                    {(hasVector ? ", Embedding vector(2)" : "")}
                );
                INSERT INTO dbo.{escaped} (Id, Name, Shape, Place, Photo)
                VALUES (1, N'Initial', geometry::Point(0, 0, 0), geography::Point(0, 0, 4326), 0x12);
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            var rows = new List<EditRowSnapshot>();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var original = Assert.Single(rows);
            var edits = new List<(int Index, string Assignment)>
            {
                (2, "Shape = geometry::Point(1, 1, 0)"),
                (2, "Shape = NULL"),
                (3, "Place = geography::Point(1, 1, 4326)"),
                (3, "Place = geography::Point(1, 1, 4269)"),
                (4, "Photo = 0x1200")
            };
            if (hasVector)
            {
                Assert.Equal("vector", metadata.Columns[5].SqlType);
                edits.Add((5, "Embedding = CAST('[1,2]' AS vector(2))"));
                edits.Add((5, "Embedding = CAST('[1,3]' AS vector(2))"));
            }

            foreach (var (index, assignment) in edits)
            {
                var external = await setup.ExecuteAsync($"UPDATE dbo.{escaped} SET {assignment} WHERE Id = 1;", _ => { }, ct);
                Assert.Equal(BatchOutcome.Succeeded, external.Outcome);
                var name = $"Edited after {index}";
                var updates = new[] { new EditRowCellUpdate(1, false, name, name) };
                var conflict = await session.UpdateRowAsync(metadata, original, updates, cancellationToken: ct);
                Assert.True(conflict.Outcome == EditRowCommitOutcome.ConcurrencyConflict,
                    $"{assignment}: {conflict.ErrorMessage ?? conflict.Outcome.ToString()}");
                Assert.False(conflict.RowDeletedOnServer);
                var refreshed = Assert.IsType<EditRowSnapshot>(conflict.RefreshedRow);
                Assert.Equal(original.OriginalValues[1], refreshed.OriginalValues[1]);
                Assert.NotEqual(original.OriginalValues[index], refreshed.OriginalValues[index]);

                var overwrite = await session.UpdateRowAsync(metadata, original, updates,
                    overwriteConcurrencyConflict: true, cancellationToken: ct);
                Assert.Equal(EditRowCommitOutcome.Committed, overwrite.Outcome);
                original = Assert.IsType<EditRowSnapshot>(overwrite.RefreshedRow);
                Assert.Equal(name, original.OriginalValues[1]);
                Assert.Equal(refreshed.OriginalValues[index], original.OriginalValues[index]);
            }
        }
        finally
        {
            await setup.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{escaped};", _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_09_13_ViewsProtectComputedColumnsAndUseTheProjectedKeyForConflicts(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var suffix = Guid.NewGuid().ToString("N");
        var table = $"[tsdm_edit_base_{suffix}]";
        var inner = $"[tsdm_edit_view_{suffix}]";
        var outerName = $"tsdm edit]view {suffix}";
        var outer = ObjectExplorerCommands.EscapeBracketIdentifier(outerName);
        var keylessName = $"tsdm_edit_nokey_{suffix}";
        var keyless = ObjectExplorerCommands.EscapeBracketIdentifier(keylessName);
        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{table} (Id int IDENTITY PRIMARY KEY, Name nvarchar(30), UpperName AS UPPER(Name));
                INSERT INTO dbo.{table} (Name) VALUES (N'Initial');
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
            var innerView = await setup.ExecuteAsync($"""
                CREATE VIEW dbo.{inner} AS SELECT Id AS VisibleId, Name AS DisplayName, LEN(Name) AS NameLength, UpperName
                FROM dbo.{table};
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, innerView.Outcome);
            var outerView = await setup.ExecuteAsync($"CREATE VIEW dbo.{outer} AS SELECT * FROM dbo.{inner};", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, outerView.Outcome);
            var keylessView = await setup.ExecuteAsync($"CREATE VIEW dbo.{keyless} AS SELECT DisplayName FROM dbo.{inner};", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, keylessView.Outcome);
            await using (var noKeySession = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", keylessName, ct))
            {
                Assert.NotNull(noKeySession);
                var noKeyMetadata = await noKeySession.LoadMetadataAsync(ct);
                Assert.Equal("DisplayName", Assert.Single(noKeyMetadata.Columns).Name);
                Assert.Empty(noKeyMetadata.KeyColumnIndices);
            }

            await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", outerName, ct);
            Assert.NotNull(session);
            var metadata = await session.LoadMetadataAsync(ct);
            var rows = new List<EditRowSnapshot>();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            var original = Assert.Single(rows);
            using var state = new EditRowsState(metadata);
            state.AppendRow(original);
            Assert.Equal(["VisibleId", "DisplayName", "NameLength", "UpperName"], metadata.Columns.Select(column => column.Name));
            Assert.Equal([0], metadata.KeyColumnIndices);
            Assert.False(state.SetCellText(0, 0, "2"));
            Assert.False(state.SetCellText(0, 2, "8"));
            Assert.False(state.SetCellText(0, 3, "CHANGED"));
            Assert.True(state.SetCellText(0, 1, "Changed Name"));
            Assert.True(state.TryBuildPendingUpdates(out var updates, out _));
            var external = await setup.ExecuteAsync($"UPDATE dbo.{table} SET Name = N'External';", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, external.Outcome);
            var conflict = await session.UpdateRowAsync(metadata, original, updates, cancellationToken: ct);
            Assert.Equal(EditRowCommitOutcome.ConcurrencyConflict, conflict.Outcome);
            Assert.False(conflict.RowDeletedOnServer);
            Assert.Equal(["1", "External", "8", "EXTERNAL"], Assert.IsType<EditRowSnapshot>(conflict.RefreshedRow).DisplayValues);

            var saved = await session.UpdateRowAsync(metadata, original, updates,
                overwriteConcurrencyConflict: true, cancellationToken: ct);
            Assert.True(saved.Outcome == EditRowCommitOutcome.Committed, saved.ErrorMessage ?? saved.Outcome.ToString());
            rows.Clear();
            await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
            Assert.Equal(["1", "Changed Name", "12", "CHANGED NAME"], Assert.Single(rows).DisplayValues);
        }
        finally
        {
            await setup.ExecuteAsync($"DROP VIEW IF EXISTS dbo.{keyless}, dbo.{outer}, dbo.{inner}; DROP TABLE IF EXISTS dbo.{table};", _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_04_10_KeyedGraphNodeAndEdgeTablesLoadAndUpdate(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var node = $"tsdm_graph_node_{Guid.NewGuid():N}";
        var edge = $"tsdm_graph_edge_{Guid.NewGuid():N}";
        var nodeEsc = ObjectExplorerCommands.EscapeBracketIdentifier(node);
        var edgeEsc = ObjectExplorerCommands.EscapeBracketIdentifier(edge);
        try
        {
            var create = await setup.ExecuteAsync($"""
                CREATE TABLE dbo.{nodeEsc} (Id int PRIMARY KEY, Name nvarchar(30) NOT NULL) AS NODE;
                CREATE TABLE dbo.{edgeEsc} (Id int PRIMARY KEY, Name nvarchar(30) NOT NULL) AS EDGE;
                INSERT INTO dbo.{nodeEsc} (Id, Name) VALUES (1, N'Node');
                INSERT INTO dbo.{edgeEsc} ($from_id, $to_id, Id, Name)
                    SELECT $node_id, $node_id, 2, N'Edge' FROM dbo.{nodeEsc};
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, create.Outcome);

            foreach (var (table, expectedColumnCount) in new[] { (node, 3), (edge, 5) })
            {
                await using var session = await explorer.OpenEditRowsSessionAsync("tempdb", "dbo", table, ct);
                Assert.NotNull(session);
                var metadata = await session.LoadMetadataAsync(ct);
                Assert.Equal(expectedColumnCount, metadata.Columns.Count);
                Assert.Equal("Id", metadata.Columns[Assert.Single(metadata.KeyColumnIndices)].Name);
                Assert.All(metadata.Columns.Where(column => column.ProjectionName != null), column => Assert.True(column.IsReadOnly));
                int nameIndex = metadata.Columns.ToList().FindIndex(column => column.Name == "Name");

                var rows = new List<EditRowSnapshot>();
                await session.LoadRowsAsync(metadata, 0, rows.Add, ct);
                var saved = await session.UpdateRowAsync(metadata, Assert.Single(rows),
                    [new(nameIndex, false, "Edited", "Edited")], cancellationToken: ct);
                Assert.True(saved.Outcome == EditRowCommitOutcome.Committed, saved.ErrorMessage ?? saved.Outcome.ToString());
                Assert.Equal("Edited", saved.RefreshedRow!.DisplayValues[nameIndex]);
            }
        }
        finally
        {
            await setup.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{edgeEsc}; DROP TABLE IF EXISTS dbo.{nodeEsc};", _ => { }, ct);
        }
    }
}
