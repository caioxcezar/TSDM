using System.Collections;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Read-only grid for one result set: a header row, numbered rows and cells read on
/// demand from the result set's <see cref="ResultRowStore"/> (QE-006 §7 Memory protection).
/// Rows are realized only while visible. Rows appended to the store appear on
/// <see cref="Refresh"/>. The full grid (selection, sizing, cell rendering) is RS-001.</summary>
internal sealed class ResultGrid : DockPanel, IDisposable
{
    // RS-001 §4: about 260 px at most; RS-001 owns the value-based fit.
    private const double MaxColumnWidth = 260;
    private const double MinColumnWidth = 40;
    private const double CharacterWidth = 7;
    private const double CellPadding = 12;
    private const double RowHeaderWidth = 48;
    private const double RowHeight = 19;
    // RS-001 §4 Initial column width: the widest value among the first rows.
    private const int FitRows = 100;

    private readonly RowList _rows;
    private readonly double[] _widths;
    private readonly StackPanel _header = new() { Orientation = Orientation.Horizontal };
    private bool _fitted;

    public ResultGrid(Localizer language, IReadOnlyList<string> columns, ResultRowStore store)
    {
        Store = store;
        Columns = columns;
        Classes.Add("resultsGrid");
        _rows = new RowList(store);
        _widths = [.. columns.Select(name => Fit(name.Length))];

        var header = _header;
        header.Children.Add(Cell(string.Empty, RowHeaderWidth, "gridRowHeader"));
        for (int i = 0; i < columns.Count; i++)
            header.Children.Add(Cell(columns[i], _widths[i], "gridColumnHeader"));
        var rows = new ListBox
        {
            Name = "ResultRows",
            ItemsSource = _rows,
            ItemTemplate = new FuncDataTemplate<int>((_, _) => new RowView(this), supportsRecycling: true),
            Classes = { "resultRows" }
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
        rows.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsGridName"));
        var content = new DockPanel();
        SetDock(header, Avalonia.Controls.Dock.Top);
        content.Children.Add(header);
        content.Children.Add(rows);
        Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content
        });
        Rows = rows;
    }

    public ResultRowStore Store { get; }

    public IReadOnlyList<string> Columns { get; }

    public ListBox Rows { get; }

    /// <summary>Rows the grid shows; rows still in the store but not yet refreshed are not counted.</summary>
    public int RowCount => _rows.Count;

    /// <summary>Shows rows appended to the store since the last refresh.</summary>
    public void Refresh()
    {
        if (!_fitted && Store.Count > 0)
            FitColumns();
        _rows.Refresh();
    }

    /// <summary>Widens columns to the values of the first rows before any row is shown.
    /// Width is estimated from character counts; RS-001 measures text.</summary>
    private void FitColumns()
    {
        _fitted = true;
        int rows = Math.Min(Store.Count, FitRows);
        for (int row = 0; row < rows; row++)
        {
            var cells = Store.Read(row);
            for (int i = 0; i < cells.Count; i++)
                _widths[i] = Math.Max(_widths[i], Fit((cells[i] ?? "NULL").Length));
        }
        for (int i = 0; i < _widths.Length; i++)
            _header.Children[i + 1].Width = _widths[i];
    }

    private static double Fit(int characters) =>
        Math.Clamp(characters * CharacterWidth + CellPadding, MinColumnWidth, MaxColumnWidth);

    public void Dispose() => Store.Dispose();

    private static Border Cell(string text, double width, string style) => new()
    {
        Width = width,
        Height = RowHeight,
        Classes = { "gridCell", style },
        Child = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
    };

    /// <summary>One realized row; recycled while scrolling.</summary>
    private sealed class RowView : StackPanel
    {
        private readonly ResultGrid _grid;

        public RowView(ResultGrid grid)
        {
            _grid = grid;
            Orientation = Orientation.Horizontal;
            Children.Add(Cell(string.Empty, RowHeaderWidth, "gridRowHeader"));
            foreach (var width in grid._widths)
                Children.Add(Cell(string.Empty, width, "gridValue"));
        }

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);
            if (DataContext is not int row)
                return;
            SetText(0, (row + 1).ToString(System.Globalization.CultureInfo.CurrentCulture));
            var cells = _grid.Store.Read(row);
            for (int i = 0; i < cells.Count; i++)
                SetText(i + 1, cells[i] ?? "NULL");
        }

        private void SetText(int index, string text) =>
            ((TextBlock)((Border)Children[index]).Child!).Text = text;
    }

    /// <summary>Row numbers 0 … n-1 of the store, grown by <see cref="Refresh"/>.</summary>
    private sealed class RowList(ResultRowStore store) : IList, IReadOnlyList<int>, INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public int Count { get; private set; }

        public void Refresh()
        {
            int start = Count;
            int end = store.Count;
            if (end <= start)
                return;
            Count = end;
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                NotifyCollectionChangedAction.Add, Enumerable.Range(start, end - start).ToList(), start));
        }

        public int this[int index] => (uint)index < (uint)Count ? index : throw new ArgumentOutOfRangeException(nameof(index));

        object? IList.this[int index]
        {
            get => this[index];
            set => throw new NotSupportedException();
        }

        public bool IsFixedSize => false;
        public bool IsReadOnly => true;
        public bool IsSynchronized => false;
        public object SyncRoot => this;

        public IEnumerator<int> GetEnumerator() => Enumerable.Range(0, Count).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool Contains(object? value) => value is int row && (uint)row < (uint)Count;
        public int IndexOf(object? value) => Contains(value) ? (int)value! : -1;
        public void CopyTo(Array array, int index)
        {
            for (int row = 0; row < Count; row++)
                array.SetValue(row, index + row);
        }
        public int Add(object? value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException();
        public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }
}
