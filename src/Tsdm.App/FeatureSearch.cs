using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record FeatureSearchEntry(string Name, string Path, Action Run);

internal sealed class FeatureSearch : Button
{
    private readonly TextBox _query;
    private readonly ListBox _results;
    private readonly TextBlock _empty;
    private readonly Flyout _flyout;
    private FeatureSearchEntry[] _matches = [];
    private FeatureSearchEntry[] _entries = [];

    protected override Type StyleKeyOverride => typeof(Button);

    internal FeatureSearch(Localizer language, Func<IEnumerable<FeatureSearchEntry>> entries)
    {
        Name = "FeatureSearch";
        Bind(ContentProperty, LocExtension.Bind(language, "FeatureSearchButton"));
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FeatureSearchLabel"));
        _query = new TextBox { Name = "FeatureSearchQuery" };
        _query.Bind(TextBox.PlaceholderTextProperty, LocExtension.Bind(language, "FeatureSearchLabel"));
        _query.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FeatureSearchLabel"));
        _results = new ListBox { Name = "FeatureSearchResults", MaxHeight = 300 };
        _results.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FeatureSearchResults"));
        _empty = new TextBlock { Margin = new Thickness(8, 4) };
        _empty.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "FeatureSearchEmpty"));
        var panel = new StackPanel { Width = 370, Spacing = 6, Children = { _query, _results, _empty } };
        panel.Classes.Add("featureSearchPopup");
        panel.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        _results.Tapped += (_, e) =>
        {
            if (e.Source is Control source && source.FindAncestorOfType<ListBoxItem>(includeSelf: true) != null)
                RunSelection();
        };
        _query.TextChanged += (_, _) => Search();
        _flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _flyout.Opening += (_, _) =>
        {
            _entries = entries().ToArray();
            _query.Text = string.Empty;
            Search();
        };
        _flyout.Opened += (_, _) => Dispatcher.UIThread.Post(() => _query.Focus(), DispatcherPriority.Loaded);
        Flyout = _flyout;
    }

    internal static bool IsSearchControl(Control control) =>
        control.GetSelfAndVisualAncestors().OfType<StackPanel>().Any(panel => panel.Classes.Contains("featureSearchPopup"));

    private void Search()
    {
        var terms = (_query.Text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var phrase = string.Join(' ', terms);
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        _matches = terms.Length == 0 ? [] : _entries
            .Where(entry => terms.All(term => compare.IndexOf(entry.Name, term, options) >= 0 ||
                                              compare.IndexOf(entry.Path, term, options) >= 0))
            .OrderByDescending(entry => compare.IsPrefix(entry.Name, phrase, options))
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        _results.ItemsSource = _matches.Select(entry => string.IsNullOrEmpty(entry.Path)
            ? entry.Name : $"{entry.Name}  ·  {entry.Path}").ToArray();
        _results.IsVisible = _matches.Length > 0;
        _results.SelectedIndex = _matches.Length > 0 ? 0 : -1;
        _empty.IsVisible = terms.Length > 0 && _matches.Length == 0;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up:
            case Key.Down:
                if (_matches.Length > 0)
                {
                    _results.SelectedIndex = Math.Clamp(_results.SelectedIndex + (e.Key == Key.Down ? 1 : -1),
                        0, _matches.Length - 1);
                    _results.ScrollIntoView(_results.SelectedIndex);
                }
                break;
            case Key.Enter:
                RunSelection();
                break;
            case Key.Escape:
                _flyout.Hide();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void RunSelection()
    {
        var index = _results.SelectedIndex;
        if (index < 0 || index >= _matches.Length)
            return;
        var entry = _matches[index];
        _flyout.Hide();
        entry.Run();
    }
}
