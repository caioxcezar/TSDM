using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class TableDesignerToolbar : Border
{
    private static readonly Dictionary<string, string> Icons = new(StringComparer.Ordinal)
    {
        ["PrimaryKey"] = "M8,5 A3,3 0 1 1 2,5 A3,3 0 1 1 8,5 M7,7 L13,13 M10,10 L10,13 M11,11 L14,11",
        ["InsertColumn"] = "M2,3 H12 V12 H2 Z M5,3 V12 M9,3 V12 M7,5 V10 M5,7.5 H9",
        ["DeleteColumn"] = "M2,3 H12 V12 H2 Z M5,3 V12 M9,3 V12 M6,6 L8,9 M8,6 L6,9",
        ["Relationships"] = "M1,2 H6 V6 H1 Z M8,8 H13 V12 H8 Z M3,6 V10 H8",
        ["IndexesKeys"] = "M3,2 H11 V12 H3 Z M5,5 H9 M5,7 H9 M5,9 H9",
        ["CheckConstraints"] = "M2,2 H12 V12 H2 Z M4,7 L6,9 L10,5",
        ["GenerateChangeScript"] = "M3,1 H8 L11,4 V13 H3 Z M8,1 V4 H11 M5,7 H9 M5,10 H9"
    };

    private readonly Localizer _language;
    private readonly Button _primaryKey;
    private bool _primaryKeyRemoves;

    protected override Type StyleKeyOverride => typeof(Border);

    internal TableDesignerToolbar(Localizer language, CommandRegistry commands)
    {
        _language = language;
        Name = "TableDesignerToolbar";
        IsVisible = false;
        var strip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(4, 2),
            Spacing = 2
        };
        Child = strip;

        _primaryKey = AddButton("PrimaryKey", new Border { Classes = { "menuIconFrame" }, Child = CreateIcon("PrimaryKey") });
        foreach (var key in new[] { "Relationships", "IndexesKeys", "CheckConstraints", "GenerateChangeScript" })
            AddButton(key, CreateIcon(key));

        Button AddButton(string key, Control? icon)
        {
            var button = new Button
            {
                Name = $"TableDesigner_{key}",
                Command = commands[key],
                Content = icon,
                Classes = { "standardToolButton" }
            };
            button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, key));
            button.Bind(ToolTip.TipProperty, LocExtension.Bind(language, key));
            strip.Children.Add(button);
            return button;
        }
    }

    internal void SetPrimaryKeyState(bool removes)
    {
        if (_primaryKeyRemoves == removes)
            return;

        _primaryKeyRemoves = removes;
        var key = removes ? "RemovePrimaryKey" : "PrimaryKey";
        _primaryKey.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        _primaryKey.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, key));
        ((Border)_primaryKey.Content!).Classes.Set("selected", removes);
    }

    internal static Control? CreateIcon(string key) => Icons.TryGetValue(key, out var geometry)
        ? new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(geometry), Classes = { "menuIcon" } }
        : null;

    internal static IEnumerable<Control> CreateContextItems(Localizer language, CommandRegistry commands)
    {
        foreach (var key in new string?[]
        {
            "PrimaryKey", "InsertColumn", "DeleteColumn", null, "Relationships", "IndexesKeys",
            "CheckConstraints", null, "GenerateChangeScript", null, "PropertiesWindow"
        })
        {
            if (key == null)
            {
                yield return new Separator();
                continue;
            }

            var item = new MenuItem { Name = key, Command = commands[key], Icon = CreateIcon(key) };
            item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, key == "PropertiesWindow" ? "TableDesignerProperties" : key));
            if (key == "PropertiesWindow")
                item.InputGesture = new KeyGesture(Key.Enter, KeyModifiers.Alt);
            yield return item;
        }
    }
}
