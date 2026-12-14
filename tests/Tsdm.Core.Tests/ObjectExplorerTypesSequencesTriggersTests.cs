using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>O-08: Programmability ▸ Database Triggers, Types (system and user-defined) and Sequences,
/// plus the static System Data Types and System Functions lists (OE-002 §4, §5, §7.6, §9).</summary>
public class ObjectExplorerTypesSequencesTriggersTests
{
    private const string Sql2017 = "14.0.3456.2";
    private const string Sql2022 = "16.0.4135.4";
    private const string Sql2025 = "17.0.1000.7";

    [Fact]
    public async Task OE002_O08_TypesShowsSystemUserDefinedDataAndTableTypeFoldersInOrder()
    {
        var (model, programmability) = await ExpandProgrammabilityAsync(new CatalogConnection(Sql2022));
        var types = Folder(programmability, ObjectExplorerFolderKind.Types);
        await model.ExpandNodeAsync(types);

        Assert.Equal(
            ["System Data Types", "User-Defined Data Types", "User-Defined Table Types"],
            types.Children.Select(child => child.Text));
        Assert.Equal(
            [
                ObjectExplorerFolderKind.SystemDataTypes,
                ObjectExplorerFolderKind.UserDefinedDataTypes,
                ObjectExplorerFolderKind.UserDefinedTableTypes
            ],
            types.Children.Select(child => child.FolderKind));
        Assert.Equal(
            ["ObjectExplorerSystemDataTypes", "ObjectExplorerUserDefinedDataTypes", "ObjectExplorerUserDefinedTableTypes"],
            types.Children.Select(child => child.LabelKey));
        Assert.Equal([false, true, true], types.Children.Select(child => child.SupportsFiltering));
    }

    [Fact]
    public async Task OE002_O08_DatabaseTriggersListBareNamesSortedWithDisabledBadge()
    {
        var connection = new CatalogConnection(Sql2022)
        {
            Triggers =
            [
                new DatabaseTriggerCatalogEntry("trg_zeta", 11, IsDisabled: false),
                new DatabaseTriggerCatalogEntry("TRG_Alpha", 12, IsDisabled: true),
                new DatabaseTriggerCatalogEntry("trg_beta", 13, IsDisabled: false)
            ]
        };
        var (model, programmability) = await ExpandProgrammabilityAsync(connection);
        var triggers = Folder(programmability, ObjectExplorerFolderKind.DatabaseTriggers);
        await model.ExpandNodeAsync(triggers);

        Assert.Equal(["TRG_Alpha", "trg_beta", "trg_zeta"], triggers.Children.Select(child => child.Text));
        Assert.Equal(
            [ObjectExplorerNodeKind.DisabledTrigger, ObjectExplorerNodeKind.Trigger, ObjectExplorerNodeKind.Trigger],
            triggers.Children.Select(child => child.Kind));
        Assert.All(triggers.Children, child => Assert.False(child.ShowExpander));
        Assert.Equal(12, triggers.Children[0].ObjectId);

        var request = ScriptAsMenuBuilder.TryCreateRequest(triggers.Children[1]);
        Assert.NotNull(request);
        Assert.Equal(ScriptAsObjectType.DatabaseTrigger, request.ObjectType);
    }

