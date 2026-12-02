namespace Tsdm.Core;

/// <summary>State of the Change Password form (DLG-001 §7 Connecting 7 †, OQ-048).</summary>
public enum PasswordChangeState
{
    /// <summary>No new password entered yet; OK stays disabled.</summary>
    Empty,

    /// <summary>The confirmation differs from the new password.</summary>
    Mismatch,

    /// <summary>Both boxes match and the password can be submitted.</summary>
    Ready
}

public static class PasswordChange
{
    /// <summary>The engine's limit for a SQL login password (sys.sql_logins, 128 characters).</summary>
    public const int MaxLength = 128;

    /// <summary>A new password is required and must equal its confirmation exactly (ordinal, no trimming).</summary>
    public static PasswordChangeState Evaluate(string? newPassword, string? confirmation)
    {
        if (string.IsNullOrEmpty(newPassword))
            return PasswordChangeState.Empty;
        return string.Equals(newPassword, confirmation ?? "", StringComparison.Ordinal)
            ? PasswordChangeState.Ready
            : PasswordChangeState.Mismatch;
    }
}
