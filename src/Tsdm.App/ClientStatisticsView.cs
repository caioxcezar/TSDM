using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class ClientStatisticsView : ScrollViewer
{
    private sealed record Metric(string Label, Func<ClientStatistics, long> Read);
    private sealed record Section(string Label, Metric[] Metrics, bool IsTimed = false);

    // QE-006 §7 (OQ-044). Keep the order, labels and counter mapping together.
    private static readonly Section[] Sections =
    [
        new("StatisticsQueryProfile",
        [
            new("StatisticsIduStatements", stats => stats.IduStatements),
            new("StatisticsIduRows", stats => stats.IduRows),
            new("StatisticsSelectStatements", stats => stats.SelectStatements),
            new("StatisticsSelectRows", stats => stats.SelectRows),
            new("StatisticsTransactions", stats => stats.Transactions)
        ]),
        new("StatisticsNetwork",
        [
            new("StatisticsRoundTrips", stats => stats.RoundTrips),
            new("StatisticsPacketsSent", stats => stats.PacketsSent),
            new("StatisticsPacketsReceived", stats => stats.PacketsReceived),
            new("StatisticsBytesSent", stats => stats.BytesSent),
            new("StatisticsBytesReceived", stats => stats.BytesReceived)
        ]),
        new("StatisticsTime",
        [
            new("StatisticsClientTime", stats => stats.ClientMilliseconds),
            new("StatisticsExecutionTime", stats => stats.ExecutionMilliseconds),
            new("StatisticsServerWait", stats => stats.ServerWaitMilliseconds)
        ], IsTimed: true)
    ];

    private readonly Localizer _language;
    private IReadOnlyList<ClientStatisticsTrial> _trials = [];

    public ClientStatisticsView(Localizer language)
    {
        _language = language;
        Focusable = true;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ClientStatisticsTab"));
    }

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public void ShowTrials(IReadOnlyList<ClientStatisticsTrial> trials)
    {
        _trials = trials;
        Refresh();
        Offset = default;
    }

    public void Refresh()
    {
        if (_trials.Count == 0)
        {
            Content = null;
            return;
        }

        var table = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        table.Classes.Add("resultsGrid");
        table.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { MinWidth = 300 });
        var headers = _trials.Select(trial => _language.Format("StatisticsTrial", trial.Number))
            .Append(_language["StatisticsAverage"]).ToArray();
        table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        AddCell(0, 0, string.Empty, header: true);
        for (int i = 0; i < headers.Length; i++)
        {
            table.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { MinWidth = 96 });
            AddCell(0, i + 1, headers[i], header: true);
        }

        foreach (var section in Sections)
        {
            // Size row definitions in a single pass so the table can scroll at its natural height.
            var sectionRow = AddRow();
            Grid.SetColumnSpan(AddCell(sectionRow, 0, _language[section.Label], header: true),
                table.ColumnDefinitions.Count);
            foreach (var metric in section.Metrics)
            {
                var row = AddRow();
                var label = _language[metric.Label];
                AddCell(row, 0, label);
                var values = _trials.Select(trial => metric.Read(trial.Statistics)).ToArray();
                for (int i = 0; i < values.Length; i++)
                {
                    var value = Format(values[i], section.IsTimed);
                    var trend = i + 1 < values.Length ? values[i].CompareTo(values[i + 1]) : 0;
                    var displayed = trend switch
                    {
                        > 0 => _language.Format("StatisticsIncrease", value),
                        < 0 => _language.Format("StatisticsDecrease", value),
                        _ => value
                    };
                    var spoken = trend switch
                    {
                        > 0 => _language.Format("StatisticsIncreaseAccessible", value),
                        < 0 => _language.Format("StatisticsDecreaseAccessible", value),
                        _ => value
                    };
                    AddValue(row, i, label, displayed, spoken);
                }

                var average = Format(values.Average(value => (decimal)value), section.IsTimed);
                AddValue(row, values.Length, label, average, average);
            }
        }

        Content = table;

        int AddRow()
        {
            var row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            return row;
        }

        Border AddCell(int row, int column, string value, bool header = false, string? accessibleName = null)
        {
            var text = new TextBlock
            {
                Text = value,
                TextAlignment = column == 0 ? TextAlignment.Left : TextAlignment.Right,
                FontWeight = header ? FontWeight.SemiBold : FontWeight.Normal
            };
            if (accessibleName != null)
                AutomationProperties.SetName(text, accessibleName);
            var cell = new Border { Child = text, Classes = { "clientStatisticsCell" } };
            if (header)
                cell.Classes.Add("clientStatisticsHeader");
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            table.Children.Add(cell);
            return cell;
        }

        void AddValue(int row, int valueIndex, string metric, string displayed, string spoken) =>
            AddCell(row, valueIndex + 1, displayed, accessibleName:
                _language.Format("StatisticsCellAccessible", metric, headers[valueIndex], spoken));
    }

    private string Format(decimal value, bool milliseconds)
    {
        var number = value.ToString("#,0.##", CultureInfo.CurrentCulture);
        return milliseconds ? _language.Format("StatisticsMilliseconds", number) : number;
    }
}
