using System.Collections.ObjectModel;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SqlCompletionEngineTests
{
    [Fact]
    public void QE004_01_AfterSchemaDot_ListsTablesAndViewsInSchema()
    {
        var snapshot = CreateSampleSnapshot();
        const string sql = "SELECT * FROM dbo.";

        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);

        Assert.Equal(SqlCompletionContextKind.SchemaObjects, result.ContextKind);
        Assert.Equal(sql.Length, result.ReplaceStart);
        Assert.Equal(0, result.ReplaceLength);
        Assert.Equal(
            ["ActiveCustomers", "Customers", "Order Details", "Orders"],
            result.Items.Select(i => i.Label).ToArray());
        // Procedures and objects in other schemas must not appear after FROM dbo.
        Assert.DoesNotContain(result.Items, i => i.Label == "uspGetOrders");
        Assert.DoesNotContain(result.Items, i => i.Label == "Invoices");
    }

    [Fact]
    public void QE004_01_AfterSchemaDot_UsesExpectedObjectExplorerIconKeys()
    {
        var snapshot = CreateSampleSnapshot();
        const string sql = "SELECT * FROM dbo.";

        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);

        var customers = Assert.Single(result.Items, i => i.Label == "Customers");
        Assert.Equal(SqlCompletionItemKind.Table, customers.Kind);
        Assert.Equal("table", customers.IconKey);

        var activeView = Assert.Single(result.Items, i => i.Label == "ActiveCustomers");
        Assert.Equal(SqlCompletionItemKind.View, activeView.Kind);
        Assert.Equal("view", activeView.IconKey);
    }

    [Fact]
    public void QE004_14_IdentifierQuoting_BracketsNamesWithSpacesSpecialCharsAndKeywords()
    {
        var vocab = SqlVocabulary.Latest;

        Assert.Equal("[Order Details]", SqlIdentifierQuoting.FormatForInsertion("Order Details", vocabulary: vocab));
        Assert.Equal("[My]]Table]", SqlIdentifierQuoting.FormatForInsertion("My]Table", vocabulary: vocab));
        Assert.Equal("[2026Sales]", SqlIdentifierQuoting.FormatForInsertion("2026Sales", vocabulary: vocab));
        Assert.Equal("[Order]", SqlIdentifierQuoting.FormatForInsertion("Order", vocabulary: vocab));
        Assert.Equal("Customers", SqlIdentifierQuoting.FormatForInsertion("Customers", vocabulary: vocab));
        Assert.Equal("#TempOrders", SqlIdentifierQuoting.FormatForInsertion("#TempOrders", vocabulary: vocab));
        Assert.Equal("@CustomerId", SqlIdentifierQuoting.FormatForInsertion("@CustomerId", vocabulary: vocab));
        Assert.Equal("SELECT", SqlIdentifierQuoting.FormatForInsertion("SELECT", isKeyword: true, vocabulary: vocab));

        var snapshot = CreateSampleSnapshot();
        const string sql = "SELECT * FROM dbo.Order";
        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);
        var orderDetails = Assert.Single(result.Items, i => i.Label == "Order Details");
        Assert.Equal("[Order Details]", orderDetails.InsertText);
    }

    [Fact]
    public void QE004_FromAndJoinClauses_OfferTablesViewsSchemasAndDatabases()
    {
        var snapshot = CreateSampleSnapshot();
        const string sql = "SELECT * FROM ";

        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);

        Assert.Equal(SqlCompletionContextKind.TableSource, result.ContextKind);
        Assert.Contains(result.Items, i => i.Label == "Customers" && i.Kind == SqlCompletionItemKind.Table);
        Assert.Contains(result.Items, i => i.Label == "ActiveCustomers" && i.Kind == SqlCompletionItemKind.View);
        Assert.Contains(result.Items, i => i.Label == "dbo" && i.Kind == SqlCompletionItemKind.Schema);
        Assert.Contains(result.Items, i => i.Label == "Sales" && i.Kind == SqlCompletionItemKind.Database);
    }

    [Fact]
    public void QE004_ExecClause_OffersStoredProcedures()
    {
        var snapshot = CreateSampleSnapshot();
        const string sql = "EXEC dbo.";

        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);

        Assert.Equal(SqlCompletionContextKind.SchemaObjects, result.ContextKind);
        var proc = Assert.Single(result.Items);
        Assert.Equal("uspGetOrders", proc.Label);
        Assert.Equal(SqlCompletionItemKind.StoredProcedure, proc.Kind);
        Assert.Equal("procedure", proc.IconKey);
    }

    [Fact]
    public void QE004_ExpressionContext_OffersDeclaredVariablesBuiltInFunctionsAndKeywords()
    {
        var snapshot = CreateSampleSnapshot();
        const string sql = "DECLARE @CustomerId int;\nSELECT @Cust";

        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);

        Assert.Equal(SqlCompletionContextKind.Expression, result.ContextKind);
        Assert.Equal("@CustomerId", result.Items[0].Label);
        Assert.Equal(SqlCompletionItemKind.Variable, result.Items[0].Kind);

        const string funcSql = "SELECT DATEA";
        var funcResult = SqlCompletionEngine.Complete(funcSql, funcSql.Length, snapshot);
        Assert.Contains(funcResult.Items, i => i.Label == "DATEADD" && i.Kind == SqlCompletionItemKind.SystemFunction);
    }

    [Fact]
    public void QE004_GeneralContext_OffersKeywordsFromVocabulary()
    {
        const string sql = "SEL";
        var result = SqlCompletionEngine.Complete(sql, sql.Length, IntelliSenseCatalogSnapshot.Empty);

        Assert.Equal(SqlCompletionContextKind.General, result.ContextKind);
        Assert.Equal(0, result.ReplaceStart);
        Assert.Equal(3, result.ReplaceLength);
        Assert.Equal("SELECT", result.Items[0].Label);
        Assert.Equal(SqlCompletionItemKind.Keyword, result.Items[0].Kind);
    }

    [Fact]
    public void QE004_DatabaseDotAndDatabaseSchemaDot_OfferSchemasAndObjects()
    {
        var snapshot = CreateSampleSnapshot();

        const string dbDot = "SELECT * FROM Sales.";
        var dbResult = SqlCompletionEngine.Complete(dbDot, dbDot.Length, snapshot);
        Assert.Equal(SqlCompletionContextKind.DatabaseSchemas, dbResult.ContextKind);
        Assert.Contains(dbResult.Items, i => i.Label == "dbo" && i.Kind == SqlCompletionItemKind.Schema);
        Assert.Contains(dbResult.Items, i => i.Label == "billing" && i.Kind == SqlCompletionItemKind.Schema);

        const string dbSchemaDot = "SELECT * FROM Sales.billing.";
        var objResult = SqlCompletionEngine.Complete(dbSchemaDot, dbSchemaDot.Length, snapshot);
        Assert.Equal(SqlCompletionContextKind.SchemaObjects, objResult.ContextKind);
        var invoice = Assert.Single(objResult.Items);
        Assert.Equal("Invoices", invoice.Label);
    }

    [Fact]
    public void QE004_TableDot_OffersColumnsOfTable()
    {
        var snapshot = CreateSampleSnapshot();
        const string sql = "SELECT Customers.";

        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);

        Assert.Equal(SqlCompletionContextKind.ObjectMembers, result.ContextKind);
        Assert.Equal(["CustomerId", "Name"], result.Items.Select(i => i.Label).ToArray());
        Assert.All(result.Items, i => Assert.Equal("column", i.IconKey));
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.Customers c WHERE c.|", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM Sales.dbo.Customers AS C", "CustomerId", "Name")]
    [InlineData("SELECT [customer alias].| FROM [dbo].[Customers] AS [customer alias]", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Orders o JOIN dbo.Customers c ON o.OrderId = c.CustomerId", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Orders o WITH (NOLOCK) JOIN dbo.Customers c ON o.OrderId = c.CustomerId", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Orders o, dbo.Customers c", "CustomerId", "Name")]
    [InlineData("SELECT c.|CustomerId FROM (dbo.Customers c INNER JOIN dbo.Orders o ON c.CustomerId = o.OrderId)", "CustomerId", "Name")]
    [InlineData("SELECT o.| FROM ((dbo.Customers c CROSS JOIN dbo.Orders o) CROSS JOIN dbo.Orders p)", "OrderId")]
    [InlineData("SELECT c.| FROM ((SELECT CustomerId FROM dbo.Customers) d JOIN dbo.Customers c ON c.CustomerId = d.CustomerId)", "CustomerId", "Name")]
    [InlineData("SELECT * FROM (dbo.Customers c INNER JOIN dbo.Orders o ON EXISTS (SELECT c.|))", "CustomerId", "Name")]
    [InlineData("SELECT c.|CustomerId FROM Sales..Customers c", "CustomerId", "Name")]
    [InlineData("SELECT * FROM dbo.Customers FOR SYSTEM_TIME ALL AS c WHERE c.|CustomerId = 1", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Customers FOR SYSTEM_TIME AS OF @at c", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Customers FOR SYSTEM_TIME FROM @start TO @end AS c", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Customers FOR SYSTEM_TIME BETWEEN @start AND @end AS c", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Customers FOR SYSTEM_TIME CONTAINED IN ('2020-01-01', '2021-01-01') AS c", "CustomerId", "Name")]
    [InlineData("SELECT o.| FROM dbo.Customers FOR SYSTEM_TIME ALL c, dbo.Orders o", "OrderId")]
    [InlineData("SELECT dbo.| FROM dbo.Customers AS dbo", "CustomerId", "Name")]
    [InlineData("SELECT c.| FROM dbo.Customers c WHERE EXISTS (SELECT 1 FROM dbo.Orders c)", "CustomerId", "Name")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT c.| FROM dbo.Orders c)", "OrderId")]
    [InlineData("SELECT CASE WHEN 1 = 1 THEN c.| ELSE 0 END FROM dbo.Customers c", "CustomerId", "Name")]
    [InlineData("SELECT CASE WHEN 1 = 1 THEN 1 END, c.| FROM dbo.Customers c", "CustomerId", "Name")]
    [InlineData("SELECT CASE WHEN 1 = 1 THEN CASE WHEN 2 = 2 THEN 1 ELSE 0 END ELSE c.| END FROM dbo.Customers c", "CustomerId", "Name")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT 1 FROM dbo.Orders o WHERE o.OrderId = c.|)", "CustomerId", "Name")]
    [InlineData("SELECT (SELECT TOP (1) ABS(c.|) FROM dbo.Orders o) FROM dbo.Customers c", "CustomerId", "Name")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT 1 FROM dbo.Orders o WHERE EXISTS (SELECT c.|))", "CustomerId", "Name")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT 1 FROM dbo.Orders c WHERE EXISTS (SELECT c.|))", "OrderId")]
    [InlineData("SELECT 1 FROM dbo.Customers AS Orders WHERE EXISTS (SELECT Orders.| FROM dbo.Orders)", "OrderId")]
    [InlineData("SELECT * FROM dbo.Customers c CROSS APPLY (SELECT c.| AS Value) a", "CustomerId", "Name")]
    [InlineData("SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON EXISTS (SELECT c.|)", "CustomerId", "Name")]
    [InlineData("SELECT * FROM dbo.Orders o JOIN dbo.Customers c ON c.|CustomerId = o.OrderId", "CustomerId", "Name")]
    [InlineData("SELECT * FROM dbo.Customers AS dbo JOIN (dbo.Orders AS o CROSS JOIN dbo.Customers AS c) ON dbo.|CustomerId = o.OrderId", "CustomerId", "Name")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT 1 FROM (SELECT c.| AS Value) d)", "CustomerId", "Name")]
    [InlineData("SELECT * FROM dbo.Customers AS action WHERE action.|Name = N''", "CustomerId", "Name")]
    [InlineData("SELECT * FROM dbo.Customers type WHERE type.|Name = N''", "CustomerId", "Name")]
    [InlineData("SELECT row.| FROM dbo.Customers AS row", "CustomerId", "Name")]
    public void QE004_02_AliasDot_ListsColumnsOfItsSource(string markedSql, params string[] columns)
    {
        var offset = markedSql.IndexOf('|', StringComparison.Ordinal);
        var result = SqlCompletionEngine.Complete(markedSql.Remove(offset, 1), offset, CreateSampleSnapshot());

        Assert.Equal(SqlCompletionContextKind.AliasMembers, result.ContextKind);
        Assert.Equal(columns, result.Items.Select(i => i.Label).ToArray());
        Assert.All(result.Items, i => Assert.Equal(SqlCompletionItemKind.Column, i.Kind));
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.Customers c; SELECT c.| ")]
    [InlineData("SELECT * FROM dbo.Customers c\nGO\nSELECT c.|")]
    [InlineData("SELECT c.|; SELECT * FROM dbo.Customers c")]
    [InlineData("SELECT c.|\nGO\nSELECT * FROM dbo.Customers c")]
    [InlineData("SELECT c.| UNION ALL SELECT 1 FROM dbo.Customers c")]
    [InlineData("SELECT c.| FROM dbo.Orders WHERE EXISTS (SELECT 1 FROM dbo.Customers c)")]
    [InlineData("SELECT c.| /* FROM dbo.Customers c */")]
    [InlineData("IF 1 = 1 BEGIN SELECT 1 FROM dbo.Customers c END ELSE SELECT c.|")]
    [InlineData("IF 1 = 1 SELECT c.| ELSE SELECT 1 FROM dbo.Customers c")]
    [InlineData("SELECT * FROM dbo.Customers c CROSS JOIN (SELECT c.| AS Value) d")]
    [InlineData("SELECT * FROM dbo.Customers c, (SELECT c.| AS Value) d")]
    [InlineData("SELECT * FROM dbo.Orders o CROSS APPLY (SELECT c.| AS Value) a CROSS JOIN dbo.Customers c")]
    [InlineData("SELECT * FROM dbo.Customers c, dbo.Orders o CROSS APPLY (SELECT c.| AS Value) a")]
    [InlineData("SELECT * FROM dbo.Orders o JOIN dbo.Orders p ON EXISTS (SELECT c.|) CROSS JOIN dbo.Customers c")]
    [InlineData("SELECT * FROM dbo.Orders o JOIN dbo.Orders p ON c.|CustomerId = o.OrderId CROSS JOIN dbo.Customers c")]
    [InlineData("SELECT * FROM dbo.Customers c, dbo.Orders o JOIN dbo.Orders p ON c.|CustomerId = o.OrderId")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT c.| FROM (SELECT OrderId FROM dbo.Orders) c)")]
    [InlineData("SELECT c.| FROM (dbo.Orders o JOIN (SELECT CustomerId FROM dbo.Customers c) d ON o.OrderId = d.CustomerId)")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT c.| FROM ((SELECT OrderId FROM dbo.Orders)) c)")]
    [InlineData("SELECT 1 FROM dbo.Customers c WHERE EXISTS (SELECT c.| FROM ((SELECT OrderId FROM dbo.Orders) UNION ALL SELECT OrderId FROM dbo.Orders) c)")]
    public void QE004_02_AliasesDoNotLeakAcrossQueryBoundaries(string markedSql)
    {
        var offset = markedSql.IndexOf('|', StringComparison.Ordinal);
        var result = SqlCompletionEngine.Complete(markedSql.Remove(offset, 1), offset, CreateSampleSnapshot());

        Assert.Empty(result.Items);
    }

    [Fact]
    public void QE004_02_AliasWithOmittedSchema_UsesTheNamedDatabase()
    {
        const string sql = "SELECT c.CustomerId FROM [Sales]..Customers AS c";
        var offset = sql.IndexOf("c.", StringComparison.Ordinal) + 2;
        var result = SqlCompletionEngine.Complete(sql, offset, CreateSampleSnapshot(currentDatabase: "master"));

        Assert.Equal(SqlCompletionContextKind.AliasMembers, result.ContextKind);
        Assert.Equal(["CustomerId", "Name"], result.Items.Select(i => i.Label).ToArray());
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.Customers AS dbo JOIN (dbo.|Orders AS o CROSS JOIN dbo.Customers AS c) ON dbo.CustomerId = o.OrderId")]
    [InlineData("SELECT * FROM dbo.Customers AS dbo JOIN ((dbo.|Orders AS o CROSS JOIN dbo.Customers AS c)) ON dbo.CustomerId = o.OrderId")]
    [InlineData("SELECT * FROM dbo.Customers AS dbo, (dbo.|Orders AS o CROSS JOIN dbo.Customers AS c)")]
    public void QE004_02_GroupedJoinPreservesSchemaCompletionWhenAliasMatchesSchemaName(string markedSql)
    {
        var offset = markedSql.IndexOf('|', StringComparison.Ordinal);
        var result = SqlCompletionEngine.Complete(markedSql.Remove(offset, 1), offset, CreateSampleSnapshot());

        Assert.Equal(SqlCompletionContextKind.SchemaObjects, result.ContextKind);
        Assert.Equal(
            ["ActiveCustomers", "Customers", "Order Details", "Orders"],
            result.Items.Select(i => i.Label).ToArray());
    }

    [Theory]
    [InlineData("SELECT c.N|ame FROM dbo.Customers c", "N", "Name", "Name")]
    [InlineData("SELECT c.\"Na|me\" FROM dbo.Customers AS c", "Na", "\"Name\"", "Name")]
    [InlineData("SELECT * FROM dbo.Cust|omers", "Cust", "Customers", "Customers")]
    [InlineData("SELECT * FROM dbo.[Cust|omers]", "Cust", "[Customers]", "Customers")]
    [InlineData("SELECT * FROM dbo.\"Cust|omers\"", "Cust", "\"Customers\"", "Customers")]
    public void QE004_04_MidIdentifierCompletionUsesPrefixFilterAndReplacesFullIdentifier(
        string markedSql, string expectedFilter, string expectedReplacedToken, string expectedMatch)
    {
        var offset = markedSql.IndexOf('|', StringComparison.Ordinal);
        var sql = markedSql.Remove(offset, 1);
        var result = SqlCompletionEngine.Complete(sql, offset, CreateSampleSnapshot());

        Assert.Equal(expectedFilter, result.FilterText);
        Assert.Equal(expectedReplacedToken, sql.Substring(result.ReplaceStart, result.ReplaceLength));
        Assert.Equal(expectedMatch, result.GetUniquePrefixMatch()?.Label);
    }

    [Theory]
    [InlineData("cUsT", "Customers")]
    [InlineData("omers", null)]
    [InlineData("Order", null)]
    [InlineData("", null)]
    public void QE004_04_CompleteWordRequiresExactlyOnePrefixMatch(string prefix, string? expected)
    {
        var sql = $"SELECT * FROM dbo.{prefix}";
        var result = SqlCompletionEngine.Complete(sql, sql.Length, CreateSampleSnapshot());

        Assert.NotEmpty(result.Items);
        Assert.Equal(expected, result.GetUniquePrefixMatch()?.Label);
    }

    [Fact]
    public void QE004_FilterRanksExactThenPrefixThenContains_AndHonorsPolicy()
    {
        var snapshot = CreateSampleSnapshot();
        // "Cust" matches Customers (prefix) and ActiveCustomers (contains).
        const string sql = "SELECT * FROM dbo.Cust";

        var containsResult = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);
        Assert.Equal(["Customers", "ActiveCustomers"], containsResult.Items.Select(i => i.Label).ToArray());

        var prefixOnlyPolicy = SqlCompletionPolicy.Default with { UseContainsFilter = false };
        var prefixResult = SqlCompletionEngine.Complete(sql, sql.Length, snapshot, policy: prefixOnlyPolicy);
        Assert.Equal(["Customers"], prefixResult.Items.Select(i => i.Label).ToArray());
    }

    [Fact]
    public void QE004_SuppressesCompletionInCommentsStringsNumericLiteralsAndCreateFunctionBody()
    {
        var snapshot = CreateSampleSnapshot();

        var lineComment = "SELECT * -- FROM dbo.";
        Assert.Empty(SqlCompletionEngine.Complete(lineComment, lineComment.Length, snapshot).Items);

        var blockComment = "SELECT /* FROM dbo.";
        Assert.Empty(SqlCompletionEngine.Complete(blockComment, blockComment.Length, snapshot).Items);

        var stringLiteral = "SELECT 'FROM dbo.";
        Assert.Empty(SqlCompletionEngine.Complete(stringLiteral, stringLiteral.Length, snapshot).Items);

        var numericLiteral = "SELECT 123";
        Assert.Empty(SqlCompletionEngine.Complete(numericLiteral, numericLiteral.Length, snapshot).Items);

        var createFunction = "CREATE FUNCTION dbo.fnTest() RETURNS int AS BEGIN SELECT * FROM dbo.";
        Assert.Empty(SqlCompletionEngine.Complete(createFunction, createFunction.Length, snapshot).Items);
    }

    [Fact]
    public void QE004_InScriptCreateTable_IsOfferedInCompletionBeforeExecution()
    {
        var snapshot = CreateSampleSnapshot();
        const string sql = "CREATE TABLE dbo.TempDraft (DraftId int, Label nvarchar(50));\nGO\nSELECT * FROM dbo.Temp";

        var result = SqlCompletionEngine.Complete(sql, sql.Length, snapshot);

        Assert.Contains(result.Items, i => i.Label == "TempDraft" && i.Kind == SqlCompletionItemKind.Table);
    }

    [Fact]
    public void QE004_WhileCacheIsLoading_KeywordsRemainAvailable()
    {
        var loadingSnapshot = new IntelliSenseCatalogSnapshot(
            [],
            "Sales",
            new ReadOnlyDictionary<string, IntelliSenseDatabaseMetadata>(
                new Dictionary<string, IntelliSenseDatabaseMetadata>(StringComparer.OrdinalIgnoreCase)),
            isLoading: true,
            lastError: null,
            version: 1);

        const string sql = "SEL";
        var result = SqlCompletionEngine.Complete(sql, sql.Length, loadingSnapshot);

        Assert.Contains(result.Items, i => i.Label == "SELECT" && i.Kind == SqlCompletionItemKind.Keyword);
    }

    [Fact]
    public void QE004_ShouldAutoTrigger_RespectsPolicyMinTriggerCharactersAndDot()
    {
        var defaultPolicy = SqlCompletionPolicy.Default;
        Assert.True(SqlCompletionEngine.ShouldAutoTrigger("SELECT * FROM dbo.", 18, '.', defaultPolicy));
        Assert.True(SqlCompletionEngine.ShouldAutoTrigger("S", 1, 'S', defaultPolicy));
        Assert.False(SqlCompletionEngine.ShouldAutoTrigger("-- S", 4, 'S', defaultPolicy));
        Assert.False(SqlCompletionEngine.ShouldAutoTrigger("'dbo.", 5, '.', defaultPolicy));
        Assert.False(SqlCompletionEngine.ShouldAutoTrigger("SELECT 1", 8, '1', defaultPolicy));

        var twoCharPolicy = defaultPolicy with { MinTriggerCharacters = 2 };
        Assert.False(SqlCompletionEngine.ShouldAutoTrigger("S", 1, 'S', twoCharPolicy));
        Assert.True(SqlCompletionEngine.ShouldAutoTrigger("SE", 2, 'E', twoCharPolicy));
        Assert.True(SqlCompletionEngine.ShouldAutoTrigger("SELECT * FROM dbo.", 18, '.', twoCharPolicy));
    }

    private static IntelliSenseCatalogSnapshot CreateSampleSnapshot(string currentDatabase = "Sales")
    {
        var objects = new List<IntelliSenseObject>
        {
            new(10, 1, "dbo", "Customers", IntelliSenseObjectKind.UserTable),
            new(11, 1, "dbo", "Orders", IntelliSenseObjectKind.UserTable),
            new(12, 1, "dbo", "Order Details", IntelliSenseObjectKind.UserTable),
            new(13, 1, "dbo", "ActiveCustomers", IntelliSenseObjectKind.View),
            new(14, 1, "dbo", "uspGetOrders", IntelliSenseObjectKind.StoredProcedure),
            new(20, 2, "billing", "Invoices", IntelliSenseObjectKind.UserTable)
        };
        var columns = new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>
        {
            [10] =
            [
                new IntelliSenseColumn(10, 1, "CustomerId", 56, "int", 4, 10, 0, false),
                new IntelliSenseColumn(10, 2, "Name", 231, "nvarchar", 100, 0, 0, false)
            ],
            [11] = [new IntelliSenseColumn(11, 1, "OrderId", 56, "int", 4, 10, 0, false)]
        };
        var db = new IntelliSenseDatabaseMetadata(
            "Sales",
            [new IntelliSenseSchema(1, "dbo"), new IntelliSenseSchema(2, "billing")],
            objects,
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(columns),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()),
            []);

        return new IntelliSenseCatalogSnapshot(
            ["master", "Sales"],
            currentDatabase,
            new ReadOnlyDictionary<string, IntelliSenseDatabaseMetadata>(
                new Dictionary<string, IntelliSenseDatabaseMetadata>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Sales"] = db
                }),
            isLoading: false,
            lastError: null,
            version: 1);
    }
}
