using System.Text;

namespace Tsdm.Core;

/// <summary>One row of the Proxies folder (P2-013 §4): <c>msdb.dbo.sysproxies</c> name and enabled flag.</summary>
public sealed record AgentProxyCatalogEntry(string Name, bool IsEnabled);

/// <summary>Kinds of principal the Principals page grants a proxy to (<c>sysproxylogin.flags</c> 0, 1, 2).</summary>
public enum AgentProxyPrincipalKind
{
    Login,
    ServerRole,
    MsdbRole
}

public sealed record AgentProxyPrincipal(string Name, AgentProxyPrincipalKind Kind);

/// <summary>A job step that runs as the proxy (References page, read-only).</summary>
public sealed record AgentProxyReference(string JobName, string StepName);

/// <summary>Choices the Proxy Account Properties pages list.</summary>
public sealed record AgentProxyCatalog(
    IReadOnlyList<string> Credentials,
    IReadOnlyList<AgentProxyPrincipal> Principals)
{
    public static AgentProxyCatalog Empty { get; } = new([], []);
}

/// <summary>Everything the General and Principals pages edit (P2-013 Proxy Account Properties).</summary>
public sealed record AgentProxyDefinition
{
    public string Name { get; init; } = string.Empty;
    public string CredentialName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;

    /// <summary>Subsystem names from <c>syssubsystems</c> the proxy is active in.</summary>
    public IReadOnlyList<string> Subsystems { get; init; } = [];
    public IReadOnlyList<AgentProxyPrincipal> Principals { get; init; } = [];
    public IReadOnlyList<AgentProxyReference> References { get; init; } = [];

    public bool Equals(AgentProxyDefinition? other) =>
        other is not null &&
        string.Equals(Name, other.Name, StringComparison.Ordinal) &&
        string.Equals(CredentialName, other.CredentialName, StringComparison.Ordinal) &&
        string.Equals(Description, other.Description, StringComparison.Ordinal) &&
        Enabled == other.Enabled &&
        Subsystems.Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(other.Subsystems.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase) &&
        Principals.OrderBy(principal => principal.Name, StringComparer.OrdinalIgnoreCase)
            .SequenceEqual(other.Principals.OrderBy(principal => principal.Name, StringComparer.OrdinalIgnoreCase));

    public override int GetHashCode() => HashCode.Combine(Name, CredentialName, Description, Enabled);
}

/// <summary>Opens on a dedicated connection for the Proxy Account Properties dialog (P2-013 §9).</summary>
public interface IAgentProxySession : IAsyncDisposable
{
    Task<AgentProxyCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the proxy, its subsystems, principals and referencing job steps, or null when it no longer exists.</summary>
    Task<AgentProxyDefinition?> LoadProxyAsync(string name, CancellationToken cancellationToken = default);

    Task ExecuteAsync(string script, CancellationToken cancellationToken = default);
}

/// <summary>Proxy node helpers, validation and the <c>sp_add_proxy</c> / <c>sp_update_proxy</c> / grant and revoke
/// script (P2-013 Proxy Account Properties, §9).</summary>
public static class AgentProxies
{
    /// <summary>The only subsystem TSDM offers (P2-013 §10: the other job step types do not apply on Linux hosts).</summary>
    public const string CmdExecSubsystem = "CmdExec";

    public static IReadOnlyList<string> OfferedSubsystems { get; } = [CmdExecSubsystem];