    [Fact]
    public async Task OE002_O08_UserDefinedTypesAndSequencesShowSchemaQualifiedNamesSorted()
    {
        var connection = new CatalogConnection(Sql2022)
        {
            DataTypes =
            [
                new UserDefinedTypeCatalogEntry("Sales", "Phone", 257),
                new UserDefinedTypeCatalogEntry("dbo", "Email", 258)
            ],
            TableTypes =
            [
                new UserDefinedTypeCatalogEntry("dbo", "OrderLines", 259),
                new UserDefinedTypeCatalogEntry("dbo", "IdList", 260)
            ],
            Sequences =
            [
                new SequenceCatalogEntry("Sales", "OrderNumber", 301),
                new SequenceCatalogEntry("dbo", "TicketNumber", 302)
            ]
        };
        var (model, programmability) = await ExpandProgrammabilityAsync(connection);
        var types = Folder(programmability, ObjectExplorerFolderKind.Types);
        await model.ExpandNodeAsync(types);

        var dataTypes = Folder(types, ObjectExplorerFolderKind.UserDefinedDataTypes);
        await model.ExpandNodeAsync(dataTypes);
        Assert.Equal(["dbo.Email", "Sales.Phone"], dataTypes.Children.Select(child => child.Text));
        Assert.All(dataTypes.Children, child => Assert.Equal(ObjectExplorerNodeKind.DataType, child.Kind));
        Assert.Equal(("dbo", "Email"), (dataTypes.Children[0].SchemaName, dataTypes.Children[0].ObjectName));

        var tableTypes = Folder(types, ObjectExplorerFolderKind.UserDefinedTableTypes);
        await model.ExpandNodeAsync(tableTypes);
        Assert.Equal(["dbo.IdList", "dbo.OrderLines"], tableTypes.Children.Select(child => child.Text));
        Assert.All(tableTypes.Children, child => Assert.Equal(ObjectExplorerNodeKind.TableType, child.Kind));

        var sequences = Folder(programmability, ObjectExplorerFolderKind.Sequences);
        await model.ExpandNodeAsync(sequences);
        Assert.Equal(["dbo.TicketNumber", "Sales.OrderNumber"], sequences.Children.Select(child => child.Text));
        Assert.All(sequences.Children, child => Assert.Equal(ObjectExplorerNodeKind.Sequence, child.Kind));
        Assert.Equal(302, sequences.Children[0].ObjectId);

        // Existing Script As and Delete support covers the user objects (OE-004 §6.11).
        Assert.Equal(ScriptAsObjectType.Type, ScriptAsMenuBuilder.TryCreateRequest(dataTypes.Children[0])?.ObjectType);
        Assert.Equal(ScriptAsObjectType.Sequence, ScriptAsMenuBuilder.TryCreateRequest(sequences.Children[0])?.ObjectType);
        Assert.Equal(DeleteObjectKind.UserDefinedType, DeleteObjectModel.TryFromNode(tableTypes.Children[0])?.Kind);
        Assert.Equal(DeleteObjectKind.Sequence, DeleteObjectModel.TryFromNode(sequences.Children[0])?.Kind);
    }

    [Fact]
    public async Task OE002_O08_EmptyTypeAndSequenceFoldersDropTheirExpander()
    {
        var (model, programmability) = await ExpandProgrammabilityAsync(new CatalogConnection(Sql2022));
        var sequences = Folder(programmability, ObjectExplorerFolderKind.Sequences);
        var triggers = Folder(programmability, ObjectExplorerFolderKind.DatabaseTriggers);
        await model.ExpandNodeAsync(sequences);
        await model.ExpandNodeAsync(triggers);

        Assert.Empty(sequences.Children);
        Assert.False(sequences.ShowExpander);
        Assert.Empty(triggers.Children);
        Assert.False(triggers.ShowExpander);
    }

