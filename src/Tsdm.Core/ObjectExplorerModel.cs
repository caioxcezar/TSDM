using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>Session and engine facts returned by the DLG-001 §9 connection batch.</summary>
public sealed record ServerFacts(
    string Server,
    string ProductVersion,
    string Login,
    string Database = "",
    string ServerName = "",
    string ProductLevel = "",
    string Edition = "",
    int EngineEdition = 0,
    bool IsSysAdmin = false,
    int Spid = 0)
{
    public const string DefaultRootFormat = "{0} (SQL Server {1} - {2})";

    public int? EngineMajorVersion => ParseEngineMajorVersion(ProductVersion);

    public string FormatRootLabel(string? format = null) =>
        string.Format(CultureInfo.InvariantCulture,
            string.IsNullOrEmpty(format) ? DefaultRootFormat : format,
            Server, ProductVersion, Login);

    public static int? ParseEngineMajorVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return null;
        var dot = version.IndexOf('.', StringComparison.Ordinal);
        var majorText = dot >= 0 ? version.AsSpan(0, dot) : version.AsSpan();
        return int.TryParse(majorText, NumberStyles.None, CultureInfo.InvariantCulture, out var major) && major > 0
            ? major
            : null;
    }
}

/// <summary>Metadata connection owned by one Object Explorer server root.</summary>
public interface IObjectExplorerConnection : IAsyncDisposable
{
    ConnectionProfile Profile { get; }
    ServerFacts Facts { get; }

    /// <summary>Re-reads the DLG-001 §9 session facts for Refresh on the server root (OE-001 §7).</summary>
    Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default);
}

public enum ObjectExplorerFolderKind
{
    None,
    Server,
    Databases,
    Security,
    ServerObjects,
    Management
}

/// <summary>One node in the Object Explorer tree (OE-001, OE-002).</summary>
public sealed class ObjectExplorerNode : INotifyPropertyChanged
{
    private ObjectExplorerNodeKind _kind;
    private string _text;
    private bool _isExpanded;
    private bool _isFiltered;

