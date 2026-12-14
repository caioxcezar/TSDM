using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Tsdm.Core;

/// <summary>Authentication choice on the Login General page (DLG-007 §4, §5).</summary>
public enum LoginAuthentication
{
    /// <summary>Windows (domain or Kerberos) principal: <c>CREATE LOGIN … FROM WINDOWS</c>.</summary>
    Windows,

    /// <summary>SQL Server authentication with a password.</summary>
    SqlServer,

    /// <summary>An existing login of another type (Microsoft Entra, certificate, asymmetric key) shown read-only.</summary>
    Other
}

/// <summary>One database user mapped to a login (DLG-007 §4 User Mapping, §9).</summary>
public sealed record LoginUserMapping(
    string Database,
    string UserName,
    string? DefaultSchema,
    IReadOnlyList<string> Roles);

/// <summary>Server-wide lists the Login dialog offers (DLG-007 §5, §9).</summary>
public sealed record LoginDialogCatalog(
    IReadOnlyList<string> Databases,
    IReadOnlyList<string> Languages,
    IReadOnlyList<string> ServerRoles,
    IReadOnlyList<string>? InaccessibleDatabases = null);

/// <summary>Database-specific choices and the guest CONNECT indicator for User Mapping.</summary>
public sealed record LoginDatabaseMetadata(
    IReadOnlyList<string> Roles, IReadOnlyList<string> Schemas, bool IsGuestEnabled);

/// <summary>Reports the failed command without exposing password values.</summary>
public sealed class LoginStatementException(string statement, Exception innerException) : Exception(innerException.Message, innerException)
{
    public string Statement { get; } = statement;
}

/// <summary>State of an existing login loaded for Login Properties (DLG-007 §7.1, §9).</summary>
public sealed record LoginSnapshot(
    string Name,
    LoginAuthentication Authentication,
    bool IsPolicyChecked,
    bool IsExpirationChecked,
    bool IsMustChange,
    string DefaultDatabase,
    string? DefaultLanguage,
    IReadOnlyList<string> ServerRoles,
    IReadOnlyList<LoginUserMapping> Mappings,
    bool IsConnectDenied,
    bool IsDisabled,
    bool IsLockedOut)
{
    /// <summary>Server principal identity captured when Login Properties was loaded.</summary>
    public ReadOnlyMemory<byte> Sid { get; init; }
}

