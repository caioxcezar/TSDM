using System.Globalization;

namespace Tsdm.Core;

public sealed record ServerLogicalProcessor(int Id, int NumaNode, bool IsOnline);

public sealed record ServerProcessorTopology(
    IReadOnlyList<ServerLogicalProcessor> Processors, bool IsManual, bool SupportsIoAffinity);

public sealed partial class ServerConfigurationModel
{
    private readonly HashSet<int> _selectedProcessors = [];
    private readonly HashSet<int> _originalProcessors = [];
    private bool _automaticProcessors = true;
    private bool _originalAutomaticProcessors = true;

    public ServerProcessorTopology? ProcessorTopology { get; private set; }

    public bool CanEditProcessorAffinity => ProcessorTopology?.Processors.Count > 1;

    public bool CanEditIoAffinity => CanEditProcessorAffinity && ProcessorTopology is { SupportsIoAffinity: true } topology &&
        topology.Processors.All(cpu => cpu.Id is >= 0 and < 64) &&
        GetOption(ServerConfigurationNames.IoAffinityMask) != null &&
        (topology.Processors.All(cpu => cpu.Id < 32) || GetOption(ServerConfigurationNames.IoAffinity64Mask) != null);

    public bool ProcessorAutomatic(bool running) => running
        ? ProcessorTopology?.IsManual != true : _automaticProcessors;

    public bool IoAutomatic(bool running) => IoMask(running) == 0;

    private bool ProcessorAffinityChanged => ProcessorTopology != null &&
        (_automaticProcessors != _originalAutomaticProcessors ||
         (!_automaticProcessors && !_selectedProcessors.SetEquals(_originalProcessors)));

    public bool ProcessorSelected(ServerLogicalProcessor cpu, bool running) =>
        running ? cpu.IsOnline : _automaticProcessors || _selectedProcessors.Contains(cpu.Id);

    public bool IoSelected(ServerLogicalProcessor cpu, bool running) =>
        IoAutomatic(running) || cpu.Id is >= 0 and < 64 && (IoMask(running) & (1UL << cpu.Id)) != 0;

    public void SetAutomaticProcessors(bool enabled)
    {
        if (CanEditProcessorAffinity)
            Set(ref _automaticProcessors, enabled);
    }

    public void SetProcessorSelected(int id, bool selected)
    {
        if (!CanEditProcessorAffinity || _automaticProcessors || !ProcessorTopology!.Processors.Any(cpu => cpu.Id == id))
            return;
        if (selected ? _selectedProcessors.Add(id) : _selectedProcessors.Remove(id))
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetAutomaticIo(bool enabled)
    {
        if (!CanEditIoAffinity)
            return;
        if (enabled)
        {
            SetIoMask(0);
            return;
        }

        // Keep process affinity and I/O affinity disjoint when starting a manual mask.
        var candidate = ProcessorTopology!.Processors.FirstOrDefault(cpu => !_selectedProcessors.Contains(cpu.Id))
            ?? ProcessorTopology.Processors[0];
        SetIoMask(1UL << candidate.Id);
    }

    public void SetIoSelected(int id, bool selected)
    {
        if (!CanEditIoAffinity || id is < 0 or >= 64 || IoAutomatic(false))
            return;
        var bit = 1UL << id;
        var mask = IoMask(false);
        SetIoMask(selected ? mask | bit : mask & ~bit);
    }

    public string? ValidateProcessors(Func<string, string> localize)
    {
        if (ProcessorAffinityChanged && !_automaticProcessors && _selectedProcessors.Count == 0)
            return localize("ServerPropertiesProcessorSelectionRequired");
        if ((ProcessorAffinityChanged || IsChanged(ServerConfigurationNames.IoAffinityMask) ||
             IsChanged(ServerConfigurationNames.IoAffinity64Mask)) && !_automaticProcessors &&
            _selectedProcessors.Any(id => id is >= 0 and < 64 && (IoMask(false) & (1UL << id)) != 0))
            return localize("ServerPropertiesProcessorIoOverlap");
        return Validate(ServerConfigurationNames.ProcessorsPage, localize);
    }

    private void LoadProcessorTopology(ServerProcessorTopology? topology)
    {
        ProcessorTopology = topology;
        _originalProcessors.Clear();
        var configuredMask = Mask(ServerConfigurationNames.AffinityMask, ServerConfigurationNames.Affinity64Mask, false);
        _automaticProcessors = configuredMask == 0 && topology?.IsManual != true;
        _originalAutomaticProcessors = _automaticProcessors;
        foreach (var cpu in topology?.Processors ?? [])
        {
            if (configuredMask == 0 ? cpu.IsOnline : cpu.Id is >= 0 and < 64 && (configuredMask & (1UL << cpu.Id)) != 0)
                _originalProcessors.Add(cpu.Id);
        }
        _selectedProcessors.Clear();
        _selectedProcessors.UnionWith(_originalProcessors);
    }

    private ulong IoMask(bool running) => Mask(ServerConfigurationNames.IoAffinityMask, ServerConfigurationNames.IoAffinity64Mask, running);

    private ulong Mask(string low, string high, bool running)
    {
        var readLow = running ? GetRunningValue(low) : GetValue(low);
        var readHigh = running ? GetRunningValue(high) : GetValue(high);
        return unchecked((uint)readLow | ((ulong)(uint)readHigh << 32));
    }

    private void SetIoMask(ulong mask)
    {
        SetValue(ServerConfigurationNames.IoAffinityMask, unchecked((int)mask));
        SetValue(ServerConfigurationNames.IoAffinity64Mask, unchecked((int)(mask >> 32)));
    }

    private string BuildProcessorAffinityStatement() => _automaticProcessors
        ? "ALTER SERVER CONFIGURATION SET PROCESS AFFINITY CPU = AUTO;"
        : "ALTER SERVER CONFIGURATION SET PROCESS AFFINITY CPU = " +
          string.Join(", ", _selectedProcessors.Order().Select(id => id.ToString(CultureInfo.InvariantCulture))) + ";";
}