    internal ObjectExplorerNode(
        ObjectExplorerNode? parent,
        IObjectExplorerConnection? connection,
        ObjectExplorerNodeKind kind,
        ObjectExplorerFolderKind folderKind,
        string text,
        string? labelKey = null,
        bool supportsFiltering = false,
        bool isExpanded = false)
    {
        Parent = parent;
        Connection = connection;
        _kind = kind;
        FolderKind = folderKind;
        _text = text;
        LabelKey = labelKey;
        SupportsFiltering = supportsFiltering;
        _isExpanded = isExpanded;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObjectExplorerNode? Parent { get; }

    public ObjectExplorerNode ServerRoot => Parent == null ? this : Parent.ServerRoot;

    public IObjectExplorerConnection? Connection { get; }

    public ObjectExplorerFolderKind FolderKind { get; }

    public string? LabelKey { get; }

    public bool SupportsFiltering { get; }

    public ObservableCollection<ObjectExplorerNode> Children { get; } = [];

    public ObjectExplorerNodeKind Kind
    {
        get => _kind;
        set => SetField(ref _kind, value);
    }

    public string Text
    {
        get => _text;
        set => SetField(ref _text, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetField(ref _isExpanded, value);
    }

    public bool IsFiltered
    {
        get => _isFiltered;
        set => SetField(ref _isFiltered, value);
    }

    public void UpdateServerFacts(ServerFacts facts, string? serverNodeFormat = null)
    {
        ArgumentNullException.ThrowIfNull(facts);
        Text = facts.FormatRootLabel(serverNodeFormat);
        Kind = ObjectExplorerNodeKind.Server;
    }

    public void MarkDisconnected() => Kind = ObjectExplorerNodeKind.DisconnectedServer;

    internal void ApplyLocalization(Func<string, string> localize, string? serverNodeFormat)
    {
        if (FolderKind == ObjectExplorerFolderKind.Server && Connection != null)
            Text = Connection.Facts.FormatRootLabel(serverNodeFormat);
        else if (LabelKey != null)
            Text = localize(LabelKey);

        foreach (var child in Children)
            child.ApplyLocalization(localize, serverNodeFormat);
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

/// <summary>State and commands model for the Object Explorer window (OE-001, OE-002).</summary>
public sealed class ObjectExplorerModel : INotifyPropertyChanged
{
    private static readonly (ObjectExplorerFolderKind Kind, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] TopLevelFolders =
    [
        (ObjectExplorerFolderKind.Databases, "ObjectExplorerDatabases", "Databases", true),
        (ObjectExplorerFolderKind.Security, "ObjectExplorerSecurity", "Security", false),
        (ObjectExplorerFolderKind.ServerObjects, "ObjectExplorerServerObjects", "Server Objects", false),
        (ObjectExplorerFolderKind.Management, "ObjectExplorerManagement", "Management", false)
    ];

    private ObjectExplorerNode? _selectedNode;
    private int _activeLoadCount;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>DLG-001 §7 Duplicate connections († / OQ-048): selecting an existing server+login root
    /// instead of adding a duplicate. Kept configurable until confirmed.</summary>
    public bool ReuseExistingServerConnection { get; set; } = true;

    public ObservableCollection<ObjectExplorerNode> Roots { get; } = [];

    public ObjectExplorerNode? SelectedNode
    {
        get => _selectedNode;
        set
        {
            var normalized = value != null && Contains(value) ? value : null;
            if (ReferenceEquals(_selectedNode, normalized))
                return;
            _selectedNode = normalized;
            NotifySelectionChanged();
        }
    }

    public ObjectExplorerNode? SelectedServerRoot => _selectedNode?.ServerRoot;

    public IObjectExplorerConnection? SelectedServer => SelectedServerRoot?.Connection;

    public int ActiveLoadCount
    {
        get => _activeLoadCount;
        set
        {
            var clamped = Math.Max(0, value);
            if (_activeLoadCount == clamped)
                return;
            _activeLoadCount = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanStop));
        }
    }

    public bool CanDisconnect => SelectedServer != null;

    public bool CanStop => _activeLoadCount > 0;

    public bool CanFilter => _selectedNode?.SupportsFiltering == true;

    public bool CanRefresh => _selectedNode != null;

    /// <summary>Adds a server root at the bottom of the tree, selects it, and expands it one level
    /// (OE-001 §7). When <see cref="ReuseExistingServerConnection"/> is enabled and the same
    /// server + login is already connected, selects the existing root instead.</summary>
    public (ObjectExplorerNode Node, bool Added) ConnectServer(
        IObjectExplorerConnection connection,
        Func<string, string>? localize = null,
        string? serverNodeFormat = null)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (ReuseExistingServerConnection)
        {
            var existing = Roots.FirstOrDefault(root =>
                root.Connection is { } current &&
                string.Equals(current.Facts.Server, connection.Facts.Server, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(current.Facts.Login, connection.Facts.Login, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.IsExpanded = true;
                SelectedNode = existing;
                return (existing, false);
            }
        }

        var root = new ObjectExplorerNode(
            parent: null,
            connection: connection,
            kind: ObjectExplorerNodeKind.Server,
            folderKind: ObjectExplorerFolderKind.Server,
            text: connection.Facts.FormatRootLabel(serverNodeFormat),
            isExpanded: true);

        foreach (var folder in TopLevelFolders)
        {
            var text = localize?.Invoke(folder.LabelKey);
            root.Children.Add(new ObjectExplorerNode(
                parent: root,
                connection: null,
                kind: ObjectExplorerNodeKind.Folder,
                folderKind: folder.Kind,
                text: string.IsNullOrEmpty(text) ? folder.DefaultLabel : text,
                labelKey: folder.LabelKey,
                supportsFiltering: folder.SupportsFiltering,
                isExpanded: false));
        }

        Roots.Add(root);
        SelectedNode = root;
        return (root, true);
    }

    /// <summary>Removes the server root that owns <see cref="SelectedNode"/> without confirmation
    /// (OE-001 §7 Disconnect) and returns its connection for disposal.</summary>
    public IObjectExplorerConnection? DisconnectSelected()
    {
        var root = SelectedServerRoot;
        if (root == null)
            return null;

        Roots.Remove(root);
        SelectedNode = null;
        return root.Connection;
    }

    public void ApplyLocalization(Func<string, string> localize, string? serverNodeFormat)
    {
        ArgumentNullException.ThrowIfNull(localize);
        foreach (var root in Roots)
            root.ApplyLocalization(localize, serverNodeFormat);
    }

    private bool Contains(ObjectExplorerNode node)
    {
        var root = node.ServerRoot;
        return Roots.Contains(root);
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedNode));
        OnPropertyChanged(nameof(SelectedServerRoot));
        OnPropertyChanged(nameof(SelectedServer));
        OnPropertyChanged(nameof(CanDisconnect));
        OnPropertyChanged(nameof(CanFilter));
        OnPropertyChanged(nameof(CanRefresh));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
