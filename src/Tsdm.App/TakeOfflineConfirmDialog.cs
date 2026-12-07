using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Result returned by <see cref="TakeOfflineConfirmDialog"/> when the user confirms taking a database offline.</summary>
internal sealed record TakeOfflineConfirmation(bool DropActiveConnections);

/// <summary>Modal confirmation dialog shown before taking a user database offline from Object Explorer
/// (OE-004 §6.3.1).</summary>
internal sealed class TakeOfflineConfirmDialog : Window
{
    public TakeOfflineConfirmDialog(Localizer language, string databaseName)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        Name = "TakeOfflineConfirmDialog";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "ObjectExplorerTakeOfflineConfirmTitle"));

        var message = new TextBlock
        {
            Name = "TakeOfflineConfirmMessage",
            Text = language.Format("ObjectExplorerTakeOfflineConfirmMessage", databaseName),
            TextWrapping = TextWrapping.Wrap
        };

        var dropConnections = new CheckBox
        {
            Name = "DropActiveConnections",
            IsChecked = false
        };
        dropConnections.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ObjectExplorerTakeOfflineDropConnections"));
        dropConnections.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerTakeOfflineDropConnections"));

        var okButton = new Button
        {
            Name = "Ok",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = true,
            Classes = { "accent" }
        };
        okButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Click += (_, _) => Close(new TakeOfflineConfirmation(dropConnections.IsChecked == true));

        var cancelButton = new Button
        {
            Name = "Cancel",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsCancel = true
        };
        cancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Click += (_, _) => Close(null);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { okButton, cancelButton }
        };

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 14,
            Children = { message, dropConnections, actions }
        };
    }
}
