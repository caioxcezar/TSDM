using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Lists the databases visible to the SQL Server provider's login (P2-010 §4).</summary>
internal delegate Task<IReadOnlyList<string>> ImportExportDatabaseLister(ImportExportServerOptions options,
    string password, CancellationToken cancellationToken);

/// <summary>Opens the database side of the wizard for one server, login and database (P2-010 §9).</summary>
internal delegate IImportExportCatalog ImportExportCatalogFactory(ImportExportServerOptions options, string password);

/// <summary>The Import and Export Wizard (P2-010): Welcome, Choose a Data Source, Choose a Destination, Specify
/// Table Copy or Query, Provide a Source Query and Select Source Tables and Views.</summary>
internal static partial class ImportExportDataWizard
{
    private const string LearnRoot = "https://learn.microsoft.com/sql/integration-services/import-export-data/";
    private static readonly Uri WelcomeHelp = new(LearnRoot + "welcome-to-sql-server-import-and-export-wizard");
    private static readonly Uri SourceHelp = new(LearnRoot + "choose-a-data-source-sql-server-import-and-export-wizard");
    private static readonly Uri DestinationHelp =
        new(LearnRoot + "choose-a-destination-sql-server-import-and-export-wizard");
    private static readonly Uri TransferHelp = new(LearnRoot + "specify-table-copy-or-query-sql-server-import-and-export-wizard");
    private static readonly Uri QueryHelp = new(LearnRoot + "provide-a-source-query-sql-server-import-and-export-wizard");
    private static readonly Uri TablesHelp =
        new(LearnRoot + "select-source-tables-and-views-sql-server-import-and-export-wizard");

