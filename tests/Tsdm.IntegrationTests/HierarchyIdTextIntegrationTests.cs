using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class HierarchyIdTextIntegrationTests
{
    private static string Password()
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return password!;
    }

    /// <summary>Paths that put every label range's first and last value in a real level, a fake
    /// (dotted) level and a deeper level, plus seeded random paths across all ranges.</summary>
    private static List<string> SamplePaths()
    {
        var ranges = HierarchyIdText.Ranges;
        var lowest = ranges[0].Minimum;
        var highest = ranges[^1].Maximum;
        var paths = new List<string> { "/" };
        foreach (var range in ranges)
        {
            foreach (var label in new[] { range.Minimum, range.Maximum })
            {
                paths.Add(Invariant($"/{label}/"));
                paths.Add(Invariant($"/1/{label}/3/"));
                // A fake level encodes label + 1, so its labels run from lowest - 1 to highest - 1.
                foreach (var fake in new[] { label - 1, label })
                {
                    if (fake >= lowest - 1 && fake <= highest - 1)
                        paths.Add(Invariant($"/{fake}.5/"));
                }
            }
        }

        var random = new Random(676);
        for (var i = 0; i < 2000; i++)
        {
            var levels = new List<string>();
            for (var level = random.Next(1, 6); level > 0; level--)
            {
                var labels = new List<long>();
                for (var part = random.Next(1, 4); part > 0; part--)
                {
                    var range = ranges[random.Next(ranges.Count)];
                    labels.Add(range.Minimum + random.NextInt64(range.Maximum - range.Minimum));
                }

                levels.Add(string.Join('.', labels.Select(label => label.ToString(CultureInfo.InvariantCulture))));
            }

            paths.Add("/" + string.Join('/', levels) + "/");
        }

        return paths;
    }

    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task RS001_DecodedHierarchyIdMatchesServerText(int port)
    {
        var token = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true };
        await using var connection = await SqlConnections.OpenAsync(profile, Password(), token, pooled: false);

        var table = new DataTable();
        table.Columns.Add("Path", typeof(string));
        foreach (var path in SamplePaths())
            table.Rows.Add(path);

        await using (var create = new SqlCommand("CREATE TABLE #paths (Path nvarchar(4000) NOT NULL);", connection))
            await create.ExecuteNonQueryAsync(token);
        using (var copy = new SqlBulkCopy(connection) { DestinationTableName = "#paths" })
            await copy.WriteToServerAsync(table, token);

        await using var query = new SqlCommand(
            "SELECT Path, CAST(hierarchyid::Parse(Path) AS varbinary(892)), hierarchyid::Parse(Path).ToString(), " +
            "CAST(hierarchyid::Parse(Path) AS hierarchyid) FROM #paths;", connection);
        await using var reader = await query.ExecuteReaderAsync(token);
        var count = 0;
        while (await reader.ReadAsync(token))
        {
            var expected = reader.GetString(2);
            Assert.Equal(expected, HierarchyIdText.Decode((byte[])reader.GetValue(1)));
            // The display path decodes the hierarchyid column itself, as the results grid does.
            Assert.Equal(expected, SqlDisplayValue.Read(reader, 3, SqlDisplayValue.TypeName(reader.GetDataTypeName(3))));
            count++;
        }

        Assert.Equal(table.Rows.Count, count);
    }
}
