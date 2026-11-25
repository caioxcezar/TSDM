using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Lower half of the query editor (QE-006): <c>Results</c> and <c>Messages</c> tabs at
/// the top left, the run status below. Grid mode stacks one <see cref="ResultGrid"/> per result
/// set in the Results tab; text mode shows one read-only text view there.</summary>
internal sealed class ResultsPane : DockPanel
{
    // Original icons: a 3×3 grid and a page with text lines, 12 px.
    private const string GridIcon = "M1,1 H11 V11 H1 Z M1,4.5 H11 M1,8 H11 M4.5,1 V11 M8,1 V11";
    private const string PageIcon = "M2,1 H8 L10,3 V11 H2 Z M4,5 H8 M4,7 H8 M4,9 H8";

    private readonly Localizer _language;
    private readonly Grid _grids = new() { Name = "ResultGrids" };
    private readonly List<ResultGrid> _gridList = [];
    private readonly StringBuilder _messages = new();
    private readonly StringBuilder _pendingText = new();
    private readonly List<(int FirstLine, int LineCount, int? EditorLine)> _pendingMessageErrors = [];
    private DispatcherOperation? _pendingFlush;
    private int _nextMessageLine = 1;

    public ResultsPane(Localizer language)
    {
        _language = language;
        Name = "ResultsPane";
        Messages = new MessageEditor();
        Messages.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryOutputName"));
        TextView = new TextEditor
        {
            Name = "ResultsText",
            IsReadOnly = true,
            ShowLineNumbers = false,
            WordWrap = false,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Classes = { "resultsText" }
        };
        TextView.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsTextName"));
        ResultsTab = new TabItem { Name = "ResultsTab", IsVisible = false };
        MessagesTab = new TabItem { Name = "MessagesTab", IsVisible = false, Content = Messages };
        ResultsTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsTab"));
        MessagesTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "MessagesTab"));
        Tabs = new TabControl
        {
            Name = "ResultTabs",
            TabStripPlacement = Avalonia.Controls.Dock.Top,
            Classes = { "resultTabs" },
            Items = { ResultsTab, MessagesTab }
        };
        Children.Add(Tabs);
        language.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == "Item[]")
                UpdateHeaders();
        };
        UpdateHeaders();
    }

    public TabControl Tabs { get; }
    public TabItem ResultsTab { get; }
    public TabItem MessagesTab { get; }
    public MessageEditor Messages { get; }
    public TextEditor TextView { get; }

    /// <summary>Grids of the current grid-mode run, top to bottom.</summary>
    public IReadOnlyList<ResultGrid> Grids => _gridList;

    /// <summary>"Display JSON in text columns as Hyperlink" for grids added from now on
    /// (RS-001 §5; QE-008 Grid "JSON as link").</summary>
    public bool JsonInTextAsLink { get; set; } = SettingsStore.DisplayJsonAsHyperlink.DefaultValue;

    /// <summary>Raised when the user opens a hyperlink cell of any grid (RS-001 §5).</summary>
    public event EventHandler<CellLinkRequest>? LinkActivated;

    /// <summary>Destination the shown results were produced with.</summary>
    public ResultDestination Destination { get; private set; } = ResultDestination.Grid;

    /// <summary>Text of the Messages tab, including output not yet flushed to the view.</summary>
    public string MessagesText => _messages.ToString();

    /// <summary>Text of the text-mode view, including output not yet flushed.</summary>
    public string ResultsText => TextView.Text + _pendingText;

    /// <summary>Clears the previous run's output and prepares the Results tab for
    /// <paramref name="destination"/> (QE-006 §7 Clearing). Grid stores are deleted.</summary>
    public void Clear(ResultDestination destination)
    {
        Destination = destination;
        DiscardPendingText();
        DiscardGrids();
        _messages.Clear();
        Messages.ClearMessages();
        _nextMessageLine = 1;
        TextView.Text = string.Empty;
        ResultsTab.Content = destination == ResultDestination.Text ? TextView : _grids;
        UpdateHeaders();
    }

    /// <summary>Adds a grid below the existing ones. Grids share the tab height equally; the
    /// stacking rule with splitters is RS-001/R-05.</summary>
    public ResultGrid AddGrid(IReadOnlyList<string> columns, IReadOnlyList<string> types, ResultRowStore store)
    {
        var grid = new ResultGrid(_language, columns, store, types, JsonInTextAsLink);
        grid.LinkActivated += (_, request) => LinkActivated?.Invoke(this, request);
        Grid.SetRow(grid, _gridList.Count);
        _grids.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        _grids.Children.Add(grid);
        _gridList.Add(grid);
        return grid;
    }

    public void RefreshGrids()
    {
        foreach (var grid in _gridList)
            grid.Refresh();
    }

    public void AppendMessage(string line, bool isError = false, int? editorLine = null, bool separate = false,
        bool surroundWithBlankLines = false)
    {
        bool endsWithBlankLine = _messages.Length >= 2 && _messages[^2] == '\n';
        if ((surroundWithBlankLines || (separate && _messages.Length > 0)) && !endsWithBlankLine)
        {
            _messages.Append('\n');
            _nextMessageLine++;
        }
        line = line.ReplaceLineEndings("\n");
        int lineCount = 1 + line.AsSpan().Count('\n');
        if (isError)
            _pendingMessageErrors.Add((_nextMessageLine, lineCount, editorLine));
        _nextMessageLine += lineCount;
        _messages.Append(line).Append('\n');
        if (surroundWithBlankLines)
        {
            _messages.Append('\n');
            _nextMessageLine++;
        }
        ScheduleTextFlush();
    }

    public void AppendText(string text)
    {
        _pendingText.Append(text);
        ScheduleTextFlush();
    }

    /// <summary>Writes pending messages and text results to the views.</summary>
    public void FlushTextOutput()
    {
        CancelTextFlush();
        PublishTextOutput();
    }

    /// <summary>Discards text and error highlights that have not reached the views.</summary>
    public void DiscardPendingText()
    {
        CancelTextFlush();
        _messages.Length = Messages.Document.TextLength;
        _nextMessageLine = Messages.Document.LineCount;
        _pendingMessageErrors.Clear();
        _pendingText.Clear();
    }

    public void ShowTabs(ResultTabLayout layout)
    {
        ResultsTab.IsVisible = layout.Visible.HasFlag(ResultTab.Results);
        MessagesTab.IsVisible = layout.Visible.HasFlag(ResultTab.Messages);
        Tabs.SelectedItem = layout.Active == ResultTab.Results ? ResultsTab : MessagesTab;
    }

    public bool SelectAdjacentTab(int delta)
    {
        var visible = Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible).ToArray();
        if (visible.Length < 2)
            return false;

        var currentIndex = Array.IndexOf(visible, Tabs.SelectedItem as TabItem);
        var nextIndex = currentIndex < 0 ? 0 : (currentIndex + delta + visible.Length) % visible.Length;
        Tabs.SelectedItem = visible[nextIndex];
        return true;
    }

    public bool FocusActiveTabContent()
    {
        if (!IsVisible)
            return false;

        if (Tabs.SelectedItem == ResultsTab)
        {
            if (Destination == ResultDestination.Text)
                return TextView.TextArea.Focus();
            if (_gridList.FirstOrDefault() is { } grid)
                return grid.Surface.Focus();
        }
        else if (Tabs.SelectedItem == MessagesTab)
        {
            return Messages.TextArea.Focus();
        }

        return Tabs.Focus();
    }

    /// <summary>Deletes the grids' row stores when the editor closes.</summary>
    public void Close()
    {
        DiscardPendingText();
        DiscardGrids();
        _messages.Clear();
    }

    private void DiscardGrids()
    {
        foreach (var grid in _gridList)
            grid.Dispose();
        _gridList.Clear();
        _grids.Children.Clear();
        _grids.RowDefinitions.Clear();
    }

    private void ScheduleTextFlush() => _pendingFlush ??= Dispatcher.UIThread.InvokeAsync(() =>
    {
        _pendingFlush = null;
        PublishTextOutput();
    }, DispatcherPriority.Background);

    private void CancelTextFlush()
    {
        _pendingFlush?.Abort();
        _pendingFlush = null;
    }

    private void PublishTextOutput()
    {
        foreach (var (firstLine, lineCount, editorLine) in _pendingMessageErrors)
            Messages.MarkError(firstLine, lineCount, editorLine);
        _pendingMessageErrors.Clear();
        var document = Messages.Document;
        if (document.TextLength < _messages.Length)
            document.Insert(document.TextLength, _messages.ToString(document.TextLength,
                _messages.Length - document.TextLength));
        if (_pendingText.Length == 0)
            return;
        TextView.Document.Insert(TextView.Document.TextLength, _pendingText.ToString());
        _pendingText.Clear();
    }

    private void UpdateHeaders()
    {
        ResultsTab.Header = Header(Destination == ResultDestination.Text ? PageIcon : GridIcon, "ResultsTab");
        MessagesTab.Header = Header(PageIcon, "MessagesTab");
    }

    private StackPanel Header(string icon, string key) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        Children =
        {
            new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(icon),
                Width = 12,
                Height = 12,
                StrokeThickness = 1,
                Classes = { "resultTabIcon" }
            },
            new TextBlock { Text = _language[key], VerticalAlignment = VerticalAlignment.Center }
        }
    };
}
