using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal Rename Tab dialog for unsaved query tabs (QE-001 §4 Rename tab): prompts for a
/// custom tab name, rejects forbidden filename characters by disabling OK, and returns the trimmed
/// name on OK or <see langword="null"/> on Cancel.</summary>
internal sealed class RenameTabDialog : Window
{
    public RenameTabDialog(Localizer language, string initialName)
    {
        ArgumentNullException.ThrowIfNull(language);

        Name = "RenameTabDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "RenameTabDialogTitle"));
        Width = 360;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var prompt = new TextBlock { Name = "RenameTabPrompt" };
        prompt.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "RenameTabPrompt"));

        TabNameInput = new TextBox
        {
            Name = "TabNameInput",
            Text = initialName
        };
        TabNameInput.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "RenameTabPrompt"));

        ValidationMessage = new TextBlock
        {
            Name = "ValidationMessage",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "optionsValidationError" }
        };
        ValidationMessage.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "RenameTabInvalidCharacters"));

        OkButton = new Button
        {
            Name = "Ok",
            MinWidth = 75,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Classes = { "accent" }
        };
        OkButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ErrorOk"));
        OkButton.Click += (_, _) => Submit();

        CancelButton = new Button
        {
            Name = "Cancel",
            MinWidth = 75,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        CancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        CancelButton.Click += (_, _) => Close(null);

        TabNameInput.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                UpdateValidationState();
        };
        UpdateValidationState();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                prompt,
                TabNameInput,
                ValidationMessage,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 8, 0, 0),
                    Children = { OkButton, CancelButton }
                }
            }
        };

        AddHandler(KeyDownEvent, HandleDialogKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            TabNameInput.Focus();
            TabNameInput.SelectAll();
        };
    }

    internal TextBox TabNameInput { get; }

    internal TextBlock ValidationMessage { get; }

    internal Button OkButton { get; }

    internal Button CancelButton { get; }

    private void UpdateValidationState()
    {
        var valid = QueryTabNamePolicy.TryNormalize(TabNameInput.Text, out _, out var error);
        OkButton.IsEnabled = valid;
        ValidationMessage.IsVisible = error == QueryTabNameValidationError.InvalidCharacters;
    }

    private void HandleDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
            return;

        if (e.Key == Key.Enter)
        {
            if (ReferenceEquals(FocusManager?.GetFocusedElement(), CancelButton))
                return;
            Submit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close(null);
        }
    }

    private bool Submit()
    {
        if (!QueryTabNamePolicy.TryNormalize(TabNameInput.Text, out var normalized, out _))
            return false;

        Close(normalized);
        return true;
    }
}