    public static WizardWindow Create(Localizer language, SettingsStore settings, ImportExportOrigin origin,
        ImportExportDatabaseLister listDatabases, ImportExportCatalogFactory openCatalog,
        Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>>? pickOpen,
        Func<FilePickerSaveOptions, Task<IStorageFile?>>? pickSave)
    {
        var skipWelcome = new CheckBox
        {
            Name = "ImportExportSkipWelcome",
            Content = language["ImportExportSkipWelcome"],
            IsChecked = settings.Get(SettingsStore.ImportExportSkipWelcome)
        };
        skipWelcome.IsCheckedChanged += (_, _) =>
            settings.Set(SettingsStore.ImportExportSkipWelcome, skipWelcome.IsChecked == true);
        var welcome = new StackPanel
        {
            Margin = new Thickness(0, 12),
            Spacing = 12,
            Children = { Label(language["ImportExportWelcomeDescription"]), skipWelcome }
        };

        WizardWindow? wizard = null;
        var pickers = new FilePickers(
            pickOpen ?? (options => wizard!.StorageProvider.OpenFilePickerAsync(options)),
            pickSave ?? (options => wizard!.StorageProvider.SaveFilePickerAsync(options)));
        var source = new EndpointPage(language, isSource: true, origin, listDatabases, pickers);
        var destination = new EndpointPage(language, isSource: false, origin, listDatabases, pickers);
        var pairStatus = Label(language["ImportExportFileToFile"]);
        pairStatus.Name = "ImportExportPairStatus";
        AutomationProperties.SetLiveSetting(pairStatus, AutomationLiveSetting.Polite);
        destination.Children.Add(pairStatus);
        var transfer = new TransferPage(language);
        var query = new QueryPage(language, pickers, () => source.OpenCatalog(openCatalog));
        var tables = new TablesPage(language, () => new TablesRequest(source.Provider, transfer.Transfer, query.Query,
            source.FilePath, source.FlatFileSourceOptions,
            source.Provider == ImportExportProvider.SqlServer ? source.OpenCatalog(openCatalog) : null,
            destination.OpenCatalog(openCatalog), source.Key, destination.Key));
        var configureFlatFileDest = new ConfigureFlatFileDestinationPage(language, () => new FlatFileDestRequest(
            transfer.Transfer, query.Query, destination.FilePath, source.OpenCatalog(openCatalog), source.Key));
        var reviewPage = new ReviewDataTypeMappingPage(language);
        var saveAndRun = new SaveAndRunPackagePage(language);

        IReadOnlyList<(ImportExportSource? SqlSource, ImportExportColumnMappings Mappings)> resolvedItems = [];
        FlatFileDestinationSettings? resolvedFlatFileSettings = null;
        ImportExportRunResult? lastResult = null;

        bool IsReviewIncluded() =>
            reviewPage.Review.NeedsReview ||
            (destination.Provider == ImportExportProvider.SqlServer && tables.HasEditedWarningMappings);

        async Task<bool> PrepareFromTablesAsync()
        {
            var resolved = await tables.ResolveSelectedMappingsAsync();
            if (resolved is null)
                return false;
            resolvedItems = resolved;
            resolvedFlatFileSettings = null;
            var assessed = ImportExportTypeMappingReview.Assess(resolved.Select(x => x.Mappings).ToArray());
            reviewPage.Load(assessed);
            wizard!.RefreshPages();
            return true;
        }

        async Task<bool> PrepareFromFlatFileAsync()
        {
            var resolved = await configureFlatFileDest.ResolveSettingsAsync();
            if (resolved is null)
                return false;
            var (sqlSource, mappings, destSettings) = resolved.Value;
            resolvedItems = [(sqlSource, mappings)];
            resolvedFlatFileSettings = destSettings;
            var assessed = ImportExportTypeMappingReview.Assess([mappings]);
            reviewPage.Load(assessed);
            wizard!.RefreshPages();
            return true;
        }

        string BuildSummary()
        {
            var sb = new System.Text.StringBuilder();
            var culture = CultureInfo.CurrentCulture;
            sb.AppendLine(culture, $"Source: {source.SummaryDescription}");
            sb.AppendLine(culture, $"Destination: {destination.SummaryDescription}");
            if (destination.Provider == ImportExportProvider.FlatFile && resolvedFlatFileSettings is { } ff)
            {
                sb.AppendLine(culture, $"Row delimiter: {language[FlatFileDelimiters.LabelKey(ff.RowDelimiter)]}");
                sb.AppendLine(culture, $"Column delimiter: {language[FlatFileDelimiters.LabelKey(ff.ColumnDelimiter)]}");
            }
            sb.AppendLine();
            sb.AppendLine("Data:");
            foreach (var (_, mappings) in resolvedItems)
            {
                var action = mappings.IsFlatFileDestination
                    ? "Export to flat file"
                    : mappings.Action switch
                    {
                        ImportExportTableAction.Create => "Create destination table",
                        ImportExportTableAction.DeleteRows => "Delete rows then load",
                        _ => "Append rows"
                    };
                sb.AppendLine(culture, $"  {mappings.Source} -> {mappings.DestinationDisplayName} ({mappings.Copied.Count} columns, {action})");
            }
            var review = reviewPage.Review;
            sb.AppendLine();
            sb.AppendLine(culture, $"On Error (global): {review.GlobalOnError}");
            sb.AppendLine(culture, $"On Truncation (global): {review.GlobalOnTruncation}");
            sb.AppendLine(culture, $"Execution: {language["ImportExportRunImmediately"]}");
            return sb.ToString();
        }

        var completePage = new CompleteWizardPage(language, BuildSummary);
        var performingOperation = new PerformingOperationView(language, pickers, () => wizard?.RequestStopExecution());

        async Task ExecuteAsync(IProgress<WizardProgress> _, CancellationToken token)
        {
            lastResult = null;
            performingOperation.BeginRun();
            var review = reviewPage.Review;
            var transferItems = new ImportExportTransferItem[resolvedItems.Count];
            for (var i = 0; i < resolvedItems.Count; i++)
            {
                var (sqlSource, mappings) = resolvedItems[i];
                var conv = i < review.Tables.Count
                    ? review.Tables[i]
                    : ImportExportTypeMappingReview.Assess([mappings]).Tables[0];
                transferItems[i] = new ImportExportTransferItem(sqlSource, mappings, conv);
            }

            var plan = new ImportExportRunPlan(
                SourceProvider: source.Provider,
                DestinationProvider: destination.Provider,
                SourceCatalog: source.Provider == ImportExportProvider.SqlServer ? source.OpenCatalog(openCatalog) : null,
                DestinationCatalog: destination.Provider == ImportExportProvider.SqlServer ? destination.OpenCatalog(openCatalog) : null,
                FlatFileSource: source.FlatFileSourceOptions,
                FlatFileDestination: destination.FlatFileDestinationOptions,
                FlatFileDestinationSettings: resolvedFlatFileSettings,
                Items: transferItems,
                GlobalOnError: review.GlobalOnError,
                GlobalOnTruncation: review.GlobalOnTruncation);

            var stepProgress = new Progress<ImportExportStepProgress>(performingOperation.Update);
            lastResult = await Task.Run(() => ImportExportRunner.RunAsync(plan, stepProgress, token), CancellationToken.None);
        }

        wizard = new WizardWindow(language["ImportExportTitle"],
        [
            new(language["ImportExportWelcome"], welcome, () => true, HelpUri: WelcomeHelp),
            new(language["ImportExportChooseSource"], new ScrollViewer { Content = source }, () => source.IsValid,
                Instruction: language["ImportExportSourceInstruction"], HelpUri: SourceHelp),
            new(language["ImportExportChooseDestination"], new ScrollViewer { Content = destination },
                () => source.IsValid && destination.IsValid && IsSupportedPair(),
                Instruction: language["ImportExportDestinationInstruction"], HelpUri: DestinationHelp),
            new(language["ImportExportSpecifyTransfer"], transfer, () => true,
                Instruction: language["ImportExportTransferInstruction"], HelpUri: TransferHelp,
                IsIncluded: () => source.Provider == ImportExportProvider.SqlServer),
            new(language["ImportExportProvideQuery"], query, () => query.IsValid,
                Instruction: language["ImportExportQueryInstruction"], HelpUri: QueryHelp,
                IsIncluded: () => source.Provider == ImportExportProvider.SqlServer &&
                    transfer.Transfer == ImportExportTransfer.Query,
                BeforeNext: query.ParseBeforeNextAsync),
            new(language["ImportExportSelectTables"], tables, () => tables.IsValid,
                Instruction: language["ImportExportTablesInstruction"], HelpUri: TablesHelp,
                IsIncluded: () => destination.Provider == ImportExportProvider.SqlServer,
                BeforeNext: PrepareFromTablesAsync),
            new(language["ImportExportConfigureFlatFileDest"], configureFlatFileDest, () => configureFlatFileDest.IsValid,
                Instruction: language["ImportExportConfigureFlatFileDestInstruction"], HelpUri: ConfigureFlatFileDestHelp,
                IsIncluded: () => destination.Provider == ImportExportProvider.FlatFile,
                BeforeNext: PrepareFromFlatFileAsync),
            new(language["ImportExportReviewMapping"], reviewPage, () => true,
                Instruction: language["ImportExportReviewMappingInstruction"], HelpUri: ReviewMappingHelp,
                IsIncluded: IsReviewIncluded),
            new(language["ImportExportSaveAndRun"], saveAndRun, () => true,
                Instruction: language["ImportExportSaveAndRunInstruction"], HelpUri: SaveAndRunHelp),
            new(language["ImportExportCompleteWizard"], completePage, () => true,
                Instruction: language["ImportExportCompleteWizardInstruction"], HelpUri: CompleteHelp)
        ],
        executionTitle: language["ImportExportPerformingOperation"],
        execute: ExecuteAsync,
        executionHelp: PerformingOperationHelp,
        initialStep: skipWelcome.IsChecked == true ? 1 : 0,
        finishFromSummary: true,
        executionContent: performingOperation,
        executionInstruction: language["ImportExportPerformingOperationInstruction"],
        keepOpenOnCancel: true,
        hasExecutionErrors: () => performingOperation.HasErrors,
        onExecutionFailed: performingOperation.ShowFailure,
        onExecutionCompleted: cancelled => performingOperation.Complete(lastResult, cancelled));

        void Refresh()
        {
            pairStatus.IsVisible = !IsSupportedPair();
            reviewPage.Load(new([]));
            wizard.RefreshPages();
        }

        bool IsSupportedPair() => ImportExportWizard.IsSupportedPair(source.Provider, destination.Provider);

        source.Changed += Refresh;
        destination.Changed += Refresh;
        transfer.Changed += Refresh;
        query.Changed += () => wizard.RefreshValidation();
        tables.Changed += () => wizard.RefreshPages();
        configureFlatFileDest.Changed += () => wizard.RefreshValidation();
        pairStatus.IsVisible = !IsSupportedPair();
        wizard.Opened += (_, _) =>
        {
            source.Activate();
            destination.Activate();
        };
        wizard.Closed += (_, _) =>
        {
            source.Dispose();
            destination.Dispose();
            query.Dispose();
            tables.Dispose();
            configureFlatFileDest.Dispose();
        };
        return wizard;
    }

    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private sealed record FilePickers(Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>> Open,
        Func<FilePickerSaveOptions, Task<IStorageFile?>> Save);

