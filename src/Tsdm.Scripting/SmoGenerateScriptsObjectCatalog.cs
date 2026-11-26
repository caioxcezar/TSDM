using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Binds the Generate Scripts Choose Objects tree and selected object set to SMO
/// (DLG-009 §5, §7, §9).</summary>
public sealed class SmoGenerateScriptsObjectCatalog : IGenerateScriptsObjectCatalog
{
    private readonly Func<CancellationToken, Task<SqlConnection>> _openConnection;
    private readonly string _databaseName;

    public SmoGenerateScriptsObjectCatalog(
        Func<CancellationToken, Task<SqlConnection>> openConnection,
        string databaseName)
    {
        ArgumentNullException.ThrowIfNull(openConnection);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        _openConnection = openConnection;
        _databaseName = databaseName;
    }

    public async Task<IReadOnlyList<GenerateScriptsObjectCategory>> GetAvailableCategoriesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var server = CreateServer(connection);
            return GetAvailableCategories(server, _databaseName);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<GenerateScriptsObjectItem>> GetObjectsAsync(
        GenerateScriptsObjectCategory category,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var server = CreateServer(connection);
            return GetObjects(server, _databaseName, category);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Urn[]> ResolveUrnsAsync(
        GenerateScriptsSelectionSnapshot selection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var server = CreateServer(connection);
            return ResolveUrns(server, selection);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the ordered Generate Scripts object categories that contain at least one
    /// non-system object in <paramref name="databaseName"/> (DLG-009 §5).</summary>
    public static IReadOnlyList<GenerateScriptsObjectCategory> GetAvailableCategories(
        Server server,
        string databaseName)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        var database = GetDatabase(server, databaseName);
        ConfigureMinimalInitFields(server);

        var available = new List<GenerateScriptsObjectCategory>();
        foreach (var category in GenerateScriptsObjectCategories.All)
        {
            if (HasAnyObject(database, category))
                available.Add(category);
        }

        return available;
    }

    /// <summary>Returns the sorted non-system objects in <paramref name="category"/> for
    /// <paramref name="databaseName"/> (DLG-009 §5, §7 rule 3).</summary>
    public static IReadOnlyList<GenerateScriptsObjectItem> GetObjects(
        Server server,
        string databaseName,
        GenerateScriptsObjectCategory category)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        var database = GetDatabase(server, databaseName);
        ConfigureMinimalInitFields(server);

        return EnumerateObjects(database, category)
            .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.DisplayName, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Resolves a <see cref="GenerateScriptsSelectionSnapshot"/> to SMO <see cref="Urn"/>
    /// instances for scripting (DLG-009 §5, §7).</summary>
    public static Urn[] ResolveUrns(Server server, GenerateScriptsSelectionSnapshot selection)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentException.ThrowIfNullOrWhiteSpace(selection.DatabaseName);

        var database = GetDatabase(server, selection.DatabaseName);
        ConfigureMinimalInitFields(server);

        var urns = new List<Urn>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void AddUrn(Urn? urn)
        {
            if (urn is not null && seen.Add(urn.Value))
                urns.Add(urn);
        }

        if (selection.Mode == GenerateScriptsSelectionMode.EntireDatabase)
        {
            AddUrn(database.Urn);
            foreach (var category in GenerateScriptsObjectCategories.All)
            {
                foreach (var urn in EnumerateCategoryUrns(database, category))
                    AddUrn(urn);
            }

            return urns.ToArray();
        }

        foreach (var category in selection.UnloadedCheckedCategories)
        {
            foreach (var urn in EnumerateCategoryUrns(database, category))
                AddUrn(urn);
        }

        foreach (var item in selection.CheckedObjects)
            AddUrn(ResolveItemUrn(database, item));

        return urns.ToArray();
    }

    private static Server CreateServer(SqlConnection connection)
    {
        var serverConnection = new ServerConnection(connection);
        var server = new Server(serverConnection);
        ConfigureMinimalInitFields(server);
        return server;
    }

    private static void ConfigureMinimalInitFields(Server server)
    {
        server.SetDefaultInitFields(typeof(Table), nameof(Table.IsSystemObject));
        server.SetDefaultInitFields(typeof(View), nameof(View.IsSystemObject));
        server.SetDefaultInitFields(typeof(StoredProcedure), nameof(StoredProcedure.IsSystemObject));
        server.SetDefaultInitFields(typeof(UserDefinedFunction), nameof(UserDefinedFunction.IsSystemObject));
        server.SetDefaultInitFields(typeof(DatabaseDdlTrigger), nameof(DatabaseDdlTrigger.IsSystemObject));
        server.SetDefaultInitFields(typeof(Schema), nameof(Schema.IsSystemObject));
        server.SetDefaultInitFields(typeof(User), nameof(User.IsSystemObject));
        server.SetDefaultInitFields(typeof(DatabaseRole), nameof(DatabaseRole.IsFixedRole));
    }

    private static Database GetDatabase(Server server, string databaseName) =>
        server.Databases[databaseName]
        ?? throw SmoScriptingException.NotFound(SmoObjectFamily.Database, databaseName);

