using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The SQL Editor toolbar's Available Databases drop-down (QE-005 §7, SH-004 §5 control 3).</summary>
internal sealed class AvailableDatabasesSelector : ComboBox
{
    private const double SelectorWidth = 240;
    private readonly Localizer _language;
    private readonly ProgressBar _loadingBar;
    private QueryDocument? _document;
    private IReadOnlyList<string> _items = [];
    private bool _syncing;
    private bool _matchingComboBoxText;
    private TextBox? _input;
    private string? _prefix;

    protected override Type StyleKeyOverride => typeof(ComboBox);

    /// <summary>Called when Enter or Esc completes keyboard interaction (QE-005 §7.6).</summary>
    public Action? ReturnFocusToEditor { get; set; }

    public AvailableDatabasesSelector(Localizer language)
    {
        _language = language;
        Name = "AvailableDatabases";
        Width = SelectorWidth;
        Height = 22;
        MinHeight = 22;
        Padding = new Thickness(6, 1);
        VerticalAlignment = VerticalAlignment.Center;
        IsEnabled = false;
        IsEditable = true;
        IsTextSearchEnabled = false;
        Classes.Add("availableDatabases");
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AvailableDatabases"));
        this.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "AvailableDatabases"));

        // QE-005 §7.1 †: thin indeterminate bar along the bottom edge while the list is fetched.
        _loadingBar = new ProgressBar
        {
            Name = "AvailableDatabasesLoading",
            IsIndeterminate = true,
            IsVisible = false,
            IsHitTestVisible = false,
            Focusable = false,
            Height = 2,
            MinHeight = 0,
            MinWidth = 0,
            Margin = new Thickness(1, 0, 1, 1),
            CornerRadius = new CornerRadius(0),
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _loadingBar.Classes.Add("availableDatabasesLoading");
        _loadingBar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AvailableDatabasesLoading"));

        DropDownOpened += OnDropDownOpened;
        SelectionChanged += OnSelectionChanged;
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    public void Bind(QueryDocument? document)
    {
        if (ReferenceEquals(_document, document))
        {
            SyncFromDocument();
            return;
        }

        if (_document != null)
            _document.ConnectionChanged -= OnDocumentConnectionChanged;

        _document = document;
        _prefix = null;

        if (_document != null)
            _document.ConnectionChanged += OnDocumentConnectionChanged;

        SyncFromDocument();
    }

    /// <summary>The loading bar shown while the database list is fetched (QE-005 §7.1 †).</summary>
    internal ProgressBar LoadingBar => _loadingBar;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_input is { } previous)
        {
            previous.GotFocus -= OnInputGotFocus;
            previous.LostFocus -= OnInputLostFocus;
            previous.TextChanging -= OnInputTextChanging;
            previous.TextChanged -= OnInputTextChanged;
        }

        base.OnApplyTemplate(e);
        _input = e.NameScope.Find<TextBox>("PART_EditableTextBox");
        if (_input is { } input)
        {
            input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "AvailableDatabases"));
            input.GotFocus += OnInputGotFocus;
            input.LostFocus += OnInputLostFocus;
            input.TextChanging += OnInputTextChanging;
            input.TextChanged += OnInputTextChanged;
        }

        (_loadingBar.Parent as Panel)?.Children.Remove(_loadingBar);
        // Overlay the bar on the template's root panel (the one hosting the popup), across all columns.
        if (e.NameScope.Find<Popup>("PART_Popup")?.Parent is not Panel root)
            return;
        if (root is Grid grid)
            Grid.SetColumnSpan(_loadingBar, Math.Max(1, grid.ColumnDefinitions.Count));
        root.Children.Add(_loadingBar);
    }

    /// <summary>Focuses the selector and opens its drop-down list (QE-007 §6).</summary>
    public void FocusAndOpen()
    {
        if (!IsEnabled)
            return;
        Focus();
        IsDropDownOpen = true;
    }

    public void FocusInput()
    {
        if (IsEnabled && _input is { } input && input.Focus(NavigationMethod.Tab))
            input.SelectAll();
    }

    // The window routes F4 to Properties everywhere else.
    public bool TryToggleDropDown(KeyEventArgs e)
    {
        if (!IsEnabled || !IsKeyboardFocusWithin ||
            (e.Key, e.KeyModifiers) is not ((Key.F4, KeyModifiers.None) or (Key.Down, KeyModifiers.Alt)))
            return false;

        IsDropDownOpen = !IsDropDownOpen;
        return true;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        // Redirect tab and programmatic focus to the input while letting popup items keep
        // focus. A pointer press on the arrow focuses the combo box until the list opens.
        if (ReferenceEquals(e.Source, this) && e.NavigationMethod != NavigationMethod.Pointer)
            _input?.Focus(e.NavigationMethod, e.KeyModifiers);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property != TextProperty)
        {
            base.OnPropertyChanged(change);
            return;
        }

        // The editable ComboBox changes SelectedItem when its text happens to match an item.
        // Only list selection and explicit commits should switch the session database.
        var wasMatching = _matchingComboBoxText;
        _matchingComboBoxText = true;
        try
        {
            base.OnPropertyChanged(change);
        }
        finally
        {
            _matchingComboBoxText = wasMatching;
        }
    }

    private void OnDocumentConnectionChanged(object? sender, EventArgs e) => SyncFromDocument();

    private void OnInputGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is not TextBox input)
            return;

        if (e.NavigationMethod == NavigationMethod.Pointer)
        {
            // The TextBox positions its caret during the same pointer press.
            Dispatcher.UIThread.Post(() =>
            {
                if (input.IsFocused && !IsDropDownOpen && _prefix == null)
                    input.SelectAll();
            }, DispatcherPriority.Input);
        }

        // Popup dismissal and modal focus restoration do not initiate a new request.
        if (e.NavigationMethod != NavigationMethod.Unspecified)
            RefreshList();
    }

    private void OnInputLostFocus(object? sender, FocusChangedEventArgs e)
    {
        if (!IsDropDownOpen && _prefix != null)
            RevertInput();
    }

    private void OnDropDownOpened(object? sender, EventArgs e)
    {
        RevertInput();
        RefreshList();
    }

    private void RefreshList()
    {
        if (_document is { CanSelectDatabase: true } doc)
            _ = doc.RefreshAvailableDatabasesAsync();
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && !_matchingComboBoxText && SelectedItem is string chosen)
            Commit(chosen);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || !IsEnabled)
            return;

        switch (e.Key)
        {
            case Key.Escape:
                IsDropDownOpen = false;
                RevertInput();
                ReturnFocusToEditor?.Invoke();
                e.Handled = true;
                break;
            case Key.Enter:
                var chosen = IsDropDownOpen && e.Source is Visual source &&
                    source.FindAncestorOfType<ComboBoxItem>(includeSelf: true)?.Content is string item
                    ? item
                    : FindMatch(_prefix ?? Text ?? string.Empty);
                IsDropDownOpen = false;
                Commit(chosen);
                ReturnFocusToEditor?.Invoke();
                e.Handled = true;
                break;
            case Key.Back when _input is { IsFocused: true } input && _prefix is { } prefix &&
                input.SelectionStart == prefix.Length && input.SelectionEnd == input.Text?.Length &&
                input.SelectionStart < input.SelectionEnd:
                // Strip the suggestion first, then let TextBox delete from the typed prefix.
                SetInput(prefix, prefix.Length);
                break;
        }
    }

    private void OnInputTextChanging(object? sender, TextChangingEventArgs e)
    {
        if (!_syncing && !IsDropDownOpen && _input is { IsFocused: true } input)
            _prefix = input.Text ?? string.Empty;
    }

    private void OnInputTextChanged(object? sender, TextChangedEventArgs e)
    {
        // TextChanged runs after TextBox has positioned the caret for the edit.
        if (_input is { IsFocused: true } input && _prefix is { } prefix &&
            input.Text == prefix && input.CaretIndex == prefix.Length)
            CompletePrefix(prefix);
    }

    private string? FindMatch(string prefix)
    {
        var index = AvailableDatabaseList.FindTypeAheadMatch(_items, prefix);
        return index < 0 ? null : _items[index];
    }

    private void CompletePrefix(string prefix)
    {
        var match = FindMatch(prefix);
        SetInput(match == null ? prefix : prefix + match[prefix.Length..], prefix.Length);
    }

    private void SetInput(string text, int caret)
    {
        var wasSyncing = _syncing;
        _syncing = true;
        try
        {
            Text = text;
            if (_input is { } input)
            {
                input.CaretIndex = caret;
                input.SelectionStart = caret;
                input.SelectionEnd = text.Length;
            }
        }
        finally
        {
            _syncing = wasSyncing;
        }
    }

    private void RevertInput()
    {
        _prefix = null;
        SyncFromDocument();
    }

    private void Commit(string? chosen)
    {
        _prefix = null;
        if (_document is { CanSelectDatabase: true } doc && chosen != null &&
            !string.Equals(chosen, doc.SelectedDatabase, StringComparison.Ordinal))
            _ = doc.SelectDatabaseAsync(chosen);
        else
            SyncFromDocument();
    }

    private void SyncFromDocument()
    {
        _syncing = true;
        try
        {
            _loadingBar.IsVisible = _document?.IsLoadingDatabases == true;
            IsEnabled = _document?.CanSelectDatabase == true;
            if (!IsEnabled)
                _prefix = null;

            var current = _document?.SelectedDatabase;
            var next = _document?.AvailableDatabases ?? [];
            if (!string.IsNullOrWhiteSpace(current) &&
                !next.Any(item => string.Equals(item, current, StringComparison.OrdinalIgnoreCase)))
            {
                next = AvailableDatabaseList.Normalize(next, current);
            }

            var itemsChanged = !_items.SequenceEqual(next, StringComparer.Ordinal);
            if (itemsChanged)
            {
                _items = next;
                ItemsSource = _items;
            }

            if (_prefix is { } prefix)
            {
                if (itemsChanged)
                    CompletePrefix(prefix);
                return;
            }

            SelectedItem = _items.FirstOrDefault(item => string.Equals(item, current, StringComparison.OrdinalIgnoreCase));
            Text = current ?? string.Empty;
        }
        finally
        {
            _syncing = false;
        }
    }
}
