using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>D-37: SMO generation written to one file per object, with an object that fails to
/// script (DLG-009 §5, §7 rules 8, 10, 13; §11 #11, #12).</summary>
public partial class GenerateScriptsReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG009_11_12_OneFilePerObjectSkipsFailedObjectAndFilesReplay(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmD37Src{Guid.NewGuid():N}";
        string target = $"TsdmD37Tgt{Guid.NewGuid():N}";
        string directory = Path.Combine(Path.GetTempPath(), $"tsdm-d37-{Guid.NewGuid():N}");
        var created = new List<string>();
        try
        {
            foreach (string name in new[] { source, target })
            {
                await ExecuteAsync(sql, $"CREATE DATABASE [{name}]", cancellation);
                created.Add(name);
            }
            sql.ChangeDatabase(source);
            await ExecuteAsync(sql, "CREATE TABLE dbo.Customers (CustomerId int NOT NULL PRIMARY KEY, Name nvarchar(50) NOT NULL)", cancellation);
            await ExecuteAsync(sql, "CREATE VIEW dbo.vCustomers AS SELECT CustomerId, Name FROM dbo.Customers", cancellation);
            await ExecuteAsync(sql, "CREATE PROCEDURE dbo.uspGetCustomers AS SELECT CustomerId, Name FROM dbo.vCustomers", cancellation);
            // DLG-009 §7 rule 13: encrypted modules cannot be scripted.
            await ExecuteAsync(sql, "CREATE PROCEDURE dbo.uspSecret WITH ENCRYPTION AS SELECT 42 AS Answer", cancellation);
            sql.ChangeDatabase("master");

            var selection = new GenerateScriptsSelectionSnapshot(
                source,
                GenerateScriptsSelectionMode.SpecificObjects,
                [
                    GenerateScriptsObjectCategory.Tables,
                    GenerateScriptsObjectCategory.Views,
                    GenerateScriptsObjectCategory.StoredProcedures
                ],
                []);
            var baseline = CreateOptions(GenerateScriptsSelectionMode.SpecificObjects);
            var options = baseline with
            {
                Target = GenerateScriptsTargetKind.ScriptFile,
                FileMode = GenerateScriptsFileMode.OneFilePerObject,
                OutputPath = directory,
                Advanced = baseline.Advanced with { ContinueScriptingOnError = true, ScriptUseDatabase = false }
            };

            // Continue scripting on Error = False stops at the encrypted procedure.
            var stopped = await Assert.ThrowsAsync<GenerateScriptsException>(() => GenerateAsync(
                profile, source, password!, selection,
                options with { Advanced = options.Advanced with { ContinueScriptingOnError = false } },
                null, cancellation));
            Assert.Equal("dbo.uspSecret", stopped.ObjectName);

            // True reports the failure and still scripts the rest.
            var result = await GenerateAsync(profile, source, password!, selection, options, null, cancellation);
            var failed = Assert.Single(result.Units, u => u.Failed);
            Assert.Equal("uspSecret", failed.ObjectName);

            var files = GenerateScriptsFileTarget.BuildFiles(result, options);
            await GenerateScriptsFileTarget.WriteAsync(files, options, cancellationToken: cancellation);
            Assert.Equal(
                ["dbo.Customers.Table.sql", "dbo.uspGetCustomers.StoredProcedure.sql", "dbo.vCustomers.View.sql"],
                Directory.GetFiles(directory).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray());

            // The files, run in generation order, recreate the objects on an empty database.
            sql.ChangeDatabase(target);
            foreach (var file in files)
            {
                var decoded = TextFileCodec.Decode(await File.ReadAllBytesAsync(file.Path, cancellation));
                Assert.Equal(LineEndingStyle.CrLf, decoded.Format.LineEnding);
                await ExecuteScriptAsync(sql, decoded.Text, cancellation);
            }
            await ExecuteAsync(sql, "INSERT dbo.Customers (CustomerId, Name) VALUES (1, N'Orlando')", cancellation);
            Assert.Equal(1, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.vCustomers", cancellation));
            await ExecuteAsync(sql, "EXEC dbo.uspGetCustomers", cancellation);
        }
        finally
        {
            foreach (string name in created)
                await DropDatabaseAsync(sql, name);
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