    private static bool HasAnyObject(Database database, GenerateScriptsObjectCategory category) => category switch
    {
        GenerateScriptsObjectCategory.Tables =>
            database.Tables.Cast<Table>().Any(t => !t.IsSystemObject),
        GenerateScriptsObjectCategory.Views =>
            database.Views.Cast<View>().Any(v => !v.IsSystemObject),
        GenerateScriptsObjectCategory.StoredProcedures =>
            database.StoredProcedures.Cast<StoredProcedure>().Any(p => !p.IsSystemObject),
        GenerateScriptsObjectCategory.UserDefinedFunctions =>
            database.UserDefinedFunctions.Cast<UserDefinedFunction>().Any(f => !f.IsSystemObject),
        GenerateScriptsObjectCategory.UserDefinedDataTypes =>
            database.UserDefinedDataTypes.Count > 0,
        GenerateScriptsObjectCategory.UserDefinedTableTypes =>
            database.UserDefinedTableTypes.Count > 0,
        GenerateScriptsObjectCategory.DatabaseDdlTriggers =>
            database.Triggers.Cast<DatabaseDdlTrigger>().Any(t => !t.IsSystemObject),
        GenerateScriptsObjectCategory.XmlSchemaCollections =>
            database.XmlSchemaCollections.Count > 0,
        GenerateScriptsObjectCategory.Schemas =>
            database.Schemas.Cast<Schema>().Any(s => !s.IsSystemObject),
        GenerateScriptsObjectCategory.Sequences =>
            database.Sequences.Count > 0,
        GenerateScriptsObjectCategory.Synonyms =>
            database.Synonyms.Count > 0,
        GenerateScriptsObjectCategory.Users =>
            database.Users.Cast<User>().Any(u => !u.IsSystemObject),
        GenerateScriptsObjectCategory.DatabaseRoles =>
            database.Roles.Cast<DatabaseRole>().Any(IsUserDatabaseRole),
        GenerateScriptsObjectCategory.ApplicationRoles =>
            database.ApplicationRoles.Count > 0,
        GenerateScriptsObjectCategory.FullTextCatalogs =>
            database.FullTextCatalogs.Count > 0,
        _ => false
    };

    private static IEnumerable<GenerateScriptsObjectItem> EnumerateObjects(
        Database database,
        GenerateScriptsObjectCategory category)
    {
        switch (category)
        {
            case GenerateScriptsObjectCategory.Tables:
                foreach (Table table in database.Tables)
                {
                    if (!table.IsSystemObject)
                        yield return new(category, table.Schema, table.Name);
                }
                break;

            case GenerateScriptsObjectCategory.Views:
                foreach (View view in database.Views)
                {
                    if (!view.IsSystemObject)
                        yield return new(category, view.Schema, view.Name);
                }
                break;

            case GenerateScriptsObjectCategory.StoredProcedures:
                foreach (StoredProcedure proc in database.StoredProcedures)
                {
                    if (!proc.IsSystemObject)
                        yield return new(category, proc.Schema, proc.Name);
                }
                break;

            case GenerateScriptsObjectCategory.UserDefinedFunctions:
                foreach (UserDefinedFunction func in database.UserDefinedFunctions)
                {
                    if (!func.IsSystemObject)
                        yield return new(category, func.Schema, func.Name);
                }
                break;

            case GenerateScriptsObjectCategory.UserDefinedDataTypes:
                foreach (UserDefinedDataType uddt in database.UserDefinedDataTypes)
                    yield return new(category, uddt.Schema, uddt.Name);
                break;

            case GenerateScriptsObjectCategory.UserDefinedTableTypes:
                foreach (UserDefinedTableType udtt in database.UserDefinedTableTypes)
                    yield return new(category, udtt.Schema, udtt.Name);
                break;

            case GenerateScriptsObjectCategory.DatabaseDdlTriggers:
                foreach (DatabaseDdlTrigger trigger in database.Triggers)
                {
                    if (!trigger.IsSystemObject)
                        yield return new(category, null, trigger.Name);
                }
                break;

            case GenerateScriptsObjectCategory.XmlSchemaCollections:
                foreach (XmlSchemaCollection xml in database.XmlSchemaCollections)
                    yield return new(category, xml.Schema, xml.Name);
                break;

            case GenerateScriptsObjectCategory.Schemas:
                foreach (Schema schema in database.Schemas)
                {
                    if (!schema.IsSystemObject)
                        yield return new(category, null, schema.Name);
                }
                break;

            case GenerateScriptsObjectCategory.Sequences:
                foreach (Sequence seq in database.Sequences)
                    yield return new(category, seq.Schema, seq.Name);
                break;

            case GenerateScriptsObjectCategory.Synonyms:
                foreach (Synonym synonym in database.Synonyms)
                    yield return new(category, synonym.Schema, synonym.Name);
                break;

            case GenerateScriptsObjectCategory.Users:
                foreach (User user in database.Users)
                {
                    if (!user.IsSystemObject)
                        yield return new(category, null, user.Name);
                }
                break;

            case GenerateScriptsObjectCategory.DatabaseRoles:
                foreach (DatabaseRole role in database.Roles)
                {
                    if (IsUserDatabaseRole(role))
                        yield return new(category, null, role.Name);
                }
                break;

            case GenerateScriptsObjectCategory.ApplicationRoles:
                foreach (ApplicationRole appRole in database.ApplicationRoles)
                    yield return new(category, null, appRole.Name);
                break;

            case GenerateScriptsObjectCategory.FullTextCatalogs:
                foreach (FullTextCatalog catalog in database.FullTextCatalogs)
                    yield return new(category, null, catalog.Name);
                break;
        }
    }

