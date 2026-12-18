using System.Net;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class WizardExecutionView : Grid
{
    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly Grid _results = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
    private readonly ProgressBar _progress = new() { Name = "WizardProgress", Maximum = 100 };
    private readonly TextBlock _detail = new() { Name = "WizardProgressDetail", IsVisible = false };
    private readonly Dictionary<string, (int Index, Control Action, Control Result, WizardAction Value)> _rows = [];
    private readonly Button _save = new() { HorizontalAlignment = HorizontalAlignment.Right, IsEnabled = false };

    public WizardExecutionView(Window owner, Localizer language)
    {
        _owner = owner;
        _language = language;
        RowDefinitions = new RowDefinitions("Auto,*,Auto");
        var scroll = new ScrollViewer { Content = _results };
        _progress.Margin = new Thickness(0, 8, 0, 12);
        _progress.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "WizardProgress"));
        _save.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "WizardSaveReport"));
        _save.Click += async (_, _) => await SaveAsync();
        _save.Margin = new Thickness(0, 12, 0, 0);
        Children.AddRange([new StackPanel { Children = { _detail, _progress } }, scroll, _save]);
        SetRow(scroll, 1);
        SetRow(_save, 2);

        _results.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        AddCell(new TextBlock { FontWeight = Avalonia.Media.FontWeight.SemiBold }, 0, 0)
            .Bind(TextBlock.TextProperty, LocExtension.Bind(language, "WizardAction"));
        AddCell(new TextBlock { FontWeight = Avalonia.Media.FontWeight.SemiBold }, 0, 1)
            .Bind(TextBlock.TextProperty, LocExtension.Bind(language, "WizardResult"));
    }

    public void Update(WizardProgress update)
    {
        _progress.IsIndeterminate = update.Percent < 0;
        _progress.Value = Math.Clamp(update.Percent, 0, 100);
        _detail.Text = update.Detail;
        _detail.IsVisible = update.Detail is not null;
        int index;
        if (_rows.TryGetValue(update.ActionId, out var row))
        {
            index = row.Index;
            _results.Children.Remove(row.Action);
            _results.Children.Remove(row.Result);
        }
        else
        {
            index = _results.RowDefinitions.Count;
            _results.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        var action = update.Action;
        var name = AddCell(new TextBlock { Text = action.Name, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, index, 0);
        var label = StatusIcon(action.Status) + "  " + _language[StatusKey(action.Status)];
        Control result;
        if (action.Status == WizardActionStatus.Error)
        {
            var errors = action.Errors is { Count: > 0 } details
                ? details
                : [new OperationError(_language["WizardErrorDetailsUnavailable"])];
            var link = new HyperlinkButton { Content = label, Padding = new Thickness(0) };
            AutomationProperties.SetName(link, _language[StatusKey(action.Status)]);
            link.Click += async (_, _) => await new ErrorDialog(_owner.Title, action.Name, errors).ShowDialog(_owner);
            result = link;
        }
        else
        {
            var status = new TextBlock { Text = label };
            if (action.Status == WizardActionStatus.Success)
                status.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("WizardSuccessBrush"));
            result = status;
        }

        AddCell(result, index, 1);
        _rows[update.ActionId] = (index, name, result, action);
    }

    public bool HasErrors => _rows.Values.Any(row => row.Value.Status == WizardActionStatus.Error);

    public void ShowFailure(Exception exception) =>
        Update(new WizardProgress(100, Guid.NewGuid().ToString(),
            new WizardAction(_language["WizardExecution"], WizardActionStatus.Error, [new(exception.Message)])));

    public void Complete(bool cancelled)
    {
        _progress.IsIndeterminate = false;
        if (!cancelled)
            _progress.Value = 100;
        _save.IsEnabled = _rows.Count > 0;
    }

    private Control AddCell(Control control, int row, int column)
    {
        control.Margin = new Thickness(0, 5, 12, 5);
        control.VerticalAlignment = VerticalAlignment.Center;
        SetRow(control, row);
        SetColumn(control, column);
        _results.Children.Add(control);
        return control;
    }

    private async Task SaveAsync()
    {
        try
        {
            var file = await _owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = _language["WizardSaveReport"],
                DefaultExtension = "txt",
                FileTypeChoices = [FilePickerFileTypes.TextPlain, new FilePickerFileType(_language["WizardHtml"])
                    { Patterns = ["*.html"] }]
            });
            if (file is null)
                return;

            var html = file.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
            var rows = _rows.Values.OrderBy(row => row.Index).Select(row =>
                (row.Value.Name, _language[StatusKey(row.Value.Status)]));
            var report = rows.Prepend((_language["WizardAction"], _language["WizardResult"]));
            var lines = html
                ? report.Select(row => $"<tr><td>{WebUtility.HtmlEncode(row.Item1)}</td><td>{WebUtility.HtmlEncode(row.Item2)}</td></tr>")
                : report.Select(row => $"{row.Item1}\t{row.Item2}");
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek)
                stream.SetLength(0);
            await using var writer = new StreamWriter(stream);
            if (html)
                await writer.WriteLineAsync("<!doctype html><meta charset=\"utf-8\"><table>");
            foreach (var line in lines)
                await writer.WriteLineAsync(line);
            if (html)
                await writer.WriteLineAsync("</table>");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(_owner.Title, _language["WizardSaveReport"], [new(exception.Message)]).ShowDialog(_owner);
        }
    }

    private static string StatusKey(WizardActionStatus status) => status switch
    {
        WizardActionStatus.InProgress => "WizardInProgress",
        WizardActionStatus.Success => "WizardSuccess",
        _ => "WizardError"
    };

    private static string StatusIcon(WizardActionStatus status) => status switch
    {
        WizardActionStatus.InProgress => "…",
        WizardActionStatus.Success => "✓",
        _ => "×"
    };
}
