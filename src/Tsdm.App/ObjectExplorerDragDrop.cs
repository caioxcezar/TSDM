using System.Collections.Concurrent;
using Avalonia.Input;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Shared drag-and-drop payload helpers for dragging Object Explorer nodes into a query editor (OE-001 §7).</summary>
internal static class ObjectExplorerDragDrop
{
    private sealed record DeferredColumnsDrag(ObjectExplorerNode Node, bool PrependSchema, bool SurroundWithBrackets);

    internal static readonly DataFormat<string> NodeTextFormat =
        DataFormat.CreateStringApplicationFormat("tsdm-object-explorer-name");

    internal static readonly DataFormat<string> DeferredColumnsTokenFormat =
        DataFormat.CreateStringApplicationFormat("tsdm-object-explorer-columns-token");

    private static readonly ConcurrentDictionary<string, DeferredColumnsDrag> DeferredDrags = new(StringComparer.Ordinal);

    internal static DataTransfer? CreateDataTransfer(
        ObjectExplorerNode node,
        SettingsStore? settings,
        out string? deferredToken)
    {
        ArgumentNullException.ThrowIfNull(node);

        deferredToken = null;
        var prependSchema = settings?.Get(SettingsStore.ObjectExplorerDragPrependSchema)
            ?? SettingsStore.ObjectExplorerDragPrependSchema.DefaultValue;
        var surroundWithBrackets = settings?.Get(SettingsStore.ObjectExplorerDragSurroundBrackets)
            ?? SettingsStore.ObjectExplorerDragSurroundBrackets.DefaultValue;

        if (ObjectExplorerCommands.FormatDraggedNode(node, prependSchema, surroundWithBrackets) is { } text)
        {
            var data = new DataTransfer();
            data.Add(DataTransferItem.Create(NodeTextFormat, text));
            data.Add(DataTransferItem.CreateText(text));
            return data;
        }

        if (ObjectExplorerCommands.NeedsLazyColumnsLoadForDrag(node))
        {
            var token = Guid.NewGuid().ToString("N");
            DeferredDrags[token] = new DeferredColumnsDrag(node, prependSchema, surroundWithBrackets);
            deferredToken = token;

            var data = new DataTransfer();
            data.Add(DataTransferItem.Create(DeferredColumnsTokenFormat, token));
            return data;
        }

        return null;
    }

    internal static void ReleaseDeferredToken(string? token)
    {
        if (!string.IsNullOrEmpty(token))
            DeferredDrags.TryRemove(token, out _);
    }

    internal static bool CanAcceptDrop(IDataTransfer? dataTransfer) =>
        dataTransfer != null &&
        (dataTransfer.TryGetValue(NodeTextFormat) != null ||
         (dataTransfer.TryGetValue(DeferredColumnsTokenFormat) is { } token && DeferredDrags.ContainsKey(token)));

    internal static bool TryGetImmediateDropText(IDataTransfer dataTransfer, out string text)
    {
        if (dataTransfer.TryGetValue(NodeTextFormat) is { Length: > 0 } value)
        {
            text = value;
            return true;
        }

        text = string.Empty;
        return false;
    }

    internal static Task<string?>? TryBeginDeferredDropAsync(
        IDataTransfer dataTransfer,
        CancellationToken cancellationToken = default)
    {
        if (dataTransfer.TryGetValue(DeferredColumnsTokenFormat) is not { } token ||
            !DeferredDrags.TryRemove(token, out var deferred))
        {
            return null;
        }

        return ObjectExplorerCommands.FormatDraggedNodeAsync(
            deferred.Node,
            deferred.PrependSchema,
            deferred.SurroundWithBrackets,
            cancellationToken);
    }
}
