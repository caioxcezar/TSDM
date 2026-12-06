using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>O-26: Object Explorer ▸ Scripting options mapped to SMO (OE-006 §7.2, §9).</summary>
[Collection(nameof(SmoScriptingCollection))]
public class ScriptingOptionsTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE006_ScriptingOptionsShapeTheScript(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        // Both names contain ']' so the database context and the object name must double it.
        string source = $"TsdmO26]{Guid.NewGuid():N}";
        string target = $"TsdmO26Target{Guid.NewGuid():N}";
        string quotedSource = "[" + source.Replace("]", "]]", StringComparison.Ordinal) + "]";
        var created = new List<string>();
        try
        {
            foreach (string name in new[] { quotedSource, $"[{target}]" })
            {
                await ExecuteAsync(sql, $"CREATE DATABASE {name}", cancellation);
                created.Add(name);
            }

            sql.ChangeDatabase(source);
            await ExecuteAsync(sql, "CREATE SCHEMA scripted", cancellation);
            await ExecuteAsync(sql, """
                CREATE TABLE scripted.[Odd]]Name] (
                    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_Odd]]Name] PRIMARY KEY,
                    [Label]]Text] nvarchar(20) NOT NULL CONSTRAINT DF_Odd DEFAULT N'x'
                )
                """, cancellation);

            await using var scriptingConnection = new SqlConnection(new SqlConnectionStringBuilder
            {
                DataSource = profile.Server,
                InitialCatalog = source,
                UserID = profile.Login,
                Password = password,
                TrustServerCertificate = true,
                Pooling = false
            }.ConnectionString);
            var server = new Server(new ServerConnection(scriptingConnection));
            var table = server.Databases[source].Tables["Odd]Name", "scripted"];

            // Defaults: Script USE <database> on, batches delimited by GO.
            string withUse = SmoScripter.Script(server, [table.Urn], ScriptingSettings.Default);
            Assert.StartsWith($"USE {quotedSource}\nGO\n", withUse, StringComparison.Ordinal);
            Assert.Contains("CREATE TABLE [scripted].[Odd]]Name]", withUse, StringComparison.Ordinal);
            Assert.Contains("[Label]]Text]", withUse, StringComparison.Ordinal);
            Assert.Contains("CONSTRAINT [PK_Odd]]Name] PRIMARY KEY", withUse, StringComparison.Ordinal);
            Assert.Contains("/****** Object:", withUse, StringComparison.Ordinal);

            // OE-006 #12: turning off Script USE <database> removes the USE batch.
            var noUse = ScriptingSettings.Default with { ScriptUseDatabase = false, IncludeHeaders = false };
            string withoutUse = SmoScripter.Script(server, [table.Urn], noUse);
            var batches = BatchSplitter.Split(withoutUse);
            Assert.DoesNotContain(batches, b => b.Text.TrimStart().StartsWith("USE ", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("/****** Object:", withoutUse, StringComparison.Ordinal);
            Assert.Contains("CREATE TABLE [scripted].[Odd]]Name]", withoutUse, StringComparison.Ordinal);

            // OE-006 #14: the doubled bracket replays to the same name on an empty database.
            sql.ChangeDatabase(target);
            await ExecuteAsync(sql, "CREATE SCHEMA scripted", cancellation);
            foreach (var batch in batches)
                await ExecuteAsync(sql, batch.Text, cancellation);
            Assert.Equal("Odd]Name|Label]Text|1|PK_Odd]Name", await ScalarAsync(sql, """
                SELECT CONCAT(t.name, '|', COL_NAME(t.object_id, 2), '|',
                    COLUMNPROPERTY(t.object_id, 'Id', 'IsIdentity'), '|', OBJECT_NAME(k.object_id))
                FROM sys.tables t JOIN sys.key_constraints k ON k.parent_object_id = t.object_id AND k.type = 'PK'
                WHERE t.object_id = OBJECT_ID(N'scripted.[Odd]]Name]')
                """, cancellation));

            // Undelimited output keeps the batches but writes no separator lines.
            string undelimited = SmoScripter.Script(server, [table.Urn], noUse with { DelimitStatements = false });
            Assert.DoesNotContain(undelimited.Split('\n'), line => line.Trim() == "GO");
        }
        finally
        {
            sql.ChangeDatabase("master");
            SqlPools.ClearBeforeRollbackImmediate();
            foreach (string name in created)
                await ExecuteAsync(sql, $"ALTER DATABASE {name} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {name}", CancellationToken.None);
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
}
