using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

[Collection(nameof(SmoScriptingCollection))]
public class SmoReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task F23_SmoBatchesReplaySelectedCatalogAndData(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        string source = $"TsdmSource{Guid.NewGuid():N}";
        string target = $"TsdmTarget{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            foreach (string name in new[] { source, target })
            {
                await ExecuteAsync(sql, $"CREATE DATABASE [{name}]", cancellation);
                created.Add(name);
            }

            sql.ChangeDatabase(source);
            foreach (string batch in FixtureBatches)
                await ExecuteAsync(sql, batch, cancellation);

            // SMO clones the source connection for data reads. Pass it before SqlClient hides the password.
            var sourceOptions = new SqlConnectionStringBuilder
            {
                DataSource = profile.Server,
                InitialCatalog = source,
                UserID = profile.Login,
                Password = password,
                TrustServerCertificate = true,
                Pooling = false
            };
            await using var scriptingConnection = new SqlConnection(sourceOptions.ConnectionString);
            var server = new Server(new ServerConnection(scriptingConnection));
            var database = server.Databases[source];
            Urn child = database.Tables["Child]", "replay"].Urn;
            Urn[] roots =
            [
                database.StoredProcedures["ReadChildren", "replay"].Urn,
                database.Views["Children", "replay"].Urn,
                child
            ];
            var options = new ScriptingOptions
            {
                SchemaQualify = true,
                IncludeDatabaseContext = false,
                WithDependencies = true,
                DriAll = true,
                Indexes = true,
                Permissions = true,
                ExtendedProperties = true
            };

            var withContext = new ScriptingOptions(options) { IncludeDatabaseContext = true };
            Assert.Contains(SmoScripter.ScriptBatches(server, [child], withContext),
                batch => batch.Trim().Equals($"USE [{source}]", StringComparison.OrdinalIgnoreCase));

            var withoutExtras = new ScriptingOptions(options)
            {
                WithDependencies = false,
                Indexes = false,
                ExtendedProperties = false
            };
            string[] minimal = SmoScripter.ScriptBatches(server, [child], withoutExtras).ToArray();
            Assert.DoesNotContain(minimal, batch => batch.Contains("IX_Child", StringComparison.Ordinal));
            Assert.DoesNotContain(minimal, batch => batch.Contains("sp_addextendedproperty", StringComparison.OrdinalIgnoreCase));

            var expected = await SnapshotAsync(sql, cancellation);
            var prerequisites = new ScriptingOptions { SchemaQualify = true };
            string[] setup = SmoScripter.ScriptBatches(server,
                [database.Schemas["replay"].Urn, database.Roles["FixtureReader"].Urn], prerequisites).ToArray();
            string[] schema = SmoScripter.ScriptBatches(server, roots, options).ToArray();
            Assert.DoesNotContain(schema, batch => batch.TrimStart().StartsWith("USE ", StringComparison.OrdinalIgnoreCase));
            sql.ChangeDatabase(target);
            foreach (string batch in setup.Concat(schema))
                await ExecuteAsync(sql, batch, cancellation);
            Assert.Equal(expected, await SnapshotAsync(sql, cancellation));
            Assert.Equal(0, await ScalarAsync(sql, "SELECT COUNT(*) FROM replay.[Child]]]", cancellation));

            var dataOnly = new ScriptingOptions { ScriptSchema = false, ScriptData = true, SchemaQualify = true, WithDependencies = true };
            foreach (string batch in SmoScripter.ScriptBatches(server, [database.Tables["Parent", "replay"].Urn, child], dataOnly))
                await ExecuteAsync(sql, batch, cancellation);
            Assert.Equal("7|caf\u00e9|0102", await ScalarAsync(sql,
                "SELECT CONCAT(Id, '|', Label, '|', CONVERT(varchar(4), Payload, 2)) FROM replay.[Child]]]", cancellation));
            Assert.Equal("7|CAFÉ", await ScalarAsync(sql, "EXEC replay.ReadChildren", cancellation));

            var drops = new ScriptingOptions { ScriptDrops = true, IncludeIfNotExists = true, SchemaQualify = true };
            foreach (string batch in SmoScripter.ScriptBatches(server, [roots[0]], drops))
            {
                await ExecuteAsync(sql, batch, cancellation);
                await ExecuteAsync(sql, batch, cancellation);
            }
            Assert.Equal(DBNull.Value, await ScalarAsync(sql, "SELECT OBJECT_ID(N'replay.ReadChildren')", cancellation));
        }
        finally
        {
            sql.ChangeDatabase("master");
            SqlPools.ClearBeforeRollbackImmediate();
            foreach (string name in created)
                await ExecuteAsync(sql, $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]", CancellationToken.None);
        }
    }

    private static async Task ExecuteAsync(SqlConnection sql, string batch, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(batch, sql);
        await command.ExecuteNonQueryAsync(cancellation);
    }

    private static async Task<object?> ScalarAsync(SqlConnection sql, string batch, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(batch, sql);
        return await command.ExecuteScalarAsync(cancellation);
    }

    private static async Task<string[]> SnapshotAsync(SqlConnection sql, CancellationToken cancellation)
    {
        var snapshots = new List<string>();
        foreach (string query in CatalogQueries)
        {
            await using var command = new SqlCommand(query + " FOR JSON PATH, INCLUDE_NULL_VALUES", sql);
            await using var reader = await command.ExecuteReaderAsync(cancellation);
            var json = new System.Text.StringBuilder();
            while (await reader.ReadAsync(cancellation))
                json.Append(reader.GetString(0));
            snapshots.Add(json.ToString());
        }
        return snapshots.ToArray();
    }

    private static readonly string[] FixtureBatches =
    [
        "CREATE SCHEMA replay",
        "CREATE ROLE FixtureReader",
        "CREATE TABLE replay.Parent (Id int NOT NULL CONSTRAINT PK_Parent PRIMARY KEY)",
        """
        CREATE TABLE replay.[Child]]] (
            Id int IDENTITY(7, 2) NOT NULL CONSTRAINT PK_Child PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_Child REFERENCES replay.Parent(Id),
            Label nvarchar(30) NOT NULL CONSTRAINT DF_Child DEFAULT N'none',
            Payload varbinary(2) NULL,
            CONSTRAINT CK_Child CHECK (LEN(Label) > 0)
        );
        CREATE INDEX IX_Child ON replay.[Child]]](ParentId DESC) INCLUDE (Label);
        """,
        "CREATE FUNCTION replay.DisplayLabel(@label nvarchar(30)) RETURNS nvarchar(30) AS BEGIN RETURN UPPER(@label); END",
        "CREATE VIEW replay.Children AS SELECT Id, replay.DisplayLabel(Label) AS Label FROM replay.[Child]]]",
        "CREATE PROCEDURE replay.ReadChildren AS SELECT CONCAT(Id, '|', Label) FROM replay.Children",
        "GRANT SELECT ON replay.Children TO FixtureReader",
        """
        EXEC sys.sp_addextendedproperty @name=N'Fixture', @value=N'Replay',
            @level0type=N'SCHEMA', @level0name=N'replay', @level1type=N'TABLE', @level1name=N'Child]';
        INSERT replay.Parent VALUES (1);
        INSERT replay.[Child]]] (ParentId, Label, Payload) VALUES (1, N'café', 0x0102);
        """
    ];

    private static readonly string[] CatalogQueries =
    [
        """
        SELECT o.name, o.type, c.name AS column_name, TYPE_NAME(c.user_type_id) AS type_name,
            c.max_length, c.is_nullable, CONVERT(int, ic.seed_value) AS seed, CONVERT(int, ic.increment_value) AS increment,
            dc.name AS default_name, dc.definition AS default_definition
        FROM sys.objects o
        LEFT JOIN sys.columns c ON c.object_id = o.object_id
        LEFT JOIN sys.identity_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
        LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
        WHERE SCHEMA_NAME(o.schema_id) = 'replay' AND o.type IN ('U','V','P','FN')
        ORDER BY o.name, c.column_id
        """,
        """
        SELECT OBJECT_NAME(i.object_id) AS table_name, i.name, i.type, i.is_primary_key,
            COL_NAME(ic.object_id, ic.column_id) AS column_name, ic.key_ordinal, ic.is_descending_key, ic.is_included_column
        FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        WHERE OBJECT_SCHEMA_NAME(i.object_id) = 'replay'
        ORDER BY table_name, i.name, ic.index_column_id
        """,
        """
        SELECT f.name, COL_NAME(fc.parent_object_id, fc.parent_column_id) AS child_column,
            OBJECT_NAME(fc.referenced_object_id) AS referenced_table,
            COL_NAME(fc.referenced_object_id, fc.referenced_column_id) AS referenced_column, f.is_not_trusted
        FROM sys.foreign_keys f JOIN sys.foreign_key_columns fc ON fc.constraint_object_id = f.object_id
        WHERE SCHEMA_NAME(f.schema_id) = 'replay' ORDER BY f.name, fc.constraint_column_id
        """,
        """
        SELECT name, definition, is_not_trusted FROM sys.check_constraints
        WHERE SCHEMA_NAME(schema_id) = 'replay' ORDER BY name
        """,
        """
        SELECT OBJECT_NAME(object_id) AS name, uses_ansi_nulls, uses_quoted_identifier
        FROM sys.sql_modules WHERE OBJECT_SCHEMA_NAME(object_id) = 'replay' ORDER BY name
        """,
        """
        SELECT USER_NAME(grantee_principal_id) AS grantee, OBJECT_NAME(major_id) AS name, permission_name, state
        FROM sys.database_permissions WHERE class = 1 AND OBJECT_SCHEMA_NAME(major_id) = 'replay'
        ORDER BY grantee, name, permission_name
        """,
        """
        SELECT name, CONVERT(nvarchar(100), value) AS value FROM sys.extended_properties
        WHERE class = 1 AND OBJECT_SCHEMA_NAME(major_id) = 'replay' ORDER BY name
        """
    ];
}
