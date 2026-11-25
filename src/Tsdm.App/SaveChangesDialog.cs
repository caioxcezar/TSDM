using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

internal enum SaveChangesChoice
{
    Cancel,
    Save,
    Discard
}

/// <summary>Modal prompt shown before discarding unsaved edits (QE-001 §7 Closing 2, MSG-CLOSE-MODIFIED).</summary>
internal sealed class SaveChangesDialog : Window
{
    internal SaveChangesDialog(Localizer language, IReadOnlyList<string> modifiedItems)
    {
        Name = "SaveChangesDialog";
        Title = string.Empty;
        Width = 427;
        Height = 314;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SaveChangesPrompt"));

        var content = new DockPanel { Margin = new Thickness(16) };

        var heading = new TextBlock
        {
            Name = "SaveChangesHeading",
            Margin = new Thickness(0, 0, 0, 10)
        };
        heading.Bind(TextBlock.FontSizeProperty, heading.GetResourceObservable("DockDialogTitleFontSize"));
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "SaveChangesPrompt"));
        DockPanel.SetDock(heading, Avalonia.Controls.Dock.Top);
        content.Children.Add(heading);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Bottom);
        content.Children.Add(actions);

        var list = new ListBox
        {
            Name = "ModifiedDocumentsList",
            ItemsSource = modifiedItems
        };
        list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SaveChangesListName"));
        content.Children.Add(list);

        var save = AddButton("Save", "SaveDocument", SaveChangesChoice.Save);
        save.IsDefault = true;
        save.Classes.Add("accent");
        AddButton("DontSave", "DontSave", SaveChangesChoice.Discard);
        AddButton("Cancel", "ConnectionCancel", SaveChangesChoice.Cancel).IsCancel = true;

        Content = content;

        Button AddButton(string name, string key, SaveChangesChoice choice)
        {
            var button = new Button
            {
                Name = name,
                MinWidth = 84,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            button.Click += (_, _) => Close(choice);
            actions.Children.Add(button);
            return button;
        }
    }
}