    private static void AddField(Panel panel, Localizer language, string labelKey, Control input, Control? row = null)
    {
        var label = Label(language[labelKey]);
        AutomationProperties.SetLabeledBy(input, label);
        panel.Children.Add(label);
        panel.Children.Add(row ?? input);
    }

    private static ComboBoxItem Choice(string text, object tag) => new() { Content = text, Tag = tag };

    /// <summary>Choose a Data Source / Choose a Destination: the provider drop-down and its options.</summary>
    private sealed class EndpointPage : StackPanel, IDisposable
    {
        private readonly ComboBox _provider;
        private readonly FlatFileSourcePanel? _sourceFile;
        private readonly FlatFilePanel? _destFile;
        private readonly Control _fileControl;
        private readonly SqlServerPanel _server;

        public EndpointPage(Localizer language, bool isSource, ImportExportOrigin origin,
            ImportExportDatabaseLister listDatabases, FilePickers pickers)
        {
            var prefix = isSource ? "ImportExportSource" : "ImportExportDestination";
            Margin = new Thickness(0, 12, 0, 0);
            Spacing = 6;
            _provider = new ComboBox
            {
                Name = prefix + "Provider",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = new[]
                {
                    Choice(language[isSource ? "ImportExportFlatFileSource" : "ImportExportFlatFileDestination"],
                        ImportExportProvider.FlatFile),
                    Choice(language["ImportExportSqlServer"], ImportExportProvider.SqlServer)
                }
            };
            if (isSource)
            {
                _sourceFile = new FlatFileSourcePanel(language, prefix, pickers);
                _sourceFile.Changed += () => Changed?.Invoke();
                _fileControl = _sourceFile;
            }
            else
            {
                _destFile = new FlatFilePanel(language, isSource: false, prefix, pickers);
                _destFile.Changed += () => Changed?.Invoke();
                _fileControl = _destFile;
            }
            _server = new SqlServerPanel(language, prefix, origin, listDatabases);
            AddField(this, language, isSource ? "ImportExportDataSourceLabel" : "ImportExportDestinationLabel", _provider);
            Children.Add(new Separator { Margin = new Thickness(0, 6) });
            Children.Add(_fileControl);
            Children.Add(_server);

            var initial = isSource ? origin.DefaultSource : origin.DefaultDestination;
            _provider.SelectedIndex = initial == ImportExportProvider.FlatFile ? 0 : 1;
            _provider.SelectionChanged += (_, _) =>
            {
                ShowProvider();
                _server.Activate(IsVisible);
                Changed?.Invoke();
            };
            _server.Changed += () => Changed?.Invoke();
            ShowProvider();
        }

