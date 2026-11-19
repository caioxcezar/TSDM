using Tsdm.Core;

namespace Tsdm.App;

public static class ObjectExplorerIconAssets
{
    public static Uri For(ObjectExplorerNodeKind kind) =>
        new($"avares://Tsdm.App/Assets/ObjectExplorer/{ObjectExplorerIcons.KeyFor(kind)}.svg");
}
