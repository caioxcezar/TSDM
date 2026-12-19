using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class StandardReportTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private const string SampleJson = """
        {
          "id": "Sample",
          "scope": "database",
          "title": "ReportIndexUsageStatistics",
          "permission": "VIEW DATABASE STATE",
          "parameters": [ "DatabaseName" ],
          "queries": [
            { "name": "summary", "sql": "SELECT 1 AS total" },
            { "name": "rows", "sql": "SELECT name, size FROM t" }
          ],
          "blocks": [
            { "type": "heading", "title": "ReportIndexUsage" },
            { "type": "keyValue", "query": "summary", "fields": [ { "label": "ReportUserReads", "column": "total", "format": "integer" } ] },
            { "type": "pieChart", "title": "ReportConnectionsByLogin", "query": "rows", "labelColumn": "name", "valueColumn": "size" },
            { "type": "table", "title": "ReportTopConnections", "query": "rows", "collapsible": true, "expanded": false,
              "fields": [ { "label": "ReportObjectName", "column": "name" }, { "label": "ReportReads", "column": "size", "format": "decimal" } ] }
          ]
        }
        """;

    [Fact]
    public void P2016_7_1_DefinitionParsesParametersQueriesAndBlocks()
    {
        var definition = ReportDefinitionParser.Parse(SampleJson);

        Assert.Equal("Sample", definition.Id);
        Assert.Equal(ReportScope.Database, definition.Scope);
        Assert.Equal([ReportParameters.DatabaseName], definition.Parameters);
        Assert.Equal(["summary", "rows"], definition.Queries.Select(query => query.Name));
        Assert.Equal([ReportBlockKind.Heading, ReportBlockKind.KeyValue, ReportBlockKind.PieChart, ReportBlockKind.Table],
            definition.Blocks.Select(block => block.Kind));
        var table = definition.Blocks[3];
        Assert.True(table.Collapsible);
        Assert.False(table.Expanded);
        Assert.Equal(ReportValueFormat.Decimal, table.Items[1].Format);
        Assert.Equal("size", definition.Blocks[2].ValueColumn);
    }

    [Theory]
    [InlineData("\"parameters\": [ \"DatabaseName\" ]", "\"parameters\": [ \"Login\" ]")]
    [InlineData("\"scope\": \"database\"", "\"scope\": \"server\"")]
    [InlineData("\"query\": \"summary\"", "\"query\": \"missing\"")]
    [InlineData("\"type\": \"heading\"", "\"type\": \"heading\", \"color\": \"red\"")]
    [InlineData("{ \"name\": \"rows\"", "{ \"name\": \"summary\"")]
    [InlineData("\"type\": \"heading\"", "\"type\": \"bar\"")]
    public void P2016_7_1_InvalidDefinitionsAreRejected(string original, string replacement) =>
        Assert.Throws<FormatException>(() => ReportDefinitionParser.Parse(SampleJson.Replace(original, replacement, StringComparison.Ordinal)));

    [Fact]
    public void P2016_7_1_BuiltInDefinitionsLoadAndResolveEveryText()
    {
        Assert.NotEmpty(StandardReportCatalog.For(ReportScope.Server));
        Assert.NotEmpty(StandardReportCatalog.For(ReportScope.Database));
        Assert.Equal(StandardReportCatalog.All.Count, StandardReportCatalog.All.Select(report => report.Id).Distinct().Count());
        foreach (var definition in StandardReportCatalog.All)
        {
            Assert.NotEmpty(definition.Permission);
            foreach (var key in definition.ResourceKeys)
                Assert.False(string.IsNullOrEmpty(Localizer.CoreStrings.GetString(key, English)), $"{definition.Id}: {key}");
            foreach (var query in definition.Queries)
                Assert.DoesNotMatch(@"(?i)\b(INSERT|UPDATE|DELETE|MERGE|EXEC|ALTER|CREATE|DROP|TRUNCATE)\s", query.Sql);
        }
    }

    [Fact]
    public void P2016_7_NoCustomReportsEntry()
    {
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(new StubConnection());
        var databases = server.Children[0];
        var descriptor = ObjectExplorerDatabases.CreateDatabaseNode(new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER"));
        var sales = new ObjectExplorerNode(owner: null, parent: databases, connection: databases.Connection,
            kind: descriptor.Kind, folderKind: descriptor.FolderKind, nodeKey: descriptor.Key, text: descriptor.Text,
            hasLazyChildren: descriptor.HasLazyChildren, databaseName: descriptor.DatabaseName);

        foreach (var (node, scope) in new[] { (server, ReportScope.Server), (sales, ReportScope.Database) })
        {
            var items = ObjectExplorerContextMenuBuilder.Build(node);
            var reports = Assert.Single(items, item => item.Name == "ObjectExplorerReports");
            var standard = Assert.Single(reports.Children!);
            Assert.Equal("ObjectExplorerStandardReports", standard.Name);
            // The stub reports no default trace, so the reports that read it (‡) stay hidden.
            Assert.Equal(StandardReportCatalog.For(scope).Where(report => !report.RequiresDefaultTrace).Select(report => report.Id),
                standard.Children!.Select(item => item.CommandParameter));
            Assert.All(standard.Children!, item =>
                Assert.Equal(ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName, item.CommandName));
            Assert.DoesNotContain(Flatten(items), item => item.DefaultLabel.Contains("Custom Reports", StringComparison.Ordinal) ||
                item.LabelKey.Contains("CustomReport", StringComparison.Ordinal));
        }

        // Only server and database nodes have Standard Reports, so other nodes show no Reports entry.
        Assert.DoesNotContain(Flatten(ObjectExplorerContextMenuBuilder.Build(databases)), item => item.Name == "ObjectExplorerReports");
    }

    [Fact]
    public void P2016_7_5_ValuesUseTheClientLocale()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal("1.234.568", ReportValueFormatter.Format(1234567.6m, ReportValueFormat.Integer, german));
        Assert.Equal("1.234,50", ReportValueFormatter.Format(1234.5, ReportValueFormat.Decimal, german));
        Assert.Equal("576,00 MB", ReportValueFormatter.Format(576, ReportValueFormat.Megabytes, german));
        Assert.Equal(new DateTime(2026, 11, 15, 14, 2, 11).ToString("G", german),
            ReportValueFormatter.Format(new DateTime(2026, 11, 15, 14, 2, 11), ReportValueFormat.DateTime, german));
        Assert.Equal(string.Empty, ReportValueFormatter.Format(null, ReportValueFormat.Integer, german));
        Assert.True(ReportValueFormatter.Compare(9, 10, german) < 0);
        Assert.True(ReportValueFormatter.Compare(null, "a", german) < 0);
    }

    [Fact]
    public void P2016_6_HtmlExportIsSelfContained()
    {
        var page = BuildSample(SampleData());
        var html = page.ToHtml(English, "No data");

        Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
        Assert.Contains("<style>", html, StringComparison.Ordinal);
        Assert.Contains("<svg", html, StringComparison.Ordinal);
        Assert.Contains("[Sales]", html, StringComparison.Ordinal);
        Assert.Contains("on srv01 at", html, StringComparison.Ordinal);
        Assert.Contains("<td>a&lt;b&gt;</td>", html, StringComparison.Ordinal);
        Assert.Contains("<td>1,234.50</td>", html, StringComparison.Ordinal);
        foreach (var external in new[] { "<script", "<link", "<img", "<iframe", " src=", " href=", "url(", "@import" })
            Assert.DoesNotContain(external, html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void P2016_5_CsvExportWritesTablesOnly()
    {
        var csv = BuildSample(SampleData()).ToCsv(English);

        Assert.Equal("Top Connections\r\nObject Name,Reads\r\n\"x,y\",2.00\r\na<b>,\"1,234.50\"\r\n", csv);
    }

    [Fact]
    public void P2016_5_PermissionDeniedPageShowsMessageInsteadOfData()
    {
        var page = BuildSample(ReportData.Denied(new DateTime(2026, 11, 15, 14, 2, 11), "VIEW DATABASE STATE permission denied."));

        Assert.Empty(page.Blocks);
        Assert.Equal("needs VIEW DATABASE STATE: VIEW DATABASE STATE permission denied.", page.Message);
        Assert.Contains("needs VIEW DATABASE STATE", page.ToHtml(English, "No data"), StringComparison.Ordinal);
        Assert.Contains("needs VIEW DATABASE STATE", page.ToText(English, "No data"), StringComparison.Ordinal);
    }

    [Fact]
    public void P2016_4_TextLayoutListsEveryBlock()
    {
        var text = BuildSample(SampleData()).ToText(English, "No data");

        Assert.Contains("Index Usage Statistics  [Sales]", text, StringComparison.Ordinal);
        Assert.Contains("User Reads: 1", text, StringComparison.Ordinal);
        Assert.Contains("x,y: 2 (0.2%)", text, StringComparison.Ordinal);
        Assert.Contains("Object Name  Reads", text, StringComparison.Ordinal);
    }

    private static ReportData SampleData() => new(new DateTime(2026, 11, 15, 14, 2, 11), new Dictionary<string, ReportTable>
    {
        ["summary"] = new(["total"], [[1]]),
        ["rows"] = new(["name", "size"], [["x,y", 2], ["a<b>", 1234.5m]])
    });

    private static ReportPage BuildSample(ReportData data) => ReportPage.Build(ReportDefinitionParser.Parse(SampleJson),
        new ReportContext("srv01", "Sales"), data, key => Localizer.CoreStrings.GetString(key, English)!,
        (server, timestamp) => $"on {server} at {timestamp}", (permission, message) => $"needs {permission}: {message}", English);

    private static IEnumerable<ObjectExplorerContextMenuItem> Flatten(IEnumerable<ObjectExplorerContextMenuItem> items) =>
        items.SelectMany(item => Flatten(item.Children ?? []).Prepend(item));

    [Fact]
    public void P2016_2_ReportsFollowTheCatalogOrderAndDefaultTraceReportsNeedTheTrace()
    {
        Assert.Equal(StandardReportCatalog.DatabaseOrder, StandardReportCatalog.For(ReportScope.Database).Select(report => report.Id));
        Assert.Equal(StandardReportCatalog.ServerOrder, StandardReportCatalog.For(ReportScope.Server).Select(report => report.Id));
        Assert.Equal(["ConfigurationChangesHistory", "DatabaseConsistencyHistory", "DatabaseSchemaChangesHistory", "ServerSchemaChangesHistory"],
            StandardReportCatalog.All.Where(report => report.RequiresDefaultTrace).Select(report => report.Id).Order(StringComparer.Ordinal));

        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(new StubConnection(defaultTrace: true));
        var databases = server.Children[0];
        var descriptor = ObjectExplorerDatabases.CreateDatabaseNode(new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER"));
        var sales = new ObjectExplorerNode(owner: null, parent: databases, connection: databases.Connection,
            kind: descriptor.Kind, folderKind: descriptor.FolderKind, nodeKey: descriptor.Key, text: descriptor.Text,
            hasLazyChildren: descriptor.HasLazyChildren, databaseName: descriptor.DatabaseName);
        foreach (var (node, order) in new[] { (server, StandardReportCatalog.ServerOrder), (sales, StandardReportCatalog.DatabaseOrder) })
        {
            var reports = Assert.Single(ObjectExplorerContextMenuBuilder.Build(node), item => item.Name == "ObjectExplorerReports");
            Assert.Equal(order, Assert.Single(reports.Children!).Children!.Select(item => item.CommandParameter));
        }
    }

    [Fact]
    public void P2016_2_DiskUsagePieLabelsAreLocalized()
    {
        var definition = StandardReportCatalog.Find("DiskUsage")!;
        var data = new ReportData(DateTime.Now, new Dictionary<string, ReportTable>
        {
            ["summary"] = new(["total_mb", "data_mb", "log_mb"], [[24m, 16m, 8m]]),
            ["dataSpace"] = new(["label", "mb"], [["ReportSpaceUsed", 10m], ["ReportSpaceUnused", 6m]]),
            ["logSpace"] = new(["label", "mb"], [["ReportSpaceUsed", 1m], ["ReportSpaceUnused", 7m]]),
            ["files"] = new(["filegroup_name", "logical_name", "physical_name", "type_desc", "reserved_mb", "used_mb"], [])
        });
        var page = ReportPage.Build(definition, new ReportContext("srv", "Sales"), data,
            key => Localizer.CoreStrings.GetString(key, English)!, (server, _) => server, (permission, _) => permission, English);
        var pie = page.Blocks.First(block => block.Slices.Count > 0);
        Assert.Equal(["Used", "Unused"], pie.Slices.Select(slice => slice.Label));
    }

    private sealed class StubConnection(bool? defaultTrace = null) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", DefaultTraceEnabled: defaultTrace);
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
