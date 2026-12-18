using System.Collections.ObjectModel;
using Avalonia.Controls;

namespace Tsdm.App;

/// <summary>Menus whose entries are built each time they open (#608).</summary>
internal static class MenuFlyoutItems
{
    /// <summary>Refills <paramref name="flyout"/> from <paramref name="fill"/> each time it opens.
    /// A <see cref="MenuFlyout"/> builds its presenter before raising <c>Opening</c>, and the presenter
    /// ignores items added to <see cref="MenuFlyout.Items"/> from that handler, which leaves an empty popup.
    /// It does follow changes to an observable <see cref="ItemsControl.ItemsSource"/>, so the items live there.</summary>
    public static void RebuildOnOpening(this MenuFlyout flyout, Action<IList<object>> fill)
    {
        var items = new ObservableCollection<object>();
        flyout.ItemsSource = items;
        flyout.Opening += (_, _) =>
        {
            items.Clear();
            fill(items);
        };
    }
}
