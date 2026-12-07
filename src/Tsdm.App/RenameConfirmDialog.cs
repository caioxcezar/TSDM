using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal confirmation prompt shown when renaming an Object Explorer node via F2 or slow double-click
/// while "Prompt to confirm the renaming of schema objects" is enabled (OE-004 §7.3, DLG-010).</summary>
internal sealed class RenameConfirmDialog : Window
{
    public RenameConfirmDialog(Localizer language, string currentDisplayName, string newDisplayName)
    {
        ArgumentNullException.ThrowIfNull(language);

        Name = "RenameConfirmDialog";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "ObjectExplorerRenameConfirmTitle"));

        var message = new TextBlock
        {
            Name = "RenameConfirmMessage",
            Text = language.Format("ObjectExplorerRenameConfirmMessage", currentDisplayName, newDisplayName),
            TextWrapping = TextWrapping.Wrap
        };

        var yesButton = new Button
        {
            Name = "Yes",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = true,
            Classes = { "accent" }
        };
        yesButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogYes"));
        yesButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogYes"));
        yesButton.Click += (_, _) => Close(true);

        var noButton = new Button
        {
            Name = "No",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsCancel = true
        };
        noButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogNo"));
        noButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogNo"));
        noButton.Click += (_, _) => Close(false);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { yesButton, noButton }
        };

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 14,
            Children = { message, actions }
        };
    }
}
