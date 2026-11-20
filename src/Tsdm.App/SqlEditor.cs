using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class SqlEditor : TextEditor
{
    protected override Type StyleKeyOverride => typeof(TextEditor);

    public SqlEditor(Localizer language)
    {
        Classes.Add("sqlEditor");
        SetValue(MainWindow.IsTextEditorProperty, true);
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SqlEditorName"));
        ShowLineNumbers = true;
        ActualThemeVariantChanged += (_, _) => RefreshHighlighting();
        RefreshHighlighting();
    }

    private void RefreshHighlighting()
    {
        using var stream = AssetLoader.Open(new Uri("avares://Tsdm.App/Assets/Editor/Sql.xshd"));
        var definition = XDocument.Load(stream);
        var variant = ActualThemeVariant ?? ThemeVariant.Light;
        var resources = (DesktopApp)Application.Current!;
        foreach (var color in definition.Root!.Elements(definition.Root.Name.Namespace + "Color"))
        {
            var key = $"Sql{color.Attribute("name")!.Value}Brush";
            for (ThemeVariant? current = variant; current != null; current = current.InheritVariant)
            {
                if (resources.TryGetResource(key, current, out var value) && value is ISolidColorBrush brush)
                {
                    color.SetAttributeValue("foreground", brush.Color.ToString());
                    break;
                }
            }
        }

        using var reader = definition.CreateReader();
        SyntaxHighlighting = HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }
}
