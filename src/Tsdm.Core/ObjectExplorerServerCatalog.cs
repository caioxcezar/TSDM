using System.Globalization;

namespace Tsdm.Core;

/// <summary>Builds the Server Objects and Management branches (OE-002 §4, §9).</summary>
public static class ObjectExplorerServerCatalog
{
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateServerObjectsFolders() =>
    [
        Folder(ObjectExplorerFolderKind.BackupDevices, "ObjectExplorerBackupDevices", "Backup Devices"),
        Folder(ObjectExplorerFolderKind.LinkedServers, "ObjectExplorerLinkedServers", "Linked Servers"),
        Folder(ObjectExplorerFolderKind.ServerTriggers, "ObjectExplorerServerTriggers", "Triggers")
    ];

    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateManagementFolders() =>
    [
        Folder(ObjectExplorerFolderKind.ExtendedEvents, "ObjectExplorerExtendedEvents", "Extended Events"),
        Folder(ObjectExplorerFolderKind.ErrorLogs, "ObjectExplorerErrorLogs", "Error Logs")
    ];

    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateExtendedEventsFolders() =>
    [
        Folder(ObjectExplorerFolderKind.EventSessions, "ObjectExplorerEventSessions", "Sessions")
    ];

    public static ObjectExplorerNodeDescriptor CreateObject(string name, ObjectExplorerNodeKind kind, int? id = null) =>
        new($"Object:{name}", name, kind, ObjectName: name, ObjectId: id);

    public static IReadOnlyList<ObjectExplorerNodeDescriptor> SortObjects(IEnumerable<ObjectExplorerNodeDescriptor> nodes) =>
        nodes.OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase).ToArray();

    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateErrorLogNodes(IEnumerable<int> archiveNumbers) =>
        archiveNumbers.Order().Select(CreateErrorLogNode).ToArray();

    private static ObjectExplorerNodeDescriptor CreateErrorLogNode(int archiveNumber)
    {
        var number = archiveNumber.ToString(CultureInfo.InvariantCulture);
        var key = $"ErrorLog:{number}";
        return archiveNumber == 0
            ? new(key, "Current", ObjectExplorerNodeKind.ErrorLog,
                LabelKey: "ObjectExplorerCurrentErrorLog", ObjectId: archiveNumber)
            : new(key, $"Archive #{number}", ObjectExplorerNodeKind.ErrorLog,
                LabelKey: "ObjectExplorerArchivedErrorLog", ObjectId: archiveNumber,
                LabelFormatArgument: number, DefaultLabelFormat: "Archive #{0}");
    }

    private static ObjectExplorerNodeDescriptor Folder(ObjectExplorerFolderKind kind, string labelKey, string text) =>
        new($"Folder:{kind}", text, ObjectExplorerNodeKind.Folder, kind, LabelKey: labelKey, HasLazyChildren: true);
}
