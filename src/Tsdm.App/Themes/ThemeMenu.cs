using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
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
            // SH-001 §7: the inset shows the light or dark editor that Match Theme gives this theme.
            var editorBase = app.Palettes.FirstOrDefault(other => other.Variant == ThemeCatalog.BaseVariant(palette.Variant)) ?? palette;
            var swatch = new Border
            {
                Classes = { "themeSwatch" },
                Background = (IBrush)palette.Resources["ShellBrush"]!,
                Child = new Border
                {
                    Classes = { "themeSwatchInset" },
                    Background = (IBrush)editorBase.Resources["SurfaceBrush"]!,
                    BorderBrush = (IBrush)palette.Resources["BorderBrush"]!
                }
            };
            var item = CreateItem(palette.Variant, swatch);
            if (ThemeCatalog.LabelKey(palette.Name) is { } key)
                item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(app.Language, key));
            else
                item.Header = palette.Name;
            theme.Items.Add(item);
        }
        // SH-001 §7: "Use system setting" has no swatch; its bullet sits in the swatch column.
        var bullet = new Panel
        {
            Classes = { "themeSystemMark" },
            Children = { new Ellipse { Classes = { "themeSystemBullet" } } }
        };
        var system = CreateItem(ThemeVariant.Default, bullet);
        system.Bind(MenuItem.HeaderProperty, LocExtension.Bind(app.Language, "SystemTheme"));
        theme.Items.Add(system);
        theme.SubmenuOpened += (_, _) =>
        {
            foreach (var item in theme.Items.OfType<MenuItem>())
            {
                item.IsChecked = Equals(item.Tag, app.SelectedTheme);
                if (item.Icon is Control mark)
                    mark.Classes.Set("selected", item.IsChecked);
            }
        };

        return theme;

        MenuItem CreateItem(ThemeVariant variant, Control icon)
        {
            icon.Classes.Set("selected", variant == app.SelectedTheme);
            // Radio semantics stay for assistive technology; the themeItem style hides the
            // radio glyph so the swatch frame (or bullet) is the only visible mark.
            var item = new MenuItem
            {
                Classes = { "themeItem" },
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
