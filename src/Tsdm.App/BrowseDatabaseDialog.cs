using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class BrowseDatabaseDialog : Window
{
    private BrowseDatabaseDialog(Localizer language, Control content, Button accept, Button cancel)
    {
        Bind(TitleProperty, LocExtension.Bind(language, "ConnectionBrowseDatabaseTitle"));
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                content,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { accept, cancel }
                }
            }
        };
        cancel.IsCancel = true;
    }

    public static Task<bool> ConfirmAsync(Window owner, Localizer language, string server)
    {
        var message = new TextBlock
        {
            Text = language.Format("ConnectionBrowseDatabaseConfirm", server),
            TextWrapping = TextWrapping.Wrap
        };
        var yes = Button(language, "ConfirmDatabaseBrowse", "DialogYes");
        var no = Button(language, "DeclineDatabaseBrowse", "DialogNo");
        no.IsDefault = true;
        var dialog = new BrowseDatabaseDialog(language, message, yes, no);
        yes.Click += (_, _) => dialog.Close(true);
        no.Click += (_, _) => dialog.Close(false);
        return dialog.ShowDialog<bool>(owner);
    }

    public static Task<string?> PickAsync(Window owner, Localizer language, string server, IReadOnlyList<string> databases)
    {
        var root = new TreeViewItem
        {
            Header = server,
            IsExpanded = true,
            ItemsSource = databases.Select(name => new TreeViewItem { Header = name, Tag = name }).ToArray()
        };
        var tree = new TreeView
        {
            Name = "ServerDatabases",
            Height = 250,
            Items = { root }
        };
        tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionBrowseDatabaseTitle"));
        var empty = new TextBlock { IsVisible = databases.Count == 0, TextWrapping = TextWrapping.Wrap };
        empty.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionBrowseDatabaseEmpty"));
        var accept = Button(language, "SelectDatabase", "DialogOk");
        accept.IsDefault = true;
        accept.IsEnabled = false;
        var cancel = Button(language, "CancelDatabaseBrowse", "ConnectionCancel");
        var dialog = new BrowseDatabaseDialog(language, new StackPanel { Children = { empty, tree } }, accept, cancel);
        tree.SelectionChanged += (_, _) => accept.IsEnabled = tree.SelectedItem is TreeViewItem { Tag: string };
        accept.Click += (_, _) => dialog.Close((tree.SelectedItem as TreeViewItem)?.Tag);
        cancel.Click += (_, _) => dialog.Close();
        return dialog.ShowDialog<string?>(owner);
    }

    private static Button Button(Localizer language, string name, string resource)
    {
        var button = new Button { Name = name, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Bind(ContentProperty, LocExtension.Bind(language, resource));
        return button;
    }
}
