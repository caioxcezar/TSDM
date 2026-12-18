using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Tsdm.UiTests;

internal static class MenuFlyoutAssert
{
    /// <summary>Returns the menu items the open flyout actually shows. Fails when its popup
    /// presenter did not take up the flyout's items, which is how a menu filled during
    /// <c>Opening</c> used to open as an empty 2×32 popup (#608).</summary>
    public static MenuItem[] ShownMenuItems(this MenuFlyout flyout)
    {
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);
        var items = flyout.Items.OfType<MenuItem>().ToArray();
        Assert.NotEmpty(items);
        var presenter = Assert.IsType<MenuFlyoutPresenter>(items[0].FindAncestorOfType<MenuFlyoutPresenter>());
        Assert.Equal(flyout.Items.Count, presenter.ItemCount);
        Assert.All(items, item => Assert.Same(presenter, item.FindAncestorOfType<MenuFlyoutPresenter>()));
        return items;
    }
}
