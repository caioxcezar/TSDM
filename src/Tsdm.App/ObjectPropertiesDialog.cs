using Avalonia.Automation;
using Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Read-only Properties task dialog for Object Explorer nodes (OE-004 §6.8–§6.10, DLG-002).
/// Dedicated editable dialogs (such as DLG-007 Login Properties in D-16) replace individual node types as they land.</summary>
internal static class ObjectPropertiesDialog
{
    private static readonly Uri ObjectExplorerHelpUri =
        new("https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer");

    private static readonly Uri LoginPropertiesHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/security/authentication-access/create-a-login");

    public static TaskDialogWindow<ReadOnlyPropertiesSession> Create(
        Localizer language,
        ObjectExplorerNode node,
        SettingsStore? settings = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(node);

        var serverConnection = node.ServerRoot.Connection;
        var facts = serverConnection?.Facts;
        var server = facts?.Server ?? node.ServerRoot.BaseText;
        var login = facts?.Login ?? string.Empty;
        var objectName = ResolveObjectName(node);
        var typeLabel = ResolveTypeLabel(language, node);
        var title = language.Format("ObjectPropertiesTitleFormat", typeLabel, objectName);

        var grid = new PropertyGrid(language, settings, settingsScope: "objectProperties")
        {
            Name = "ObjectPropertiesGrid"
        };
        grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectPropertiesPageGeneral"));
        grid.SetProperties(BuildEntries(language, node, server, objectName, typeLabel));

        var connectionFacts = new TaskDialogConnection(
            Server: server,
            Login: login,
            Version: facts?.ProductVersion ?? string.Empty,
            Edition: facts?.Edition ?? string.Empty,
            Spid: facts?.Spid ?? 0,
            Authentication: serverConnection?.Profile.Authentication.ToString() ?? string.Empty,
            Encryption: serverConnection?.Profile.Encryption.ToString(),
            Collation: string.Empty);

        var workflow = new TaskDialogWorkflow<ReadOnlyPropertiesSession>(
            open: _ => Task.FromResult(new TaskDialogSession<ReadOnlyPropertiesSession>(
                new ReadOnlyPropertiesSession(),
                connectionFacts,
                CanAlter: false)),
            apply: (_, _, _) => Task.CompletedTask,
            hasChanges: () => false);

        var helpUri = node.Kind is ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin
            ? LoginPropertiesHelpUri
            : ObjectExplorerHelpUri;

        var pages = new TaskDialogPage<ReadOnlyPropertiesSession>[]
        {
            new(
                Title: language["ObjectPropertiesPageGeneral"],
                Content: grid,
                HelpUri: helpUri)
        };

        return new TaskDialogWindow<ReadOnlyPropertiesSession>(
            title,
            server,
            login,
            pages,
            workflow,
            helpUri);
    }

    private static IReadOnlyList<PropertyGridEntry> BuildEntries(
        Localizer language,
        ObjectExplorerNode node,
        string server,
        string objectName,
        string typeLabel)
    {
        var category = new PropertyCategory("General", language["ObjectPropertiesCategoryGeneral"]);
        var entries = new List<PropertyGridEntry>
        {
            new("Name", language["ObjectPropertiesName"], category, language["ObjectPropertiesNameDescription"], objectName),
            new("Type", language["ObjectPropertiesType"], category, language["ObjectPropertiesTypeDescription"], typeLabel),
            new("Server", language["ObjectPropertiesServer"], category, language["ObjectPropertiesServerDescription"], server)
        };

        var databaseName = ResolveDatabaseName(node);
        if (!string.IsNullOrWhiteSpace(databaseName))
        {
            entries.Add(new PropertyGridEntry(
                "Database",
                language["ObjectPropertiesDatabase"],
                category,
                language["ObjectPropertiesDatabaseDescription"],
                databaseName));
        }

        if (!string.IsNullOrWhiteSpace(node.SchemaName))
        {
            entries.Add(new PropertyGridEntry(
                "Schema",
                language["ObjectPropertiesSchema"],
                category,
                language["ObjectPropertiesSchemaDescription"],
                node.SchemaName));
        }

        if (node.Kind is ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin
            or ObjectExplorerNodeKind.User or ObjectExplorerNodeKind.DisabledUser)
        {
            var status = node.Kind is ObjectExplorerNodeKind.DisabledLogin or ObjectExplorerNodeKind.DisabledUser
                ? language["ObjectPropertiesStatusDisabled"]
                : language["ObjectPropertiesStatusEnabled"];
            entries.Add(new PropertyGridEntry(
                "Status",
                language["ObjectPropertiesStatus"],
                category,
                language["ObjectPropertiesStatusDescription"],
                status));
        }

        return entries;
    }

    private static string ResolveObjectName(ObjectExplorerNode node)
    {
        if (!string.IsNullOrWhiteSpace(node.SchemaName) && !string.IsNullOrWhiteSpace(node.ObjectName))
            return $"{node.SchemaName}.{node.ObjectName}";
        if (!string.IsNullOrWhiteSpace(node.ObjectName))
            return node.ObjectName;
        return node.BaseText;
    }

    private static string? ResolveDatabaseName(ObjectExplorerNode node)
    {
        for (var current = node; current != null; current = current.Parent)
        {
            if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                return current.DatabaseName;
        }
        return null;
    }

    private static string ResolveTypeLabel(Localizer language, ObjectExplorerNode node) => node.Kind switch
    {
        ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin => language["ScriptObjectTypeLogin"],
        ObjectExplorerNodeKind.User or ObjectExplorerNodeKind.DisabledUser => language["ScriptObjectTypeUser"],
        ObjectExplorerNodeKind.Role when ObjectExplorerContextMenuBuilder.IsServerRole(node) => language["ScriptObjectTypeServerRole"],
        ObjectExplorerNodeKind.Role or ObjectExplorerNodeKind.ApplicationRole => language["ScriptObjectTypeDatabaseRole"],
        ObjectExplorerNodeKind.Schema => language["ScriptObjectTypeSchema"],
        ObjectExplorerNodeKind.StoredProcedure => language["ScriptObjectTypeStoredProcedure"],
        ObjectExplorerNodeKind.ScalarFunction or ObjectExplorerNodeKind.TableValuedFunction or ObjectExplorerNodeKind.AggregateFunction =>
            language["ScriptObjectTypeFunction"],
        ObjectExplorerNodeKind.Database or ObjectExplorerNodeKind.SystemDatabase or ObjectExplorerNodeKind.OfflineDatabase =>
            language["ScriptObjectTypeDatabase"],
        ObjectExplorerNodeKind.Table or ObjectExplorerNodeKind.SystemTable => language["ScriptObjectTypeTable"],
        ObjectExplorerNodeKind.View => language["ScriptObjectTypeView"],
        _ => language["ScriptObjectTypeObject"]
    };

    internal sealed class ReadOnlyPropertiesSession : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
