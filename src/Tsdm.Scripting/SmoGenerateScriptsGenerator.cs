using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Runs Generate Scripts generation with SMO in dependency order (DLG-009 §7 rules 4–9, §9).</summary>
public sealed class SmoGenerateScriptsGenerator : IGenerateScriptsGenerator
{
    private const int InsertRowsPerBatch = 100; // DLG-009 §7 rule 7

    private static readonly HashSet<string> DependencyOrderedTypes = new(StringComparer.Ordinal)
    {
        nameof(Table),
        nameof(View),
        nameof(StoredProcedure),
        nameof(UserDefinedFunction),
        nameof(UserDefinedDataType),
        nameof(UserDefinedTableType),
        nameof(UserDefinedType),
        nameof(UserDefinedAggregate),
        nameof(XmlSchemaCollection),
        nameof(Sequence),
        nameof(Synonym),
        nameof(PartitionFunction),
        nameof(PartitionScheme),
        nameof(SqlAssembly)
    };

    private readonly Func<CancellationToken, Task<SqlConnection>> _openConnection;

    public SmoGenerateScriptsGenerator(Func<CancellationToken, Task<SqlConnection>> openConnection)
    {
        ArgumentNullException.ThrowIfNull(openConnection);
        _openConnection = openConnection;
    }

