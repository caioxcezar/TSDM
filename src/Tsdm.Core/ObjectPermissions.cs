using System.Globalization;

namespace Tsdm.Core;

public enum ObjectPermissionKind { Server, Database, Table }

public sealed record ObjectPermissionTarget(ObjectPermissionKind Kind, string? Database = null,
    string? Schema = null, string? Table = null)
{
    public string SqlClass => Kind switch
    {
        ObjectPermissionKind.Server => "SERVER",
        ObjectPermissionKind.Database => "DATABASE",
        ObjectPermissionKind.Table => "OBJECT",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind))
    };

    public string? Entity => Kind switch
    {
        ObjectPermissionKind.Database => Database,
        ObjectPermissionKind.Table => $"{DeleteObjectSql.QuoteIdentifier(Schema!)}.{DeleteObjectSql.QuoteIdentifier(Table!)}",
        _ => null
    };

    internal string OnClause => Kind switch
    {
        ObjectPermissionKind.Database => $" ON DATABASE::{DeleteObjectSql.QuoteIdentifier(Database!)}",
        ObjectPermissionKind.Table => $" ON OBJECT::{Entity}",
        _ => ""
    };

    public string InDatabase(string sql) => Database is { } database
        ? $"USE {DeleteObjectSql.QuoteIdentifier(database)};\n{sql}" : sql;
}

public sealed record ObjectPermissionPrincipal(int Id, string Name, string Type);

public sealed record ObjectPermissionEntry(int PrincipalId, LoginPermission Permission, string? Column = null);

public sealed record EffectiveObjectPermission(string Name, string? Column);

public sealed record ObjectPermissionSnapshot(
    ObjectPermissionTarget Target,
    IReadOnlyList<ObjectPermissionPrincipal> Principals,
    IReadOnlyList<string> Available,
    IReadOnlyList<string> Columns,
    IReadOnlyList<ObjectPermissionEntry> Explicit,
    int? ObjectId = null)
{
    public static ObjectPermissionSnapshot Empty { get; } = new(new(ObjectPermissionKind.Server), [], [], [], []);
}

public interface IObjectPermissionsSession
{
    Task<ObjectPermissionSnapshot> LoadObjectPermissionsAsync(CancellationToken token) =>
        Task.FromResult(ObjectPermissionSnapshot.Empty);

    Task<IReadOnlyList<EffectiveObjectPermission>> LoadEffectiveObjectPermissionsAsync(
        ObjectPermissionPrincipal principal, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<EffectiveObjectPermission>>([]);

    Task ApplyObjectPermissionAsync(string sql, CancellationToken token) => throw new NotSupportedException();
}

public sealed class ObjectPermissionEdit(ObjectPermissionPrincipal principal, LoginPermission original, string? column)
{
    private readonly LoginPermissionEdit _edit = new(new LoginSecurable(LoginSecurableKind.Server, ""), original);

    public ObjectPermissionPrincipal Principal => principal;
    public LoginPermission Original => _edit.Original;
    public string? Column => column;
    public LoginPermissionState State => _edit.State;
    public bool HasChanged => _edit.HasChanged;
    public bool RequiresCascade => _edit.RequiresCascade;

    public void Set(LoginPermissionState state) => _edit.Set(state);

    internal void MarkApplied() => _edit.MarkApplied();

    internal string BuildStatement(ObjectPermissionSnapshot source)
    {
        var target = source.Target;
        var on = target.OnClause + (Column is { } name ? $" ({DeleteObjectSql.QuoteIdentifier(name)})" : "");
        var quotedName = DeleteObjectSql.QuoteUnicodeLiteral(principal.Name);
        var principalId = target.Kind == ObjectPermissionKind.Server
            ? $"(SELECT principal_id FROM sys.server_principals WHERE name = {quotedName})"
            : $"DATABASE_PRINCIPAL_ID({quotedName})";
        var sql = string.Create(CultureInfo.InvariantCulture,
            $"IF ISNULL({principalId}, -1) <> {principal.Id} THROW 50000, N'The permission principal has changed.', 1;\n");
        if (source.ObjectId is { } id)
            sql += string.Create(CultureInfo.InvariantCulture,
                $"IF ISNULL(OBJECT_ID({DeleteObjectSql.QuoteUnicodeLiteral(target.Entity!)}), -1) <> {id} THROW 50000, N'The permission target has changed.', 1;\n");

        return sql + _edit.BuildStatement(DeleteObjectSql.QuoteIdentifier(principal.Name), on);
    }
}

/// <summary>Stages explicit edits by principal and scopes Script and Apply to the same securable.</summary>
public sealed class ObjectPermissionsModel
{
    private readonly Dictionary<(int Id, string? Column), IReadOnlyList<ObjectPermissionEdit>> _edits = [];
    public ObjectPermissionSnapshot Snapshot { get; private set; } = ObjectPermissionSnapshot.Empty;
    public bool HasChanges => Pending.Any();
    public bool RequiresCascade => Pending.Any(edit => edit.RequiresCascade);

    private IEnumerable<ObjectPermissionEdit> Pending => _edits.Values.SelectMany(edits => edits).Where(edit => edit.HasChanged);

    public void Load(ObjectPermissionSnapshot snapshot)
    {
        Snapshot = snapshot;
        _edits.Clear();
    }

    public IReadOnlyList<ObjectPermissionEdit> ForPrincipal(ObjectPermissionPrincipal principal, string? column)
    {
        var key = (principal.Id, column);
        if (!_edits.TryGetValue(key, out var edits))
        {
            var explicitPermissions = Snapshot.Explicit.Where(entry => entry.PrincipalId == principal.Id && entry.Column == column)
                .ToLookup(entry => entry.Permission.Name, entry => entry.Permission, StringComparer.Ordinal);
            var available = column == null ? Snapshot.Available : Snapshot.Available.Where(name =>
                name is "SELECT" or "UPDATE" or "REFERENCES" or "UNMASK");
            edits = available.Concat(explicitPermissions.Select(entry => entry.Key)).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).SelectMany(name => explicitPermissions[name].DefaultIfEmpty(new LoginPermission(name)))
                .Select(permission => new ObjectPermissionEdit(principal, permission, column)).ToArray();
            _edits.Add(key, edits);
        }
        return edits;
    }

    public string? BuildScript(string cascadeWarning)
    {
        if (!HasChanges)
            return null;
        var statements = string.Join("\n", Pending.Select(edit => edit.BuildStatement(Snapshot)));
        if (RequiresCascade)
            statements = "-- " + cascadeWarning.Replace("\n", " ", StringComparison.Ordinal) + "\n" + statements;
        return Snapshot.Target.InDatabase(statements);
    }

    public async Task ApplyAsync(IObjectPermissionsSession session, CancellationToken token)
    {
        foreach (var edit in Pending.ToArray())
        {
            await session.ApplyObjectPermissionAsync(edit.BuildStatement(Snapshot), token);
            edit.MarkApplied();
        }
    }
}
