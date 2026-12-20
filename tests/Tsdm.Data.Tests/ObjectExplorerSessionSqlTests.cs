using System.Data;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class ObjectExplorerSessionSqlTests
{
    [Theory]
    [InlineData(ObjectExplorerMaintenanceAction.RebuildIndex, null, "ALTER INDEX ALL ON [s]]].[t]]] REBUILD;")]
    [InlineData(ObjectExplorerMaintenanceAction.ReorganizeIndex, "ALL", "ALTER INDEX [ALL] ON [s]]].[t]]] REORGANIZE;")]
    [InlineData(ObjectExplorerMaintenanceAction.DisableIndex, "ix]", "ALTER INDEX [ix]]] ON [s]]].[t]]] DISABLE;")]
    [InlineData(ObjectExplorerMaintenanceAction.EnableTrigger, "tr]", "ENABLE TRIGGER [trSchema].[tr]]] ON [s]]].[t]]];")]
    [InlineData(ObjectExplorerMaintenanceAction.DisableTrigger, "tr]", "DISABLE TRIGGER [trSchema].[tr]]] ON [s]]].[t]]];")]
    public void O20_MaintenanceSqlQuotesIdentifiersAndDistinguishesAllFromAnIndexNamedAll(
        ObjectExplorerMaintenanceAction action, string? name, string expected)
    {
        var target = new ObjectExplorerMaintenanceTarget(action, "database", "s]", "t]", name, "trSchema");
        Assert.Equal(expected, ObjectExplorerSession.BuildMaintenanceStatement(target));
    }

    [Theory]
    [InlineData("Sales", "[Sales]")]
    [InlineData("My Database", "[My Database]")]
    [InlineData("My]Db", "[My]]Db]")]
    [InlineData("a]]b", "[a]]]]b]")]
    [InlineData("O'Brien; DROP DATABASE master--", "[O'Brien; DROP DATABASE master--]")]
    public void QuoteIdentifierEscapesClosingBrackets(string input, string expected)
    {
        Assert.Equal(expected, ObjectExplorerSession.QuoteIdentifier(input));
    }

    [Fact]
    public void BuildDatabaseScopedSqlSkipsUseWhenAlreadyInTargetDatabase()
    {
        const string query = "SELECT 1;";
        Assert.Equal(query, ObjectExplorerSession.BuildDatabaseScopedSql("Master", "master", query));
    }

    [Fact]
    public void BuildDatabaseScopedSqlPrependsQuotedUseAndRestoresInitialDatabaseWhenSwitching()
    {
        const string query = "SELECT 1;";
        Assert.Equal(
            "USE [Sales]]2026];\nSELECT 1;\nUSE [master];",
            ObjectExplorerSession.BuildDatabaseScopedSql("Sales]2026", "master", query));
    }

    [Fact]
    public void BuildDatabaseScopedSqlOmitsRestoreUseWhenInitialDatabaseIsEmpty()
    {
        const string query = "SELECT 1;";
        Assert.Equal(
            "USE [Sales];\nSELECT 1;",
            ObjectExplorerSession.BuildDatabaseScopedSql("Sales", string.Empty, query));
    }

    [Fact]
    public void OE005_ApplyFilterToSql_AppendsParameterizedNameAndSchemaPredicatesWithEscape()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "50%_Cust"),
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Schema, ObjectExplorerFilterOperator.Equals, "Sales")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.UserTablesSql,
            filter,
            ObjectExplorerFilterColumns.SchemaObject("t"));

        Assert.Contains("AND t.name LIKE N'%' + @filter_name_0 + N'%' ESCAPE N'\\'", sql, StringComparison.Ordinal);
        Assert.Contains("AND s.name = @filter_schema_1", sql, StringComparison.Ordinal);
        Assert.EndsWith(";", sql, StringComparison.Ordinal);
        Assert.Equal(2, parameters.Count);
        Assert.Equal(new ObjectExplorerFilterParameter("@filter_name_0", SqlDbType.NVarChar, @"50\%\_Cust"), parameters[0]);
        Assert.Equal(new ObjectExplorerFilterParameter("@filter_schema_1", SqlDbType.NVarChar, "Sales"), parameters[1]);
    }

    [Fact]
    public void OE005_ApplyFilterToSql_AddsWhereClauseWhenBaseSqlHasNoWhere()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.DoesNotContain, "temp")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.SchemasSql,
            filter,
            new ObjectExplorerFilterColumns("name"));

        Assert.Contains("\nWHERE name NOT LIKE N'%' + @filter_name_0 + N'%' ESCAPE N'\\';", sql, StringComparison.Ordinal);
        Assert.Single(parameters);
        Assert.Equal(new ObjectExplorerFilterParameter("@filter_name_0", SqlDbType.NVarChar, "temp"), parameters[0]);
    }

    [Fact]
    public void OE005_ApplyFilterToSql_OwnerUsesObjectOwnerAndDoesNotEqualKeepsUnownedRows()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterOperator.DoesNotEqual, "dbo")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.UserStoredProceduresSql,
            filter,
            ObjectExplorerFilterColumns.SchemaObject("p"));

        Assert.Contains(
            "AND (USER_NAME(OBJECTPROPERTY(p.object_id, 'OwnerId')) IS NULL OR USER_NAME(OBJECTPROPERTY(p.object_id, 'OwnerId')) <> @filter_owner_0)",
            sql, StringComparison.Ordinal);
        Assert.Equal(new ObjectExplorerFilterParameter("@filter_owner_0", SqlDbType.NVarChar, "dbo"), Assert.Single(parameters));
    }

    [Fact]
    public void OE005_8_ApplyFilterToSql_CreationDateBetweenUsesTypedInclusiveDayRange()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.Between, "2026-03-01", "2026-03-31")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.UserTablesSql,
            filter,
            ObjectExplorerFilterColumns.SchemaObject("t"));

        Assert.Contains(
            "AND t.create_date >= @filter_creationdate_0_from AND t.create_date < @filter_creationdate_0_before;",
            sql, StringComparison.Ordinal);
        Assert.Equal(
            [
                new ObjectExplorerFilterParameter("@filter_creationdate_0_from", SqlDbType.DateTime2, new DateTime(2026, 3, 1)),
                new ObjectExplorerFilterParameter("@filter_creationdate_0_before", SqlDbType.DateTime2, new DateTime(2026, 4, 1))
            ],
            parameters);
    }

    [Fact]
    public void OE005_ApplyFilterToSql_CreationDateNotBetweenNegatesRangeAndSkipsUnsupportedProperties()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.NotBetween, "2026-03-31", "2026-03-01"),
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Schema, ObjectExplorerFilterOperator.Equals, "Sales")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.DatabasesSql,
            filter,
            new ObjectExplorerFilterColumns("name", Owner: "SUSER_SNAME(owner_sid)", CreateDate: "create_date"));

        Assert.Contains(
            "AND NOT (create_date >= @filter_creationdate_0_from AND create_date < @filter_creationdate_0_before);",
            sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Sales", sql, StringComparison.Ordinal);
        Assert.Equal(2, parameters.Count);
        Assert.Equal(new DateTime(2026, 3, 1), parameters[0].Value);
    }

    [Fact]
    public void OE005_ApplyFilterToSql_SkipsInvalidDateCriterion()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.Between, "2026-03-01")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.UserTablesSql,
            filter,
            ObjectExplorerFilterColumns.SchemaObject("t"));

        Assert.Equal(ObjectExplorerSession.UserTablesSql, sql);
        Assert.Empty(parameters);
    }
}