    public async Task<GenerateScriptsGenerationResult> GenerateAsync(
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        IProgress<GenerateScriptsGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(options);
        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        return await Task.Run(
            () => Generate(new Server(new ServerConnection(connection)), selection, options, progress, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task GenerateToSinkAsync(
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        IGenerateScriptsSink sink,
        IProgress<GenerateScriptsGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);
        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        await Task.Run(
            () => GenerateToSink(new Server(new ServerConnection(connection)), selection, options, sink, progress, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Scripts <paramref name="selection"/> on <paramref name="server"/> in dependency order,
    /// streaming batches directly to <paramref name="sink"/> without buffering all rows in memory
    /// (DLG-009 §7 rule 7). Run on a background thread.</summary>
    public static void GenerateToSink(
        Server server,
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        IGenerateScriptsSink sink,
        IProgress<GenerateScriptsGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Report(new GenerateScriptsGenerationProgress(
            GenerateScriptsGenerationStage.GettingObjectList, 0, 0, selection.DatabaseName, null));

        var configuration = GenerateScriptsOptionsMapper.ToSmo(options, server);
        var urns = SmoGenerateScriptsObjectCatalog.ResolveUrns(server, selection);
        var database = server.Databases[selection.DatabaseName]
            ?? throw SmoScriptingException.NotFound(SmoObjectFamily.Database, selection.DatabaseName);

        var (createOrder, urnByKey) = BuildCreateOrder(server, database, urns, configuration, cancellationToken);
        var steps = GenerateScriptsPlanner.BuildSteps(
            createOrder,
            database.Name,
            configuration.DropAndCreate,
            configuration.PrimaryOptions.IncludeDatabaseContext);

        var plannedHeaders = steps
            .Where(step => step.Action != GenerateScriptsStepAction.UseDatabase)
            .Select(step => ToHeader(step.Entry!))
            .ToArray();
        sink.BeginPlan(plannedHeaders);

        var dropSource = configuration.DropOptions ?? configuration.PrimaryOptions;
        var scripters = new Dictionary<(bool Drop, bool Extra), Scripter>();
        Scripter GetScripter(bool drop, bool extra)
        {
            if (!scripters.TryGetValue((drop, extra), out var scripter))
            {
                scripter = new Scripter(server)
                {
                    Options = ForUnit(drop ? dropSource : configuration.PrimaryOptions, extra)
                };
                if (configuration.DataTypes == GenerateScriptsDataTypes.DataOnly)
                    scripter.Options.SchemaQualify = true;
                scripters[(drop, extra)] = scripter;
            }
            return scripter;
        }

        if (configuration.DataTypes == GenerateScriptsDataTypes.DataOnly)
        {
            StreamDataOnlyToSink(server, database, steps, urnByKey, configuration, GetScripter, sink, progress, cancellationToken);
            return;
        }

        int total = plannedHeaders.Length;
        int index = 0;
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (step.Action == GenerateScriptsStepAction.UseDatabase)
            {
                sink.SetDatabaseContext(step.ContextDatabase!, GenerateScriptsPlanner.UseStatement(step.ContextDatabase!));
                continue;
            }

            var entry = step.Entry!;
            var header = ToHeader(entry);
            string displayName = header.DisplayName;
            progress?.Report(new GenerateScriptsGenerationProgress(
                GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, null));

            GenerateScriptsUnit reportedUnit;
            try
            {
                var scripter = GetScripter(
                    step.Action == GenerateScriptsStepAction.Drop,
                    entry.Kind is GenerateScriptsUnitKind.ForeignKey or GenerateScriptsUnitKind.Trigger);
                var urn = urnByKey[entry.Key];
                foreach (string batch in EnumerateUnitBatches(server, database, urn, entry, scripter, cancellationToken))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    sink.WriteBatch(header, batch);
                }
                sink.CompleteUnit(header);
                reportedUnit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, []);
            }
            catch (Exception exception) when (IsObjectScriptingFailure(exception))
            {
                sink.AbortUnit(header);
                string reason = GetReason(exception);
                if (!configuration.ContinueScriptingOnError)
                {
                    throw new GenerateScriptsException(
                        displayName,
                        Localizer.CoreText("ScriptFailedWithReason", entry.TypeName, displayName, reason),
                        exception);
                }
                reportedUnit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, [], reason);
            }

            progress?.Report(new GenerateScriptsGenerationProgress(
                GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, reportedUnit));
            index++;
        }
    }

    private static void StreamDataOnlyToSink(
        Server server,
        Database database,
        IReadOnlyList<GenerateScriptsPlanStep> steps,
        Dictionary<string, Urn> urnByKey,
        GenerateScriptsSmoConfiguration configuration,
        Func<bool, bool, Scripter> getScripter,
        IGenerateScriptsSink sink,
        IProgress<GenerateScriptsGenerationProgress>? progress,
        CancellationToken cancellationToken)
    {
        bool removesRows = configuration.DropAndCreate != GenerateScriptsDropAndCreate.ScriptCreate;
        bool perObject = configuration is
        {
            Target: GenerateScriptsTargetKind.ScriptFile,
            FileMode: GenerateScriptsFileMode.OneFilePerObject
        };
        int total = steps.Count(step => step.Action != GenerateScriptsStepAction.UseDatabase);
        int index = 0;

        if (perObject)
        {
            foreach (var contextStep in steps.Where(step => step.Action == GenerateScriptsStepAction.UseDatabase))
                sink.SetDatabaseContext(contextStep.ContextDatabase!, GenerateScriptsPlanner.UseStatement(contextStep.ContextDatabase!));

            var tableGroups = steps
                .Where(step => step.Action != GenerateScriptsStepAction.UseDatabase)
                .GroupBy(step => (step.Entry!.SchemaName, step.Entry.ObjectName))
                .ToArray();

            foreach (var group in tableGroups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var groupSteps = group.ToArray();
                var header = ToHeader(groupSteps[0].Entry!);
                string quotedName = SmoTemplateGenerator.QuoteObjectName(header.SchemaName, header.ObjectName);
                bool replayOpened = false;
                bool groupFailed = false;

                foreach (var step in groupSteps)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var entry = step.Entry!;
                    string displayName = header.DisplayName;
                    progress?.Report(new GenerateScriptsGenerationProgress(
                        GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, null));

                    GenerateScriptsUnit reportedUnit;
                    try
                    {
                        var scripter = getScripter(step.Action == GenerateScriptsStepAction.Drop, false);
                        var urn = urnByKey[entry.Key];
                        using var enumerator = EnumerateUnitBatches(server, database, urn, entry, scripter, cancellationToken).GetEnumerator();
                        if (!groupFailed && enumerator.MoveNext())
                        {
                            if (!replayOpened)
                            {
                                GenerateScriptsDataReplay.WriteReplayHeader(sink, header, [quotedName], removesRows);
                                replayOpened = true;
                            }
                            GenerateScriptsDataReplay.WriteReplayStep(sink, Rest(enumerator), cancellationToken);
                        }
                        reportedUnit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, []);
                    }
                    catch (Exception exception) when (IsObjectScriptingFailure(exception))
                    {
                        groupFailed = true;
                        if (replayOpened)
                        {
                            sink.AbortUnit(header);
                            replayOpened = false;
                        }
                        string reason = GetReason(exception);
                        if (!configuration.ContinueScriptingOnError)
                        {
                            throw new GenerateScriptsException(
                                displayName,
                                Localizer.CoreText("ScriptFailedWithReason", entry.TypeName, displayName, reason),
                                exception);
                        }
                        reportedUnit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, [], reason);
                    }

                    progress?.Report(new GenerateScriptsGenerationProgress(
                        GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, reportedUnit));
                    index++;
                }

                if (replayOpened)
                {
                    GenerateScriptsDataReplay.WriteReplayFooter(sink);
                    sink.CompleteUnit(header);
                }
            }
            return;
        }

        // Combined DataOnly replay: all tables share one transactional batch.
        var allQuotedTables = steps
            .Where(step => step.Action != GenerateScriptsStepAction.UseDatabase)
            .Select(step => SmoTemplateGenerator.QuoteObjectName(step.Entry!.SchemaName, step.Entry.ObjectName))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        GenerateScriptsUnitHeader? replayHeader = null;
        bool combinedReplayOpened = false;
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (step.Action == GenerateScriptsStepAction.UseDatabase)
            {
                if (!combinedReplayOpened)
                    sink.SetDatabaseContext(step.ContextDatabase!, GenerateScriptsPlanner.UseStatement(step.ContextDatabase!));
                continue;
            }

            var entry = step.Entry!;
            var header = ToHeader(entry);
            string displayName = header.DisplayName;
            progress?.Report(new GenerateScriptsGenerationProgress(
                GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, null));

            GenerateScriptsUnit reportedUnit;
            try
            {
                var scripter = getScripter(step.Action == GenerateScriptsStepAction.Drop, false);
                var urn = urnByKey[entry.Key];
                using var enumerator = EnumerateUnitBatches(server, database, urn, entry, scripter, cancellationToken).GetEnumerator();
                if (enumerator.MoveNext())
                {
                    if (!combinedReplayOpened)
                    {
                        replayHeader = header;
                        GenerateScriptsDataReplay.WriteReplayHeader(sink, replayHeader, allQuotedTables, removesRows);
                        combinedReplayOpened = true;
                    }
                    GenerateScriptsDataReplay.WriteReplayStep(sink, Rest(enumerator), cancellationToken);
                }
                reportedUnit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, []);
            }
            catch (Exception exception) when (IsObjectScriptingFailure(exception))
            {
                string reason = GetReason(exception);
                if (!configuration.ContinueScriptingOnError)
                {
                    throw new GenerateScriptsException(
                        displayName,
                        Localizer.CoreText("ScriptFailedWithReason", entry.TypeName, displayName, reason),
                        exception);
                }
                reportedUnit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, [], reason);
            }

            progress?.Report(new GenerateScriptsGenerationProgress(
                GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, reportedUnit));
            index++;
        }

        if (combinedReplayOpened && replayHeader is not null)
        {
            GenerateScriptsDataReplay.WriteReplayFooter(sink);
            sink.CompleteUnit(replayHeader);
        }
    }

    private static IEnumerable<string> Rest(IEnumerator<string> enumerator)
    {
        do
        {
            yield return enumerator.Current;
        }
        while (enumerator.MoveNext());
    }

    private static IEnumerable<string> EnumerateUnitBatches(
        Server server,
        Database database,
        Urn urn,
        GenerateScriptsPlanEntry entry,
        Scripter scripter,
        CancellationToken cancellationToken)
    {
        // DLG-009 §7 rule 13: encrypted modules are skipped with a row-level error.
        if (IsEncrypted(server, urn))
            throw new SmoException(Localizer.CoreText("ScriptErrorEncrypted"));

        bool batchInserts = !scripter.Options.ScriptDrops && scripter.Options.ScriptData &&
            urn.Type == nameof(Table);
        var statements = batchInserts
            ? ScriptTableData(server, database, urn, entry, scripter, cancellationToken)
            : scripter.EnumScript(new Urn[] { urn });
        return batchInserts
            ? BatchTableInserts(statements)
            : statements.Where(statement => !string.IsNullOrWhiteSpace(statement));
    }

    private static bool IsObjectScriptingFailure(Exception exception) =>
        exception is not OperationCanceledException
            and not GenerateScriptsScriptSizeLimitException
            and not IOException
            and not UnauthorizedAccessException;

    private static GenerateScriptsUnitHeader ToHeader(GenerateScriptsPlanEntry entry) =>
        new(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName);

    /// <summary>Scripts <paramref name="selection"/> on <paramref name="server"/> in dependency order
    /// with the wizard's options. Run on a background thread.</summary>
    public static GenerateScriptsGenerationResult Generate(
        Server server,
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        IProgress<GenerateScriptsGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Report(new GenerateScriptsGenerationProgress(
            GenerateScriptsGenerationStage.GettingObjectList, 0, 0, selection.DatabaseName, null));

        var configuration = GenerateScriptsOptionsMapper.ToSmo(options, server);
        var urns = SmoGenerateScriptsObjectCatalog.ResolveUrns(server, selection);
        var database = server.Databases[selection.DatabaseName]
            ?? throw SmoScriptingException.NotFound(SmoObjectFamily.Database, selection.DatabaseName);

        var (createOrder, urnByKey) = BuildCreateOrder(server, database, urns, configuration, cancellationToken);
        var steps = GenerateScriptsPlanner.BuildSteps(
            createOrder,
            database.Name,
            configuration.DropAndCreate,
            configuration.PrimaryOptions.IncludeDatabaseContext);

        // Script DROP puts ScriptDrops in the primary options; Script DROP and CREATE adds drop options.
        var dropSource = configuration.DropOptions ?? configuration.PrimaryOptions;
        var scripters = new Dictionary<(bool Drop, bool Extra), Scripter>();
        Scripter GetScripter(bool drop, bool extra)
        {
            if (!scripters.TryGetValue((drop, extra), out var scripter))
            {
                scripter = new Scripter(server)
                {
                    Options = ForUnit(drop ? dropSource : configuration.PrimaryOptions, extra)
                };
                // Match the DML target to the table whose foreign keys the replay manages.
                if (configuration.DataTypes == GenerateScriptsDataTypes.DataOnly)
                    scripter.Options.SchemaQualify = true;
                scripters[(drop, extra)] = scripter;
            }
            return scripter;
        }

        int total = steps.Count(step => step.Action != GenerateScriptsStepAction.UseDatabase);
        int index = 0;
        var units = new List<GenerateScriptsUnit>(steps.Count);
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (step.Action == GenerateScriptsStepAction.UseDatabase)
            {
                units.Add(new GenerateScriptsUnit(
                    GenerateScriptsUnitKind.DatabaseContext,
                    "Database",
                    null,
                    step.ContextDatabase!,
                    [GenerateScriptsPlanner.UseStatement(step.ContextDatabase!)]));
                continue;
            }

            var entry = step.Entry!;
            string displayName = string.IsNullOrWhiteSpace(entry.SchemaName)
                ? entry.ObjectName
                : $"{entry.SchemaName}.{entry.ObjectName}";
            progress?.Report(new GenerateScriptsGenerationProgress(
                GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, null));

            GenerateScriptsUnit unit;
            try
            {
                var scripter = GetScripter(
                    step.Action == GenerateScriptsStepAction.Drop,
                    entry.Kind is GenerateScriptsUnitKind.ForeignKey or GenerateScriptsUnitKind.Trigger);
                var urn = urnByKey[entry.Key];
                // DLG-009 §7 rule 13: encrypted modules are skipped with a row-level error.
                if (IsEncrypted(server, urn))
                    throw new SmoException(Localizer.CoreText("ScriptErrorEncrypted"));
                bool batchInserts = !scripter.Options.ScriptDrops && scripter.Options.ScriptData &&
                    urn.Type == nameof(Table);
                var statements = batchInserts
                    ? ScriptTableData(server, database, urn, entry, scripter, cancellationToken)
                    : scripter.EnumScript(new Urn[] { urn });
                var batches = batchInserts
                    ? BatchTableInserts(statements).ToArray()
                    : statements.Where(statement => !string.IsNullOrWhiteSpace(statement)).ToArray();
                unit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, batches);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                string reason = GetReason(exception);
                if (!configuration.ContinueScriptingOnError)
                {
                    throw new GenerateScriptsException(
                        displayName,
                        Localizer.CoreText("ScriptFailedWithReason", entry.TypeName, displayName, reason),
                        exception);
                }
                unit = new GenerateScriptsUnit(entry.Kind, entry.TypeName, entry.SchemaName, entry.ObjectName, [], reason);
            }

            units.Add(unit);
            progress?.Report(new GenerateScriptsGenerationProgress(
                GenerateScriptsGenerationStage.PreparingObject, index, total, displayName, unit));
            index++;
        }

        var result = new GenerateScriptsGenerationResult(database.Name, units);
        return configuration.DataTypes == GenerateScriptsDataTypes.DataOnly
            ? result with { ReplayUnits = GenerateScriptsDataReplay.BuildOutput(units, configuration) }
            : result;
    }

    private static IEnumerable<string> ScriptTableData(
        Server server, Database database, Urn urn, GenerateScriptsPlanEntry entry, Scripter scripter,
        CancellationToken cancellationToken)
    {
        bool hasInserts = false;
        foreach (string statement in scripter.EnumScript(new Urn[] { urn }))
        {
            hasInserts |= statement.StartsWith("INSERT ", StringComparison.Ordinal);
            yield return statement;
        }
        if (hasInserts)
            yield break;

        string name = SmoTemplateGenerator.QuoteObjectName(entry.SchemaName, entry.ObjectName);
        string catalog = SmoTemplateGenerator.QuoteIdentifier(database.Name);
        string source = $"{catalog}.{name}";
        string sourceLiteral = source.Replace("'", "''", StringComparison.Ordinal);
        // SMO emits no data statements when all the values are generated by SQL Server.
        // Identity columns remain insertable through IDENTITY_INSERT.
        var insertable = server.ConnectionContext.ExecuteScalar($"""
            SELECT TOP (1) 1
            FROM {catalog}.sys.columns
            WHERE object_id = OBJECT_ID(N'{sourceLiteral}', N'U')
              AND (is_identity = 1 OR (is_computed = 0 AND is_hidden = 0
                   AND generated_always_type = 0 AND system_type_id <> TYPE_ID(N'timestamp')))
            """);
        if (insertable is not null)
            yield break;

        long rows = (long)server.ConnectionContext.ExecuteScalar($"SELECT COUNT_BIG(*) FROM {source}");
        string target = SmoTemplateGenerator.QuoteObjectName(
            entry.SchemaName, entry.ObjectName, scripter.Options.SchemaQualify);
        string insert = $"INSERT {target} DEFAULT VALUES";
        for (long row = 0; row < rows; row++)
        {
            if (row % InsertRowsPerBatch == 0)
                cancellationToken.ThrowIfCancellationRequested();
            yield return insert;
        }
    }

    private static IEnumerable<string> BatchTableInserts(IEnumerable<string> statements)
    {
        var inserts = new List<string>(InsertRowsPerBatch);
        foreach (var statement in statements)
        {
            if (string.IsNullOrWhiteSpace(statement))
                continue;
            // SMO emits one INSERT per row and separate SET statements for the table.
            if (statement.StartsWith("INSERT ", StringComparison.Ordinal))
            {
                inserts.Add(statement);
                if (inserts.Count == InsertRowsPerBatch)
                {
                    yield return string.Join('\n', inserts);
                    inserts.Clear();
                }
            }
            else
            {
                if (inserts.Count > 0)
                {
                    yield return string.Join('\n', inserts);
                    inserts.Clear();
                }
                yield return statement;
            }
        }
        if (inserts.Count > 0)
            yield return string.Join('\n', inserts);
    }

    /// <summary>Resolves the create order: tiers from <see cref="GenerateScriptsUnitKind"/>, with
    /// schema-scoped objects ordered by SMO's dependency walker. Foreign keys and DML triggers of
    /// scripted tables and views are split out so they run after every table.</summary>
    private static (IReadOnlyList<GenerateScriptsPlanEntry> Order, Dictionary<string, Urn> UrnByKey) BuildCreateOrder(
        Server server,
        Database database,
        Urn[] selected,
        GenerateScriptsSmoConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var entries = new List<GenerateScriptsPlanEntry>();
        var urnByKey = new Dictionary<string, Urn>(StringComparer.Ordinal);
        bool scriptSchema = configuration.PrimaryOptions.ScriptSchema;

        void Add(Urn urn, GenerateScriptsUnitKind kind, string? schema = null)
        {
            if (!scriptSchema && urn.Type != nameof(Table))
                return;

            urnByKey.TryAdd(urn.Value, urn);
            entries.Add(new GenerateScriptsPlanEntry(
                kind,
                urn.Type,
                schema ?? NullIfEmpty(urn.GetAttribute("Schema")),
                urn.GetAttribute("Name") ?? urn.Value,
                urn.Value));
        }

        var orderable = new List<Urn>();
        foreach (var urn in selected)
        {
            switch (urn.Type)
            {
                case nameof(Database):
                    Add(urn, GenerateScriptsUnitKind.Database);
                    break;
                case nameof(User):
                case "Role":
                case nameof(ApplicationRole):
                    Add(urn, GenerateScriptsUnitKind.Principal);
                    break;
                case nameof(Schema):
                case nameof(FullTextCatalog):
                    Add(urn, GenerateScriptsUnitKind.Container);
                    break;
                case "DdlTrigger":
                    Add(urn, GenerateScriptsUnitKind.DatabaseTrigger);
                    break;
                default:
                    orderable.Add(urn);
                    break;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var ordered = OrderByDependencies(server, database, orderable, configuration.PrimaryOptions.WithDependencies);
        foreach (var urn in ordered)
            Add(urn, GenerateScriptsUnitKind.Object);

        bool scriptsCreate = configuration.DropAndCreate != GenerateScriptsDropAndCreate.ScriptDrop;
        foreach (var urn in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!scriptSchema)
                break;

            var smoObject = server.GetSmoObject(urn);
            if (smoObject is Table table)
            {
                if (configuration.PrimaryOptions.DriForeignKeys)
                {
                    foreach (ForeignKey foreignKey in table.ForeignKeys)
                        Add(foreignKey.Urn, GenerateScriptsUnitKind.ForeignKey, table.Schema);
                }
                if (configuration.PrimaryOptions.Triggers && scriptsCreate)
                {
                    foreach (Trigger trigger in table.Triggers)
                        Add(trigger.Urn, GenerateScriptsUnitKind.Trigger, table.Schema);
                }
            }
            else if (smoObject is View view && configuration.PrimaryOptions.Triggers && scriptsCreate)
            {
                foreach (Trigger trigger in view.Triggers)
                    Add(trigger.Urn, GenerateScriptsUnitKind.Trigger, view.Schema);
            }
        }

        return (GenerateScriptsPlanner.OrderForCreate(entries), urnByKey);
    }

    /// <summary>Orders schema-scoped objects so every object follows the objects it depends on
    /// (DLG-009 §7 rules 5–6, §9 <c>sys.sql_expression_dependencies</c>, <c>sys.foreign_keys</c>).
    /// With <paramref name="withDependencies"/>, objects the selection needs are added.</summary>
    private static IReadOnlyList<Urn> OrderByDependencies(
        Server server,
        Database database,
        IReadOnlyList<Urn> objects,
        bool withDependencies)
    {
        if (objects.Count == 0)
            return [];

        var selectedKeys = new HashSet<string>(objects.Select(urn => urn.Value), StringComparer.Ordinal);
        var walker = new DependencyWalker(server);
        var tree = walker.DiscoverDependencies(objects.ToArray(), DependencyType.Parents);
        var walked = walker.WalkDependencies(tree);

        var result = new List<Urn>(objects.Count);
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (DependencyCollectionNode node in walked)
        {
            var urn = node.Urn;
            if (urn is null || !added.Add(urn.Value))
                continue;
            if (selectedKeys.Contains(urn.Value))
            {
                result.Add(urn);
                continue;
            }
            if (withDependencies &&
                DependencyOrderedTypes.Contains(urn.Type) &&
                string.Equals(urn.Parent?.GetAttribute("Name"), database.Name, StringComparison.Ordinal) &&
                !IsSystemObject(server, urn))
            {
                result.Add(urn);
            }
        }

        // The walker skips objects it cannot resolve; keep every selected object.
        foreach (var urn in objects)
        {
            if (added.Add(urn.Value))
                result.Add(urn);
        }

        return result;
    }

    private static bool IsEncrypted(Server server, Urn urn) =>
        urn.Type is nameof(View) or nameof(StoredProcedure) or nameof(UserDefinedFunction) or nameof(Trigger) or "DdlTrigger" &&
        server.GetSmoObject(urn) switch
        {
            View view => view.IsEncrypted,
            StoredProcedure procedure => procedure.IsEncrypted,
            UserDefinedFunction function => function.IsEncrypted,
            Trigger trigger => trigger.IsEncrypted,
            DatabaseDdlTrigger trigger => trigger.IsEncrypted,
            _ => false
        };

    private static bool IsSystemObject(Server server, Urn urn)
    {
        try
        {
            return server.GetSmoObject(urn) switch
            {
                Table table => table.IsSystemObject,
                View view => view.IsSystemObject,
                StoredProcedure procedure => procedure.IsSystemObject,
                UserDefinedFunction function => function.IsSystemObject,
                _ => false
            };
        }
        catch (Exception exception) when (exception is SmoException or ArgumentException)
        {
            return true;
        }
    }

    /// <summary>Options for scripting one unit: the caller owns ordering and context. Tables and
    /// views leave out foreign keys and triggers, which are scripted as their own units
    /// (<paramref name="extra"/>) after every table.</summary>
    private static ScriptingOptions ForUnit(ScriptingOptions source, bool extra) =>
        new(source)
        {
            WithDependencies = false,
            ContinueScriptingOnError = false, // Report failures for the complete unit in Generate.
            IncludeDatabaseContext = false,
            DriForeignKeys = extra,
            Triggers = extra,
            ScriptBatchTerminator = false,
            ToFileOnly = false,
            FileName = null
        };

    private static string GetReason(Exception exception)
    {
        var current = exception;
        while (current.InnerException is not null)
            current = current.InnerException;
        return current.Message;
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrEmpty(value) ? null : value;
}
