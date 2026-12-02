using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Choose Name prompt shown when saving a new table (DLG-008 §7 New table 3, OQ-021 best guess): a text box
/// pre-filled with the designer's table name and OK/Cancel. Returns the trimmed name, or null on Cancel.</summary>
internal sealed class ChooseNameDialog : Window
{
    internal ChooseNameDialog(Localizer language, string initialName,
        string titleKey = "TableDesignerChooseNameTitle",
        string promptKey = "TableDesignerChooseNamePrompt",
        int maxLength = TableDesignerModel.MaxColumnNameLength)
    {
        ArgumentNullException.ThrowIfNull(language);
        Name = "ChooseNameDialog";
        Bind(TitleProperty, LocExtension.Bind(language, titleKey));
        Width = 340;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var prompt = new TextBlock { Name = "ChooseNamePrompt" };
        prompt.Bind(TextBlock.TextProperty, LocExtension.Bind(language, promptKey));
        NameInput = new TextBox
        {
            Name = "TableNameInput",
            Text = initialName,
            MaxLength = maxLength
        };
        NameInput.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, promptKey));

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

        var cancel = new Button
        {
            Name = "Cancel",
            MinWidth = 75,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(null);

        NameInput.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                UpdateOkState();
        };
        UpdateOkState();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                prompt,
                NameInput,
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
            if (e.Key == Key.Enter && Submit())
                e.Handled = true;
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close(null);
            }
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            NameInput.Focus();
            NameInput.SelectAll();
        };
    }

    internal TextBox NameInput { get; }

    internal Button OkButton { get; }

    private void UpdateOkState() => OkButton.IsEnabled = !string.IsNullOrWhiteSpace(NameInput.Text);

    private bool Submit()
    {
        var name = NameInput.Text?.Trim();
        if (string.IsNullOrEmpty(name))
            return false;
        Close(name);
        return true;
    }
}
