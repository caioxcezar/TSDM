using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Builds the Delete Object task dialog (DLG-011) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class DeleteObjectDialog
{
    private static readonly Uri HelpUri =
        new("https://learn.microsoft.com/ssms/object/delete-objects");

    public static TaskDialogWindow<IDeleteObjectSession> Create(
        Localizer language,
        string server,
        string login,
        IReadOnlyList<DeleteObjectTarget> targets,
        Func<CancellationToken, Task<TaskDialogSession<IDeleteObjectSession>>> openSession,
        Action<IReadOnlyList<ObjectExplorerNode>>? onObjectsDeleted = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(openSession);

        var model = new DeleteObjectModel(targets);
        IDeleteObjectSession? activeSession = null;
        TaskDialogWindow<IDeleteObjectSession>? window = null;

        var generalPage = new DeleteObjectGeneralPage(
            language,
            model,
            openErrorDetails: row =>
            {
                if (window is null || !row.HasError)
                    return;
                var typeLabel = language[row.Target.ObjectTypeLabelKey];
                var heading = language.Format("DeleteObjectErrorHeading", typeLabel, row.Target.Name);
                var errors = row.ErrorDetails ?? [new OperationError(row.Message)];
                _ = new ErrorDialog(language["DeleteObjectTitle"], heading, errors).ShowDialog(window);
            },
            openDependencies: target =>
            {
                if (window is null || activeSession is null)
                    return;
                var dependenciesDialog = new ObjectDependenciesDialog(
                    language,
                    target,
                    (direction, token) => activeSession.LoadDependenciesAsync(target, direction, token));
                dependenciesDialog.Show(window);
            });

        var workflow = new TaskDialogWorkflow<IDeleteObjectSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                activeSession = session;
                await model.ExecutePendingAsync(
                    session,
                    OperationErrors.Capture,
                    progress,
                    cancellationToken);

                if (model.AnySucceeded)
                {
                    var folders = model.GetParentFoldersToRefresh();
                    if (folders.Count > 0)
                        onObjectsDeleted?.Invoke(folders);
                }

                window?.RefreshActionState();
            },
            hasChanges: () => model.HasPendingObjects,
            refresh: null,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(model.BuildScript());
            });

        var pages = new TaskDialogPage<IDeleteObjectSession>[]
        {
            new(
                Title: language["DeleteObjectPageGeneral"],
                Content: generalPage,
                Load: (session, _) =>
                {
                    activeSession = session;
                    return Task.CompletedTask;
                },
                HelpUri: HelpUri)
        };

        window = new TaskDialogWindow<IDeleteObjectSession>(
            title: language["DeleteObjectTitle"],
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: HelpUri)
        {
            Name = "DeleteObjectDialog",
            Width = 700,
            Height = 450,
            MinHeight = 420,
            ShouldCloseAfterApply = () => model.AllSucceeded,
            CanAccept = () => model.HasPendingObjects
        };

        return window;
    }
}

/// <summary>General page content for the Delete Object task dialog (DLG-011 §4, §5).</summary>
internal sealed class DeleteObjectGeneralPage : Grid
{
    private const double NameWidth = 125;
    private const double TypeWidth = 100;
    private const double OwnerWidth = 75;
    private const double StatusWidth = 85;
    private const double MessageWidth = 180;

    private readonly Localizer _language;
    private readonly DeleteObjectModel _model;
    private readonly Action<DeleteObjectRow> _openErrorDetails;
    private readonly Action<DeleteObjectTarget> _openDependencies;
    private readonly ListBox _objectList;
    private readonly CheckBox _deleteBackupHistoryCheck;
    private readonly CheckBox _closeConnectionsCheck;
    private readonly Button _showDependenciesButton;

