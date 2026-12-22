using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

public partial class GenerateScriptsReplayTests
{
    [Theory]
    [InlineData(15417, false)]
    [InlineData(15422, false)]
    [InlineData(15422, true)]
    [InlineData(15425, false)]
    public async Task DLG009_10_SchemaAndDataReplaysTypedRowsAndIdentityValues(int port, bool fromQuery)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmD38Src{Guid.NewGuid():N}";
        string target = $"TsdmD38Tgt{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{source}]", cancellation);
            await ExecuteAsync(sql, $"CREATE DATABASE [{target}]", cancellation);
            sql.ChangeDatabase(source);
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Items (
                    Id int IDENTITY(10, 7) PRIMARY KEY,
                    Label nvarchar(100) NULL,
                    Payload varbinary(8) NOT NULL,
                    CreatedAt datetime2(7) NOT NULL,
                    NextId AS Id + 1
                );
                CREATE TABLE dbo.ItemDetails (ItemId int NOT NULL REFERENCES dbo.Items (Id));
                CREATE TABLE dbo.EmptyItems (Id int IDENTITY PRIMARY KEY);
                SET IDENTITY_INSERT dbo.Items ON;
                WITH RowsToCopy AS (
                    SELECT 1 AS N UNION ALL SELECT N + 1 FROM RowsToCopy WHERE N < 101
                )
                INSERT dbo.Items (Id, Label, Payload, CreatedAt)
                SELECT 1000 + N, CASE N
                        WHEN 1 THEN NULL
                        WHEN 2 THEN N'First line' + NCHAR(13) + NCHAR(10) + N'GO' + NCHAR(10) + N'Last line'
                        ELSE N'東京 O''Brien'
                    END,
                    0x00A1FF, CAST('2024-03-14T09:12:00.1234567' AS datetime2)
                FROM RowsToCopy OPTION (MAXRECURSION 0);
                SET IDENTITY_INSERT dbo.Items OFF;
                INSERT dbo.ItemDetails (ItemId) VALUES (1001);
                """, cancellation);
            string rowsQuery = """
                SELECT (SELECT Id, Label, Payload, CreatedAt, NextId FROM dbo.Items
                        ORDER BY Id FOR JSON PATH, INCLUDE_NULL_VALUES)
                """;
            string expected = Assert.IsType<string>(await ScalarAsync(sql, rowsQuery, cancellation));

            var selection = new GenerateScriptsSelectionSnapshot(
                source, GenerateScriptsSelectionMode.SpecificObjects, [GenerateScriptsObjectCategory.Tables], []);
            var defaults = CreateOptions(selection.Mode);
            var options = defaults with
            {
                Advanced = defaults.Advanced with
                {
                    ScriptUseDatabase = false,
                    TypesOfDataToScript = GenerateScriptsDataTypes.SchemaAndData
                }
            };
            Task<SqlConnection> Open(CancellationToken token) => SqlConnections.OpenAsync(profile, password!, token);
            Task<SqlConnection> OpenScripting(string database, CancellationToken token) =>
                SqlConnections.OpenScriptingAsync(profile with { Database = database }, password!, token);
            await using var query = fromQuery
                ? await QuerySession.OpenAsync(profile.Server, Open, cancellation, profile, OpenScripting)
                : null;
            await using var session = query is null
                ? await ObjectExplorerSession.OpenAsync(profile,
                    token => SqlConnections.OpenAsync(profile, password!, token, pooled: true), Open, cancellation, OpenScripting)
                : await query.OpenServerSessionAsync(cancellation);
            var generator = new SmoGenerateScriptsGenerator(token => session.OpenScriptingConnectionAsync(source, token));
            var result = await generator.GenerateAsync(selection, options, cancellationToken: cancellation);
            Assert.False(result.HasErrors);
            var table = Assert.Single(result.Units, unit => unit.ObjectName == "Items");
            string script = result.ToScript();
            Assert.Contains("SET IDENTITY_INSERT [dbo].[Items] ON", script, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SET IDENTITY_INSERT [dbo].[Items] OFF", script, StringComparison.OrdinalIgnoreCase);
            Assert.Equal([100, 1], table.Batches
                .Select(batch => batch.Split('\n').Count(line => line.StartsWith("INSERT ", StringComparison.OrdinalIgnoreCase)))
                .Where(count => count > 0));
            Assert.DoesNotContain(result.Units.Single(unit => unit.ObjectName == "EmptyItems").Batches,
                batch => batch.Contains("IDENTITY_INSERT", StringComparison.OrdinalIgnoreCase));

            sql.ChangeDatabase(target);
            await ExecuteScriptAsync(sql, script, cancellation);
            Assert.Equal(expected, Assert.IsType<string>(await ScalarAsync(sql, rowsQuery, cancellation)));
            Assert.Equal(1001, await ScalarAsync(sql, "SELECT ItemId FROM dbo.ItemDetails", cancellation));
            Assert.Equal(1108, await ScalarAsync(sql, """
                INSERT dbo.Items (Payload, CreatedAt) VALUES (0x00, SYSUTCDATETIME());
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """, cancellation));

            var files = GenerateScriptsFileTarget.BuildFiles(result, options with
            {
                FileMode = GenerateScriptsFileMode.OneFilePerObject,
                OutputPath = "scripts"
            });
            var tableFile = Assert.Single(files, file => Path.GetFileName(file.Path) == "dbo.Items.Table.sql");
            Assert.Equal(new GenerateScriptsGenerationResult(source, [table]).ToScript(), tableFile.Text);
        }
        finally
        {
            await DropDatabaseAsync(sql, target);
            await DropDatabaseAsync(sql, source);
        }
    }

    [Theory]
    [InlineData(15417, GenerateScriptsDataTypes.SchemaAndData)]
    [InlineData(15417, GenerateScriptsDataTypes.DataOnly)]
    public async Task D38_GeneratedOnlyRowsReplay(int port, GenerateScriptsDataTypes dataTypes)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        string source = $"TsdmD38Generated{Guid.NewGuid():N}";
        string target = $"TsdmD38GeneratedTarget{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{source}]", cancellation);
            await ExecuteAsync(sql, $"CREATE DATABASE [{target}]", cancellation);
            sql.ChangeDatabase(source);
            const string schema = """
                CREATE TABLE dbo.[Version'Only] (VersionStamp rowversion);
                CREATE TABLE dbo.EmptyVersionOnly (VersionStamp rowversion);
                CREATE TABLE dbo.IdentityOnly (Id int IDENTITY PRIMARY KEY);
                """;
            await ExecuteAsync(sql, schema, cancellation);
            await ExecuteAsync(sql, """
                INSERT dbo.[Version'Only] DEFAULT VALUES;
                INSERT dbo.[Version'Only] DEFAULT VALUES;
                INSERT dbo.IdentityOnly DEFAULT VALUES;
                """, cancellation);
            var selection = new GenerateScriptsSelectionSnapshot(
                source, GenerateScriptsSelectionMode.SpecificObjects, [GenerateScriptsObjectCategory.Tables], []);
            var defaults = CreateOptions(selection.Mode);
            var options = defaults with
            {
                Advanced = defaults.Advanced with { TypesOfDataToScript = dataTypes, ScriptUseDatabase = false }
            };
            var result = await GenerateAsync(profile, source, password!, selection, options, null, cancellation);

            sql.ChangeDatabase(target);
            if (dataTypes == GenerateScriptsDataTypes.DataOnly)
                await ExecuteAsync(sql, schema, cancellation);
            await ExecuteScriptAsync(sql, result.ToScript(), cancellation);
            Assert.Equal(2, await ScalarAsync(sql, "SELECT COUNT(DISTINCT VersionStamp) FROM dbo.[Version'Only]", cancellation));
            Assert.Equal(0, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.EmptyVersionOnly", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT Id FROM dbo.IdentityOnly", cancellation));
        }
        finally
        {
            await DropDatabaseAsync(sql, target);
            await DropDatabaseAsync(sql, source);
        }
    }

    [Theory]
    [InlineData(15417, GenerateScriptsDropAndCreate.ScriptDropAndCreate, false, false, 0)]
    [InlineData(15417, GenerateScriptsDropAndCreate.ScriptDropAndCreate, false, false, 1)]
    [InlineData(15417, GenerateScriptsDropAndCreate.ScriptDropAndCreate, true, false, 1)]
    [InlineData(15417, GenerateScriptsDropAndCreate.ScriptDropAndCreate, false, true, 1)]
    [InlineData(15417, GenerateScriptsDropAndCreate.ScriptDrop, false, false, 1)]
    public async Task D38_DataOnlyReplayPreservesForeignKeysAndUnselectedRows(
        int port, GenerateScriptsDropAndCreate mode, bool perObject, bool parentOnly, int rowCount)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        string database = $"TsdmD38ForeignKeys{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{database}]", cancellation);
            sql.ChangeDatabase(database);
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Parent (Id int IDENTITY PRIMARY KEY, PeerId int NULL, Value int NOT NULL);
                CREATE TABLE dbo.Peer (Id int PRIMARY KEY, ParentId int NOT NULL
                    CONSTRAINT FK_Peer_Parent REFERENCES dbo.Parent(Id), Value int NOT NULL);
                ALTER TABLE dbo.Parent ADD CONSTRAINT FK_Parent_Peer FOREIGN KEY (PeerId) REFERENCES dbo.Peer(Id);
                CREATE TABLE dbo.[Unselected'Child] (ParentId int NOT NULL
                    CONSTRAINT [FK_Child'Parent] REFERENCES dbo.Parent(Id) ON DELETE CASCADE);
                CREATE TABLE dbo.DisabledChild (ParentId int NOT NULL
                    CONSTRAINT FK_Disabled REFERENCES dbo.Parent(Id) ON DELETE CASCADE);
                ALTER TABLE dbo.DisabledChild NOCHECK CONSTRAINT FK_Disabled;
                CREATE TABLE dbo.UntrustedChild (ParentId int NOT NULL
                    CONSTRAINT FK_Untrusted REFERENCES dbo.Parent(Id) ON DELETE CASCADE);
                ALTER TABLE dbo.UntrustedChild NOCHECK CONSTRAINT FK_Untrusted;
                ALTER TABLE dbo.UntrustedChild CHECK CONSTRAINT FK_Untrusted;
                INSERT dbo.Parent (Value) VALUES (42);
                INSERT dbo.Peer VALUES (1, 1, 84);
                UPDATE dbo.Parent SET PeerId = 1;
                INSERT dbo.[Unselected'Child] VALUES (1);
                INSERT dbo.DisabledChild VALUES (1);
                INSERT dbo.UntrustedChild VALUES (1);
                """, cancellation);
            var selectedTables = new List<GenerateScriptsObjectItem>
            {
                new(GenerateScriptsObjectCategory.Tables, "dbo", "Parent")
            };
            if (parentOnly)
                await ExecuteAsync(sql, "ALTER TABLE dbo.Peer DROP CONSTRAINT FK_Peer_Parent", cancellation);
            else
                selectedTables.Add(new(GenerateScriptsObjectCategory.Tables, "dbo", "Peer"));
            var selection = new GenerateScriptsSelectionSnapshot(
                database, GenerateScriptsSelectionMode.SpecificObjects, [], selectedTables);
            var defaults = CreateOptions(selection.Mode);
            var options = defaults with
            {
                Target = perObject ? GenerateScriptsTargetKind.ScriptFile : defaults.Target,
                FileMode = perObject ? GenerateScriptsFileMode.OneFilePerObject : defaults.FileMode,
                OutputPath = "scripts",
                Advanced = defaults.Advanced with
                {
                    GenerateScriptForDependentObjects = false,
                    TypesOfDataToScript = GenerateScriptsDataTypes.DataOnly,
                    ScriptDropAndCreate = mode
                }
            };
            var result = await GenerateAsync(profile, database, password!, selection, options, null, cancellation);
            await ExecuteAsync(sql, "UPDATE dbo.Parent SET Value = 0; UPDATE dbo.Peer SET Value = 0;", cancellation);
            await ExecuteAsync(sql, FormattableString.Invariant($"SET ROWCOUNT {rowCount};"), cancellation);
            const string rowCountProbe = """
                DECLARE @id int;
                SELECT @id = id FROM (VALUES (1), (2)) AS probe(id);
                SELECT @@ROWCOUNT;
                """;

            if (perObject)
            {
                var files = GenerateScriptsFileTarget.BuildFiles(result, options);
                Assert.Equal(2, files.Count);
                foreach (var file in files)
                    await ExecuteScriptAsync(sql, file.Text, cancellation);
            }
            else if (mode == GenerateScriptsDropAndCreate.ScriptDrop)
            {
                // Removing the selected parent would orphan the third table. The whole replay must roll back.
                var error = await Assert.ThrowsAsync<SqlException>(
                    () => ExecuteScriptAsync(sql, result.ToScript(), cancellation));
                Assert.Equal(547, error.Number);
                Assert.Equal(0, await ScalarAsync(sql, "SELECT @@TRANCOUNT", cancellation));
            }
            else
            {
                if (parentOnly)
                {
                    await ExecuteAsync(sql, "SET XACT_ABORT ON; BEGIN TRANSACTION;", cancellation);
                    try
                    {
                        await Assert.ThrowsAsync<SqlException>(() => ExecuteScriptAsync(sql, result.ToScript(), cancellation));
                        Assert.Equal(1, await ScalarAsync(sql, "SELECT CONVERT(int, XACT_STATE())", cancellation));
                    }
                    finally
                    {
                        await ExecuteAsync(sql, "IF @@TRANCOUNT > 0 ROLLBACK; SET XACT_ABORT OFF;", cancellation);
                    }
                }
                await ExecuteScriptAsync(sql, result.ToScript(), cancellation);
            }

            Assert.Equal(rowCount == 0 ? 2 : rowCount, await ScalarAsync(sql, rowCountProbe, cancellation));
            Assert.Equal(mode == GenerateScriptsDropAndCreate.ScriptDrop ? 0 : 42,
                await ScalarAsync(sql, "SELECT Value FROM dbo.Parent WHERE Id = 1 AND PeerId = 1", cancellation));
            Assert.Equal(mode == GenerateScriptsDropAndCreate.ScriptDrop || parentOnly ? 0 : 84,
                await ScalarAsync(sql, "SELECT Value FROM dbo.Peer WHERE Id = 1 AND ParentId = 1", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT ParentId FROM dbo.[Unselected'Child]", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT ParentId FROM dbo.DisabledChild", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT ParentId FROM dbo.UntrustedChild", cancellation));
            Assert.Equal(parentOnly ? 2 : 3, await ScalarAsync(sql,
                "SELECT COUNT(*) FROM sys.foreign_keys WHERE is_disabled = 0 AND is_not_trusted = 0", cancellation));
            Assert.Equal(1, await ScalarAsync(sql,
                "SELECT COUNT(*) FROM sys.foreign_keys WHERE name = N'FK_Disabled' AND is_disabled = 1", cancellation));
            Assert.Equal(1, await ScalarAsync(sql,
                "SELECT COUNT(*) FROM sys.foreign_keys WHERE name = N'FK_Untrusted' AND is_disabled = 0 AND is_not_trusted = 1", cancellation));

            if (mode == GenerateScriptsDropAndCreate.ScriptDrop)
            {
                var create = await GenerateAsync(profile, database, password!, selection, options with
                {
                    Advanced = options.Advanced with { ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptCreate }
                }, null, cancellation);
                await ExecuteAsync(sql, "DELETE dbo.[Unselected'Child]; DELETE dbo.UntrustedChild;", cancellation);
                await ExecuteScriptAsync(sql, result.ToScript(), cancellation);
                Assert.Equal(0, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Parent", cancellation));
                Assert.Equal(0, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Peer", cancellation));
                await ExecuteScriptAsync(sql, create.ToScript(), cancellation);
                Assert.Equal(1, await ScalarAsync(sql, "SELECT PeerId FROM dbo.Parent WHERE Id = 1", cancellation));
                Assert.Equal(1, await ScalarAsync(sql, "SELECT ParentId FROM dbo.Peer WHERE Id = 1", cancellation));
                Assert.Equal(rowCount, await ScalarAsync(sql, rowCountProbe, cancellation));
            }
        }
        finally
        {
            await DropDatabaseAsync(sql, database);
        }
    }

    [Theory]
    [InlineData(15422, GenerateScriptsDropAndCreate.ScriptDropAndCreate, false)]
    [InlineData(15422, GenerateScriptsDropAndCreate.ScriptDrop, true)]
    [InlineData(15422, GenerateScriptsDropAndCreate.ScriptCreate, false)]
    public async Task D38_DataOnlyReplayPreservesRowsWhenAnIncomingForeignKeyIsHidden(
        int port, GenerateScriptsDropAndCreate mode, bool perObject)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        string database = $"TsdmD38HiddenKeys{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{database}]", cancellation);
            sql.ChangeDatabase(database);
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Parent (Id int PRIMARY KEY);
                CREATE TABLE dbo.Child (ParentId int NOT NULL
                    CONSTRAINT FK_Child_Parent REFERENCES dbo.Parent(Id) ON DELETE CASCADE);
                INSERT dbo.Parent VALUES (1);
                CREATE USER ReplayUser WITHOUT LOGIN;
                GRANT VIEW DEFINITION TO ReplayUser;
                GRANT SELECT, INSERT, DELETE ON dbo.Parent TO ReplayUser;
                DENY VIEW DEFINITION ON dbo.Child TO ReplayUser;
                """, cancellation);

            var selection = new GenerateScriptsSelectionSnapshot(database, GenerateScriptsSelectionMode.SpecificObjects,
                [], [new(GenerateScriptsObjectCategory.Tables, "dbo", "Parent")]);
            var defaults = CreateOptions(selection.Mode);
            var options = defaults with
            {
                Target = perObject ? GenerateScriptsTargetKind.ScriptFile : defaults.Target,
                FileMode = perObject ? GenerateScriptsFileMode.OneFilePerObject : defaults.FileMode,
                OutputPath = "scripts",
                Advanced = defaults.Advanced with
                {
                    TypesOfDataToScript = GenerateScriptsDataTypes.DataOnly,
                    ScriptDropAndCreate = mode,
                    ScriptUseDatabase = false
                }
            };
            var result = await GenerateAsync(profile, database, password!, selection, options, null, cancellation);
            Assert.False(result.HasErrors);
            string script = perObject
                ? Assert.Single(GenerateScriptsFileTarget.BuildFiles(result, options)).Text
                : result.ToScript();
            bool insertOnly = mode == GenerateScriptsDropAndCreate.ScriptCreate;
            await ExecuteAsync(sql, "INSERT dbo.Parent VALUES (2); INSERT dbo.Child VALUES (2);", cancellation);
            if (insertOnly)
                await ExecuteAsync(sql, "DELETE dbo.Parent WHERE Id = 1;", cancellation);

            Assert.Equal(1, await ScalarAsync(sql, "SELECT COUNT(*) FROM sys.foreign_keys", cancellation));
            await ExecuteAsync(sql, "EXECUTE AS USER = N'ReplayUser';", cancellation);
            Exception? replayError;
            try
            {
                Assert.Equal(1, await ScalarAsync(sql,
                    "SELECT HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'VIEW DEFINITION')", cancellation));
                Assert.Equal(0, await ScalarAsync(sql, "SELECT COUNT(*) FROM sys.foreign_keys", cancellation));
                replayError = await Record.ExceptionAsync(() => ExecuteScriptAsync(sql, script, cancellation));
                Assert.Equal(0, await ScalarAsync(sql, "SELECT @@TRANCOUNT", cancellation));
            }
            finally
            {
                await ExecuteAsync(sql, "REVERT;", CancellationToken.None);
            }

            Assert.Equal(2, await ScalarAsync(sql, "SELECT ParentId FROM dbo.Child", cancellation));
            Assert.Equal(2, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Parent", cancellation));
            Assert.Equal(1, await ScalarAsync(sql,
                "SELECT COUNT(*) FROM sys.foreign_keys WHERE is_disabled = 0 AND is_not_trusted = 0", cancellation));
            if (insertOnly)
                Assert.Null(replayError);
            else
            {
                var sqlError = Assert.IsType<SqlException>(replayError);
                Assert.Equal(50000, sqlError.Number);
                Assert.Equal(Localizer.CoreText("GenerateScriptsReplayRequiresDbo"), sqlError.Message);
            }
        }
        finally
        {
            await DropDatabaseAsync(sql, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    public async Task D38_DataOnlyDropAndCreateReplacesRowsAndKeepsExistingSchema(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        string database = $"TsdmD38Data{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{database}]", cancellation);
            sql.ChangeDatabase(database);
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Items (Id int IDENTITY PRIMARY KEY, Value int NOT NULL);
                INSERT dbo.Items (Value) VALUES (42);
                """, cancellation);
            await ExecuteAsync(sql, "CREATE VIEW dbo.vItems AS SELECT Value FROM dbo.Items", cancellation);

            var selection = new GenerateScriptsSelectionSnapshot(database, GenerateScriptsSelectionMode.EntireDatabase, [], []);
            var defaults = CreateOptions(selection.Mode);
            var options = defaults with
            {
                Advanced = defaults.Advanced with
                {
                    TypesOfDataToScript = GenerateScriptsDataTypes.DataOnly,
                    ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDropAndCreate
                }
            };
            var result = await GenerateAsync(profile, database, password!, selection, options, null, cancellation);
            Assert.All(result.Units, unit =>
            {
                if (unit.Kind != GenerateScriptsUnitKind.DatabaseContext)
                    Assert.Equal("Items", unit.ObjectName);
            });
            string script = result.ToScript();
            Assert.DoesNotContain("DROP ", script, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CREATE ", script, StringComparison.OrdinalIgnoreCase);

            await ExecuteAsync(sql, "UPDATE dbo.Items SET Value = 99; INSERT dbo.Items (Value) VALUES (100); SET ROWCOUNT 1;", cancellation);
            await ExecuteScriptAsync(sql, script, cancellation);
            Assert.Equal(42, await ScalarAsync(sql, "SELECT Value FROM dbo.vItems", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Items WHERE Id = 1", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Items", cancellation));
        }
        finally
        {
            await DropDatabaseAsync(sql, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    public async Task DLG009_7_StreamedFileExportExceeding50MbReplaysAndInMemoryTargetRefusesIt(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"Tsdm575Src{Guid.NewGuid():N}";
        string target = $"Tsdm575Tgt{Guid.NewGuid():N}";
        string dir = Path.Combine(Path.GetTempPath(), $"tsdm-575-int-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{source}]", cancellation);
            await ExecuteAsync(sql, $"CREATE DATABASE [{target}]", cancellation);
            sql.ChangeDatabase(source);
            // 1,400 rows x 40,000-char payload = ~56 MB of generated INSERT script (> 50 MB limit).
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Categories (
                    CategoryId int IDENTITY(1, 1) PRIMARY KEY,
                    Name nvarchar(50) NOT NULL
                );
                CREATE TABLE dbo.LargePayloads (
                    Id int IDENTITY(100, 1) PRIMARY KEY,
                    CategoryId int NOT NULL CONSTRAINT FK_LargePayloads_Categories REFERENCES dbo.Categories (CategoryId),
                    Payload nvarchar(max) NOT NULL
                );
                INSERT dbo.Categories (Name) VALUES (N'Primary');
                WITH Numbers AS (
                    SELECT 1 AS N
                    UNION ALL
                    SELECT N + 1 FROM Numbers WHERE N < 1400
                )
                INSERT dbo.LargePayloads (CategoryId, Payload)
                SELECT 1, CAST(N AS nvarchar(10)) + N':' + REPLICATE(CAST(N'A' AS nvarchar(max)), 40000)
                FROM Numbers
                OPTION (MAXRECURSION 0);
                """, cancellation);

            long expectedTotalBytes = Assert.IsType<long>(await ScalarAsync(sql,
                "SELECT SUM(CAST(DATALENGTH(Payload) AS bigint)) FROM dbo.LargePayloads", cancellation));

            var selection = new GenerateScriptsSelectionSnapshot(
                source, GenerateScriptsSelectionMode.SpecificObjects, [GenerateScriptsObjectCategory.Tables], []);
            var generator = new SmoGenerateScriptsGenerator(async token =>
            {
                var connection = CreateScriptingConnection(profile, source, password!);
                await connection.OpenAsync(token);
                return connection;
            });

            // 1. In-memory target (Clipboard / NewQueryWindow) refuses scripts over 50 MB.
            var memoryDefaults = CreateOptions(selection.Mode);
            var memoryOptions = memoryDefaults with
            {
                Target = GenerateScriptsTargetKind.NewQueryWindow,
                Advanced = memoryDefaults.Advanced with
                {
                    ScriptUseDatabase = false,
                    TypesOfDataToScript = GenerateScriptsDataTypes.SchemaAndData
                }
            };
            using (var memorySink = new GenerateScriptsInMemorySink())
            {
                var limitError = await Assert.ThrowsAsync<GenerateScriptsScriptSizeLimitException>(() =>
                    generator.GenerateToSinkAsync(selection, memoryOptions, memorySink, cancellationToken: cancellation));
                Assert.Equal(GenerateScriptsScriptSizeLimitException.DefaultLimitBytes, limitError.LimitBytes);
                Assert.Contains("Save as script file", limitError.Message, StringComparison.Ordinal);
            }

            // 2. File target streams the > 50 MB script to disk in dependency order.
            string scriptPath = Path.Combine(dir, "large-export.sql");
            var fileOptions = memoryOptions with
            {
                Target = GenerateScriptsTargetKind.ScriptFile,
                FileMode = GenerateScriptsFileMode.SingleFile,
                OutputPath = scriptPath
            };
            using (var fileSink = new GenerateScriptsFileSink(fileOptions))
            {
                await generator.GenerateToSinkAsync(selection, fileOptions, fileSink, cancellationToken: cancellation);
                await fileSink.CompleteAsync(cancellation);
            }

            long fileLength = new FileInfo(scriptPath).Length;
            Assert.True(fileLength > GenerateScriptsScriptSizeLimitException.DefaultLimitBytes,
                $"Expected exported file to exceed 50 MB, got {fileLength:N0} bytes.");

            // 3. Replay the > 50 MB file batch-by-batch against an empty target database.
            sql.ChangeDatabase(target);
            await ExecuteScriptFileStreamedAsync(sql, scriptPath, cancellation);

            Assert.Equal(1, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Categories", cancellation));
            Assert.Equal(1400, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.LargePayloads", cancellation));
            Assert.Equal(100, await ScalarAsync(sql, "SELECT MIN(Id) FROM dbo.LargePayloads", cancellation));
            Assert.Equal(1499, await ScalarAsync(sql, "SELECT MAX(Id) FROM dbo.LargePayloads", cancellation));
            Assert.Equal(expectedTotalBytes, await ScalarAsync(sql,
                "SELECT SUM(CAST(DATALENGTH(Payload) AS bigint)) FROM dbo.LargePayloads", cancellation));
        }
        finally
        {
            await DropDatabaseAsync(sql, target);
            await DropDatabaseAsync(sql, source);
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    [Theory]
    [InlineData(15417, GenerateScriptsFileMode.SingleFile)]
    [InlineData(15417, GenerateScriptsFileMode.OneFilePerObject)]
    public async Task DLG009_7_StreamedDataOnlyFileTargetReplays(int port, GenerateScriptsFileMode fileMode)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string database = $"Tsdm575DataOnly{Guid.NewGuid():N}";
        string dir = Path.Combine(Path.GetTempPath(), $"tsdm-575-do-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{database}]", cancellation);
            sql.ChangeDatabase(database);
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Parent (Id int IDENTITY PRIMARY KEY, Name nvarchar(50) NOT NULL);
                CREATE TABLE dbo.Child (Id int IDENTITY PRIMARY KEY, ParentId int NOT NULL REFERENCES dbo.Parent (Id), Note nvarchar(50) NOT NULL);
                INSERT dbo.Parent (Name) VALUES (N'O''Brien');
                INSERT dbo.Child (ParentId, Note) VALUES (1, N'First');
                """, cancellation);

            var selection = new GenerateScriptsSelectionSnapshot(
                database, GenerateScriptsSelectionMode.SpecificObjects, [GenerateScriptsObjectCategory.Tables], []);
            var defaults = CreateOptions(selection.Mode);
            string outputPath = fileMode == GenerateScriptsFileMode.SingleFile
                ? Path.Combine(dir, "data.sql")
                : Path.Combine(dir, "objects");
            var options = defaults with
            {
                Target = GenerateScriptsTargetKind.ScriptFile,
                FileMode = fileMode,
                OutputPath = outputPath,
                Advanced = defaults.Advanced with
                {
                    ScriptUseDatabase = false,
                    TypesOfDataToScript = GenerateScriptsDataTypes.DataOnly,
                    ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDropAndCreate
                }
            };

            var generator = new SmoGenerateScriptsGenerator(async token =>
            {
                var connection = CreateScriptingConnection(profile, database, password!);
                await connection.OpenAsync(token);
                return connection;
            });

            using (var sink = new GenerateScriptsFileSink(options))
            {
                await generator.GenerateToSinkAsync(selection, options, sink, cancellationToken: cancellation);
                await sink.CompleteAsync(cancellation);
            }

            await ExecuteAsync(sql, "UPDATE dbo.Child SET Note = N'Changed'; UPDATE dbo.Parent SET Name = N'Changed';", cancellation);

            if (fileMode == GenerateScriptsFileMode.SingleFile)
            {
                await ExecuteScriptFileStreamedAsync(sql, outputPath, cancellation);
            }
            else
            {
                // Replay Parent then Child.
                await ExecuteScriptFileStreamedAsync(sql, Path.Combine(outputPath, "dbo.Parent.Table.sql"), cancellation);
                await ExecuteScriptFileStreamedAsync(sql, Path.Combine(outputPath, "dbo.Child.Table.sql"), cancellation);
            }

            Assert.Equal("O'Brien", await ScalarAsync(sql, "SELECT Name FROM dbo.Parent WHERE Id = 1", cancellation));
            Assert.Equal("First", await ScalarAsync(sql, "SELECT Note FROM dbo.Child WHERE Id = 1", cancellation));
        }
        finally
        {
            await DropDatabaseAsync(sql, database);
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static async Task ExecuteScriptFileStreamedAsync(SqlConnection sql, string path, CancellationToken cancellation)
    {
        using var reader = new StreamReader(path);
        var batch = new System.Text.StringBuilder();
        while (await reader.ReadLineAsync(cancellation) is { } line)
        {
            if (string.Equals(line.Trim(), "GO", StringComparison.OrdinalIgnoreCase))
            {
                if (batch.Length > 0)
                {
                    await ExecuteAsync(sql, batch.ToString(), cancellation);
                    batch.Clear();
                }
                continue;
            }
            if (batch.Length > 0)
                batch.Append('\n');
            batch.Append(line);
        }
        if (batch.Length > 0)
            await ExecuteAsync(sql, batch.ToString(), cancellation);
    }
}
