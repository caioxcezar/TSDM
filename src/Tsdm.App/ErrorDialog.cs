using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Shows a failure over its originating window, which retains its state after dismissal.</summary>
public sealed class ErrorDialog : Window
{
    private static readonly Uri ErrorHelpUri = new(
        "https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors");
    private readonly Localizer _language;
    private readonly string _heading;
    private readonly string? _detail;
    private readonly IReadOnlyList<OperationError> _errors;

    public ErrorDialog(string? operationTitle, string heading, IReadOnlyList<OperationError> errors,
        string? detail = null)
    {
        _language = ((DesktopApp)Application.Current!).Language;
        _heading = heading;
        _detail = string.IsNullOrWhiteSpace(detail) ? null : detail;
        _errors = errors.ToArray();

        if (string.IsNullOrWhiteSpace(operationTitle))
            Bind(TitleProperty, LocExtension.Bind(_language, "ProductName"));
        else
            Title = operationTitle;

        Width = 600;
        MinWidth = 440;
        MaxHeight = 540;
        SizeToContent = SizeToContent.Height;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var details = new TextBox
        {
            Name = "TechnicalDetails",
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 220,
            IsVisible = false
        };
        details.Bind(TextBox.TextProperty, BindFormatted(() => DiagnosticText(includeHeading: false)));
        details.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ErrorDetails"));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var help = new DropDownButton { Name = "Help" };
        help.Bind(ContentProperty, LocExtension.Bind(_language, "ErrorHelp"));
        var onlineHelp = new MenuItem();
        onlineHelp.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ErrorOnlineHelp"));
        onlineHelp.Click += async (_, _) => await Launcher.LaunchUriAsync(ErrorHelpUri);
        help.Flyout = new MenuFlyout { Items = { onlineHelp } };

        var copy = CreateButton("CopyMessage", "ErrorCopy");
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
                await clipboard.SetTextAsync(DiagnosticText(includeHeading: true));
        };

        var toggle = CreateButton("ToggleDetails", "ErrorShowDetails");
        toggle.Click += (_, _) =>
        {
            details.IsVisible = !details.IsVisible;
            toggle.Bind(ContentProperty, LocExtension.Bind(_language,
                details.IsVisible ? "ErrorHideDetails" : "ErrorShowDetails"));
        };
        actions.Children.Add(help);
        actions.Children.Add(copy);
        actions.Children.Add(toggle);

        var ok = CreateButton("ErrorOk", "ErrorOk");
        ok.IsDefault = true;
        ok.IsCancel = true;
        ok.MinWidth = 72;
        ok.HorizontalContentAlignment = HorizontalAlignment.Center;
        ok.Click += (_, _) => Close();
        Opened += (_, _) => ok.Focus();

        var footer = new DockPanel { Margin = new Thickness(16, 0, 16, 12) };
        DockPanel.SetDock(ok, DockSide.Right);
        footer.Children.Add(ok);
        footer.Children.Add(actions);

        var summary = new StackPanel { Spacing = 6 };
        summary.Children.Add(new TextBlock { Text = heading, TextWrapping = TextWrapping.Wrap });
        if (_detail is not null)
            summary.Children.Add(new TextBlock { Name = "HeadingDetail", Text = _detail, TextWrapping = TextWrapping.Wrap });
        if (_errors.Count > 0)
        {
            var label = new TextBlock { FontWeight = FontWeight.SemiBold };
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "ErrorAdditionalInformation"));
            summary.Children.Add(label);
            foreach (var error in _errors)
            {
                var message = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(12 * Math.Clamp(error.Depth, 0, 6), 0, 0, 0)
                };
                message.Bind(TextBlock.TextProperty, BindFormatted(() => "↳  " + MessageText(error)));
                summary.Children.Add(message);
            }
        }

        var icon = new PathIcon
        {
            Width = 28,
            Height = 28,
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Data = Geometry.Parse("M14 1 A13 13 0 1 1 13.99 1 Z M8 8 L10 7 L14 11 L18 7 L20 9 L16 13 L20 17 L18 19 L14 15 L10 19 L8 17 L12 13 Z")
        };
        icon.Bind(ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("ErrorIconBrush"));
        DockPanel.SetDock(icon, DockSide.Left);

        var body = new DockPanel { Margin = new Thickness(16), Children = { icon, summary } };
        var scroller = new ScrollViewer { Content = body };
        var content = new DockPanel { Children = { footer, details, scroller } };
        details.Margin = new Thickness(16, 0, 16, 12);
        DockPanel.SetDock(footer, DockSide.Bottom);
        DockPanel.SetDock(details, DockSide.Bottom);
        Content = content;
    }

    private Button CreateButton(string name, string key)
    {
        var button = new Button { Name = name };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }

    private Avalonia.Data.Binding BindFormatted(Func<string> format) =>
        new(nameof(Localizer.Culture))
        {
            Source = _language,
            Converter = new FuncValueConverter<CultureInfo, string>(_ => format())
        };

    private string MessageText(OperationError error) => error.Server is { } server
        ? _language.Format("ErrorMessageWithNumber", error.Message, server.Number)
        : error.Message;

    private string DiagnosticText(bool includeHeading)
    {
        var entries = new List<string>();
        if (includeHeading)
        {
            entries.Add(_heading);
            if (_detail is not null)
                entries.Add(_detail);
        }

        foreach (var error in _errors)
        {
            var lines = new List<string> { MessageText(error) };
            if (error.Server is { } server)
            {
                lines.Add(_language.Format("ErrorServerDetails", server.Number, server.Severity, server.State, server.Line));
                if (!string.IsNullOrEmpty(server.Procedure))
                    lines.Add(_language.Format("ErrorProcedure", server.Procedure));
            }
            if (!string.IsNullOrEmpty(error.StackTrace))
            {
                lines.Add(_language["ErrorStackTrace"]);
                lines.Add(error.StackTrace);
            }
            entries.Add(string.Join(Environment.NewLine, lines));
        }
        return string.Join(Environment.NewLine + Environment.NewLine, entries);
    }
}