    public DeleteObjectGeneralPage(
        Localizer language,
        DeleteObjectModel model,
        Action<DeleteObjectRow> openErrorDetails,
        Action<DeleteObjectTarget> openDependencies)
    {
        _language = language;
        _model = model;
        _openErrorDetails = openErrorDetails;
        _openDependencies = openDependencies;

        Name = "DeleteObjectGeneralPage";
        RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto");
        RowSpacing = 8;

        var caption = new TextBlock { FontWeight = FontWeight.SemiBold };
        caption.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "DeleteObjectListLabel"));
        AddRow(this, caption, 0);

        var headerBar = BuildHeaderRow();
        _objectList = new ListBox
        {
            Name = "DeleteObjectList",
            SelectionMode = SelectionMode.Single,
            ItemsSource = _model.Rows,
            SelectedItem = _model.SelectedRow,
            ItemTemplate = new FuncDataTemplate<DeleteObjectRow>((row, _) => BuildObjectRowControl(row))
        };
        _objectList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "DeleteObjectListLabel"));
        _objectList.SelectionChanged += (_, _) =>
        {
            _model.SelectedRow = _objectList.SelectedItem as DeleteObjectRow;
            UpdateDependenciesButtonState();
        };

        var gridLayout = new Grid
        {
            Name = "DeleteObjectGrid",
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        AddRow(gridLayout, headerBar, 0);
        AddRow(gridLayout, _objectList, 1);

        var gridScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = gridLayout
        };

        var gridBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Child = gridScroll
        };
        gridBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        AddRow(this, gridBorder, 1);

        _deleteBackupHistoryCheck = new CheckBox
        {
            Name = "DeleteObjectDeleteBackupHistoryCheck",
            IsChecked = _model.Options.DeleteBackupHistory,
            IsVisible = _model.HasDatabaseTargets
        };
        _deleteBackupHistoryCheck.Bind(ContentControl.ContentProperty,
            LocExtension.Bind(_language, "DeleteObjectDeleteBackupHistory"));
        _deleteBackupHistoryCheck.Bind(AutomationProperties.NameProperty,
            LocExtension.Bind(_language, "DeleteObjectDeleteBackupHistory"));
        _deleteBackupHistoryCheck.IsCheckedChanged += (_, _) =>
        {
            _model.Options.DeleteBackupHistory = _deleteBackupHistoryCheck.IsChecked == true;
        };

        _closeConnectionsCheck = new CheckBox
        {
            Name = "DeleteObjectCloseConnectionsCheck",
            IsChecked = _model.Options.CloseExistingConnections,
            IsVisible = _model.HasDatabaseTargets
        };
        _closeConnectionsCheck.Bind(ContentControl.ContentProperty,
            LocExtension.Bind(_language, "DeleteObjectCloseConnections"));
        _closeConnectionsCheck.Bind(AutomationProperties.NameProperty,
            LocExtension.Bind(_language, "DeleteObjectCloseConnections"));
        _closeConnectionsCheck.IsCheckedChanged += (_, _) =>
        {
            _model.Options.CloseExistingConnections = _closeConnectionsCheck.IsChecked == true;
        };

        var dbOptionsPanel = new StackPanel
        {
            Name = "DeleteObjectDatabaseOptions",
            Spacing = 4,
            IsVisible = _model.HasDatabaseTargets,
            Children = { _deleteBackupHistoryCheck, _closeConnectionsCheck }
        };
        AddRow(this, dbOptionsPanel, 2);

        _showDependenciesButton = new Button
        {
            Name = "DeleteObjectShowDependencies",
            MinWidth = 140,
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _showDependenciesButton.Bind(ContentControl.ContentProperty,
            LocExtension.Bind(_language, "DeleteObjectShowDependencies"));
        _showDependenciesButton.Bind(AutomationProperties.NameProperty,
            LocExtension.Bind(_language, "DeleteObjectShowDependencies"));
        _showDependenciesButton.Click += (_, _) =>
        {
            if (_model.SelectedRow is { Target: { SupportsDependencies: true } target })
                _openDependencies(target);
        };
        UpdateDependenciesButtonState();
        AddRow(this, _showDependenciesButton, 3);
    }

    private void UpdateDependenciesButtonState()
    {
        _showDependenciesButton.IsVisible = _model.ShowDependenciesButtonVisible;
        _showDependenciesButton.IsEnabled = _model.CanShowDependencies;
    }

    private Control BuildHeaderRow()
    {
        var row = new Grid
        {
            ColumnDefinitions = CreateColumns(),
            ColumnSpacing = 8,
            Margin = new Thickness(8, 4)
        };
        AddHeaderCell(row, 0, "DeleteObjectColName");
        AddHeaderCell(row, 1, "DeleteObjectColType");
        AddHeaderCell(row, 2, "DeleteObjectColOwner");
        AddHeaderCell(row, 3, "DeleteObjectColStatus");
        AddHeaderCell(row, 4, "DeleteObjectColMessage");

        var border = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = row
        };
        border.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return border;
    }

    private void AddHeaderCell(Grid row, int column, string key)
    {
        var text = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        Grid.SetColumn(text, column);
        row.Children.Add(text);
    }

    private Control BuildObjectRowControl(DeleteObjectRow row)
    {
        var grid = new Grid
        {
            ColumnDefinitions = CreateColumns(),
            ColumnSpacing = 8,
            Margin = new Thickness(4, 2)
        };

        var nameText = new TextBlock
        {
            Name = "DeleteObjectRowName",
            Text = row.Target.Name,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var typeText = new TextBlock
        {
            Name = "DeleteObjectRowType",
            Text = _language[row.Target.ObjectTypeLabelKey],
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var ownerText = new TextBlock
        {
            Name = "DeleteObjectRowOwner",
            Text = row.Target.Owner,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var statusText = new TextBlock
        {
            Name = "DeleteObjectRowStatus",
            Text = FormatStatus(row.Status),
            VerticalAlignment = VerticalAlignment.Center
        };

        var messageLink = new HyperlinkButton
        {
            Name = "DeleteObjectRowMessageLink",
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = row.HasError
        };
        var messageLinkText = new TextBlock
        {
            Text = row.Message,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        messageLink.Content = messageLinkText;
        messageLink.Click += (_, _) => _openErrorDetails(row);

        var messagePlain = new TextBlock
        {
            Name = "DeleteObjectRowMessage",
            Text = row.HasError ? string.Empty : row.Message,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            IsVisible = !row.HasError
        };

        var messageHost = new Grid { Children = { messagePlain, messageLink } };

        void SyncRow()
        {
            statusText.Text = FormatStatus(row.Status);
            messageLink.IsVisible = row.HasError;
            messagePlain.IsVisible = !row.HasError;
            messageLinkText.Text = row.Message;
            messagePlain.Text = row.HasError ? string.Empty : row.Message;
            if (!string.IsNullOrEmpty(row.Message))
                ToolTip.SetTip(messageHost, row.Message);
            else
                ToolTip.SetTip(messageHost, null);
        }

        row.PropertyChanged += (_, _) => SyncRow();

        AddColumn(grid, nameText, 0);
        AddColumn(grid, typeText, 1);
        AddColumn(grid, ownerText, 2);
        AddColumn(grid, statusText, 3);
        AddColumn(grid, messageHost, 4);

        return grid;
    }

    private string FormatStatus(DeleteObjectRowStatus status) => status switch
    {
        DeleteObjectRowStatus.InProgress => _language["DeleteObjectStatusInProgress"],
        DeleteObjectRowStatus.Success => _language["DeleteObjectStatusSuccess"],
        DeleteObjectRowStatus.Error => _language["DeleteObjectStatusError"],
        _ => string.Empty
    };

    private static ColumnDefinitions CreateColumns() =>
        new($"{NameWidth},{TypeWidth},{OwnerWidth},{StatusWidth},{MessageWidth}");

    private static void AddRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    private static void AddColumn(Grid grid, Control control, int column)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}
