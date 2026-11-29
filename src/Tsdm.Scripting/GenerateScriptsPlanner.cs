using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>One object to script in Generate Scripts, before ordering (DLG-009 §7 rule 5).</summary>
/// <param name="Kind">Ordering tier.</param>
/// <param name="TypeName">SMO type name.</param>
/// <param name="SchemaName">Owning schema, when schema-scoped.</param>
/// <param name="ObjectName">Object name.</param>
/// <param name="Key">Stable identity (the SMO URN value).</param>
public sealed record GenerateScriptsPlanEntry(
    GenerateScriptsUnitKind Kind,
    string TypeName,
    string? SchemaName,
    string ObjectName,
    string Key);

/// <summary>What a Generate Scripts plan step emits.</summary>
public enum GenerateScriptsStepAction
{
    /// <summary>A <c>USE</c> statement for <see cref="GenerateScriptsPlanStep.ContextDatabase"/>.</summary>
    UseDatabase,

    /// <summary>The CREATE script of <see cref="GenerateScriptsPlanStep.Entry"/>.</summary>
    Create,

    /// <summary>The DROP script of <see cref="GenerateScriptsPlanStep.Entry"/>.</summary>
    Drop
}

/// <summary>An ordered Generate Scripts output step.</summary>
public sealed record GenerateScriptsPlanStep(
    GenerateScriptsStepAction Action,
    GenerateScriptsPlanEntry? Entry,
    string? ContextDatabase = null);

/// <summary>Orders Generate Scripts objects so the output runs top to bottom on an empty server
/// (DLG-009 §7 rule 5): database, principals, schemas and full-text catalogs, then types, tables,
/// views, functions and procedures in dependency order, then DDL triggers, foreign keys and DML
/// triggers. DROP steps run in reverse order.</summary>
public static class GenerateScriptsPlanner
{
    /// <summary>Database context for steps that act on the database itself.</summary>
    public const string ServerContextDatabase = "master";

    /// <summary>Sorts <paramref name="entries"/> by tier. Order inside a tier is kept, so the
    /// caller passes <see cref="GenerateScriptsUnitKind.Object"/> entries in dependency order.
    /// Duplicate keys keep their first occurrence.</summary>
    public static IReadOnlyList<GenerateScriptsPlanEntry> OrderForCreate(IEnumerable<GenerateScriptsPlanEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return entries
            .Where(entry => seen.Add(entry.Key))
            .Select((entry, index) => (entry, index))
            .OrderBy(pair => pair.entry.Kind)
            .ThenBy(pair => pair.index)
            .Select(pair => pair.entry)
            .ToArray();
    }

    /// <summary>Builds the output steps for <paramref name="createOrder"/>. Script DROP reverses the
    /// order; Script DROP and CREATE emits the reversed DROP pass and then the CREATE pass. With
    /// <paramref name="useDatabase"/>, a <c>USE</c> step is emitted whenever the context changes:
    /// <c>master</c> for the database itself, <paramref name="databaseName"/> for everything else.</summary>
    public static IReadOnlyList<GenerateScriptsPlanStep> BuildSteps(
        IReadOnlyList<GenerateScriptsPlanEntry> createOrder,
        string databaseName,
        GenerateScriptsDropAndCreate mode,
        bool useDatabase)
    {
        ArgumentNullException.ThrowIfNull(createOrder);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        var steps = new List<GenerateScriptsPlanStep>();
        string? context = null;

        void Add(GenerateScriptsStepAction action, GenerateScriptsPlanEntry entry)
        {
            if (useDatabase)
            {
                string required = entry.Kind == GenerateScriptsUnitKind.Database
                    ? ServerContextDatabase
                    : databaseName;
                if (!string.Equals(context, required, StringComparison.Ordinal))
                {
                    steps.Add(new GenerateScriptsPlanStep(GenerateScriptsStepAction.UseDatabase, null, required));
                    context = required;
                }
            }
            steps.Add(new GenerateScriptsPlanStep(action, entry));
        }

        if (mode is GenerateScriptsDropAndCreate.ScriptDrop or GenerateScriptsDropAndCreate.ScriptDropAndCreate)
        {
            for (int i = createOrder.Count - 1; i >= 0; i--)
                Add(GenerateScriptsStepAction.Drop, createOrder[i]);
        }

        if (mode is GenerateScriptsDropAndCreate.ScriptCreate or GenerateScriptsDropAndCreate.ScriptDropAndCreate)
        {
            foreach (var entry in createOrder)
                Add(GenerateScriptsStepAction.Create, entry);
        }

        return steps;
    }

    /// <summary>Returns the <c>USE</c> batch for <paramref name="databaseName"/>.</summary>
    public static string UseStatement(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return $"USE [{databaseName.Replace("]", "]]", StringComparison.Ordinal)}]";
    }
}
