using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Modal Specify Values for Template Parameters dialog (P2-003 §4, §5, §7.4): one row per
/// distinct placeholder with read-only Parameter and Type and an editable Value pre-filled with the
/// default. OK returns the values by parameter name; Cancel returns null. With no parameters the
/// dialog shows "No template parameters found." and only OK.</summary>
internal sealed class TemplateParametersDialog : Window
{
    private static readonly Uri HelpUri = new("https://learn.microsoft.com/ssms/template/replace-template-parameters");
    private readonly IReadOnlyList<TemplateParameter> _parameters;
    private readonly List<TextBox> _valueBoxes = [];

    public TemplateParametersDialog(Localizer language, IReadOnlyList<TemplateParameter> parameters)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(parameters);
        _parameters = parameters;

        Bind(TitleProperty, LocExtension.Bind(language, "TemplateParametersTitle"));
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        OkButton = CreateButton(language, "Ok", "ErrorOk");
        OkButton.IsDefault = true;
        OkButton.Classes.Add("accent");
        OkButton.Click += (_, _) => Submit();
        CancelButton = CreateButton(language, "Cancel", "ConnectionCancel");
        CancelButton.IsCancel = true;
        CancelButton.Click += (_, _) => Close(null);
        HelpButton = CreateButton(language, "Help", "ErrorHelp");
        HelpButton.Click += async (_, _) => await Launcher.LaunchUriAsync(HelpUri);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };
        buttons.Children.Add(OkButton);

        Control body;
        if (parameters.Count == 0)
        {
            Width = 340;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            var message = new TextBlock { Name = "NoTemplateParameters", TextWrapping = TextWrapping.Wrap };
            message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "TemplateParametersNone"));
            body = message;
        }
        else
        {
            Width = 620;
            Height = 360;
            MinWidth = 420;
            MinHeight = 200;
            body = BuildGrid(language);
            buttons.Children.Add(CancelButton);
            buttons.Children.Add(HelpButton);
        }

        DockPanel.SetDock(buttons, DockSide.Bottom);
        Content = new DockPanel
        {
            Margin = new Thickness(12),
            Children = { buttons, body }
        };

        AddHandler(KeyDownEvent, HandleDialogKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            if (_valueBoxes.Count > 0)
            {
                _valueBoxes[0].Focus();
                _valueBoxes[0].SelectAll();
            }
            else
            {
                OkButton.Focus();
            }
        };
        System.ComponentModel.PropertyChangedEventHandler languageChanged = (_, args) => OnLanguageChanged(language, args);
        language.PropertyChanged += languageChanged;
        Closed += (_, _) => language.PropertyChanged -= languageChanged;
    }

    public Button OkButton { get; }

    public Button CancelButton { get; }

    public Button HelpButton { get; }

    /// <summary>The Value boxes, one per parameter in display order.</summary>
    public IReadOnlyList<TextBox> ValueBoxes => _valueBoxes;

    private Control BuildGrid(Localizer language)
    {
        var grid = new Grid
        {
            Name = "TemplateParametersGrid",
            ColumnDefinitions = new ColumnDefinitions("2*,*,3*"),
            RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", _parameters.Count + 1)))
        };
        grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TemplateParametersGrid"));

        AddCell(grid, Header(language, "TemplateParametersParameter"), 0, 0);
        AddCell(grid, Header(language, "TemplateParametersType"), 0, 1);
        AddCell(grid, Header(language, "TemplateParametersValue"), 0, 2);

        for (var i = 0; i < _parameters.Count; i++)
        {
            var parameter = _parameters[i];
            var row = i + 1;
            AddCell(grid, ReadOnlyCell(parameter.Name), row, 0);
            AddCell(grid, ReadOnlyCell(parameter.Type), row, 1);
            var value = new TextBox
            {
                Text = parameter.DefaultValue,
                Margin = new Thickness(2),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _valueBoxes.Add(value);
            AddCell(grid, value, row, 2);
        }

        var border = new Border
        {
            BorderThickness = new Thickness(1),
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content = grid
            }
        };
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        UpdateValueNames(language);
        return border;
    }

    private void UpdateValueNames(Localizer language)
    {
        for (var i = 0; i < _valueBoxes.Count; i++)
            AutomationProperties.SetName(_valueBoxes[i], language.Format("TemplateParametersValueName", _parameters[i].Name));
    }

    private void OnLanguageChanged(Localizer language, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Item[]")
            UpdateValueNames(language);
    }

    private static void AddCell(Grid grid, Control cell, int row, int column)
    {
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
    }

    private static TextBlock Header(Localizer language, string key)
    {
        var header = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4) };
        header.Bind(TextBlock.TextProperty, LocExtension.Bind(language, key));
        return header;
    }

    private static TextBlock ReadOnlyCell(string text) => new()
    {
        Text = text,
        Margin = new Thickness(6, 4),
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static Button CreateButton(Localizer language, string name, string key)
    {
        var button = new Button
        {
            Name = name,
            MinWidth = 75,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        button.Bind(ContentProperty, LocExtension.Bind(language, key));
        return button;
    }

    private void HandleDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
            return;
        // A focused Cancel or Help button handles its own Enter.
        if (e.Key == Key.Enter && e.Source is not Button)
        {
            e.Handled = true;
            Submit();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close(null);
        }
    }

    private void Submit()
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        for (var i = 0; i < _parameters.Count; i++)
            values[_parameters[i].Name] = _valueBoxes[i].Text ?? string.Empty;
        Close(_parameters.Count == 0 ? null : values);
    }
}
