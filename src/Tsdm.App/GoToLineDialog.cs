using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal Go To Line dialog (QE-002 §7 Navigation): prompts for a 1-based line number
/// in <c>1..<see cref="MaxLine"/></c> and disables OK for out-of-range or non-numeric input.</summary>
internal sealed class GoToLineDialog : Window
{
    private readonly Localizer _language;
    private readonly TextBlock _prompt;

    public GoToLineDialog(Localizer language, int maxLine, int currentLine = 1)
    {
        ArgumentNullException.ThrowIfNull(language);
        _language = language;
        MaxLine = Math.Max(1, maxLine);
        var initialLine = Math.Clamp(currentLine, 1, MaxLine);

        Bind(TitleProperty, LocExtension.Bind(language, "GoToLineTitle"));
        Width = 300;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _prompt = new TextBlock { Name = "GoToLinePrompt" };
        LineNumberInput = new TextBox
        {
            Name = "LineNumber",
            Text = initialLine.ToString(CultureInfo.InvariantCulture)
        };
        UpdatePromptText();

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

        LineNumberInput.PropertyChanged += (_, args) =>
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
                _prompt,
                LineNumberInput,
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
            LineNumberInput.Focus();
            LineNumberInput.SelectAll();
        };
        language.PropertyChanged += OnLanguageChanged;
        Closed += (_, _) => language.PropertyChanged -= OnLanguageChanged;
    }

    public int MaxLine { get; }

    public TextBox LineNumberInput { get; }

    public Button OkButton { get; }

    public Button CancelButton { get; }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Item[]")
            UpdatePromptText();
    }

    private void UpdatePromptText()
    {
        var promptText = _language.Format("GoToLinePrompt", MaxLine.ToString(CultureInfo.InvariantCulture));
        _prompt.Text = promptText;
        AutomationProperties.SetName(LineNumberInput, promptText);
    }

    private void UpdateOkState() =>
        OkButton.IsEnabled = EditorNavigation.TryParseGoToLine(LineNumberInput.Text, MaxLine, out _);

    private void HandleDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
            return;

        if (e.Key == Key.Enter)
        {
            if (Submit())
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
        if (!EditorNavigation.TryParseGoToLine(LineNumberInput.Text, MaxLine, out var lineNumber))
            return false;

        Close(lineNumber);
        return true;
    }
}
