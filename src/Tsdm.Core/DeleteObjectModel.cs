using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace Tsdm.Core;

/// <summary>Object categories supported by the Delete Object dialog (DLG-011 §9).</summary>
public enum DeleteObjectKind
{
    Database,
    Table,
    View,
    StoredProcedure,
    Function,
    Synonym,
    Sequence,
    UserDefinedType,
    DmlTrigger,
    DatabaseTrigger,
    Index,
    KeyOrConstraint,
    Column,
    Statistics,
    User,
    DatabaseRole,
    ApplicationRole,
    Schema,
    Login,
    ServerRole,
    XEventSession
}

/// <summary>Per-row execution status in the Delete Object grid (DLG-011 §5).</summary>
public enum DeleteObjectRowStatus
{
    Pending,
    InProgress,
    Success,
    Error
}

/// <summary>Direction selector for the Object Dependencies dialog (OE-004 §6.12).</summary>
public enum ObjectDependencyDirection
{
    /// <summary>Objects that depend on the target object (dependents).</summary>
    Dependents,

    /// <summary>Objects on which the target object depends (dependencies).</summary>
    Dependencies
}

/// <summary>One node in the Object Dependencies tree (OE-004 §6.12).</summary>
public sealed record ObjectDependencyItem(
    string? SchemaName,
    string Name,
    string TypeDescription,
    string DependencyType,
    ObjectExplorerNodeKind NodeKind,
    bool IsUnresolved = false,
    IReadOnlyList<ObjectDependencyItem>? Children = null)
{
    public IReadOnlyList<ObjectDependencyItem> ChildItems => Children ?? [];

    public string DisplayName => string.IsNullOrWhiteSpace(SchemaName) ? Name : $"{SchemaName}.{Name}";

    public string FormattedName => string.IsNullOrWhiteSpace(SchemaName)
        ? DeleteObjectSql.QuoteIdentifier(Name)
        : $"{DeleteObjectSql.QuoteIdentifier(SchemaName)}.{DeleteObjectSql.QuoteIdentifier(Name)}";
}

/// <summary>One object queued for deletion in the Delete Object dialog (DLG-011 §5, §9).</summary>
public sealed record DeleteObjectTarget(
    string Name,
    DeleteObjectKind Kind,
    string ObjectTypeLabelKey,
    string DefaultObjectTypeLabel,
    string Owner = "",
    string? DatabaseName = null,
    string? SchemaName = null,
    string? ParentTableSchema = null,
    string? ParentTableName = null,
    ObjectExplorerNode? SourceNode = null)
{
    public bool IsDatabase => Kind == DeleteObjectKind.Database;

    /// <summary>Whether the object type supports Object Dependencies (DLG-011 §5, OE-004 §6).</summary>
    public bool SupportsDependencies => Kind is
        DeleteObjectKind.Table
        or DeleteObjectKind.View
        or DeleteObjectKind.StoredProcedure
        or DeleteObjectKind.Function
        or DeleteObjectKind.DmlTrigger
        or DeleteObjectKind.UserDefinedType
        or DeleteObjectKind.Sequence;

    public string DisplayQualifiedName => string.IsNullOrWhiteSpace(SchemaName)
        ? Name
        : $"{SchemaName}.{Name}";

    public string QualifiedIdentifier => string.IsNullOrWhiteSpace(SchemaName)
        ? DeleteObjectSql.QuoteIdentifier(Name)
        : $"{DeleteObjectSql.QuoteIdentifier(SchemaName)}.{DeleteObjectSql.QuoteIdentifier(Name)}";
}

/// <summary>Database-specific options shown in Delete Object when dropping a database (DLG-011 §5, §9).</summary>
public sealed class DeleteObjectOptions : INotifyPropertyChanged
{
    /// <summary>Default for "Delete backup and restore history information for databases" (DLG-011 §5 †).</summary>
    public const bool DefaultDeleteBackupHistory = true;

    /// <summary>Default for "Close existing connections" (DLG-011 §5).</summary>
    public const bool DefaultCloseExistingConnections = false;