        public event Action? Changed;

        public ImportExportProvider Provider =>
            (_provider.SelectedItem as ComboBoxItem)?.Tag is ImportExportProvider provider ? provider : ImportExportProvider.FlatFile;

        public bool IsValid => Provider == ImportExportProvider.FlatFile
            ? (_sourceFile?.IsValid ?? _destFile!.IsValid)
            : _server.IsValid;

        /// <summary>The flat file named on the page.</summary>
        public string FilePath => _sourceFile?.Path ?? _destFile!.Path;

        /// <summary>Flat File Source options configured across the four source tabs, or null for destination.</summary>
        public FlatFileSourceOptions? FlatFileSourceOptions => _sourceFile?.Options;

        /// <summary>Flat File Destination options configured on Choose a Destination, or null for source.</summary>
        public FlatFileDestinationOptions? FlatFileDestinationOptions => _destFile?.DestinationOptions;

        /// <summary>Human-readable summary line for Complete the Wizard.</summary>
        public string SummaryDescription => Provider == ImportExportProvider.FlatFile
            ? $"Flat File ({FilePath})"
            : $"SQL Server ({_server.SummaryDescription})";

        /// <summary>Identifies the endpoint as entered, so later pages know when to read it again.</summary>
        public string Key => Provider == ImportExportProvider.FlatFile
            ? "file:" + (_sourceFile?.Key ?? _destFile!.Path)
            : "sql:" + _server.Key;

