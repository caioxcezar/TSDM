using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record AdvancedSaveOptionsResult(TextFileEncoding Encoding, LineEndingOption LineEnding);

/// <summary>Dialog for choosing file encoding and line endings (QE-001 §7 Saving 2).</summary>
internal sealed class AdvancedSaveOptionsDialog : Window
{
    private readonly ComboBox _encodingBox;
    private readonly ComboBox _lineEndingBox;

    internal AdvancedSaveOptionsDialog(Localizer language, TextFileFormat currentFormat)
    {
        Name = "AdvancedSaveOptionsDialog";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "AdvancedSaveOptionsTitle"));

        var encodings = TextEncodingCatalog.GetAvailableOptions().ToList();
        var selectedEncoding = TextEncodingCatalog.FindOrCreate(currentFormat.Encoding);
        if (!encodings.Contains(selectedEncoding))
            encodings.Insert(0, selectedEncoding);

        var encodingLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        encodingLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AdvancedSaveEncodingLabel"));

        _encodingBox = new ComboBox
        {
            Name = "EncodingComboBox",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = encodings.Select(option => new EncodingItem(option)).ToList()
        };
        _encodingBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AdvancedSaveEncodingName"));
        _encodingBox.SelectedIndex = Math.Max(0, encodings.IndexOf(selectedEncoding));

        var lineEndingItems = new List<LineEndingItem>
        {
            new(LineEndingOption.CurrentSetting, language["LineEndingCurrentSetting"]),
            new(LineEndingOption.CrLf, language["LineEndingWindows"]),
            new(LineEndingOption.Cr, language["LineEndingMacintosh"]),
            new(LineEndingOption.Lf, language["LineEndingUnix"])
        };

        var lineEndingLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        lineEndingLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AdvancedSaveLineEndingsLabel"));

        _lineEndingBox = new ComboBox
        {
            Name = "LineEndingsComboBox",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = lineEndingItems,
            SelectedIndex = 0
        };
        _lineEndingBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AdvancedSaveLineEndingsName"));

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 10
        };
        Grid.SetRow(encodingLabel, 0);
        Grid.SetColumn(encodingLabel, 0);
        Grid.SetRow(_encodingBox, 0);
        Grid.SetColumn(_encodingBox, 1);
        Grid.SetRow(lineEndingLabel, 1);
        Grid.SetColumn(lineEndingLabel, 0);
        Grid.SetRow(_lineEndingBox, 1);
        Grid.SetColumn(_lineEndingBox, 1);
        grid.Children.Add(encodingLabel);
        grid.Children.Add(_encodingBox);
        grid.Children.Add(lineEndingLabel);
        grid.Children.Add(_lineEndingBox);

        var ok = new Button
        {
            Name = "OkButton",
            MinWidth = 84,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        ok.Classes.Add("accent");
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        ok.Click += (_, _) =>
        {
            var chosenEncoding = (_encodingBox.SelectedItem as EncodingItem)?.Option.Encoding ?? currentFormat.Encoding;
            var chosenLineEnding = (_lineEndingBox.SelectedItem as LineEndingItem)?.Option ?? LineEndingOption.CurrentSetting;
            Close(new AdvancedSaveOptionsResult(chosenEncoding, chosenLineEnding));
        };

        var cancel = new Button
        {
            Name = "CancelButton",
            MinWidth = 84,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(null);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { ok, cancel }
        };

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 16,
            Children = { grid, actions }
        };
    }

    private sealed record EncodingItem(TextEncodingOption Option)
    {
        public override string ToString() => Option.DisplayName;
    }

    private sealed record LineEndingItem(LineEndingOption Option, string Label)
    {
        public override string ToString() => Label;
    }
}
