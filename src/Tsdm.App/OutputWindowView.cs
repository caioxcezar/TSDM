using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Output tool window with selectable channel stream, Clear All, and Word Wrap
/// (SH-002 §6, DLG-010 §5).</summary>
internal sealed class OutputWindowView : DockPanel
{
    private const string ClearIconData = "M3,4 H13 M5,4 V12.5 H11 V4 M6.5,2.5 H9.5 M7,6.5 V10.5 M9,6.5 V10.5";
    private const string WordWrapIconData = "M2.5,4 H13.5 M2.5,8 H11 C12.5,8 13.5,9 13.5,10.25 C13.5,11.5 12.5,12.5 11,12.5 H8.5 M10,10.8 L8.2,12.5 L10,14.2 M2.5,12.5 H6";

    private readonly Localizer _language;
    private readonly OutputLogStore _store;
    private readonly SettingsStore? _settings;
    private readonly ComboBox _channelSelector;
    private readonly Button _clearButton;
    private readonly ToggleButton _wordWrapButton;
    private readonly OutputLogEditor _editor;
    private readonly List<ChannelOption> _channelOptions = [];
    private bool _syncingSelector;

    public OutputWindowView(Localizer language, OutputLogStore store, SettingsStore? settings = null)
    {
        _language = language;
        _store = store;
        _settings = settings;

        Name = "OutputWindowView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "Output"));

        var toolbarBorder = new Border { Classes = { "toolbar" } };
        var toolbarPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(6, 3),
            VerticalAlignment = VerticalAlignment.Center
        };

