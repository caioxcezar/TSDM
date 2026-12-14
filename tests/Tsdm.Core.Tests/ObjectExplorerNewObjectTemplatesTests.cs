using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed partial class ObjectExplorerNewObjectTemplatesTests
{
    private static readonly HashSet<string> DesignerOrDialogNewCommands = new(StringComparer.Ordinal)
    {
        "NewDatabase",
        ObjectExplorerContextMenuBuilder.NewTableCommandName,
        ObjectExplorerContextMenuBuilder.NewColumnCommandName,
        ObjectExplorerContextMenuBuilder.NewForeignKeyCommandName,
        ObjectExplorerContextMenuBuilder.NewConstraintCommandName,
        "NewLogin"
    };

    [Fact]
    public void O18_AllTemplatesParseAsValidTsqlAndResolvePlainExampleNamesByDefault()
    {
        Assert.False(ObjectExplorerNewObjectTemplates.DefaultKeepPlaceholders);
        var parser = new TSql160Parser(initialQuotedIdentifiers: true);

        foreach (var command in ObjectExplorerNewObjectTemplates.CommandNames)
        {
            Assert.True(ObjectExplorerNewObjectTemplates.IsKnownCommand(command));

            var sql = ObjectExplorerNewObjectTemplates.TryBuildTemplate(
                command,
                databaseName: "Sales",
                tableSchema: "dbo",
                tableName: "Customer");
            Assert.NotNull(sql);
            Assert.DoesNotMatch(PlaceholderRegex(), sql);
            Assert.DoesNotContain("SSMS", sql, StringComparison.OrdinalIgnoreCase);

            var batches = BatchSplitter.Split(sql, BatchSplitter.DefaultSeparator);
            Assert.NotEmpty(batches);
            foreach (var batch in batches)
            {
                using var reader = new StringReader(batch.Text);
                parser.Parse(reader, out var errors);
                Assert.True(
                    errors.Count == 0,
                    $"Template '{command}' had T-SQL parse errors: {string.Join("; ", errors.Select(e => e.Message))}\n{batch.Text}");
            }
        }
    }

    [Fact]
    public void O18_PlaceholderModeRetainsTemplateParameterTokensAndResolvesToDefaultSql()
    {
        foreach (var command in ObjectExplorerNewObjectTemplates.CommandNames)
        {
            var withPlaceholders = ObjectExplorerNewObjectTemplates.TryBuildTemplate(
                command,
                databaseName: "Sales",
                tableSchema: "dbo",
                tableName: "Customer",
                keepPlaceholders: true);
            var resolved = ObjectExplorerNewObjectTemplates.TryBuildTemplate(
                command,
                databaseName: "Sales",
                tableSchema: "dbo",
                tableName: "Customer",
                keepPlaceholders: false);

            Assert.NotNull(withPlaceholders);
            Assert.NotNull(resolved);
            Assert.Matches(PlaceholderRegex(), withPlaceholders);
            Assert.Equal(resolved, ObjectExplorerNewObjectTemplates.ResolvePlaceholders(withPlaceholders));
        }
    }

    [Fact]
    public void O18_TryCreateOpenRequestSelectsDatabaseAndScopeFromTreeNode()
    {
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(new StubConnection());
        var databases = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        var sales = AddChild(databases, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database, "Sales", database: "Sales");
        var reporting = AddChild(databases, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database, "Reporting", database: "Reporting");

        var synonyms = AddChild(sales, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Synonyms, "Synonyms", database: "Sales", supportsFiltering: true);
        var views = AddChild(reporting, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Views, "Views", database: "Reporting", supportsFiltering: true);
        var serverSecurity = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Security);
        var serverRoles = AddChild(serverSecurity, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.ServerRoles, "Server Roles", supportsFiltering: true);

        var synonymRequest = ObjectExplorerNewObjectTemplates.TryCreateOpenRequest(
            ObjectExplorerNewObjectTemplates.NewSynonymCommandName, synonyms);
        Assert.NotNull(synonymRequest);
        Assert.False(synonymRequest.IsServerScoped);
        Assert.Equal("Sales", synonymRequest.DatabaseName);
        Assert.StartsWith("USE [Sales]\nGO\n", synonymRequest.Sql, StringComparison.Ordinal);
        Assert.Contains("CREATE SYNONYM [dbo].[SynonymName]", synonymRequest.Sql, StringComparison.Ordinal);

        var viewRequest = ObjectExplorerNewObjectTemplates.TryCreateOpenRequest(
            ObjectExplorerNewObjectTemplates.NewViewCommandName, views);
        Assert.NotNull(viewRequest);
        Assert.False(viewRequest.IsServerScoped);
        Assert.Equal("Reporting", viewRequest.DatabaseName);
        Assert.StartsWith("USE [Reporting]\nGO\n", viewRequest.Sql, StringComparison.Ordinal);
        Assert.Contains("CREATE VIEW [dbo].[ViewName]", viewRequest.Sql, StringComparison.Ordinal);

        var roleRequest = ObjectExplorerNewObjectTemplates.TryCreateOpenRequest(
            ObjectExplorerNewObjectTemplates.NewServerRoleCommandName, serverRoles);
        Assert.NotNull(roleRequest);
        Assert.True(roleRequest.IsServerScoped);
        Assert.Null(roleRequest.DatabaseName);
        Assert.DoesNotContain("USE [", roleRequest.Sql, StringComparison.Ordinal);
        Assert.Contains("CREATE SERVER ROLE [ServerRoleName];", roleRequest.Sql, StringComparison.Ordinal);

        // Server-scoped template ignores any database context even if invoked from a database node.
        var roleFromDb = ObjectExplorerNewObjectTemplates.TryCreateOpenRequest(
            ObjectExplorerNewObjectTemplates.NewServerRoleCommandName, synonyms);
        Assert.NotNull(roleFromDb);
        Assert.True(roleFromDb.IsServerScoped);
        Assert.Null(roleFromDb.DatabaseName);
        Assert.DoesNotContain("USE [Sales]", roleFromDb.Sql, StringComparison.Ordinal);
    }

    [Fact]
    public void O18_TableAndViewScopedTemplatesEscapeBracketsAndAdaptForViewsAndSchemaGroups()
    {
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(new StubConnection());
        var databases = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        var db = AddChild(databases, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database, "App]Db", database: "App]Db");

        // Table under a SchemaGroup folder (Group by Schema ON) with ']' in schema and table names.
        var tables = AddChild(db, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables, "Tables", database: "App]Db", supportsFiltering: true);
        var group = AddChild(tables, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.SchemaGroup, "Sales]1", database: "App]Db", schema: "Sales]1");
        var table = AddChild(group, ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table, "Order]Details",
            database: "App]Db", schema: "Sales]1", objectName: "Order]Details");
        var tableTriggers = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Triggers, "Triggers", database: "App]Db");
        var tableIndexes = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Indexes, "Indexes", database: "App]Db");
        var tableStats = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Statistics, "Statistics", database: "App]Db");

        var triggerSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate(ObjectExplorerNewObjectTemplates.NewTriggerCommandName, tableTriggers)!;
        Assert.StartsWith("USE [App]]Db]\nGO\n", triggerSql, StringComparison.Ordinal);
        Assert.Contains("CREATE TRIGGER [Sales]]1].[TriggerName]\n    ON [Sales]]1].[Order]]Details]\n    AFTER INSERT, UPDATE, DELETE", triggerSql, StringComparison.Ordinal);

        var clusteredSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate(ObjectExplorerNewObjectTemplates.NewClusteredIndexCommandName, tableIndexes)!;
        Assert.Contains("CREATE CLUSTERED INDEX [IndexName]\n    ON [Sales]]1].[Order]]Details]", clusteredSql, StringComparison.Ordinal);

        var statsSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate(ObjectExplorerNewObjectTemplates.NewStatisticsCommandName, tableStats)!;
        Assert.Contains("CREATE STATISTICS [StatisticsName]\n    ON [Sales]]1].[Order]]Details]", statsSql, StringComparison.Ordinal);

        // View child folders use INSTEAD OF trigger and UNIQUE CLUSTERED index.
        var views = AddChild(db, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Views, "Views", database: "App]Db", supportsFiltering: true);
        var view = AddChild(views, ObjectExplorerNodeKind.View, ObjectExplorerFolderKind.View, "Reporting.vOrders",
            database: "App]Db", schema: "Reporting", objectName: "vOrders");
        var viewTriggers = AddChild(view, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Triggers, "Triggers", database: "App]Db");
        var viewIndexes = AddChild(view, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Indexes, "Indexes", database: "App]Db");

        var viewTriggerSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate(ObjectExplorerNewObjectTemplates.NewTriggerCommandName, viewTriggers)!;
        Assert.Contains("ON [Reporting].[vOrders]\n    INSTEAD OF INSERT", viewTriggerSql, StringComparison.Ordinal);

        var viewIndexSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate(ObjectExplorerNewObjectTemplates.NewClusteredIndexCommandName, viewIndexes)!;
        Assert.Contains("CREATE UNIQUE CLUSTERED INDEX [IndexName]\n    ON [Reporting].[vOrders]", viewIndexSql, StringComparison.Ordinal);
    }

    [Fact]
    public void O18_ScriptingSettingsControlUseDatabaseDelimitersAndBatchSeparator()
    {
        var noUse = ScriptingSettings.Default with { ScriptUseDatabase = false };
        var sqlNoUse = ObjectExplorerNewObjectTemplates.TryBuildTemplate(
            ObjectExplorerNewObjectTemplates.NewStoredProcedureCommandName, "Sales", settings: noUse)!;
        Assert.DoesNotContain("USE [Sales]", sqlNoUse, StringComparison.Ordinal);
        Assert.Contains("CREATE PROCEDURE [dbo].[ProcedureName]", sqlNoUse, StringComparison.Ordinal);

        var noDelimiter = ScriptingSettings.Default with { DelimitStatements = false };
        var sqlNoDelimiter = ObjectExplorerNewObjectTemplates.TryBuildTemplate(
            ObjectExplorerNewObjectTemplates.NewViewCommandName, "Sales", settings: noDelimiter)!;
        Assert.DoesNotContain("\nGO\n", sqlNoDelimiter, StringComparison.Ordinal);
        Assert.Contains("USE [Sales]\n\nSET ANSI_NULLS ON", sqlNoDelimiter, StringComparison.Ordinal);

        var customSeparator = ScriptingSettings.Default with { BatchSeparator = "RUN" };
        var sqlCustom = ObjectExplorerNewObjectTemplates.TryBuildTemplate(
            ObjectExplorerNewObjectTemplates.NewSequenceCommandName, "Sales", settings: customSeparator)!;
        Assert.StartsWith("USE [Sales]\nRUN\n", sqlCustom, StringComparison.Ordinal);
        Assert.EndsWith("RUN\n", sqlCustom, StringComparison.Ordinal);

        // SettingsStore QueryExecutionBatchSeparator flows into ScriptingSettings.FromSettings.
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var store = new SettingsStore(new AppPaths(dir.FullName, dir.FullName, dir.FullName, dir.FullName), _ => { });
            store.Set(SettingsStore.QueryExecutionBatchSeparator, "BATCH");
            store.Set(ScriptingSettings.SettingFor("scriptUseDatabase"), false);
            var effective = ScriptingSettings.FromSettings(store);
            Assert.Equal("BATCH", effective.BatchSeparator);
            Assert.False(effective.ScriptUseDatabase);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void O18_OtherObjectMenusMatchOE004AndExposeNewTemplateCommands()
    {
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(new StubConnection());
        var databases = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        var sales = AddChild(databases, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database, "Sales", database: "Sales");

        // Synonyms folder & Synonym node (OE-004 §6.4, §6.11)
        var synonymsFolder = AddChild(sales, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Synonyms, "Synonyms", database: "Sales", supportsFiltering: true);
        Assert.Equal(
            ["New Synonym...", "---", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(synonymsFolder).Select(i => i.DefaultLabel).ToArray());

        var synonym = AddChild(synonymsFolder, ObjectExplorerNodeKind.Synonym, ObjectExplorerFolderKind.None, "dbo.ActiveCustomer",
            database: "Sales", schema: "dbo", objectName: "ActiveCustomer");
        var synonymMenu = ObjectExplorerContextMenuBuilder.Build(synonym);
        Assert.Equal(
            ["New Synonym...", "Script Synonym as", "---", "Delete", "---", "Refresh", "Properties"],
            synonymMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.DoesNotContain(synonymMenu, i => i.IsDefault);

        // Database Triggers folder & Database Trigger node (OE-004 §6.4, §6.6)
        var programmability = AddChild(sales, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Programmability, "Programmability", database: "Sales");
        var dbTriggersFolder = AddChild(programmability, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.DatabaseTriggers, "Database Triggers", database: "Sales");
        Assert.Equal(
            ["New Database Trigger...", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(dbTriggersFolder).Select(i => i.DefaultLabel).ToArray());

        var dbTrigger = AddChild(dbTriggersFolder, ObjectExplorerNodeKind.Trigger, ObjectExplorerFolderKind.None, "TR_AuditDdl",
            database: "Sales", objectName: "TR_AuditDdl");
        var dbTriggerMenu = ObjectExplorerContextMenuBuilder.Build(dbTrigger);
        Assert.Equal(
            ["New Database Trigger...", "Modify", "Script Trigger as", "---", "Delete", "---", "Refresh"],
            dbTriggerMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Modify", Assert.Single(dbTriggerMenu, i => i.IsDefault).DefaultLabel);

        // User-Defined Data Types, User-Defined Table Types, and Sequences (OE-004 §6.4, §6.11)
        var types = AddChild(programmability, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Types, "Types", database: "Sales");
        var uddtFolder = AddChild(types, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.UserDefinedDataTypes, "User-Defined Data Types", database: "Sales", supportsFiltering: true);
        var udttFolder = AddChild(types, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.UserDefinedTableTypes, "User-Defined Table Types", database: "Sales", supportsFiltering: true);
        var seqFolder = AddChild(programmability, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Sequences, "Sequences", database: "Sales", supportsFiltering: true);

        var uddt = AddChild(uddtFolder, ObjectExplorerNodeKind.DataType, ObjectExplorerFolderKind.None, "dbo.Email",
            database: "Sales", schema: "dbo", objectName: "Email");
        var uddtMenu = ObjectExplorerContextMenuBuilder.Build(uddt);
        Assert.Equal(
            ["New User-Defined Data Type...", "Script Type as", "View Dependencies", "---", "Delete", "---", "Refresh"],
            uddtMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.DoesNotContain(uddtMenu, i => i.IsDefault);

        var udtt = AddChild(udttFolder, ObjectExplorerNodeKind.TableType, ObjectExplorerFolderKind.None, "dbo.IdList",
            database: "Sales", schema: "dbo", objectName: "IdList");
        var udttMenu = ObjectExplorerContextMenuBuilder.Build(udtt);
        Assert.Equal(
            ["New User-Defined Table Type...", "Script Type as", "View Dependencies", "---", "Delete", "---", "Refresh"],
            udttMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.DoesNotContain(udttMenu, i => i.IsDefault);

        var sequence = AddChild(seqFolder, ObjectExplorerNodeKind.Sequence, ObjectExplorerFolderKind.None, "dbo.OrderNumber",
            database: "Sales", schema: "dbo", objectName: "OrderNumber");
        var seqMenu = ObjectExplorerContextMenuBuilder.Build(sequence);
        Assert.Equal(
            ["New Sequence...", "Script Sequence as", "View Dependencies", "---", "Delete", "---", "Refresh"],
            seqMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.DoesNotContain(seqMenu, i => i.IsDefault);
    }

    [Fact]
    public void O18_EveryMenuNewObjectCommandIsEitherDesignerDialogOrKnownTemplate()
    {
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(new StubConnection());
        var databases = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        var sales = AddChild(databases, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database, "Sales", database: "Sales");
        var programmability = AddChild(sales, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Programmability, "Programmability", database: "Sales");
        var dbTriggers = AddChild(programmability, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.DatabaseTriggers, "Database Triggers", database: "Sales");
        var dbTrigger = AddChild(dbTriggers, ObjectExplorerNodeKind.Trigger, ObjectExplorerFolderKind.None, "TR_Audit", database: "Sales", objectName: "TR_Audit");

        var seenTemplateCommands = new HashSet<string>(StringComparer.Ordinal);

        void Collect(IReadOnlyList<ObjectExplorerContextMenuItem> items)
        {
            foreach (var item in items)
            {
                if (item.CommandName is { } cmd && cmd.StartsWith("New", StringComparison.Ordinal)
                    && !DesignerOrDialogNewCommands.Contains(cmd))
                {
                    Assert.True(
                        ObjectExplorerNewObjectTemplates.IsKnownCommand(cmd),
                        $"Context menu item '{item.DefaultLabel}' references unregistered template command '{cmd}'.");
                    seenTemplateCommands.Add(cmd);
                }

                if (item.Children != null)
                    Collect(item.Children);
            }
        }

        foreach (var folderKind in Enum.GetValues<ObjectExplorerFolderKind>())
        {
            var node = AddChild(sales, ObjectExplorerNodeKind.Folder, folderKind, folderKind.ToString(), database: "Sales", supportsFiltering: true);
            Collect(ObjectExplorerContextMenuBuilder.Build(node));
        }

        foreach (var nodeKind in Enum.GetValues<ObjectExplorerNodeKind>())
        {
            var folderKind = nodeKind is ObjectExplorerNodeKind.Database or ObjectExplorerNodeKind.SystemDatabase
                or ObjectExplorerNodeKind.OfflineDatabase or ObjectExplorerNodeKind.DatabaseSnapshot
                ? ObjectExplorerFolderKind.Database
                : ObjectExplorerFolderKind.None;
            var node = AddChild(sales, nodeKind, folderKind, nodeKind.ToString(), database: "Sales", objectName: nodeKind.ToString());
            Collect(ObjectExplorerContextMenuBuilder.Build(node));
        }

        Collect(ObjectExplorerContextMenuBuilder.Build(dbTrigger));

        // Every template in the catalog is reachable from at least one Object Explorer context menu.
        foreach (var command in ObjectExplorerNewObjectTemplates.CommandNames)
            Assert.Contains(command, seenTemplateCommands);
    }

    private static ObjectExplorerNode AddChild(
        ObjectExplorerNode parent,
        ObjectExplorerNodeKind kind,
        ObjectExplorerFolderKind folderKind,
        string text,
        string? database = null,
        string? schema = null,
        string? objectName = null,
        bool supportsFiltering = false)
    {
        var child = new ObjectExplorerNode(
            owner: null,
            parent: parent,
            connection: null,
            kind: kind,
            folderKind: folderKind,
            nodeKey: $"{folderKind}:{kind}:{text}",
            text: text,
            hasLazyChildren: folderKind != ObjectExplorerFolderKind.None,
            supportsFiltering: supportsFiltering,
            databaseName: database,
            schemaName: schema,
            objectName: objectName);
        parent.Children.Add(child);
        return child;
    }

    [GeneratedRegex(@"<[^<>,\r\n]+,[^<>,\r\n]*,[^<>\r\n]*>", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    private sealed class StubConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
