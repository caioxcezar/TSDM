namespace Tsdm.Core;

public sealed partial class ObjectExplorerModel
{
    /// <summary>Returns the SQL Server Agent node under <paramref name="root"/>, if the server shows one (P2-013 §4).</summary>
    public static ObjectExplorerNode? FindAgentNode(ObjectExplorerNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return root.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Agent);
    }

    /// <summary>Enables or disables the selected Agent job and refreshes the Jobs folder so its icon
    /// reflects the new state (P2-013 §6, §7.2).</summary>
    public async Task<bool> SetAgentJobEnabledAsync(
        ObjectExplorerNode node,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) || !ObjectExplorerAgent.IsJob(node) || node.ServerRoot.Connection is not { } connection)
            return false;

        var folder = node.Parent!;
        try
        {
            await connection.SetAgentJobEnabledAsync(node.ObjectName!, enabled, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await RefreshFolderOnModelThreadAsync(() => Contains(folder) ? folder : null).ConfigureAwait(false);
        }
        return true;
    }

    /// <summary>Enables or disables the selected Agent alert and refreshes the Alerts folder (P2-013 §6).</summary>
    public async Task<bool> SetAgentAlertEnabledAsync(
        ObjectExplorerNode node,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) || !AgentAlerts.IsAlert(node) || node.ServerRoot.Connection is not { } connection)
            return false;

        var folder = node.Parent!;
        try
        {
            await connection.SetAgentAlertEnabledAsync(node.ObjectName!, enabled, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await RefreshFolderOnModelThreadAsync(() => Contains(folder) ? folder : null).ConfigureAwait(false);
        }
        return true;
    }

    /// <summary>After New Alert / Alert Properties OK: expands SQL Server Agent ▸ Alerts, reloads it and
    /// selects <paramref name="alertName"/> (P2-013 §4).</summary>
    public Task RefreshAndSelectAlertAsync(ObjectExplorerNode serverRoot, string alertName) =>
        RefreshAndSelectAgentObjectAsync(serverRoot, ObjectExplorerFolderKind.AgentAlerts, "Alert", alertName);

    /// <summary>After New Operator / Operator Properties OK: reloads SQL Server Agent ▸ Operators and selects
    /// <paramref name="operatorName"/> (P2-013 §4).</summary>
    public Task RefreshAndSelectOperatorAsync(ObjectExplorerNode serverRoot, string operatorName) =>
        RefreshAndSelectAgentObjectAsync(serverRoot, ObjectExplorerFolderKind.AgentOperators, "Operator", operatorName);

    /// <summary>After New Proxy / Proxy Properties OK: reloads SQL Server Agent ▸ Proxies, then expands the first
    /// subsystem folder (or Unassigned Proxies) holding <paramref name="proxyName"/> and selects it (P2-013 §4).</summary>
    public Task RefreshAndSelectProxyAsync(ObjectExplorerNode serverRoot, string proxyName) =>
        RefreshAndSelectAgentObjectAsync(serverRoot, ObjectExplorerFolderKind.AgentProxies, "Proxy", proxyName);

    private async Task RefreshAndSelectAgentObjectAsync(ObjectExplorerNode serverRoot, ObjectExplorerFolderKind folderKind,
        string keyPrefix, string alertName)
    {
        ArgumentNullException.ThrowIfNull(serverRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(alertName);
        if (!Contains(serverRoot) || FindAgentNode(serverRoot) is not { } agent)
            return;

        serverRoot.SetExpandedSilently(true);
        if (agent.NeedsLoadOnExpand)
            await StartFolderLoadAsync(agent, isRefresh: false, restore: null).ConfigureAwait(false);
        agent.SetExpandedSilently(true);
        if (agent.Children.FirstOrDefault(child => child.FolderKind == folderKind) is not { } alerts)
            return;

        alerts.SetExpandedSilently(true);
        var restore = new RefreshRestoreState
        {
            Expanded = CaptureExpandedBranches(alerts),
            SelectedPath = [$"{keyPrefix}:{alertName}"],
            FallbackSelectionNode = alerts,
            RestoreSelection = true
        };
        SelectedNode = alerts;
        await StartFolderLoadAsync(alerts, isRefresh: true, restore: restore).ConfigureAwait(false);

        bool IsMatch(ObjectExplorerNode child) =>
            child.FolderKind == ObjectExplorerFolderKind.None &&
            string.Equals(child.ObjectName, alertName, StringComparison.OrdinalIgnoreCase);

        RunOnModelThread(() =>
        {
            // Proxies hold their items one level down, in subsystem folders (P2-013 §4).
            var match = alerts.Children.FirstOrDefault(IsMatch)
                ?? alerts.Children.Where(AgentProxies.IsProxyGroup).SelectMany(group => group.Children).FirstOrDefault(IsMatch);
            if (match == null)
                return;
            match.Parent?.SetExpandedSilently(true);
            SelectedNode = match;
        });
    }

    private void AddAgentNode(ObjectExplorerNode root, ServerFacts facts)
    {
        if (!ObjectExplorerAgent.HasAgentService(facts))
            return;
        root.Children.Insert(AgentInsertIndex(root), CreateAgentNode(root, facts));
    }

    /// <summary>The reference tree lists SQL Server Agent before XEvent Profiler (OE-002 §4).</summary>
    private static int AgentInsertIndex(ObjectExplorerNode root)
    {
        for (var i = 0; i < root.Children.Count; i++)
        {
            if (root.Children[i] is { Kind: ObjectExplorerNodeKind.Folder, FolderKind: ObjectExplorerFolderKind.XEventProfiler })
                return i;
        }
        return root.Children.Count;
    }

    /// <summary>Server Refresh re-reads the facts: the Agent node appears, disappears or switches its
    /// <c>(Agent XPs disabled)</c> text and icon when the engine changed (P2-013 §4).</summary>
    private void SyncAgentNode(ObjectExplorerNode root, ServerFacts facts)
    {
        var existing = FindAgentNode(root);
        if (!ObjectExplorerAgent.HasAgentService(facts))
        {
            if (existing != null)
                RemoveAgentNode(root, existing);
            return;
        }

        var (labelKey, _) = ObjectExplorerAgent.ResolveAgentLabel(facts);
        if (existing != null && string.Equals(existing.LabelKey, labelKey, StringComparison.Ordinal))
            return;

        var index = existing != null ? root.Children.IndexOf(existing) : AgentInsertIndex(root);
        if (existing != null)
            RemoveAgentNode(root, existing);
        root.Children.Insert(index, CreateAgentNode(root, facts));
    }

    private void RemoveAgentNode(ObjectExplorerNode root, ObjectExplorerNode agent)
    {
        CancelSubtreeLoads(agent);
        if (SelectedNode is { } selected && IsWithin(selected, agent))
            SelectedNode = root;
        root.Children.Remove(agent);
    }

    private static bool IsWithin(ObjectExplorerNode node, ObjectExplorerNode ancestor)
    {
        for (var current = node; current != null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
        }
        return false;
    }

    private ObjectExplorerNode CreateAgentNode(ObjectExplorerNode root, ServerFacts facts)
    {
        var (labelKey, defaultLabel) = ObjectExplorerAgent.ResolveAgentLabel(facts);
        return new ObjectExplorerNode(
            owner: this,
            parent: root,
            connection: null,
            kind: ObjectExplorerAgent.ResolveAgentKind(facts),
            folderKind: ObjectExplorerFolderKind.Agent,
            nodeKey: ObjectExplorerAgent.AgentNodeKey,
            text: ResolveText(_localize, labelKey, defaultLabel),
            labelKey: labelKey,
            hasLazyChildren: true,
            isExpanded: false);
    }
}