    private bool _deleteBackupHistory = DefaultDeleteBackupHistory;
    private bool _closeExistingConnections = DefaultCloseExistingConnections;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool DeleteBackupHistory
    {
        get => _deleteBackupHistory;
        set
        {
            if (_deleteBackupHistory == value)
                return;
            _deleteBackupHistory = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DeleteBackupHistory)));
        }
    }

    public bool CloseExistingConnections
    {
        get => _closeExistingConnections;
        set
        {
            if (_closeExistingConnections == value)
                return;
            _closeExistingConnections = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CloseExistingConnections)));
        }
    }
}

/// <summary>One row in the Delete Object grid with live execution status and error details (DLG-011 §5, §7).</summary>
public sealed class DeleteObjectRow(DeleteObjectTarget target) : INotifyPropertyChanged
{
    private DeleteObjectRowStatus _status = DeleteObjectRowStatus.Pending;
    private string _message = string.Empty;
    private IReadOnlyList<OperationError>? _errorDetails;

    public event PropertyChangedEventHandler? PropertyChanged;

    public DeleteObjectTarget Target { get; } = target ?? throw new ArgumentNullException(nameof(target));

    public DeleteObjectRowStatus Status
    {
        get => _status;
        set
        {
            if (_status == value)
                return;
            _status = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasError));
            OnPropertyChanged(nameof(IsSucceeded));
        }
    }

    public string Message
    {
        get => _message;
        set
        {
            var normalized = value ?? string.Empty;
            if (string.Equals(_message, normalized, StringComparison.Ordinal))
                return;
            _message = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasError));
        }
    }

    public IReadOnlyList<OperationError>? ErrorDetails
    {
        get => _errorDetails;
        set
        {
            if (ReferenceEquals(_errorDetails, value))
                return;
            _errorDetails = value;
            OnPropertyChanged();
        }
    }

    public bool HasError => _status == DeleteObjectRowStatus.Error && !string.IsNullOrEmpty(_message);

    public bool IsSucceeded => _status == DeleteObjectRowStatus.Success;

    public void MarkInProgress()
    {
        Status = DeleteObjectRowStatus.InProgress;
        Message = string.Empty;
        ErrorDetails = null;
    }

    public void MarkSuccess()
    {
        Status = DeleteObjectRowStatus.Success;
        Message = string.Empty;
        ErrorDetails = null;
    }

    public void MarkError(string message, IReadOnlyList<OperationError>? details = null)
    {
        Status = DeleteObjectRowStatus.Error;
        Message = message;
        ErrorDetails = details;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Dedicated database session for Delete Object execution and dependency queries (DLG-011 §7, §9; OE-004 §9).</summary>
public interface IDeleteObjectSession : IAsyncDisposable
{
    /// <summary>Executes the autocommitted DROP batch(es) for one target object.</summary>
    Task DropObjectAsync(DeleteObjectTarget target, DeleteObjectOptions options, CancellationToken cancellationToken = default);

    /// <summary>Loads the recursive dependency tree for <paramref name="target"/> in the requested direction.</summary>
    Task<ObjectDependencyItem> LoadDependenciesAsync(
        DeleteObjectTarget target,
        ObjectDependencyDirection direction,
        CancellationToken cancellationToken = default);
}

/// <summary>Pure T-SQL builder for Delete Object statements (DLG-011 §9).</summary>
public static class DeleteObjectSql
{
    public static string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    public static string QuoteUnicodeLiteral(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";
    }

    /// <summary>Builds the ordered T-SQL statements to drop <paramref name="target"/> (DLG-011 §9).</summary>
    public static IReadOnlyList<string> BuildDropStatements(DeleteObjectTarget target, DeleteObjectOptions options)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);

        switch (target.Kind)
        {
            case DeleteObjectKind.Database:
                {
                    var statements = new List<string>(3);
                    if (options.DeleteBackupHistory)
                        statements.Add($"EXEC msdb.dbo.sp_delete_database_backuphistory @database_name = {QuoteUnicodeLiteral(target.Name)};");
                    if (options.CloseExistingConnections)
                        statements.Add($"ALTER DATABASE {QuoteIdentifier(target.Name)} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;");
                    statements.Add($"DROP DATABASE {QuoteIdentifier(target.Name)};");
                    return statements;
                }

            case DeleteObjectKind.Table:
                return [$"DROP TABLE {FormatSchemaObject(target)};"];

            case DeleteObjectKind.View:
                return [$"DROP VIEW {FormatSchemaObject(target)};"];

            case DeleteObjectKind.StoredProcedure:
                return [$"DROP PROCEDURE {FormatSchemaObject(target)};"];

            case DeleteObjectKind.Function:
                return [$"DROP FUNCTION {FormatSchemaObject(target)};"];

            case DeleteObjectKind.Synonym:
                return [$"DROP SYNONYM {FormatSchemaObject(target)};"];

            case DeleteObjectKind.Sequence:
                return [$"DROP SEQUENCE {FormatSchemaObject(target)};"];

            case DeleteObjectKind.UserDefinedType:
                return [$"DROP TYPE {FormatSchemaObject(target)};"];

            case DeleteObjectKind.DmlTrigger:
                return [$"DROP TRIGGER {FormatSchemaObject(target)};"];

            case DeleteObjectKind.DatabaseTrigger:
                return [$"DROP TRIGGER {QuoteIdentifier(target.Name)} ON DATABASE;"];

            case DeleteObjectKind.Index:
                return [$"DROP INDEX {QuoteIdentifier(target.Name)} ON {FormatParentTable(target)};"];

            case DeleteObjectKind.KeyOrConstraint:
                return [$"ALTER TABLE {FormatParentTable(target)} DROP CONSTRAINT {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.Column:
                return [$"ALTER TABLE {FormatParentTable(target)} DROP COLUMN {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.Statistics:
                return [$"DROP STATISTICS {FormatParentTable(target)}.{QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.User:
                return [$"DROP USER {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.DatabaseRole:
                return [$"DROP ROLE {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.ApplicationRole:
                return [$"DROP APPLICATION ROLE {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.Schema:
                return [$"DROP SCHEMA {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.Login:
                return [$"DROP LOGIN {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.ServerRole:
                return [$"DROP SERVER ROLE {QuoteIdentifier(target.Name)};"];

            case DeleteObjectKind.XEventSession:
                return [$"DROP EVENT SESSION {QuoteIdentifier(target.Name)} ON SERVER;"];

            default:
                throw new ArgumentOutOfRangeException(nameof(target), target.Kind, "Unsupported object kind.");
        }
    }

    /// <summary>Returns the database context in which <paramref name="target"/> should be dropped,
    /// or null when server-scoped.</summary>
    public static string? ResolveExecutionDatabase(DeleteObjectTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Kind switch
        {
            DeleteObjectKind.Database => "master",
            DeleteObjectKind.Login or DeleteObjectKind.ServerRole or DeleteObjectKind.XEventSession => null,
            _ => string.IsNullOrWhiteSpace(target.DatabaseName) ? null : target.DatabaseName
        };
    }

    /// <summary>Builds a complete T-SQL script (with USE / GO batch separators) for the supplied targets.</summary>
    public static string BuildScript(IEnumerable<DeleteObjectTarget> targets, DeleteObjectOptions options)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(options);

        var sb = new StringBuilder();
        string? currentDatabase = null;

        foreach (var target in targets)
        {
            var executionDatabase = ResolveExecutionDatabase(target);
            if (!string.IsNullOrWhiteSpace(executionDatabase) &&
                !string.Equals(currentDatabase, executionDatabase, StringComparison.OrdinalIgnoreCase))
            {
                if (sb.Length > 0)
                    sb.AppendLine();
                sb.Append("USE ").Append(QuoteIdentifier(executionDatabase)).AppendLine();
                sb.AppendLine("GO");
                currentDatabase = executionDatabase;
            }

            foreach (var statement in BuildDropStatements(target, options))
            {
                sb.AppendLine(statement);
                sb.AppendLine("GO");
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static string FormatSchemaObject(DeleteObjectTarget target) =>
        string.IsNullOrWhiteSpace(target.SchemaName)
            ? QuoteIdentifier(target.Name)
            : $"{QuoteIdentifier(target.SchemaName)}.{QuoteIdentifier(target.Name)}";

    private static string FormatParentTable(DeleteObjectTarget target)
    {
        if (string.IsNullOrWhiteSpace(target.ParentTableName))
            throw new InvalidOperationException($"Parent table name is required to drop {target.Kind} '{target.Name}'.");

        return string.IsNullOrWhiteSpace(target.ParentTableSchema)
            ? QuoteIdentifier(target.ParentTableName)
            : $"{QuoteIdentifier(target.ParentTableSchema)}.{QuoteIdentifier(target.ParentTableName)}";
    }
}

/// <summary>UI-independent state and execution coordinator for the Delete Object dialog (DLG-011).</summary>
public sealed class DeleteObjectModel : INotifyPropertyChanged
{
    private DeleteObjectRow? _selectedRow;

    public DeleteObjectModel(IEnumerable<DeleteObjectTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        foreach (var target in targets)
            Rows.Add(new DeleteObjectRow(target));

        if (Rows.Count == 0)
            throw new ArgumentException("At least one object to delete is required.", nameof(targets));

        _selectedRow = Rows[0];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<DeleteObjectRow> Rows { get; } = [];

    public DeleteObjectOptions Options { get; } = new();

    /// <summary>True when at least one queued object is a database (DLG-011 §5).</summary>
    public bool HasDatabaseTargets => Rows.Any(row => row.Target.IsDatabase);

    /// <summary>True when at least one row has not yet succeeded (DLG-011 §5, §7.4).</summary>
    public bool HasPendingObjects => Rows.Any(row => !row.IsSucceeded);

    /// <summary>True when every row has succeeded (DLG-011 §7.4).</summary>
    public bool AllSucceeded => Rows.All(row => row.IsSucceeded);

    /// <summary>True when any row succeeded (used to decide whether to refresh parent folders).</summary>
    public bool AnySucceeded => Rows.Any(row => row.IsSucceeded);

    /// <summary>True when any row supports Object Dependencies (DLG-011 §5: button absent for unsupported types).</summary>
    public bool ShowDependenciesButtonVisible =>
        SelectedRow?.Target.SupportsDependencies ?? Rows.Any(row => row.Target.SupportsDependencies);

    /// <summary>True when one row is selected and its type supports Object Dependencies (DLG-011 §5).</summary>
    public bool CanShowDependencies => SelectedRow?.Target.SupportsDependencies == true;

    public DeleteObjectRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (ReferenceEquals(_selectedRow, value))
                return;
            _selectedRow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowDependenciesButtonVisible));
            OnPropertyChanged(nameof(CanShowDependencies));
        }
    }

    /// <summary>Returns all rows not yet succeeded, in top-to-bottom order (DLG-011 §7.3, §7.4).</summary>
    public IReadOnlyList<DeleteObjectRow> GetPendingRows() =>
        Rows.Where(row => !row.IsSucceeded).ToArray();

    /// <summary>Builds the T-SQL DROP script for all pending rows without executing (DLG-011 §6, #9).</summary>
    public string? BuildScript()
    {
        var pending = GetPendingRows();
        if (pending.Count == 0)
            return null;

        return DeleteObjectSql.BuildScript(pending.Select(row => row.Target), Options);
    }

    /// <summary>Executes pending rows top to bottom, one autocommitted operation per row, capturing
    /// per-row status and server errors without aborting subsequent rows (DLG-011 §7.3, §7.4, #5).</summary>
    public async Task<bool> ExecutePendingAsync(
        IDeleteObjectSession session,
        Func<Exception, IReadOnlyList<OperationError>> captureErrors,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(captureErrors);

        var pending = GetPendingRows();
        if (pending.Count == 0)
            return true;

        for (var i = 0; i < pending.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pending[i];
            row.MarkInProgress();
            progress?.Report((int)(i * 100.0 / pending.Count));

            try
            {
                await session.DropObjectAsync(row.Target, Options, cancellationToken);
                row.MarkSuccess();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                row.Status = DeleteObjectRowStatus.Pending;
                NotifyExecutionStateChanged();
                throw;
            }
            catch (Exception ex)
            {
                var errors = captureErrors(ex);
                var message = errors.Count > 0 ? errors[^1].Message : ex.Message;
                row.MarkError(message, errors);
            }

            NotifyExecutionStateChanged();
        }

        progress?.Report(100);
        return AllSucceeded;
    }

    /// <summary>Returns distinct Object Explorer parent folder nodes that should be refreshed for succeeded rows.</summary>
    public IReadOnlyList<ObjectExplorerNode> GetParentFoldersToRefresh()
    {
        var folders = new List<ObjectExplorerNode>();
        var seen = new HashSet<ObjectExplorerNode>();
        foreach (var row in Rows)
        {
            if (!row.IsSucceeded || row.Target.SourceNode?.Parent is not { } parent)
                continue;
            if (seen.Add(parent))
                folders.Add(parent);
        }
        return folders;
    }

    /// <summary>Returns true when <paramref name="node"/> is a user-deletable Object Explorer node (DLG-011 §7.7).</summary>
    public static bool CanDelete(ObjectExplorerNode? node) => TryFromNode(node) is not null;

    /// <summary>Maps an Object Explorer node to a <see cref="DeleteObjectTarget"/>, or null when the node
    /// cannot be deleted (folders, server roots, system objects, fixed roles, etc.).</summary>
    public static DeleteObjectTarget? TryFromNode(ObjectExplorerNode? node)
    {
        if (node is null)
            return null;

        if (node.FolderKind == ObjectExplorerFolderKind.Database)
        {
            if (ObjectExplorerContextMenuBuilder.IsSystemDatabase(node))
                return null;

            var dbName = FirstNonEmpty(node.DatabaseName, node.ObjectName, node.BaseText);
            if (string.IsNullOrWhiteSpace(dbName))
                return null;

            return new DeleteObjectTarget(
                Name: dbName,
                Kind: DeleteObjectKind.Database,
                ObjectTypeLabelKey: "DeleteObjectTypeDatabase",
                DefaultObjectTypeLabel: "Database",
                Owner: string.Empty,
                DatabaseName: dbName,
                SourceNode: node);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.Table)
        {
            if (node.Kind == ObjectExplorerNodeKind.SystemTable ||
                node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemTables)
                return null;

            var name = FirstNonEmpty(node.ObjectName, node.BaseText);
            if (string.IsNullOrWhiteSpace(name))
                return null;

            var schema = node.SchemaName ?? "dbo";
            return new DeleteObjectTarget(
                Name: name,
                Kind: DeleteObjectKind.Table,
                ObjectTypeLabelKey: "DeleteObjectTypeTable",
                DefaultObjectTypeLabel: "Table",
                Owner: schema,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: schema,
                SourceNode: node);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.View)
        {
            if (node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemViews)
                return null;

            var name = FirstNonEmpty(node.ObjectName, node.BaseText);
            if (string.IsNullOrWhiteSpace(name))
                return null;

            var schema = node.SchemaName ?? "dbo";
            return new DeleteObjectTarget(
                Name: name,
                Kind: DeleteObjectKind.View,
                ObjectTypeLabelKey: "DeleteObjectTypeView",
                DefaultObjectTypeLabel: "View",
                Owner: schema,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: schema,
                SourceNode: node);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.StoredProcedure)
        {
            if (ObjectExplorerContextMenuBuilder.IsSystemStoredProcedure(node))
                return null;

            var name = FirstNonEmpty(node.ObjectName, node.BaseText);
            if (string.IsNullOrWhiteSpace(name))
                return null;

            var schema = node.SchemaName ?? "dbo";
            return new DeleteObjectTarget(
                Name: name,
                Kind: DeleteObjectKind.StoredProcedure,
                ObjectTypeLabelKey: "DeleteObjectTypeStoredProcedure",
                DefaultObjectTypeLabel: "Stored Procedure",
                Owner: schema,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: schema,
                SourceNode: node);
        }

        if (node.FolderKind is ObjectExplorerFolderKind.TableValuedFunction
            or ObjectExplorerFolderKind.ScalarValuedFunction
            or ObjectExplorerFolderKind.AggregateFunction)
        {
            if (node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemFunctions)
                return null;

            var name = FirstNonEmpty(node.ObjectName, node.BaseText);
            if (string.IsNullOrWhiteSpace(name))
                return null;

            var schema = node.SchemaName ?? "dbo";
            return new DeleteObjectTarget(
                Name: name,
                Kind: DeleteObjectKind.Function,
                ObjectTypeLabelKey: "DeleteObjectTypeFunction",
                DefaultObjectTypeLabel: "Function",
                Owner: schema,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: schema,
                SourceNode: node);
        }

        // Reject all other container/folder nodes and the static system lists (OE-002 §7.6).
        if (node.FolderKind != ObjectExplorerFolderKind.None || ObjectExplorerSystemCatalog.IsStaticSystemNode(node))
            return null;

        var objectName = FirstNonEmpty(node.ObjectName, node.BaseText);
        if (string.IsNullOrWhiteSpace(objectName))
            return null;

        var db = ResolveDatabaseName(node);

        switch (node.Kind)
        {
            case ObjectExplorerNodeKind.Synonym:
                return SchemaScoped(DeleteObjectKind.Synonym, "DeleteObjectTypeSynonym", "Synonym");

            case ObjectExplorerNodeKind.Sequence:
                return SchemaScoped(DeleteObjectKind.Sequence, "DeleteObjectTypeSequence", "Sequence");

            case ObjectExplorerNodeKind.DataType or ObjectExplorerNodeKind.TableType:
                return SchemaScoped(DeleteObjectKind.UserDefinedType, "DeleteObjectTypeType", "User-Defined Type");

            case ObjectExplorerNodeKind.Trigger or ObjectExplorerNodeKind.DisabledTrigger:
                if (node.Parent?.FolderKind == ObjectExplorerFolderKind.ServerTriggers)
                    return null;

                if (node.Parent?.FolderKind == ObjectExplorerFolderKind.DatabaseTriggers)
                {
                    return new DeleteObjectTarget(
                        Name: objectName,
                        Kind: DeleteObjectKind.DatabaseTrigger,
                        ObjectTypeLabelKey: "DeleteObjectTypeTrigger",
                        DefaultObjectTypeLabel: "Trigger",
                        Owner: string.Empty,
                        DatabaseName: db,
                        SourceNode: node);
                }
                return SchemaScoped(DeleteObjectKind.DmlTrigger, "DeleteObjectTypeTrigger", "Trigger");

            case ObjectExplorerNodeKind.Index
                or ObjectExplorerNodeKind.ClusteredIndex
                or ObjectExplorerNodeKind.ColumnStoreIndex
                or ObjectExplorerNodeKind.DisabledIndex:
                return TableChild(DeleteObjectKind.Index, "DeleteObjectTypeIndex", "Index");

            case ObjectExplorerNodeKind.PrimaryKey
                or ObjectExplorerNodeKind.UniqueKey
                or ObjectExplorerNodeKind.ForeignKey:
                return TableChild(DeleteObjectKind.KeyOrConstraint, "DeleteObjectTypeKey", "Key");

            case ObjectExplorerNodeKind.CheckConstraint
                or ObjectExplorerNodeKind.DefaultConstraint:
                return TableChild(DeleteObjectKind.KeyOrConstraint, "DeleteObjectTypeConstraint", "Constraint");

            case ObjectExplorerNodeKind.Column
                or ObjectExplorerNodeKind.PrimaryKeyColumn
                or ObjectExplorerNodeKind.ForeignKeyColumn
                or ObjectExplorerNodeKind.ComputedColumn:
                return FindParentTableOrView(node)?.FolderKind == ObjectExplorerFolderKind.View
                    ? null
                    : TableChild(DeleteObjectKind.Column, "DeleteObjectTypeColumn", "Column");

            case ObjectExplorerNodeKind.Statistics:
                return node.IsIndexStatistic
                    ? null
                    : TableChild(DeleteObjectKind.Statistics, "DeleteObjectTypeStatistics", "Statistics");

            case ObjectExplorerNodeKind.User or ObjectExplorerNodeKind.DisabledUser:
                return new DeleteObjectTarget(
                    Name: objectName,
                    Kind: DeleteObjectKind.User,
                    ObjectTypeLabelKey: "DeleteObjectTypeUser",
                    DefaultObjectTypeLabel: "User",
                    Owner: string.Empty,
                    DatabaseName: db,
                    SourceNode: node);

            case ObjectExplorerNodeKind.Role:
                if (node.IsFixedRole)
                    return null;
                if (ObjectExplorerContextMenuBuilder.IsServerRole(node))
                {
                    return new DeleteObjectTarget(
                        Name: objectName,
                        Kind: DeleteObjectKind.ServerRole,
                        ObjectTypeLabelKey: "DeleteObjectTypeServerRole",
                        DefaultObjectTypeLabel: "Server Role",
                        Owner: string.Empty,
                        SourceNode: node);
                }
                return new DeleteObjectTarget(
                    Name: objectName,
                    Kind: DeleteObjectKind.DatabaseRole,
                    ObjectTypeLabelKey: "DeleteObjectTypeDatabaseRole",
                    DefaultObjectTypeLabel: "Database Role",
                    Owner: string.Empty,
                    DatabaseName: db,
                    SourceNode: node);

            case ObjectExplorerNodeKind.ApplicationRole:
                return new DeleteObjectTarget(
                    Name: objectName,
                    Kind: DeleteObjectKind.ApplicationRole,
                    ObjectTypeLabelKey: "DeleteObjectTypeApplicationRole",
                    DefaultObjectTypeLabel: "Application Role",
                    Owner: string.Empty,
                    DatabaseName: db,
                    SourceNode: node);

            case ObjectExplorerNodeKind.Schema:
                return new DeleteObjectTarget(
                    Name: objectName,
                    Kind: DeleteObjectKind.Schema,
                    ObjectTypeLabelKey: "DeleteObjectTypeSchema",
                    DefaultObjectTypeLabel: "Schema",
                    Owner: string.Empty,
                    DatabaseName: db,
                    SourceNode: node);

            case ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin:
                return new DeleteObjectTarget(
                    Name: objectName,
                    Kind: DeleteObjectKind.Login,
                    ObjectTypeLabelKey: "DeleteObjectTypeLogin",
                    DefaultObjectTypeLabel: "Login",
                    Owner: string.Empty,
                    SourceNode: node);

            case ObjectExplorerNodeKind.RunningEventSession or ObjectExplorerNodeKind.StoppedEventSession:
                if (node.Parent?.FolderKind == ObjectExplorerFolderKind.EventSessions)
                    return null;

                return new DeleteObjectTarget(
                    Name: objectName,
                    Kind: DeleteObjectKind.XEventSession,
                    ObjectTypeLabelKey: "DeleteObjectTypeEventSession",
                    DefaultObjectTypeLabel: "Event Session",
                    Owner: string.Empty,
                    SourceNode: node);

            default:
                return null;
        }

        DeleteObjectTarget SchemaScoped(DeleteObjectKind kind, string typeKey, string defaultType)
        {
            var schema = node.SchemaName ?? "dbo";
            return new DeleteObjectTarget(
                Name: objectName,
                Kind: kind,
                ObjectTypeLabelKey: typeKey,
                DefaultObjectTypeLabel: defaultType,
                Owner: schema,
                DatabaseName: db,
                SchemaName: schema,
                SourceNode: node);
        }

        DeleteObjectTarget? TableChild(DeleteObjectKind kind, string typeKey, string defaultType)
        {
            var parentTable = FindParentTableOrView(node);
            var tableName = parentTable is not null ? FirstNonEmpty(parentTable.ObjectName, parentTable.BaseText) : null;
            if (string.IsNullOrWhiteSpace(tableName))
                return null;

            var tableSchema = parentTable?.SchemaName ?? node.SchemaName ?? "dbo";
            return new DeleteObjectTarget(
                Name: objectName,
                Kind: kind,
                ObjectTypeLabelKey: typeKey,
                DefaultObjectTypeLabel: defaultType,
                Owner: tableSchema,
                DatabaseName: db ?? ResolveDatabaseName(parentTable!),
                SchemaName: tableSchema,
                ParentTableSchema: tableSchema,
                ParentTableName: tableName,
                SourceNode: node);
        }
    }

    private void NotifyExecutionStateChanged()
    {
        OnPropertyChanged(nameof(HasPendingObjects));
        OnPropertyChanged(nameof(AllSucceeded));
        OnPropertyChanged(nameof(AnySucceeded));
    }

    private static string? FirstNonEmpty(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
                return candidate;
        }
        return null;
    }

    private static string? ResolveDatabaseName(ObjectExplorerNode node)
    {
        for (var current = node; current is not null; current = current.Parent)
        {
            if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                return current.DatabaseName;
            if (current.FolderKind == ObjectExplorerFolderKind.Database)
                return FirstNonEmpty(current.ObjectName, current.BaseText);
        }
        return null;
    }

    private static ObjectExplorerNode? FindParentTableOrView(ObjectExplorerNode node)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            if (current.FolderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View)
                return current;
        }
        return null;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