        var showFromLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        showFromLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "OutputShowFromLabel"));
        toolbarPanel.Children.Add(showFromLabel);

        _channelSelector = new ComboBox
        {
            Name = "OutputChannelSelector",
            MinWidth = 220,
            VerticalAlignment = VerticalAlignment.Center
        };
        _channelSelector.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OutputChannelSelectorName"));
        _channelSelector.SelectionChanged += OnChannelSelectorChanged;
        toolbarPanel.Children.Add(_channelSelector);

        toolbarPanel.Children.Add(CreateSeparator());

        _clearButton = new Button
        {
            Name = "OutputClearButton",
            Classes = { "toolButton" },
            Content = CreateToolbarIcon(ClearIconData)
        };
        _clearButton.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "OutputClearAll"));
        _clearButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OutputClearAll"));
        _clearButton.Click += (_, _) => _store.ClearActiveChannel();
        toolbarPanel.Children.Add(_clearButton);

        _wordWrapButton = new ToggleButton
        {
            Name = "OutputWordWrapButton",
            Classes = { "toolButton" },
            Content = CreateToolbarIcon(WordWrapIconData),
            IsChecked = false
        };
        _wordWrapButton.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "OutputWordWrapTooltip"));
        _wordWrapButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OutputWordWrapTooltip"));
        toolbarPanel.Children.Add(_wordWrapButton);

        toolbarBorder.Child = toolbarPanel;
        DockPanel.SetDock(toolbarBorder, Avalonia.Controls.Dock.Top);
        Children.Add(toolbarBorder);

        _editor = new OutputLogEditor();
        _editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OutputLogName"));
        _editor.ContextMenu = BuildContextMenu();
        _wordWrapButton.IsCheckedChanged += (_, _) => _editor.WordWrap = _wordWrapButton.IsChecked == true;
        Children.Add(_editor);

        _store.ChannelRegistered += OnChannelRegistered;
        _store.EntryAppended += OnEntryAppended;
        _store.ChannelCleared += OnChannelCleared;
        _store.ActiveChannelChanged += OnActiveChannelChanged;

        if (_settings != null)
            _settings.Changed += OnSettingsChanged;

        AttachedToVisualTree += (_, _) =>
        {
            _language.PropertyChanged += OnLanguageChanged;
            ApplyFontsAndColors();
        };
        DetachedFromVisualTree += (_, _) => _language.PropertyChanged -= OnLanguageChanged;
        ActualThemeVariantChanged += (_, _) => ApplyFontsAndColors();

        RebuildChannelOptions();
        LoadActiveChannelText();
        ApplyFontsAndColors();
    }

    internal ComboBox ChannelSelector => _channelSelector;
    internal TextEditor Editor => _editor;
    internal Button ClearButton => _clearButton;
    internal ToggleButton WordWrapButton => _wordWrapButton;
    internal string SelectedChannelId => _store.ActiveChannelId;

    internal void FocusLog() => _editor.TextArea.Focus();

    private void OnChannelSelectorChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelector)
            return;
        if (_channelSelector.SelectedItem is ChannelOption option)
            _store.SelectChannel(option.Id);
    }

    private void OnChannelRegistered(object? sender, OutputChannelDescriptor descriptor) =>
        RunOnUiThread(RebuildChannelOptions);

    private void OnActiveChannelChanged(object? sender, string channelId) =>
        RunOnUiThread(() =>
        {
            SyncSelectedChannel(channelId);
            LoadActiveChannelText();
        });

    private void OnChannelCleared(object? sender, string channelId) =>
        RunOnUiThread(() =>
        {
            if (string.Equals(channelId, _store.ActiveChannelId, StringComparison.OrdinalIgnoreCase))
                _editor.ClearLog();
        });

    private void OnEntryAppended(object? sender, OutputEntryAppendedEventArgs e) =>
        RunOnUiThread(() =>
        {
            if (!string.Equals(e.ChannelId, _store.ActiveChannelId, StringComparison.OrdinalIgnoreCase))
                return;

            if (e.Trimmed)
            {
                LoadActiveChannelText();
                return;
            }

            _editor.AppendEntry(e.Entry);
        });

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e) =>
        RebuildChannelOptions();

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (key != null && !key.StartsWith(FontsAndColorsCatalog.SettingPrefix, StringComparison.Ordinal))
            return;
        RunOnUiThread(ApplyFontsAndColors);
    }

    private void RebuildChannelOptions()
    {
        _syncingSelector = true;
        try
        {
            _channelOptions.Clear();
            foreach (var descriptor in _store.GetChannels())
            {
                var label = descriptor.LabelKey != null
                    ? _language[descriptor.LabelKey]
                    : descriptor.FallbackLabel;
                _channelOptions.Add(new ChannelOption(descriptor.Id, label));
            }
            _channelSelector.ItemsSource = _channelOptions.ToArray();
            SyncSelectedChannel(_store.ActiveChannelId);
        }
        finally
        {
            _syncingSelector = false;
        }
    }

    private void SyncSelectedChannel(string channelId)
    {
        _syncingSelector = true;
        try
        {
            var match = _channelOptions.FirstOrDefault(o =>
                string.Equals(o.Id, channelId, StringComparison.OrdinalIgnoreCase));
            if (match != null)
                _channelSelector.SelectedItem = match;
        }
        finally
        {
            _syncingSelector = false;
        }
    }

    private void LoadActiveChannelText()
    {
        var entries = _store.GetEntries(_store.ActiveChannelId);
        _editor.SetEntries(entries);
    }

    private void ApplyFontsAndColors()
    {
        var category = FontsAndColorsCatalog.OutputWindow;
        var points = FontsAndColorsCatalog.GetEffectiveFontSize(_settings, category);
        _editor.FontSize = FontsAndColorsCatalog.PointsToDips(points);

        if (FontsAndColorsCatalog.GetCustomFontFamily(_settings, category) is { } customFamily)
            _editor.FontFamily = new FontFamily(customFamily);
        else
            _editor.ClearValue(TemplatedControl.FontFamilyProperty);

        var themeName = ActualThemeVariant == ThemeVariant.Dark ? "Dark" : "Light";

        var plainOverride = FontsAndColorsCatalog.GetColorOverride(_settings, category.Id, themeName, "PlainText");
        if (TryParseBrush(plainOverride?.Foreground, out var plainFg))
            _editor.Foreground = plainFg;
        else
            _editor.ClearValue(TemplatedControl.ForegroundProperty);

        if (TryParseBrush(plainOverride?.Background, out var plainBg))
            _editor.Background = plainBg;
        else
            _editor.ClearValue(TemplatedControl.BackgroundProperty);

        _editor.FontWeight = plainOverride?.Bold == true ? FontWeight.Bold : FontWeight.Normal;

        var selectedOverride = FontsAndColorsCatalog.GetColorOverride(_settings, category.Id, themeName, "SelectedText");
        if (TryParseBrush(selectedOverride?.Background, out var selBg))
            _editor.TextArea.SelectionBrush = selBg;
        else
            _editor.TextArea.ClearValue(AvaloniaEdit.Editing.TextArea.SelectionBrushProperty);

        var errorOverride = FontsAndColorsCatalog.GetColorOverride(_settings, category.Id, themeName, "Error");
        _editor.CustomErrorBrush = TryParseBrush(errorOverride?.Foreground, out var errFg) ? errFg : null;
        _editor.ErrorBold = errorOverride?.Bold == true;
        _editor.TextArea.TextView.Redraw();
    }

    private ContextMenu BuildContextMenu()
    {
        var copyItem = new MenuItem();
        copyItem.Bind(HeaderedSelectingItemsControl.HeaderProperty, LocExtension.Bind(_language, "Copy"));
        copyItem.Click += (_, _) => _editor.Copy();

        var selectAllItem = new MenuItem();
        selectAllItem.Bind(HeaderedSelectingItemsControl.HeaderProperty, LocExtension.Bind(_language, "SelectAll"));
        selectAllItem.Click += (_, _) => _editor.SelectAll();

        var clearItem = new MenuItem();
        clearItem.Bind(HeaderedSelectingItemsControl.HeaderProperty, LocExtension.Bind(_language, "OutputClearAll"));
        clearItem.Click += (_, _) => _store.ClearActiveChannel();

        var wordWrapItem = new MenuItem { ToggleType = MenuItemToggleType.CheckBox };
        wordWrapItem.Bind(HeaderedSelectingItemsControl.HeaderProperty, LocExtension.Bind(_language, "OutputWordWrap"));
        wordWrapItem.Click += (_, _) => _wordWrapButton.IsChecked = !(_wordWrapButton.IsChecked == true);

        var menu = new ContextMenu
        {
            Items =
            {
                copyItem,
                selectAllItem,
                new Separator(),
                clearItem,
                wordWrapItem
            }
        };
        menu.Opening += (_, _) =>
        {
            copyItem.IsEnabled = _editor.SelectionLength > 0;
            selectAllItem.IsEnabled = _editor.Document.TextLength > 0;
            wordWrapItem.IsChecked = _wordWrapButton.IsChecked == true;
        };
        return menu;
    }

    private static Border CreateSeparator()
    {
        var separator = new Border
        {
            Width = 1,
            Height = 16,
            Margin = new Thickness(2, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        separator.Bind(Border.BackgroundProperty, new DynamicResourceExtension("BorderBrush"));
        return separator;
    }

    private static Avalonia.Controls.Shapes.Path CreateToolbarIcon(string geometry)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(geometry),
            Width = 16,
            Height = 16,
            StrokeThickness = 1.3,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }

    private static bool TryParseBrush(string? hex, out IBrush? brush)
    {
        if (!string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var color))
        {
            brush = new SolidColorBrush(color);
            return true;
        }
        brush = null;
        return false;
    }

    private static void RunOnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }

    private sealed record ChannelOption(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class OutputLogEditor : TextEditor
    {
        public static readonly StyledProperty<IBrush?> DefaultErrorBrushProperty =
            AvaloniaProperty.Register<OutputLogEditor, IBrush?>(nameof(DefaultErrorBrush));

        private readonly HashSet<int> _errorLines = [];

        public OutputLogEditor()
        {
            Name = "OutputLogEditor";
            IsReadOnly = true;
            WordWrap = false;
            Classes.Add("messagesText");
            this.Bind(DefaultErrorBrushProperty, new DynamicResourceExtension("QueryMessageErrorBrush"));
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            TextArea.TextView.LineTransformers.Add(new ErrorLineColorizer(this));
        }

        protected override Type StyleKeyOverride => typeof(TextEditor);

        public IBrush? DefaultErrorBrush
        {
            get => GetValue(DefaultErrorBrushProperty);
            set => SetValue(DefaultErrorBrushProperty, value);
        }

        public IBrush? CustomErrorBrush { get; set; }
        public bool ErrorBold { get; set; }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == DefaultErrorBrushProperty)
                TextArea.TextView.Redraw();
        }

        public void ClearLog()
        {
            _errorLines.Clear();
            Text = string.Empty;
        }

        public void SetEntries(IReadOnlyList<OutputLogEntry> entries)
        {
            _errorLines.Clear();
            if (entries.Count == 0)
            {
                Text = string.Empty;
                return;
            }

            var builder = new System.Text.StringBuilder();
            int currentLine = 1;
            foreach (var entry in entries)
            {
                var lineCount = CountLines(entry.Text);
                if (entry.IsError)
                {
                    for (int i = 0; i < lineCount; i++)
                        _errorLines.Add(currentLine + i);
                }
                builder.Append(entry.Text);
                builder.Append('\n');
                currentLine += lineCount;
            }

            Text = builder.ToString();
            ScrollToBottom();
        }

        public void AppendEntry(OutputLogEntry entry)
        {
            var wasAtEnd = CaretOffset >= Document.TextLength;
            var startLine = Document.LineCount;
            if (Document.TextLength == 0)
                startLine = 1;

            var lineCount = CountLines(entry.Text);
            if (entry.IsError)
            {
                for (int i = 0; i < lineCount; i++)
                    _errorLines.Add(startLine + i);
            }

            AppendText(entry.Text + "\n");
            if (wasAtEnd)
                ScrollToBottom();
        }

        private void ScrollToBottom()
        {
            CaretOffset = Document.TextLength;
            TextArea.Caret.BringCaretToView();
        }

        internal bool IsErrorLine(int lineNumber) => _errorLines.Contains(lineNumber);

        internal IBrush? ResolveErrorBrush() => CustomErrorBrush ?? DefaultErrorBrush;

        private static int CountLines(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 1;
            int count = 1;
            foreach (var c in text)
            {
                if (c == '\n')
                    count++;
            }
            return count;
        }

        private sealed class ErrorLineColorizer(OutputLogEditor editor) : DocumentColorizingTransformer
        {
            protected override void ColorizeLine(DocumentLine line)
            {
                if (line.Length == 0 || !editor.IsErrorLine(line.LineNumber))
                    return;

                var brush = editor.ResolveErrorBrush();
                var bold = editor.ErrorBold;
                ChangeLinePart(line.Offset, line.EndOffset, element =>
                {
                    if (brush != null)
                        element.TextRunProperties.SetForegroundBrush(brush);
                    if (bold)
                    {
                        var typeface = element.TextRunProperties.Typeface;
                        element.TextRunProperties.SetTypeface(new Typeface(typeface.FontFamily, typeface.Style, FontWeight.Bold));
                    }
                });
            }
        }
    }
}
