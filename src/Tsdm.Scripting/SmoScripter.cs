using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

public static class SmoScripter
{
    /// <summary>
    /// Generates batches from objects on the supplied server. Enumerate on a background thread
    /// for interactive workloads and keep the source connection available until enumeration ends.
    /// SMO may clone the connection for data reads, so initialize the server with a dedicated
    /// connection before its first open when scripting data.
    /// Script schema and role prerequisites separately when enabling dependency discovery.
    /// </summary>
    public static IEnumerable<string> ScriptBatches(Server server, Urn[] objects, ScriptingOptions options)
    {
        // The caller owns output formatting. Keep batch separators out of executable SQL.
        var scripter = new Scripter(server)
        {
            Options = new ScriptingOptions(options)
            {
                ScriptBatchTerminator = false,
                ToFileOnly = false,
                FileName = null
            }
        };
        return scripter.EnumScript(objects);
    }

    /// <summary>Generates batches for <paramref name="objects"/> using the user's
    /// Object Explorer ▸ Scripting options and the requested DDL action (OE-006 §7.2, §9).</summary>
    public static IEnumerable<string> ScriptBatches(
        Server server,
        Urn[] objects,
        ScriptingSettings settings,
        SmoDdlAction action)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(settings);

        return action switch
        {
            SmoDdlAction.Create => ScriptBatches(server, objects, ScriptingOptionsMapper.ToSmo(settings, server)),
            SmoDdlAction.Drop => ScriptBatches(server, objects, ScriptingOptionsMapper.ToSmoDrop(settings, server)),
            SmoDdlAction.DropAndCreate => ScriptDropAndCreateBatches(server, objects, settings),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported DDL scripting action.")
        };
    }

    /// <summary>Scripts <paramref name="objects"/> with the user's Object Explorer ▸ Scripting
    /// options (OE-006 §7.2) and joins the batches with the batch separator.</summary>
    public static string Script(Server server, Urn[] objects, ScriptingSettings settings) =>
        Script(server, objects, settings, SmoDdlAction.Create);

    /// <summary>Scripts <paramref name="objects"/> with the requested DDL action and the user's
    /// Object Explorer ▸ Scripting options, joining batches with the batch separator.</summary>
    public static string Script(Server server, Urn[] objects, ScriptingSettings settings, SmoDdlAction action)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ScriptAssembler.Join(ScriptBatches(server, objects, settings, action), settings);
    }

    /// <summary>Scripts a table by database, schema and table name using the requested DDL action.</summary>
    public static string ScriptTable(
        Server server,
        string databaseName,
        string schemaName,
        string tableName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentNullException.ThrowIfNull(settings);

        var database = server.Databases[databaseName]
            ?? throw new InvalidOperationException($"Database '{databaseName}' was not found on the server.");
        var table = database.Tables[tableName, schemaName]
            ?? throw new InvalidOperationException($"Table '{schemaName}.{tableName}' was not found in database '{databaseName}'.");

        return Script(server, [table.Urn], settings, action);
    }

    private static IEnumerable<string> ScriptDropAndCreateBatches(
        Server server,
        Urn[] objects,
        ScriptingSettings settings)
    {
        var dropOptions = ScriptingOptionsMapper.ToSmoDrop(settings, server);
        var createOptions = ScriptingOptionsMapper.ToSmo(settings, server);
        // Emit USE [<database>] at most once, before the DROP batches.
        createOptions.IncludeDatabaseContext = false;
        return ScriptBatches(server, objects, dropOptions)
            .Concat(ScriptBatches(server, objects, createOptions));
    }
}
