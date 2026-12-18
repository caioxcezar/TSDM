using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Unified Options page for Environment ▸ Fonts and Colors (DLG-010 §5, §7).</summary>
internal sealed class FontsAndColorsView : UserControl
{
    private readonly Localizer _language;
    private readonly SettingsStore _settings;
    private readonly Action<Exception> _reportError;

    private readonly ComboBox _categoryCombo;
    private readonly TextBlock _themeCaption;
    private readonly ComboBox _fontCombo;
    private readonly ComboBox _sizeCombo;
    private readonly TextBox _itemSearchBox;
    private readonly StackPanel _rowsHost;
    private readonly Button _resetCategoryButton;
    private readonly Button _resetAllButton;

    private readonly CategoryItem[] _categoryItems;
    private readonly FontEntry[] _fontEntries;
    private FontsAndColorsCategory _selectedCategory = FontsAndColorsCatalog.TextEditor;
    private bool _updatingControls;

    public FontsAndColorsView(Localizer language, SettingsStore settings, Action<Exception> reportError)
    {
        _language = language;
        _settings = settings;
        _reportError = reportError;

        Classes.Add("fontsColorsPage");

        _categoryItems = FontsAndColorsCatalog.Categories
            .Select(category => new CategoryItem(category, language[category.LabelKey]))
            .ToArray();

        _categoryCombo = new ComboBox
        {
            Name = "FontsColorsCategoryCombo",
            Width = 290,
            ItemsSource = _categoryItems,
            SelectedIndex = 0
        };
        _categoryCombo.SetValue(AutomationProperties.NameProperty, language["FontsColorsShowSettingsFor"]);
        _categoryCombo.SelectionChanged += (_, _) =>
        {
            if (_updatingControls || _categoryCombo.SelectedItem is not CategoryItem item)
                return;
            _selectedCategory = item.Category;
            RefreshFromSettings();
        };

        _themeCaption = new TextBlock
        {
            Name = "FontsColorsThemeCaption",
            Classes = { "optionsSettingDescription" }
        };

        _fontEntries = BuildFontEntries();
        _fontCombo = new ComboBox
        {
            Name = "FontsColorsFontCombo",
            Width = 290,
            ItemsSource = _fontEntries
        };
        _fontCombo.SetValue(AutomationProperties.NameProperty, language["FontsColorsFont"]);
        _fontCombo.SelectionChanged += (_, _) =>
        {
            if (_updatingControls || _fontCombo.SelectedItem is not FontEntry entry)
                return;
            TryWrite(() => FontsAndColorsCatalog.SetFontFamily(_settings, _selectedCategory, entry.FamilyName));
            RefreshRowsAndButtons();
        };

        _sizeCombo = new ComboBox
        {
            Name = "FontsColorsSizeCombo",
            Width = 120,
            ItemsSource = FontsAndColorsCatalog.FontSizes
        };
        _sizeCombo.SetValue(AutomationProperties.NameProperty, language["FontsColorsSize"]);
        _sizeCombo.SelectionChanged += (_, _) =>
        {
            if (_updatingControls || _sizeCombo.SelectedItem is not int size)
                return;
            TryWrite(() => FontsAndColorsCatalog.SetFontSize(_settings, _selectedCategory, size));
            RefreshRowsAndButtons();
        };

        _itemSearchBox = new TextBox
        {
            Name = "FontsColorsItemSearchBox",
            Width = 290,
            HorizontalAlignment = HorizontalAlignment.Left,
            PlaceholderText = language["FontsColorsSearchItems"]
        };
        _itemSearchBox.SetValue(AutomationProperties.NameProperty, language["FontsColorsDisplayItems"]);
        _itemSearchBox.TextChanged += (_, _) => RebuildRows();

        _rowsHost = new StackPanel
        {
            Name = "FontsColorsRowsHost",
            Spacing = 0
        };

        var headerRow = new Border
        {
            Classes = { "fontsColorsTableHeader" },
            Padding = new Thickness(8, 6),
            Child = BuildTableHeaderGrid()
        };

        var tableBorder = new Border
        {
            Classes = { "fontsColorsTable" },
            Child = new StackPanel
            {
                Children =
                {
                    headerRow,
                    _rowsHost
                }
            }
        };

        _resetCategoryButton = new Button
        {
            Name = "ResetCategoryDefaultsButton",
            Content = language["FontsColorsResetCategory"]
        };
        _resetCategoryButton.SetValue(AutomationProperties.NameProperty, language["FontsColorsResetCategory"]);
        _resetCategoryButton.Click += (_, _) =>
        {
            TryWrite(() => FontsAndColorsCatalog.ResetCategory(_settings, _selectedCategory, CurrentThemeName));
            RefreshFromSettings();
        };

        _resetAllButton = new Button
        {
            Name = "ResetAllCategoriesDefaultsButton",
            Content = language["FontsColorsResetAllCategories"]
        };
        _resetAllButton.SetValue(AutomationProperties.NameProperty, language["FontsColorsResetAllCategories"]);
        _resetAllButton.Click += (_, _) =>
        {
            TryWrite(() => FontsAndColorsCatalog.ResetAllCategories(_settings, CurrentThemeName));
            RefreshFromSettings();
        };

        var controlsLayout = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                BuildLabeledControl("FontsColorsShowSettingsFor", _categoryCombo),
                _themeCaption,
                new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    ItemSpacing = 16,
                    LineSpacing = 8,
                    Children =
                    {
                        BuildLabeledControl("FontsColorsFont", _fontCombo),
                        BuildLabeledControl("FontsColorsSize", _sizeCombo)
                    }
                },
                BuildLabeledControl("FontsColorsDisplayItems", _itemSearchBox),
                tableBorder,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(0, 4, 0, 0),
                    Children =
                    {
                        _resetCategoryButton,
                        _resetAllButton
                    }
                }
            }
        };

        Content = controlsLayout;
        ActualThemeVariantChanged += (_, _) => RefreshFromSettings();
        RefreshFromSettings();
    }

    internal ComboBox CategoryCombo => _categoryCombo;
    internal ComboBox FontCombo => _fontCombo;
    internal ComboBox SizeCombo => _sizeCombo;
    internal TextBox ItemSearchBox => _itemSearchBox;
    internal string ThemeCaptionText => _themeCaption.Text ?? string.Empty;
    internal Button ResetCategoryButton => _resetCategoryButton;
    internal Button ResetAllButton => _resetAllButton;
    // DLG-010: colors are stored per Light or Dark theme; a tinted theme edits its base's colors.
    internal string CurrentThemeName => ThemeCatalog.BaseName(ActualThemeVariant);

    internal void RefreshFromSettings()
    {
        _updatingControls = true;
        try
        {
            _themeCaption.Text = _language.Format("FontsColorsThemeCaption", CurrentThemeName);

            var fontFamily = FontsAndColorsCatalog.GetEffectiveFontFamily(_settings, _selectedCategory);
            var matchedFont = _fontEntries.FirstOrDefault(entry =>
                string.Equals(entry.FamilyName, fontFamily, StringComparison.OrdinalIgnoreCase));
            _fontCombo.SelectedItem = matchedFont ?? _fontEntries.FirstOrDefault();

            var fontSize = FontsAndColorsCatalog.GetEffectiveFontSize(_settings, _selectedCategory);
            _sizeCombo.SelectedItem = fontSize;
        }
        finally
        {
            _updatingControls = false;
        }

        RefreshRowsAndButtons();
    }

    private void RefreshRowsAndButtons()
    {
        RebuildRows();
        UpdateResetButtons();
    }

    private void UpdateResetButtons()
    {
        var theme = CurrentThemeName;
        _resetCategoryButton.IsEnabled = FontsAndColorsCatalog.IsCategoryModified(_settings, _selectedCategory, theme);
        _resetAllButton.IsEnabled = FontsAndColorsCatalog.IsAnyCategoryModified(_settings, theme);
    }

    private void RebuildRows()
    {
        _rowsHost.Children.Clear();
        var items = FontsAndColorsCatalog.FilterDisplayItems(_selectedCategory, _itemSearchBox.Text, key => _language[key]);
        if (items.Count == 0)
        {
            _rowsHost.Children.Add(new TextBlock
            {
                Classes = { "optionsMuted" },
                Margin = new Thickness(10, 12),
                Text = _language["OptionsNoMatchingSettings"]
            });
            return;
        }

        var theme = CurrentThemeName;
        var fontFamily = ResolvePreviewFontFamily();
        var fontSizeDips = FontsAndColorsCatalog.PointsToDips(
            FontsAndColorsCatalog.GetEffectiveFontSize(_settings, _selectedCategory));

        foreach (var item in items)
            _rowsHost.Children.Add(BuildItemRow(item, theme, fontFamily, fontSizeDips));
    }

    private Control BuildItemRow(FontsAndColorsDisplayItem item, string theme, FontFamily fontFamily, double fontSizeDips)
    {
        var label = _language[item.LabelKey];
        var currentOverride = FontsAndColorsCatalog.GetColorOverride(_settings, _selectedCategory.Id, theme, item.Key);

        var defaultFg = ResolveDefaultBrush(item.DefaultForegroundResourceKey, "TextBrush");
        var defaultBg = ResolveDefaultBrush(item.DefaultBackgroundResourceKey, "SurfaceBrush");

        var effectiveFg = ParseBrush(currentOverride?.Foreground) ?? defaultFg;
        var effectiveBg = ParseBrush(currentOverride?.Background) ?? defaultBg;
        var isBold = currentOverride?.Bold == true;

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("170, 92, 92, 96, *")
        };

        var nameText = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(nameText, 0);
        grid.Children.Add(nameText);

        if (item.SupportsForeground)
        {
            var fgPicker = BuildColorPickerButton(
                $"Fg_{item.Key}",
                _language.Format("FontsColorsForegroundFor", label),
                effectiveFg,
                currentOverride?.Foreground,
                isLinkedToDefault: string.IsNullOrWhiteSpace(currentOverride?.Foreground),
                hex => UpdateItemColor(item.Key, foreground: hex, updateForeground: true));
            Grid.SetColumn(fgPicker, 1);
            grid.Children.Add(fgPicker);
        }

        if (item.SupportsBackground)
        {
            var bgPicker = BuildColorPickerButton(
                $"Bg_{item.Key}",
                _language.Format("FontsColorsBackgroundFor", label),
                effectiveBg,
                currentOverride?.Background,
                isLinkedToDefault: string.IsNullOrWhiteSpace(currentOverride?.Background),
                hex => UpdateItemColor(item.Key, background: hex, updateBackground: true));
            Grid.SetColumn(bgPicker, 2);
            grid.Children.Add(bgPicker);
        }

        if (item.SupportsBold)
        {
            var styleItems = new[]
            {
                new FontStyleItem(false, _language["FontsColorsStyleNone"]),
                new FontStyleItem(true, _language["FontsColorsStyleBold"])
            };
            var styleCombo = new ComboBox
            {
                Name = $"Style_{item.Key}",
                Width = 84,
                VerticalAlignment = VerticalAlignment.Center,
                ItemsSource = styleItems,
                SelectedIndex = isBold ? 1 : 0
            };
            styleCombo.SetValue(AutomationProperties.NameProperty, _language.Format("FontsColorsFontStyleFor", label));
            styleCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingControls || styleCombo.SelectedItem is not FontStyleItem selected)
                    return;
                UpdateItemColor(item.Key, bold: selected.IsBold ? true : null, updateBold: true);
            };
            Grid.SetColumn(styleCombo, 3);
            grid.Children.Add(styleCombo);
        }

        var previewText = new TextBlock
        {
            Text = FontsAndColorsCatalog.PreviewSampleText,
            FontFamily = fontFamily,
            FontSize = fontSizeDips,
            FontWeight = isBold ? FontWeight.Bold : FontWeight.Normal,
            Foreground = effectiveFg,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var previewCell = new Border
        {
            Name = $"Preview_{item.Key}",
            Classes = { "fontsColorsPreview" },
            Background = effectiveBg,
            Padding = new Thickness(8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = previewText
        };
        Grid.SetColumn(previewCell, 4);
        grid.Children.Add(previewCell);

        return new Border
        {
            Classes = { "fontsColorsRow" },
            Padding = new Thickness(8, 5),
            Child = grid
        };
    }

    private Control BuildColorPickerButton(
        string controlName,
        string accessibleName,
        IBrush? effectiveBrush,
        string? customHex,
        bool isLinkedToDefault,
        Action<string?> onColorSelected)
    {
        var swatch = new Border
        {
            Classes = { "fontsColorsSwatch" },
            Background = effectiveBrush
        };

        var buttonContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                swatch,
                new TextBlock
                {
                    Text = "▾",
                    Classes = { "fontsColorsChevron" },
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };

        var button = new Button
        {
            Name = controlName,
            Classes = { "fontsColorsPickerButton" },
            Content = buttonContent,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(6, 3)
        };
        button.SetValue(AutomationProperties.NameProperty, accessibleName);

        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        flyout.Content = BuildColorPickerFlyoutContent(controlName, customHex, hex =>
        {
            flyout.Hide();
            onColorSelected(hex);
        });
        button.Flyout = flyout;

        if (!isLinkedToDefault)
            return button;

        var container = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { button }
        };

        var defaultIndicator = new TextBlock
        {
            Text = "∞",
            Classes = { "optionsMuted", "fontsColorsLinkIndicator" },
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(defaultIndicator, _language["FontsColorsDefaultColor"]);
        container.Children.Add(defaultIndicator);
        return container;
    }

    private Control BuildColorPickerFlyoutContent(string controlName, string? currentHex, Action<string?> apply)
    {
        var defaultButton = new Button
        {
            Name = $"{controlName}_Default",
            Content = _language["FontsColorsDefaultColor"],
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        defaultButton.SetValue(AutomationProperties.NameProperty, _language["FontsColorsDefaultColor"]);
        defaultButton.Click += (_, _) => apply(null);

        var swatchesPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            MaxWidth = 190,
            ItemSpacing = 4,
            LineSpacing = 4
        };

        foreach (var swatch in FontsAndColorsCatalog.Swatches)
        {
            var colorName = _language[swatch.NameKey];
            var swatchButton = new Button
            {
                Name = $"{controlName}_Swatch_{swatch.Hex.TrimStart('#')}",
                Width = 28,
                Height = 22,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.Parse(swatch.Hex)),
                Classes = { "fontsColorsPaletteSwatch" }
            };
            swatchButton.SetValue(AutomationProperties.NameProperty, colorName);
            ToolTip.SetTip(swatchButton, $"{colorName} ({swatch.Hex})");
            var chosenHex = swatch.Hex;
            swatchButton.Click += (_, _) => apply(chosenHex);
            swatchesPanel.Children.Add(swatchButton);
        }

        var hexBox = new TextBox
        {
            Name = $"{controlName}_Hex",
            Width = 104,
            Text = currentHex ?? string.Empty,
            PlaceholderText = "#RRGGBB"
        };
        hexBox.SetValue(AutomationProperties.NameProperty, _language["FontsColorsCustomHex"]);

        var errorText = new TextBlock
        {
            Classes = { "optionsValidationError" },
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 190
        };

        var applyButton = new Button
        {
            Name = $"{controlName}_Apply",
            Content = _language["FontsColorsApply"]
        };
        applyButton.SetValue(AutomationProperties.NameProperty, _language["FontsColorsApply"]);
        applyButton.Click += (_, _) =>
        {
            if (FontsAndColorsCatalog.TryNormalizeHexColor(hexBox.Text, out var normalized))
            {
                errorText.IsVisible = false;
                apply(normalized);
            }
            else
            {
                errorText.Text = _language["FontsColorsInvalidHex"];
                errorText.IsVisible = true;
            }
        };

        return new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(4),
            Children =
            {
                defaultButton,
                swatchesPanel,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children = { hexBox, applyButton }
                },
                errorText
            }
        };
    }

    private void UpdateItemColor(
        string itemKey,
        string? foreground = null,
        bool updateForeground = false,
        string? background = null,
        bool updateBackground = false,
        bool? bold = null,
        bool updateBold = false)
    {
        var theme = CurrentThemeName;
        var existing = FontsAndColorsCatalog.GetColorOverride(_settings, _selectedCategory.Id, theme, itemKey)
            ?? new SyntaxColorOverride();

        var updated = new SyntaxColorOverride(
            Foreground: updateForeground ? foreground : existing.Foreground,
            Background: updateBackground ? background : existing.Background,
            Bold: updateBold ? bold : existing.Bold);

        TryWrite(() => FontsAndColorsCatalog.SetColorOverride(_settings, _selectedCategory.Id, theme, itemKey, updated));
        RefreshRowsAndButtons();
    }

    private Grid BuildTableHeaderGrid()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("170, 92, 92, 96, *")
        };

        AddHeader("FontsColorsColumnItem", 0);
        AddHeader("FontsColorsColumnForeground", 1);
        AddHeader("FontsColorsColumnBackground", 2);
        AddHeader("FontsColorsColumnFontStyle", 3);
        AddHeader("FontsColorsColumnPreview", 4);
        return grid;

        void AddHeader(string key, int column)
        {
            var text = new TextBlock
            {
                Classes = { "optionsSettingLabel" },
                Text = _language[key]
            };
            Grid.SetColumn(text, column);
            grid.Children.Add(text);
        }
    }

    private StackPanel BuildLabeledControl(string labelKey, Control control) =>
        new()
        {
            Spacing = 4,
            Children =
            {
                new TextBlock
                {
                    Classes = { "optionsSettingLabel" },
                    Text = _language[labelKey]
                },
                control
            }
        };

    private FontFamily ResolvePreviewFontFamily()
    {
        var custom = FontsAndColorsCatalog.GetCustomFontFamily(_settings, _selectedCategory);
        if (custom != null)
        {
            if (string.Equals(custom, FontsAndColorsCatalog.DefaultMonospaceFontFamily, StringComparison.OrdinalIgnoreCase) &&
                Application.Current?.TryGetResource("EditorFont", ActualThemeVariant, out var editorFont) == true &&
                editorFont is FontFamily embeddedMono)
                return embeddedMono;
            return new FontFamily(custom);
        }

        var resourceKey = string.Equals(_selectedCategory.DefaultFontFamily, FontsAndColorsCatalog.DefaultUiFontFamily, StringComparison.OrdinalIgnoreCase)
            ? "UiFont"
            : "EditorFont";
        if (Application.Current?.TryGetResource(resourceKey, ActualThemeVariant, out var value) == true &&
            value is FontFamily font)
            return font;

        return new FontFamily(_selectedCategory.DefaultFontFamily);
    }

    private IBrush? ResolveDefaultBrush(string? resourceKey, string fallbackKey)
    {
        var variant = ActualThemeVariant ?? ThemeVariant.Light;
        if (Application.Current is { } app)
        {
            if (resourceKey != null && TryResolveBrush(app, variant, resourceKey) is { } primary)
                return primary;
            if (TryResolveBrush(app, variant, fallbackKey) is { } fallback)
                return fallback;
        }
        return null;
    }

    private static IBrush? TryResolveBrush(IResourceHost host, ThemeVariant variant, string key)
    {
        for (ThemeVariant? current = variant; current != null; current = current.InheritVariant)
        {
            if (host.TryGetResource(key, current, out var value) && value is IBrush brush)
                return brush;
        }
        return null;
    }

    private static IBrush? ParseBrush(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var color)
            ? new SolidColorBrush(color).ToImmutable()
            : null;

    private static FontEntry[] BuildFontEntries()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            FontsAndColorsCatalog.DefaultMonospaceFontFamily,
            FontsAndColorsCatalog.DefaultUiFontFamily
        };

        if (FontManager.Current?.SystemFonts is { } systemFonts)
        {
            foreach (var family in systemFonts)
            {
                if (!string.IsNullOrWhiteSpace(family.Name))
                    names.Add(family.Name);
            }
        }

        return names
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(name => new FontEntry(name, IsLikelyMonospace(name)))
            .ToArray();
    }

    private static bool IsLikelyMonospace(string fontName) =>
        fontName.Contains("Mono", StringComparison.OrdinalIgnoreCase) ||
        fontName.Contains("Code", StringComparison.OrdinalIgnoreCase) ||
        fontName.Contains("Console", StringComparison.OrdinalIgnoreCase) ||
        fontName.Contains("Courier", StringComparison.OrdinalIgnoreCase) ||
        fontName.Contains("Fixed", StringComparison.OrdinalIgnoreCase);

    private void TryWrite(Action write)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _reportError(ex);
        }
    }

    private sealed record CategoryItem(FontsAndColorsCategory Category, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record FontEntry(string FamilyName, bool IsMonospace)
    {
        public override string ToString() => IsMonospace ? $"▤ {FamilyName}" : FamilyName;
    }

    private sealed record FontStyleItem(bool IsBold, string Label)
    {
        public override string ToString() => Label;
    }
}
