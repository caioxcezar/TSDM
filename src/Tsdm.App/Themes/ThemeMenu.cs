using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Tsdm.App;

internal sealed class ThemeMenu : Border
{
    public ThemeMenu(DesktopApp app)
    {
        Classes.Add("menuBar");
        var theme = new MenuItem { Header = "_Theme" };
        foreach (var palette in app.Palettes)
        {
            var swatch = new Border
            {
                Classes = { "themeSwatch" },
                Background = (IBrush)palette.Resources["ShellBrush"]!,
                Child = new Border
                {
                    Classes = { "themeSwatchInset" },
                    Background = (IBrush)palette.Resources["SurfaceBrush"]!
                }
            };
            swatch.Classes.Set("selected", palette.Variant == app.SelectedTheme);
            theme.Items.Add(CreateItem(palette.Name, palette.Variant, swatch));
        }
        theme.Items.Add(CreateItem("Use system setting", ThemeVariant.Default, null));
        theme.SubmenuOpened += (_, _) =>
        {
            foreach (var item in theme.Items.OfType<MenuItem>())
            {
                item.IsChecked = Equals(item.Tag, app.SelectedTheme);
                if (item.Icon is Border swatch)
                    swatch.Classes.Set("selected", item.IsChecked);
            }
        };

        var menu = new Menu { Classes = { "shell" } };
        menu.Items.Add(new MenuItem { Header = "_Tools", Items = { theme } });
        Child = menu;

        MenuItem CreateItem(string name, ThemeVariant variant, Border? icon)
        {
            var item = new MenuItem
            {
                Header = name,
                Icon = icon,
                Tag = variant,
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "ShellTheme",
                IsChecked = variant == app.SelectedTheme
            };
            item.Click += (_, _) => app.SelectTheme(variant);
            return item;
        }
    }
}
