namespace Tsdm.Core;

/// <summary>Object categories that support in-place renaming in Object Explorer (OE-004 §6, §7.3, §9).</summary>
public enum ObjectExplorerRenameKind
{
    Database,
    Table,
    View,
    StoredProcedure,
    Function,
    Column,
    KeyOrConstraint,
    Index,
    Login,
    ServerRole,
    User
}

/// <summary>How an Object Explorer in-place rename was initiated (OE-004 §7.3).</summary>
public enum ObjectExplorerRenameTrigger
{
    Keyboard,
    SlowDoubleClick,
    ContextMenu
}

/// <summary>Resolved target metadata for renaming one Object Explorer node (OE-004 §7.3, §9).</summary>
public sealed record ObjectExplorerRenameTarget(
    ObjectExplorerRenameKind Kind,
    string CurrentName,
    string? DatabaseName = null,
    string? SchemaName = null,
    string? ParentTableSchema = null,
    string? ParentTableName = null,
    ObjectExplorerNode? SourceNode = null)
{
    /// <summary>True when the object's tree display uses a <c>schema.name</c> prefix when not grouped by schema.</summary>
    public bool IsSchemaScoped => Kind is
        ObjectExplorerRenameKind.Table
        or ObjectExplorerRenameKind.View
        or ObjectExplorerRenameKind.StoredProcedure
        or ObjectExplorerRenameKind.Function;

    /// <summary>Formats <paramref name="name"/> with its non-editable schema prefix when schema-scoped.</summary>
    public string FormatDisplayName(string name) =>
        IsSchemaScoped && !string.IsNullOrWhiteSpace(SchemaName)
            ? $"{SchemaName}.{name}"
            : name;

    /// <summary>Display name of the object before renaming (includes schema when schema-scoped).</summary>
    public string CurrentDisplayName => FormatDisplayName(CurrentName);

    /// <summary>Non-editable prefix rendered before the inline edit box (e.g. <c>dbo.</c> for ungrouped schema objects).</summary>
    public string? GetNonEditablePrefix(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return IsSchemaScoped &&
            !string.IsNullOrWhiteSpace(SchemaName) &&
            node.Parent?.FolderKind != ObjectExplorerFolderKind.SchemaGroup
            ? $"{SchemaName}."
            : null;
    }

    /// <summary>Non-editable suffix rendered after the inline edit box (e.g. column type or database state suffix).</summary>
    public string? GetNonEditableSuffix(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (IsSchemaScoped)
            return null;

        if (node.BaseText.Length > CurrentName.Length &&
            node.BaseText.StartsWith(CurrentName, StringComparison.Ordinal))
        {
            return node.BaseText[CurrentName.Length..];
        }

        return null;
    }
}

