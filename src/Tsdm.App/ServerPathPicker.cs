using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record ServerFileFilter(string Label, string Pattern);

/// <summary>A modal picker for directories or files on the connected server.</summary>
internal sealed class ServerPathPicker : Window
{
    private readonly Localizer _language;
    private readonly ServerPath _location;
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<ServerFileSystemEntry>?>> _listDirectory;
    private readonly TreeView _folders;
    private readonly FolderItem _root;
    private readonly TextBlock _status;
    private readonly TextBox _path;
    private readonly Button _ok;
    private readonly ListBox? _files;
    private readonly ComboBox? _filter;
    private readonly TextBox? _name;
    private readonly SemaphoreSlim _loadGate = new(1);
    private CancellationToken _token;
    private bool _initializing = true;

    public ServerPathPicker(
        Localizer language,
        string server,
        ServerPath location,
        Func<string, CancellationToken, Task<IReadOnlyList<ServerFileSystemEntry>?>> listDirectory,
        IReadOnlyList<ServerFileFilter>? fileFilters = null)
    {
        _language = language;
        _location = location;
        _listDirectory = listDirectory;
        var pickFile = fileFilters is not null;
        Title = language.Format(pickFile ? "ServerPathLocateFile" : "ServerPathLocateFolder", server);
        Width = pickFile ? 690 : 480;
        Height = 430;
        MinWidth = pickFile ? 550 : 360;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _path = new TextBox { Name = "ServerPathSelectedPath", IsReadOnly = true, FlowDirection = FlowDirection.LeftToRight };
        _root = new FolderItem(location.Root, location.Root);
        _folders = new TreeView { Name = "ServerPathFolders", IsEnabled = false, Items = { _root } };
        AutomationProperties.SetName(_folders, language["ServerPathFolderPrompt"]);
        _folders.AddHandler(TreeViewItem.ExpandedEvent, async (_, args) =>
        {
            if (!_initializing && args.Source is FolderItem folder)
                await LoadAsync(folder);
        });
        _folders.SelectionChanged += async (_, _) =>
        {
            var folder = _folders.SelectedItem as FolderItem;
            _path.Text = folder?.Path;
            if (_name is not null)
            {
                _name.Text = string.Empty;
                UpdateFiles();
                if (!_initializing && folder is not null)
                    await LoadAsync(folder);
            }

            UpdateAccept();
        };

        _status = new TextBlock { Name = "ServerPathStatus", TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _ok = new Button { Name = "ServerPathOk", Content = language["DialogOk"], IsDefault = true, IsEnabled = false, MinWidth = 76 };
        _ok.Click += (_, _) => Close(SelectedPath());
        var cancel = new Button { Name = "ServerPathCancel", Content = language["DialogCancel"], IsCancel = true, MinWidth = 76 };
        cancel.Click += (_, _) => Close();

        var listing = new Grid { Children = { Outline(_folders) } };
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, RowSpacing = 8 };
        AddField(fields, 0, "ServerPathSelectedPath", _path);
        if (fileFilters is not null)
        {
            _files = new ListBox { Name = "ServerPathFiles" };
            AutomationProperties.SetName(_files, language["ServerPathFiles"]);
            _files.SelectionChanged += (_, _) =>
            {
                if (_files.SelectedItem is string file)
                    _name!.Text = file;
            };
            listing.ColumnDefinitions = new ColumnDefinitions("*,*");
            listing.ColumnSpacing = 8;
            var fileList = Outline(_files);
            Grid.SetColumn(fileList, 1);
            listing.Children.Add(fileList);

            ServerFileFilter[] choices = [.. fileFilters, new(language["ServerPathAllFiles"], "*")];
            _filter = new ComboBox
            {
                Name = "ServerPathFileFilter",
                ItemsSource = choices,
                DisplayMemberBinding = new Avalonia.Data.Binding(nameof(ServerFileFilter.Label)),
                SelectedIndex = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            _filter.SelectionChanged += (_, _) => UpdateFiles();
            _name = new TextBox { Name = "ServerPathFileName", FlowDirection = FlowDirection.LeftToRight };
            _name.TextChanged += (_, _) => UpdateAccept();
            AddField(fields, 1, "ServerPathFileName", _name);
            AddField(fields, 2, "ServerPathFileType", _filter);
        }

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { _ok, cancel }
        };
        var layout = new Grid
        {
            Margin = new Thickness(14),
            RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto"),
            RowSpacing = 8
        };
        AddRow(layout, new TextBlock { Text = language["ServerPathFolderPrompt"] }, 0);
        AddRow(layout, listing, 1);
        AddRow(layout, _status, 2);
        AddRow(layout, fields, 3);
        AddRow(layout, footer, 4);
        Content = layout;
    }

