namespace Tsdm.Core;

/// <summary>Where an execution's result sets go (QE-006 §7 Destination).</summary>
public enum ResultDestination
{
    Grid,
    Text,
    File
}

/// <summary>Tabs of the results pane, in their left-to-right order (QE-006 §4).</summary>
[Flags]
public enum ResultTab
{
    None = 0,
    Results = 1,
    Messages = 2
}

/// <summary>Stage of the execution shown in the results pane.</summary>
public enum ResultRunState
{
    Executing,
    Succeeded,
    Failed,
    Canceled
}

/// <summary>The tabs shown and the tab selected in the results pane.</summary>
public readonly record struct ResultTabLayout(ResultTab Visible, ResultTab Active);

/// <summary>Which results-pane tabs are shown and which one is active (QE-006 §5 and §7,
/// "Which tab is active after a run").</summary>
public static class ResultTabs
{
    /// <param name="destination">Destination the run was started with.</param>
    /// <param name="state">Where the run is.</param>
    /// <param name="resultSets">Result sets received so far.</param>
    /// <param name="separateMessages">The Results to Text option "Display results in a
    /// separate tab" (QE-008); off by default.</param>
    public static ResultTabLayout For(ResultDestination destination, ResultRunState state, int resultSets,
        bool separateMessages = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(resultSets);
        return destination switch
        {
            // Text mode: Results is the only tab unless messages are separated.
            ResultDestination.Text => new(
                separateMessages ? ResultTab.Results | ResultTab.Messages : ResultTab.Results,
                ResultTab.Results),
            // File mode: result sets go to the file and the pane shows only messages.
            ResultDestination.File => new(ResultTab.Messages, ResultTab.Messages),
            // Grid mode: Messages is shown from the start; Results appears with the first
            // result set and is selected only after a run that completed without errors.
            _ => new(
                resultSets > 0 ? ResultTab.Results | ResultTab.Messages : ResultTab.Messages,
                state == ResultRunState.Succeeded && resultSets > 0 ? ResultTab.Results : ResultTab.Messages)
        };
    }
}
