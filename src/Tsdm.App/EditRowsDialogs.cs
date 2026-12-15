using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal prompt offering Overwrite / Refresh / Keep Editing when another session modified the row (OE-007 §7.9, #13).</summary>
internal sealed class EditRowConflictDialog : Window
{
    internal EditRowConflictDialog(Localizer language, bool canOverwrite, bool canRefresh, bool rowDeleted, string? detail = null)
    {
        Name = "EditRowConflictDialog";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "EditRowsConflictTitle"));
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditRowsConflictTitle"));

        var message = new TextBlock
        {
            Name = "EditRowsConflictMessage",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16)
        };
        if (detail != null)
            message.Text = detail;
        else
            message.Bind(TextBlock.TextProperty, LocExtension.Bind(language,
                rowDeleted ? "EditRowsConflictDeletedMessage" : "EditRowsConflictModifiedMessage"));

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };

        var overwrite = AddButton("EditRowsConflictOverwrite", "EditRowsConflictOverwrite", EditRowConflictChoice.Overwrite);
        overwrite.IsEnabled = canOverwrite;

        var refresh = AddButton("EditRowsConflictRefresh", "EditRowsConflictRefresh", EditRowConflictChoice.Refresh);
        refresh.IsEnabled = canRefresh;

        var keepEditing = AddButton("EditRowsConflictKeepEditing", "EditRowsConflictKeepEditing", EditRowConflictChoice.KeepEditing);
        keepEditing.IsDefault = true;
        keepEditing.IsCancel = true;

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(message);
        Content = panel;
        Opened += (_, _) => keepEditing.Focus();

        Button AddButton(string name, string labelKey, EditRowConflictChoice choice)
        {
            var button = new Button
            {
                Name = name,
                MinWidth = 92,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, labelKey));
            button.Click += (_, _) => Close(choice);
            buttons.Children.Add(button);
            return button;
        }
    }
}

/// <summary>Modal Yes/No/Cancel prompt shown when closing or reloading Edit Top Rows with a pending row edit (OE-007 §6, §7.11).</summary>
internal sealed class EditRowSavePromptDialog : Window
{
    internal EditRowSavePromptDialog(Localizer language, bool reload = false)
    {
        Name = reload ? "EditRowReloadPromptDialog" : "EditRowSavePromptDialog";
        string messageKey = reload ? "EditRowsReloadPromptMessage" : "EditRowsClosePromptMessage";
        Width = 400;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "EditRowsClosePromptTitle"));
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, messageKey));

        var message = new TextBlock
        {
            Name = "EditRowsClosePromptMessage",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16)
        };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, messageKey));

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };

        var yes = AddButton("EditRowsPromptYes", "EditRowsPromptYes", reload ? SaveChangesChoice.Discard : SaveChangesChoice.Save);
        yes.IsDefault = true;
        yes.Classes.Add("accent");

        if (!reload)
            AddButton("EditRowsPromptNo", "EditRowsPromptNo", SaveChangesChoice.Discard);

        var cancel = AddButton("EditRowsPromptCancel", "ConnectionCancel", SaveChangesChoice.Cancel);
        cancel.IsCancel = true;

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(message);
        Content = panel;
        Opened += (_, _) => yes.Focus();

        Button AddButton(string name, string labelKey, SaveChangesChoice choice)
        {
            var button = new Button
            {
                Name = name,
                MinWidth = 84,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, labelKey));
            button.Click += (_, _) => Close(choice);
            buttons.Children.Add(button);
            return button;
        }
    }
}

/// <summary>Result of the multiline cell text editor dialog (OE-007 §7.8).</summary>
internal sealed record EditCellTextResult(bool Accepted, bool SetNull, string Text, bool CancelledByEscape = false);

/// <summary>Multiline popup editor for long strings (&gt; 256 chars) or values containing line breaks (OE-007 §7.8).</summary>
internal sealed class EditCellTextDialog : Window
{
    internal EditCellTextDialog(Localizer language, string columnName, string? initialText, bool isNullable)
    {
        Name = "EditCellTextDialog";
        Width = 520;
        Height = 320;
        MinWidth = 360;
        MinHeight = 220;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = language.Format("EditRowsLongTextTitle", columnName);
        AutomationProperties.SetName(this, Title);

        var editor = new TextBox
        {
            Name = "EditRowsLongTextEditor",
            Text = initialText ?? string.Empty,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap
        };
        editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditRowsLongTextInputName"));

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };

        if (isNullable)
        {
            var setNull = new Button { Name = "EditRowsLongTextNull", MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
            setNull.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "EditRowsSetNullMenuAction"));
            setNull.Click += (_, _) => Close(new EditCellTextResult(true, true, string.Empty));
            buttons.Children.Add(setNull);
        }

        AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                Close(new EditCellTextResult(false, false, editor.Text ?? string.Empty, CancelledByEscape: true));
                return;
            }

            if (isNullable
                && (e.Key == Key.D0 || e.Key == Key.NumPad0)
                && e.KeyModifiers.HasFlag(KeyModifiers.Control)
                && !e.KeyModifiers.HasFlag(KeyModifiers.Shift)
                && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                e.Handled = true;
                Close(new EditCellTextResult(true, true, string.Empty));
            }
        }, RoutingStrategies.Tunnel);

        var ok = new Button { Name = "EditRowsLongTextOk", MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        ok.Classes.Add("accent");
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "EditRowsOk"));
        ok.Click += (_, _) => Close(new EditCellTextResult(true, false, editor.Text ?? string.Empty));
        buttons.Children.Add(ok);

        var cancel = new Button { Name = "EditRowsLongTextCancel", MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(new EditCellTextResult(false, false, editor.Text ?? string.Empty, CancelledByEscape: false));
        buttons.Children.Add(cancel);

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(editor);
        Content = panel;
        Opened += (_, _) =>
        {
            editor.Focus();
            editor.CaretIndex = editor.Text?.Length ?? 0;
        };
    }
}

internal sealed class EditRowsDeleteDialog : Window
{
    internal EditRowsDeleteDialog(Localizer language, int count)
    {
        Name = "EditRowsDeleteDialog";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "EditRowsDeleteTitle"));
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditRowsDeleteTitle"));

        var no = CreateButton("EditRowsDeleteNo", "EditRowsPromptNo", false);
        no.IsCancel = true;
        no.IsDefault = true;
        var yes = CreateButton("EditRowsDeleteYes", "EditRowsPromptYes", true);
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 16,
            Children =
            {
                new TextBlock
                {
                    Text = language.Format("EditRowsDeleteConfirm", count),
                    TextWrapping = TextWrapping.Wrap
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { yes, no }
                }
            }
        };
        Opened += (_, _) => no.Focus();

        Button CreateButton(string name, string label, bool choice)
        {
            var button = new Button { Name = name, MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center };
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, label));
            button.Click += (_, _) => Close(choice);
            return button;
        }
    }
}