    private static IEnumerable<Urn> EnumerateCategoryUrns(
        Database database,
        GenerateScriptsObjectCategory category)
    {
        switch (category)
        {
            case GenerateScriptsObjectCategory.Tables:
                foreach (Table table in database.Tables)
                {
                    if (!table.IsSystemObject)
                        yield return table.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.Views:
                foreach (View view in database.Views)
                {
                    if (!view.IsSystemObject)
                        yield return view.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.StoredProcedures:
                foreach (StoredProcedure proc in database.StoredProcedures)
                {
                    if (!proc.IsSystemObject)
                        yield return proc.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.UserDefinedFunctions:
                foreach (UserDefinedFunction func in database.UserDefinedFunctions)
                {
                    if (!func.IsSystemObject)
                        yield return func.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.UserDefinedDataTypes:
                foreach (UserDefinedDataType uddt in database.UserDefinedDataTypes)
                    yield return uddt.Urn;
                break;

            case GenerateScriptsObjectCategory.UserDefinedTableTypes:
                foreach (UserDefinedTableType udtt in database.UserDefinedTableTypes)
                    yield return udtt.Urn;
                break;

            case GenerateScriptsObjectCategory.DatabaseDdlTriggers:
                foreach (DatabaseDdlTrigger trigger in database.Triggers)
                {
                    if (!trigger.IsSystemObject)
                        yield return trigger.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.XmlSchemaCollections:
                foreach (XmlSchemaCollection xml in database.XmlSchemaCollections)
                    yield return xml.Urn;
                break;

            case GenerateScriptsObjectCategory.Schemas:
                foreach (Schema schema in database.Schemas)
                {
                    if (!schema.IsSystemObject)
                        yield return schema.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.Sequences:
                foreach (Sequence seq in database.Sequences)
                    yield return seq.Urn;
                break;

            case GenerateScriptsObjectCategory.Synonyms:
                foreach (Synonym synonym in database.Synonyms)
                    yield return synonym.Urn;
                break;

            case GenerateScriptsObjectCategory.Users:
                foreach (User user in database.Users)
                {
                    if (!user.IsSystemObject)
                        yield return user.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.DatabaseRoles:
                foreach (DatabaseRole role in database.Roles)
                {
                    if (IsUserDatabaseRole(role))
                        yield return role.Urn;
                }
                break;

            case GenerateScriptsObjectCategory.ApplicationRoles:
                foreach (ApplicationRole appRole in database.ApplicationRoles)
                    yield return appRole.Urn;
                break;

            case GenerateScriptsObjectCategory.FullTextCatalogs:
                foreach (FullTextCatalog catalog in database.FullTextCatalogs)
                    yield return catalog.Urn;
                break;
        }
    }

    private static Urn? ResolveItemUrn(Database database, GenerateScriptsObjectItem item) => item.Category switch
    {
        GenerateScriptsObjectCategory.Tables =>
            database.Tables[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.Views =>
            database.Views[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.StoredProcedures =>
            database.StoredProcedures[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.UserDefinedFunctions =>
            database.UserDefinedFunctions[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.UserDefinedDataTypes =>
            database.UserDefinedDataTypes[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.UserDefinedTableTypes =>
            database.UserDefinedTableTypes[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.DatabaseDdlTriggers =>
            database.Triggers[item.ObjectName]?.Urn,
        GenerateScriptsObjectCategory.XmlSchemaCollections =>
            database.XmlSchemaCollections[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.Schemas =>
            database.Schemas[item.ObjectName]?.Urn,
        GenerateScriptsObjectCategory.Sequences =>
            database.Sequences[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.Synonyms =>
            database.Synonyms[item.ObjectName, item.SchemaName]?.Urn,
        GenerateScriptsObjectCategory.Users =>
            database.Users[item.ObjectName]?.Urn,
        GenerateScriptsObjectCategory.DatabaseRoles =>
            database.Roles[item.ObjectName]?.Urn,
        GenerateScriptsObjectCategory.ApplicationRoles =>
            database.ApplicationRoles[item.ObjectName]?.Urn,
        GenerateScriptsObjectCategory.FullTextCatalogs =>
            database.FullTextCatalogs[item.ObjectName]?.Urn,
        _ => null
    };

    private static bool IsUserDatabaseRole(DatabaseRole role) =>
        !role.IsFixedRole && !string.Equals(role.Name, "public", StringComparison.OrdinalIgnoreCase);
}
