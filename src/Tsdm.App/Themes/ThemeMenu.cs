using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Tsdm.App;

internal sealed class ThemeMenu : Border
{
    public ThemeMenu(DesktopApp app)
    {
        Classes.Add("menuBar");
        var theme = new MenuItem();
        theme.Bind(MenuItem.HeaderProperty, LocExtension.Bind(app.Language, "ThemeMenu"));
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
            var item = CreateItem(palette.Variant, swatch);
            var key = "Theme" + palette.Name;
            if (DesktopApp.AppStrings.GetString(key, System.Globalization.CultureInfo.InvariantCulture) != null)
                item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(app.Language, key));
            else
                item.Header = palette.Name;
            theme.Items.Add(item);
        }
        var system = CreateItem(ThemeVariant.Default, null);
        system.Bind(MenuItem.HeaderProperty, LocExtension.Bind(app.Language, "SystemTheme"));
        theme.Items.Add(system);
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
        var tools = new MenuItem { Items = { theme } };
        tools.Bind(MenuItem.HeaderProperty, LocExtension.Bind(app.Language, "ToolsMenu"));
        menu.Items.Add(tools);
        Child = menu;

        MenuItem CreateItem(ThemeVariant variant, Border? icon)
        {
            var item = new MenuItem
            {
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
