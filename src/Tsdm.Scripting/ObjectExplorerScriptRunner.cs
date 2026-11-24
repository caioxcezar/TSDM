using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Executes Script As requests against SMO using <see cref="SmoScripter"/> and
/// <see cref="ScriptingSettings"/> (OE-006 §6, §7).</summary>
public static class ObjectExplorerScriptRunner
{
    public static SmoObjectFamily ToSmoFamily(ScriptAsObjectType objectType) => objectType switch
    {
        ScriptAsObjectType.Database => SmoObjectFamily.Database,
        ScriptAsObjectType.Table => SmoObjectFamily.Table,
        ScriptAsObjectType.View => SmoObjectFamily.View,
        ScriptAsObjectType.StoredProcedure => SmoObjectFamily.StoredProcedure,
        ScriptAsObjectType.ScalarFunction => SmoObjectFamily.ScalarFunction,
        ScriptAsObjectType.TableValuedFunction => SmoObjectFamily.TableValuedFunction,
        ScriptAsObjectType.Trigger => SmoObjectFamily.Trigger,
        ScriptAsObjectType.DatabaseTrigger => SmoObjectFamily.DatabaseTrigger,
        ScriptAsObjectType.Login => SmoObjectFamily.Login,
        ScriptAsObjectType.Index => SmoObjectFamily.Index,
        ScriptAsObjectType.Key => SmoObjectFamily.Key,
        ScriptAsObjectType.Constraint => SmoObjectFamily.Constraint,
        ScriptAsObjectType.Statistics => SmoObjectFamily.Statistics,
        ScriptAsObjectType.Synonym => SmoObjectFamily.Synonym,
        ScriptAsObjectType.Sequence => SmoObjectFamily.Sequence,
        ScriptAsObjectType.Type => SmoObjectFamily.Type,
        ScriptAsObjectType.Schema => SmoObjectFamily.Schema,
        ScriptAsObjectType.DatabaseRole => SmoObjectFamily.DatabaseRole,
        ScriptAsObjectType.ServerRole => SmoObjectFamily.ServerRole,
        ScriptAsObjectType.User => SmoObjectFamily.User,
        ScriptAsObjectType.Session => SmoObjectFamily.Session,
        _ => SmoObjectFamily.Other
    };

    public static SmoObjectTarget ToSmoTarget(ScriptAsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new SmoObjectTarget(
            ToSmoFamily(request.ObjectType),
            request.DatabaseName,
            request.ObjectName,
            request.SchemaName,
            request.ParentSchemaName,
            request.ParentObjectName);
    }

    /// <summary>Generates T-SQL for <paramref name="request"/> and <paramref name="action"/>
    /// against an existing SMO <paramref name="server"/>.</summary>
    public static string Generate(
        Server server,
        ScriptAsRequest request,
        ScriptAsAction action,
        ScriptingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(settings);

        var target = ToSmoTarget(request);
        return action switch
        {
            ScriptAsAction.Create => SmoScripter.ScriptObject(server, target, settings, SmoDdlAction.Create),
            ScriptAsAction.Alter => SmoScripter.ScriptObject(server, target, settings, SmoDdlAction.Alter),
            ScriptAsAction.CreateOrAlter => SmoScripter.ScriptObject(server, target, settings, SmoDdlAction.CreateOrAlter),
            ScriptAsAction.Drop => SmoScripter.ScriptObject(server, target, settings, SmoDdlAction.Drop),
            ScriptAsAction.DropAndCreate => SmoScripter.ScriptObject(server, target, settings, SmoDdlAction.DropAndCreate),
            ScriptAsAction.Select => SmoScripter.ScriptTemplate(server, target, settings, SmoTemplateAction.Select),
            ScriptAsAction.Insert => SmoScripter.ScriptTemplate(server, target, settings, SmoTemplateAction.Insert),
            ScriptAsAction.Update => SmoScripter.ScriptTemplate(server, target, settings, SmoTemplateAction.Update),
            ScriptAsAction.Delete => SmoScripter.ScriptTemplate(server, target, settings, SmoTemplateAction.Delete),
            ScriptAsAction.Execute => SmoScripter.ScriptTemplate(server, target, settings, SmoTemplateAction.Execute),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported Script As action.")
        };
    }

    /// <summary>Opens a dedicated SQL connection and runs SMO scripting on a background thread
    /// (OE-006 §7.1).</summary>
    public static async Task<string> GenerateAsync(
        Func<CancellationToken, Task<SqlConnection>> openConnection,
        ScriptAsRequest request,
        ScriptAsAction action,
        ScriptingSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(openConnection);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(settings);

        await using var connection = await openConnection(cancellationToken).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var serverConnection = new ServerConnection(connection);
            var server = new Server(serverConnection);
            return Generate(server, request, action, settings);
        }, cancellationToken).ConfigureAwait(false);
    }
}
