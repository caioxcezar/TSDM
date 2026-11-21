using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-001 §4 layout: editor pane on top, results pane below a splitter.</summary>
internal sealed class QueryDocumentView : Grid
{
    // G-Q1-RESULT-LEFT: editor ≈ 45 %, results ≈ 55 % after the first execution.
    private const double DefaultEditorShare = 45;
    private const double DefaultResultsShare = 55;

    private GridLength _editorHeight = new(DefaultEditorShare, GridUnitType.Star);
    private GridLength _resultsHeight = new(DefaultResultsShare, GridUnitType.Star);

    public QueryDocumentView(Localizer language, SettingsStore? settings = null)
    {
        Editor = new SqlEditor(language, settings);
        RowDefinitions = new RowDefinitions("*,Auto,0");
        Splitter = new GridSplitter
        {
            Height = 4,
            ResizeDirection = GridResizeDirection.Rows,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsVisible = false
        };
        ResultsPane = new ResultsPane(language) { IsVisible = false };

        SetRow(Splitter, 1);
        SetRow(ResultsPane, 2);
        Children.Add(Editor);
        Children.Add(Splitter);
        Children.Add(ResultsPane);
    }

    public SqlEditor Editor { get; }
    public GridSplitter Splitter { get; }
    public ResultsPane ResultsPane { get; }
    public MessageEditor Output => ResultsPane.Messages;
    public TextBlock Status => ResultsPane.Status;

    public bool ResultsVisible
    {
        get => ResultsPane.IsVisible;
        set
        {
            if (value == ResultsPane.IsVisible)
                return;
            if (value)
            {
                RowDefinitions[0].Height = _editorHeight;
                RowDefinitions[2].Height = _resultsHeight;
            }
            else
            {
                _editorHeight = RowDefinitions[0].Height;
                _resultsHeight = RowDefinitions[2].Height;
                RowDefinitions[0].Height = GridLength.Star;
                RowDefinitions[2].Height = new GridLength(0);
            }
            ResultsPane.IsVisible = Splitter.IsVisible = value;
        }
    }
}