        /// <summary>Opens the catalog of the chosen server and database.</summary>
        public IImportExportCatalog OpenCatalog(ImportExportCatalogFactory factory) => _server.OpenCatalog(factory);

        /// <summary>Reads the database list for the preselected server once the wizard is shown.</summary>
        public void Activate() => _server.Activate(true);

        private void ShowProvider()
        {
            _fileControl.IsVisible = Provider == ImportExportProvider.FlatFile;
            _server.IsVisible = Provider == ImportExportProvider.SqlServer;
        }

        public void Dispose()
        {
            _sourceFile?.Dispose();
            _server.Dispose();
        }
    }

    /// <summary>Flat File Source (file name; the General/Columns/Advanced/Preview tabs follow in P-51) and
    /// Flat File Destination options (P2-010 §4).</summary>
    private sealed class FlatFilePanel : StackPanel
    {
        private readonly Localizer _language;
        private readonly bool _isSource;
        private readonly FilePickers _pickers;
        private readonly TextBox _path;
        private readonly TextBlock _status = Label(string.Empty);
        private readonly ComboBox? _locale;
        private readonly CheckBox? _unicode;
        private readonly ComboBox? _codePage;
        private readonly ComboBox? _format;
        private readonly TextBox? _qualifier;
        private readonly CheckBox? _columnNames;

