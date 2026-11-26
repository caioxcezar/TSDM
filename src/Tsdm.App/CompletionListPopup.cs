using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-004 §4 completion list popup: OE-003 icon per kind + item name, max 9 rows visible,
/// 250–500 px wide, positioned below the caret (or above when there is no room).</summary>
internal sealed class CompletionListPopup
{
    internal const double RowHeight = 22;

    private readonly Border _container;
    private readonly ListBox _list;
    private SqlCompletionPolicy _policy;
    private IReadOnlyList<SqlCompletionItem> _items = [];

    public CompletionListPopup(Localizer language, Control placementTarget, SqlCompletionPolicy? policy = null)
    {
        _policy = policy ?? SqlCompletionPolicy.Default;

        _list = new ListBox
        {
            Name = "CompletionList",
            Focusable = false,
            SelectionMode = SelectionMode.Single,
            MaxHeight = _policy.MaxVisibleRows * RowHeight + 4,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 2),
            ItemTemplate = new FuncDataTemplate<SqlCompletionItem>((item, _) => BuildItemRow(item))
        };
        _list.Bind(TemplatedControl.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        _list.Classes.Add("completionList");
        _list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "CompletionListName"));
        _list.Styles.Add(BuildListBoxItemStyle());
        _list.DoubleTapped += OnListDoubleTapped;

        _container = new Border
        {
            Name = "CompletionListBorder",
            MinWidth = _policy.MinPopupWidth,
            MaxWidth = _policy.MaxPopupWidth,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Child = _list
        };
        _container.Bind(Border.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        _container.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        Popup = new Popup
        {
            Name = "CompletionListPopup",
            PlacementTarget = placementTarget,
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            IsLightDismissEnabled = false,
            ShouldUseOverlayLayer = true,
            Child = _container
        };
    }

    public Popup Popup { get; }
    public ListBox ListBox => _list;
    public bool IsOpen => Popup.IsOpen;
    public IReadOnlyList<SqlCompletionItem> Items => _items;
    public SqlCompletionItem? SelectedItem => _list.SelectedItem as SqlCompletionItem;
    public int SelectedIndex => _list.SelectedIndex;
    public double ContainerOpacity => _container.Opacity;

    public event EventHandler<SqlCompletionItem>? ItemCommitted;

    public void UpdatePolicy(SqlCompletionPolicy policy)
    {
        _policy = policy;
        _list.MaxHeight = _policy.MaxVisibleRows * RowHeight + 4;
        _container.MinWidth = _policy.MinPopupWidth;
        _container.MaxWidth = _policy.MaxPopupWidth;
    }

    public void Show(SqlCompletionResult result, Rect caretRect)
    {
        if (!result.HasItems)
        {
            Hide();
            return;
        }

        _items = result.Items;
        _list.ItemsSource = _items;
        var selectedIndex = result.BestMatchIndex >= 0 && result.BestMatchIndex < _items.Count
            ? result.BestMatchIndex
            : 0;
        _list.SelectedIndex = selectedIndex;
        _list.ScrollIntoView(_items[selectedIndex]);
        _container.Opacity = 1.0;

        Popup.PlacementRect = caretRect;
        if (!Popup.IsOpen)
            Popup.IsOpen = true;
    }

    public void Hide()
    {
        _container.Opacity = 1.0;
        if (Popup.IsOpen)
            Popup.IsOpen = false;
        _items = [];
        _list.ItemsSource = null;
    }

    public void MoveSelection(int delta)
    {
        if (!IsOpen || _items.Count == 0)
            return;

        var current = _list.SelectedIndex;
        var next = current < 0
            ? (delta >= 0 ? 0 : _items.Count - 1)
            : Math.Clamp(current + delta, 0, _items.Count - 1);

        _list.SelectedIndex = next;
        _list.ScrollIntoView(_items[next]);
    }

    public void PageUp() => MoveSelection(-Math.Max(1, _policy.MaxVisibleRows - 1));

    public void PageDown() => MoveSelection(Math.Max(1, _policy.MaxVisibleRows - 1));

    public void SetTranslucent(bool translucent)
    {
        if (!IsOpen)
            return;
        _container.Opacity = translucent ? _policy.CtrlHeldOpacity : 1.0;
    }

    private void OnListDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (SelectedItem is { } item)
        {
            ItemCommitted?.Invoke(this, item);
            e.Handled = true;
        }
    }

    private static Control BuildItemRow(SqlCompletionItem? item)
    {
        if (item == null)
            return new TextBlock();

        var icon = new Image
        {
            Source = ObjectExplorerIconAssets.ImageForKey(item.IconKey),
            Width = 16,
            Height = 16,
            VerticalAlignment = VerticalAlignment.Center
        };
        var label = new TextBlock
        {
            Text = item.Label,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { icon, label }
        };
        AutomationProperties.SetName(panel, item.Label);
        return panel;
    }

    private static Style BuildListBoxItemStyle()
    {
        var style = new Style(x => x.OfType<ListBoxItem>());
        style.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(6, 2)));
        style.Setters.Add(new Setter(Layoutable.MinHeightProperty, RowHeight));
        style.Setters.Add(new Setter(InputElement.FocusableProperty, false));
        return style;
    }
}