    [Fact]
    public async Task OE002_7_6_SystemDataTypesShowsShippedCategoriesInOrder()
    {
        var (model, programmability) = await ExpandProgrammabilityAsync(new CatalogConnection(Sql2017));
        var types = Folder(programmability, ObjectExplorerFolderKind.Types);
        await model.ExpandNodeAsync(types);
        var systemTypes = Folder(types, ObjectExplorerFolderKind.SystemDataTypes);
        await model.ExpandNodeAsync(systemTypes);

        Assert.Equal(
            [
                "Exact Numerics",
                "Approximate Numerics",
                "Date and Time",
                "Character Strings",
                "Unicode Character Strings",
                "Binary Strings",
                "Other Data Types",
                "Spatial"
            ],
            systemTypes.Children.Select(child => child.Text));
        Assert.All(systemTypes.Children, child =>
        {
            Assert.Equal(ObjectExplorerFolderKind.SystemDataTypeCategory, child.FolderKind);
            Assert.False(child.SupportsFiltering);
        });

        var exact = systemTypes.Children[0];
        await model.ExpandNodeAsync(exact);
        Assert.Equal(
            ["bigint", "bit", "decimal", "int", "money", "numeric", "smallint", "smallmoney", "tinyint"],
            exact.Children.Select(child => child.Text));
        Assert.All(exact.Children, child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.DataType, child.Kind);
            Assert.False(child.ShowExpander);
        });
    }

    [Theory]
    [InlineData(Sql2017, false)]
    [InlineData(Sql2022, false)]
    [InlineData(Sql2025, true)]
    public async Task OE002_7_6_SystemDataTypesAreFilteredByEngineVersion(string productVersion, bool expectsJsonAndVector)
    {
        var (model, programmability) = await ExpandProgrammabilityAsync(new CatalogConnection(productVersion));
        var types = Folder(programmability, ObjectExplorerFolderKind.Types);
        await model.ExpandNodeAsync(types);
        var systemTypes = Folder(types, ObjectExplorerFolderKind.SystemDataTypes);
        await model.ExpandNodeAsync(systemTypes);
        var other = Assert.Single(systemTypes.Children, child => child.Text == "Other Data Types");
        await model.ExpandNodeAsync(other);

        var names = other.Children.Select(child => child.Text).ToArray();
        Assert.Contains("xml", names);
        Assert.Contains("uniqueidentifier", names);
        Assert.Equal(expectsJsonAndVector, names.Contains("json"));
        Assert.Equal(expectsJsonAndVector, names.Contains("vector"));
    }

    [Fact]
    public async Task OE002_7_6_SystemFunctionsShowsCategoriesFilteredByEngineVersion()
    {
        var (model2017, functions2017) = await ExpandSystemFunctionsAsync(new CatalogConnection(Sql2017));
        Assert.Equal(
            [
                "Aggregate Functions",
                "Configuration Functions",
                "Cursor Functions",
                "Date and Time Functions",
                "Logical Functions",
                "Mathematical Functions",
                "Metadata Functions",
                "Other Functions",
                "Rowset Functions",
                "Security Functions",
                "String Functions",
                "System Statistical Functions",
                "Text and Image Functions"
            ],
            functions2017.Children.Select(child => child.Text));
        Assert.All(functions2017.Children, child => Assert.Equal(ObjectExplorerFolderKind.SystemFunctionCategory, child.FolderKind));

        var logical2017 = Assert.Single(functions2017.Children, child => child.Text == "Logical Functions");
        await model2017.ExpandNodeAsync(logical2017);
        Assert.Equal(["CHOOSE", "IIF"], logical2017.Children.Select(child => child.Text));
        Assert.All(logical2017.Children, child => Assert.Equal(ObjectExplorerNodeKind.ScalarFunction, child.Kind));

        var (model2022, functions2022) = await ExpandSystemFunctionsAsync(new CatalogConnection(Sql2022));
        var logical2022 = Assert.Single(functions2022.Children, child => child.Text == "Logical Functions");
        await model2022.ExpandNodeAsync(logical2022);
        Assert.Equal(["CHOOSE", "GREATEST", "IIF", "LEAST"], logical2022.Children.Select(child => child.Text));

        var aggregates = functions2022.Children[0];
        await model2022.ExpandNodeAsync(aggregates);
        Assert.Contains(aggregates.Children, child => child.Text == "STRING_AGG");
        Assert.All(aggregates.Children, child => Assert.Equal(ObjectExplorerNodeKind.AggregateFunction, child.Kind));

        var rowset = Assert.Single(functions2022.Children, child => child.Text == "Rowset Functions");
        await model2022.ExpandNodeAsync(rowset);
        Assert.Contains(rowset.Children, child => child.Text == "GENERATE_SERIES");
        Assert.All(rowset.Children, child => Assert.Equal(ObjectExplorerNodeKind.TableValuedFunction, child.Kind));
    }

    [Fact]
    public void OE002_7_6_UnknownEngineVersionUsesTheMinimumSupportedList()
    {
        var unknown = ObjectExplorerSystemCatalog.CreateCategoryEntries(
            ObjectExplorerFolderKind.SystemDataTypeCategory, "OtherDataTypes", "Sales", engineMajorVersion: null);
        var minimum = ObjectExplorerSystemCatalog.CreateCategoryEntries(
            ObjectExplorerFolderKind.SystemDataTypeCategory, "OtherDataTypes", "Sales", ServerFacts.MinimumSupportedEngineMajorVersion);

        Assert.Equal(minimum.Select(node => node.Text), unknown.Select(node => node.Text));
        Assert.Empty(ObjectExplorerSystemCatalog.CreateCategoryEntries(
            ObjectExplorerFolderKind.SystemFunctionCategory, "NoSuchCategory", "Sales", 16));
    }

    [Fact]
    public void OE002_7_6_StaticCatalogEntriesAreUniqueWithinEachList()
    {
        foreach (var categories in new[] { ObjectExplorerSystemCatalog.DataTypeCategories, ObjectExplorerSystemCatalog.FunctionCategories })
        {
            var names = categories.SelectMany(category => category.Entries).Select(entry => entry.Name).ToArray();
            Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(categories.Count, categories.Select(category => category.Id).Distinct(StringComparer.Ordinal).Count());
            Assert.All(categories, category => Assert.NotEmpty(category.Entries));
        }
    }

    [Fact]
    public async Task OE004_6_11_StaticSystemListsOfferRefreshOnlyAndNoScriptOrDelete()
    {
        var (model, systemFunctions) = await ExpandSystemFunctionsAsync(new CatalogConnection(Sql2022));
        var math = Assert.Single(systemFunctions.Children, child => child.Text == "Mathematical Functions");
        await model.ExpandNodeAsync(math);
        var abs = Assert.Single(math.Children, child => child.Text == "ABS");

        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(systemFunctions).Select(item => item.DefaultLabel));
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(math).Select(item => item.DefaultLabel));
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(abs).Select(item => item.DefaultLabel));
        Assert.Null(ScriptAsMenuBuilder.TryCreateRequest(abs));
        Assert.Null(DeleteObjectModel.TryFromNode(abs));

        var programmability = systemFunctions.Parent!.Parent!;
        var types = Folder(programmability, ObjectExplorerFolderKind.Types);
        await model.ExpandNodeAsync(types);
        var systemTypes = Folder(types, ObjectExplorerFolderKind.SystemDataTypes);
        await model.ExpandNodeAsync(systemTypes);
        var exact = systemTypes.Children[0];
        await model.ExpandNodeAsync(exact);
        var bigint = exact.Children[0];

        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(types).Select(item => item.DefaultLabel));
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(systemTypes).Select(item => item.DefaultLabel));
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(bigint).Select(item => item.DefaultLabel));
        Assert.Null(ScriptAsMenuBuilder.TryCreateRequest(bigint));
        Assert.Null(DeleteObjectModel.TryFromNode(bigint));
    }

    [Fact]
    public async Task OE004_6_11_ObjectFoldersOfferNewFilterAndRefresh()
    {
        var (model, programmability) = await ExpandProgrammabilityAsync(new CatalogConnection(Sql2022));
        var types = Folder(programmability, ObjectExplorerFolderKind.Types);
        await model.ExpandNodeAsync(types);

        Assert.Equal(["New Database Trigger...", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(Folder(programmability, ObjectExplorerFolderKind.DatabaseTriggers)).Select(item => item.DefaultLabel));
        Assert.Equal(["New Sequence...", "---", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(Folder(programmability, ObjectExplorerFolderKind.Sequences)).Select(item => item.DefaultLabel));
        Assert.Equal(["New User-Defined Data Type...", "---", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(Folder(types, ObjectExplorerFolderKind.UserDefinedDataTypes)).Select(item => item.DefaultLabel));
        Assert.Equal(["New User-Defined Table Type...", "---", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(Folder(types, ObjectExplorerFolderKind.UserDefinedTableTypes)).Select(item => item.DefaultLabel));
    }

    [Theory]
    [InlineData(ObjectExplorerFolderKind.UserDefinedDataTypes)]
    [InlineData(ObjectExplorerFolderKind.UserDefinedTableTypes)]
    [InlineData(ObjectExplorerFolderKind.Sequences)]
    public void OE005_UserDefinedTypeAndSequenceFoldersFilterByNameAndSchema(ObjectExplorerFolderKind folderKind)
    {
        var properties = ObjectExplorerFolderFilter.GetPropertiesForFolder(folderKind).Select(definition => definition.Property).ToArray();

        Assert.Contains(ObjectExplorerFilterProperty.Name, properties);
        Assert.Contains(ObjectExplorerFilterProperty.Schema, properties);
    }

    private static ObjectExplorerNode Folder(ObjectExplorerNode parent, ObjectExplorerFolderKind folderKind) =>
        Assert.Single(parent.Children, child => child.FolderKind == folderKind);

    private static async Task<(ObjectExplorerModel Model, ObjectExplorerNode Programmability)> ExpandProgrammabilityAsync(CatalogConnection connection)
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children[0];
        await model.ExpandNodeAsync(databases);
        var db = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
        await model.ExpandNodeAsync(db);
        var programmability = Folder(db, ObjectExplorerFolderKind.Programmability);
        await model.ExpandNodeAsync(programmability);
        return (model, programmability);
    }

    private static async Task<(ObjectExplorerModel Model, ObjectExplorerNode SystemFunctions)> ExpandSystemFunctionsAsync(CatalogConnection connection)
    {
        var (model, programmability) = await ExpandProgrammabilityAsync(connection);
        var functions = Folder(programmability, ObjectExplorerFolderKind.Functions);
        await model.ExpandNodeAsync(functions);
        var systemFunctions = Folder(functions, ObjectExplorerFolderKind.SystemFunctions);
        await model.ExpandNodeAsync(systemFunctions);
        return (model, systemFunctions);
    }

    /// <summary>Mirrors the ObjectExplorerSession dispatch for the O-08 folders without a server.</summary>
    private sealed class CatalogConnection(string productVersion) : IObjectExplorerConnection
    {
        public DatabaseTriggerCatalogEntry[] Triggers { get; init; } = [];
        public UserDefinedTypeCatalogEntry[] DataTypes { get; init; } = [];
        public UserDefinedTypeCatalogEntry[] TableTypes { get; init; } = [];
        public SequenceCatalogEntry[] Sequences { get; init; } = [];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", productVersion, "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var db = node.DatabaseName ?? "Sales";
            var version = Facts.EngineMajorVersion;
            IReadOnlyList<ObjectExplorerNodeDescriptor> descriptors = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren([
                    new DatabaseCatalogEntry("Sales", 5, "ONLINE", IsReadOnly: false, "MULTI_USER")
                ]),
                ObjectExplorerFolderKind.Database => ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Programmability => ObjectExplorerProgrammability.CreateProgrammabilityChildFolders(db),
                ObjectExplorerFolderKind.Functions => ObjectExplorerProgrammability.CreateFunctionsChildFolders(db),
                ObjectExplorerFolderKind.SystemFunctions => ObjectExplorerSystemCatalog.CreateFunctionCategoryFolders(db, version),
                ObjectExplorerFolderKind.DatabaseTriggers => ObjectExplorerProgrammability.CreateDatabaseTriggerNodes(db, Triggers),
                ObjectExplorerFolderKind.Types => ObjectExplorerProgrammability.CreateTypesChildFolders(db),
                ObjectExplorerFolderKind.SystemDataTypes => ObjectExplorerSystemCatalog.CreateDataTypeCategoryFolders(db, version),
                ObjectExplorerFolderKind.SystemDataTypeCategory or ObjectExplorerFolderKind.SystemFunctionCategory =>
                    ObjectExplorerSystemCatalog.CreateCategoryEntries(
                        node.FolderKind, ObjectExplorerSystemCatalog.GetCategoryId(node) ?? string.Empty, db, version),
                ObjectExplorerFolderKind.UserDefinedDataTypes => ObjectExplorerProgrammability.CreateUserDefinedDataTypeNodes(db, DataTypes),
                ObjectExplorerFolderKind.UserDefinedTableTypes => ObjectExplorerProgrammability.CreateUserDefinedTableTypeNodes(db, TableTypes),
                ObjectExplorerFolderKind.Sequences => ObjectExplorerProgrammability.CreateSequenceNodes(db, Sequences),
                _ => []
            };

            foreach (var descriptor in descriptors)
                onChild(descriptor);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
