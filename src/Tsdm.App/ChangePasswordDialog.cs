using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Change Password prompt for SQL logins whose password expired or must be changed
/// (DLG-001 §7 Connecting 7 †, OQ-048): the server message, New password and Confirm password with OK/Cancel.
/// Returns the new password, or null on Cancel.</summary>
internal sealed class ChangePasswordDialog : Window
{
    internal ChangePasswordDialog(Localizer language, string loginName, string serverName, string serverMessage)
    {
        ArgumentNullException.ThrowIfNull(language);
        Name = "ChangePasswordDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "ChangePasswordTitle"));
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var prompt = new TextBlock
        {
            Name = "ChangePasswordPrompt",
            Text = language.Format("ChangePasswordPrompt", loginName, serverName),
            TextWrapping = TextWrapping.Wrap
        };
        var message = new SelectableTextBlock
        {
            Name = "ChangePasswordServerMessage",
            Text = serverMessage,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 120,
            IsVisible = !string.IsNullOrWhiteSpace(serverMessage)
        };
        var login = new TextBox { Name = "ChangePasswordLoginName", Text = loginName, IsReadOnly = true };
        NewPassword = CreatePasswordBox("NewPassword");
        ConfirmPassword = CreatePasswordBox("ConfirmPassword");
        Mismatch = new TextBlock
        {
            Name = "PasswordMismatch",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap
        };
        Mismatch.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ChangePasswordMismatch"));

        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        AddRow(login, "ChangePasswordLogin");
        AddRow(NewPassword, "ChangePasswordNew");
        AddRow(ConfirmPassword, "ChangePasswordConfirm");
        AddRow(Mismatch);

        OkButton = new Button
        {
            Name = "ChangePasswordOk",
            MinWidth = 75,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Classes = { "accent" }
        };
        OkButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ErrorOk"));
        OkButton.Click += (_, _) => Submit();
        var cancel = new Button
        {
            Name = "ChangePasswordCancel",
            MinWidth = 75,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(null);

        NewPassword.PropertyChanged += UpdateOnText;
        ConfirmPassword.PropertyChanged += UpdateOnText;
        UpdateState();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                prompt,
                message,
                form,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 8, 0, 0),
                    Children = { OkButton, cancel }
                }
            }
        };

        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.None)
                return;
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Submit();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close(null);
            }
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) => NewPassword.Focus();

        void AddRow(Control input, string? labelKey = null)
        {
            var row = form.RowDefinitions.Count;
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(input, row);
            Grid.SetColumn(input, 1);
            input.Margin = new Thickness(0, 2);
            form.Children.Add(input);
            if (labelKey is null)
                return;
            input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, labelKey));
            Grid.SetRow(label, row);
            form.Children.Add(label);
        }
    }

    internal TextBox NewPassword { get; }

    internal TextBox ConfirmPassword { get; }

    internal TextBlock Mismatch { get; }

    internal Button OkButton { get; }

    private static TextBox CreatePasswordBox(string name)
    {
        var box = new TextBox { Name = name, PasswordChar = '●', MaxLength = PasswordChange.MaxLength };
        box.CopyingToClipboard += (_, e) => e.Handled = true;
        box.CuttingToClipboard += (_, e) => e.Handled = true;
        return box;
    }

    private void UpdateOnText(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBox.TextProperty)
            UpdateState();
    }

    private void UpdateState()
    {
        var state = PasswordChange.Evaluate(NewPassword.Text, ConfirmPassword.Text);
        OkButton.IsEnabled = state != PasswordChangeState.Empty;
        // The mismatch message appears on OK and clears as soon as the boxes match or are emptied.
        if (state != PasswordChangeState.Mismatch)
            Mismatch.IsVisible = false;
    }

    private void Submit()
    {
        switch (PasswordChange.Evaluate(NewPassword.Text, ConfirmPassword.Text))
        {
            case PasswordChangeState.Ready:
                Close(NewPassword.Text);
                break;
            case PasswordChangeState.Mismatch:
                Mismatch.IsVisible = true;
                ConfirmPassword.Focus();
                ConfirmPassword.SelectAll();
                break;
        }
    }
}
