using System.Text;

namespace Tsdm.Core;

/// <summary>Built-in Output window channel identifiers (SH-002 §6, DLG-010 §5).</summary>
public static class OutputChannelIds
{
    public const string General = "general";
    public const string ObjectExplorer = "objectExplorer";
    public const string SqlClient = "sqlClient";
    public const string EntraInteractive = "entraInteractive";
    public const string MetadataQueries = "metadataQueries";
    public const string SqlParser = "sqlParser";
}

/// <summary>Metadata describing a selectable Output window channel.</summary>
public sealed record OutputChannelDescriptor(string Id, string? LabelKey, string FallbackLabel);

/// <summary>A single log entry routed to an Output window channel.</summary>
public sealed record OutputLogEntry(
    string Text,
    OutputLogLevelOption Level = OutputLogLevelOption.Information,
    bool IsError = false);

/// <summary>Event payload raised when an entry is appended to an Output window channel.</summary>
public sealed class OutputEntryAppendedEventArgs(string channelId, OutputLogEntry entry, bool trimmed) : EventArgs
{
    public string ChannelId { get; } = channelId;
    public OutputLogEntry Entry { get; } = entry;
    public bool Trimmed { get; } = trimmed;
}

/// <summary>Thread-safe, UI-independent store for Output window channels and routed messages
/// (SH-002 §6, DLG-010 §5).</summary>
public sealed class OutputLogStore
{
    public const int DefaultMaxEntriesPerChannel = 10_000;

    private readonly Lock _gate = new();
    private readonly SettingsStore? _settings;
    private readonly int _maxEntriesPerChannel;
    private readonly bool _sqlClientEnabledAtStartup;
    private readonly List<OutputChannelDescriptor> _channelOrder = [];
    private readonly Dictionary<string, ChannelBuffer> _channels = new(StringComparer.OrdinalIgnoreCase);
    private string _activeChannelId = OutputChannelIds.General;

    public OutputLogStore(SettingsStore? settings = null, int maxEntriesPerChannel = DefaultMaxEntriesPerChannel)
    {
        if (maxEntriesPerChannel <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxEntriesPerChannel));

        _settings = settings;
        _maxEntriesPerChannel = maxEntriesPerChannel;
        _sqlClientEnabledAtStartup = settings?.Get(SettingsStore.OutputWindowSqlClient) ?? true;