    public static ObjectExplorerNodeDescriptor CreateNode(AgentProxyCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);
        return new($"Proxy:{entry.Name}", entry.Name,
            entry.IsEnabled ? ObjectExplorerNodeKind.AgentProxy : ObjectExplorerNodeKind.DisabledAgentProxy, ObjectName: entry.Name);
    }

    /// <summary>Proxy nodes ordered A–Z by name, case-insensitive (OE-002 §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateNodes(IEnumerable<AgentProxyCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries.Select(CreateNode).OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool IsProxy(ObjectExplorerNode? node) =>
        node is { Kind: ObjectExplorerNodeKind.AgentProxy or ObjectExplorerNodeKind.DisabledAgentProxy, ObjectName.Length: > 0 } &&
        node.Parent?.FolderKind == ObjectExplorerFolderKind.AgentProxies;

    /// <summary>Returns the resource key of the first problem to fix, or null. <paramref name="original"/> is the
    /// stored proxy: <c>sp_update_proxy</c> treats an empty description as "keep", so it cannot be cleared.</summary>
    public static string? Validate(AgentProxyDefinition? original, AgentProxyDefinition proxy)
    {
        ArgumentNullException.ThrowIfNull(proxy);
        if (string.IsNullOrWhiteSpace(proxy.Name))
            return "AgentProxyNameRequired";
        if (proxy.Name.Length > 128)
            return "AgentProxyNameTooLong";
        if (string.IsNullOrWhiteSpace(proxy.CredentialName))
            return "AgentProxyCredentialRequired";
        if (proxy.Description.Length > 512)
            return "AgentProxyDescriptionTooLong";
        if (original is { Description.Length: > 0 } && string.IsNullOrWhiteSpace(proxy.Description))
            return "AgentProxyDescriptionCannotBeCleared";
        return null;
    }

    /// <summary>Builds the T-SQL that creates (<paramref name="original"/> null) or updates the proxy, then grants and
    /// revokes subsystems and principals. Returns an empty string when nothing changed.</summary>
    public static string BuildScript(AgentProxyDefinition? original, AgentProxyDefinition proxy)
    {
        ArgumentNullException.ThrowIfNull(proxy);
        var script = new StringBuilder();
        if (original is null)
        {
            script.Append("EXEC msdb.dbo.sp_add_proxy @proxy_name = ").Append(Literal(proxy.Name))
                .Append(",\n    @credential_name = ").Append(Literal(proxy.CredentialName))
                .Append(",\n    @enabled = ").Append(proxy.Enabled ? '1' : '0');
            if (proxy.Description.Length > 0)
                script.Append(",\n    @description = ").Append(Literal(proxy.Description));
            script.AppendLine(";");
        }
        else if (!string.Equals(original.Name, proxy.Name, StringComparison.Ordinal) ||
            !string.Equals(original.CredentialName, proxy.CredentialName, StringComparison.Ordinal) ||
            !string.Equals(original.Description, proxy.Description, StringComparison.Ordinal) ||
            original.Enabled != proxy.Enabled)
        {
            script.Append("EXEC msdb.dbo.sp_update_proxy @proxy_name = ").Append(Literal(original.Name));
            if (!string.Equals(original.Name, proxy.Name, StringComparison.Ordinal))
                script.Append(",\n    @new_name = ").Append(Literal(proxy.Name));
            script.Append(",\n    @credential_name = ").Append(Literal(proxy.CredentialName))
                .Append(",\n    @enabled = ").Append(proxy.Enabled ? '1' : '0');
            if (proxy.Description.Length > 0)
                script.Append(",\n    @description = ").Append(Literal(proxy.Description));
            script.AppendLine(";");
        }

        var name = Literal(proxy.Name);
        var subsystemsBefore = new HashSet<string>(original?.Subsystems ?? [], StringComparer.OrdinalIgnoreCase);
        var subsystemsAfter = new HashSet<string>(proxy.Subsystems, StringComparer.OrdinalIgnoreCase);
        foreach (var subsystem in (original?.Subsystems ?? []).Where(subsystem => !subsystemsAfter.Contains(subsystem)))
        {
            script.Append("EXEC msdb.dbo.sp_revoke_proxy_from_subsystem @proxy_name = ").Append(name)
                .Append(", @subsystem_name = ").Append(Literal(subsystem)).AppendLine(";");
        }
        foreach (var subsystem in proxy.Subsystems.Where(subsystem => !subsystemsBefore.Contains(subsystem)))
        {
            script.Append("EXEC msdb.dbo.sp_grant_proxy_to_subsystem @proxy_name = ").Append(name)
                .Append(", @subsystem_name = ").Append(Literal(subsystem)).AppendLine(";");
        }

        var principalsBefore = new HashSet<AgentProxyPrincipal>(original?.Principals ?? []);
        var principalsAfter = new HashSet<AgentProxyPrincipal>(proxy.Principals);
        foreach (var principal in (original?.Principals ?? []).Where(principal => !principalsAfter.Contains(principal)))
        {
            script.Append("EXEC msdb.dbo.sp_revoke_login_from_proxy @proxy_name = ").Append(name)
                .Append(", @name = ").Append(Literal(principal.Name)).AppendLine(";");
        }
        foreach (var principal in proxy.Principals.Where(principal => !principalsBefore.Contains(principal)))
        {
            var parameter = principal.Kind switch
            {
                AgentProxyPrincipalKind.ServerRole => "@fixed_server_role",
                AgentProxyPrincipalKind.MsdbRole => "@msdb_role",
                _ => "@login_name"
            };
            script.Append("EXEC msdb.dbo.sp_grant_login_to_proxy @proxy_name = ").Append(name)
                .Append(", ").Append(parameter).Append(" = ").Append(Literal(principal.Name)).AppendLine(";");
        }
        return script.ToString();
    }

    private static string Literal(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
