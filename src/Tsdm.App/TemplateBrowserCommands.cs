using Avalonia.Controls;
using Avalonia.Media;
using Dock.Model.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>View ▸ Template Explorer (Ctrl+Alt+T) and the Template Browser's Open and Edit actions
/// (P2-003 §7.1, §7.2).</summary>
internal sealed class TemplateBrowserCommands : ITemplateBrowserHost
{
    private readonly Window _owner;
    private readonly ShellDockFactory _factory;
    private readonly Func<IRootDock> _layout;
    private readonly Localizer _language;
    private readonly Func<string, Task> _openQuery;
    private readonly Func<string, Task> _openFile;

    /// <param name="openQuery">Opens a new unsaved query editor with the given text, asking for a
    /// connection like New Query (§7.1).</param>
    /// <param name="openFile">Opens a file in an editor; Ctrl+S then saves that file (§7.2).</param>
    public TemplateBrowserCommands(Window owner, ShellDockFactory factory, Func<IRootDock> layout, Localizer language,
        Func<string, Task> openQuery, Func<string, Task> openFile)
    {
        _owner = owner;
        _factory = factory;
        _layout = layout;
        _language = language;
        _openQuery = openQuery;
        _openFile = openFile;
        factory.TemplateHost = this;
    }

    /// <summary>Confirms deleting a template or folder; replaceable in tests.</summary>
    internal Func<TemplateItem, Task<bool>>? ConfirmDelete { get; set; }

    /// <summary>Asks for search text; replaceable in tests.</summary>
    internal Func<Task<string?>>? PromptSearch { get; set; }

    public void Register(CommandScope global) =>
        global.Register("TemplateExplorer", () => _factory.ShowTemplateBrowser(_layout()));

    public async Task OpenAsync(TemplateItem template)
    {
        string text;
        try
        {
            // Reading only: opening never writes the template file (§11).
            text = _factory.Templates.ReadText(template.Path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await ShowErrorAsync("TemplateBrowserOpen", error.Message);
            return;
        }
        await _openQuery(text);
    }

    public async Task EditAsync(TemplateItem template)
    {
        string path;
        try
        {
            path = _factory.Templates.PrepareForEdit(template.Path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await ShowErrorAsync("TemplateBrowserEdit", error.Message);
            return;
        }
        await _openFile(path);
    }

    public async Task<bool> ConfirmDeleteAsync(TemplateItem item)
    {
        if (ConfirmDelete is { } confirm)
            return await confirm(item);
        var message = new TextBlock
        {
            Text = _language.Format("TemplateBrowserDeleteConfirm", item.Name),
            TextWrapping = TextWrapping.Wrap
        };
        var dialog = LoginDialog.CreatePicker(_language, "TemplateBrowserDelete", message, "DialogOk", "ConnectionCancel",
            "ConfirmDelete", out var accept);
        accept.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(_owner);
    }

    public Task<string?> PromptSearchAsync() =>
        PromptSearch?.Invoke() ??
        new ChooseNameDialog(_language, string.Empty, "TemplateBrowserSearchTitle", "TemplateBrowserSearchPrompt", 255)
            .ShowDialog<string?>(_owner);

    public Task ShowErrorAsync(string titleKey, string message) =>
        new ErrorDialog(_language[titleKey], message, []).ShowDialog(_owner);
}
