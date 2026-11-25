using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The SQL Editor toolbar's Available Databases drop-down (QE-005 §7, SH-004 §5 control 3).</summary>
internal sealed class AvailableDatabasesSelector : ComboBox
{
    private const double SelectorWidth = 240;
    private static readonly TimeSpan TypeAheadResetDelay = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _time;
    private QueryDocument? _document;
    private IReadOnlyList<string> _items = [];
    private bool _syncing;
    private bool _typingAhead;
    private string _typeAheadBuffer = string.Empty;
    private DateTimeOffset _lastTypeAheadAt = DateTimeOffset.MinValue;

    protected override Type StyleKeyOverride => typeof(ComboBox);

    /// <summary>Called when Enter or Esc completes keyboard interaction (QE-005 §7.6).</summary>
    public Action? ReturnFocusToEditor { get; set; }

    public AvailableDatabasesSelector(Localizer language, TimeProvider? timeProvider = null)
    {
        _time = timeProvider ?? TimeProvider.System;
        Name = "AvailableDatabases";
        Width = SelectorWidth;
        Height = 22;
        MinHeight = 22;
        Padding = new Thickness(6, 1);
        VerticalAlignment = VerticalAlignment.Center;
        IsEnabled = false;
        Classes.Add("availableDatabases");
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AvailableDatabases"));
        this.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "AvailableDatabases"));

        DropDownOpened += OnDropDownOpened;
        SelectionChanged += OnSelectionChanged;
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
        ResetTypeAhead();

        if (_document != null)
            _document.ConnectionChanged += OnDocumentConnectionChanged;

        SyncFromDocument();
    }

    /// <summary>Focuses the selector and opens its drop-down list (QE-007 §6).</summary>
    public void FocusAndOpen()
    {
        if (!IsEnabled)
            return;
        Focus();
        IsDropDownOpen = true;
    }

    private void OnDocumentConnectionChanged(object? sender, EventArgs e) => SyncFromDocument();

    private void OnDropDownOpened(object? sender, EventArgs e)
    {
        if (_document is { CanSelectDatabase: true } doc)
            _ = doc.RefreshAvailableDatabasesAsync();
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _typingAhead || _document == null)
            return;

        if (SelectedItem is not string chosen)
            return;

        if (string.Equals(chosen, _document.SelectedDatabase, StringComparison.Ordinal))
            return;

        if (!_document.CanSelectDatabase)
        {
            SyncFromDocument();
            return;
        }

        _ = _document.SelectDatabaseAsync(chosen);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ResetTypeAhead();
            IsDropDownOpen = false;
            SyncFromDocument();
            ReturnFocusToEditor?.Invoke();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            var chosen = SelectedItem as string;
            ResetTypeAhead();
            IsDropDownOpen = false;
            if (_document is { CanSelectDatabase: true } doc && !string.IsNullOrEmpty(chosen) &&
                !string.Equals(chosen, doc.SelectedDatabase, StringComparison.Ordinal))
            {
                _ = doc.SelectDatabaseAsync(chosen);
            }
            ReturnFocusToEditor?.Invoke();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (!IsEnabled || string.IsNullOrEmpty(e.Text) || e.Text.Any(char.IsControl))
        {
            base.OnTextInput(e);
            return;
        }

        var now = _time.GetUtcNow();
        if (now - _lastTypeAheadAt > TypeAheadResetDelay)
            _typeAheadBuffer = string.Empty;
        _lastTypeAheadAt = now;
        _typeAheadBuffer += e.Text;

        var index = AvailableDatabaseList.FindTypeAheadMatch(_items, _typeAheadBuffer);
        if (index < 0 && _typeAheadBuffer.Length > e.Text.Length)
        {
            _typeAheadBuffer = e.Text;
            index = AvailableDatabaseList.FindTypeAheadMatch(_items, _typeAheadBuffer);
        }

        if (index >= 0)
        {
            _typingAhead = true;
            try
            {
                SelectedItem = _items[index];
            }
            finally
            {
                _typingAhead = false;
            }
            e.Handled = true;
            return;
        }

        base.OnTextInput(e);
    }

    private void SyncFromDocument()
    {
        _syncing = true;
        try
        {
            if (_document == null || _document.Session == null)
            {
                _items = [];
                ItemsSource = _items;
                SelectedItem = null;
                IsEnabled = false;
                return;
            }

            IsEnabled = _document.CanSelectDatabase;
            var current = _document.SelectedDatabase;
            var next = _document.AvailableDatabases;
            if (!string.IsNullOrWhiteSpace(current) &&
                !next.Any(item => string.Equals(item, current, StringComparison.OrdinalIgnoreCase)))
            {
                next = AvailableDatabaseList.Normalize(next, current);
            }

            if (!_items.SequenceEqual(next, StringComparer.Ordinal))
            {
                _items = next;
                ItemsSource = _items;
            }

            SelectedItem = string.IsNullOrWhiteSpace(current)
                ? null
                : _items.FirstOrDefault(item => string.Equals(item, current, StringComparison.OrdinalIgnoreCase)) ?? current;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ResetTypeAhead()
    {
        _typeAheadBuffer = string.Empty;
        _lastTypeAheadAt = DateTimeOffset.MinValue;
    }
}
