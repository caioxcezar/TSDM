using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerProgrammabilityTests
{
    [Fact]
    public async Task OE002_ProgrammabilityShowsExpectedFoldersInOrderWithoutOutOfScopeFolders()
    {
        var connection = new ProgrammabilityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"));

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children[0];
        await model.ExpandNodeAsync(databases);
        var db = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
        await model.ExpandNodeAsync(db);

        var programmability = Assert.Single(db.Children, child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
        await model.ExpandNodeAsync(programmability);

        Assert.Equal(
            ["Stored Procedures", "Functions", "Database Triggers", "Types", "Sequences"],
            programmability.Children.Select(child => child.Text));
        Assert.Equal(
            [
                ObjectExplorerFolderKind.StoredProcedures,
                ObjectExplorerFolderKind.Functions,
                ObjectExplorerFolderKind.DatabaseTriggers,
                ObjectExplorerFolderKind.Types,
                ObjectExplorerFolderKind.Sequences
            ],
            programmability.Children.Select(child => child.FolderKind));
        Assert.Equal([true, false, false, false, true], programmability.Children.Select(child => child.SupportsFiltering));
        Assert.DoesNotContain(programmability.Children, child =>
            child.Text is "Assemblies" or "Rules" or "Defaults" or "Plan Guides");
    }

    [Fact]
    public async Task OE002_FunctionsShowsExpectedSubfoldersInOrder()
    {
        var connection = new ProgrammabilityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"));

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var programmability = await ExpandToProgrammabilityAsync(model, root);
        var functions = programmability.Children[1];
        await model.ExpandNodeAsync(functions);

        Assert.Equal(
            ["Table-valued Functions", "Scalar-valued Functions", "Aggregate Functions", "System Functions"],
            functions.Children.Select(child => child.Text));
        Assert.Equal(
            [
                ObjectExplorerFolderKind.TableValuedFunctions,
                ObjectExplorerFolderKind.ScalarValuedFunctions,
                ObjectExplorerFolderKind.AggregateFunctions,
                ObjectExplorerFolderKind.SystemFunctions
            ],
            functions.Children.Select(child => child.FolderKind));
        Assert.Equal([true, true, false, false], functions.Children.Select(child => child.SupportsFiltering));
    }

    [Fact]
    public async Task OE002_StoredProceduresSeparatesSystemProceduresAndSortsUserProceduresAZ()
    {
        StoredProcedureCatalogEntry[] procedures =
        [
            new("dbo", "ZetaProc", 10, IsMsShipped: false),
            new("Sales", "AlphaProc", 11, IsMsShipped: false),
            new("dbo", "beta_proc", 12, IsMsShipped: false),
            new("sys", "sp_who", 13, IsMsShipped: true),
            new("dbo", "sp_helpdiagrams", 14, IsMsShipped: true)
        ];

        var connection = new ProgrammabilityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            procedures: procedures);

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var programmability = await ExpandToProgrammabilityAsync(model, root);
        var procsFolder = programmability.Children[0];
        await model.ExpandNodeAsync(procsFolder);

        Assert.Equal(
            ["System Stored Procedures", "dbo.beta_proc", "dbo.ZetaProc", "Sales.AlphaProc"],
            procsFolder.Children.Select(child => child.Text));
        Assert.Equal(ObjectExplorerFolderKind.SystemStoredProcedures, procsFolder.Children[0].FolderKind);
        Assert.True(procsFolder.Children[0].SupportsFiltering);

        var userProc = procsFolder.Children[1];
        Assert.Equal(ObjectExplorerNodeKind.StoredProcedure, userProc.Kind);
        Assert.Equal("procedure", ObjectExplorerIcons.KeyFor(userProc.Kind));
        Assert.True(userProc.ShowExpander);

        var userRequest = ScriptAsMenuBuilder.TryCreateRequest(userProc);
        Assert.NotNull(userRequest);
        Assert.False(userRequest.IsSystemObject);

        var systemProcsFolder = procsFolder.Children[0];
        await model.ExpandNodeAsync(systemProcsFolder);
        Assert.Equal(["dbo.sp_helpdiagrams", "sys.sp_who"], systemProcsFolder.Children.Select(child => child.Text));

        var sysProc = systemProcsFolder.Children[1];
        Assert.Equal(ObjectExplorerNodeKind.StoredProcedure, sysProc.Kind);
        var sysRequest = ScriptAsMenuBuilder.TryCreateRequest(sysProc);
        Assert.NotNull(sysRequest);
        Assert.True(sysRequest.IsSystemObject);
    }

    [Fact]
    public async Task OE002_FunctionsClassifyTableValuedScalarValuedAndAggregateWithCorrectIcons()
    {
        FunctionCatalogEntry[] functions =
        [
            new("dbo", "InlineTvf", 20, "IF"),
            new("Sales", "MultiTvf", 21, "TF"),
            new("dbo", "ClrTvf", 22, "FT"),
            new("dbo", "CalcScalar", 23, "FN"),
            new("Sales", "ClrScalar", 24, "FS"),
            new("dbo", "CustomAgg", 25, "AF"),
            new("sys", "fn_system", 26, "FN", IsMsShipped: true)
        ];

        var connection = new ProgrammabilityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            functions: functions);

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var programmability = await ExpandToProgrammabilityAsync(model, root);
        var functionsFolder = programmability.Children[1];
        await model.ExpandNodeAsync(functionsFolder);

        var tvfFolder = functionsFolder.Children[0];
        await model.ExpandNodeAsync(tvfFolder);
        Assert.Equal(["dbo.ClrTvf", "dbo.InlineTvf", "Sales.MultiTvf"], tvfFolder.Children.Select(child => child.Text));
        Assert.All(tvfFolder.Children, child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.TableValuedFunction, child.Kind);
            Assert.Equal("function.table", ObjectExplorerIcons.KeyFor(child.Kind));
            Assert.True(child.ShowExpander);
        });

        var scalarFolder = functionsFolder.Children[1];
        await model.ExpandNodeAsync(scalarFolder);
        Assert.Equal(["dbo.CalcScalar", "Sales.ClrScalar"], scalarFolder.Children.Select(child => child.Text));
        Assert.All(scalarFolder.Children, child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.ScalarFunction, child.Kind);
            Assert.Equal("function.scalar", ObjectExplorerIcons.KeyFor(child.Kind));
            Assert.True(child.ShowExpander);
        });

        var aggFolder = functionsFolder.Children[2];
        await model.ExpandNodeAsync(aggFolder);
        var agg = Assert.Single(aggFolder.Children);
        Assert.Equal("dbo.CustomAgg", agg.Text);
        Assert.Equal(ObjectExplorerNodeKind.AggregateFunction, agg.Kind);
        Assert.Equal("function.aggregate", ObjectExplorerIcons.KeyFor(agg.Kind));
    }

    [Fact]
    public async Task OE002_14_ProcedureParametersListEachParameterInDeclarationOrderWithTypeDirectionDefaultAndReturnsInteger()
    {
        const int procId = 100;
        const int emptyProcId = 101;
        StoredProcedureCatalogEntry[] procedures =
        [
            new("dbo", "GetCustomerOrders", procId, IsMsShipped: false),
            new("dbo", "NoParamsProc", emptyProcId, IsMsShipped: false)
        ];

        // Deliberately pass parameters out of ParameterId order to prove declaration order is preserved.
        ParameterCatalogEntry[] parameters =
        [
            new("@Count", 3, "int", null, 4, 10, 0, IsTypedXml: false, IsOutput: true, HasDefaultValue: false),
            new("@CustomerId", 1, "int", null, 4, 10, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: false),
            new("@From", 2, "datetime", null, 8, 23, 3, IsTypedXml: false, IsOutput: false, HasDefaultValue: false)
        ];

        const string procSql = """
            CREATE PROCEDURE dbo.GetCustomerOrders
                @CustomerId int,
                @From datetime = NULL,
                @Count int OUTPUT
            AS
            BEGIN
                SET @Count = 0;
            END;
            """;

        var connection = new ProgrammabilityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            procedures: procedures,
            parametersByObjectId: new Dictionary<int, (ParameterCatalogEntry[], string?)>
            {
                [procId] = (parameters, procSql),
                [emptyProcId] = ([], "CREATE PROCEDURE dbo.NoParamsProc AS SELECT 1;")
            });

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var programmability = await ExpandToProgrammabilityAsync(model, root);
        var procsFolder = programmability.Children[0];
        await model.ExpandNodeAsync(procsFolder);

        var procNode = Assert.Single(procsFolder.Children, child => child.Text == "dbo.GetCustomerOrders");
        await model.ExpandNodeAsync(procNode);
        var paramsFolder = Assert.Single(procNode.Children);
        Assert.Equal("Parameters", paramsFolder.Text);
        Assert.Equal(ObjectExplorerFolderKind.Parameters, paramsFolder.FolderKind);

        await model.ExpandNodeAsync(paramsFolder);
        Assert.Equal(
            [
                "@CustomerId (int, Input, No default)",
                "@From (datetime, Input, Default)",
                "@Count (int, Input/Output, No default)",
                "Returns integer"
            ],
            paramsFolder.Children.Select(child => child.Text));
        Assert.Equal(
            [
                ObjectExplorerNodeKind.Parameter,
                ObjectExplorerNodeKind.Parameter,
                ObjectExplorerNodeKind.OutputParameter,
                ObjectExplorerNodeKind.ReturnValue
            ],
            paramsFolder.Children.Select(child => child.Kind));
        Assert.Equal(
            ["parameter", "parameter", "parameter.output", "parameter.output"],
            paramsFolder.Children.Select(child => ObjectExplorerIcons.KeyFor(child.Kind)));
        Assert.All(paramsFolder.Children, child => Assert.False(child.ShowExpander));

        // Procedure with no declared parameters still shows Returns integer.
        var emptyProcNode = Assert.Single(procsFolder.Children, child => child.Text == "dbo.NoParamsProc");
        await model.ExpandNodeAsync(emptyProcNode);
        var emptyParamsFolder = Assert.Single(emptyProcNode.Children);
        await model.ExpandNodeAsync(emptyParamsFolder);
        var returnOnly = Assert.Single(emptyParamsFolder.Children);
        Assert.Equal("Returns integer", returnOnly.Text);
        Assert.Equal(ObjectExplorerNodeKind.ReturnValue, returnOnly.Kind);
    }

    [Fact]
    public async Task OE002_FunctionParametersShowReturnTypeForScalarAndAggregateAndOmitForTableValued()
    {
        const int scalarId = 200;
        const int tvfId = 201;
        const int emptyTvfId = 202;
        const int aggId = 203;

        FunctionCatalogEntry[] functions =
        [
            new("dbo", "CalcTotal", scalarId, "FN"),
            new("dbo", "GetItems", tvfId, "IF"),
            new("dbo", "AllItems", emptyTvfId, "TF"),
            new("dbo", "ConcatStrings", aggId, "AF")
        ];

        var connection = new ProgrammabilityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            functions: functions,
            parametersByObjectId: new Dictionary<int, (ParameterCatalogEntry[], string?)>
            {
                [scalarId] = (
                    [
                        new("", 0, "decimal", null, 9, 18, 4, IsTypedXml: false, IsOutput: true, HasDefaultValue: false),
                        new("@Qty", 1, "int", null, 4, 10, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: false),
                        new("@Price", 2, "decimal", null, 5, 9, 4, IsTypedXml: false, IsOutput: false, HasDefaultValue: false)
                    ],
                    "CREATE FUNCTION dbo.CalcTotal(@Qty int, @Price decimal(9,4) = 1.0) RETURNS decimal(18,4) AS BEGIN RETURN @Qty * @Price; END;"),
                [tvfId] = (
                    [
                        new("@Prefix", 1, "nvarchar", null, 100, 0, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: false)
                    ],
                    "CREATE FUNCTION dbo.GetItems(@Prefix nvarchar(50)) RETURNS TABLE AS RETURN (SELECT @Prefix AS Name);"),
                [emptyTvfId] = ([], null),
                [aggId] = (
                    [
                        new("", 0, "nvarchar", null, -1, 0, 0, IsTypedXml: false, IsOutput: true, HasDefaultValue: false),
                        new("@Value", 1, "nvarchar", null, 200, 0, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: true)
                    ],
                    null)
            });

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var programmability = await ExpandToProgrammabilityAsync(model, root);
        var functionsFolder = programmability.Children[1];
        await model.ExpandNodeAsync(functionsFolder);

        // Scalar function shows parameters and Returns <type> (OQ-010).
        var scalarFolder = functionsFolder.Children[1];
        await model.ExpandNodeAsync(scalarFolder);
        var scalarNode = Assert.Single(scalarFolder.Children);
        await model.ExpandNodeAsync(scalarNode);
        var scalarParams = Assert.Single(scalarNode.Children);
        await model.ExpandNodeAsync(scalarParams);
        Assert.Equal(
            [
                "@Qty (int, Input, No default)",
                "@Price (decimal(9,4), Input, Default)",
                "Returns decimal(18,4)"
            ],
            scalarParams.Children.Select(child => child.Text));
        Assert.Equal(ObjectExplorerNodeKind.ReturnValue, scalarParams.Children[2].Kind);

        // Table-valued function lists its parameters with no scalar Returns node; empty TVF hides expander.
        var tvfFolder = functionsFolder.Children[0];
        await model.ExpandNodeAsync(tvfFolder);
        var getItems = Assert.Single(tvfFolder.Children, child => child.Text == "dbo.GetItems");
        await model.ExpandNodeAsync(getItems);
        var getItemsParams = Assert.Single(getItems.Children);
        await model.ExpandNodeAsync(getItemsParams);
        Assert.Equal(["@Prefix (nvarchar(50), Input, No default)"], getItemsParams.Children.Select(child => child.Text));

        var allItems = Assert.Single(tvfFolder.Children, child => child.Text == "dbo.AllItems");
        await model.ExpandNodeAsync(allItems);
        var allItemsParams = Assert.Single(allItems.Children);
        await model.ExpandNodeAsync(allItemsParams);
        Assert.Empty(allItemsParams.Children);
        Assert.False(allItemsParams.ShowExpander);

        // Aggregate function shows CLR has_default_value = true and Returns nvarchar(max).
        var aggFolder = functionsFolder.Children[2];
        await model.ExpandNodeAsync(aggFolder);
        var aggNode = Assert.Single(aggFolder.Children);
        await model.ExpandNodeAsync(aggNode);
        var aggParams = Assert.Single(aggNode.Children);
        await model.ExpandNodeAsync(aggParams);
        Assert.Equal(
            [
                "@Value (nvarchar(100), Input, Default)",
                "Returns nvarchar(max)"
            ],
            aggParams.Children.Select(child => child.Text));
    }

    [Fact]
    public void OE002_ParameterFormattingCoversUserDefinedTypesXmlAndOutputDefaults()
    {
        ParameterCatalogEntry[] entries =
        [
            new("@Ids", 1, "OrderIdList", "[dbo].[OrderIdList]", -1, 0, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: false),
            new("@Payload", 2, "xml", null, -1, 0, 0, IsTypedXml: true, IsOutput: false, HasDefaultValue: false),
            new("@OutWithDefault", 3, "datetime2", null, 8, 27, 7, IsTypedXml: false, IsOutput: true, HasDefaultValue: true)
        ];

        var nodes = ObjectExplorerProgrammability.CreateParameters(entries, ObjectExplorerFolderKind.StoredProcedure);
        Assert.Equal(
            [
                "@Ids ([dbo].[OrderIdList], Input, No default)",
                "@Payload (XML(.), Input, No default)",
                "@OutWithDefault (datetime2(7), Input/Output, Default)",
                "Returns integer"
            ],
            nodes.Select(node => node.Text));
    }

    private static async Task<ObjectExplorerNode> ExpandToProgrammabilityAsync(ObjectExplorerModel model, ObjectExplorerNode root)
    {
        var databases = root.Children[0];
        await model.ExpandNodeAsync(databases);
        var db = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
        await model.ExpandNodeAsync(db);
        var programmability = Assert.Single(db.Children, child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
        await model.ExpandNodeAsync(programmability);
        return programmability;
    }

    private sealed class ProgrammabilityCatalogConnection(
        ServerFacts facts,
        StoredProcedureCatalogEntry[]? procedures = null,
        FunctionCatalogEntry[]? functions = null,
        Dictionary<int, (ParameterCatalogEntry[] Entries, string? Definition)>? parametersByObjectId = null) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ObjectExplorerNodeDescriptor> descriptors = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren([
                    new DatabaseCatalogEntry("Sales", 5, "ONLINE", IsReadOnly: false, "MULTI_USER")
                ]),
                ObjectExplorerFolderKind.Database when node.DatabaseName != null =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName),
                ObjectExplorerFolderKind.Programmability when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateProgrammabilityChildFolders(node.DatabaseName),
                ObjectExplorerFolderKind.Functions when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateFunctionsChildFolders(node.DatabaseName),
                ObjectExplorerFolderKind.StoredProcedures when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateStoredProceduresFolderChildren(node.DatabaseName, procedures ?? []),
                ObjectExplorerFolderKind.SystemStoredProcedures when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateSystemStoredProcedureNodes(node.DatabaseName, procedures ?? []),
                ObjectExplorerFolderKind.TableValuedFunctions when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateTableValuedFunctionNodes(node.DatabaseName, functions ?? []),
                ObjectExplorerFolderKind.ScalarValuedFunctions when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateScalarValuedFunctionNodes(node.DatabaseName, functions ?? []),
                ObjectExplorerFolderKind.AggregateFunctions when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateAggregateFunctionNodes(node.DatabaseName, functions ?? []),
                ObjectExplorerFolderKind.StoredProcedure
                    or ObjectExplorerFolderKind.TableValuedFunction
                    or ObjectExplorerFolderKind.ScalarValuedFunction
                    or ObjectExplorerFolderKind.AggregateFunction when node.DatabaseName != null =>
                    ObjectExplorerProgrammability.CreateRoutineChildFolders(node.DatabaseName, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.Parameters when node.ObjectId is { } id &&
                    parametersByObjectId != null &&
                    parametersByObjectId.TryGetValue(id, out var paramData) =>
                    ObjectExplorerProgrammability.CreateParameters(paramData.Entries, node.Parent?.FolderKind ?? ObjectExplorerFolderKind.None, paramData.Definition),
                _ => []
            };

            foreach (var descriptor in descriptors)
                onChild(descriptor);

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