    public async Task<string?> PickAsync(Window owner, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _token = lifetime.Token;
        Closed += (_, _) => lifetime.Cancel();
        using var registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible)
                Close();
        }));
        RequestedThemeVariant = owner.ActualThemeVariant;
        FlowDirection = owner.FlowDirection;
        var result = ShowDialog<string?>(owner);
        try
        {
            await InitializeAsync();
            return await result;
        }
        finally
        {
            if (IsVisible)
                Close();
            // The task dialog may reuse its connection as soon as the picker returns.
            await _loadGate.WaitAsync();
            _loadGate.Release();
            _loadGate.Dispose();
        }
    }

    private async Task InitializeAsync()
    {
        var folder = _root;
        foreach (var component in _location.Components)
        {
            await LoadAsync(folder);
            if (_token.IsCancellationRequested)
                return;
            var child = folder.Items.OfType<FolderItem>()
                .FirstOrDefault(item => _location.NameComparer.Equals(item.Header as string, component));
            if (child is null)
                break;

            folder.IsExpanded = true;
            folder = child;
        }

        await LoadAsync(folder);
        if (_token.IsCancellationRequested)
            return;
        folder.IsExpanded = true;
        _folders.SelectedItem = folder;
        _folders.IsEnabled = true;
        _initializing = false;
        UpdateAccept();
    }

    private async Task LoadAsync(FolderItem folder)
    {
        try
        {
            await _loadGate.WaitAsync(_token);
            try
            {
                if (folder.Entries is not null)
                    return;

                _status.Text = _language["ServerPathLoading"];
                var entries = await _listDirectory(folder.Path, _token);
                _token.ThrowIfCancellationRequested();
                _status.Text = entries is null ? _language["ServerPathUnavailable"] : string.Empty;
                if (entries is null)
                    return;

                folder.Entries = entries.Where(e => _location.IsEntryName(e.Name))
                    .OrderBy(e => e.Name, _location.NameComparer).ToArray();
                folder.Items.Clear();
                foreach (var entry in folder.Entries.Where(e => e.IsDirectory))
                    folder.Items.Add(new FolderItem(entry.Name, _location.Append(folder.Path, entry.Name)));

                if (ReferenceEquals(folder, _folders.SelectedItem))
                    UpdateFiles();
                UpdateAccept();
            }
            finally
            {
                _loadGate.Release();
            }
        }
        catch (OperationCanceledException) when (_token.IsCancellationRequested)
        {
        }
        catch (Exception) when (!_token.IsCancellationRequested)
        {
            // A broken session must not escape an event handler; the path can still be typed.
            _status.Text = _language["ServerPathUnavailable"];
        }
    }

    private void UpdateFiles()
    {
        if (_files is null || _filter?.SelectedItem is not ServerFileFilter filter)
            return;

        var entries = (_folders.SelectedItem as FolderItem)?.Entries ?? [];
        _files.ItemsSource = entries.Where(e => !e.IsDirectory && _location.Matches(filter.Pattern, e.Name))
            .Select(e => e.Name).ToArray();
    }

    private string? SelectedPath()
    {
        if (_initializing || _root.Entries is null || _folders.SelectedItem is not FolderItem folder)
            return null;

        if (_name is null)
            return folder.Path;

        return _name.Text is { } name && _location.IsEntryName(name)
            ? _location.Append(folder.Path, name)
            : null;
    }

    private void UpdateAccept() => _ok.IsEnabled = SelectedPath() is not null;

    private void AddField(Grid grid, int row, string labelKey, Control control)
    {
        var label = _language[labelKey];
        AutomationProperties.SetName(control, label);
        AddRow(grid, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, row);
        Grid.SetColumn(control, 1);
        AddRow(grid, control, row);
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
    }

    private static void AddRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    private static Border Outline(Control control)
    {
        var border = new Border { Child = control, BorderThickness = new Thickness(1) };
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return border;
    }

    private sealed class FolderItem : TreeViewItem
    {
        public FolderItem(string name, string path)
        {
            Header = name;
            Path = path;
            Items.Add(new TreeViewItem { IsVisible = false }); // Keep the expander until the first listing.
        }

        public string Path { get; }
        public IReadOnlyList<ServerFileSystemEntry>? Entries { get; set; }

        // Without this the subclass gets no control theme and renders nothing.
        protected override Type StyleKeyOverride => typeof(TreeViewItem);
    }
}