/// <summary>Dedicated database session for the Login task dialog (DLG-007 §7, §9).</summary>
public interface ILoginSession : IAsyncDisposable
{
    Task<LoginDialogCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default);

    Task<LoginDatabaseMetadata> LoadDatabaseMetadataAsync(string database, CancellationToken cancellationToken = default);

    /// <summary>Loads an existing login, or returns <see langword="null"/> when it no longer exists.</summary>
    Task<LoginSnapshot?> LoadLoginAsync(string loginName, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoginSecurablePermissions>> LoadSecurablesAsync(string? loginName, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> LoadEffectivePermissionsAsync(string loginName, LoginSecurable securable,
        CancellationToken cancellationToken = default);

    /// <summary>Runs the statements one at a time in order; a failure stops at the failing statement (DLG-007 §7.5).</summary>
    Task ApplyAsync(IReadOnlyList<string> statements, CancellationToken cancellationToken = default);
}

/// <summary>Validation error kinds for the Login General page (DLG-007 §7.2).</summary>
public enum LoginValidationErrorKind
{
    EmptyLoginName,
    LoginNameTooLong,
    PasswordMismatch,
    EmptyOldPassword
}

/// <summary>State, dependency rules, validation and T-SQL generator for the Login dialog (DLG-007 §4, §5, §7, §9).</summary>
public sealed class LoginModel : INotifyPropertyChanged
{
    /// <summary>sysname length limit for login names.</summary>
    public const int MaxLoginNameLength = 128;

    /// <summary>DLG-007 §5: default database for a new login.</summary>
    public const string DefaultDatabaseName = "master";

    /// <summary>DLG-007 §5: value of the Default language drop-down meaning "server default" (no DEFAULT_LANGUAGE clause).</summary>
    public const string DefaultLanguageToken = "<default>";

    /// <summary>DLG-007 §5: fixed mask shown in both password boxes for an existing SQL login.</summary>
    public const string PasswordMask = "***************";

    /// <summary>DLG-007 §7.6 †: stand-in for a password in scripts generated for existing logins.</summary>
    public const string ScriptPasswordPlaceholder = "********";

    /// <summary>DLG-007 §4 Server Roles: role every login belongs to; it cannot be removed.</summary>
    public const string PublicRole = "public";

    /// <summary>Fixed server role from which the built-in <c>sa</c> login cannot be removed.</summary>
    public const string SysAdminRole = "sysadmin";

    public const string DefaultUserSchema = "dbo";

    private const string SaLoginName = "sa";

    private LoginSnapshot? _original;
    private string _loginName = string.Empty;
    private LoginAuthentication _authentication = LoginAuthentication.SqlServer;
    private string _password = string.Empty;
    private string _confirmPassword = string.Empty;
    private bool _passwordChanged;
    private bool _specifyOldPassword;
    private string _oldPassword = string.Empty;
    private bool _enforcePolicy = true;
    private bool _enforceExpiration = true;
    private bool _mustChange = true;
    private string _defaultDatabase = DefaultDatabaseName;
    private string _defaultLanguage = DefaultLanguageToken;
    private IReadOnlyList<string> _databases = [DefaultDatabaseName];
    private IReadOnlyList<string> _languages = [DefaultLanguageToken];
    private IReadOnlyList<string> _availableServerRoles = [];
    private IReadOnlyList<string> _serverRoles = [PublicRole];
    private IReadOnlyList<LoginUserMapping> _mappings = [];
    private HashSet<string> _inaccessibleDatabases = new(StringComparer.Ordinal);
    private bool _isConnectDenied;
    private LoginPermissionEdit[] _securablePermissions = [];
    private LoginSecurableConflict[] _securableConflicts = [];
    private bool _isDisabled;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>True for <c>Login - New</c>; false for Login Properties.</summary>
    public bool IsNew => _original is null;

    public LoginSnapshot? Original => _original;

    public string LoginName
    {
        get => _original?.Name ?? _loginName;
        set
        {
            if (!IsNew)
                return;
            Set(ref _loginName, value ?? string.Empty);
        }
    }

    /// <summary>DLG-007 §5: Login name, authentication radios are editable for new logins only.</summary>
    public bool IsLoginNameEditable => IsNew;

    public bool IsAuthenticationEditable => IsNew;

    public LoginAuthentication Authentication
    {
        get => _authentication;
        set
        {
            if (!IsNew || value == LoginAuthentication.Other || _authentication == value)
                return;
            _authentication = value;
            OnPropertyChanged();
            if (value == LoginAuthentication.Windows)
            {
                // D-LOGINNEW: the three policy boxes are checked and disabled for a Windows login.
                SetPolicyFlags(policy: true, expiration: true, mustChange: true);
            }
            RaiseEnabledStates();
        }
    }

    public bool IsSqlAuthentication => _authentication == LoginAuthentication.SqlServer;

    /// <summary>DLG-007 §10: the Windows principal hint is shown while Windows authentication is selected.</summary>
    public bool ShowWindowsHint => IsNew && _authentication == LoginAuthentication.Windows;

    public string Password
    {
        get => _password;
        set
        {
            if (Set(ref _password, value ?? string.Empty))
                MarkPasswordChanged();
        }
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set
        {
            if (Set(ref _confirmPassword, value ?? string.Empty))
                MarkPasswordChanged();
        }
    }

    /// <summary>DLG-007 §5: for an existing login, editing either password box marks the password as changed.</summary>
    public bool PasswordChanged => IsNew || _passwordChanged;

    public bool IsPasswordEnabled => IsSqlAuthentication;

    /// <summary>DLG-007 §5: Specify old password applies to an existing login whose password changed.</summary>
    public bool IsSpecifyOldPasswordEnabled => !IsNew && IsSqlAuthentication && _passwordChanged;

    public bool SpecifyOldPassword
    {
        get => _specifyOldPassword;
        set
        {
            if (Set(ref _specifyOldPassword, value))
                OnPropertyChanged(nameof(IsOldPasswordEnabled));
        }
    }

    public bool IsOldPasswordEnabled => IsSpecifyOldPasswordEnabled && _specifyOldPassword;

    public string OldPassword
    {
        get => _oldPassword;
        set => Set(ref _oldPassword, value ?? string.Empty);
    }

    public bool EnforcePolicy
    {
        get => _enforcePolicy;
        set
        {
            if (!IsEnforcePolicyEnabled)
                return;
            // DLG-007 §11: unchecking Enforce password policy disables and unchecks both dependents.
            SetPolicyFlags(value, value && _enforceExpiration, value && _enforceExpiration && _mustChange);
            RaiseEnabledStates();
        }
    }

    public bool EnforceExpiration
    {
        get => _enforceExpiration;
        set
        {
            if (!IsEnforceExpirationEnabled)
                return;
            SetPolicyFlags(_enforcePolicy, value, value && _mustChange);
            RaiseEnabledStates();
        }
    }

    public bool MustChange
    {
        get => _mustChange;
        set
        {
            if (!IsMustChangeEnabled)
                return;
            SetPolicyFlags(_enforcePolicy, _enforceExpiration, value);
        }
    }

    /// <summary>DLG-007 §5: Enforce password policy is enabled with SQL authentication.</summary>
    public bool IsEnforcePolicyEnabled => IsSqlAuthentication;

    /// <summary>DLG-007 §5: Enforce password expiration is enabled while the policy is on.</summary>
    public bool IsEnforceExpirationEnabled => IsSqlAuthentication && _enforcePolicy;

    /// <summary>DLG-007 §5: User must change password is enabled while expiration is on. The engine accepts
    /// <c>MUST_CHANGE</c> only together with a new password, so an existing login also needs a password change.</summary>
    public bool IsMustChangeEnabled => IsSqlAuthentication && _enforceExpiration && (IsNew || _passwordChanged);

    public string DefaultDatabase
    {
        get => _defaultDatabase;
        set => Set(ref _defaultDatabase, string.IsNullOrWhiteSpace(value) ? DefaultDatabaseName : value);
    }

    public string DefaultLanguage
    {
        get => _defaultLanguage;
        set => Set(ref _defaultLanguage, string.IsNullOrWhiteSpace(value) ? DefaultLanguageToken : value);
    }

    public IReadOnlyList<string> Databases => _databases;

    /// <summary>Default language choices: <c>&lt;default&gt;</c> followed by <c>sys.syslanguages</c> aliases.</summary>
    public IReadOnlyList<string> Languages => _languages;

    /// <summary>Server roles offered by the Server Roles page, in display order.</summary>
    public IReadOnlyList<string> AvailableServerRoles => _availableServerRoles;

    /// <summary>Server roles the login belongs to (always includes <c>public</c>).</summary>
    public IReadOnlyList<string> ServerRoles
    {
        get => _serverRoles;
        set
        {
            var roles = (value ?? [])
                .Where(role => !string.IsNullOrWhiteSpace(role))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (!roles.Contains(PublicRole, StringComparer.OrdinalIgnoreCase))
                roles.Insert(0, PublicRole);
            _serverRoles = roles;
            OnPropertyChanged();
        }
    }

    /// <summary>True when membership in <paramref name="role"/> can be toggled on the Server Roles page
    /// (DLG-007 §5: <c>public</c> is always checked and disabled; <c>sa</c> cannot leave <c>sysadmin</c>).</summary>
    public bool IsServerRoleEditable(string role)
    {
        if (string.IsNullOrWhiteSpace(role) || IsPublic(role))
            return false;
        if (!IsNew &&
            string.Equals(_loginName, SaLoginName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(role, SysAdminRole, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    /// <summary>Adds or removes <paramref name="role"/> on the Server Roles page when editable (DLG-007 §5).</summary>
    public void SetServerRole(string role, bool isMember)
    {
        if (!IsServerRoleEditable(role))
            return;

        var roles = _serverRoles.ToList();
        var index = roles.FindIndex(existing => string.Equals(existing, role, StringComparison.OrdinalIgnoreCase));
        if (isMember)
        {
            if (index >= 0)
                return;
            roles.Add(role);
        }
        else
        {
            if (index < 0)
                return;
            roles.RemoveAt(index);
        }

        ServerRoles = roles;
    }

    /// <summary>Database users mapped to the login (DLG-007 §4 User Mapping).</summary>
    public IReadOnlyList<LoginUserMapping> Mappings
    {
        get => _mappings;
        set
        {
            _mappings = value ?? [];
            OnPropertyChanged();
        }
    }

    public LoginUserMapping? FindMapping(string database) =>
        FindMapping(_mappings, database);

    public bool CanAccessDatabase(string database) => !_inaccessibleDatabases.Contains(database);

    public bool CanEditMapping(string database) =>
        CanAccessDatabase(database) &&
        !string.Equals(FindMapping(_original?.Mappings ?? [], database)?.UserName, "dbo", StringComparison.Ordinal);

    public void SetMapped(string database, bool mapped)
    {
        if (!CanEditMapping(database) || mapped == (FindMapping(database) is not null))
            return;

        var mapping = mapped
            ? FindMapping(_original?.Mappings ?? [], database) ?? new(database, string.Empty, DefaultUserSchema, [])
            : null;
        Mappings = ReplaceMapping(_mappings, database, mapping);
    }

    public void SetMappingNames(string database, string userName, string? defaultSchema)
    {
        if (CanEditMapping(database) && FindMapping(database) is { } mapping)
        {
            var original = FindMapping(_original?.Mappings ?? [], database);
            var schema = defaultSchema;
            if (string.IsNullOrWhiteSpace(schema))
                schema = original is { DefaultSchema: null } ? null : DefaultUserSchema;
            Mappings = ReplaceMapping(_mappings, database, mapping with { UserName = userName, DefaultSchema = schema });
        }
    }

    public void SetDatabaseRole(string database, string role, bool isMember)
    {
        if (!CanEditMapping(database) || IsDatabasePublic(role) || FindMapping(database) is not { } mapping)
            return;

        var roles = mapping.Roles.Where(existing => !string.Equals(existing, role, StringComparison.Ordinal));
        Mappings = ReplaceMapping(_mappings, database, mapping with { Roles = isMember ? [.. roles, role] : roles.ToArray() });
    }

    public IReadOnlyList<LoginUserMapping> RemovedMappings =>
        (_original?.Mappings ?? []).Where(mapping => CanEditMapping(mapping.Database) && FindMapping(mapping.Database) is null).ToArray();

    private static LoginUserMapping? FindMapping(IReadOnlyList<LoginUserMapping> mappings, string database) =>
        mappings.FirstOrDefault(mapping => string.Equals(mapping.Database, database, StringComparison.Ordinal));

    private static IReadOnlyList<LoginUserMapping> ReplaceMapping(
        IReadOnlyList<LoginUserMapping> mappings, string database, LoginUserMapping? replacement)
    {
        if (FindMapping(mappings, database) is null)
            return replacement is null ? mappings : [.. mappings, replacement];

        return mappings.Select(mapping => string.Equals(mapping.Database, database, StringComparison.Ordinal)
                ? replacement : mapping)
            .OfType<LoginUserMapping>().ToArray();
    }

    /// <summary>Status page: Permission to connect to database engine is Deny.</summary>
    public bool IsConnectDenied
    {
        get => _isConnectDenied;
        set
        {
            if (_isConnectDenied == value)
                return;

            EditConnectPermissions(value);
            Set(ref _isConnectDenied, value);
        }
    }

    public IReadOnlyList<LoginPermissionEdit> SecurablePermissions => _securablePermissions;

    public IReadOnlyList<LoginSecurableConflict> SecurableConflicts => _securableConflicts;

    public void LoadSecurables(IReadOnlyList<LoginSecurablePermissions> catalog)
    {
        var connectChanged = _isConnectDenied != (_original?.IsConnectDenied ?? false);
        _securablePermissions = CreatePermissionEdits(catalog).ToArray();
        _securableConflicts = [];
        if (connectChanged)
            EditConnectPermissions(_isConnectDenied);
        OnPropertyChanged(nameof(SecurableConflicts));
    }

    public void RefreshSecurables(IReadOnlyList<LoginSecurablePermissions> catalog)
    {
        var pending = _securablePermissions.Where(edit => edit.HasChanged).ToList();
        var refreshed = CreatePermissionEdits(catalog).ToArray();
        var merged = new List<LoginPermissionEdit>(refreshed.Length);
        foreach (var edit in refreshed)
        {
            // A permission can have separate rows for different grantors.
            var index = pending.FindIndex(change => change.Securable == edit.Securable &&
                change.Original.Name == edit.Original.Name && change.Original.Grantor == edit.Original.Grantor);
            if (index < 0)
            {
                merged.Add(edit);
                continue;
            }

            edit.Set(pending[index].State);
            merged.Add(edit);
            pending.RemoveAt(index);
        }

        var conflicts = new List<LoginSecurableConflict>();
        var retained = new List<LoginPermissionEdit>();
        foreach (var change in pending)
        {
            var matches = merged.Where(edit => edit.Securable == change.Securable &&
                edit.Original.Name == change.Original.Name).ToArray();
            if (matches.Length == 0)
            {
                // Keep unmatched edits when the connection can no longer read their original rows.
                retained.Add(change);
                continue;
            }

            if (change.State == LoginPermissionState.None)
            {
                // Drop pending revokes whose original grant/deny is already absent from the refreshed catalog.
                continue;
            }

            var competing = pending.Count(other => other.Securable == change.Securable &&
                other.Original.Name == change.Original.Name && other.State != LoginPermissionState.None);
            if (change.Original.Grantor is null &&
                change.State == LoginPermissionState.Deny &&
                matches.Length == 1 &&
                matches[0].Original.State == LoginPermissionState.GrantWithOption &&
                !matches[0].HasChanged &&
                competing == 1)
            {
                matches[0].Set(change.State);
                continue;
            }

            var conflict = new LoginSecurableConflict(change.Securable, change.Original.Name, change.State);
            if (!conflicts.Contains(conflict))
                conflicts.Add(conflict);
        }

        merged.AddRange(retained);
        _securablePermissions = merged.ToArray();
        _securableConflicts = conflicts.ToArray();
        if (_original is { } original && refreshed.Any(edit => edit.IsConnectSql))
        {
            _original = original with
            {
                IsConnectDenied = refreshed.Any(edit => edit.IsConnectSql && edit.Original.State == LoginPermissionState.Deny)
            };
            _isConnectDenied = merged.Any(edit => edit.IsConnectSql && edit.State == LoginPermissionState.Deny);
        }
        OnPropertyChanged(nameof(SecurablePermissions));
        OnPropertyChanged(nameof(SecurableConflicts));
    }

    private static IEnumerable<LoginPermissionEdit> CreatePermissionEdits(IReadOnlyList<LoginSecurablePermissions> catalog) =>
        catalog.SelectMany(entry => entry.Permissions, (entry, permission) => new LoginPermissionEdit(entry.Object, permission));

    public void SetSecurablePermission(LoginPermissionEdit permission, LoginPermissionState state)
    {
        if (!_securablePermissions.Contains(permission))
            throw new ArgumentException(null, nameof(permission));

        permission.Set(state);
        ClearSecurableConflict(permission.Securable, permission.Original.Name);
        if (permission.IsConnectSql)
            _isConnectDenied = _securablePermissions.Any(edit => edit.IsConnectSql && edit.State == LoginPermissionState.Deny);
        OnPropertyChanged(nameof(SecurablePermissions));
    }

    private void ClearSecurableConflict(LoginSecurable securable, string permissionName)
    {
        if (_securableConflicts.Length == 0)
            return;

        var remaining = _securableConflicts.Where(conflict =>
            conflict.Securable != securable || conflict.PermissionName != permissionName).ToArray();
        if (remaining.Length == _securableConflicts.Length)
            return;

        _securableConflicts = remaining;
        OnPropertyChanged(nameof(SecurableConflicts));
    }

    private void EditConnectPermissions(bool deny)
    {
        var connect = _securablePermissions.Where(edit => edit.IsConnectSql).ToArray();
        if (connect.Length == 0)
            return;
        ClearSecurableConflict(connect[0].Securable, connect[0].Original.Name);
        if (deny)
        {
            var originalDenials = connect.Where(edit => edit.Original.State == LoginPermissionState.Deny).ToArray();
            if (originalDenials.Length > 0)
            {
                foreach (var originalDeny in originalDenials)
                    originalDeny.Set(LoginPermissionState.Deny);
                return;
            }

            var edit = connect.FirstOrDefault(edit => edit.Original.State == LoginPermissionState.GrantWithOption)
                ?? connect[0];
            edit.Set(LoginPermissionState.Deny);
            return;
        }

        var denials = connect.Where(edit => edit.State == LoginPermissionState.Deny).ToArray();
        for (var index = 0; index < denials.Length; index++)
        {
            var edit = denials[index];
            var state = edit.Original.State == LoginPermissionState.None && _original?.IsConnectDenied != true
                ? LoginPermissionState.None
                : index == 0 ? LoginPermissionState.Grant : LoginPermissionState.None;
            edit.Set(state);
        }
    }

    /// <summary>Status page: Login is Disabled.</summary>
    public bool IsDisabled
    {
        get => _isDisabled;
        set => Set(ref _isDisabled, value);
    }

    public bool IsLockedOut => _original?.IsLockedOut == true;

    /// <summary>Applies the server catalogs for the drop-downs (DLG-007 §5).</summary>
    public void ApplyCatalog(LoginDialogCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var databases = catalog.Databases.Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
        if (!databases.Contains(DefaultDatabaseName, StringComparer.OrdinalIgnoreCase))
            databases.Insert(0, DefaultDatabaseName);
        if (!databases.Contains(_defaultDatabase, StringComparer.OrdinalIgnoreCase))
            databases.Add(_defaultDatabase);
        _databases = databases;
        _inaccessibleDatabases = new HashSet<string>(catalog.InaccessibleDatabases ?? [], StringComparer.Ordinal);

        var languages = new List<string> { DefaultLanguageToken };
        languages.AddRange(catalog.Languages.Where(name => !string.IsNullOrWhiteSpace(name)));
        if (!languages.Contains(_defaultLanguage, StringComparer.OrdinalIgnoreCase))
            languages.Add(_defaultLanguage);
        _languages = languages;
        _availableServerRoles = catalog.ServerRoles.ToArray();

        OnPropertyChanged(nameof(Databases));
        OnPropertyChanged(nameof(Languages));
        OnPropertyChanged(nameof(AvailableServerRoles));
    }

    /// <summary>Switches the model to Login Properties for <paramref name="snapshot"/> (DLG-007 §5, §7.4).</summary>
    public void LoadExisting(LoginSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _original = snapshot;
        _securablePermissions = [];
        _securableConflicts = [];
        _loginName = snapshot.Name;
        _authentication = snapshot.Authentication;
        var isSql = snapshot.Authentication == LoginAuthentication.SqlServer;
        _password = isSql ? PasswordMask : string.Empty;
        _confirmPassword = _password;
        _passwordChanged = false;
        _specifyOldPassword = false;
        _oldPassword = string.Empty;
        _enforcePolicy = snapshot.IsPolicyChecked;
        _enforceExpiration = snapshot.IsExpirationChecked;
        _mustChange = snapshot.IsMustChange;
        _defaultDatabase = string.IsNullOrWhiteSpace(snapshot.DefaultDatabase) ? DefaultDatabaseName : snapshot.DefaultDatabase;
        _defaultLanguage = string.IsNullOrWhiteSpace(snapshot.DefaultLanguage) ? DefaultLanguageToken : snapshot.DefaultLanguage;
        ServerRoles = snapshot.ServerRoles;
        _mappings = snapshot.Mappings;
        _isConnectDenied = snapshot.IsConnectDenied;
        _isDisabled = snapshot.IsDisabled;

        if (!_databases.Contains(_defaultDatabase, StringComparer.OrdinalIgnoreCase))
            _databases = [.. _databases, _defaultDatabase];
        if (!_languages.Contains(_defaultLanguage, StringComparer.OrdinalIgnoreCase))
            _languages = [.. _languages, _defaultLanguage];

        OnPropertyChanged(string.Empty);
    }

    /// <summary>True when OK has something to execute.</summary>
    public bool HasChanges => IsNew || _securableConflicts.Length > 0 || BuildStatements(revealPasswords: true).Count > 0;

    /// <summary>DLG-007 §7.2: name required; passwords match; old password required when specified.</summary>
    public LoginValidationErrorKind? Validate()
    {
        if (IsNew)
        {
            var name = _loginName.Trim();
            if (name.Length == 0)
                return LoginValidationErrorKind.EmptyLoginName;
            if (name.Length > MaxLoginNameLength)
                return LoginValidationErrorKind.LoginNameTooLong;
        }

        if (IsSqlAuthentication && PasswordChanged)
        {
            if (!string.Equals(_password, _confirmPassword, StringComparison.Ordinal))
                return LoginValidationErrorKind.PasswordMismatch;
            if (IsOldPasswordEnabled && _oldPassword.Length == 0)
                return LoginValidationErrorKind.EmptyOldPassword;
        }

        return null;
    }

    /// <summary>Statements OK executes, in DLG-007 §7.3 order, with the typed passwords.</summary>
    public IReadOnlyList<string> BuildStatements() => BuildStatements(revealPasswords: true);

    /// <summary>Script text for the Script button (DLG-002 §6). A new login's script carries the typed password,
    /// preceded by <paramref name="passwordWarning"/> as a comment; an existing login's script masks it (DLG-007 §7.6 †).</summary>
    public string BuildScript(string? passwordWarning = null, string? cascadeWarning = null)
    {
        var statements = BuildStatements(revealPasswords: IsNew);
        if (statements.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        if (IsNew && IsSqlAuthentication && !string.IsNullOrWhiteSpace(passwordWarning))
            sb.Append("-- ").AppendLine(passwordWarning.Trim());
        if (_securablePermissions.Any(edit => edit.RequiresCascade) && !string.IsNullOrWhiteSpace(cascadeWarning))
            sb.Append("-- ").AppendLine(cascadeWarning.Trim());
        foreach (var statement in statements)
            sb.AppendLine(statement);
        return sb.ToString();
    }

    /// <summary>Executes changes in order and advances the baseline after each successful statement.</summary>
    public async Task ApplyAsync(ILoginSession session, CancellationToken cancellationToken)
    {
        var changes = BuildChanges(revealPasswords: true);
        var safeChanges = BuildChanges(revealPasswords: false);
        for (var index = 0; index < changes.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var change = changes[index];
            // A database-scoped execution leaves the task session in its original context on both success and failure.
            var sql = change.Database is { } database
                ? $"EXEC {Quote(database)}.sys.sp_executesql {Literal(change.Sql)};"
                : change.Sql;
            try
            {
                await session.ApplyAsync([sql], cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                var safeSql = safeChanges[index].Sql;
                if (change.Database is { } failedDatabase)
                    safeSql = $"USE {Quote(failedDatabase)}; {safeSql}";
                throw new LoginStatementException(safeSql, error);
            }

            change.MarkApplied();
        }
    }

    private sealed record LoginChange(string Sql, Action MarkApplied, string? Database = null);

    private List<string> BuildStatements(bool revealPasswords)
    {
        var statements = new List<string>();
        string? context = null;
        foreach (var change in BuildChanges(revealPasswords))
        {
            if (!string.Equals(context, change.Database, StringComparison.Ordinal))
            {
                context = change.Database;
                statements.Add($"USE {Quote(context ?? DefaultDatabaseName)};");
            }
            statements.Add(change.Sql);
        }
        if (context is not null)
            statements.Add($"USE {Quote(DefaultDatabaseName)};");
        return statements;
    }

    private List<LoginChange> BuildChanges(bool revealPasswords)
    {
        var changes = new List<LoginChange>();
        var original = _original;
        var name = original?.Name ?? _loginName.Trim();
        if (name.Length == 0)
            return changes;

        var login = Quote(name);
        if (original is null)
        {
            changes.Add(new(BuildCreateLogin(login, revealPasswords), () =>
            {
                _original = new LoginSnapshot(name, _authentication, IsSqlAuthentication && _enforcePolicy,
                    IsSqlAuthentication && _enforceExpiration, IsSqlAuthentication && _mustChange,
                    _defaultDatabase, _defaultLanguage, [], [], false, false, false);
                MarkPasswordApplied();
            }));
        }
        else if (BuildAlterOptions(revealPasswords) is { Count: > 0 } options)
        {
            changes.Add(new($"ALTER LOGIN {login} WITH {string.Join(", ", options)};", () =>
            {
                _original = _original! with
                {
                    DefaultDatabase = _defaultDatabase,
                    DefaultLanguage = IsDefaultLanguage(_defaultLanguage) ? _original!.DefaultLanguage : _defaultLanguage,
                    IsPolicyChecked = _enforcePolicy,
                    IsExpirationChecked = _enforceExpiration,
                    IsMustChange = _mustChange,
                    IsLockedOut = _original!.IsLockedOut && (!_passwordChanged || IsOldPasswordEnabled)
                };
                MarkPasswordApplied();
            }));
        }

        var originalRoles = original?.ServerRoles ?? [];
        foreach (var role in _serverRoles.Except(originalRoles, StringComparer.OrdinalIgnoreCase).Where(role => !IsPublic(role)))
        {
            changes.Add(new($"ALTER SERVER ROLE {Quote(role)} ADD MEMBER {login};",
                () => _original = _original! with { ServerRoles = [.. _original!.ServerRoles, role] }));
        }
        foreach (var role in originalRoles.Except(_serverRoles, StringComparer.OrdinalIgnoreCase).Where(role => !IsPublic(role)))
        {
            changes.Add(new($"ALTER SERVER ROLE {Quote(role)} DROP MEMBER {login};",
                () => _original = _original! with { ServerRoles = _original!.ServerRoles.Except([role], StringComparer.OrdinalIgnoreCase).ToArray() }));
        }

        foreach (var mapping in _mappings)
        {
            if (!string.IsNullOrWhiteSpace(mapping.Database) && CanEditMapping(mapping.Database))
                AddMappingChanges(changes, login, name, original?.Sid ?? default,
                    mapping, FindMapping(original?.Mappings ?? [], mapping.Database));
        }
        foreach (var removed in RemovedMappings)
        {
            changes.Add(new(GuardMappingChange($"DROP USER {Quote(removed.UserName)};", name, removed.UserName, original!.Sid),
                () => RecordMapping(removed.Database, null), removed.Database));
        }

        foreach (var edit in _securablePermissions.Where(edit => edit.HasChanged))
        {
            changes.Add(new(GuardSecurableChange(edit.BuildStatement(login), edit.Securable, name, original?.Sid ?? default), () =>
            {
                edit.MarkApplied();
                if (edit.IsConnectSql)
                {
                    var denied = _securablePermissions.Any(permission =>
                        permission.IsConnectSql && permission.Original.State == LoginPermissionState.Deny);
                    _original = _original! with { IsConnectDenied = denied };
                }
            }));
        }

        if (!_securablePermissions.Any(edit => edit.IsConnectSql) &&
            _isConnectDenied != (original?.IsConnectDenied ?? false))
        {
            changes.Add(new(_isConnectDenied ? $"DENY CONNECT SQL TO {login};" : $"GRANT CONNECT SQL TO {login};",
                () => _original = _original! with { IsConnectDenied = _isConnectDenied }));
        }
        if (_isDisabled != (original?.IsDisabled ?? false))
        {
            changes.Add(new(_isDisabled ? $"ALTER LOGIN {login} DISABLE;" : $"ALTER LOGIN {login} ENABLE;",
                () => _original = _original! with { IsDisabled = _isDisabled }));
        }

        return changes;
    }

    private static string GuardSecurableChange(string statement, LoginSecurable securable, string loginName, ReadOnlyMemory<byte> sid)
    {
        var guards = new List<string>(2);
        if (!sid.IsEmpty)
        {
            var conflict = Literal(Localizer.CoreText("LoginSecurablesChanged").Replace("%", "%%", StringComparison.Ordinal));
            guards.Add($"""
                IF NOT EXISTS (SELECT 1 FROM sys.server_principals
                    WHERE name = {Literal(loginName)} AND sid = 0x{Convert.ToHexString(sid.Span)})
                    THROW 50000, {conflict}, 1;
                """);
        }

        if (BuildTargetGuard(securable) is { } targetGuard)
            guards.Add(targetGuard);

        if (guards.Count == 0)
            return statement;

        guards.Add(statement);
        return string.Join(Environment.NewLine, guards);
    }

    private static string? BuildTargetGuard(LoginSecurable securable)
    {
        if (string.IsNullOrWhiteSpace(securable.Identity))
            return null;

        var identity = securable.Identity.Trim();
        var targetName = Literal(securable.Name);
        var conflict = Literal(Localizer.CoreText("LoginSecurableTargetChanged").Replace("%", "%%", StringComparison.Ordinal));
        var predicate = securable.Kind switch
        {
            LoginSecurableKind.Server => null,
            LoginSecurableKind.Login =>
                $"SELECT 1 FROM sys.server_principals WHERE name = {targetName} AND type IN ('S','U','G','E','X','C','K') AND sid = 0x{NormalizeHex(identity)}",
            LoginSecurableKind.ServerRole =>
                $"SELECT 1 FROM sys.server_principals WHERE name = {targetName} AND type = 'R' AND sid = 0x{NormalizeHex(identity)}",
            LoginSecurableKind.Endpoint =>
                $"SELECT 1 FROM sys.endpoints WHERE name = {targetName} AND endpoint_id = {int.Parse(identity, CultureInfo.InvariantCulture)}",
            LoginSecurableKind.AvailabilityGroup =>
                $"SELECT 1 FROM sys.availability_groups WHERE name = {targetName} AND group_id = '{Guid.Parse(identity):D}'",
            _ => throw new ArgumentOutOfRangeException(nameof(securable))
        };
        return predicate is null ? null : $"""
            IF NOT EXISTS ({predicate})
                THROW 50000, {conflict}, 1;
            """;
    }

    private static string NormalizeHex(string value)
    {
        var hex = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
        return Convert.ToHexString(Convert.FromHexString(hex));
    }

    private static string GuardMappingChange(string statement, string loginName, string userName, ReadOnlyMemory<byte> originalSid)
    {
        var snapshotCheck = originalSid.IsEmpty ? string.Empty : $" AND p.sid = 0x{Convert.ToHexString(originalSid.Span)}";
        var conflict = Literal(Localizer.CoreText("LoginMappingChanged").Replace("%", "%%", StringComparison.Ordinal));
        return $"""
            IF NOT EXISTS (
                SELECT 1
                FROM sys.database_principals AS u
                JOIN master.sys.server_principals AS p ON p.sid = u.sid AND p.type = u.type
                WHERE u.name = {Literal(userName)} AND u.authentication_type <> 2
                  AND p.name = {Literal(loginName)}{snapshotCheck}
            )
                THROW 50000, {conflict}, 1;
            {statement}
            """;
    }

    private void AddMappingChanges(List<LoginChange> changes, string login, string loginName,
        ReadOnlyMemory<byte> originalSid, LoginUserMapping mapping, LoginUserMapping? original)
    {
        var database = mapping.Database;
        var userName = string.IsNullOrWhiteSpace(mapping.UserName) ? loginName : mapping.UserName;
        var user = Quote(userName);
        var schema = mapping.DefaultSchema;

        if (original is null)
        {
            schema = string.IsNullOrWhiteSpace(schema) ? DefaultUserSchema : schema;
            var created = mapping with { UserName = userName, DefaultSchema = schema, Roles = [] };
            changes.Add(new($"CREATE USER {user} FOR LOGIN {login} WITH DEFAULT_SCHEMA = {Quote(schema)};",
                () => RecordMapping(database, created), database));
        }
        else
        {
            var options = new List<string>();
            if (!string.Equals(userName, original.UserName, StringComparison.Ordinal))
                options.Add($"NAME = {user}");
            if (!string.Equals(schema, original.DefaultSchema, StringComparison.Ordinal))
            {
                schema = string.IsNullOrWhiteSpace(schema) ? DefaultUserSchema : schema;
                options.Add($"DEFAULT_SCHEMA = {Quote(schema)}");
            }

            if (options.Count > 0)
            {
                var updated = original with { UserName = userName, DefaultSchema = schema };
                var statement = $"ALTER USER {Quote(original.UserName)} WITH {string.Join(", ", options)};";
                changes.Add(new(GuardMappingChange(statement, loginName, original.UserName, originalSid),
                    () => RecordMapping(database, updated), database));
            }
        }

        var originalRoles = original?.Roles ?? [];
        // Use the resulting name after CREATE USER or a rename, and verify it before each role change.
        foreach (var role in mapping.Roles.Except(originalRoles, StringComparer.Ordinal).Where(role => !IsDatabasePublic(role)))
        {
            changes.Add(new(BuildRoleChange($"ALTER ROLE {Quote(role)} ADD MEMBER {user};"), () =>
            {
                var applied = FindMapping(_original!.Mappings, database)!;
                RecordMapping(database, applied with { Roles = [.. applied.Roles, role] });
            }, database));
        }
        foreach (var role in originalRoles.Except(mapping.Roles, StringComparer.Ordinal).Where(role => !IsDatabasePublic(role)))
        {
            changes.Add(new(BuildRoleChange($"ALTER ROLE {Quote(role)} DROP MEMBER {user};"), () =>
            {
                var applied = FindMapping(_original!.Mappings, database)!;
                RecordMapping(database, applied with { Roles = applied.Roles.Except([role], StringComparer.Ordinal).ToArray() });
            }, database));
        }

        string BuildRoleChange(string statement) =>
            GuardMappingChange(statement, loginName, userName, originalSid);
    }

    private void RecordMapping(string database, LoginUserMapping? mapping)
    {
        _original = _original! with { Mappings = ReplaceMapping(_original!.Mappings, database, mapping) };
    }

    private void MarkPasswordApplied()
    {
        _passwordChanged = false;
        _specifyOldPassword = false;
        _oldPassword = string.Empty;
        _password = IsSqlAuthentication ? PasswordMask : string.Empty;
        _confirmPassword = _password;
    }

    private string BuildCreateLogin(string login, bool revealPasswords)
    {
        var options = new List<string>();
        if (IsSqlAuthentication)
        {
            var password = "PASSWORD = " + Literal(revealPasswords ? _password : ScriptPasswordPlaceholder);
            if (_mustChange)
                password += " MUST_CHANGE";
            options.Add(password);
        }

        options.Add($"DEFAULT_DATABASE = {Quote(_defaultDatabase)}");
        if (!IsDefaultLanguage(_defaultLanguage))
            options.Add($"DEFAULT_LANGUAGE = {Quote(_defaultLanguage)}");

        if (IsSqlAuthentication)
        {
            options.Add($"CHECK_EXPIRATION = {OnOff(_enforceExpiration)}");
            options.Add($"CHECK_POLICY = {OnOff(_enforcePolicy)}");
            return $"CREATE LOGIN {login} WITH {string.Join(", ", options)};";
        }

        return $"CREATE LOGIN {login} FROM WINDOWS WITH {string.Join(", ", options)};";
    }

    /// <summary>DLG-007 §7.4: only the General options that differ from the loaded login.</summary>
    private List<string> BuildAlterOptions(bool revealPasswords)
    {
        var original = _original!;
        var options = new List<string>();

        if (IsSqlAuthentication && _passwordChanged)
        {
            var password = "PASSWORD = " + Literal(revealPasswords ? _password : ScriptPasswordPlaceholder);
            // ALTER LOGIN grammar: OLD_PASSWORD excludes the MUST_CHANGE / UNLOCK options.
            if (IsOldPasswordEnabled)
            {
                password += " OLD_PASSWORD = " + Literal(revealPasswords ? _oldPassword : ScriptPasswordPlaceholder);
            }
            else
            {
                if (_mustChange && _enforceExpiration)
                    password += " MUST_CHANGE";
                if (original.IsLockedOut)
                    password += " UNLOCK";
            }
            options.Add(password);
        }

        if (!string.Equals(_defaultDatabase, original.DefaultDatabase, StringComparison.OrdinalIgnoreCase))
            options.Add($"DEFAULT_DATABASE = {Quote(_defaultDatabase)}");

        var originalLanguage = string.IsNullOrWhiteSpace(original.DefaultLanguage) ? DefaultLanguageToken : original.DefaultLanguage;
        if (!string.Equals(_defaultLanguage, originalLanguage, StringComparison.OrdinalIgnoreCase) &&
            !IsDefaultLanguage(_defaultLanguage))
            options.Add($"DEFAULT_LANGUAGE = {Quote(_defaultLanguage)}");

        if (IsSqlAuthentication)
        {
            // CHECK_POLICY precedes CHECK_EXPIRATION when turning the policy on, and follows it when turning off,
            // matching the engine's dependency of expiration on policy.
            var policyChanged = _enforcePolicy != original.IsPolicyChecked;
            var expirationChanged = _enforceExpiration != original.IsExpirationChecked;
            if (policyChanged && _enforcePolicy)
                options.Add("CHECK_POLICY = ON");
            if (expirationChanged)
                options.Add($"CHECK_EXPIRATION = {OnOff(_enforceExpiration)}");
            if (policyChanged && !_enforcePolicy)
                options.Add("CHECK_POLICY = OFF");
        }

        return options;
    }

    private void MarkPasswordChanged()
    {
        if (IsNew || _passwordChanged)
            return;
        _passwordChanged = true;
        OnPropertyChanged(nameof(PasswordChanged));
        RaiseEnabledStates();
    }

    private void SetPolicyFlags(bool policy, bool expiration, bool mustChange)
    {
        if (_enforcePolicy != policy)
        {
            _enforcePolicy = policy;
            OnPropertyChanged(nameof(EnforcePolicy));
        }
        if (_enforceExpiration != expiration)
        {
            _enforceExpiration = expiration;
            OnPropertyChanged(nameof(EnforceExpiration));
        }
        if (_mustChange != mustChange)
        {
            _mustChange = mustChange;
            OnPropertyChanged(nameof(MustChange));
        }
    }

    private void RaiseEnabledStates()
    {
        OnPropertyChanged(nameof(IsSqlAuthentication));
        OnPropertyChanged(nameof(ShowWindowsHint));
        OnPropertyChanged(nameof(IsPasswordEnabled));
        OnPropertyChanged(nameof(IsSpecifyOldPasswordEnabled));
        OnPropertyChanged(nameof(IsOldPasswordEnabled));
        OnPropertyChanged(nameof(IsEnforcePolicyEnabled));
        OnPropertyChanged(nameof(IsEnforceExpirationEnabled));
        OnPropertyChanged(nameof(IsMustChangeEnabled));
    }

    private static bool IsPublic(string role) => string.Equals(role, PublicRole, StringComparison.OrdinalIgnoreCase);

    private static bool IsDatabasePublic(string role) => string.Equals(role, PublicRole, StringComparison.Ordinal);

    private static bool IsDefaultLanguage(string language) =>
        string.IsNullOrWhiteSpace(language) || string.Equals(language, DefaultLanguageToken, StringComparison.Ordinal);

    private static string OnOff(bool value) => value ? "ON" : "OFF";

    private static string Quote(string identifier) => DeleteObjectSql.QuoteIdentifier(identifier);

    private static string Literal(string value) => DeleteObjectSql.QuoteUnicodeLiteral(value);

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
