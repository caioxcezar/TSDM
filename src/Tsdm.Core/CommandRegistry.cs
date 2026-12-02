using System.Windows.Input;

namespace Tsdm.Core;

/// <summary>Handlers owned by one focus target, document, or shell.</summary>
public sealed class CommandScope
{
    internal sealed record Handler(Action<object?> Execute, Predicate<object?>? CanExecute)
    {
        public bool IsEnabled(object? parameter) => CanExecute?.Invoke(parameter) ?? true;
    }

    private readonly Dictionary<string, Handler> _handlers = new(StringComparer.Ordinal);
    internal event Action? Changed;

    public void Register(string name, Action execute, Func<bool>? canExecute = null)
    {
        ArgumentNullException.ThrowIfNull(execute);
        RegisterParameterized(name, _ => execute(), canExecute == null ? null : _ => canExecute());
    }

    public void RegisterParameterized(string name, Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(execute);
        _handlers.Add(name, new Handler(execute, canExecute));
        Changed?.Invoke();
    }

    public bool CanExecute(string name, object? parameter = null) =>
        _handlers.TryGetValue(name, out var handler) && handler.IsEnabled(parameter);

    public bool TryExecute(string name, object? parameter = null)
    {
        if (!_handlers.TryGetValue(name, out var handler) || !handler.IsEnabled(parameter))
            return false;
        handler.Execute(parameter);
        return true;
    }

    internal Handler? Find(string name) => _handlers.GetValueOrDefault(name);

    internal IEnumerable<string> Names => _handlers.Keys;
}

/// <summary>Shared command bindings for a window. Access and update on the UI thread.</summary>
public sealed class CommandRegistry
{
    private readonly Dictionary<string, NamedCommand> _commands = new(StringComparer.Ordinal);
    private CommandScope? _focused;
    private CommandScope? _document;

    public CommandScope Global { get; } = new();

    public CommandRegistry() => Global.Changed += Refresh;

    public ICommand this[string name]
    {
        get
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            if (!_commands.TryGetValue(name, out var command))
            {
                command = new NamedCommand(this, name);
                _commands.Add(name, command);
            }
            return command;
        }
    }

    public void SetContext(CommandScope? focused, CommandScope? document)
    {
        if (_focused == focused && _document == document)
            return;

        foreach (var scope in LocalScopes())
            scope.Changed -= Refresh;
        _focused = focused;
        _document = document;
        foreach (var scope in LocalScopes())
            scope.Changed += Refresh;
        Refresh();
    }

    private IEnumerable<CommandScope> LocalScopes()
    {
        if (_focused != null && _focused != Global)
            yield return _focused;
        if (_document != null && _document != Global && _document != _focused)
            yield return _document;
    }

    /// <summary>Returns all command names known to this registry (referenced or registered).</summary>
    public IReadOnlyCollection<string> GetKnownCommandNames()
    {
        var names = new HashSet<string>(_commands.Keys, StringComparer.Ordinal);
        names.UnionWith(Global.Names);
        if (_document != null)
            names.UnionWith(_document.Names);
        if (_focused != null)
            names.UnionWith(_focused.Names);
        return names;
    }

    /// <summary>Requery bindings when application state used by an enabled predicate changes.</summary>
    public void Refresh()
    {
        foreach (var command in _commands.Values.ToArray())
            command.NotifyChanged();
    }

    /// <summary>Returns whether any active scope currently has a handler registered for <paramref name="name"/>.</summary>
    public bool HasHandler(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Resolve(name) != null;
    }

    private CommandScope.Handler? Resolve(string name) =>
        _focused?.Find(name) ?? _document?.Find(name) ?? Global.Find(name);

    private sealed class NamedCommand(CommandRegistry registry, string name) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) =>
            registry.Resolve(name)?.IsEnabled(parameter) == true;

        public void Execute(object? parameter)
        {
            if (registry.Resolve(name) is { } handler && handler.IsEnabled(parameter))
                handler.Execute(parameter);
        }

        internal void NotifyChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
