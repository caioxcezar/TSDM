namespace Tsdm.Core;

public enum LoginSecurableKind
{
    Server,
    Endpoint,
    Login,
    AvailabilityGroup,
    ServerRole
}

public sealed record LoginSecurable(LoginSecurableKind Kind, string Name, string? Identity = null)
{
    public string SqlClass => Kind switch
    {
        LoginSecurableKind.Server => "SERVER",
        LoginSecurableKind.Endpoint => "ENDPOINT",
        LoginSecurableKind.Login => "LOGIN",
        LoginSecurableKind.AvailabilityGroup => "AVAILABILITY GROUP",
        LoginSecurableKind.ServerRole => "SERVER ROLE",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind))
    };
}

public enum LoginPermissionState
{
    None,
    Grant,
    GrantWithOption,
    Deny
}

public sealed record LoginPermission(string Name, string? Grantor = null, LoginPermissionState State = LoginPermissionState.None);

public sealed record LoginSecurablePermissions(LoginSecurable Object, IReadOnlyList<LoginPermission> Permissions);

public sealed record LoginSecurableConflict(
    LoginSecurable Securable,
    string PermissionName,
    LoginPermissionState PendingState);

/// <summary>Pending edits against the explicit permissions read from SQL Server.</summary>
public sealed class LoginPermissionEdit(LoginSecurable securable, LoginPermission original)
{
    public LoginSecurable Securable { get; } = securable;

    public LoginPermission Original { get; private set; } = original;

    public LoginPermissionState State { get; private set; } = original.State;

    public bool IsConnectSql => Securable.Kind == LoginSecurableKind.Server && Original.Name == "CONNECT SQL";

    public bool HasChanged => State != Original.State;

    public bool RequiresCascade => Original.State == LoginPermissionState.GrantWithOption &&
        State is LoginPermissionState.None or LoginPermissionState.Deny;

    public void Set(LoginPermissionState state)
    {
        if (state is LoginPermissionState.GrantWithOption)
            throw new ArgumentOutOfRangeException(nameof(state));

        State = state == LoginPermissionState.Grant && Original.State == LoginPermissionState.GrantWithOption
            ? LoginPermissionState.GrantWithOption : state;
    }

    internal void MarkApplied() => Original = Original with
    {
        State = State,
        Grantor = State == LoginPermissionState.None ? null : Original.Grantor
    };

    internal string BuildStatement(string quotedLogin)
    {
        var target = Securable.Kind == LoginSecurableKind.Server
            ? string.Empty
            : $" ON {Securable.SqlClass}::{DeleteObjectSql.QuoteIdentifier(Securable.Name)}";
        return BuildStatement(quotedLogin, target);
    }

    internal string BuildStatement(string quotedLogin, string target)
    {
        var grantor = Original.Grantor is { } name ? $" AS {DeleteObjectSql.QuoteIdentifier(name)}" : string.Empty;
        var (verb, clause) = State switch
        {
            LoginPermissionState.Grant => ("GRANT", "TO"),
            LoginPermissionState.Deny => ("DENY", "TO"),
            _ => ("REVOKE", "FROM")
        };
        var cascade = RequiresCascade ? " CASCADE" : string.Empty;
        return $"{verb} {Original.Name}{target} {clause} {quotedLogin}{cascade}{grantor};";
    }
}