        public FlatFilePanel(Localizer language, bool isSource, string prefix, FilePickers pickers)
        {
            _language = language;
            _isSource = isSource;
            _pickers = pickers;
            Spacing = 6;
            _path = new TextBox { Name = prefix + "FileName" };
            var browse = new Button { Name = prefix + "Browse", Content = language["FlatFileBrowse"] };
            browse.Click += async (_, _) => await BrowseAsync(browse);
            var pathRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            pathRow.Children.Add(_path);
            pathRow.Children.Add(browse);
            Grid.SetColumn(browse, 1);
            AddField(this, language, "ImportExportFileName", _path, pathRow);
            _status.Name = prefix + "FileStatus";
            _status.IsVisible = false;
            AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
            Children.Add(_status);
            _path.PropertyChanged += (_, args) =>
            {
                if (args.Property != TextBox.TextProperty)
                    return;
                var path = _path.Text;
                _status.IsVisible = !string.IsNullOrWhiteSpace(path) && !IsValid;
                _status.Text = _status.IsVisible
                    ? language[isSource ? "ImportExportFileUnreadable" : "ImportExportFolderMissing"]
                    : string.Empty;
                Changed?.Invoke();
            };
            if (isSource)
                return;

            var cultures = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
                .OrderBy(culture => culture.DisplayName, StringComparer.CurrentCulture).ToArray();
            var current = CultureInfo.CurrentCulture.IsNeutralCulture || string.IsNullOrEmpty(CultureInfo.CurrentCulture.Name)
                ? CultureInfo.GetCultureInfo("en-US")
                : CultureInfo.CurrentCulture;
            _locale = new ComboBox
            {
                Name = prefix + "Locale",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = cultures.Select(culture => Choice(culture.DisplayName, culture.Name)).ToArray()
            };
            _locale.SelectedIndex = Math.Max(0, Array.FindIndex(cultures, culture => culture.Name == current.Name));
            _unicode = new CheckBox { Name = prefix + "Unicode", Content = language["ImportExportUnicode"] };
            _codePage = new ComboBox
            {
                Name = prefix + "CodePage",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = ImportExportWizard.CodePages
                    .Select(page => Choice(language["ImportExportCodePage" + page.ToString(CultureInfo.InvariantCulture)], page))
                    .ToArray(),
                SelectedIndex = 0
            };
            _unicode.IsCheckedChanged += (_, _) => _codePage.IsEnabled = _unicode.IsChecked != true;
            _format = new ComboBox
            {
                Name = prefix + "Format",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = new[]
                {
                    Choice(language["ImportExportFormatDelimited"], FlatFileLayout.Delimited),
                    Choice(language["ImportExportFormatFixedWidth"], FlatFileLayout.FixedWidth),
                    Choice(language["ImportExportFormatRaggedRight"], FlatFileLayout.RaggedRight)
                },
                SelectedIndex = 0
            };
            _qualifier = new TextBox { Name = prefix + "TextQualifier", PlaceholderText = language["ImportExportNone"] };
            _columnNames = new CheckBox
            {
                Name = prefix + "ColumnNames",
                Content = language["ImportExportColumnNames"],
                IsChecked = true
            };
            AddField(this, language, "ImportExportLocale", _locale);
            Children.Add(_unicode);
            AddField(this, language, "ImportExportCodePageLabel", _codePage);
            AddField(this, language, "ImportExportFormatLabel", _format);
            AddField(this, language, "ImportExportTextQualifier", _qualifier);
            Children.Add(_columnNames);
        }

        public event Action? Changed;

        public string Path => _path.Text ?? string.Empty;

        public bool IsValid => _isSource
            ? ImportExportWizard.IsReadableFile(_path.Text)
            : ImportExportWizard.IsWritableFileName(_path.Text);

        /// <summary>The Flat File Destination options as entered (consumed by the later wizard pages).</summary>
        public FlatFileDestinationOptions? DestinationOptions => _isSource
            ? null
            : new(_path.Text ?? string.Empty, (_locale!.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty,
                _unicode!.IsChecked == true,
                (_codePage!.SelectedItem as ComboBoxItem)?.Tag is int page ? page : FlatFileDestinationOptions.DefaultCodePage,
                (_format!.SelectedItem as ComboBoxItem)?.Tag is FlatFileLayout format ? format : FlatFileLayout.Delimited,
                _qualifier!.Text ?? string.Empty, _columnNames!.IsChecked == true);

        private async Task BrowseAsync(Button button)
        {
            button.IsEnabled = false;
            try
            {
                FilePickerFileType[] filters =
                [
                    new(_language["FlatFilePickerFilter"]) { Patterns = ["*.csv", "*.txt"] },
                    FilePickerFileTypes.All
                ];
                IStorageFile? file;
                if (_isSource)
                {
                    var files = await _pickers.Open(new FilePickerOpenOptions
                    {
                        Title = _language["ImportExportPickSource"],
                        FileTypeFilter = filters
                    });
                    file = files.Count == 0 ? null : files[0];
                }
                else
                {
                    file = await _pickers.Save(new FilePickerSaveOptions
                    {
                        Title = _language["ImportExportPickDestination"],
                        FileTypeChoices = filters,
                        DefaultExtension = "csv"
                    });
                }

                if (file?.TryGetLocalPath() is { } path)
                    _path.Text = path;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _status.Text = _language["ImportExportFileUnreadable"];
                _status.IsVisible = true;
            }
            finally
            {
                button.IsEnabled = true;
            }
        }
    }

