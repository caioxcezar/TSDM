using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

[Collection(nameof(SmoScriptingCollection))]
public class RemainingObjectScriptingReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O32_ScriptAsReplaysDatabaseObjectDefinitions(int port)
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var sql = await OpenFixtureAsync(port, cancellation);
        string source = $"TsdmO32Source{Guid.NewGuid():N}";
        string target = $"TsdmO32Target{Guid.NewGuid():N}";
        var databases = new List<string>();
        try
        {
            foreach (string name in new[] { source, target })
            {
                sql.ChangeDatabase("master");
                await ExecuteAsync(sql, $"CREATE DATABASE [{name}]", cancellation);
                databases.Add(name);
                sql.ChangeDatabase(name);
                await ExecuteAsync(sql, """
                    CREATE TABLE dbo.Parent (Id int NOT NULL PRIMARY KEY);
                    CREATE TABLE dbo.Child (Id int NOT NULL, ParentId int NOT NULL, Amount int NULL);
                    """, cancellation);
            }

            sql.ChangeDatabase(source);
            await ExecuteAsync(sql, """
                ALTER TABLE dbo.Child ADD CONSTRAINT O32_Pk PRIMARY KEY (Id);
                ALTER TABLE dbo.Child ADD CONSTRAINT O32_Uq UNIQUE (ParentId, Amount);
                ALTER TABLE dbo.Child ADD CONSTRAINT O32_Fk FOREIGN KEY (ParentId)
                    REFERENCES dbo.Parent (Id) ON DELETE CASCADE;
                ALTER TABLE dbo.Child ADD CONSTRAINT O32_Ck CHECK (Amount >= 0);
                ALTER TABLE dbo.Child ADD CONSTRAINT O32_Df DEFAULT (42) FOR Amount;
                CREATE INDEX [O32_Ix]]Quote] ON dbo.Child (Amount DESC) INCLUDE (ParentId);
                CREATE STATISTICS O32_Stat ON dbo.Child (ParentId, Amount) WHERE Amount > 0;
                CREATE SYNONYM dbo.O32_Syn FOR dbo.Child;
                CREATE SEQUENCE dbo.O32_Seq AS bigint START WITH 12 INCREMENT BY 3
                    MINVALUE 12 MAXVALUE 999 CYCLE CACHE 8;
                CREATE TYPE dbo.O32_Alias FROM nvarchar(24) NOT NULL;
                """, cancellation);
            // The alias must exist before SQL Server compiles the table type definition.
            await ExecuteAsync(sql, """
                CREATE TYPE dbo.O32_TableType AS TABLE (Code dbo.O32_Alias NOT NULL, Quantity smallint NULL);
                """, cancellation);
            var expected = await SnapshotAsync(sql, CatalogSnapshotSql, cancellation);
            Assert.Equal(15, expected.Length);

            await using var scriptingConnection = new SqlConnection(
                new SqlConnectionStringBuilder(sql.ConnectionString)
                {
                    Password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD"),
                    InitialCatalog = source,
                    Pooling = false
                }.ConnectionString);
            var server = new Server(new ServerConnection(scriptingConnection));
            ScriptAsRequest[] requests =
            [
                ChildRequest(ScriptAsObjectType.Key, "O32_Pk"),
                ChildRequest(ScriptAsObjectType.Constraint, "O32_Uq"),
                ChildRequest(ScriptAsObjectType.Key, "O32_Fk"),
                ChildRequest(ScriptAsObjectType.Constraint, "O32_Ck"),
                ChildRequest(ScriptAsObjectType.Constraint, "O32_Df"),
                ChildRequest(ScriptAsObjectType.Index, "O32_Ix]Quote"),
                ChildRequest(ScriptAsObjectType.Statistics, "O32_Stat"),
                new(ScriptAsObjectType.Synonym, source, "O32_Syn", "dbo"),
                new(ScriptAsObjectType.Sequence, source, "O32_Seq", "dbo"),
                new(ScriptAsObjectType.Type, source, "O32_Alias", "dbo"),
                new(ScriptAsObjectType.Type, source, "O32_TableType", "dbo")
            ];

            Assert.Throws<SmoScriptingException>(() => ObjectExplorerScriptRunner.Generate(
                server, ChildRequest(ScriptAsObjectType.Statistics, "O32_Pk"),
                ScriptAsAction.Create, ScriptingSettings.Default));

            var settings = ScriptingSettings.Default with { ScriptUseDatabase = false };
            sql.ChangeDatabase(target);
            foreach (var request in requests)
                await ReplayAsync(sql, ObjectExplorerScriptRunner.Generate(server, request, ScriptAsAction.Create, settings), cancellation);
            Assert.Equal(expected, await SnapshotAsync(sql, CatalogSnapshotSql, cancellation));

            foreach (var request in requests.Reverse())
            {
                // The table type depends on the alias type, so drop dependent objects before their prerequisites.
                await ReplayAsync(sql, ObjectExplorerScriptRunner.Generate(server, request, ScriptAsAction.Drop, settings), cancellation);
            }
            Assert.Empty(await SnapshotAsync(sql, CatalogSnapshotSql, cancellation));

            ScriptAsRequest ChildRequest(ScriptAsObjectType type, string name) =>
                new(type, source, name, ParentSchemaName: "dbo", ParentObjectName: "Child");
        }
        finally
        {
            sql.ChangeDatabase("master");
            SqlPools.ClearBeforeRollbackImmediate();
            foreach (string name in databases)
                await ExecuteAsync(sql, $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O32_ScriptAsReplaysServerEventSessionWithIndependentHeaderOptions(int port)
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var sql = await OpenFixtureAsync(port, cancellation);
        string name = $"TsdmO32{Guid.NewGuid():N}";
        string snapshot = $"""
            SELECT CONCAT('session|', max_memory, '|', event_retention_mode, '|', max_dispatch_latency, '|', track_causality, '|', startup_state)
                FROM sys.server_event_sessions WHERE name = N'{name}'
            UNION ALL
            SELECT CONCAT('event|', e.package, '|', e.name)
                FROM sys.server_event_session_events e JOIN sys.server_event_sessions s ON s.event_session_id = e.event_session_id
                WHERE s.name = N'{name}'
            UNION ALL
            SELECT CONCAT('action|', a.package, '|', a.name)
                FROM sys.server_event_session_actions a JOIN sys.server_event_sessions s ON s.event_session_id = a.event_session_id
                WHERE s.name = N'{name}'
            UNION ALL
            SELECT CONCAT('target|', t.package, '|', t.name)
                FROM sys.server_event_session_targets t JOIN sys.server_event_sessions s ON s.event_session_id = t.event_session_id
                WHERE s.name = N'{name}';
            """;
        try
        {
            await ExecuteAsync(sql, $"""
                CREATE EVENT SESSION [{name}] ON SERVER
                ADD EVENT sqlserver.sql_batch_completed (ACTION(sqlserver.session_id))
                ADD TARGET package0.ring_buffer
                WITH (MAX_MEMORY = 2048 KB, MAX_DISPATCH_LATENCY = 7 SECONDS, TRACK_CAUSALITY = ON);
                """, cancellation);
            var expected = await SnapshotAsync(sql, snapshot, cancellation);
            Assert.Equal(4, expected.Length);

            var server = new Server(new ServerConnection(sql));
            var request = new ScriptAsRequest(ScriptAsObjectType.Session, "", name);
            var settings = ScriptingSettings.Default with { CheckObjectExistence = true };
            foreach (var (descriptive, parameters) in new[] { (true, false), (false, false), (true, true), (false, true) })
            {
                string script = ObjectExplorerScriptRunner.Generate(
                    server, request, ScriptAsAction.DropAndCreate,
                    settings with { IncludeHeaders = descriptive, IncludeScriptingParametersHeader = parameters });
                Assert.StartsWith("USE [master]\nGO\n", script, StringComparison.Ordinal);
                if (descriptive)
                    Assert.Contains($"/****** Object:  Extended Events Session [{name}]    Script Date:", script, StringComparison.Ordinal);
                else
                    Assert.DoesNotContain("/****** Object:", script, StringComparison.Ordinal);

                if (parameters)
                    Assert.Contains($"/****** Scripting parameters: Script USE <database> = True, Check for object existence = True, Delimit individual statements = True, Include descriptive headers = {descriptive} ******/", script, StringComparison.Ordinal);
                else
                    Assert.DoesNotContain("/****** Scripting parameters:", script, StringComparison.Ordinal);

                Assert.True(script.IndexOf("DROP EVENT SESSION", StringComparison.Ordinal) <
                    script.IndexOf("CREATE EVENT SESSION", StringComparison.Ordinal));
                await ReplayAsync(sql, script, cancellation);
                Assert.Equal(expected, await SnapshotAsync(sql, snapshot, cancellation));
            }
        }
        finally
        {
            await ExecuteAsync(sql, $"""
                IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'{name}')
                    DROP EVENT SESSION [{name}] ON SERVER;
                """, CancellationToken.None);
        }
    }

    private static async Task<SqlConnection> OpenFixtureAsync(int port, CancellationToken cancellation)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        return await SqlConnections.OpenAsync(profile, password!, cancellation);
    }

    private static async Task ReplayAsync(SqlConnection sql, string script, CancellationToken cancellation)
    {
        Assert.NotEmpty(script);
        foreach (var batch in BatchSplitter.Split(script))
            await ExecuteAsync(sql, batch.Text, cancellation);
    }

    private static async Task ExecuteAsync(SqlConnection sql, string batch, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(batch, sql);
        await command.ExecuteNonQueryAsync(cancellation);
    }

    private static async Task<string[]> SnapshotAsync(SqlConnection sql, string query, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(query, sql);
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        var rows = new List<string>();
        while (await reader.ReadAsync(cancellation))
            rows.Add(reader.GetString(0));
        return rows.Order(StringComparer.Ordinal).ToArray();
    }

    private const string CatalogSnapshotSql = """
        SELECT CONCAT(i.name, '|', i.type, '|', i.is_unique, '|', i.is_primary_key, '|', i.is_unique_constraint,
            '|', c.name, '|', ic.key_ordinal, '|', ic.is_descending_key, '|', ic.is_included_column)
        FROM sys.indexes i
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.object_id = OBJECT_ID('dbo.Child') AND i.name LIKE 'O32[_]%'
        UNION ALL
        SELECT CONCAT(f.name, '|', OBJECT_NAME(f.referenced_object_id), '|', COL_NAME(fc.parent_object_id, fc.parent_column_id),
            '|', COL_NAME(fc.referenced_object_id, fc.referenced_column_id), '|', f.delete_referential_action)
        FROM sys.foreign_keys f JOIN sys.foreign_key_columns fc ON fc.constraint_object_id = f.object_id
        WHERE f.parent_object_id = OBJECT_ID('dbo.Child')
        UNION ALL
        SELECT CONCAT(name, '|', definition, '|', is_not_trusted) FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID('dbo.Child')
        UNION ALL
        SELECT CONCAT(name, '|', COL_NAME(parent_object_id, parent_column_id), '|', definition) FROM sys.default_constraints
        WHERE parent_object_id = OBJECT_ID('dbo.Child')
        UNION ALL
        SELECT CONCAT(s.name, '|', s.filter_definition, '|', sc.stats_column_id, '|', c.name)
        FROM sys.stats s JOIN sys.stats_columns sc ON sc.object_id = s.object_id AND sc.stats_id = s.stats_id
        JOIN sys.columns c ON c.object_id = sc.object_id AND c.column_id = sc.column_id
        WHERE s.object_id = OBJECT_ID('dbo.Child') AND s.name = 'O32_Stat'
        UNION ALL
        SELECT CONCAT(name, '|', base_object_name) FROM sys.synonyms WHERE name = 'O32_Syn'
        UNION ALL
        SELECT CONCAT(name, '|', TYPE_NAME(user_type_id), '|', CONVERT(bigint, start_value), '|', CONVERT(bigint, increment),
            '|', CONVERT(bigint, minimum_value), '|', CONVERT(bigint, maximum_value), '|', is_cycling, '|', cache_size) FROM sys.sequences WHERE name = 'O32_Seq'
        UNION ALL
        SELECT CONCAT(name, '|', TYPE_NAME(system_type_id), '|', max_length, '|', is_nullable)
        FROM sys.types WHERE name = 'O32_Alias'
        UNION ALL
        SELECT CONCAT(t.name, '|', c.column_id, '|', c.name, '|', TYPE_NAME(c.user_type_id), '|', c.is_nullable)
        FROM sys.table_types t JOIN sys.columns c ON c.object_id = t.type_table_object_id WHERE t.name = 'O32_TableType';
        """;
}