/// <summary>Pure T-SQL statement builder for Object Explorer in-place renames (OE-004 §9).</summary>
public static class ObjectExplorerRenameSql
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

    /// <summary>Returns the database context in which the rename statement should run.</summary>
    public static string ResolveExecutionDatabase(ObjectExplorerRenameTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Kind is ObjectExplorerRenameKind.Database
            or ObjectExplorerRenameKind.Login
            or ObjectExplorerRenameKind.ServerRole
            ? "master"
            : string.IsNullOrWhiteSpace(target.DatabaseName)
                ? "master"
                : target.DatabaseName;
    }

    /// <summary>Builds the T-SQL rename statement for <paramref name="target"/> and <paramref name="newName"/>
    /// (OE-004 §9). Note that <c>sp_rename</c> takes a bracket-escaped <c>@objname</c> and an unbracketed
    /// one-part <c>@newname</c> literal.</summary>
    public static string BuildRenameStatement(ObjectExplorerRenameTarget target, string newName)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);

        return target.Kind switch
        {
            ObjectExplorerRenameKind.Database =>
                $"ALTER DATABASE {QuoteIdentifier(target.CurrentName)} MODIFY NAME = {QuoteIdentifier(newName)};",

            ObjectExplorerRenameKind.Table
                or ObjectExplorerRenameKind.View
                or ObjectExplorerRenameKind.StoredProcedure
                or ObjectExplorerRenameKind.Function
                or ObjectExplorerRenameKind.KeyOrConstraint =>
                $"EXEC sys.sp_rename {QuoteUnicodeLiteral(FormatSchemaObjectName(target.SchemaName, target.CurrentName))}, {QuoteUnicodeLiteral(newName)}, N'OBJECT';",

            ObjectExplorerRenameKind.Column =>
                $"EXEC sys.sp_rename {QuoteUnicodeLiteral(FormatTableChildName(target))}, {QuoteUnicodeLiteral(newName)}, N'COLUMN';",

            ObjectExplorerRenameKind.Index =>
                $"EXEC sys.sp_rename {QuoteUnicodeLiteral(FormatTableChildName(target))}, {QuoteUnicodeLiteral(newName)}, N'INDEX';",

            ObjectExplorerRenameKind.Login =>
                $"ALTER LOGIN {QuoteIdentifier(target.CurrentName)} WITH NAME = {QuoteIdentifier(newName)};",

            ObjectExplorerRenameKind.ServerRole =>
                $"ALTER SERVER ROLE {QuoteIdentifier(target.CurrentName)} WITH NAME = {QuoteIdentifier(newName)};",

            ObjectExplorerRenameKind.User =>
                $"ALTER USER {QuoteIdentifier(target.CurrentName)} WITH NAME = {QuoteIdentifier(newName)};",

            _ => throw new ArgumentOutOfRangeException(nameof(target), target.Kind, "Unsupported rename object kind.")
        };
    }

    private static string FormatSchemaObjectName(string? schemaName, string objectName) =>
        string.IsNullOrWhiteSpace(schemaName)
            ? QuoteIdentifier(objectName)
            : $"{QuoteIdentifier(schemaName)}.{QuoteIdentifier(objectName)}";

    private static string FormatTableChildName(ObjectExplorerRenameTarget target)
    {
        if (string.IsNullOrWhiteSpace(target.ParentTableName))
            throw new InvalidOperationException("Parent table name is required to rename a column or index.");

        var schema = string.IsNullOrWhiteSpace(target.ParentTableSchema)
            ? target.SchemaName ?? "dbo"
            : target.ParentTableSchema;
        return $"{QuoteIdentifier(schema)}.{QuoteIdentifier(target.ParentTableName)}.{QuoteIdentifier(target.CurrentName)}";
    }
}

/// <summary>Eligibility, confirmation preference, and node-key rules for Object Explorer in-place rename (OE-004 §6, §7.3).</summary>
public static class ObjectExplorerRenameModel
{
    /// <summary>Returns true when <paramref name="node"/> supports in-place renaming in Object Explorer.</summary>
    public static bool CanRename(ObjectExplorerNode? node) => TryFromNode(node) is not null;

