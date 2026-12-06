using System.Collections.ObjectModel;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SqlQuickInfoTests
{
    private static SqlQuickInfo? At(string sql, string marker, int occurrence = 0, IntelliSenseCatalogSnapshot? snapshot = null)
    {
        var index = -1;
        for (var i = 0; i <= occurrence; i++)
            index = sql.IndexOf(marker, index + 1, StringComparison.Ordinal);
        Assert.True(index >= 0, $"'{marker}' not found");
        return SqlCompletionEngine.GetQuickInfo(sql, index, snapshot ?? CreateSnapshot());
    }

    [Fact]
    public void QE004_05_HoverColumnViaAlias_ShowsTypeAndNullability()
    {
        var info = At("SELECT c.Name FROM dbo.Customers c", "Name");

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal("Name", info.Name);
        Assert.Equal("nvarchar(50)", info.DataType);
        Assert.False(info.IsNullable);
        Assert.Equal(9, info.Start);
        Assert.Equal(4, info.Length);
    }

    [Fact]
    public void QE004_05_HoverUnqualifiedColumn_ResolvesFromStatementSources()
    {
        var info = At("SELECT Email FROM dbo.Customers WHERE CustomerId = 1", "Email");

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal("varchar(100)", info.DataType);
        Assert.True(info.IsNullable);

        var key = At("SELECT Email FROM dbo.Customers WHERE CustomerId = 1", "CustomerId");
        Assert.Equal(("int", false), (key!.DataType, key.IsNullable));
    }

    [Fact]
    public void QE004_05_HoverTableQualifiedAndSchemaQualifiedColumns()
    {
        Assert.Equal("nvarchar(50)", At("SELECT Customers.Name FROM dbo.Customers", "Name")!.DataType);
        Assert.Equal("nvarchar(50)", At("SELECT dbo.Customers.Name FROM dbo.Customers", "Name")!.DataType);
    }

    [Fact]
    public void QE004_05_HoverColumnInInsertListAndUpdateSet()
    {
        var insert = At("INSERT INTO dbo.Customers (Name, Email) VALUES (N'a', 'b')", "Email");
        Assert.Equal((SqlQuickInfoKind.Column, "varchar(100)"), (insert!.Kind, insert.DataType));

        var update = At("UPDATE dbo.Customers SET Name = N'x'", "Name");
        Assert.Equal((SqlQuickInfoKind.Column, "nvarchar(50)"), (update!.Kind, update.DataType));
    }

    [Theory]
    [InlineData("SELECT LEN(Name) FROM dbo.Customers")]
    [InlineData("SELECT (Name) FROM dbo.Customers")]
    [InlineData("SELECT UPPER(LTRIM(Name)) FROM dbo.Customers")]
    [InlineData("SELECT CustomerId FROM dbo.Customers WHERE (LEN(Name) > 0)")]
    [InlineData("SELECT * FROM dbo.Customers c JOIN billing.Invoices i ON (LEN(Name) = i.InvoiceId)")]
    [InlineData("UPDATE dbo.Customers SET Email = NULL WHERE LEN(Name) > 0")]
    public void QE004_05_HoverColumnInsideExpressionParentheses_ShowsTypeAndNullability(string sql)
    {
        var info = At(sql, "Name");

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal("Name", info.Name);
        Assert.Equal("nvarchar(50)", info.DataType);
        Assert.False(info.IsNullable);
        Assert.Equal(sql.IndexOf("Name", StringComparison.Ordinal), info.Start);
        Assert.Equal(4, info.Length);
    }

    [Fact]
    public void QE004_05_HoverColumnInsideSubqueries_FollowsScopeRules()
    {
        // The subquery's own source wins over the outer query.
        var inner = At("SELECT Name FROM dbo.Customers WHERE EXISTS (SELECT 1 FROM billing.Invoices WHERE ABS(Amount) > 0)", "Amount");
        Assert.Equal(("money", true), (inner!.DataType, inner.IsNullable));

        // A correlated subquery sees the outer query's columns, including inside a function call.
        var correlated = At("SELECT 1 FROM dbo.Customers WHERE EXISTS (SELECT 1 FROM billing.Invoices WHERE LEN(Name) = InvoiceId)", "Name", 0);
        Assert.Equal(("nvarchar(50)", false), (correlated!.DataType, correlated.IsNullable));

        // A derived table cannot see the sources beside it.
        Assert.Null(At("SELECT * FROM dbo.Customers c, (SELECT LEN(Name) AS n FROM billing.Invoices) d", "Name"));
    }

    [Theory]
    [InlineData("UPDATE dbo.Customers SET Name = N'x' OUTPUT UPPER(inserted.Name);", 1)]
    [InlineData("UPDATE dbo.Customers SET Name = N'x' OUTPUT UPPER(deleted.Name), (inserted.Name);", 1)]
    [InlineData("UPDATE dbo.Customers SET Name = N'x' OUTPUT UPPER(deleted.Name), (inserted.Name);", 2)]
    [InlineData("DELETE FROM dbo.Customers OUTPUT UPPER(deleted.Name);", 0)]
    [InlineData("DELETE FROM dbo.Customers OUTPUT LEN(LTRIM(deleted.Name)) INTO @log;", 0)]
    [InlineData("INSERT INTO dbo.Customers (Name) OUTPUT UPPER(inserted.Name) VALUES (N'a');", 1)]
    public void QE004_05_HoverOutputColumnInsideExpression_ShowsTypeAndNullability(string sql, int occurrence)
    {
        var info = At(sql, "Name", occurrence);

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal(("Name", "nvarchar(50)", false), (info.Name, info.DataType, info.IsNullable));
    }

    [Fact]
    public void QE004_05_HoverInsertedOutsideOutput_ShowsNothing()
    {
        Assert.Null(At("UPDATE dbo.Customers SET Name = UPPER(inserted.Name);", "Name", 1));
    }

    [Theory]
    [InlineData("WITH cte AS (SELECT Name FROM dbo.Customers) SELECT Name FROM cte;", "Name", "nvarchar(50)", false)]
    [InlineData("WITH cte AS (SELECT c.Name FROM dbo.Customers c) SELECT x.Name FROM cte x;", "Name", "nvarchar(50)", false)]
    [InlineData("WITH cte AS (SELECT c.Email AS Mail FROM dbo.Customers c) SELECT Mail FROM cte;", "Mail", "varchar(100)", true)]
    [InlineData("WITH cte AS (SELECT Mail = Email FROM dbo.Customers) SELECT Mail FROM cte;", "Mail", "varchar(100)", true)]
    [InlineData("WITH cte (Id, Who) AS (SELECT CustomerId, Name FROM dbo.Customers) SELECT Who FROM cte;", "Who", "nvarchar(50)", false)]
    [InlineData("WITH cte AS (SELECT * FROM billing.Invoices) SELECT Amount FROM cte;", "Amount", "money", true)]
    [InlineData("WITH a AS (SELECT Name FROM dbo.Customers), b AS (SELECT Name FROM a) SELECT Name FROM b;", "Name", "nvarchar(50)", false)]
    [InlineData("WITH cte AS (SELECT d.* FROM (SELECT Name FROM dbo.Customers) AS d) SELECT Name FROM cte;", "Name", "nvarchar(50)", false)]
    [InlineData("WITH cte AS (SELECT * FROM (SELECT Email FROM dbo.Customers) d) SELECT cte.Email FROM cte;", "Email", "varchar(100)", true)]
    public void QE004_05_HoverCteColumnProjectedFromTable_ShowsTypeAndNullability(
        string sql, string marker, string type, bool nullable)
    {
        var info = SqlCompletionEngine.GetQuickInfo(sql, sql.LastIndexOf(marker, StringComparison.Ordinal), CreateSnapshot());

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal((marker, type, (bool?)nullable), (info.Name, info.DataType, info.IsNullable));
        Assert.Equal(sql.LastIndexOf(marker, StringComparison.Ordinal), info.Start);
    }

    [Theory]
    [InlineData("WITH cte (Id, Who, Mail, Extra) AS (SELECT c.*, c.CustomerId FROM dbo.Customers c) SELECT Who FROM cte;", "Who", "nvarchar(50)", false)]
    [InlineData("WITH cte (Id, Who, Mail, Extra) AS (SELECT c.*, c.CustomerId FROM dbo.Customers c) SELECT Extra FROM cte;", "Extra", "int", false)]
    [InlineData("WITH cte (Id, Who, Mail) AS (SELECT c.* FROM dbo.Customers c) SELECT Mail FROM cte;", "Mail", "varchar(100)", true)]
    [InlineData("WITH cte (A, B, C, D) AS (SELECT c.Email, * FROM dbo.Customers c) SELECT C FROM cte;", "C", "nvarchar(50)", false)]
    [InlineData("WITH cte (A, B, C, D, E) AS (SELECT c.*, i.* FROM dbo.Customers c, billing.Invoices i) SELECT E FROM cte;", "E", "money", true)]
    [InlineData("WITH cte (Id, Who, Mail, OtherMail) AS (SELECT a.*, b.Email FROM dbo.Customers a JOIN dbo.Customers b ON a.CustomerId = b.CustomerId) SELECT OtherMail FROM cte;", "OtherMail", "varchar(100)", true)]
    [InlineData("WITH cte (A, B, C, Id, Who) AS (SELECT a.*, b.CustomerId, b.Name FROM dbo.Customers a JOIN dbo.Customers b ON a.CustomerId = b.CustomerId) SELECT Who FROM cte;", "Who", "nvarchar(50)", false)]
    [InlineData("WITH cte (Mail, Id, Who, Mail2) AS (SELECT a.Email, b.* FROM dbo.Customers a, dbo.Customers b) SELECT Mail2 FROM cte;", "Mail2", "varchar(100)", true)]
    public void QE004_05_HoverCteColumnListAfterWildcard_UsesExpandedPosition(
        string sql, string marker, string type, bool nullable)
    {
        var info = SqlCompletionEngine.GetQuickInfo(sql, sql.LastIndexOf(marker, StringComparison.Ordinal), CreateSnapshot());

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal((marker, type, (bool?)nullable), (info.Name, info.DataType, info.IsNullable));
    }

    [Theory]
    [InlineData("SELECT CustomerId AS Name FROM dbo.Customers ORDER BY Name;", "Name", "int", false)]
    [InlineData("SELECT Name = Email FROM dbo.Customers ORDER BY Name;", "Name", "varchar(100)", true)]
    [InlineData("SELECT c.CustomerId Name FROM dbo.Customers c ORDER BY Name DESC;", "Name", "int", false)]
    [InlineData("SELECT Email AS Mail FROM dbo.Customers ORDER BY Mail;", "Mail", "varchar(100)", true)]
    public void QE004_05_HoverSelectAliasInOrderBy_ResolvesProjectedColumn(
        string sql, string marker, string type, bool nullable)
    {
        var info = SqlCompletionEngine.GetQuickInfo(sql, sql.LastIndexOf(marker, StringComparison.Ordinal), CreateSnapshot());

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal((marker, type, (bool?)nullable), (info.Name, info.DataType, info.IsNullable));
    }

    [Fact]
    public void QE004_05_HoverSelectAliasOutsideOrderBy_UsesTableColumn()
    {
        // WHERE binds to the source column, not the SELECT alias.
        var info = At("SELECT CustomerId AS Name FROM dbo.Customers WHERE Name = N'x' ORDER BY Name;", "Name", 1);

        Assert.Equal(("nvarchar(50)", (bool?)false), (info!.DataType, info.IsNullable));

        // A qualified ORDER BY column still binds to the source.
        var qualified = At("SELECT CustomerId AS Name FROM dbo.Customers c ORDER BY c.Name;", "Name", 1);
        Assert.Equal("nvarchar(50)", qualified!.DataType);

        // An alias inside an ORDER BY expression or an OVER clause is not visible.
        Assert.Equal("nvarchar(50)", At("SELECT CustomerId AS Name FROM dbo.Customers ORDER BY Name + N'x';", "Name", 1)!.DataType);
        Assert.Equal(
            "nvarchar(50)",
            At("SELECT CustomerId AS Name, ROW_NUMBER() OVER (ORDER BY Name) AS r FROM dbo.Customers;", "Name", 1)!.DataType);

        // A computed item's alias shows only its name.
        var computed = At("SELECT LEN(Email) AS Name FROM dbo.Customers ORDER BY Name;", "Name", 1);
        Assert.Equal(("Name", (string?)null), (computed!.Name, computed.DataType));
    }

    [Fact]
    public void QE004_05_HoverDerivedTableComputedOrUnknownColumn_ShowsNameOrNothing()
    {
        var computed = At("SELECT d.n FROM (SELECT LEN(Name) AS n FROM dbo.Customers) d;", "n");
        Assert.Equal((SqlQuickInfoKind.Column, "n", (string?)null), (computed!.Kind, computed.Name, computed.DataType));

        Assert.Null(At("SELECT d.Missing FROM (SELECT Name FROM dbo.Customers) d;", "Missing"));

        // Positions after a * whose columns are unknown cannot be mapped to the explicit column list.
        var unknown = At("WITH cte (A, B) AS (SELECT u.*, c.Name FROM dbo.Unknown u, dbo.Customers c) SELECT B FROM cte;", "B", 1);
        Assert.Equal(("B", (string?)null), (unknown!.Name, unknown.DataType));
    }

    [Theory]
    [InlineData("WITH cte (Id, Who, Mail) AS (SELECT c.* FROM dbo.Customers AS c) SELECT Mail FROM cte;", "Mail", "varchar(100)", true)]
    [InlineData("WITH cte (Id, Who, Mail) AS (SELECT c.* FROM dbo.Customers AS c) SELECT Who FROM cte;", "Who", "nvarchar(50)", false)]
    [InlineData("WITH cte (Id, Who, Mail) AS (SELECT * FROM dbo.Customers) SELECT Id FROM cte;", "Id", "int", false)]
    [InlineData("SELECT d.Mail FROM (SELECT c.* FROM dbo.Customers c) AS d (Id, Who, Mail);", "Mail", "varchar(100)", true)]
    public void QE004_05_HoverWildcardProjection_ExpandsCatalogColumnsInColumnIdOrder(
        string sql, string marker, string type, bool nullable)
    {
        // The catalog reader keeps row order, which SQL Server does not guarantee: rows arrive as ids 3, 1, 2.
        var index = sql.LastIndexOf(marker, StringComparison.Ordinal);
        var info = SqlCompletionEngine.GetQuickInfo(sql, index, CreateSnapshot(shuffleCustomerColumns: true));

        Assert.NotNull(info);
        Assert.Equal((SqlQuickInfoKind.Column, marker, type, nullable), (info.Kind, info.Name, info.DataType, info.IsNullable));
    }

    [Theory]
    [InlineData("SELECT f.Name FROM dbo.ListCustomers() AS f;", "Name", 0, "nvarchar(50)", false)]
    [InlineData("SELECT f.Balance FROM dbo.ListCustomers(1, N'x') f;", "Balance", 0, "money", true)]
    [InlineData("SELECT Balance FROM dbo.ListCustomers() f WHERE f.Name = N'a';", "Balance", 0, "money", true)]
    [InlineData("SELECT x.Balance FROM dbo.Customers c CROSS APPLY dbo.ListCustomers(c.CustomerId) AS x;", "Balance", 0, "money", true)]
    public void QE004_05_HoverTableValuedFunctionColumn_ShowsTypeAndNullability(
        string sql, string marker, int occurrence, string type, bool nullable)
    {
        var info = At(sql, marker, occurrence);

        Assert.NotNull(info);
        Assert.Equal((SqlQuickInfoKind.Column, marker, type, nullable), (info.Kind, info.Name, info.DataType, info.IsNullable));
        Assert.Equal(IndexOf(sql, marker, occurrence), info.Start);
    }

    [Theory]
    [InlineData("SELECT d.Name FROM dbo.Customers AS c CROSS APPLY (SELECT c.Name) AS d;", "nvarchar(50)", false)]
    [InlineData("SELECT d.Name FROM dbo.Customers c OUTER APPLY (SELECT c.Name, i.Amount FROM billing.Invoices i) d;", "nvarchar(50)", false)]
    [InlineData("SELECT d.Email FROM dbo.Customers c CROSS APPLY (SELECT Email) d;", "varchar(100)", true)]
    public void QE004_05_HoverApplyColumnProjectedFromLeftSource_ShowsTypeAndNullability(
        string sql, string type, bool nullable)
    {
        // The first occurrence of the column is the outer select's reference to the APPLY output.
        var marker = sql.Contains("Email", StringComparison.Ordinal) ? "Email" : "Name";
        var info = At(sql, marker);

        Assert.NotNull(info);
        Assert.Equal((SqlQuickInfoKind.Column, marker, type, nullable), (info.Kind, info.Name, info.DataType, info.IsNullable));
        Assert.Equal(IndexOf(sql, marker, 0), info.Start);
    }

    [Theory]
    [InlineData("SELECT d.Name FROM dbo.Customers c CROSS APPLY (SELECT c.*) d;", "Name", "nvarchar(50)", false)]
    [InlineData("SELECT d.Email FROM dbo.Customers c CROSS APPLY (SELECT c.*) AS d;", "Email", "varchar(100)", true)]
    [InlineData("SELECT d.Who FROM dbo.Customers c CROSS APPLY (SELECT c.*) d (Id, Who, Mail);", "Who", "nvarchar(50)", false)]
    [InlineData("SELECT d.Mail FROM dbo.Customers c OUTER APPLY (SELECT c.*) d (Id, Who, Mail);", "Mail", "varchar(100)", true)]
    public void QE004_05_HoverApplyWildcardOverLeftSource_ShowsTypeAndNullability(
        string sql, string marker, string type, bool nullable)
    {
        var info = At(sql, marker);

        Assert.NotNull(info);
        Assert.Equal((SqlQuickInfoKind.Column, marker, type, nullable), (info.Kind, info.Name, info.DataType, info.IsNullable));
        Assert.Equal(sql.IndexOf(marker, StringComparison.Ordinal), info.Start);

        // A derived table beside the source cannot expand its alias: no catalog details, at most the listed name.
        Assert.Null(At(sql.Replace("CROSS APPLY", ",", StringComparison.Ordinal).Replace("OUTER APPLY", ",", StringComparison.Ordinal), marker)?.DataType);
    }

    [Theory]
    // Customers.Name is nvarchar(50) NOT NULL; Invoices.Name is varchar(25) NULL.
    [InlineData("SELECT d.Name FROM dbo.Customers c, billing.Invoices i CROSS APPLY (SELECT Name) d;", 0, "varchar(25)", true)]
    [InlineData("SELECT d.Name FROM billing.Invoices i, dbo.Customers c CROSS APPLY (SELECT Name) d;", 0, "nvarchar(50)", false)]
    [InlineData("SELECT 1 FROM dbo.Customers c, billing.Invoices i JOIN billing.Invoices j ON Name = N'x';", 0, "varchar(25)", true)]
    public void QE004_05_HoverUnqualifiedColumnInJoinGroup_IgnoresEarlierCommaGroups(
        string sql, int occurrence, string type, bool nullable)
    {
        var info = At(sql, "Name", occurrence, CreateSnapshot(invoiceName: true));

        Assert.NotNull(info);
        Assert.Equal((SqlQuickInfoKind.Column, "Name", type, nullable), (info.Kind, info.Name, info.DataType, info.IsNullable));
    }

    [Theory]
    [InlineData("SELECT CustomerId AS Name FROM dbo.Customers UNION ALL SELECT CustomerId FROM dbo.Customers ORDER BY Name;", "Name", "int", false)]
    [InlineData("SELECT CustomerId AS Id FROM dbo.Customers UNION ALL SELECT CustomerId FROM dbo.Customers ORDER BY Id;", "Id", "int", false)]
    [InlineData("SELECT Email AS Name FROM dbo.Customers UNION SELECT Name FROM dbo.Customers EXCEPT SELECT Name FROM dbo.Customers ORDER BY Name DESC;", "Name", "varchar(100)", true)]
    [InlineData("(SELECT c.CustomerId AS Name FROM dbo.Customers c) UNION SELECT Name FROM dbo.Customers ORDER BY Name;", "Name", "int", false)]
    [InlineData("SELECT * FROM dbo.Customers UNION ALL SELECT * FROM dbo.Customers ORDER BY Email;", "Email", "varchar(100)", true)]
    [InlineData("SELECT CustomerId AS Name FROM dbo.Customers UNION ALL (SELECT CustomerId FROM dbo.Customers) ORDER BY Name;", "Name", "int", false)]
    [InlineData("(SELECT CustomerId AS Name FROM dbo.Customers UNION ALL SELECT CustomerId FROM dbo.Customers) ORDER BY Name;", "Name", "int", false)]
    [InlineData("((SELECT CustomerId AS Name FROM dbo.Customers) UNION ALL (SELECT CustomerId FROM dbo.Customers)) ORDER BY Name;", "Name", "int", false)]
    [InlineData("SELECT Email AS Name FROM dbo.Customers UNION (SELECT Name FROM dbo.Customers EXCEPT SELECT Name FROM dbo.Customers) ORDER BY Name;", "Name", "varchar(100)", true)]
    public void QE004_05_HoverOrderByAfterSetOperator_ResolvesFirstOperandColumn(
        string sql, string marker, string type, bool nullable)
    {
        var info = SqlCompletionEngine.GetQuickInfo(sql, sql.LastIndexOf(marker, StringComparison.Ordinal), CreateSnapshot());

        Assert.NotNull(info);
        Assert.Equal((SqlQuickInfoKind.Column, marker, type, nullable), (info.Kind, info.Name, info.DataType, info.IsNullable));
    }

    [Fact]
    public void QE004_05_HoverOrderByAfterSubqueryPredicate_ResolvesSourceColumn()
    {
        // A trailing IN (SELECT …) is an expression, not a parenthesized query, so Name binds to the source.
        const string sql = "SELECT Name FROM dbo.Customers WHERE CustomerId IN (SELECT CustomerId AS Name FROM dbo.Customers) ORDER BY Name;";
        var info = SqlCompletionEngine.GetQuickInfo(sql, sql.LastIndexOf("Name", StringComparison.Ordinal), CreateSnapshot());

        Assert.Equal((SqlQuickInfoKind.Column, "Name", "nvarchar(50)", (bool?)false), (info!.Kind, info.Name, info.DataType, info.IsNullable));
    }

    [Fact]
    public void QE004_05_HoverOrderByAfterSetOperator_ComputedFirstOperandShowsNameOnly()
    {
        const string sql = "SELECT LEN(Email) AS Name FROM dbo.Customers UNION ALL SELECT Name FROM dbo.Customers ORDER BY Name;";
        var info = SqlCompletionEngine.GetQuickInfo(sql, sql.LastIndexOf("Name", StringComparison.Ordinal), CreateSnapshot());

        Assert.Equal((SqlQuickInfoKind.Column, "Name", (string?)null, (bool?)null), (info!.Kind, info.Name, info.DataType, info.IsNullable));
    }

    [Fact]
    public void QE004_05_HoverDerivedTableProjectingSiblingSource_ShowsNameOnly()
    {
        // Unlike APPLY, a derived table cannot see the sources beside it, so its column has no catalog origin.
        var info = At("SELECT d.Name FROM dbo.Customers AS c, (SELECT c.Name) AS d;", "Name");

        Assert.Equal((SqlQuickInfoKind.Column, "Name", (string?)null), (info!.Kind, info.Name, info.DataType));
    }

    [Theory]
    [InlineData("SELECT d.Name FROM (SELECT Name FROM dbo.Customers) AS d;", "Name", 0, "nvarchar(50)", false)]
    [InlineData("SELECT Name FROM (SELECT Name FROM dbo.Customers) d;", "Name", 0, "nvarchar(50)", false)]
    [InlineData("SELECT d.Mail FROM (SELECT c.Email AS Mail FROM dbo.Customers c) d;", "Mail", 0, "varchar(100)", true)]
    [InlineData("SELECT d.Who FROM (SELECT CustomerId, Name FROM dbo.Customers) d (Id, Who);", "Who", 0, "nvarchar(50)", false)]
    [InlineData("SELECT d.Amount FROM (SELECT * FROM billing.Invoices) d;", "Amount", 0, "money", true)]
    [InlineData("SELECT e.Name FROM (SELECT d.Name FROM (SELECT Name FROM dbo.Customers) d) e;", "Name", 0, "nvarchar(50)", false)]
    [InlineData("SELECT e.Name FROM (SELECT d.* FROM (SELECT Name FROM dbo.Customers) AS d) AS e;", "Name", 0, "nvarchar(50)", false)]
    [InlineData("SELECT Name FROM (SELECT * FROM (SELECT Name, Email FROM dbo.Customers) d) e;", "Name", 0, "nvarchar(50)", false)]
    public void QE004_05_HoverDerivedTableColumnProjectedFromTable_ShowsTypeAndNullability(
        string sql, string marker, int occurrence, string type, bool nullable)
    {
        var info = At(sql, marker, occurrence);

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal((marker, type, (bool?)nullable), (info.Name, info.DataType, info.IsNullable));
        Assert.Equal(sql.IndexOf(marker, StringComparison.Ordinal), info.Start);
    }

    [Fact]
    public void QE004_05_HoverComputedCteColumn_ShowsNameOnly()
    {
        var info = At("WITH cte AS (SELECT LEN(Name) AS n FROM dbo.Customers) SELECT n FROM cte;", "n FROM cte");

        Assert.NotNull(info);
        Assert.Equal((SqlQuickInfoKind.Column, "n"), (info.Kind, info.Name));
        Assert.Null(info.DataType);
        Assert.Null(info.IsNullable);

        // A recursive CTE does not loop forever.
        const string recursiveSql = "WITH r (Name) AS (SELECT Name FROM r UNION ALL SELECT Name FROM r) SELECT Name FROM r;";
        var recursive = SqlCompletionEngine.GetQuickInfo(
            recursiveSql, recursiveSql.LastIndexOf("Name", StringComparison.Ordinal), CreateSnapshot());
        Assert.Equal((SqlQuickInfoKind.Column, "Name"), (recursive!.Kind, recursive.Name));
    }

    [Fact]
    public void QE004_05_HoverColumnOfTableCreatedEarlierInScript()
    {
        const string sql = "CREATE TABLE t (a int NOT NULL, b varchar(10) NULL)\nGO\nSELECT b FROM t";

        var info = At(sql, "b", occurrence: 1);

        Assert.NotNull(info);
        Assert.Equal(SqlQuickInfoKind.Column, info.Kind);
        Assert.Equal("varchar(10)", info.DataType);
        Assert.True(info.IsNullable);
    }

    [Fact]
    public void QE004_QuickInfo_HoverObjects_ShowsKindAndQualifiedName()
    {
        var table = At("SELECT * FROM dbo.Customers", "Customers");
        Assert.Equal((SqlQuickInfoKind.Table, "dbo.Customers"), (table!.Kind, table.Name));

        var unqualified = At("SELECT * FROM Customers", "Customers");
        Assert.Equal((SqlQuickInfoKind.Table, "dbo.Customers"), (unqualified!.Kind, unqualified.Name));

        var view = At("SELECT * FROM dbo.ActiveCustomers", "ActiveCustomers");
        Assert.Equal((SqlQuickInfoKind.View, "dbo.ActiveCustomers"), (view!.Kind, view.Name));

        var schema = At("SELECT * FROM billing.Invoices", "billing");
        Assert.Equal((SqlQuickInfoKind.Schema, "billing"), (schema!.Kind, schema.Name));

        var database = At("USE Sales", "Sales");
        Assert.Equal((SqlQuickInfoKind.Database, "Sales"), (database!.Kind, database.Name));
    }

    [Fact]
    public void QE004_QuickInfo_HoverAlias_ShowsItsSource()
    {
        var info = At("SELECT c.Name FROM dbo.Customers c", "c.");

        Assert.Equal((SqlQuickInfoKind.Table, "dbo.Customers"), (info!.Kind, info.Name));
    }

    [Fact]
    public void QE004_QuickInfo_HoverProcedureAndFunction_ShowsSignature()
    {
        var proc = At("EXEC dbo.uspGetOrders 1", "uspGetOrders");
        Assert.Equal(SqlQuickInfoKind.Procedure, proc!.Kind);
        Assert.Equal("dbo.uspGetOrders", proc.Name);
        Assert.Equal("(@CustomerId int, @Total money OUTPUT)", proc.DataType);

        var function = At("SELECT dbo.fnTotal(1)", "fnTotal");
        Assert.Equal(SqlQuickInfoKind.Function, function!.Kind);
        Assert.Equal("(@OrderId int) RETURNS decimal(10, 2)", function.DataType);
    }

    [Fact]
    public void QE004_QuickInfo_HoverVariable_ShowsDeclaredType()
    {
        const string sql = "DECLARE @Name nvarchar ( 50 ), @n int = 1;\nSELECT @Name, @n";

        var name = At(sql, "@Name", occurrence: 1);
        Assert.Equal((SqlQuickInfoKind.Variable, "@Name", "nvarchar(50)"), (name!.Kind, name.Name, name.DataType));
        Assert.Equal("int", At(sql, "@n", occurrence: 3)!.DataType);
        Assert.Equal("table", At("DECLARE @t TABLE (a int); SELECT * FROM @t", "@t", 1)!.DataType);
    }

    [Fact]
    public void QE004_QuickInfo_NothingForKeywordsCommentsStringsOrUnknownNames()
    {
        Assert.Null(At("SELECT Name FROM dbo.Customers", "SELECT"));
        Assert.Null(At("SELECT 1 -- Name\n", "Name"));
        Assert.Null(At("SELECT 'Name'", "Name"));
        Assert.Null(At("SELECT Missing FROM dbo.Customers", "Missing"));
        Assert.Null(SqlCompletionEngine.GetQuickInfo("SELECT 1", 7, null));
    }

    private static int IndexOf(string sql, string marker, int occurrence)
    {
        var index = -1;
        for (var i = 0; i <= occurrence; i++)
            index = sql.IndexOf(marker, index + 1, StringComparison.Ordinal);
        return index;
    }

    private static IntelliSenseCatalogSnapshot CreateSnapshot(bool shuffleCustomerColumns = false, bool invoiceName = false)
    {
        var objects = new List<IntelliSenseObject>
        {
            new(10, 1, "dbo", "Customers", IntelliSenseObjectKind.UserTable),
            new(13, 1, "dbo", "ActiveCustomers", IntelliSenseObjectKind.View),
            new(14, 1, "dbo", "uspGetOrders", IntelliSenseObjectKind.StoredProcedure),
            new(15, 1, "dbo", "fnTotal", IntelliSenseObjectKind.ScalarFunction),
            new(16, 1, "dbo", "ListCustomers", IntelliSenseObjectKind.InlineTableValuedFunction),
            new(20, 2, "billing", "Invoices", IntelliSenseObjectKind.UserTable)
        };
        IReadOnlyList<IntelliSenseColumn> customerColumns =
        [
            new IntelliSenseColumn(10, 1, "CustomerId", 56, "int", 4, 10, 0, false),
            new IntelliSenseColumn(10, 2, "Name", 231, "nvarchar", 100, 0, 0, false),
            new IntelliSenseColumn(10, 3, "Email", 167, "varchar", 100, 0, 0, true)
        ];
        if (shuffleCustomerColumns)
            customerColumns = [customerColumns[2], customerColumns[0], customerColumns[1]];
        var columns = new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>
        {
            [10] = customerColumns,
            [16] =
            [
                new IntelliSenseColumn(16, 1, "Name", 231, "nvarchar", 100, 0, 0, false),
                new IntelliSenseColumn(16, 2, "Balance", 60, "money", 8, 19, 4, true)
            ],
            [20] =
            [
                new IntelliSenseColumn(20, 1, "InvoiceId", 56, "int", 4, 10, 0, false),
                new IntelliSenseColumn(20, 2, "Amount", 60, "money", 8, 19, 4, true)
            ]
        };
        if (invoiceName)
            columns[20] = [.. columns[20], new IntelliSenseColumn(20, 3, "Name", 167, "varchar", 25, 0, 0, true)];
        var parameters = new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>
        {
            [14] =
            [
                new IntelliSenseParameter(14, 1, "@CustomerId", 56, "int", 4, 10, 0, false),
                new IntelliSenseParameter(14, 2, "@Total", 60, "money", 8, 19, 4, true)
            ],
            [15] =
            [
                new IntelliSenseParameter(15, 0, "", 106, "decimal", 9, 10, 2, false),
                new IntelliSenseParameter(15, 1, "@OrderId", 56, "int", 4, 10, 0, false)
            ]
        };
        var db = new IntelliSenseDatabaseMetadata(
            "Sales",
            [new IntelliSenseSchema(1, "dbo"), new IntelliSenseSchema(2, "billing")],
            objects,
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(columns),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(parameters),
            []);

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
