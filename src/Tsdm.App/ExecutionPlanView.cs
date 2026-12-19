using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Content of the results pane's Execution plan tab (P2-001 §4): one section per statement,
/// headed by its relative batch cost and statement text, then its operators from the root down.
/// Graphical layout with arrows, zoom and pan belongs to P-02; this view lists each operator's
/// name, logical operation, object, cost and row counts so the captured plan can be read now.</summary>
internal sealed class ExecutionPlanView : ScrollViewer
{
    /// <summary>Statement text longer than this is elided in the section header (P2-001 §4).</summary>
    internal const int StatementTextLimit = 200;
    private const double IndentWidth = 16;

    private readonly Localizer _language;
    private ExecutionPlan? _plan;

    public ExecutionPlanView(Localizer language)
    {
        _language = language;
        Name = "ExecutionPlanView";
        Focusable = true;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ExecutionPlanTab"));
    }

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public ExecutionPlan? Plan => _plan;

    public void ShowPlan(ExecutionPlan? plan)
    {
        _plan = plan;
        Refresh();
        Offset = default;
    }

    public void Refresh()
    {
        if (_plan is not { } plan)
        {
            Content = null;
            return;
        }
        var sections = new StackPanel { Name = "ExecutionPlanSections", Spacing = 12, Margin = new Thickness(8) };
        sections.Classes.Add("resultsGrid");
        for (int i = 0; i < plan.Statements.Count; i++)
            sections.Children.Add(Section(i + 1, plan.Statements[i]));
        Content = sections;
    }

    private StackPanel Section(int number, ExecutionPlanStatement statement)
    {
        var section = new StackPanel { Spacing = 2, Classes = { "executionPlanSection" } };
        var heading = _language.Format("ExecutionPlanQueryCost", number, Percent(statement.RelativeCost));
        section.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeight.SemiBold });
        section.Children.Add(new TextBlock
        {
            Text = Elide(statement.Text),
            TextWrapping = TextWrapping.NoWrap,
            Classes = { "executionPlanStatement" }
        });
        if (statement.Root is { } root)
        {
            foreach (var (node, depth) in root.Flatten())
                section.Children.Add(OperatorLine(node, depth));
        }
        AutomationProperties.SetName(section, heading);
        return section;
    }

    private TextBlock OperatorLine(ExecutionPlanOperator node, int depth)
    {
        var parts = new List<string>
        {
            node.ShowsLogicalOperation
                ? _language.Format("ExecutionPlanOperatorWithLogical", node.PhysicalOperation, node.LogicalOperation)
                : node.PhysicalOperation
        };
        if (!string.IsNullOrEmpty(node.ObjectName))
            parts.Add(node.ObjectName);
        parts.Add(_language.Format("ExecutionPlanOperatorCost", Percent(node.CostFraction)));
        parts.Add(_language.Format("ExecutionPlanEstimatedRows", Rows(node.EstimatedRows)));
        if (node.ActualRows is { } actual)
            parts.Add(_language.Format("ExecutionPlanActualRows", actual.ToString("N0", CultureInfo.CurrentCulture)));
        var text = string.Join(_language["ExecutionPlanPartSeparator"], parts);
        var line = new TextBlock
        {
            Text = text,
            Margin = new Thickness(depth * IndentWidth, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Classes = { "executionPlanOperator" },
            Tag = node
        };
        AutomationProperties.SetName(line, text);
        return line;
    }

    internal static string Elide(string text)
    {
        var single = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return single.Length <= StatementTextLimit ? single : string.Concat(single.AsSpan(0, StatementTextLimit), "…");
    }

    private static string Percent(double fraction) =>
        Math.Round(fraction * 100, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.CurrentCulture);

    private static string Rows(double rows) =>
        rows.ToString(rows == Math.Floor(rows) ? "N0" : "N1", CultureInfo.CurrentCulture);
}
