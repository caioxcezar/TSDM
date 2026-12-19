namespace Tsdm.Core;

/// <summary>Data providers TSDM offers on Choose a Data Source / Choose a Destination (P2-010 §4).</summary>
public enum ImportExportProvider { FlatFile, SqlServer }

/// <summary>Which database ▸ Tasks entry opened the wizard (P2-010 §6).</summary>
public enum ImportExportDirection { Import, Export }

/// <summary>Specify Table Copy or Query choice (P2-010 §4).</summary>
public enum ImportExportTransfer { CopyTables, Query }

/// <summary>Import and Export Wizard pages in the documented order (P2-010 §4).</summary>
public enum ImportExportPage
{
    Welcome,
    ChooseDataSource,
    ChooseDestination,
    SpecifyTableCopyOrQuery,
    ProvideSourceQuery,
    SelectSourceTables,
    ConfigureFlatFileDestination,
    ReviewDataTypeMapping,
    SaveAndRunPackage,
    CompleteWizard
}

/// <summary>Flat-file destination formats (P2-010 §4 Flat file destination).</summary>
public enum FlatFileLayout { Delimited, FixedWidth, RaggedRight }

/// <summary>SQL Server provider options (P2-010 §4): Server name, Authentication, User name and Database.
/// The password is kept by the page and never stored here.</summary>
public sealed record ImportExportServerOptions(string Server, ConnectionAuthentication Authentication, string Login,
    string Database = "")
{
    /// <summary>True when the options name the same server and credentials as <paramref name="profile"/>,
    /// so the originating Object Explorer session can be reused without asking for a password.</summary>
    public bool MatchesProfile(ConnectionProfile profile) =>
        string.Equals(Server.Trim(), profile.Server.Trim(), StringComparison.OrdinalIgnoreCase) &&
        Authentication == profile.Authentication &&
        string.Equals(Login.Trim(), profile.Login.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Flat File Destination options on Choose a Destination (P2-010 §4).</summary>
public sealed record FlatFileDestinationOptions(string Path, string Locale, bool Unicode, int CodePage,
    FlatFileLayout Format, string TextQualifier, bool ColumnNamesInFirstRow)
{
    /// <summary>Code page shown when Unicode is off (P2-010 §4 †).</summary>
    public const int DefaultCodePage = 65001;
}

/// <summary>Where the wizard was started from: the database node's server, credentials and database.</summary>
public sealed record ImportExportOrigin(ImportExportDirection Direction, ConnectionProfile Profile, string Server,
    string Database)
{
    /// <summary>Import Data... preselects the database as destination; Export Data... as source (P2-010 §6).</summary>
    public ImportExportProvider DefaultSource =>
        Direction == ImportExportDirection.Export ? ImportExportProvider.SqlServer : ImportExportProvider.FlatFile;

    public ImportExportProvider DefaultDestination =>
        Direction == ImportExportDirection.Import ? ImportExportProvider.SqlServer : ImportExportProvider.FlatFile;

    public ImportExportServerOptions ServerOptions =>
        new(Server, Profile.Authentication, Profile.Login, Database);
}

public static class ImportExportWizard
{
    /// <summary>Code pages offered when Unicode is off (P2-010 §4 †).</summary>
    public static readonly IReadOnlyList<int> CodePages = [65001, 1252, 28591, 20127];

    /// <summary>Authentication methods offered by the SQL Server provider, in DLG-001 order.</summary>
    public static readonly IReadOnlyList<ConnectionAuthentication> Authentications =
    [
        ConnectionAuthentication.Kerberos,
        ConnectionAuthentication.SqlLogin,
        ConnectionAuthentication.EntraMfa,
        ConnectionAuthentication.EntraPassword,
        ConnectionAuthentication.EntraServicePrincipal,
        ConnectionAuthentication.EntraManagedIdentity,
        ConnectionAuthentication.EntraDefault
    ];

    /// <summary>Export Data... is offered on a connected, online database that is not restoring.</summary>
    public static bool CanExport(ObjectExplorerNode? node) =>
        node is { FolderKind: ObjectExplorerFolderKind.Database } &&
        node.ServerRoot.Connection is not null &&
        node.Kind is not (ObjectExplorerNodeKind.RestoringDatabase or ObjectExplorerNodeKind.DatabaseWarning) &&
        !ObjectExplorerContextMenuBuilder.IsOfflineDatabase(node) &&
        ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not null;

    /// <summary>Import Data... additionally needs a writable database (not read-only, not a snapshot).</summary>
    public static bool CanImport(ObjectExplorerNode? node) =>
        CanExport(node) &&
        node!.Kind is not ObjectExplorerNodeKind.ReadOnlyDatabase &&
        !ObjectExplorerContextMenuBuilder.IsDatabaseSnapshot(node);

    /// <summary>The pages of one run, in order (P2-010 §4 "Shown when"). Performing Operation follows them.</summary>
    public static IReadOnlyList<ImportExportPage> Pages(bool showWelcome, ImportExportProvider source,
        ImportExportProvider destination, ImportExportTransfer transfer = ImportExportTransfer.CopyTables,
        bool mappingMayFail = false)
    {
        var pages = new List<ImportExportPage>();
        if (showWelcome)
            pages.Add(ImportExportPage.Welcome);
        pages.Add(ImportExportPage.ChooseDataSource);
        pages.Add(ImportExportPage.ChooseDestination);
        var query = source == ImportExportProvider.SqlServer && transfer == ImportExportTransfer.Query;
        if (source == ImportExportProvider.SqlServer)
            pages.Add(ImportExportPage.SpecifyTableCopyOrQuery);
        if (query)
            pages.Add(ImportExportPage.ProvideSourceQuery);
        if (destination == ImportExportProvider.SqlServer)
            pages.Add(ImportExportPage.SelectSourceTables);
        else
            pages.Add(ImportExportPage.ConfigureFlatFileDestination);
        if (mappingMayFail)
            pages.Add(ImportExportPage.ReviewDataTypeMapping);
        pages.Add(ImportExportPage.SaveAndRunPackage);
        pages.Add(ImportExportPage.CompleteWizard);
        return pages;
    }

    /// <summary>TSDM copies between the engine and a file or between two engines; file-to-file is out of scope.</summary>
    public static bool IsSupportedPair(ImportExportProvider source, ImportExportProvider destination) =>
        source == ImportExportProvider.SqlServer || destination == ImportExportProvider.SqlServer;

    /// <summary>User name is entered for SQL Server Authentication, Entra Password, Entra Service Principal
    /// (client ID) and optionally Entra MFA / Managed Identity, as in DLG-001.</summary>
    public static bool UsesLogin(ConnectionAuthentication authentication) =>
        authentication is not (ConnectionAuthentication.Kerberos or ConnectionAuthentication.EntraDefault);

    public static bool UsesPassword(ConnectionAuthentication authentication) =>
        authentication is ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraPassword
            or ConnectionAuthentication.EntraServicePrincipal;

    /// <summary>Login fields that must be filled before the database list can be read.</summary>
    public static bool HasLoginInfo(ImportExportServerOptions options) =>
        !string.IsNullOrWhiteSpace(options.Server) &&
        (options.Authentication is not (ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraPassword
            or ConnectionAuthentication.EntraServicePrincipal) || !string.IsNullOrWhiteSpace(options.Login));

    /// <summary>Choose a Data Source requires an existing readable file (P2-010 §7 rule 2).</summary>
    public static bool IsReadableFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A destination file needs a name in an existing folder and must not name a folder.</summary>
    public static bool IsWritableFileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || Directory.Exists(path) ||
            path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || string.IsNullOrEmpty(Path.GetFileName(path)))
            return false;
        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        return !string.IsNullOrEmpty(folder) && Directory.Exists(folder);
    }
}
