using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The Text Editor toolbar (QE-002 §7 Bookmarks 5, View ▸ Toolbars ▸ Text Editor):
/// Toggle, Previous, Next, Clear bookmark buttons, plus Complete Word.</summary>
internal sealed class TextEditorToolbar : Border
{
    private const int TooltipDelay = 500;

    private static readonly Dictionary<string, string> IconGeometry = new(StringComparer.Ordinal)
    {
        ["ToggleBookmark"] = "M4,2.5 H12 V13.5 L8,10.5 L4,13.5 Z",
        ["PreviousBookmark"] = "M4,3 H11 V13 L7.5,10.5 L4,13 Z M14,5 L11.5,8 L14,11",
        ["NextBookmark"] = "M5,3 H12 V13 L8.5,10.5 L5,13 Z M2,5 L4.5,8 L2,11",
        ["ClearBookmarks"] = "M3,2.5 H10.5 V12.5 L6.75,9.7 L3,12.5 Z M9.5,9.5 L14,14 M14,9.5 L9.5,14",
        ["CompleteWord"] = "M2,4 H10 M2,8 H8 M2,12 H12 M10.5,6.5 L13.5,9.5 L10.5,12.5"
    };

    private static readonly (string Command, string LabelKey, string? FallbackShortcut, bool StartsGroup)[] Buttons =
    [
        ("ToggleBookmark", "ToggleBookmark", "Ctrl+K, Ctrl+K", false),
        ("PreviousBookmark", "PreviousBookmark", "Ctrl+K, Ctrl+P", false),
        ("NextBookmark", "NextBookmark", "Ctrl+K, Ctrl+N", false),
        ("ClearBookmarks", "ClearBookmarks", "Ctrl+K, Ctrl+L", false),
        ("CompleteWord", "CompleteWord", "Ctrl+Space", true)
    ];

    protected override Type StyleKeyOverride => typeof(Border);

    private readonly Localizer _language;
    private readonly SettingsStore? _settings;
    private readonly KeyBindingMap? _keyMap;
    private readonly Action<bool> _onVisibilityChanged;
    private readonly List<(Button Button, string Command, string LabelKey, string? FallbackShortcut)> _buttons = [];

    public TextEditorToolbar(
        Localizer language,
        CommandRegistry commands,
        SettingsStore? settings,
        IEnumerable<MenuItem> visibilityItems,
        Action<bool> onVisibilityChanged,
        KeyBindingMap? keyMap = null)
    {
        _language = language;
        _settings = settings;
        _onVisibilityChanged = onVisibilityChanged;
        _keyMap = keyMap;

        Name = "TextEditorToolbarHost";
        Classes.Add("textEditorToolbar");
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TextEditorToolbar"));

        var strip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(4, 2)
        };

        foreach (var (command, labelKey, shortcut, startsGroup) in Buttons)
        {
            if (startsGroup)
            {
                var sep = new Border();
                sep.Classes.Add("toolbarSeparator");
                strip.Children.Add(sep);
            }

            var button = new Button
            {
                Name = $"TextEditor_{command}",
                Content = CreateIcon(command),
                Command = commands[command],
                Classes = { "standardToolButton" }
            };
            ToolTip.SetShowDelay(button, TooltipDelay);
            strip.Children.Add(button);
            _buttons.Add((button, command, labelKey, shortcut));
        }

        Child = strip;
        ContextMenu = new ContextMenu();
        foreach (var item in visibilityItems)
            ContextMenu.Items.Add(item);

        UpdateTexts();

        var initialVisible = settings?.Get(SettingsStore.ShowTextEditorToolbar)
            ?? SettingsStore.ShowTextEditorToolbar.DefaultValue;
        SetVisible(initialVisible);

        commands.Global.Register("TextEditorToolbar", () =>
        {
            var next = !IsVisible;
            SetVisible(next);
            SaveVisibility(next);
        });

        if (_keyMap != null)
            _keyMap.Changed += KeyMapChanged;
        AttachedToVisualTree += (_, _) =>
        {
            _language.PropertyChanged += LanguageChanged;
            if (_keyMap != null)
            {
                _keyMap.Changed -= KeyMapChanged;
                _keyMap.Changed += KeyMapChanged;
                UpdateTexts();
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _language.PropertyChanged -= LanguageChanged;
            if (_keyMap != null)
                _keyMap.Changed -= KeyMapChanged;
        };
    }

    internal void ResetLayout() => ApplyLayout(false);

    internal void ApplyLayout(bool visible)
    {
        SetVisible(visible);
        SaveVisibility(visible);
    }

    private void SetVisible(bool visible)
    {
        IsVisible = visible;
        _onVisibilityChanged(visible);
    }

    private void SaveVisibility(bool visible)
    {
        try
        {
            _settings?.Set(SettingsStore.ShowTextEditorToolbar, visible);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(_language.Format("ToolbarSettingsWriteError", ex.Message));
        }
    }

    private static Control CreateIcon(string command)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse(IconGeometry[command]),
            StrokeThickness = 1.3,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }

    private void KeyMapChanged(object? sender, EventArgs e) => UpdateTexts();

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Item[]")
            UpdateTexts();
    }

    private void UpdateTexts()
    {
        foreach (var (button, command, labelKey, shortcut) in _buttons)
        {
            var label = _language[labelKey];
            var tooltip = KeyStrokeAdapter.FormatToolbarTooltip(_language, _keyMap, label, command, shortcut);
            ToolTip.SetTip(button, tooltip);
            AutomationProperties.SetName(button, label);
        }
    }
}
