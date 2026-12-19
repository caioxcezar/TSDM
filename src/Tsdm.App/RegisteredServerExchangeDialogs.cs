using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>What the Export dialog chose (P2-004 §7.5).</summary>
internal sealed record RegisteredServerExportRequest(Guid Id, string Path, bool IncludeUserNames);

/// <summary>What the Import dialog chose (P2-004 §7.6).</summary>
internal sealed record RegisteredServerImportRequest(string Path, RegisteredServerGroup Target);

/// <summary>Export Registered Servers (P2-004 §7.5): the group or server to export, the export file and
/// "Do not include user names and passwords in the export file". Passwords are never exported †.</summary>
internal sealed class ExportRegisteredServersDialog : Window
{
    internal ExportRegisteredServersDialog(Localizer language, RegisteredServerStore store, Guid selected)
    {
        Name = "ExportRegisteredServersDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "RegisteredServerExportTitle"));
        Width = 460;
        Height = 430;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Items = RegisteredServerExchangeLayout.Tree(language, store, "ExportSource", "RegisteredServerExportSource",
            includeServers: true, selected);
        FileInput = new TextBox { Name = "ExportFile" };
        FileInput.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "RegisteredServerExportFile"));
        ExcludeUserNames = new CheckBox { Name = "ExportExcludeUserNames", IsChecked = true };
        ExcludeUserNames.Bind(ContentProperty, LocExtension.Bind(language, "RegisteredServerExportExcludeUserNames"));
        var browse = RegisteredServerExchangeLayout.BrowseButton(language, "ExportBrowse", "RegisteredServerExportFile");
        browse.Click += async (_, _) =>
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = "registered-servers" + RegisteredServerExchange.FileExtension,
                DefaultExtension = RegisteredServerExchange.FileExtension,
                FileTypeChoices = [RegisteredServerExchangeLayout.FileType(language)]
            });
            if (file?.TryGetLocalPath() is { } path)
                FileInput.Text = path;
        };

        OkButton = RegisteredServerExchangeLayout.OkButton(language);
        void Update() => OkButton.IsEnabled = SelectedId is not null && !string.IsNullOrWhiteSpace(FileInput.Text);
        Items.SelectionChanged += (_, _) => Update();
        FileInput.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                Update();
        };
        Update();
        OkButton.Click += (_, _) =>
        {
            if (SelectedId is { } id && !string.IsNullOrWhiteSpace(FileInput.Text))
                Close(new RegisteredServerExportRequest(id, WithExtension(FileInput.Text.Trim()), ExcludeUserNames.IsChecked != true));
        };

        Content = RegisteredServerExchangeLayout.Layout(language, this,
            [
                LoginDialog.Label(language, "RegisteredServerExportSource"),
                new Border { Classes = { "listFrame" }, Height = 240, Child = Items },
                LoginDialog.Label(language, "RegisteredServerExportFile"),
                RegisteredServerExchangeLayout.FileRow(FileInput, browse),
                ExcludeUserNames
            ],
            OkButton);
    }

    internal TreeView Items { get; }

    internal TextBox FileInput { get; }

    internal CheckBox ExcludeUserNames { get; }

    internal Button OkButton { get; }

    internal Guid? SelectedId => (Items.SelectedItem as TreeViewItem)?.Tag switch
    {
        RegisteredServerGroup group => group.Id,
        RegisteredServer server => server.Id,
        _ => null
    };

    /// <summary>A path without an extension gets <c>.json</c>.</summary>
    private static string WithExtension(string path) =>
        Path.HasExtension(path) ? path : path + RegisteredServerExchange.FileExtension;
}