    /// <summary>SQL Server provider options (P2-010 §4): Server name, Authentication, User name, Password and a
    /// Database drop-down filled after valid login info.</summary>
    private sealed class SqlServerPanel : StackPanel, IDisposable
    {
        private readonly Localizer _language;
        private readonly ImportExportOrigin _origin;
        private readonly ImportExportDatabaseLister _listDatabases;
        private readonly TextBox _server;
        private readonly ComboBox _authentication;
        private readonly TextBox _login;
        private readonly TextBox _password;
        private readonly ComboBox _database;
        private readonly TextBlock _status = Label(string.Empty);
        private readonly CancellationTokenSource _lifetime = new();
        private readonly List<Control> _loginRow = [];
        private readonly List<Control> _passwordRow = [];
        private CancellationTokenSource? _load;
        private ImportExportServerOptions? _loadedFor;
        private string _preferredDatabase;
        private bool _activated;
        private bool _disposed;

        public SqlServerPanel(Localizer language, string prefix, ImportExportOrigin origin,
            ImportExportDatabaseLister listDatabases)
        {
            _language = language;
            _origin = origin;
            _listDatabases = listDatabases;
            _preferredDatabase = origin.Database;
            Spacing = 6;
            var defaults = origin.ServerOptions;
            _server = new TextBox { Name = prefix + "ServerName", Text = defaults.Server };
            _authentication = new ComboBox
            {
                Name = prefix + "Authentication",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = ImportExportWizard.Authentications.Select(mode => Choice(language[AuthenticationKey(mode)], mode))
                    .ToArray()
            };
            _authentication.SelectedIndex = Math.Max(0,
                ImportExportWizard.Authentications.ToList().IndexOf(defaults.Authentication));
            _login = new TextBox { Name = prefix + "UserName", Text = defaults.Login };
            _password = new TextBox { Name = prefix + "Password", PasswordChar = '●' };
            _database = new ComboBox { Name = prefix + "Database", HorizontalAlignment = HorizontalAlignment.Stretch };
            var refresh = new Button { Name = prefix + "Refresh", Content = language["ImportExportRefresh"] };
            refresh.Click += async (_, _) => await LoadAsync();
            var databaseRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            databaseRow.Children.Add(_database);
            databaseRow.Children.Add(refresh);
            Grid.SetColumn(refresh, 1);

            AddField(this, language, "ConnectionServerName", _server);
            AddField(this, language, "ConnectionAuthentication", _authentication);
            AddField(this, language, "ConnectionUserName", _login);
            _loginRow.AddRange(Children.TakeLast(2));
            AddField(this, language, "ConnectionPassword", _password);
            _passwordRow.AddRange(Children.TakeLast(2));
            AddField(this, language, "ImportExportDatabase", _database, databaseRow);
            _status.Name = prefix + "DatabaseStatus";
            _status.IsVisible = false;
            AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
            Children.Add(_status);

            foreach (var box in new[] { _server, _login, _password })
                box.PropertyChanged += (_, args) =>
                {
                    if (args.Property == TextBox.TextProperty)
                        Invalidate();
                };
            _authentication.SelectionChanged += (_, _) =>
            {
                ShowCredentialRows();
                Invalidate();
            };
            _database.SelectionChanged += (_, _) =>
            {
                if (_database.SelectedItem is string name)
                    _preferredDatabase = name;
                Changed?.Invoke();
            };
            _database.DropDownOpened += async (_, _) =>
            {
                if (_loadedFor is null && _load is null)
                    await LoadAsync();
            };
            ShowCredentialRows();
        }

        public event Action? Changed;

        public bool IsValid => _loadedFor is not null && _loadedFor == Options() && _database.SelectedItem is string;

        public string SummaryDescription => $"{Options().Server} / {Database}";

        private string Database => _database.SelectedItem as string ?? string.Empty;

