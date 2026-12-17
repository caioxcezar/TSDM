using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal static class NamedLayoutDialogs
{
    internal static Window CreateSave(Localizer language, Func<string, string?> save)
    {
        var name = NameBox(language);
        var error = ErrorText();
        var accept = CreateButton(language, "NamedLayoutSave", "NamedLayoutSave");
        accept.IsDefault = true;
        accept.Classes.Add("accent");
        var cancel = CancelButton(language);
        var dialog = CreateWindow(language, "SaveWindowLayoutDialog", "SaveWindowLayout",
            NameLabel(language, name), name, error, ButtonPanel(accept, cancel));
        accept.Click += (_, _) => Submit(dialog, error, language, save(name.Text?.Trim() ?? string.Empty));
        cancel.Click += (_, _) => dialog.Close();
        dialog.Opened += (_, _) => name.Focus();
        return dialog;
    }

    internal static Window CreateManage(Localizer language, IReadOnlyList<NamedWindowLayout> layouts,
        Func<IReadOnlyList<NamedWindowLayout>, string?> save)
    {
        var entries = layouts.ToList();
        var list = new ListBox { Name = "SavedWindowLayouts", MinHeight = 125, MaxHeight = 250 };
        list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ManageWindowLayouts"));
        var name = NameBox(language);
        var rename = CreateButton(language, "RenameNamedLayout", "NamedLayoutRename");
        var delete = CreateButton(language, "DeleteNamedLayout", "Delete");
        var up = CreateButton(language, "MoveNamedLayoutUp", "NamedLayoutMoveUp");
        var down = CreateButton(language, "MoveNamedLayoutDown", "NamedLayoutMoveDown");
        var accept = CreateButton(language, "NamedLayoutSave", "NamedLayoutSave");
        accept.Classes.Add("accent");
        var cancel = CancelButton(language);
        var error = ErrorText();
        var dialog = CreateWindow(language, "ManageWindowLayoutsDialog", "ManageWindowLayouts",
            list, NameLabel(language, name), name, ButtonPanel(rename, delete, up, down), error, ButtonPanel(accept, cancel));

        list.SelectionChanged += (_, _) => UpdateSelection();
        rename.Click += (_, _) =>
        {
            var index = list.SelectedIndex;
            if (index < 0)
                return;
            var newName = name.Text?.Trim() ?? string.Empty;
            if (NamedWindowLayouts.ValidateName(newName, entries.Where((_, i) => i != index)) is { } validation)
            {
                ShowError(error, language, validation);
                return;
            }
            entries[index] = entries[index] with { Name = newName };
            Populate(index);
        };
        delete.Click += (_, _) =>
        {
            var index = list.SelectedIndex;
            if (index < 0)
                return;
            entries.RemoveAt(index);
            Populate(Math.Min(index, entries.Count - 1));
        };
        up.Click += (_, _) => Move(-1);
        down.Click += (_, _) => Move(1);
        accept.Click += (_, _) => Submit(dialog, error, language, save(entries));
        cancel.Click += (_, _) => dialog.Close();
        Populate(entries.Count > 0 ? 0 : -1);
        dialog.Opened += (_, _) => list.Focus();
        return dialog;

        void Move(int delta)
        {
            var index = list.SelectedIndex;
            var target = index + delta;
            if (index < 0 || target < 0 || target >= entries.Count)
                return;
            (entries[index], entries[target]) = (entries[target], entries[index]);
            Populate(target);
        }

        void Populate(int index)
        {
            list.ItemsSource = entries.Select(entry => entry.Name).ToArray();
            list.SelectedIndex = index;
            accept.IsEnabled = !entries.SequenceEqual(layouts);
            UpdateSelection();
        }

        void UpdateSelection()
        {
            var index = list.SelectedIndex;
            var selected = index >= 0 && index < entries.Count;
            name.Text = selected ? entries[index].Name : string.Empty;
            name.IsEnabled = rename.IsEnabled = delete.IsEnabled = selected;
            up.IsEnabled = selected && index > 0;
            down.IsEnabled = selected && index < entries.Count - 1;
            error.IsVisible = false;
        }
    }

    private static Window CreateWindow(Localizer language, string name, string titleKey, params Control[] children)
    {
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        panel.Children.AddRange(children);
        var dialog = new Window
        {
            Name = name,
            Width = 430,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            CanResize = false,
            Content = panel
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(language, titleKey));
        return dialog;
    }

    private static Label NameLabel(Localizer language, TextBox name)
    {
        var label = new Label { Target = name };
        label.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "WindowLayoutName"));
        return label;
    }

    private static TextBox NameBox(Localizer language)
    {
        var name = new TextBox { Name = "WindowLayoutName" };
        name.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "WindowLayoutName"));
        return name;
    }

    private static Button CancelButton(Localizer language)
    {
        var cancel = CreateButton(language, "Cancel", "DialogCancel");
        cancel.IsCancel = true;
        return cancel;
    }

    private static Button CreateButton(Localizer language, string name, string key)
    {
        var button = new Button { Name = name, MinWidth = 65, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
        return button;
    }

    private static StackPanel ButtonPanel(params Button[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        panel.Children.AddRange(buttons);
        return panel;
    }

    private static TextBlock ErrorText()
    {
        var text = new TextBlock { Name = "WindowLayoutError", TextWrapping = TextWrapping.Wrap, IsVisible = false };
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        return text;
    }

    private static void Submit(Window dialog, TextBlock error, Localizer language, string? result)
    {
        if (result == null)
            dialog.Close();
        else
            ShowError(error, language, result);
    }

    private static void ShowError(TextBlock error, Localizer language, string key)
    {
        error.Text = language[key];
        error.IsVisible = true;
    }
}