    /// <summary>Returns true when <paramref name="proposedName"/> is non-empty and differs from
    /// <see cref="ObjectExplorerRenameTarget.CurrentName"/> (OE-004 §7.3: empty or unchanged cancels silently).</summary>
    public static bool IsEffectiveRename(ObjectExplorerRenameTarget target, string? proposedName)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(proposedName))
            return false;
        return !string.Equals(proposedName, target.CurrentName, StringComparison.Ordinal);
    }

    /// <summary>OE-004 §7.3: "Prompt to confirm the renaming of schema objects" (default true) prompts
    /// when started by F2 or slow double-click, but not when started from the context menu.</summary>
    public static bool ShouldPromptForConfirmation(bool promptConfirmSetting, ObjectExplorerRenameTrigger trigger) =>
        promptConfirmSetting && trigger != ObjectExplorerRenameTrigger.ContextMenu;

    /// <summary>Maps an Object Explorer node to an <see cref="ObjectExplorerRenameTarget"/>, or returns null
    /// when the node cannot be renamed (folders, server roots, system objects, view columns, fixed roles, etc.).</summary>
    public static ObjectExplorerRenameTarget? TryFromNode(ObjectExplorerNode? node)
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

            return new ObjectExplorerRenameTarget(
                Kind: ObjectExplorerRenameKind.Database,
                CurrentName: dbName,
                DatabaseName: dbName,
                SourceNode: node);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.Table)
        {
            if (ObjectExplorerContextMenuBuilder.IsSystemTable(node))
                return null;

            var name = FirstNonEmpty(node.ObjectName, StripSchemaPrefix(node.BaseText, node.SchemaName));
            if (string.IsNullOrWhiteSpace(name))
                return null;

            return new ObjectExplorerRenameTarget(
                Kind: ObjectExplorerRenameKind.Table,
                CurrentName: name,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: node.SchemaName ?? "dbo",
                SourceNode: node);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.View)
        {
            if (ObjectExplorerContextMenuBuilder.IsSystemView(node))
                return null;

            var name = FirstNonEmpty(node.ObjectName, StripSchemaPrefix(node.BaseText, node.SchemaName));
            if (string.IsNullOrWhiteSpace(name))
                return null;

            return new ObjectExplorerRenameTarget(
                Kind: ObjectExplorerRenameKind.View,
                CurrentName: name,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: node.SchemaName ?? "dbo",
                SourceNode: node);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.StoredProcedure)
        {
            if (ObjectExplorerContextMenuBuilder.IsSystemStoredProcedure(node))
                return null;

            var name = FirstNonEmpty(node.ObjectName, StripSchemaPrefix(node.BaseText, node.SchemaName));
            if (string.IsNullOrWhiteSpace(name))
                return null;

            return new ObjectExplorerRenameTarget(
                Kind: ObjectExplorerRenameKind.StoredProcedure,
                CurrentName: name,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: node.SchemaName ?? "dbo",
                SourceNode: node);
        }

        if (node.FolderKind is ObjectExplorerFolderKind.TableValuedFunction
            or ObjectExplorerFolderKind.ScalarValuedFunction
            or ObjectExplorerFolderKind.AggregateFunction)
        {
            if (node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemFunctions)
                return null;

            var name = FirstNonEmpty(node.ObjectName, StripSchemaPrefix(node.BaseText, node.SchemaName));
            if (string.IsNullOrWhiteSpace(name))
                return null;

            return new ObjectExplorerRenameTarget(
                Kind: ObjectExplorerRenameKind.Function,
                CurrentName: name,
                DatabaseName: ResolveDatabaseName(node),
                SchemaName: node.SchemaName ?? "dbo",
                SourceNode: node);
        }

        if (node.FolderKind != ObjectExplorerFolderKind.None || ObjectExplorerSystemCatalog.IsStaticSystemNode(node))
            return null;

        var db = ResolveDatabaseName(node);

        switch (node.Kind)
        {
            case ObjectExplorerNodeKind.Column
                or ObjectExplorerNodeKind.PrimaryKeyColumn
                or ObjectExplorerNodeKind.ForeignKeyColumn
                or ObjectExplorerNodeKind.ComputedColumn:
                {
                    var parentOwner = ObjectExplorerContextMenuBuilder.FindParentTableOrView(node);
                    // OE-004 §6.6: View columns have Refresh and Properties only (no Rename).
                    if (parentOwner is not { FolderKind: ObjectExplorerFolderKind.Table })
                        return null;
                    return BuildTableChildTarget(node, parentOwner, ObjectExplorerRenameKind.Column, db);
                }

            case ObjectExplorerNodeKind.PrimaryKey
                or ObjectExplorerNodeKind.UniqueKey
                or ObjectExplorerNodeKind.ForeignKey
                or ObjectExplorerNodeKind.CheckConstraint
                or ObjectExplorerNodeKind.DefaultConstraint:
                {
                    var parentOwner = ObjectExplorerContextMenuBuilder.FindParentTableOrView(node);
                    if (parentOwner is null)
                        return null;
                    return BuildTableChildTarget(node, parentOwner, ObjectExplorerRenameKind.KeyOrConstraint, db);
                }

            case ObjectExplorerNodeKind.Index
                or ObjectExplorerNodeKind.ClusteredIndex
                or ObjectExplorerNodeKind.ColumnStoreIndex
                or ObjectExplorerNodeKind.DisabledIndex:
                {
                    var parentOwner = ObjectExplorerContextMenuBuilder.FindParentTableOrView(node);
                    if (parentOwner is null)
                        return null;
                    return BuildTableChildTarget(node, parentOwner, ObjectExplorerRenameKind.Index, db);
                }

            case ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin:
                {
                    var loginName = FirstNonEmpty(node.ObjectName, node.BaseText);
                    return string.IsNullOrWhiteSpace(loginName)
                        ? null
                        : new ObjectExplorerRenameTarget(
                            Kind: ObjectExplorerRenameKind.Login,
                            CurrentName: loginName,
                            SourceNode: node);
                }

            case ObjectExplorerNodeKind.Role:
                {
                    if (node.IsFixedRole || !ObjectExplorerContextMenuBuilder.IsServerRole(node))
                        return null;
                    var roleName = FirstNonEmpty(node.ObjectName, node.BaseText);
                    return string.IsNullOrWhiteSpace(roleName)
                        ? null
                        : new ObjectExplorerRenameTarget(
                            Kind: ObjectExplorerRenameKind.ServerRole,
                            CurrentName: roleName,
                            SourceNode: node);
                }

            case ObjectExplorerNodeKind.User or ObjectExplorerNodeKind.DisabledUser:
                {
                    var userName = FirstNonEmpty(node.ObjectName, node.BaseText);
                    return string.IsNullOrWhiteSpace(userName)
                        ? null
                        : new ObjectExplorerRenameTarget(
                            Kind: ObjectExplorerRenameKind.User,
                            CurrentName: userName,
                            DatabaseName: db,
                            SourceNode: node);
                }

            default:
                return null;
        }
    }

    /// <summary>Computes the updated <see cref="ObjectExplorerNode.NodeKey"/> after renaming so parent
    /// folder refresh preserves selection and expansion state on the renamed node.</summary>
    public static string ComputeRenamedNodeKey(
        ObjectExplorerNode node,
        ObjectExplorerRenameTarget target,
        string newName)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);

        var newKeyValue = target.IsSchemaScoped ? target.FormatDisplayName(newName) : newName;
        var currentKey = node.NodeKey;
        var colon = currentKey.IndexOf(':', StringComparison.Ordinal);
        if (colon > 0)
        {
            var prefix = currentKey[..(colon + 1)];
            var suffix = currentKey[(colon + 1)..];
            if (string.Equals(suffix, target.CurrentDisplayName, StringComparison.Ordinal) ||
                string.Equals(suffix, target.CurrentName, StringComparison.Ordinal))
            {
                return prefix + newKeyValue;
            }
        }

        if (string.Equals(currentKey, target.CurrentDisplayName, StringComparison.Ordinal))
            return target.FormatDisplayName(newName);
        if (string.Equals(currentKey, target.CurrentName, StringComparison.Ordinal))
            return newName;

        return target.Kind switch
        {
            ObjectExplorerRenameKind.Database => $"Database:{newName}",
            ObjectExplorerRenameKind.Table => $"Table:{target.FormatDisplayName(newName)}",
            ObjectExplorerRenameKind.View => $"View:{target.FormatDisplayName(newName)}",
            ObjectExplorerRenameKind.StoredProcedure => $"StoredProcedure:{target.FormatDisplayName(newName)}",
            ObjectExplorerRenameKind.Index => $"Index:{newName}",
            ObjectExplorerRenameKind.Login => $"Login:{newName}",
            ObjectExplorerRenameKind.ServerRole => $"ServerRole:{newName}",
            ObjectExplorerRenameKind.User => $"User:{newName}",
            _ => newName
        };
    }

    private static ObjectExplorerRenameTarget? BuildTableChildTarget(
        ObjectExplorerNode node,
        ObjectExplorerNode parentOwner,
        ObjectExplorerRenameKind kind,
        string? db)
    {
        var tableName = FirstNonEmpty(parentOwner.ObjectName, StripSchemaPrefix(parentOwner.BaseText, parentOwner.SchemaName));
        if (string.IsNullOrWhiteSpace(tableName))
            return null;

        var tableSchema = parentOwner.SchemaName ?? node.SchemaName ?? "dbo";
        var name = kind == ObjectExplorerRenameKind.KeyOrConstraint
            ? ResolveKeyOrConstraintName(node, tableName)
            : FirstNonEmpty(node.ObjectName, node.BaseText);
        if (string.IsNullOrWhiteSpace(name))
            return null;

        return new ObjectExplorerRenameTarget(
            Kind: kind,
            CurrentName: name,
            DatabaseName: db ?? ResolveDatabaseName(parentOwner),
            SchemaName: tableSchema,
            ParentTableSchema: tableSchema,
            ParentTableName: tableName,
            SourceNode: node);
    }

    private static string? ResolveKeyOrConstraintName(ObjectExplorerNode node, string parentTableName)
    {
        if (!string.IsNullOrWhiteSpace(node.ObjectName) &&
            (!string.Equals(node.ObjectName, parentTableName, StringComparison.Ordinal) ||
             string.Equals(node.BaseText, parentTableName, StringComparison.Ordinal)))
        {
            return node.ObjectName;
        }

        return FirstNonEmpty(node.BaseText, node.ObjectName);
    }

    private static string? StripSchemaPrefix(string? text, string? schemaName)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        if (!string.IsNullOrWhiteSpace(schemaName))
        {
            var prefix = schemaName + ".";
            if (text.StartsWith(prefix, StringComparison.Ordinal))
                return text[prefix.Length..];
        }
        return text;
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
}
