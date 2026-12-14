using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QueryConnectionPropertiesTests
{
    private static string Localize(string key) =>
        Localizer.CoreStrings.GetString(key, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException(key);

    private static readonly QueryConnectionSnapshot Connected = new("srv01", "sa")
    {
        IsOpen = true,
        Spid = 57,
        ServerVersion = "16.0.4135.4",
        IsEncrypted = true,
        TdsProtocolVersion = 0x74000004,
        StartTime = new DateTimeOffset(2026, 11, 19, 14, 2, 11, TimeSpan.Zero),
        FinishTime = new DateTimeOffset(2026, 11, 19, 14, 2, 11, 123, TimeSpan.Zero),
        Elapsed = TimeSpan.FromMilliseconds(123),
        RowsReturned = 4
    };

    [Fact]
    public void SH008_ConnectedQueryShowsThreeCategoriesAndTwentyOneRowsInSpecOrder()
    {
        var rows = QueryConnectionProperties.Build(Connected, Localize, CultureInfo.InvariantCulture);

        Assert.Equal(
        [
            "Aggregate Status", "Aggregate Status", "Aggregate Status", "Aggregate Status", "Aggregate Status",
            "Aggregate Status", "Aggregate Status", "Connection", "Connection Details", "Connection Details",
            "Connection Details", "Connection Details", "Connection Details", "Connection Details",
            "Connection Details", "Connection Details", "Connection Details", "Connection Details",
            "Connection Details", "Connection Details", "Connection Details"
        ], rows.Select(row => row.Category.Label));
        Assert.Equal(
        [
            "Connection failures", "Elapsed time", "Finish time", "Name", "Rows returned", "Start time", "State",
            "Connection name",
            "Connection elapsed time", "Connection encryption", "Connection finish time", "Connection rows returned",
            "Connection start time", "Connection state", "Display name", "Login name", "Server name",
            "Server version", "Session Tracing ID", "SPID", "TDS protocol version"
        ], rows.Select(row => row.Label));
        Assert.All(rows, row =>
        {
            Assert.Equal(PropertyEditorKind.ReadOnly, row.Editor);
            Assert.False(string.IsNullOrWhiteSpace(row.Description));
        });
    }

    [Fact]
    public void SH008_ConnectedQueryShowsServerLoginSpidVersionAndRunValues()
    {
        var values = QueryConnectionProperties.Build(Connected, Localize, CultureInfo.InvariantCulture)
            .ToDictionary(row => row.Id, row => row.Value);

        Assert.Equal("srv01", values["ServerName"]);
        Assert.Equal("sa", values["LoginName"]);
        Assert.Equal("57", values["Spid"]);
        Assert.Equal("16.0.4135.4", values["ServerVersion"]);
        Assert.Equal("srv01 (sa)", values["ConnectionName"]);
        Assert.Equal("srv01", values["Name"]);
        Assert.Equal("srv01", values["DisplayName"]);
        Assert.Equal("Open", values["State"]);
        Assert.Equal("Open", values["ConnectionState"]);
        Assert.Equal("Encrypted", values["ConnectionEncryption"]);
        Assert.Equal("0x74000004", values["TdsProtocolVersion"]);
        Assert.Equal("4", values["RowsReturned"]);
        Assert.Equal("4", values["ConnectionRowsReturned"]);
        Assert.Equal("00:00:00.123", values["ElapsedTime"]);
        Assert.Equal("00:00:00.123", values["ConnectionElapsedTime"]);
        Assert.False(string.IsNullOrEmpty(values["StartTime"]));
        Assert.False(string.IsNullOrEmpty(values["FinishTime"]));
        Assert.Equal(string.Empty, values["ConnectionFailures"]);
        Assert.Equal(string.Empty, values["SessionTracingId"]);
    }

    [Fact]
    public void SH008_BeforeAnyRunTimingValuesAreBlankAndRowsAreZero()
    {
        var values = QueryConnectionProperties.Build(Connected with
        {
            StartTime = null,
            FinishTime = null,
            Elapsed = null,
            RowsReturned = 0,
            IsEncrypted = false
        }, Localize, CultureInfo.InvariantCulture).ToDictionary(row => row.Id, row => row.Value);

        Assert.Equal(string.Empty, values["ElapsedTime"]);
        Assert.Equal(string.Empty, values["StartTime"]);
        Assert.Equal(string.Empty, values["FinishTime"]);
        Assert.Equal("0", values["RowsReturned"]);
        Assert.Equal("Not encrypted", values["ConnectionEncryption"]);
    }

    [Fact]
    public void SH008_DisconnectedQueryShowsClosedStateWithoutSessionValues()
    {
        var values = QueryConnectionProperties.Build(new QueryConnectionSnapshot("srv01", "sa"), Localize,
            CultureInfo.InvariantCulture).ToDictionary(row => row.Id, row => row.Value);

        Assert.Equal("Closed", values["State"]);
        Assert.Equal("Closed", values["ConnectionState"]);
        Assert.Equal(string.Empty, values["Spid"]);
        Assert.Equal(string.Empty, values["ServerVersion"]);
        Assert.Equal(string.Empty, values["ConnectionEncryption"]);
        Assert.Equal(string.Empty, values["TdsProtocolVersion"]);
    }

    [Fact]
    public void SH008_NoConnectionGivesNoRows() =>
        Assert.Empty(QueryConnectionProperties.Build(null, Localize, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(0, "00:00:00.000")]
    [InlineData(1234, "00:00:01.234")]
    [InlineData(3_723_004, "01:02:03.004")]
    public void SH008_ElapsedTimeUsesHoursMinutesSecondsAndMilliseconds(int milliseconds, string expected) =>
        Assert.Equal(expected, QueryConnectionProperties.FormatElapsed(TimeSpan.FromMilliseconds(milliseconds)));
}
