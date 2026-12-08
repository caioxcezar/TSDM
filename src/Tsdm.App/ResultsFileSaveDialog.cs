using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Encoding and line-ending controls for Results to File that Avalonia's native storage picker
/// cannot host (RS-003 §4, §7.4 †, §10 †).</summary>
internal sealed class ResultsFileSaveDialog : Window
{
    private static readonly (LineEndingStyle Style, string LabelKey)[] LineEndingChoices =
    [
        (LineEndingStyle.Lf, "LineEndingUnix"),
        (LineEndingStyle.CrLf, "LineEndingWindows"),
        (LineEndingStyle.Cr, "LineEndingMacintosh")
    ];

    internal ResultsFileSaveDialog(Localizer language, ResultsFileOptions? initial = null)
    {
        var current = initial ?? ResultsFileOptions.Default;

        Name = "ResultsFileSaveDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "SaveResultsTitle"));
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;
        Width = 440;
        CanResize = false;
        ShowInTaskbar = false;

        var encodings = TextEncodingCatalog.GetAvailableOptions().ToList();
        var selectedEncoding = TextEncodingCatalog.FindOrCreate(current.Encoding);
        if (!encodings.Contains(selectedEncoding))
            encodings.Insert(0, selectedEncoding);

        var encodingBox = new ComboBox
        {
            Name = "ResultsFileEncoding",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = encodings.Select(option => new EncodingItem(option)).ToList(),
            SelectedIndex = Math.Max(0, encodings.IndexOf(selectedEncoding))
        };

        var lineEndingBox = new ComboBox
        {
            Name = "ResultsFileLineEndings",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        foreach (var (style, labelKey) in LineEndingChoices)
        {
            var item = new ComboBoxItem { Tag = style };
            item.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, labelKey));
            lineEndingBox.Items.Add(item);
        }
        lineEndingBox.SelectedIndex = Math.Max(0, Array.FindIndex(LineEndingChoices, choice => choice.Style == current.LineEnding));

        var chooseFile = new Button
        {
            Name = "ResultsFileChooseFile",
            IsDefault = true,
            Classes = { "accent" }
        };
        chooseFile.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GridExportChooseFile"));
        chooseFile.Click += (_, _) =>
        {
            var encoding = (encodingBox.SelectedItem as EncodingItem)?.Option.Encoding ?? current.Encoding;
            var lineEnding = lineEndingBox.SelectedItem is ComboBoxItem { Tag: LineEndingStyle chosen }
                ? chosen
                : current.LineEnding;
            Close(new ResultsFileOptions(encoding, lineEnding));
        };

        var cancel = new Button
        {
            Name = "ResultsFileCancel",
            IsCancel = true
        };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                Field("AdvancedSaveEncodingLabel", "AdvancedSaveEncodingName", encodingBox),
                Field("AdvancedSaveLineEndingsLabel", "AdvancedSaveLineEndingsName", lineEndingBox),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { chooseFile, cancel }
                }
            }
        };

        Control Field(string labelKey, string accessibleNameKey, Control control)
        {
            var caption = new TextBlock();
            caption.Bind(TextBlock.TextProperty, LocExtension.Bind(language, labelKey));
            control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, accessibleNameKey));
            return new StackPanel { Spacing = 4, Children = { caption, control } };
        }
    }

    internal static FilePickerSaveOptions PickerOptions(Localizer language, int queryNumber, IStorageFolder? startFolder) =>
        new()
        {
            Title = language["SaveResultsTitle"],
            SuggestedFileName = language.Format("ResultsFileName", queryNumber),
            SuggestedStartLocation = startFolder,
            DefaultExtension = "rpt",
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType(language["ReportFiles"]) { Patterns = ["*.rpt"] },
                new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
            ]
        };

    private sealed record EncodingItem(TextEncodingOption Option)
    {
        public override string ToString() => Option.DisplayName;
    }
}
