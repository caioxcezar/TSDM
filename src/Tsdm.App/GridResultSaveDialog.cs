using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Export controls that Avalonia's native storage picker cannot host (RS-002 §4).</summary>
internal sealed class GridResultSaveDialog : Window
{
    private static readonly (GridResultFileType Type, string Label, string Extension)[] FileTypes =
    [
        (GridResultFileType.Csv, "GridExportCsv", "csv"),
        (GridResultFileType.Text, "GridExportText", "txt"),
        (GridResultFileType.Json, "GridExportJson", "json"),
        (GridResultFileType.Xml, "GridExportXml", "xml"),
        (GridResultFileType.Excel, "GridExportExcel", "xlsx"),
        (GridResultFileType.Markdown, "GridExportMarkdown", "md"),
        (GridResultFileType.AllFiles, "AllFiles", "")
    ];

    internal GridResultSaveDialog(Localizer language, GridResultFileType lastType, bool includeHeaders)
    {
        Name = "GridResultSaveDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "GridExportTitle"));
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;
        Width = 390;
        CanResize = false;
        ShowInTaskbar = false;

        var formats = new ComboBox { Name = "GridExportFileType", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (type, label, _) in FileTypes)
        {
            var item = new ComboBoxItem { Tag = type, IsEnabled = GridResultExport.CanWrite(type) };
            item.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, label));
            formats.Items.Add(item);
        }
        formats.SelectedIndex = GridResultExport.CanWrite(lastType)
            ? Array.FindIndex(FileTypes, fileType => fileType.Type == lastType)
            : 0;

        var headers = new CheckBox { Name = "GridExportHeaders", IsChecked = includeHeaders };
        headers.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GridExportHeaders"));

        var encodings = new ComboBox { Name = "GridExportEncoding", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (encoding, label) in new (GridResultEncoding, string)[]
        {
            (GridResultEncoding.Utf8, "GridExportUtf8"),
            (GridResultEncoding.Utf8Bom, "GridExportUtf8Bom"),
            (GridResultEncoding.Unicode, "GridExportUnicode"),
            (GridResultEncoding.Ansi, "GridExportAnsi")
        })
        {
            var item = new ComboBoxItem { Tag = encoding };
            item.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, label));
            encodings.Items.Add(item);
        }
        encodings.SelectedIndex = 0;
        formats.SelectionChanged += (_, _) => UpdateOptions();
        UpdateOptions();

        void UpdateOptions()
        {
            var type = (formats.SelectedItem as ComboBoxItem)?.Tag;
            headers.IsEnabled = type is not (GridResultFileType.Json or GridResultFileType.Xml);
            encodings.IsEnabled = type is not GridResultFileType.Excel;
        }

        var next = new Button { Name = "GridExportChooseFile", IsDefault = true, Classes = { "accent" } };
        next.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GridExportChooseFile"));
        next.Click += (_, _) =>
        {
            if (formats.SelectedItem is ComboBoxItem { Tag: GridResultFileType fileType } &&
                GridResultExport.CanWrite(fileType) &&
                encodings.SelectedItem is ComboBoxItem { Tag: GridResultEncoding encoding })
                Close(new GridResultSaveOptions(fileType, headers.IsChecked == true, encoding));
        };
        var cancel = new Button { IsCancel = true };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "QueryOptionsCancel"));
        cancel.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                Field("GridExportFileType", formats),
                Field("GridExportEncoding", encodings),
                headers,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { next, cancel }
                }
            }
        };

        Control Field(string label, Control control)
        {
            var caption = new TextBlock();
            caption.Bind(TextBlock.TextProperty, LocExtension.Bind(language, label));
            control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, label));
            return new StackPanel { Spacing = 4, Children = { caption, control } };
        }
    }

    internal static FilePickerSaveOptions PickerOptions(Localizer language, GridResultFileType type)
    {
        var (_, label, extension) = Array.Find(FileTypes, fileType => fileType.Type == type);
        return new FilePickerSaveOptions
        {
            Title = language["GridExportTitle"],
            SuggestedFileName = language["GridExportFileName"] + (extension.Length > 0 ? "." + extension : ".csv"),
            DefaultExtension = extension.Length > 0 ? extension : null,
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType(language[label]) { Patterns = [extension.Length > 0 ? "*." + extension : "*"] }]
        };
    }
}
