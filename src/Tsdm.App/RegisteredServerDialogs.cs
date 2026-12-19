using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>New / Edit Server Group Properties (P2-004 §4): Group name, Group description, OK and Cancel.</summary>
internal sealed class ServerGroupPropertiesDialog : Window
{
    internal ServerGroupPropertiesDialog(Localizer language, bool editing, string name = "", string description = "")
    {
        Name = "ServerGroupPropertiesDialog";
        Bind(TitleProperty, LocExtension.Bind(language, editing ? "ServerGroupEditTitle" : "ServerGroupNewTitle"));
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        NameInput = new TextBox { Name = "GroupName", Text = name, MaxLength = RegisteredServerStore.MaximumNameLength };
        NameInput.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ServerGroupName"));
        DescriptionInput = new TextBox
        {
            Name = "GroupDescription",
            Text = description,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 64
        };
        DescriptionInput.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ServerGroupDescription"));

        OkButton = new Button { Name = "Ok", IsDefault = true, MinWidth = 80, IsEnabled = name.Trim().Length > 0 };
        OkButton.Bind(ContentProperty, LocExtension.Bind(language, "DialogOk"));
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        NameInput.TextChanged += (_, _) => OkButton.IsEnabled = !string.IsNullOrWhiteSpace(NameInput.Text);
        OkButton.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(NameInput.Text))
                Close((NameInput.Text.Trim(), DescriptionInput.Text?.Trim() ?? ""));
        };
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 6,
            Children =
            {
                LoginDialog.Label(language, "ServerGroupName"),
                NameInput,
                LoginDialog.Label(language, "ServerGroupDescription"),
                DescriptionInput,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 6, 0, 0),
                    Children = { OkButton, cancel }
                }
            }
        };
        Opened += (_, _) =>
        {
            NameInput.Focus();
            NameInput.SelectAll();
        };
    }

    internal TextBox NameInput { get; }

    internal TextBox DescriptionInput { get; }

    internal Button OkButton { get; }
}

/// <summary>Move To... (P2-004 §7.4): picks the destination group in a tree of Local Server Groups.</summary>
internal sealed class MoveServerRegistrationDialog : Window
{
    internal MoveServerRegistrationDialog(Localizer language, RegisteredServerStore store, Guid moving)
    {
        Name = "MoveServerRegistrationDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "RegisteredServerMoveTitle"));
        Width = 380;
        Height = 420;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Groups = new TreeView { Name = "MoveDestination", SelectionMode = SelectionMode.Single };
        Groups.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "RegisteredServerMovePrompt"));
        var root = CreateItem(language["RegisteredServersLocalGroups"], store.Root);
        Groups.Items.Add(root);
        Groups.SelectedItem = Find(root, store.ParentOf(moving)?.Id) ?? root;

        OkButton = new Button { Name = "Ok", IsDefault = true, MinWidth = 80 };
        OkButton.Bind(ContentProperty, LocExtension.Bind(language, "DialogOk"));
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        void UpdateOk() => OkButton.IsEnabled = SelectedGroup is { } target && store.CanMove(moving, target);
        Groups.SelectionChanged += (_, _) => UpdateOk();
        UpdateOk();
        OkButton.Click += (_, _) =>
        {
            if (SelectedGroup is { } target && store.CanMove(moving, target))
                Close(target);
        };
        cancel.Click += (_, _) => Close();

        var prompt = LoginDialog.Label(language, "RegisteredServerMovePrompt");
        DockPanel.SetDock(prompt, Avalonia.Controls.Dock.Top);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { OkButton, cancel }
        };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children = { prompt, buttons, new Border { Classes = { "listFrame" }, Margin = new Thickness(0, 6, 0, 0), Child = Groups } }
        };

        TreeViewItem CreateItem(string text, RegisteredServerGroup group)
        {
            var item = new TreeViewItem
            {
                Tag = group,
                IsExpanded = true,
                Header = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    Children =
                    {
                        new ObjectExplorerIconImage { IconKey = "folder" },
                        new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            };
            AutomationProperties.SetName(item, text);
            foreach (var child in group.Groups.Where(child => child.Id != moving)
                .OrderBy(child => child.Name, StringComparer.CurrentCultureIgnoreCase))
                item.Items.Add(CreateItem(child.Name, child));
            return item;
        }

        static TreeViewItem? Find(TreeViewItem item, Guid? id)
        {
            if (id is null)
                return null;
            if (item.Tag is RegisteredServerGroup group && group.Id == id)
                return item;
            return item.Items.OfType<TreeViewItem>().Select(child => Find(child, id)).FirstOrDefault(found => found != null);
        }
    }

    internal TreeView Groups { get; }

    internal Button OkButton { get; }

    internal RegisteredServerGroup? SelectedGroup => (Groups.SelectedItem as TreeViewItem)?.Tag as RegisteredServerGroup;

    /// <summary>Selects the destination group by id; returns false when it is not offered.</summary>
    internal bool Select(Guid groupId)
    {
        var item = Groups.Items.OfType<TreeViewItem>().Select(root => Find(root)).FirstOrDefault(found => found != null);
        if (item == null)
            return false;
        Groups.SelectedItem = item;
        return true;

        TreeViewItem? Find(TreeViewItem current) =>
            current.Tag is RegisteredServerGroup group && group.Id == groupId
                ? current
                : current.Items.OfType<TreeViewItem>().Select(Find).FirstOrDefault(found => found != null);
    }
}
