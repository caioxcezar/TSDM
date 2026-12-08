using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerFilterTests
{
    [Fact]
    public void OE005_FolderProperties_ReturnsExpectedRowsPerFolderKind()
    {
        var tableProps = ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Tables);
        Assert.Equal(
            [ObjectExplorerFilterProperty.Name, ObjectExplorerFilterProperty.Schema, ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterProperty.CreationDate],
            tableProps.Select(p => p.Property));
        Assert.Equal(
            [ObjectExplorerFilterOperator.Contains, ObjectExplorerFilterOperator.Contains, ObjectExplorerFilterOperator.Equals, ObjectExplorerFilterOperator.Equals],
            tableProps.Select(p => p.DefaultOperator));

        var dbProps = ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Databases);
        Assert.Equal(
            [ObjectExplorerFilterProperty.Name, ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterProperty.CreationDate],
            dbProps.Select(p => p.Property));
        Assert.Equal(
            [ObjectExplorerFilterProperty.Name, ObjectExplorerFilterProperty.CreationDate],
            ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Logins).Select(p => p.Property));
        Assert.Equal(
            [ObjectExplorerFilterProperty.Name, ObjectExplorerFilterProperty.Schema],
            ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.SystemTables).Select(p => p.Property));

        var tableNodeProps = ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Table);
        Assert.Empty(tableNodeProps);
    }

    [Fact]
    public void OE005_2_MatchesNameContainsCaseInsensitive()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(
                ObjectExplorerFilterProperty.Name,
                ObjectExplorerFilterOperator.Contains,
                "Cust")
        ]);

        Assert.True(filter.Matches("Customer", "dbo"));
        Assert.True(filter.Matches("my_customer_orders", "Sales"));
        Assert.False(filter.Matches("Orders", "Sales"));
    }

    [Fact]
    public void OE005_3_MatchesNameAndSchemaCombinedWithAnd()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(
                ObjectExplorerFilterProperty.Name,
                ObjectExplorerFilterOperator.Contains,
                "Cust"),
            new ObjectExplorerFilterCriterion(
                ObjectExplorerFilterProperty.Schema,
                ObjectExplorerFilterOperator.Contains,
                "Sales")
        ]);

        Assert.True(filter.Matches("Customer", "Sales"));
        Assert.True(filter.Matches("CustomerArchive", "sales_eu"));
        Assert.False(filter.Matches("Customer", "dbo"));
        Assert.False(filter.Matches("Orders", "Sales"));
    }

    [Fact]
    public void OE005_EscapeLikeLiteral_EscapesSqlWildcardsAndBackslash()
    {
        Assert.Equal(@"50\%\_\[\\test", ObjectExplorerFolderFilter.EscapeLikeLiteral(@"50%_[\test"));
        Assert.Equal(@"50\%", ObjectExplorerFolderFilter.EscapeLikeLiteral("50%"));
    }

    [Fact]
    public void OE005_OperatorListsPerPropertyMatchSpec()
    {
        var rows = ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Tables)
            .ToDictionary(p => p.Property);

        Assert.Equal(
            [ObjectExplorerFilterOperator.Equals, ObjectExplorerFilterOperator.Contains, ObjectExplorerFilterOperator.DoesNotContain],
            rows[ObjectExplorerFilterProperty.Name].AllowedOperators);
        Assert.Equal(
            [ObjectExplorerFilterOperator.Equals, ObjectExplorerFilterOperator.DoesNotEqual],
            rows[ObjectExplorerFilterProperty.Owner].AllowedOperators);
        Assert.Equal(
            [
                ObjectExplorerFilterOperator.Equals,
                ObjectExplorerFilterOperator.LessThan,
                ObjectExplorerFilterOperator.LessThanOrEqual,
                ObjectExplorerFilterOperator.GreaterThan,
                ObjectExplorerFilterOperator.GreaterThanOrEqual,
                ObjectExplorerFilterOperator.Between,
                ObjectExplorerFilterOperator.NotBetween
            ],
            rows[ObjectExplorerFilterProperty.CreationDate].AllowedOperators);
        Assert.Equal(ObjectExplorerFilterValueKind.Date, rows[ObjectExplorerFilterProperty.CreationDate].ValueKind);
        Assert.Equal(
            ["Equals", "Less than", "Less than or equal", "Greater than", "Greater than or equal", "Between", "Not between"],
            rows[ObjectExplorerFilterProperty.CreationDate].AllowedOperators.Select(ObjectExplorerFolderFilter.GetDefaultOperatorLabel));
        Assert.Equal("FilterOperatorDoesNotEqual", ObjectExplorerFolderFilter.GetOperatorLabelKey(ObjectExplorerFilterOperator.DoesNotEqual));
    }

    [Fact]
    public void OE005_7_LiteralPercentMatchesOnlyNamesContainingIt()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "50%")
        ]);

        Assert.True(filter.Matches("Discount50%Off"));
        Assert.False(filter.Matches("Discount500"));
        Assert.False(filter.Matches("Discount50"));
    }

    [Fact]
    public void OE005_OwnerEqualsAndDoesNotEqual()
    {
        var equals = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterOperator.Equals, "DBO")
        ]);
        var notEquals = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterOperator.DoesNotEqual, "dbo")
        ]);

        Assert.True(equals.Matches("Customer", "dbo", owner: "dbo"));
        Assert.False(equals.Matches("Customer", "dbo", owner: "app"));
        Assert.True(notEquals.Matches("Customer", "dbo", owner: "app"));
        Assert.True(notEquals.Matches("Customer", "dbo", owner: null));
        Assert.False(notEquals.Matches("Customer", "dbo", owner: "dbo"));
    }

    [Theory]
    [InlineData(ObjectExplorerFilterOperator.Equals, "2026-03-15", null, "2026-03-15T00:00:00", "2026-03-16T00:00:00", false)]
    [InlineData(ObjectExplorerFilterOperator.LessThan, "2026-03-15", null, null, "2026-03-15T00:00:00", false)]
    [InlineData(ObjectExplorerFilterOperator.LessThanOrEqual, "2026-03-15", null, null, "2026-03-16T00:00:00", false)]
    [InlineData(ObjectExplorerFilterOperator.GreaterThan, "2026-03-15", null, "2026-03-16T00:00:00", null, false)]
    [InlineData(ObjectExplorerFilterOperator.GreaterThanOrEqual, "2026-03-15", null, "2026-03-15T00:00:00", null, false)]
    [InlineData(ObjectExplorerFilterOperator.Between, "2026-03-01", "2026-03-31", "2026-03-01T00:00:00", "2026-04-01T00:00:00", false)]
    [InlineData(ObjectExplorerFilterOperator.Between, "2026-03-31", "2026-03-01", "2026-03-01T00:00:00", "2026-04-01T00:00:00", false)]
    [InlineData(ObjectExplorerFilterOperator.NotBetween, "2026-03-01", "2026-03-31", "2026-03-01T00:00:00", "2026-04-01T00:00:00", true)]
    public void OE005_DateOperatorsMapToWholeDayRanges(
        ObjectExplorerFilterOperator op, string value, string? secondValue, string? from, string? before, bool negate)
    {
        var criterion = new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, op, value, secondValue);

        Assert.True(ObjectExplorerFolderFilter.TryGetDateRange(criterion, out var range));
        Assert.Equal(from is null ? null : DateTime.Parse(from, System.Globalization.CultureInfo.InvariantCulture), range.From);
        Assert.Equal(before is null ? null : DateTime.Parse(before, System.Globalization.CultureInfo.InvariantCulture), range.Before);
        Assert.Equal(negate, range.Negate);
    }

    [Fact]
    public void OE005_8_CreationDateBetweenMatchesOnlyObjectsCreatedInRange()
    {
        var between = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.Between, "2026-03-01", "2026-03-31")
        ]);
        var notBetween = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.NotBetween, "2026-03-01", "2026-03-31")
        ]);

        Assert.False(between.Matches("a", createDate: new DateTime(2026, 2, 28, 23, 59, 59)));
        Assert.True(between.Matches("b", createDate: new DateTime(2026, 3, 1)));
        Assert.True(between.Matches("c", createDate: new DateTime(2026, 3, 31, 23, 59, 59)));
        Assert.False(between.Matches("d", createDate: new DateTime(2026, 4, 1)));
        Assert.False(between.Matches("e"));
        Assert.True(notBetween.Matches("a", createDate: new DateTime(2026, 2, 28)));
        Assert.False(notBetween.Matches("b", createDate: new DateTime(2026, 3, 15)));
    }

    [Theory]
    [InlineData("2026-13-01", null, ObjectExplorerFilterOperator.Equals)]
    [InlineData("not a date", null, ObjectExplorerFilterOperator.GreaterThan)]
    [InlineData("2026-03-01", null, ObjectExplorerFilterOperator.Between)]
    [InlineData("", "2026-03-01", ObjectExplorerFilterOperator.NotBetween)]
    public void OE005_11_InvalidOrIncompleteDatesAreInvalid(string value, string? secondValue, ObjectExplorerFilterOperator op)
    {
        var criterion = new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, op, value, secondValue);

        Assert.True(criterion.IsActive);
        Assert.False(ObjectExplorerFolderFilter.IsValid(criterion));
    }

    [Fact]
    public void OE005_DateValuesRoundTripInInvariantFormat()
    {
        Assert.True(ObjectExplorerFolderFilter.TryParseDate(" 2026-03-05 ", out var date));
        Assert.Equal(new DateOnly(2026, 3, 5), date);
        Assert.Equal("2026-03-05", ObjectExplorerFolderFilter.FormatDate(date));
        Assert.True(ObjectExplorerFolderFilter.IsValid(
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "x")));
    }

    [Fact]
    public async Task OE005_2_4_ApplyAndClearFilter_UpdatesLabelIconAndReloads()
    {
        var model = new ObjectExplorerModel();
        var loadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new FilterFakeConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            () => loadGate.Task);

        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);

        model.SelectedNode = tables;
        Assert.True(model.CanFilter);
        Assert.False(model.CanRemoveFilter);
        Assert.Equal("Tables", tables.Text);
        Assert.Equal("folder", tables.IconKey);
        Assert.Equal(["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.AuditLog", "dbo.Customer", "Sales.CustomerOrder", "Sales.Invoice"],
            tables.Children.Select(c => c.Text));

        // Pause the filtered load to verify "Tables (filtered) (expanding...)" while loading.
        connection.HoldNextLoad = true;
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust")
        ]);

        var applyTask = model.ApplyFilterAsync(tables, filter);
        Assert.True(tables.IsFiltered);
        Assert.True(tables.IsLoading);
        Assert.Equal("Tables (filtered) (expanding...)", tables.Text);
        Assert.Equal("folder.filtered", tables.IconKey);
        Assert.True(model.CanRemoveFilter);
        Assert.True(model.IsSelectedNodeFiltered);

        loadGate.SetResult();
        await applyTask;

        Assert.False(tables.IsLoading);
        Assert.Equal("Tables (filtered)", tables.Text);
        Assert.Equal(["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.Customer", "Sales.CustomerOrder"],
            tables.Children.Select(c => c.Text));

        // Remove filter restores full list and label/icon.
        connection.HoldNextLoad = false;
        await model.ClearFilterAsync(tables);

        Assert.False(tables.IsFiltered);
        Assert.Null(tables.Filter);
        Assert.False(model.CanRemoveFilter);
        Assert.Equal("Tables", tables.Text);
        Assert.Equal("folder", tables.IconKey);
        Assert.Equal(["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.AuditLog", "dbo.Customer", "Sales.CustomerOrder", "Sales.Invoice"],
            tables.Children.Select(c => c.Text));
    }

    [Fact]
    public async Task OE005_ApplyEmptyFilter_BehavesLikeRemoveFilter()
    {
        var model = new ObjectExplorerModel();
        var connection = new FilterFakeConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);

        await model.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust")
        ]));
        Assert.True(tables.IsFiltered);

        await model.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Empty);
        Assert.False(tables.IsFiltered);
        Assert.Null(tables.Filter);
        Assert.Equal("Tables", tables.Text);
    }

    [Fact]
    public async Task OE005_10_DisconnectAndReconnect_DoesNotPreserveFilter()
    {
        var model = new ObjectExplorerModel();
        var connection = new FilterFakeConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);

        await model.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust")
        ]));
        Assert.True(tables.IsFiltered);

        model.SelectedNode = root;
        model.DisconnectSelected();

        var (reconnectedRoot, _) = model.ConnectServer(new FilterFakeConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
        var reconnectedDbs = reconnectedRoot.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(reconnectedDbs);
        var reconnectedSales = reconnectedDbs.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(reconnectedSales);
        var reconnectedTables = reconnectedSales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);

        Assert.False(reconnectedTables.IsFiltered);
        Assert.Null(reconnectedTables.Filter);
        Assert.Equal("Tables", reconnectedTables.Text);
    }

    private sealed class FilterFakeConnection(ServerFacts facts, Func<Task>? gate = null) : IObjectExplorerConnection
    {
        private static readonly TableCatalogEntry[] AllTables =
        [
            new("dbo", "Customer", 1, false),
            new("Sales", "CustomerOrder", 2, false),
            new("Sales", "Invoice", 3, false),
            new("dbo", "AuditLog", 4, false)
        ];

        public bool HoldNextLoad { get; set; }
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public async Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (HoldNextLoad && gate != null)
                await gate().ConfigureAwait(false);

            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    foreach (var d in ObjectExplorerDatabases.CreateDatabasesFolderChildren([new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")]))
                        onChild(d);
                    break;
                case ObjectExplorerFolderKind.Database:
                    foreach (var d in ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName!))
                        onChild(d);
                    break;
                case ObjectExplorerFolderKind.Tables:
                    var filtered = node.Filter is { HasActiveCriteria: true } filter
                        ? AllTables.Where(t => filter.Matches(t.Name, t.SchemaName))
                        : AllTables;
                    foreach (var d in ObjectExplorerTablesAndViews.CreateTablesFolderChildren(node.DatabaseName!, filtered))
                        onChild(d);
                    break;
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
