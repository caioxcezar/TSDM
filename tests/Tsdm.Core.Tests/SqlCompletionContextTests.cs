using System.Collections.ObjectModel;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>Grammar-specific completion contexts (QE-004 §7 Completion list 2, issue #454).</summary>
public class SqlCompletionContextTests
{
    // ---- Columns in expressions ----

    [Theory]
    [InlineData("SELECT | FROM dbo.Customers c JOIN dbo.Orders o ON c.CustomerId = o.CustomerId")]
    [InlineData("SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON |")]
    [InlineData("SELECT * FROM dbo.Customers c, dbo.Orders o WHERE |")]
    [InlineData("SELECT Name FROM dbo.Customers c JOIN dbo.Orders o ON 1 = 1 GROUP BY |")]
    [InlineData("SELECT Name FROM dbo.Customers c JOIN dbo.Orders o ON 1 = 1 GROUP BY Name HAVING |")]
    [InlineData("SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON 1 = 1 ORDER BY |")]
    public void QE004_ExpressionPositions_OfferColumnsOfFromSources(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Expression, result.ContextKind);
        Assert.Contains(result.Items, item => item is { Label: "Name", Kind: SqlCompletionItemKind.Column });
        Assert.Contains(result.Items, item => item is { Label: "OrderId", Kind: SqlCompletionItemKind.Column });
        Assert.Equal(SqlCompletionItemKind.Column, result.Items[0].Kind);
    }

    [Theory]
    [InlineData("UPDATE dbo.Customers SET Name = |", "CustomerId")]
    [InlineData("UPDATE dbo.Customers SET Name = 'x' WHERE |", "CustomerId")]
    [InlineData("DELETE FROM dbo.Orders WHERE |", "OrderId")]
    [InlineData("DELETE dbo.Orders WHERE |", "OrderId")]
    public void QE004_UpdateAndDeleteExpressions_OfferTargetColumns(string markedSql, string expectedColumn)
    {
        var result = Complete(markedSql);

        Assert.Contains(result.Items, item => item.Label == expectedColumn && item.Kind == SqlCompletionItemKind.Column);
    }

    [Fact]
    public void QE004_SubqueryExpression_OffersOnlyItsOwnSources()
    {
        var result = Complete("SELECT * FROM dbo.Customers WHERE CustomerId IN (SELECT | FROM dbo.Orders)");

        Assert.Contains(result.Items, item => item.Label == "OrderId");
        Assert.DoesNotContain(result.Items, item => item.Label == "Name");
    }

    [Fact]
    public void QE004_ExpressionWithoutQuery_OffersNoColumns()
    {
        var result = Complete("DECLARE @x int; SET @x = |");

        Assert.DoesNotContain(result.Items, item => item.Kind == SqlCompletionItemKind.Column);
        Assert.Contains(result.Items, item => item.Label == "@x");
    }

    // ---- USE ----

    [Theory]
    [InlineData("USE |")]
    [InlineData("SELECT 1;\nUSE |")]
    public void QE004_Use_ListsOnlyDatabases(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Database, result.ContextKind);
        Assert.Equal(["master", "Sales"], result.Items.Select(item => item.Label));
        Assert.All(result.Items, item => Assert.Equal(SqlCompletionItemKind.Database, item.Kind));
    }

    [Fact]
    public void QE004_Use_FiltersDatabasesByTypedText()
    {
        var result = Complete("USE Sa|");

        Assert.Equal("Sales", Assert.Single(result.Items).Label);
    }

    // ---- Column lists, SET targets and OUTPUT ----

    [Theory]
    [InlineData("INSERT INTO dbo.Customers (|")]
    [InlineData("INSERT dbo.Customers (CustomerId, |")]
    [InlineData("CREATE TABLE t (Id int REFERENCES dbo.Customers (|")]
    [InlineData("CREATE TABLE t (Id int, CONSTRAINT fk FOREIGN KEY (Id) REFERENCES Customers (|")]
    [InlineData("UPDATE dbo.Customers SET |")]
    [InlineData("UPDATE dbo.Customers SET Name = 'x', |")]
    [InlineData("UPDATE c SET | FROM dbo.Customers c")]
    [InlineData("UPDATE dbo.Customers SET Name = 'x' OUTPUT deleted.|")]
    [InlineData("INSERT INTO dbo.Customers (Name) OUTPUT inserted.|")]
    public void QE004_ColumnListsSetTargetsAndOutput_OfferTargetColumns(string markedSql)
    {
        var result = Complete(markedSql);

        var columns = result.Items.Where(item => item.Kind == SqlCompletionItemKind.Column).Select(item => item.Label);
        Assert.Equal(["CustomerId", "Name"], columns.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(result.Items, item => item.Kind is SqlCompletionItemKind.Keyword or SqlCompletionItemKind.SystemFunction);
    }

    [Fact]
    public void QE004_UpdateSetTarget_AlsoOffersDeclaredVariables()
    {
        var result = Complete("DECLARE @name nvarchar(50);\nUPDATE dbo.Customers SET |");

        Assert.Equal(SqlCompletionContextKind.Columns, result.ContextKind);
        Assert.Contains(result.Items, item => item is { Label: "@name", Kind: SqlCompletionItemKind.Variable });
        Assert.Equal(SqlCompletionItemKind.Column, result.Items[0].Kind);
    }

    [Fact]
    public void QE004_DeleteOutput_OffersDeletedColumnsOfTarget()
    {
        var result = Complete("DELETE FROM dbo.Orders OUTPUT deleted.|");

        Assert.Equal(["CustomerId", "OrderId"], result.Items.Select(item => item.Label).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("CREATE TABLE t (Id int, Code nvarchar(10), CONSTRAINT pk PRIMARY KEY (|))")]
    [InlineData("CREATE TABLE t (Id int, Code nvarchar(10), UNIQUE NONCLUSTERED (Id, |))")]
    [InlineData("CREATE TABLE t (Id int, Code nvarchar(10), INDEX ix (|))")]
    [InlineData("DECLARE @t TABLE (Id int, Code nvarchar(10), PRIMARY KEY (|))")]
    public void QE004_ConstraintColumnLists_OfferColumnsOfTableBeingDefined(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Columns, result.ContextKind);
        Assert.Equal(["Code", "Id"], result.Items.Select(item => item.Label).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("ALTER TABLE dbo.Orders ADD CONSTRAINT pk PRIMARY KEY (|")]
    [InlineData("CREATE INDEX ix ON dbo.Orders (|")]
    [InlineData("CREATE NONCLUSTERED INDEX ix ON dbo.Orders (OrderId) INCLUDE (|")]
    public void QE004_AlterTableAndIndexColumnLists_OfferCatalogColumns(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(["CustomerId", "OrderId"], result.Items.Select(item => item.Label).Order(StringComparer.Ordinal));
    }

    // ---- Data types ----

    [Theory]
    [InlineData("DECLARE @x |")]
    [InlineData("DECLARE @a int, @x |")]
    [InlineData("DECLARE @x AS |")]
    [InlineData("CREATE PROCEDURE dbo.p @a int, @x |")]
    [InlineData("CREATE PROCEDURE dbo.p (@x |")]
    public void QE004_DeclarationTypes_ListSystemAndUserTypesWithoutOtherKeywords(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.DataType, result.ContextKind);
        Assert.Contains(result.Items, item => item is { Label: "int", Kind: SqlCompletionItemKind.DataType });
        Assert.Contains(result.Items, item => item is { Label: "Phone", Kind: SqlCompletionItemKind.DataType });
        Assert.Contains(result.Items, item => item.Label == "OrderList");
        Assert.DoesNotContain(result.Items, item => item.Label is "SELECT" or "Customers" or "GETDATE");
        Assert.All(result.Items.Where(item => item.Kind == SqlCompletionItemKind.Keyword),
            item => Assert.Contains(item.Label, new[] { "AS", "CURSOR", "TABLE" }));
    }

    [Theory]
    [InlineData("CREATE TABLE t (Id |")]
    [InlineData("CREATE TABLE dbo.t (Id int NOT NULL, Code |")]
    [InlineData("DECLARE @t TABLE (Id |")]
    [InlineData("ALTER TABLE dbo.Orders ADD Notes |")]
    [InlineData("ALTER TABLE dbo.Orders ALTER COLUMN Notes |")]
    [InlineData("SELECT CAST(1 AS |")]
    [InlineData("SELECT TRY_CONVERT(|")]
    public void QE004_ColumnAndConversionTypes_ExcludeTableTypes(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.DataType, result.ContextKind);
        Assert.Contains(result.Items, item => item.Label == "nvarchar");
        Assert.Contains(result.Items, item => item.Label == "Phone");
        Assert.DoesNotContain(result.Items, item => item.Label is "OrderList" or "TABLE" or "CURSOR");
    }

    [Fact]
    public void QE004_UserTypeOutsideDbo_IsInsertedSchemaQualified()
    {
        var result = Complete("DECLARE @x |");

        var code = Assert.Single(result.Items, item => item.Label == "Code");
        Assert.Equal("app.Code", code.InsertText);
        Assert.Equal("app", code.Detail);
        Assert.Equal("Phone", Assert.Single(result.Items, item => item.Label == "Phone").InsertText);
    }

    [Fact]
    public void QE004_SchemaQualifiedType_ListsTypesInThatSchema()
    {
        var result = Complete("DECLARE @x app.|");

        Assert.Equal("Code", Assert.Single(result.Items).Label);
    }

    [Fact]
    public void QE004_TypesBeforeCacheLoads_FallBackToSystemTypeNames()
    {
        var sql = "DECLARE @x ";
        var result = SqlCompletionEngine.Complete(sql, sql.Length, IntelliSenseCatalogSnapshot.Empty);

        Assert.Contains(result.Items, item => item is { Label: "datetime2", Kind: SqlCompletionItemKind.DataType });
    }

    [Theory]
    [InlineData("DECLARE @x int = |")]
    [InlineData("DECLARE @x int; SET @x = @x + |")]
    public void QE004_ValuePositions_AreNotTypePositions(string markedSql)
    {
        Assert.Equal(SqlCompletionContextKind.Expression, Complete(markedSql).ContextKind);
    }

    // ---- EXEC ----

    [Theory]
    [InlineData("EXEC dbo.uspGetOrders |")]
    [InlineData("EXEC dbo.uspGetOrders @|")]
    [InlineData("EXECUTE @rc = uspGetOrders @|")]
    public void QE004_ExecParameters_ListProcedureParameters(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Parameters, result.ContextKind);
        Assert.Equal(["@CustomerId", "@Total"], result.Items.Select(item => item.Label));
        Assert.Equal("money output", result.Items[1].Detail);
    }

    [Fact]
    public void QE004_ExecParameters_OmitParametersAlreadyNamed()
    {
        var result = Complete("EXEC dbo.uspGetOrders @CustomerId = 1, @|");

        Assert.Equal("@Total", Assert.Single(result.Items).Label);
    }

    [Fact]
    public void QE004_ExecReturnCode_ListsProcedures()
    {
        var result = Complete("DECLARE @rc int; EXEC @rc = |");

        Assert.Equal(SqlCompletionContextKind.Procedure, result.ContextKind);
        Assert.Contains(result.Items, item => item is { Label: "uspGetOrders", Kind: SqlCompletionItemKind.StoredProcedure });
    }

    // ---- Statements after EXEC without ';' (issue #467) ----

    private const string InsertExec =
        "INSERT INTO #TBempresa\nEXEC usp_SelectEmpresa 'TBempresa', 'DFcod_empresa', 'DFcod_empresa', @empresa\n";

    [Theory]
    [InlineData(InsertExec + "select|")]
    [InlineData(InsertExec + "sel|")]
    [InlineData("EXEC dbo.uspGetOrders\nselect|")]
    [InlineData("DECLARE @rc int; EXEC @rc = dbo.uspGetOrders 1\nselect|")]
    [InlineData("EXEC (N'SELECT 1')\nselect|")]
    public void QE004_467_StatementAfterExecWithoutSemicolon_OffersSelectNotProcedures(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.General, result.ContextKind);
        Assert.Equal("SELECT", result.Items[0].Label);
        Assert.Equal(SqlCompletionItemKind.Keyword, result.Items[0].Kind);
        Assert.DoesNotContain(result.Items, item => item.Kind == SqlCompletionItemKind.StoredProcedure);
    }

    [Fact]
    public void QE004_467_ExecArguments_AreNotAProcedureNamePosition()
    {
        var result = Complete("EXEC dbo.uspGetOrders 1, |");

        Assert.Equal(SqlCompletionContextKind.Parameters, result.ContextKind);
        Assert.DoesNotContain(Complete("EXEC dbo.uspGetOrders 1, us|").Items,
            item => item.Kind == SqlCompletionItemKind.StoredProcedure);
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.Customers\nsel|")]
    [InlineData("SELECT * FROM dbo.Customers c\nsel|")]
    [InlineData("UPDATE dbo.Customers SET Name = 'x' FROM dbo.Customers\nsel|")]
    public void QE004_467_StatementAfterTableSourceWithoutSemicolon_OffersSelect(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Contains(result.Items, item => item is { Label: "SELECT", Kind: SqlCompletionItemKind.Keyword });
    }

    [Theory]
    [InlineData("EXEC |")]
    [InlineData("EXEC\ns|")]
    [InlineData("EXECUTE usp|")]
    [InlineData("DECLARE @rc int; EXEC @rc = |")]
    [InlineData("DECLARE @rc int; EXEC @rc = usp|")]
    [InlineData("SELECT 1\nEXEC usp|")]
    public void QE004_467_ProcedurePosition_StillListsProcedures(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Procedure, result.ContextKind);
        Assert.Contains(result.Items, item => item is { Label: "uspGetOrders", Kind: SqlCompletionItemKind.StoredProcedure });
    }

    // ---- Object targets ----

    [Theory]
    [InlineData("CREATE TABLE t (Id int REFERENCES |")]
    [InlineData("INSERT |")]
    [InlineData("DROP TABLE IF EXISTS |")]
    public void QE004_TableTargets_ListTables(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.TableSource, result.ContextKind);
        Assert.Contains(result.Items, item => item.Label == "Customers");
        Assert.DoesNotContain(result.Items, item => item.Label == "uspGetOrders");
    }

    [Fact]
    public void QE004_InsertWithoutInto_AlsoOffersInto()
    {
        Assert.Contains(Complete("INSERT |").Items, item => item is { Label: "INTO", Kind: SqlCompletionItemKind.Keyword });
    }

    [Theory]
    [InlineData("ALTER PROCEDURE |")]
    [InlineData("ALTER PROC |")]
    [InlineData("DROP PROCEDURE |")]
    [InlineData("DROP PROCEDURE IF EXISTS |")]
    [InlineData("CREATE OR ALTER PROCEDURE |")]
    [InlineData("ALTER PROCEDURE dbo.|")]
    public void QE004_ProcedureTargets_ListUserProcedures(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Contains(result.Items, item => item is { Label: "uspGetOrders", Kind: SqlCompletionItemKind.StoredProcedure });
        Assert.DoesNotContain(result.Items, item => item.Label is "Customers" or "sp_who");
    }

    [Theory]
    [InlineData("ALTER VIEW |")]
    [InlineData("DROP VIEW |")]
    [InlineData("DROP VIEW dbo.|")]
    public void QE004_ViewTargets_ListViews(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal("ActiveCustomers", Assert.Single(result.Items, item => item.Kind != SqlCompletionItemKind.Schema).Label);
    }

    // ---- Common table expressions ----

    private const string RecentCte = "WITH recent AS (SELECT OrderId, CustomerId AS Buyer FROM dbo.Orders) ";

    [Fact]
    public void QE004_Cte_IsOfferedAsTableSourceInItsStatement()
    {
        var result = Complete(RecentCte + "SELECT * FROM |");

        Assert.Contains(result.Items, item => item is { Label: "recent", Kind: SqlCompletionItemKind.Table });
    }

    [Theory]
    [InlineData(RecentCte + "SELECT r.| FROM recent r")]
    [InlineData(RecentCte + "SELECT recent.|")]
    [InlineData("WITH recent (OrderId, Buyer) AS (SELECT 1, 2) SELECT recent.| FROM recent")]
    public void QE004_CteMembers_ListCteColumns(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(["Buyer", "OrderId"], result.Items.Select(item => item.Label).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void QE004_CteWithStar_ExpandsSourceColumnsInExpressions()
    {
        var result = Complete("WITH c AS (SELECT * FROM dbo.Customers), o AS (SELECT OrderId FROM dbo.Orders) SELECT | FROM c, o");

        var columns = result.Items.Where(item => item.Kind == SqlCompletionItemKind.Column).Select(item => item.Label);
        Assert.Equal(["CustomerId", "Name", "OrderId"], columns.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(RecentCte + "SELECT * FROM recent; SELECT * FROM |")]
    [InlineData(RecentCte + "SELECT * FROM recent\nSELECT * FROM |")]
    public void QE004_Cte_IsNotOfferedAfterItsStatement(string markedSql)
    {
        Assert.DoesNotContain(Complete(markedSql).Items, item => item.Label == "recent");
    }

    // ---- Parenthesized table sources & table aliases in expressions (issue #543) ----

    [Theory]
    [InlineData("SELECT * FROM (|")]
    [InlineData("SELECT * FROM dbo.Customers c INNER JOIN (|")]
    [InlineData("SELECT * FROM dbo.Customers c LEFT JOIN (|")]
    [InlineData("SELECT * FROM dbo.Customers c CROSS APPLY (|")]
    [InlineData("SELECT * FROM dbo.Customers c OUTER APPLY (|")]
    [InlineData("SELECT * FROM dbo.Customers c, (|")]
    [InlineData("SELECT * FROM ((|")]
    [InlineData("SELECT * FROM TBpalete_usado palt (NOLOCK) INNER JOIN (\n    |")]
    public void QE004_543_ParenthesizedTableSource_OffersSelectAndValuesAlongsideTableSources(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.TableSource, result.ContextKind);
        Assert.Contains(result.Items, item => item is { Label: "SELECT", Kind: SqlCompletionItemKind.Keyword });
        Assert.Contains(result.Items, item => item is { Label: "VALUES", Kind: SqlCompletionItemKind.Keyword });
        Assert.Contains(result.Items, item => item is { Label: "Customers", Kind: SqlCompletionItemKind.Table });
        Assert.Contains(result.Items, item => item is { Label: "dbo", Kind: SqlCompletionItemKind.Schema });
    }

    [Theory]
    [InlineData("SELECT * FROM (sele|")]
    [InlineData("SELECT * FROM dbo.Customers c INNER JOIN (sele|")]
    [InlineData("SELECT * FROM dbo.Customers c LEFT JOIN (sele|")]
    [InlineData("SELECT * FROM dbo.Customers c CROSS APPLY (sele|")]
    [InlineData("SELECT * FROM dbo.Customers c OUTER APPLY (sele|")]
    [InlineData("SELECT * FROM dbo.Customers c, (sele|")]
    [InlineData("SELECT * FROM ((sele|")]
    [InlineData("SELECT * FROM TBpalete_usado palt (NOLOCK) INNER JOIN (\n    sele|")]
    public void QE004_543_ParenthesizedTableSource_TypingSeleSelectsSelect(string markedSql)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.TableSource, result.ContextKind);
        Assert.NotEmpty(result.Items);
        Assert.Equal(("SELECT", SqlCompletionItemKind.Keyword), (result.Items[0].Label, result.Items[0].Kind));
    }

    [Fact]
    public void QE004_543_GroupedJoinsKeepSchemaAndTableCompletion_AndUnparenthesizedFromOmitsSelect()
    {
        var schemaResult = Complete("SELECT * FROM dbo.Customers c JOIN (dbo.|");
        Assert.Equal(SqlCompletionContextKind.SchemaObjects, schemaResult.ContextKind);
        Assert.Contains(schemaResult.Items, item => item is { Label: "Orders", Kind: SqlCompletionItemKind.Table });
        Assert.DoesNotContain(schemaResult.Items, item => item.Label is "SELECT" or "VALUES");

        var tableResult = Complete("SELECT * FROM dbo.Customers c JOIN (Ord|");
        Assert.Equal(SqlCompletionContextKind.TableSource, tableResult.ContextKind);
        Assert.Equal(("Orders", SqlCompletionItemKind.Table), (tableResult.Items[0].Label, tableResult.Items[0].Kind));

        foreach (var unparenthesized in new[]
                 {
                     "SELECT * FROM sele|",
                     "SELECT * FROM dbo.Customers c JOIN sele|",
                     "SELECT * FROM dbo.Customers c CROSS APPLY sele|",
                     "SELECT * FROM dbo.Customers c, sele|"
                 })
        {
            var result = Complete(unparenthesized);
            Assert.DoesNotContain(result.Items, item => item.Label is "SELECT" or "VALUES");
        }
    }

    [Theory]
    [InlineData("SELECT * FROM (SELECT 1 AS a) as|", "AS")]
    [InlineData("SELECT * FROM (SELECT 1 AS a) whe|", "WHERE")]
    [InlineData("SELECT * FROM (SELECT 1 AS a) jo|", "JOIN")]
    [InlineData("SELECT * FROM (dbo.Customers c JOIN dbo.Orders o ON c.CustomerId = o.CustomerId) whe|", "WHERE")]
    [InlineData("SELECT * FROM (dbo.Customers c JOIN dbo.Orders o ON c.CustomerId = o.CustomerId) as|", "AS")]
    [InlineData("SELECT * FROM dbo.Customers c, (SELECT 1 AS a) as|", "AS")]
    [InlineData("SELECT * FROM dbo.Customers c CROSS APPLY (SELECT 1 AS a) as|", "AS")]
    public void QE004_543_AfterClosedParenthesizedTableSource_OffersFollowUpKeywords(string markedSql, string expectedKeyword)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.TableSource, result.ContextKind);
        Assert.Contains(result.Items, item => item.Label == expectedKeyword && item.Kind == SqlCompletionItemKind.Keyword);
        Assert.Equal(expectedKeyword, result.Items[0].Label);
    }

    [Theory]
    [InlineData("SELECT pa|\nFROM TBpalete_usado palt (NOLOCK)", "palt", true)]
    [InlineData("SELECT *\nFROM TBpalete_usado palt (NOLOCK)\nINNER JOIN (SELECT 1 AS Id) sub ON pa|", "palt", true)]
    [InlineData("SELECT *\nFROM TBpalete_usado palt (NOLOCK)\nINNER JOIN (SELECT 1 AS Id) sub ON su|", "sub", true)]
    [InlineData("SELECT * FROM dbo.Customers palt WHERE pa|", "palt", true)]
    [InlineData("SELECT * FROM dbo.Customers palt JOIN dbo.Orders ord ON pa|", "palt", true)]
    [InlineData("SELECT * FROM dbo.Customers palt GROUP BY pa|", "palt", true)]
    [InlineData("SELECT * FROM dbo.Customers palt GROUP BY Name HAVING pa|", "palt", true)]
    [InlineData("SELECT * FROM dbo.Customers palt ORDER BY pa|", "palt", true)]
    [InlineData("UPDATE palt SET Name = pa| FROM dbo.Customers palt", "palt", true)]
    [InlineData("UPDATE dbo.Customers SET Name = Cust|", "Customers", false)]
    [InlineData("DELETE palt FROM dbo.Customers palt WHERE pa|", "palt", true)]
    [InlineData("DELETE FROM dbo.Orders WHERE Ord|", "Orders", false)]
    [InlineData("DELETE dbo.Orders WHERE Ord|", "Orders", false)]
    [InlineData("SELECT * FROM dbo.Customers palt WHERE (pa|)", "palt", true)]
    [InlineData("SELECT COUNT(pa|) FROM dbo.Customers palt", "palt", true)]
    [InlineData("SELECT * FROM dbo.Customers WHERE Cust|", "Customers", false)]
    [InlineData("SELECT * FROM dbo.fnGetOrders(1) tvf WHERE tv|", "tvf", true)]
    [InlineData(RecentCte + "SELECT rec| FROM recent", "recent", true)]
    [InlineData(RecentCte + "SELECT rc| FROM recent rc", "rc", true)]
    public void QE004_543_ExpressionPositions_OfferVisibleSourceQualifiers(
        string markedSql,
        string expectedQualifier,
        bool expectFirst)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Expression, result.ContextKind);
        Assert.Contains(result.Items, item => item.Label == expectedQualifier);
        if (expectFirst)
            Assert.Equal(expectedQualifier, result.Items[0].Label);
        else
            Assert.Equal(SqlCompletionItemKind.Column, result.Items[0].Kind);
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.Customers palt WHERE (|)", "Name", "palt")]
    [InlineData("SELECT COUNT(|) FROM dbo.Customers palt", "Name", "palt")]
    public void QE004_543_GroupingParensAndFunctionArgs_OfferBothColumnsAndAliases(
        string markedSql,
        string expectedColumn,
        string expectedAlias)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Expression, result.ContextKind);
        Assert.Contains(result.Items, item => item.Label == expectedColumn && item.Kind == SqlCompletionItemKind.Column);
        Assert.Contains(result.Items, item => item.Label == expectedAlias && item.Kind == SqlCompletionItemKind.Table);
    }

    [Fact]
    public void QE004_543_ExpressionRanking_PlacesSourceQualifiersAfterColumnsAndVariablesAndBeforeFunctionsSchemasKeywords()
    {
        var result = Complete("DECLARE @v int;\nSELECT | FROM dbo.Customers cust");

        var columnIdx = FindIndex(result.Items, item => item.Kind == SqlCompletionItemKind.Column);
        var variableIdx = FindIndex(result.Items, item => item.Kind == SqlCompletionItemKind.Variable);
        var aliasIdx = FindIndex(result.Items, item => item is { Label: "cust", Kind: SqlCompletionItemKind.Table });
        var scalarFnIdx = FindIndex(result.Items, item => item.Kind == SqlCompletionItemKind.ScalarFunction);
        var sysFnIdx = FindIndex(result.Items, item => item.Kind == SqlCompletionItemKind.SystemFunction);
        var schemaIdx = FindIndex(result.Items, item => item.Kind == SqlCompletionItemKind.Schema);
        var keywordIdx = FindIndex(result.Items, item => item.Kind == SqlCompletionItemKind.Keyword);

        Assert.True(columnIdx >= 0 && variableIdx >= 0 && aliasIdx >= 0 && scalarFnIdx >= 0 &&
                    sysFnIdx >= 0 && schemaIdx >= 0 && keywordIdx >= 0);
        Assert.True(columnIdx < aliasIdx);
        Assert.True(variableIdx < aliasIdx);
        Assert.True(aliasIdx < scalarFnIdx);
        Assert.True(aliasIdx < sysFnIdx);
        Assert.True(aliasIdx < schemaIdx);
        Assert.True(aliasIdx < keywordIdx);
    }

    [Theory]
    [InlineData("SELECT c| FROM dbo.Customers c", "c")]
    [InlineData("SELECT * FROM dbo.Customers c WHERE c|", "c")]
    [InlineData("SELECT * FROM dbo.Customers c WHERE (c|)", "c")]
    [InlineData("SELECT * FROM dbo.Orders o WHERE o|", "o")]
    [InlineData("SELECT * FROM TBpalete_usado palt (NOLOCK) INNER JOIN (SELECT 1 AS Id) sub ON sub|", "sub")]
    public void QE004_543_ExactAliasMatch_RanksFirstAheadOfPrefixColumnsFunctionsAndKeywords(string markedSql, string alias)
    {
        var result = Complete(markedSql);

        Assert.Equal(SqlCompletionContextKind.Expression, result.ContextKind);
        Assert.NotEmpty(result.Items);
        Assert.Equal(alias, result.Items[0].Label);
        Assert.Equal(SqlCompletionItemKind.Table, result.Items[0].Kind);
    }

    [Fact]
    public void QE004_543_AliasVisibility_RespectsOnJoinGroupApplyCorrelatedSubqueryDerivedTableAndBoundaries()
    {
        // ON sees only sources to its left in the same comma-separated join group.
        var onComma = Complete("SELECT * FROM dbo.Customers c, dbo.Orders o JOIN dbo.Orders p ON |");
        Assert.Contains(onComma.Items, item => item.Label == "o" && item.Kind == SqlCompletionItemKind.Table);
        Assert.Contains(onComma.Items, item => item.Label == "p" && item.Kind == SqlCompletionItemKind.Table);
        Assert.DoesNotContain(onComma.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);

        var onRight = Complete("SELECT * FROM dbo.Orders o JOIN dbo.Orders p ON | JOIN dbo.Customers c ON c.CustomerId = p.CustomerId");
        Assert.Contains(onRight.Items, item => item.Label == "o" && item.Kind == SqlCompletionItemKind.Table);
        Assert.Contains(onRight.Items, item => item.Label == "p" && item.Kind == SqlCompletionItemKind.Table);
        Assert.DoesNotContain(onRight.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);

        // CROSS APPLY sees outer visible aliases to its left in its join group, not before comma or to its right.
        var crossApply = Complete("SELECT * FROM dbo.Customers c CROSS APPLY (SELECT |) a");
        Assert.Contains(crossApply.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);

        var crossApplyComma = Complete("SELECT * FROM dbo.Customers c, dbo.Orders o CROSS APPLY (SELECT |) a");
        Assert.Contains(crossApplyComma.Items, item => item.Label == "o" && item.Kind == SqlCompletionItemKind.Table);
        Assert.DoesNotContain(crossApplyComma.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);

        var crossApplyRight = Complete("SELECT * FROM dbo.Orders o CROSS APPLY (SELECT |) a CROSS JOIN dbo.Customers c");
        Assert.Contains(crossApplyRight.Items, item => item.Label == "o" && item.Kind == SqlCompletionItemKind.Table);
        Assert.DoesNotContain(crossApplyRight.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);

        // Correlated subqueries see outer visible aliases.
        var existsSubquery = Complete("SELECT * FROM dbo.Customers c WHERE EXISTS (SELECT |)");
        Assert.Contains(existsSubquery.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);

        var existsWithOwnFrom = Complete("SELECT * FROM dbo.Customers c WHERE EXISTS (SELECT 1 FROM dbo.Orders o WHERE |)");
        Assert.Contains(existsWithOwnFrom.Items, item => item.Label == "o" && item.Kind == SqlCompletionItemKind.Table);
        Assert.Contains(existsWithOwnFrom.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);

        // Derived tables do not see sibling outer aliases.
        foreach (var derivedSql in new[]
                 {
                     "SELECT * FROM dbo.Customers c JOIN (SELECT |) d ON 1 = 1",
                     "SELECT * FROM dbo.Customers c INNER JOIN (SELECT |",
                     "SELECT * FROM dbo.Customers c, (SELECT |) d"
                 })
        {
            var derived = Complete(derivedSql);
            Assert.DoesNotContain(derived.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);
        }

        // Aliases do not leak across ';', GO, or set operators.
        foreach (var boundarySql in new[]
                 {
                     "SELECT * FROM dbo.Customers c; SELECT |",
                     "SELECT * FROM dbo.Customers c\nGO\nSELECT |",
                     "SELECT * FROM dbo.Customers c UNION SELECT |",
                     "SELECT * FROM dbo.Customers c UNION ALL SELECT |",
                     "SELECT * FROM dbo.Customers c EXCEPT SELECT |",
                     "SELECT * FROM dbo.Customers c INTERSECT SELECT |",
                     "SELECT | UNION SELECT * FROM dbo.Customers c"
                 })
        {
            var boundary = Complete(boundarySql);
            Assert.DoesNotContain(boundary.Items, item => item.Label == "c" && item.Kind == SqlCompletionItemKind.Table);
        }
    }

    private static int FindIndex(IReadOnlyList<SqlCompletionItem> items, Predicate<SqlCompletionItem> match)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (match(items[i]))
                return i;
        }
        return -1;
    }

    private static SqlCompletionResult Complete(string markedSql)
    {
        var offset = markedSql.IndexOf('|', StringComparison.Ordinal);
        return SqlCompletionEngine.Complete(markedSql.Remove(offset, 1), offset, CreateSnapshot());
    }

    private static IntelliSenseCatalogSnapshot CreateSnapshot()
    {
        var objects = new List<IntelliSenseObject>
        {
            new(10, 1, "dbo", "Customers", IntelliSenseObjectKind.UserTable),
            new(11, 1, "dbo", "Orders", IntelliSenseObjectKind.UserTable),
            new(13, 1, "dbo", "ActiveCustomers", IntelliSenseObjectKind.View),
            new(14, 1, "dbo", "uspGetOrders", IntelliSenseObjectKind.StoredProcedure),
            new(15, 1, "dbo", "usp_SelectEmpresa", IntelliSenseObjectKind.StoredProcedure),
            new(16, 1, "dbo", "fnGetOrders", IntelliSenseObjectKind.InlineTableValuedFunction),
            new(17, 1, "dbo", "fnCalc", IntelliSenseObjectKind.ScalarFunction)
        };
        var columns = new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>
        {
            [10] =
            [
                new IntelliSenseColumn(10, 1, "CustomerId", 56, "int", 4, 10, 0, false),
                new IntelliSenseColumn(10, 2, "Name", 231, "nvarchar", 100, 0, 0, false)
            ],
            [11] =
            [
                new IntelliSenseColumn(11, 1, "OrderId", 56, "int", 4, 10, 0, false),
                new IntelliSenseColumn(11, 2, "CustomerId", 56, "int", 4, 10, 0, false)
            ],
            [13] = [new IntelliSenseColumn(13, 1, "Name", 231, "nvarchar", 100, 0, 0, false)]
        };
        var parameters = new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>
        {
            [14] =
            [
                new IntelliSenseParameter(14, 0, string.Empty, 56, "int", 4, 10, 0, true),
                new IntelliSenseParameter(14, 1, "@CustomerId", 56, "int", 4, 10, 0, false),
                new IntelliSenseParameter(14, 2, "@Total", 60, "money", 8, 19, 4, true)
            ]
        };
        IReadOnlyList<IntelliSenseType> types =
        [
            new(56, 4, "sys", "int", false),
            new(231, 4, "sys", "nvarchar", false),
            new(257, 1, "dbo", "Phone", false),
            new(258, 1, "dbo", "OrderList", true),
            new(259, 5, "app", "Code", false)
        ];
        var db = new IntelliSenseDatabaseMetadata(
            "Sales",
            [new IntelliSenseSchema(1, "dbo"), new IntelliSenseSchema(5, "app")],
            objects,
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(columns),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(parameters),
            types);

        return new IntelliSenseCatalogSnapshot(
            ["master", "Sales"],
            "Sales",
            new ReadOnlyDictionary<string, IntelliSenseDatabaseMetadata>(
                new Dictionary<string, IntelliSenseDatabaseMetadata>(StringComparer.OrdinalIgnoreCase) { ["Sales"] = db }),
            isLoading: false,
            lastError: null,
            version: 1);
    }
}
