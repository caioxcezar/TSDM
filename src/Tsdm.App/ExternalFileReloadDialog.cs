using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal enum ExternalFileReloadChoice
{
    No,
    Yes,
    YesToAll,
    NoToAll
}

/// <summary>Prompt shown when an open file was modified on disk outside TSDM (QE-001 §7 Opening files 6 †).</summary>
internal sealed class ExternalFileReloadDialog : Window
{
    internal ExternalFileReloadDialog(Localizer language, string fileDisplayPath)
    {
        Name = "ExternalFileReloadDialog";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "ProductName"));

        var pathBlock = new TextBlock
        {
            Name = "ExternalReloadPath",
            Text = fileDisplayPath,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold
        };

        var messageBlock = new TextBlock
        {
            Name = "ExternalReloadMessage",
            TextWrapping = TextWrapping.Wrap
        };
        messageBlock.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ExternalFileModifiedPrompt"));

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };

        var yes = AddButton("YesButton", "ExternalReloadYes", ExternalFileReloadChoice.Yes);
        yes.IsDefault = true;
        yes.Classes.Add("accent");
        AddButton("YesToAllButton", "ExternalReloadYesToAll", ExternalFileReloadChoice.YesToAll);
        var no = AddButton("NoButton", "ExternalReloadNo", ExternalFileReloadChoice.No);
        no.IsCancel = true;
        AddButton("NoToAllButton", "ExternalReloadNoToAll", ExternalFileReloadChoice.NoToAll);

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children = { pathBlock, messageBlock, actions }
        };

        Button AddButton(string name, string key, ExternalFileReloadChoice choice)
        {
            var button = new Button
            {
                Name = name,
                MinWidth = 80,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            button.Click += (_, _) => Close(choice);
            actions.Children.Add(button);
            return button;
        }
    }
}
