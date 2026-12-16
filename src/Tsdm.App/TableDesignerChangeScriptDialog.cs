using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class TableDesignerChangeScriptDialog : Window
{
    internal TableDesignerChangeScriptDialog(Localizer language, string script, SettingsStore? settings)
    {
        Name = "TableDesignerChangeScriptDialog";
        Width = 540;
        Height = 360;
        MinWidth = 360;
        MinHeight = 260;
        CanMinimize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "TableDesignerChangeScriptTitle"));

        var question = new TextBlock { TextWrapping = TextWrapping.Wrap };
        question.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "TableDesignerChangeScriptQuestion"));
        var preview = new TextBox
        {
            Name = "ChangeScriptPreview",
            Text = script,
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = FontFamily.Parse("monospace"),
            Classes = { "sqlEditor" }
        };
        preview.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TableDesignerChangeScriptText"));

        var auto = new CheckBox
        {
            IsChecked = settings?.Get(SettingsStore.DesignerAutoGenerateChangeScripts) == true,
            IsEnabled = settings != null
        };
        auto.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "TableDesignerChangeScriptAuto"));
        auto.IsCheckedChanged += (_, _) => settings?.Set(SettingsStore.DesignerAutoGenerateChangeScripts, auto.IsChecked == true);

        var yes = new Button { Name = "Yes", IsDefault = true, MinWidth = 80, Classes = { "accent" } };
        yes.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ResetWindowLayoutYes"));
        yes.Click += (_, _) => Close(true);
        var no = new Button { Name = "No", IsCancel = true, MinWidth = 80 };
        no.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ResetWindowLayoutNo"));
        no.Click += (_, _) => Close(false);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { yes, no }
        };

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 12, Margin = new Thickness(16) };
        Grid.SetRow(preview, 1);
        Grid.SetRow(auto, 2);
        Grid.SetRow(actions, 3);
        layout.Children.AddRange([question, preview, auto, actions]);
        Content = layout;
    }
}
