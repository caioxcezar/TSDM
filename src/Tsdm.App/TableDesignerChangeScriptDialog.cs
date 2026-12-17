using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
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
        var warning = new PathIcon
        {
            Name = "ChangeScriptWarning",
            Width = 24,
            Height = 24,
            VerticalAlignment = VerticalAlignment.Top,
            Data = Geometry.Parse("M12,1 L23,22 H1 Z M12,4.5 L3.9,20.3 H20.1 Z M11,9 H13 V15 H11 Z M11,16.5 H13 V18.5 H11 Z")
        };
        warning.Bind(PathIcon.ForegroundProperty, new DynamicResourceExtension("WarningBannerIconBrush"));
        var prompt = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        Grid.SetColumn(question, 1);
        prompt.Children.AddRange([warning, question]);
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
        layout.Children.AddRange([prompt, preview, auto, actions]);
        Content = layout;
    }
}