        public string Key
        {
            get
            {
                var options = Options();
                return string.Join('\u001f', options.Server, options.Authentication, options.Login, Database,
                    string.IsNullOrEmpty(_password.Text) ? "0" : "1");
            }
        }

        public IImportExportCatalog OpenCatalog(ImportExportCatalogFactory factory) =>
            factory(Options() with { Database = Database }, _password.Text ?? string.Empty);

        private ConnectionAuthentication Authentication =>
            (_authentication.SelectedItem as ComboBoxItem)?.Tag is ConnectionAuthentication mode
                ? mode
                : ConnectionAuthentication.SqlLogin;

        private ImportExportServerOptions Options() =>
            new((_server.Text ?? string.Empty).Trim(), Authentication,
                ImportExportWizard.UsesLogin(Authentication) ? (_login.Text ?? string.Empty).Trim() : string.Empty);

        /// <summary>Fills the database list for the preselected server the first time the provider is shown, when
        /// the originating session's credentials can be reused.</summary>
        public void Activate(bool visible)
        {
            if (!visible || !IsVisible || _activated)
                return;
            _activated = true;
            if (Options().MatchesProfile(_origin.Profile) && string.IsNullOrEmpty(_password.Text))
                _ = LoadAsync();
            else
                Status("ImportExportRefreshPrompt");
        }

        private void ShowCredentialRows()
        {
            foreach (var control in _loginRow)
                control.IsVisible = ImportExportWizard.UsesLogin(Authentication);
            foreach (var control in _passwordRow)
                control.IsVisible = ImportExportWizard.UsesPassword(Authentication);
        }

        private void Invalidate()
        {
            _load?.Cancel();
            _load = null;
            if (_loadedFor is null && _database.ItemsSource is null)
                return;
            _loadedFor = null;
            _database.ItemsSource = null;
            Status("ImportExportRefreshPrompt");
            Changed?.Invoke();
        }

        private async Task LoadAsync()
        {
            if (_disposed)
                return;
            _activated = true;
            _load?.Cancel();
            var options = Options();
            if (!ImportExportWizard.HasLoginInfo(options))
            {
                Status("ImportExportLoginRequired");
                return;
            }

            using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _load = request;
            var token = request.Token;
            _loadedFor = null;
            _database.ItemsSource = null;
            Status("ImportExportLoadingDatabases");
            Changed?.Invoke();
            try
            {
                var databases = await _listDatabases(options, _password.Text ?? string.Empty, token);
                if (token.IsCancellationRequested)
                    return;

                _loadedFor = options;
                _database.ItemsSource = databases;
                _database.SelectedItem = databases.FirstOrDefault(name =>
                        string.Equals(name, _preferredDatabase, StringComparison.OrdinalIgnoreCase))
                    ?? databases.FirstOrDefault();
                Status(databases.Count == 0 ? "ImportExportNoDatabases" : null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                _status.Text = _language.Format("ImportExportConnectFailed", error.Message);
                _status.IsVisible = true;
            }
            finally
            {
                if (ReferenceEquals(_load, request))
                    _load = null;
                if (!_disposed)
                    Changed?.Invoke();
            }
        }

        private void Status(string? key)
        {
            _status.Text = key is null ? string.Empty : _language[key];
            _status.IsVisible = key is not null;
        }

        private static string AuthenticationKey(ConnectionAuthentication mode) => mode switch
        {
            ConnectionAuthentication.Kerberos => OperatingSystem.IsWindows()
                ? "ConnectionWindowsAuthentication"
                : "ConnectionKerberos",
            ConnectionAuthentication.SqlLogin => "ConnectionSqlAuthentication",
            ConnectionAuthentication.EntraMfa => "ConnectionEntraMfa",
            ConnectionAuthentication.EntraPassword => "ConnectionEntraPassword",
            ConnectionAuthentication.EntraServicePrincipal => "ConnectionEntraServicePrincipal",
            ConnectionAuthentication.EntraManagedIdentity => "ConnectionEntraManagedIdentity",
            _ => "ConnectionEntraDefault"
        };

        public void Dispose()
        {
            _disposed = true;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }
}
