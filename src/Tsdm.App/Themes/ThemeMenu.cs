using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed partial class ShellMenu
{
    private MenuItem CreateThemeMenu(DesktopApp? app, CommandRegistry commands)
    {
        var theme = new MenuItem { Name = "ThemeMenu" };
        theme.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ThemeMenu"));
        if (app == null)
            return theme;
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

        return theme;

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
            var command = "Theme." + variant.Key;
            commands.Global.Register(command, () => app.SelectTheme(variant));
            item.Command = commands[command];
            return item;
        }
    }
}
