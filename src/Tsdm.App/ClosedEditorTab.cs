using Avalonia.Platform.Storage;

namespace Tsdm.App;

/// <summary>Data needed to open a fresh editor after its previous tab has been closed.</summary>
internal sealed record ClosedEditorTab(
    IStorageFile? File,
    bool IsQuery,
    int Number,
    string? CustomName = null,
    string? InitialText = null);