/// <summary>Import Registered Servers (P2-004 §7.6): the export file and the group to import into.</summary>
internal sealed class ImportRegisteredServersDialog : Window
{
    internal ImportRegisteredServersDialog(Localizer language, RegisteredServerStore store, Guid target)
    {
        Name = "ImportRegisteredServersDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "RegisteredServerImportTitle"));
        Width = 460;
        Height = 400;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        FileInput = new TextBox { Name = "ImportFile" };
        FileInput.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "RegisteredServerImportFile"));
        var browse = RegisteredServerExchangeLayout.BrowseButton(language, "ImportBrowse", "RegisteredServerImportFile");
        browse.Click += async (_, _) =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                FileTypeFilter = [RegisteredServerExchangeLayout.FileType(language), FilePickerFileTypes.All]
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
                FileInput.Text = path;
        };
        Groups = RegisteredServerExchangeLayout.Tree(language, store, "ImportTarget", "RegisteredServerImportTarget",
            includeServers: false, target);

        OkButton = RegisteredServerExchangeLayout.OkButton(language);
        void Update() => OkButton.IsEnabled = SelectedGroup is not null && !string.IsNullOrWhiteSpace(FileInput.Text);
        Groups.SelectionChanged += (_, _) => Update();
        FileInput.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                Update();
        };
        Update();
        OkButton.Click += (_, _) =>
        {
            if (SelectedGroup is { } group && !string.IsNullOrWhiteSpace(FileInput.Text))
                Close(new RegisteredServerImportRequest(FileInput.Text.Trim(), group));
        };

        Content = RegisteredServerExchangeLayout.Layout(language, this,
            [
                LoginDialog.Label(language, "RegisteredServerImportFile"),
                RegisteredServerExchangeLayout.FileRow(FileInput, browse),
                LoginDialog.Label(language, "RegisteredServerImportTarget"),
                new Border { Classes = { "listFrame" }, Height = 230, Child = Groups }
            ],
            OkButton);
    }

    internal TextBox FileInput { get; }

    internal TreeView Groups { get; }

    internal Button OkButton { get; }

    internal RegisteredServerGroup? SelectedGroup => (Groups.SelectedItem as TreeViewItem)?.Tag as RegisteredServerGroup;
}

/// <summary>Shared pieces of the Export and Import dialogs.</summary>
internal static class RegisteredServerExchangeLayout
{
    internal static FilePickerFileType FileType(Localizer language) =>
        new(language["RegisteredServerExportFileType"]) { Patterns = ["*" + RegisteredServerExchange.FileExtension] };

    /// <summary>Local Server Groups with its groups (and servers), expanded, with <paramref name="selected"/> selected.</summary>
    internal static TreeView Tree(Localizer language, RegisteredServerStore store, string name, string labelKey,
        bool includeServers, Guid selected)
    {
        var tree = new TreeView { Name = name, SelectionMode = SelectionMode.Single };
        tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
        TreeViewItem? chosen = null;
        tree.Items.Add(Group(language["RegisteredServersLocalGroups"], store.Root));
        tree.SelectedItem = chosen ?? tree.Items[0];
        return tree;

        TreeViewItem Group(string text, RegisteredServerGroup group)
        {
            var item = Item("folder", text, group);
            if (group.Id == selected)
                chosen = item;
            foreach (var child in group.Groups.OrderBy(child => child.Name, StringComparer.CurrentCultureIgnoreCase))
                item.Items.Add(Group(child.Name, child));
            if (includeServers)
            {
                foreach (var server in group.Servers.OrderBy(server => server.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    var leaf = Item("server", server.Name, server);
                    if (server.Id == selected)
                        chosen = leaf;
                    item.Items.Add(leaf);
                }
            }
            return item;
        }

        static TreeViewItem Item(string icon, string text, object tag)
        {
            var item = new TreeViewItem
            {
                Tag = tag,
                IsExpanded = true,
                Header = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    Children =
                    {
                        new ObjectExplorerIconImage { IconKey = icon },
                        new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            };
            AutomationProperties.SetName(item, text);
            return item;
        }
    }

    internal static Button BrowseButton(Localizer language, string name, string labelKey)
    {
        var button = new Button { Name = name, Content = "...", MinWidth = 32 };
        var label = language.Format("RegisteredServerBrowseName", language[labelKey].TrimEnd(':').ToLower(System.Globalization.CultureInfo.CurrentCulture));
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        return button;
    }

    internal static Grid FileRow(TextBox input, Button browse)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        row.Children.Add(input);
        Grid.SetColumn(browse, 1);
        row.Children.Add(browse);
        return row;
    }

    internal static Button OkButton(Localizer language)
    {
        var ok = new Button { Name = "Ok", IsDefault = true, MinWidth = 80 };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        return ok;
    }

    internal static Control Layout(Localizer language, Window window, Control[] fields, Button ok)
    {
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => window.Close();
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 6 };
        foreach (var field in fields)
            panel.Children.Add(field);
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { ok, cancel }
        });
        return panel;
    }
}
