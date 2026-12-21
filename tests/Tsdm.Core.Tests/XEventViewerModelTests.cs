using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class XEventViewerModelTests
{
    private static readonly DateTime BaseTime = new(2026, 11, 15, 14, 0, 0, DateTimeKind.Local);

    private static XEventRecord MakeEvent(
        long seq,
        string name,
        DateTime timestamp,
        params (string Key, string Value)[] fields) =>
        new(seq, name, timestamp, [.. fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))]);

    [Fact]
    public void P2014_5_FilterOnDatabaseNameEqualsSales_HidesEventsFromOtherDatabases()
    {
        var events = new[]
        {
            MakeEvent(1, "sql_batch_completed", BaseTime, ("database_name", "Sales"), ("batch_text", "SELECT 1"), ("duration", "100")),
            MakeEvent(2, "sql_batch_completed", BaseTime.AddSeconds(1), ("database_name", "master"), ("batch_text", "SELECT 2"), ("duration", "50")),
            MakeEvent(3, "rpc_completed", BaseTime.AddSeconds(2), ("database_name", "sales"), ("statement", "EXEC p"), ("duration", "200"))
        };
        var filter = new XEventFilter(XEventTimeRange.None,
            [new XEventFilterClause("database_name", XEventFilterOperator.Equals, "Sales")]);
        var layout = XEventColumnLayout.DefaultFor(XEventProfiler.Sessions[0]);

        var projection = XEventViewProjection.Build(events, filter, layout, XEventGrouping.None, XEventSortSpec.None, BaseTime.AddMinutes(1));

        Assert.Equal(2, projection.RowCount);
        Assert.Equal(2, projection.FilteredEventCount);
        Assert.Equal(1, projection.GetEvent(0)!.Sequence);
        Assert.Equal(3, projection.GetEvent(1)!.Sequence);
    }

    [Fact]
    public void P2014_5_FilterOperators_AllEightOperatorsWorkWithStringsNumbersAndNulls()
    {
        var sales = MakeEvent(1, "sql_batch_completed", BaseTime,
            ("database_name", "Sales"), ("batch_text", "SELECT * FROM dbo.Orders"), ("duration", "1500"));
        var emptyDb = MakeEvent(2, "login", BaseTime, ("duration", "50"));

        Assert.True(Match(sales, "database_name", XEventFilterOperator.Equals, "Sales"));
        Assert.True(Match(sales, "database_name", XEventFilterOperator.NotEquals, "master"));
        Assert.True(Match(sales, "duration", XEventFilterOperator.GreaterThan, "200"));
        Assert.False(Match(sales, "duration", XEventFilterOperator.LessThan, "200"));
        Assert.True(Match(emptyDb, "duration", XEventFilterOperator.LessThan, "200"));
        Assert.True(Match(sales, "batch_text", XEventFilterOperator.Contains, "dbo.orders"));
        Assert.True(Match(sales, "batch_text", XEventFilterOperator.DoesNotContain, "DELETE"));
        Assert.False(Match(sales, "batch_text", XEventFilterOperator.DoesNotContain, "SELECT"));
        Assert.True(Match(emptyDb, "database_name", XEventFilterOperator.IsNull, ""));
        Assert.False(Match(sales, "database_name", XEventFilterOperator.IsNull, ""));
        Assert.True(Match(sales, "database_name", XEventFilterOperator.IsNotNull, ""));
        Assert.False(Match(emptyDb, "database_name", XEventFilterOperator.IsNotNull, ""));
        Assert.False(Match(emptyDb, "database_name", XEventFilterOperator.LessThan, "Z"));

        static bool Match(XEventRecord record, string field, XEventFilterOperator op, string value) =>
            new XEventFilter(XEventTimeRange.None, [new XEventFilterClause(field, op, value)])
                .Matches(record, BaseTime);
    }

    [Fact]
    public void P2014_5_FilterAndOrPrecedence_AndBindsTighterThanOr()
    {
        var filter = new XEventFilter(XEventTimeRange.None,
        [
            new XEventFilterClause("database_name", XEventFilterOperator.Equals, "Sales"),
            new XEventFilterClause("duration", XEventFilterOperator.GreaterThan, "500", XEventFilterCombinator.And),
            new XEventFilterClause("name", XEventFilterOperator.Equals, "attention", XEventFilterCombinator.Or)
        ]);

        var slowSales = MakeEvent(1, "sql_batch_completed", BaseTime, ("database_name", "Sales"), ("duration", "900"));
        var fastSales = MakeEvent(2, "sql_batch_completed", BaseTime, ("database_name", "Sales"), ("duration", "100"));
        var attention = MakeEvent(3, "attention", BaseTime, ("database_name", "master"), ("duration", "10"));

        Assert.True(filter.Matches(slowSales, BaseTime));
        Assert.False(filter.Matches(fastSales, BaseTime));
        Assert.True(filter.Matches(attention, BaseTime));
    }

    [Fact]
    public void P2014_5_TimeRangeFilter_LastMinutesLastHoursAndBetweenCombineWithFieldFilterUsingAnd()
    {
        var now = BaseTime.AddHours(2);
        var recentSales = MakeEvent(1, "sql_batch_completed", now.AddMinutes(-3), ("database_name", "Sales"));
        var oldSales = MakeEvent(2, "sql_batch_completed", now.AddMinutes(-30), ("database_name", "Sales"));
        var recentMaster = MakeEvent(3, "sql_batch_completed", now.AddMinutes(-2), ("database_name", "master"));

        var last5MinSales = new XEventFilter(
            new XEventTimeRange(XEventTimeRangeMode.LastMinutes, LastAmount: 5),
            [new XEventFilterClause("database_name", XEventFilterOperator.Equals, "Sales")]);
        Assert.True(last5MinSales.Matches(recentSales, now));
        Assert.False(last5MinSales.Matches(oldSales, now));
        Assert.False(last5MinSales.Matches(recentMaster, now));

        var lastHour = new XEventFilter(new XEventTimeRange(XEventTimeRangeMode.LastHours, LastAmount: 1), []);
        Assert.True(lastHour.Matches(oldSales, now));
        Assert.False(lastHour.Matches(MakeEvent(4, "login", now.AddHours(-2)), now));

        var between = new XEventFilter(
            new XEventTimeRange(XEventTimeRangeMode.Between, From: now.AddMinutes(-40), To: now.AddMinutes(-10)),
            []);
        Assert.True(between.Matches(oldSales, now));
        Assert.False(between.Matches(recentSales, now));
    }

    [Fact]
    public void P2014_6_ColumnLayout_AddRemoveAndMergedColumnEvaluateDisplayValues()
    {
        var def = XEventProfiler.Sessions[0];
        var merged = new XEventMergedColumn("command_text", ["batch_text", "statement"]);
        var layout = XEventColumnLayout.DefaultFor(def)
            .WithColumnAdded("database_name")
            .WithColumnRemoved("cpu_time");
        layout = layout with
        {
            SelectedColumns = [.. layout.SelectedColumns, merged.Name],
            MergedColumns = [merged]
        };

        var batch = MakeEvent(1, "sql_batch_completed", BaseTime, ("batch_text", "SELECT 1"), ("database_name", "Sales"));
        var rpc = MakeEvent(2, "rpc_completed", BaseTime, ("statement", "EXEC sp_who"), ("database_name", "master"));
        var both = MakeEvent(3, "sql_batch_completed", BaseTime, ("batch_text", "A"), ("statement", "B"));

        Assert.Contains("database_name", layout.SelectedColumns);
        Assert.DoesNotContain("cpu_time", layout.SelectedColumns);
        Assert.Equal("SELECT 1", layout.GetDisplayValue(batch, "command_text"));
        Assert.Equal("EXEC sp_who", layout.GetDisplayValue(rpc, "command_text"));
        Assert.Equal("A | B", layout.GetDisplayValue(both, "command_text"));
    }

    [Fact]
    public void P2014_6_ColumnLayout_DiscoversDynamicEventFieldsInAvailableColumns()
    {
        var def = XEventProfiler.Sessions[0];
        var layout = XEventColumnLayout.DefaultFor(def);
        var events = new[] { MakeEvent(1, "sql_batch_completed", BaseTime, ("custom_tag", "v1")) };

        var available = layout.GetAvailableColumns(def, events);

        Assert.Contains("database_name", available);
        Assert.Contains("custom_tag", available);
        Assert.DoesNotContain("batch_text", available);
    }

    [Fact]
    public void P2014_GroupingAndAggregations_GroupsByColumnsAndComputesCountSumAvgMinMax()
    {
        var events = new[]
        {
            MakeEvent(1, "sql_batch_completed", BaseTime, ("database_name", "Sales"), ("duration", "100")),
            MakeEvent(2, "sql_batch_completed", BaseTime.AddSeconds(1), ("database_name", "Sales"), ("duration", "300")),
            MakeEvent(3, "sql_batch_completed", BaseTime.AddSeconds(2), ("database_name", "master"), ("duration", "50"))
        };
        var layout = XEventColumnLayout.DefaultFor(XEventProfiler.Sessions[0]);
        var grouping = new XEventGrouping(
            ["database_name"],
            [
                new XEventAggregation(XEventAggregateFunction.Sum, "duration"),
                new XEventAggregation(XEventAggregateFunction.Average, "duration"),
                new XEventAggregation(XEventAggregateFunction.Min, "duration"),
                new XEventAggregation(XEventAggregateFunction.Max, "duration")
            ]);

        var projection = XEventViewProjection.Build(events, XEventFilter.Empty, layout, grouping, XEventSortSpec.None, BaseTime);

        Assert.True(projection.IsGrouped);
        Assert.Equal(["database_name", "Count", "SUM(duration)", "AVG(duration)", "MIN(duration)", "MAX(duration)"], projection.Columns);
        Assert.Equal(2, projection.RowCount);
        Assert.Equal(["Sales", "2", "400", "200", "100", "300"], projection.GetRowValues(0));
        Assert.Equal(["master", "1", "50", "50", "50", "50"], projection.GetRowValues(1));
        Assert.Null(projection.GetEvent(0));
        Assert.Equal("400", projection.GetDetailFields(0).Single(kv => kv.Key == "SUM(duration)").Value);
    }

    [Fact]
    public void P2014_Sorting_SortsNumericAndStringValuesInUngroupedAndGroupedModes()
    {
        var events = new[]
        {
            MakeEvent(1, "sql_batch_completed", BaseTime, ("database_name", "Sales"), ("duration", "50")),
            MakeEvent(2, "sql_batch_completed", BaseTime.AddSeconds(1), ("database_name", "master"), ("duration", "1200")),
            MakeEvent(3, "sql_batch_completed", BaseTime.AddSeconds(2), ("database_name", "Analytics"), ("duration", "300"))
        };
        var layout = XEventColumnLayout.DefaultFor(XEventProfiler.Sessions[0]);

        var desc = XEventViewProjection.Build(events, XEventFilter.Empty, layout, XEventGrouping.None,
            new XEventSortSpec("duration", Descending: true), BaseTime);
        Assert.Equal([2L, 3L, 1L], Enumerable.Range(0, desc.RowCount).Select(i => desc.GetEvent(i)!.Sequence));

        var groupedAsc = XEventViewProjection.Build(events, XEventFilter.Empty, layout,
            new XEventGrouping(["database_name"], []),
            new XEventSortSpec("database_name", Descending: false), BaseTime);
        Assert.Equal(["Analytics", "master", "Sales"],
            Enumerable.Range(0, groupedAsc.RowCount).Select(i => groupedAsc.GetRowValues(i)[0]));
    }

    [Fact]
    public void P2014_FindNext_WrapsAndRespectsOptionalColumnScope()
    {
        var events = new[]
        {
            MakeEvent(1, "sql_batch_completed", BaseTime, ("batch_text", "SELECT alpha")),
            MakeEvent(2, "rpc_completed", BaseTime.AddSeconds(1), ("batch_text", "SELECT beta")),
            MakeEvent(3, "sql_batch_completed", BaseTime.AddSeconds(2), ("batch_text", "SELECT alpha 2"))
        };
        var layout = XEventColumnLayout.DefaultFor(XEventProfiler.Sessions[0]);
        var projection = XEventViewProjection.Build(events, XEventFilter.Empty, layout, XEventGrouping.None, XEventSortSpec.None, BaseTime);

        Assert.Equal(0, projection.FindNext("alpha", startRow: 0, column: "batch_text"));
        Assert.Equal(2, projection.FindNext("alpha", startRow: 1, column: "batch_text"));
        Assert.Equal(0, projection.FindNext("alpha", startRow: 3, column: "batch_text"));
        Assert.Equal(2, projection.FindNext("alpha", startRow: 2, backwards: true, column: "batch_text"));
        Assert.Equal(-1, projection.FindNext("alpha", startRow: 0, column: "name"));
    }

    [Fact]
    public void P2014_ExportCsv_EscapesQuotesSeparatorsAndLineBreaks()
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        XEventViewerExport.WriteCsv(
            writer,
            ["name", "batch_text"],
            [
                ["sql_batch_completed", "SELECT 'a,b', \"c\"\nFROM dbo.T"],
                ["rpc_completed", "EXEC sp_who"]
            ],
            separator: ',');

        Assert.Equal(
            "name,batch_text\n" +
            "sql_batch_completed,\"SELECT 'a,b', \"\"c\"\"\nFROM dbo.T\"\n" +
            "rpc_completed,EXEC sp_who\n",
            writer.ToString());
    }
}
