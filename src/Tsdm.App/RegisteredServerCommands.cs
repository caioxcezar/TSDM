using Avalonia.Controls;
using Avalonia.Media;
using Dock.Model.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>View ▸ Registered Servers (Ctrl+Alt+G) and the Registered Servers window actions (P2-004 §6, §7).</summary>
internal sealed class RegisteredServerCommands : IRegisteredServersHost
{
    private readonly MainWindow _owner;
    private readonly ShellDockFactory _factory;
    private readonly Func<IRootDock> _layout;
    private readonly Localizer _language;

    public RegisteredServerCommands(MainWindow owner, ShellDockFactory factory, Func<IRootDock> layout, Localizer language)
    {
        _owner = owner;
        _factory = factory;
        _layout = layout;
        _language = language;
        factory.RegisteredServersHost = this;
    }

    /// <summary>Confirms a delete (P2-004 §7.3); replaceable in tests.</summary>
    internal Func<string, Task<bool>>? ConfirmDelete { get; set; }

    private RegisteredServerStore Store => _owner.RegisteredServers;

    public void Register(CommandScope global) =>
        global.Register("RegisteredServers", () => _factory.ShowRegisteredServers(_layout()));

    public async Task NewRegistrationAsync(RegisteredServerGroup parent)
    {
        if (_owner.OwnedWindows.OfType<ConnectDialog>().Any())
            return;
        var dialog = _owner.CreateRegistrationDialog(null,
            new ConnectDialogRegistration("", "", false, name => RegisteredServerStore.IsServerNameAvailable(parent, name)));
        if (!await dialog.ShowDialog<bool>(_owner) || dialog.Registration is not { } draft)
            return;
        Run("RegisteredServerNewTitle", () => Store.AddServer(parent, draft.Name, draft.Description, draft.Profile));
    }

    public async Task NewGroupAsync(RegisteredServerGroup parent)
    {
        if (await new ServerGroupPropertiesDialog(_language, editing: false).ShowDialog<(string, string)?>(_owner) is not
            var (name, description))
            return;
        Run("ServerGroupNewTitle", () => Store.AddGroup(parent, name, description));
    }

    public Task NewQueryAsync(RegisteredServer server) =>
        _owner.OpenRegisteredQuery?.Invoke(server.Profile) ?? Task.CompletedTask;

    public Task NewGroupQueryAsync(RegisteredServerGroup group) =>
        _owner.OpenRegisteredGroupQuery?.Invoke(group.Name, group.ServersIn(recursive: true).ToArray()) ?? Task.CompletedTask;

    public async Task ConnectObjectExplorerAsync(IReadOnlyList<RegisteredServer> servers)
    {
        // P2-004 §6 †: Object Explorer on a group connects every server in it, one after another.
        if (_owner.ConnectRegisteredExplorer is not { } connect)
            return;
        foreach (var server in servers)
            await connect(server.Profile);
    }

    public async Task MoveToAsync(Guid id)
    {
        if (Store.ParentOf(id) == null)
            return;
        var dialog = new MoveServerRegistrationDialog(_language, Store, id);
        if (await dialog.ShowDialog<RegisteredServerGroup?>(_owner) is { } target)
            await MoveAsync(id, target);
    }

    public Task MoveAsync(Guid id, RegisteredServerGroup target)
    {
        Run("RegisteredServerMoveTitle", () => Store.Move(id, target));
        return Task.CompletedTask;
    }

    public async Task DeleteAsync(Guid id)
    {
        string message;
        if (Store.FindServer(id) is { } server)
            message = _language.Format("RegisteredServerDeleteServerConfirm", server.Name);
        else if (Store.FindGroup(id) is { } group && group != Store.Root)
            message = _language.Format("RegisteredServerDeleteGroupConfirm", group.Name);
        else
            return;
        var confirm = ConfirmDelete ?? ConfirmDeleteAsync;
        if (await confirm(message))
            Run("RegisteredServerDelete", () => Store.Delete(id));
    }

    public async Task RenameAsync(Guid id)
    {
        var current = Store.FindServer(id)?.Name ?? (Store.FindGroup(id) is { } group && group != Store.Root ? group.Name : null);
        if (current == null)
            return;
        var dialog = new ChooseNameDialog(_language, current, "RegisteredServerRenameTitle", "RegisteredServerRenamePrompt",
            RegisteredServerStore.MaximumNameLength);
        if (await dialog.ShowDialog<string?>(_owner) is { } name && !string.Equals(name, current, StringComparison.Ordinal))
            Run("RegisteredServerRenameTitle", () => Store.Rename(id, name));
    }

    public async Task PropertiesAsync(Guid id)
    {
        if (Store.FindServer(id) is { } server)
        {
            if (_owner.OwnedWindows.OfType<ConnectDialog>().Any())
                return;
            var parent = Store.ParentOf(id) ?? Store.Root;
            var dialog = _owner.CreateRegistrationDialog(server.Profile, new ConnectDialogRegistration(server.Name,
                server.Description, true, name => RegisteredServerStore.IsServerNameAvailable(parent, name, server.Id)));
            if (await dialog.ShowDialog<bool>(_owner) && dialog.Registration is { } draft)
                Run("RegisteredServerEditTitle", () => Store.UpdateServer(server, draft.Name, draft.Description, draft.Profile));
        }
        else if (Store.FindGroup(id) is { } group && group != Store.Root)
        {
            var dialog = new ServerGroupPropertiesDialog(_language, editing: true, group.Name, group.Description);
            if (await dialog.ShowDialog<(string, string)?>(_owner) is var (name, description))
                Run("ServerGroupEditTitle", () => Store.UpdateGroup(group, name, description));
        }
    }

    /// <summary>Applies a change; a refused change (duplicate name, missing item) shows the reason.</summary>
    private void Run(string titleKey, Action change)
    {
        try
        {
            change();
        }
        catch (InvalidOperationException error)
        {
            _ = new ErrorDialog(_language[titleKey], error.Message, []).ShowDialog(_owner);
        }
    }

    private void Run<T>(string titleKey, Func<T> change) => Run(titleKey, () => { change(); });

    private async Task<bool> ConfirmDeleteAsync(string text)
    {
        var message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        var dialog = LoginDialog.CreatePicker(_language, "RegisteredServerDeleteTitle", message, "ConnectionTrustYes",
            "ConnectionTrustNo", "ConfirmDelete", out var accept);
        accept.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(_owner);
    }
}
