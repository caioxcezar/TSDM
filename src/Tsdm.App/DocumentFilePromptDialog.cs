using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Answer to a <see cref="DocumentFilePromptDialog"/>.</summary>
internal enum DocumentFilePromptChoice
{
    Cancel,
    Yes,
    No,
    SaveAs,
    Overwrite
}

/// <summary>Prompts raised by DLG-010 Environment ▸ Documents while opening or saving files (QE-001 §7 †):
/// inconsistent line endings on load, saving over a read-only file and text that needs Unicode.</summary>
internal sealed class DocumentFilePromptDialog : Window
{
    private readonly ComboBox? _lineEndings;

    private DocumentFilePromptDialog(Localizer language, string name, string titleKey, string message,
        string fileDisplayPath, IReadOnlyList<(string Name, string Key, DocumentFilePromptChoice Choice)> buttons,
        LineEndingStyle? lineEnding = null)
    {
        Name = name;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, titleKey));

        var content = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Name = "PromptPath",
            Text = fileDisplayPath,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold
        });
        content.Children.Add(new TextBlock { Name = "PromptMessage", Text = message, TextWrapping = TextWrapping.Wrap });

        if (lineEnding is { } initial)
        {
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AdvancedSaveLineEndingsLabel"));
            _lineEndings = new ComboBox
            {
                Name = "LineEndingsComboBox",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = new[]
                {
                    new LineEndingItem(LineEndingStyle.CrLf, language["LineEndingWindows"]),
                    new LineEndingItem(LineEndingStyle.Cr, language["LineEndingMacintosh"]),
                    new LineEndingItem(LineEndingStyle.Lf, language["LineEndingUnix"])
                },
                SelectedIndex = initial switch
                {
                    LineEndingStyle.CrLf => 0,
                    LineEndingStyle.Cr => 1,
                    _ => 2
                }
            };
            _lineEndings.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "LineEndingsChoiceName"));
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
            Grid.SetColumn(_lineEndings, 1);
            row.Children.Add(label);
            row.Children.Add(_lineEndings);
            content.Children.Add(row);
        }

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        for (var i = 0; i < buttons.Count; i++)
        {
            var (buttonName, key, choice) = buttons[i];
            var button = new Button
            {
                Name = buttonName,
                MinWidth = 80,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsDefault = i == 0,
                IsCancel = choice == DocumentFilePromptChoice.Cancel
                    || (choice == DocumentFilePromptChoice.No && !buttons.Any(b => b.Choice == DocumentFilePromptChoice.Cancel))
            };
            if (i == 0)
                button.Classes.Add("accent");
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            button.Click += (_, _) => Close(choice);
            actions.Children.Add(button);
        }
        content.Children.Add(actions);
        Content = content;
    }

    /// <summary>Line ending chosen in the inconsistent line endings prompt.</summary>
    internal LineEndingStyle SelectedLineEnding =>
        (_lineEndings?.SelectedItem as LineEndingItem)?.Style ?? LineEndingStyle.Lf;

    /// <summary>Mixed line endings on load: Yes converts to the selected style, No keeps the file as it is.</summary>
    internal static DocumentFilePromptDialog InconsistentLineEndings(Localizer language, string fileDisplayPath,
        LineEndingStyle suggested) =>
        new(language, "InconsistentLineEndingsDialog", "LineEndingsDialogTitle", language["LineEndingsPrompt"],
            fileDisplayPath,
            [
                ("Yes", "DialogYes", DocumentFilePromptChoice.Yes),
                ("No", "DialogNo", DocumentFilePromptChoice.No)
            ],
            suggested);

    /// <summary>Saving over a read-only file: Save As, Overwrite (adds write permission) or Cancel.</summary>
    internal static DocumentFilePromptDialog ReadOnlySave(Localizer language, string fileDisplayPath) =>
        new(language, "ReadOnlySaveDialog", "ReadOnlySaveTitle", language["ReadOnlySavePrompt"], fileDisplayPath,
            [
                ("SaveAs", "ReadOnlySaveAs", DocumentFilePromptChoice.SaveAs),
                ("Overwrite", "ReadOnlySaveOverwrite", DocumentFilePromptChoice.Overwrite),
                ("Cancel", "DialogCancel", DocumentFilePromptChoice.Cancel)
            ]);

    /// <summary>Text that the target encoding cannot hold: Yes saves as Unicode, No saves lossy, Cancel aborts.</summary>
    internal static DocumentFilePromptDialog UnicodeSave(Localizer language, string fileDisplayPath, TextFileEncoding encoding) =>
        new(language, "UnicodeSaveDialog", "UnicodeSaveTitle",
            language.Format("UnicodeSavePrompt", TextEncodingCatalog.FindOrCreate(encoding).DisplayName),
            fileDisplayPath,
            [
                ("Yes", "DialogYes", DocumentFilePromptChoice.Yes),
                ("No", "DialogNo", DocumentFilePromptChoice.No),
                ("Cancel", "DialogCancel", DocumentFilePromptChoice.Cancel)
            ]);

    private sealed record LineEndingItem(LineEndingStyle Style, string Label)
    {
        public override string ToString() => Label;
    }
}