        RegisterBuiltInChannels();
    }

    /// <summary>Maximum number of entries retained per channel before oldest entries are discarded.</summary>
    public int MaxEntriesPerChannel => _maxEntriesPerChannel;

    /// <summary>Identifier of the currently selected Output window channel.</summary>
    public string ActiveChannelId
    {
        get
        {
            lock (_gate)
                return _activeChannelId;
        }
    }

    /// <summary>Raised when a new channel is registered.</summary>
    public event EventHandler<OutputChannelDescriptor>? ChannelRegistered;

    /// <summary>Raised when a message entry is appended to a channel.</summary>
    public event EventHandler<OutputEntryAppendedEventArgs>? EntryAppended;

    /// <summary>Raised when a channel's buffer is cleared.</summary>
    public event EventHandler<string>? ChannelCleared;

    /// <summary>Raised when <see cref="ActiveChannelId"/> changes.</summary>
    public event EventHandler<string>? ActiveChannelChanged;

    /// <summary>Returns a snapshot of all registered channels in display order.</summary>
    public IReadOnlyList<OutputChannelDescriptor> GetChannels()
    {
        lock (_gate)
            return [.. _channelOrder];
    }

    /// <summary>Registers a channel if it does not already exist, returning its descriptor.</summary>
    public OutputChannelDescriptor RegisterChannel(string id, string? labelKey = null, string? fallbackLabel = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var normalizedId = id.Trim();
        OutputChannelDescriptor descriptor;
        bool added;

        lock (_gate)
        {
            if (_channels.TryGetValue(normalizedId, out var existing))
                return existing.Descriptor;

            descriptor = new OutputChannelDescriptor(
                normalizedId,
                string.IsNullOrWhiteSpace(labelKey) ? null : labelKey,
                string.IsNullOrWhiteSpace(fallbackLabel) ? normalizedId : fallbackLabel);
            _channels[normalizedId] = new ChannelBuffer(descriptor);
            _channelOrder.Add(descriptor);
            added = true;
        }

        if (added)
            ChannelRegistered?.Invoke(this, descriptor);
        return descriptor;
    }

    /// <summary>Selects the active channel by identifier. Returns <c>false</c> when unknown.</summary>
    public bool SelectChannel(string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId))
            return false;

        string? changedTo = null;
        lock (_gate)
        {
            if (!_channels.TryGetValue(channelId.Trim(), out var buffer))
                return false;

            if (!string.Equals(_activeChannelId, buffer.Descriptor.Id, StringComparison.OrdinalIgnoreCase))
            {
                _activeChannelId = buffer.Descriptor.Id;
                changedTo = _activeChannelId;
            }
        }

        if (changedTo != null)
            ActiveChannelChanged?.Invoke(this, changedTo);
        return true;
    }

    /// <summary>Evaluates whether messages at <paramref name="level"/> are currently accepted by
    /// <paramref name="channelId"/> according to DLG-010 Output Window settings.</summary>
    public bool IsChannelEnabled(string channelId, OutputLogLevelOption level = OutputLogLevelOption.Information)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        if (_settings == null)
        {
            return !IsTraceLevelChannel(channelId) || level != OutputLogLevelOption.None;
        }

        if (string.Equals(channelId, OutputChannelIds.General, StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.Equals(channelId, OutputChannelIds.ObjectExplorer, StringComparison.OrdinalIgnoreCase))
            return _settings.Get(SettingsStore.OutputWindowObjectExplorer);
        if (string.Equals(channelId, OutputChannelIds.SqlClient, StringComparison.OrdinalIgnoreCase))
            return _sqlClientEnabledAtStartup;
        if (string.Equals(channelId, OutputChannelIds.EntraInteractive, StringComparison.OrdinalIgnoreCase))
            return _settings.Get(SettingsStore.OutputWindowEntraInteractive);
        if (string.Equals(channelId, OutputChannelIds.MetadataQueries, StringComparison.OrdinalIgnoreCase))
            return AcceptsTraceLevel(_settings.Get(SettingsStore.OutputWindowMetadataQueries), level);
        if (string.Equals(channelId, OutputChannelIds.SqlParser, StringComparison.OrdinalIgnoreCase))
            return AcceptsTraceLevel(_settings.Get(SettingsStore.OutputWindowSqlParser), level);

        return true;
    }

    /// <summary>Routes a message line to <paramref name="channelId"/>. Returns <c>true</c> if the
    /// message was recorded, or <c>false</c> if filtered out by channel settings.</summary>
    public bool WriteLine(
        string channelId,
        string message,
        OutputLogLevelOption level = OutputLogLevelOption.Information,
        bool? isError = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        var normalizedId = channelId.Trim();
        var descriptor = RegisterChannel(normalizedId);

        if (!IsChannelEnabled(descriptor.Id, level))
            return false;

        var normalizedText = (message ?? string.Empty).ReplaceLineEndings("\n");
        var entry = new OutputLogEntry(
            normalizedText,
            level,
            isError ?? (level is OutputLogLevelOption.Critical or OutputLogLevelOption.Error));

        bool trimmed = false;
        lock (_gate)
        {
            var buffer = _channels[descriptor.Id];
            buffer.Entries.Enqueue(entry);
            while (buffer.Entries.Count > _maxEntriesPerChannel)
            {
                buffer.Entries.Dequeue();
                trimmed = true;
            }
        }

        EntryAppended?.Invoke(this, new OutputEntryAppendedEventArgs(descriptor.Id, entry, trimmed));
        return true;
    }

    /// <summary>Returns a snapshot of entries stored in <paramref name="channelId"/>.</summary>
    public IReadOnlyList<OutputLogEntry> GetEntries(string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId))
            return [];

        lock (_gate)
        {
            return _channels.TryGetValue(channelId.Trim(), out var buffer)
                ? [.. buffer.Entries]
                : [];
        }
    }

    /// <summary>Returns the concatenated log text for <paramref name="channelId"/>.</summary>
    public string GetText(string channelId)
    {
        var entries = GetEntries(channelId);
        if (entries.Count == 0)
            return string.Empty;

        var builder = new StringBuilder();
        foreach (var entry in entries)
        {
            builder.Append(entry.Text);
            builder.Append('\n');
        }
        return builder.ToString();
    }

    /// <summary>Clears all entries in <paramref name="channelId"/>.</summary>
    public void Clear(string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId))
            return;

        string? clearedId = null;
        lock (_gate)
        {
            if (_channels.TryGetValue(channelId.Trim(), out var buffer))
            {
                buffer.Entries.Clear();
                clearedId = buffer.Descriptor.Id;
            }
        }

        if (clearedId != null)
            ChannelCleared?.Invoke(this, clearedId);
    }

    /// <summary>Clears all entries in the currently active channel.</summary>
    public void ClearActiveChannel() => Clear(ActiveChannelId);

    /// <summary>Clears every registered channel.</summary>
    public void ClearAll()
    {
        List<string> cleared;
        lock (_gate)
        {
            cleared = new List<string>(_channelOrder.Count);
            foreach (var descriptor in _channelOrder)
            {
                _channels[descriptor.Id].Entries.Clear();
                cleared.Add(descriptor.Id);
            }
        }

        foreach (var id in cleared)
            ChannelCleared?.Invoke(this, id);
    }

    private void RegisterBuiltInChannels()
    {
        RegisterChannel(OutputChannelIds.General, "OutputChannelGeneral", "General");
        RegisterChannel(OutputChannelIds.ObjectExplorer, "OptionsSettingOutputObjectExplorer", "Object Explorer");
        RegisterChannel(OutputChannelIds.SqlClient, "OptionsSettingOutputSqlClient", "SQL Client");
        RegisterChannel(OutputChannelIds.EntraInteractive, "OptionsSettingOutputEntraInteractive", "Microsoft Entra Interactive authentication");
        RegisterChannel(OutputChannelIds.MetadataQueries, "OptionsSettingOutputMetadataQueries", "Metadata queries");
        RegisterChannel(OutputChannelIds.SqlParser, "OptionsSettingOutputSqlParser", "SQL Parser");
    }

    private static bool IsTraceLevelChannel(string channelId) =>
        string.Equals(channelId, OutputChannelIds.MetadataQueries, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(channelId, OutputChannelIds.SqlParser, StringComparison.OrdinalIgnoreCase);

    private static bool AcceptsTraceLevel(OutputLogLevelOption configured, OutputLogLevelOption level) =>
        configured != OutputLogLevelOption.None &&
        level != OutputLogLevelOption.None &&
        level <= configured;

    private sealed class ChannelBuffer(OutputChannelDescriptor descriptor)
    {
        public OutputChannelDescriptor Descriptor { get; } = descriptor;
        public Queue<OutputLogEntry> Entries { get; } = new();
    }
}
