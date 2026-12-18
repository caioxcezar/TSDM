using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class KeyBindingsTests
{
    [Fact]
    public void SH007_KeyStrokeAndKeyChordParseAndFormatCanonically()
    {
        Assert.Equal("F5", KeyChord.Parse("f5").Format());
        Assert.Equal("Ctrl+K", KeyStroke.Parse("control+k").Format());
        Assert.Equal("Ctrl+Shift+U", KeyStroke.Parse("Shift+Ctrl+u").Format());
        Assert.Equal("Alt+Pause", KeyStroke.Parse("Alt+Break").Format());
        Assert.Equal("Ctrl+]", KeyStroke.Parse("Ctrl+]").Format());
        Assert.Equal("Ctrl+,", KeyChord.Parse("Ctrl+,").Format());
        Assert.Equal("Shift+Alt+=", KeyStroke.Parse("Alt+Shift+=").Format());
        Assert.Equal("Ctrl+K, Ctrl+C", KeyChord.Parse("ctrl+k, ctrl+c").Format());
        Assert.Equal("Ctrl+K, C", KeyChord.Parse("Ctrl+K, c").Format());
        Assert.Equal(KeyStroke.Escape, KeyStroke.Parse("Esc"));
        Assert.Equal("Esc", KeyStroke.Escape.Format());
    }

    [Fact]
    public void SH007_2_ScopeResolutionPrefersFocusedOverDocumentOverGlobal()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        var explorerCanRefresh = true;
        registry.Global.Register("Refresh", () => calls.Add("refresh"), () => explorerCanRefresh);
        registry.Global.Register("ExecuteQuery", () => calls.Add("execute"));

        var map = new KeyBindingMap();
        map.Add("Refresh", "F5", KeyBindingScopes.ObjectExplorer);
        map.Add("ExecuteQuery", "F5", KeyBindingScopes.QueryEditor);
        var engine = new KeyBindingEngine(map, registry);

        var editorResult = engine.HandleKey(KeyStroke.Parse("F5"),
            [KeyBindingScopes.TextEditor, KeyBindingScopes.QueryEditor, KeyBindingScopes.Document, KeyBindingScopes.Global]);
        Assert.Equal(KeyBindingOutcome.Executed, editorResult.Outcome);
        Assert.Equal("ExecuteQuery", editorResult.Command);

        var explorerResult = engine.HandleKey(KeyStroke.Parse("F5"),
            [KeyBindingScopes.ObjectExplorer, KeyBindingScopes.QueryEditor, KeyBindingScopes.Document, KeyBindingScopes.Global]);
        Assert.Equal(KeyBindingOutcome.Executed, explorerResult.Outcome);
        Assert.Equal("Refresh", explorerResult.Command);

        // When Refresh is disabled in the focused Object Explorer, F5 must not fall through to QueryEditor.
        explorerCanRefresh = false;
        var disabledResult = engine.HandleKey(KeyStroke.Parse("F5"),
            [KeyBindingScopes.ObjectExplorer, KeyBindingScopes.QueryEditor, KeyBindingScopes.Document, KeyBindingScopes.Global]);
        Assert.Equal(KeyBindingOutcome.Disabled, disabledResult.Outcome);
        Assert.Equal("Refresh", disabledResult.Command);

        Assert.Equal(["execute", "refresh"], calls);
    }

    [Fact]
    public void SH007_UnregisteredSingleKeyBindingReturnsNotHandledSoNativeControlHandlesIt()
    {
        var registry = new CommandRegistry();
        var map = new KeyBindingMap();
        map.Add("DeleteCharLeft", "Backspace", KeyBindingScopes.TextEditor);
        var engine = new KeyBindingEngine(map, registry);

        var result = engine.HandleKey(KeyStroke.Parse("Backspace"),
            [KeyBindingScopes.TextEditor, KeyBindingScopes.Global]);

        Assert.Equal(KeyBindingOutcome.NotHandled, result.Outcome);
        Assert.False(result.Handled);
        Assert.Equal("DeleteCharLeft", result.Command);
    }

    [Fact]
    public void SH007_3_TwoStepChordUpdatesWaitingStatusExecutesAndEscCancels()
    {
        var registry = new CommandRegistry();
        var calls = 0;
        registry.Global.Register("CommentSelection", () => calls++);

        var map = new KeyBindingMap();
        map.Add("CommentSelection", "Ctrl+K, Ctrl+C", KeyBindingScopes.TextEditor);
        var engine = new KeyBindingEngine(map, registry);
        var statuses = new List<KeyBindingStatus>();
        engine.StatusChanged += (_, status) => statuses.Add(status);
        string[] scopes = [KeyBindingScopes.TextEditor, KeyBindingScopes.Global];

        var first = engine.HandleKey(KeyStroke.Parse("Ctrl+K"), scopes);
        Assert.Equal(KeyBindingOutcome.WaitingForChord, first.Outcome);
        Assert.Null(first.FallbackDelay);
        Assert.True(engine.IsWaitingForChord);
        Assert.Equal(new KeyBindingStatus(KeyBindingStatusKind.WaitingForChord, KeyStroke.Parse("Ctrl+K")), engine.Status);

        var second = engine.HandleKey(KeyStroke.Parse("Ctrl+C"), scopes);
        Assert.Equal(KeyBindingOutcome.Executed, second.Outcome);
        Assert.Equal("CommentSelection", second.Command);
        Assert.False(engine.IsWaitingForChord);
        Assert.Equal(KeyBindingStatus.Ready, engine.Status);
        Assert.Equal(1, calls);

        // Ctrl+K followed by Esc does nothing and clears the waiting status.
        Assert.Equal(KeyBindingOutcome.WaitingForChord, engine.HandleKey(KeyStroke.Parse("Ctrl+K"), scopes).Outcome);
        var canceled = engine.HandleKey(KeyStroke.Escape, scopes);
        Assert.Equal(KeyBindingOutcome.Canceled, canceled.Outcome);
        Assert.False(engine.IsWaitingForChord);
        Assert.Equal(KeyBindingStatus.Ready, engine.Status);
        Assert.Equal(1, calls);

        Assert.Equal(4, statuses.Count);
    }

    [Fact]
    public void SH007_4_TwoStepChordAcceptsSecondKeyWithoutCtrlAndReportsUnboundCombinations()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        registry.Global.Register("CommentSelection", () => calls.Add("comment"));
        registry.Global.Register("UncommentSelection", () => calls.Add("uncomment"));

        var map = new KeyBindingMap();
        map.Add("CommentSelection", "Ctrl+K, Ctrl+C", KeyBindingScopes.TextEditor);
        map.Add("UncommentSelection", "Ctrl+K, Ctrl+U", KeyBindingScopes.TextEditor);
        var engine = new KeyBindingEngine(map, registry);
        string[] scopes = [KeyBindingScopes.TextEditor, KeyBindingScopes.Global];

        // Ctrl+K, C (second key without Ctrl) comments.
        Assert.Equal(KeyBindingOutcome.WaitingForChord, engine.HandleKey(KeyStroke.Parse("Ctrl+K"), scopes).Outcome);
        var noCtrl = engine.HandleKey(KeyStroke.Parse("C"), scopes);
        Assert.Equal(KeyBindingOutcome.Executed, noCtrl.Outcome);
        Assert.Equal("CommentSelection", noCtrl.Command);
        Assert.Equal(KeyBindingStatus.Ready, engine.Status);

        // Ctrl+K, Shift+C has an extra Shift modifier and must NOT match Ctrl+K, Ctrl+C.
        Assert.Equal(KeyBindingOutcome.WaitingForChord, engine.HandleKey(KeyStroke.Parse("Ctrl+K"), scopes).Outcome);
        var wrongMod = engine.HandleKey(KeyStroke.Parse("Shift+C"), scopes);
        Assert.Equal(KeyBindingOutcome.UnboundChord, wrongMod.Outcome);
        Assert.Equal(
            new KeyBindingStatus(KeyBindingStatusKind.UnboundChord, KeyStroke.Parse("Ctrl+K"), KeyStroke.Parse("Shift+C")),
            engine.Status);

        // Ctrl+K, Ctrl+J is unbound and reports both keystrokes.
        Assert.Equal(KeyBindingOutcome.WaitingForChord, engine.HandleKey(KeyStroke.Parse("Ctrl+K"), scopes).Outcome);
        var unbound = engine.HandleKey(KeyStroke.Parse("Ctrl+J"), scopes);
        Assert.Equal(KeyBindingOutcome.UnboundChord, unbound.Outcome);
        Assert.Equal(
            new KeyBindingStatus(KeyBindingStatusKind.UnboundChord, KeyStroke.Parse("Ctrl+K"), KeyStroke.Parse("Ctrl+J")),
            engine.Status);

        // A subsequent unrelated key clears the unbound status back to Ready.
        Assert.Equal(KeyBindingOutcome.NotHandled, engine.HandleKey(KeyStroke.Parse("A"), scopes).Outcome);
        Assert.Equal(KeyBindingStatus.Ready, engine.Status);
        Assert.Equal(["comment"], calls);
    }

    [Fact]
    public void SH007_AmbiguousFirstKeySupportsDelayedSingleCommandOrSecondKeyChord()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        registry.Global.Register("ActualPlan", () => calls.Add("plan"));
        registry.Global.Register("ToggleOutlining", () => calls.Add("outline"));

        var map = new KeyBindingMap();
        map.Add("ActualPlan", "Ctrl+M", KeyBindingScopes.QueryEditor);
        map.Add("ToggleOutlining", "Ctrl+M, Ctrl+M", KeyBindingScopes.TextEditor);
        var engine = new KeyBindingEngine(map, registry);
        string[] scopes = [KeyBindingScopes.TextEditor, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global];

        // When no second key arrives within 250 ms, CompletePendingFallback runs the single-key command.
        var first = engine.HandleKey(KeyStroke.Parse("Ctrl+M"), scopes);
        Assert.Equal(KeyBindingOutcome.WaitingForChord, first.Outcome);
        Assert.Equal(KeyBindingEngine.AmbiguousChordDelay, first.FallbackDelay);
        var fallback = engine.CompletePendingFallback();
        Assert.Equal(KeyBindingOutcome.Executed, fallback.Outcome);
        Assert.Equal("ActualPlan", fallback.Command);
        Assert.Equal(KeyBindingStatus.Ready, engine.Status);

        // When the second key arrives in time, the chord runs instead of the single-key fallback.
        Assert.Equal(KeyBindingOutcome.WaitingForChord, engine.HandleKey(KeyStroke.Parse("Ctrl+M"), scopes).Outcome);
        var second = engine.HandleKey(KeyStroke.Parse("Ctrl+M"), scopes);
        Assert.Equal(KeyBindingOutcome.Executed, second.Outcome);
        Assert.Equal("ToggleOutlining", second.Command);
        Assert.Equal(KeyBindingOutcome.NotHandled, engine.CompletePendingFallback().Outcome);

        Assert.Equal(["plan", "outline"], calls);
    }

    [Fact]
    public void SH007_KeyBindingMapTracksMutationsAndResetsToDefaults()
    {
        var map = new KeyBindingMap();
        var changes = 0;
        map.Changed += (_, _) => changes++;

        Assert.Equal(KeyBindingMap.DefaultScheme, map.SchemeName);
        map.Add("ExecuteQuery", "F5", KeyBindingScopes.QueryEditor);
        map.Add("ExecuteQuery", "Alt+X", KeyBindingScopes.QueryEditor);
        Assert.Equal(2, map.GetBindingsForCommand("ExecuteQuery").Count);
        Assert.Single(map.GetBindingsForChord(KeyChord.Parse("F5"), KeyBindingScopes.QueryEditor));

        Assert.True(map.Remove("ExecuteQuery", KeyChord.Parse("Alt+X"), KeyBindingScopes.QueryEditor));
        Assert.Single(map.GetBindingsForCommand("ExecuteQuery"));

        map.Reset([new KeyBindingEntry("Refresh", KeyChord.Parse("F5"), KeyBindingScopes.ObjectExplorer)]);
        Assert.Empty(map.GetBindingsForCommand("ExecuteQuery"));
        Assert.Single(map.GetBindingsForCommand("Refresh"));
        Assert.Equal(4, changes);
    }

    public static TheoryData<string, string, string> Table71Through75And79Shortcuts => new()
    {
        // Table 7.1 Global and window management (M)
        { "Shift+F10", "ContextMenu", KeyBindingScopes.Global },
        { "Menu", "ContextMenu", KeyBindingScopes.Global },
        { "Ctrl+N", "NewQuery", KeyBindingScopes.Global },
        { "Ctrl+Alt+N", "NewFile", KeyBindingScopes.Global },
        { "Ctrl+Shift+N", "NewProject", KeyBindingScopes.Global },
        { "Ctrl+O", "OpenFile", KeyBindingScopes.Global },
        { "Ctrl+Shift+O", "OpenProject", KeyBindingScopes.Global },
        { "Ctrl+Shift+A", "AddNewItem", KeyBindingScopes.Global },
        { "Shift+Alt+A", "AddExistingItem", KeyBindingScopes.Global },
        { "Ctrl+S", "SaveDocument", KeyBindingScopes.Global },
        { "Ctrl+Shift+S", "SaveAll", KeyBindingScopes.Global },
        { "Ctrl+P", "Print", KeyBindingScopes.Global },
        { "Alt+F4", "Exit", KeyBindingScopes.Global },
        { "Ctrl+F4", "CloseDocument", KeyBindingScopes.Global },
        { "Ctrl+W", "CloseDocument", KeyBindingScopes.Document },
        { "Ctrl+K, Ctrl+Z", "RestoreClosedTab", KeyBindingScopes.Global },
        { "Shift+Esc", "CloseToolWindow", KeyBindingScopes.Global },
        { "Shift+Alt+Enter", "FullScreen", KeyBindingScopes.Global },
        { "Ctrl+Shift+F5", "PresenterMode", KeyBindingScopes.Global },
        { "Ctrl+F6", "NextDocument", KeyBindingScopes.Global },
        { "Ctrl+Shift+F6", "PreviousDocument", KeyBindingScopes.Global },
        { "Ctrl+Tab", "DocumentNavigatorForward", KeyBindingScopes.Global },
        { "Ctrl+Shift+Tab", "DocumentNavigatorBackward", KeyBindingScopes.Global },
        { "Alt+F7", "ToolWindowNavigatorForward", KeyBindingScopes.Global },
        { "Shift+Alt+F7", "ToolWindowNavigatorBackward", KeyBindingScopes.Global },
        { "Alt+F6", "NextToolWindow", KeyBindingScopes.Global },
        { "Shift+Alt+F6", "PreviousToolWindow", KeyBindingScopes.Global },
        { "F6", "NextPane", KeyBindingScopes.QueryEditor },
        { "Shift+F6", "PreviousPane", KeyBindingScopes.QueryEditor },
        { "Alt+-", "DockMenu", KeyBindingScopes.Global },
        { "Ctrl+Alt+Down", "OpenDocumentsList", KeyBindingScopes.Global },
        { "F8", "ObjectExplorer", KeyBindingScopes.Global },
        { "F7", "ObjectExplorerDetails", KeyBindingScopes.Global },
        { "Ctrl+Alt+G", "RegisteredServers", KeyBindingScopes.Global },
        { "Ctrl+Alt+T", "TemplateExplorer", KeyBindingScopes.Global },
        { "Ctrl+Alt+L", "SolutionExplorer", KeyBindingScopes.Global },
        { "F4", "PropertiesWindow", KeyBindingScopes.Global },
        { "Ctrl+Alt+O", "Output", KeyBindingScopes.Global },
        { "Ctrl+\\, Ctrl+E", "ErrorList", KeyBindingScopes.Global },
        { "Ctrl+Shift+F12", "NextErrorListEntry", KeyBindingScopes.Global },
        { "Ctrl+K, Ctrl+W", "BookmarksWindow", KeyBindingScopes.Global },
        { "Ctrl+Alt+A", "ActivityMonitor", KeyBindingScopes.Global },
        { "F1", "Help", KeyBindingScopes.Global },
        { "Ctrl+F1", "ViewHelp", KeyBindingScopes.Global },
        { "Ctrl+-", "NavigateBackward", KeyBindingScopes.Global },
        { "Ctrl+Shift+-", "NavigateForward", KeyBindingScopes.Global },

        // Table 7.2 Query execution (M)
        { "F5", "ExecuteQuery", KeyBindingScopes.QueryEditor },
        { "Ctrl+E", "ExecuteQuery", KeyBindingScopes.QueryEditor },
        { "Alt+X", "ExecuteQuery", KeyBindingScopes.QueryEditor },
        { "Ctrl+F5", "ParseQuery", KeyBindingScopes.QueryEditor },
        { "Alt+Break", "CancelQuery", KeyBindingScopes.QueryEditor },
        { "Alt+Pause", "CancelQuery", KeyBindingScopes.QueryEditor },
        { "Alt+End", "CancelQuery", KeyBindingScopes.QueryEditor },
        { "Ctrl+L", "EstimatedPlan", KeyBindingScopes.QueryEditor },
        { "Ctrl+M", "ActualPlan", KeyBindingScopes.QueryEditor },
        { "Shift+Alt+S", "ClientStatistics", KeyBindingScopes.QueryEditor },
        { "Ctrl+D", "ResultsGrid", KeyBindingScopes.QueryEditor },
        { "Ctrl+T", "ResultsText", KeyBindingScopes.QueryEditor },
        { "Ctrl+Shift+F", "ResultsFile", KeyBindingScopes.QueryEditor },
        { "Ctrl+R", "ShowResultsPane", KeyBindingScopes.QueryEditor },
        { "Ctrl+B, Ctrl+I", "IntelliSenseEnabled", KeyBindingScopes.QueryEditor },
        { "Ctrl+Shift+M", "TemplateParameters", KeyBindingScopes.QueryEditor },
        { "Alt+F8", "OpenServerInExplorer", KeyBindingScopes.QueryEditor },
        { "Alt+F1", "QueryShortcutSpHelp", KeyBindingScopes.QueryEditor },
        { "Ctrl+F1", "QueryShortcutCtrlF1", KeyBindingScopes.QueryEditor },
        { "Ctrl+1", "QueryShortcut1", KeyBindingScopes.QueryEditor },
        { "Ctrl+2", "QueryShortcut2", KeyBindingScopes.QueryEditor },
        { "Ctrl+3", "QueryShortcut3", KeyBindingScopes.QueryEditor },
        { "Ctrl+4", "QueryShortcut4", KeyBindingScopes.QueryEditor },
        { "Ctrl+5", "QueryShortcut5", KeyBindingScopes.QueryEditor },
        { "Ctrl+6", "QueryShortcut6", KeyBindingScopes.QueryEditor },
        { "Ctrl+7", "QueryShortcut7", KeyBindingScopes.QueryEditor },
        { "Ctrl+8", "QueryShortcut8", KeyBindingScopes.QueryEditor },
        { "Ctrl+9", "QueryShortcut9", KeyBindingScopes.QueryEditor },
        { "Ctrl+0", "QueryShortcut0", KeyBindingScopes.QueryEditor },

        // Table 7.3 Results grid (M)
        { "Ctrl+C", "Copy", KeyBindingScopes.ResultsGrid },
        { "Ctrl+Shift+C", "CopyWithHeaders", KeyBindingScopes.ResultsGrid },
        { "Ctrl+A", "SelectAll", KeyBindingScopes.ResultsGrid },
        { "Left", "GridMoveLeft", KeyBindingScopes.ResultsGrid },
        { "Right", "GridMoveRight", KeyBindingScopes.ResultsGrid },
        { "Up", "GridMoveUp", KeyBindingScopes.ResultsGrid },
        { "Down", "GridMoveDown", KeyBindingScopes.ResultsGrid },
        { "Home", "GridMoveRowStart", KeyBindingScopes.ResultsGrid },
        { "End", "GridMoveRowEnd", KeyBindingScopes.ResultsGrid },
        { "Ctrl+Home", "GridMoveFirstCell", KeyBindingScopes.ResultsGrid },
        { "Ctrl+End", "GridMoveLastCell", KeyBindingScopes.ResultsGrid },
        { "PageUp", "GridMovePageUp", KeyBindingScopes.ResultsGrid },
        { "PageDown", "GridMovePageDown", KeyBindingScopes.ResultsGrid },
        { "Shift+Left", "GridSelectLeft", KeyBindingScopes.ResultsGrid },
        { "Shift+Right", "GridSelectRight", KeyBindingScopes.ResultsGrid },
        { "Shift+Up", "GridSelectUp", KeyBindingScopes.ResultsGrid },
        { "Shift+Down", "GridSelectDown", KeyBindingScopes.ResultsGrid },
        { "Shift+Home", "GridSelectRowStart", KeyBindingScopes.ResultsGrid },
        { "Shift+End", "GridSelectRowEnd", KeyBindingScopes.ResultsGrid },
        { "Ctrl+Shift+Home", "GridSelectFirstCell", KeyBindingScopes.ResultsGrid },
        { "Ctrl+Shift+End", "GridSelectLastCell", KeyBindingScopes.ResultsGrid },
        { "Shift+PageUp", "GridSelectPageUp", KeyBindingScopes.ResultsGrid },
        { "Shift+PageDown", "GridSelectPageDown", KeyBindingScopes.ResultsGrid },
        { "Ctrl+Space", "GridSelectColumn", KeyBindingScopes.ResultsGrid },
        { "Shift+Space", "GridSelectRow", KeyBindingScopes.ResultsGrid },
        { "Ctrl+PageDown", "NextResultTab", KeyBindingScopes.ResultsGrid },
        { "Ctrl+PageUp", "PreviousResultTab", KeyBindingScopes.ResultsGrid },

        // Table 7.4 Caret movement and selection (M)
        { "Left", "CaretLeft", KeyBindingScopes.TextEditor },
        { "Right", "CaretRight", KeyBindingScopes.TextEditor },
        { "Up", "CaretUp", KeyBindingScopes.TextEditor },
        { "Down", "CaretDown", KeyBindingScopes.TextEditor },
        { "Ctrl+Left", "WordLeft", KeyBindingScopes.TextEditor },
        { "Ctrl+Right", "WordRight", KeyBindingScopes.TextEditor },
        { "Home", "LineStart", KeyBindingScopes.TextEditor },
        { "End", "LineEnd", KeyBindingScopes.TextEditor },
        { "Ctrl+Home", "DocumentStart", KeyBindingScopes.TextEditor },
        { "Ctrl+End", "DocumentEnd", KeyBindingScopes.TextEditor },
        { "PageUp", "PageUp", KeyBindingScopes.TextEditor },
        { "PageDown", "PageDown", KeyBindingScopes.TextEditor },
        { "Ctrl+PageUp", "ViewTop", KeyBindingScopes.TextEditor },
        { "Ctrl+PageDown", "ViewBottom", KeyBindingScopes.TextEditor },
        { "Ctrl+Up", "ScrollLineUp", KeyBindingScopes.TextEditor },
        { "Ctrl+Down", "ScrollLineDown", KeyBindingScopes.TextEditor },
        { "Shift+Left", "SelectLeft", KeyBindingScopes.TextEditor },
        { "Shift+Right", "SelectRight", KeyBindingScopes.TextEditor },
        { "Shift+Up", "SelectUp", KeyBindingScopes.TextEditor },
        { "Shift+Down", "SelectDown", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+Left", "SelectWordLeft", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+Right", "SelectWordRight", KeyBindingScopes.TextEditor },
        { "Shift+Home", "SelectLineStart", KeyBindingScopes.TextEditor },
        { "Shift+End", "SelectLineEnd", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+Home", "SelectDocumentStart", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+End", "SelectDocumentEnd", KeyBindingScopes.TextEditor },
        { "Shift+PageUp", "SelectPageUp", KeyBindingScopes.TextEditor },
        { "Shift+PageDown", "SelectPageDown", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+PageUp", "SelectViewTop", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+PageDown", "SelectViewBottom", KeyBindingScopes.TextEditor },
        { "Shift+Alt+Left", "BoxSelectLeft", KeyBindingScopes.TextEditor },
        { "Shift+Alt+Right", "BoxSelectRight", KeyBindingScopes.TextEditor },
        { "Shift+Alt+Up", "BoxSelectUp", KeyBindingScopes.TextEditor },
        { "Shift+Alt+Down", "BoxSelectDown", KeyBindingScopes.TextEditor },
        { "Shift+Alt+Home", "BoxSelectLineStart", KeyBindingScopes.TextEditor },
        { "Shift+Alt+End", "BoxSelectLineEnd", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+Alt+Left", "BoxSelectWordLeft", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+Alt+Right", "BoxSelectWordRight", KeyBindingScopes.TextEditor },
        { "Ctrl+A", "SelectAll", KeyBindingScopes.TextEditor },
        { "Ctrl+W", "SelectCurrentWord", KeyBindingScopes.TextEditor },
        { "Ctrl+]", "GoToMatchingBrace", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+]", "SelectToMatchingBrace", KeyBindingScopes.TextEditor },
        { "Ctrl+=", "SelectToLastNavigation", KeyBindingScopes.TextEditor },
        { "Ctrl+K, Ctrl+A", "SwapSelectionAnchor", KeyBindingScopes.TextEditor },
        { "Ctrl+G", "GoToLine", KeyBindingScopes.TextEditor },

        // Table 7.5 Editing (M)
        { "Ctrl+Z", "Undo", KeyBindingScopes.Document },
        { "Alt+Backspace", "Undo", KeyBindingScopes.Document },
        { "Ctrl+Y", "Redo", KeyBindingScopes.Document },
        { "Ctrl+Shift+Z", "Redo", KeyBindingScopes.Document },
        { "Shift+Alt+Backspace", "Redo", KeyBindingScopes.Document },
        { "Ctrl+X", "Cut", KeyBindingScopes.TextEditor },
        { "Shift+Del", "Cut", KeyBindingScopes.TextEditor },
        { "Ctrl+C", "Copy", KeyBindingScopes.TextEditor },
        { "Ctrl+Insert", "Copy", KeyBindingScopes.TextEditor },
        { "Ctrl+V", "Paste", KeyBindingScopes.TextEditor },
        { "Shift+Insert", "Paste", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+V", "CycleClipboardRing", KeyBindingScopes.TextEditor },
        { "Del", "DeleteCharRight", KeyBindingScopes.TextEditor },
        { "Backspace", "DeleteCharLeft", KeyBindingScopes.TextEditor },
        { "Ctrl+Del", "DeleteWordRight", KeyBindingScopes.TextEditor },
        { "Ctrl+Backspace", "DeleteWordLeft", KeyBindingScopes.TextEditor },
        { "Enter", "NewLine", KeyBindingScopes.TextEditor },
        { "Shift+Enter", "NewLine", KeyBindingScopes.TextEditor },
        { "Ctrl+Enter", "InsertLineAbove", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+Enter", "InsertLineBelow", KeyBindingScopes.TextEditor },
        { "Tab", "IncreaseIndent", KeyBindingScopes.TextEditor },
        { "Shift+Tab", "DecreaseIndent", KeyBindingScopes.TextEditor },
        { "Ctrl+K, Ctrl+C", "CommentSelection", KeyBindingScopes.TextEditor },
        { "Ctrl+K, Ctrl+U", "UncommentSelection", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+U", "Uppercase", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+L", "Lowercase", KeyBindingScopes.TextEditor },
        { "Ctrl+K, Ctrl+Q", "FormatSql", KeyBindingScopes.TextEditor },
        { "Shift+Alt+T", "TransposeLine", KeyBindingScopes.TextEditor },
        { "Ctrl+K, Ctrl+\\", "DeleteWhitespace", KeyBindingScopes.TextEditor },
        { "Alt+Up", "MoveLinesUp", KeyBindingScopes.TextEditor },
        { "Alt+Down", "MoveLinesDown", KeyBindingScopes.TextEditor },
        { "Ctrl+/", "ToggleLineComment", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+/", "ToggleBlockComment", KeyBindingScopes.TextEditor },
        { "Shift+Alt+L, Shift+Alt+S", "SortLines", KeyBindingScopes.TextEditor },
        { "Shift+Alt+L, Shift+Alt+J", "JoinLines", KeyBindingScopes.TextEditor },
        { "Ctrl+E, Ctrl+W", "WordWrap", KeyBindingScopes.TextEditor },
        { "Shift+Alt+=", "ExpandSelection", KeyBindingScopes.TextEditor },
        { "Shift+Alt+E", "ExpandToLine", KeyBindingScopes.TextEditor },
        { "Ctrl+R, Ctrl+W", "ViewWhitespace", KeyBindingScopes.TextEditor },
        { "Insert", "ToggleOvertype", KeyBindingScopes.TextEditor },
        { "Ctrl+Shift+Del", "DeleteAllText", KeyBindingScopes.TextEditor },

        // Table 7.9 Trees (Object Explorer and others) (M) + §10 Linux adaptations
        { "Right", "TreeExpandNode", KeyBindingScopes.ObjectExplorer },
        { "Add", "TreeExpandNode", KeyBindingScopes.ObjectExplorer },
        { "Shift+=", "TreeExpandNode", KeyBindingScopes.ObjectExplorer },
        { "Left", "TreeCollapseNode", KeyBindingScopes.ObjectExplorer },
        { "Subtract", "TreeCollapseNode", KeyBindingScopes.ObjectExplorer },
        { "-", "TreeCollapseNode", KeyBindingScopes.ObjectExplorer },
        { "Multiply", "TreeExpandAllBelow", KeyBindingScopes.ObjectExplorer },
        { "Shift+8", "TreeExpandAllBelow", KeyBindingScopes.ObjectExplorer },
        { "Ctrl+Up", "TreeScrollUp", KeyBindingScopes.ObjectExplorer },
        { "Ctrl+Down", "TreeScrollDown", KeyBindingScopes.ObjectExplorer },
        { "F2", "Rename", KeyBindingScopes.ObjectExplorer },
        { "Del", "Delete", KeyBindingScopes.ObjectExplorer },
        { "F5", "Refresh", KeyBindingScopes.ObjectExplorer },
        { "Alt+Enter", "NodeProperties", KeyBindingScopes.ObjectExplorer },
        { "Enter", "DefaultAction", KeyBindingScopes.ObjectExplorer }
    };

    [Theory]
    [MemberData(nameof(Table71Through75And79Shortcuts))]
    public void SH007_1_DefaultKeyMapRegistersEveryShortcutInTables71Through75And79AndTriggersNamedCommandInStatedScope(
        string shortcut, string expectedCommand, string scope)
    {
        var registry = new CommandRegistry();
        string? invoked = null;
        foreach (var entry in DefaultKeyBindings.Entries)
        {
            var commandName = entry.Command;
            if (registry.Global.Find(commandName) == null)
                registry.Global.Register(commandName, () => invoked = commandName);
        }

        var map = DefaultKeyBindings.CreateMap();
        var engine = new KeyBindingEngine(map, registry);
        var chord = KeyChord.Parse(shortcut);
        IReadOnlyList<string> activeScopes = scope == KeyBindingScopes.Global
            ? [KeyBindingScopes.Global]
            : [scope, KeyBindingScopes.Global];

        var first = engine.HandleKey(chord.First, activeScopes);
        if (chord.Second is { } second)
        {
            Assert.Equal(KeyBindingOutcome.WaitingForChord, first.Outcome);
            var secondResult = engine.HandleKey(second, activeScopes);
            Assert.Equal(KeyBindingOutcome.Executed, secondResult.Outcome);
            Assert.Equal(expectedCommand, secondResult.Command);
            Assert.Equal(expectedCommand, invoked);

            // Also verify optional Ctrl on second key of Ctrl-prefixed two-step chords (SH-007 §7 rule 2).
            if (chord.First.Modifiers.HasFlag(KeyModifier.Control) && second.Modifiers.HasFlag(KeyModifier.Control))
            {
                invoked = null;
                Assert.Equal(KeyBindingOutcome.WaitingForChord, engine.HandleKey(chord.First, activeScopes).Outcome);
                var withoutCtrl = new KeyStroke(second.Key, second.Modifiers & ~KeyModifier.Control);
                var relaxedResult = engine.HandleKey(withoutCtrl, activeScopes);
                Assert.Equal(KeyBindingOutcome.Executed, relaxedResult.Outcome);
                Assert.Equal(expectedCommand, relaxedResult.Command);
                Assert.Equal(expectedCommand, invoked);
            }
        }
        else if (first.Outcome == KeyBindingOutcome.WaitingForChord)
        {
            Assert.Equal(KeyBindingEngine.AmbiguousChordDelay, first.FallbackDelay);
            var fallback = engine.CompletePendingFallback();
            Assert.Equal(KeyBindingOutcome.Executed, fallback.Outcome);
            Assert.Equal(expectedCommand, fallback.Command);
            Assert.Equal(expectedCommand, invoked);
        }
        else
        {
            Assert.Equal(KeyBindingOutcome.Executed, first.Outcome);
            Assert.Equal(expectedCommand, first.Command);
            Assert.Equal(expectedCommand, invoked);
        }
    }

    [Fact]
    public void SH007_1_SharedKeysResolveAccordingToActiveControlScope()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        foreach (var entry in DefaultKeyBindings.Entries)
        {
            var commandName = entry.Command;
            if (registry.Global.Find(commandName) == null)
                registry.Global.Register(commandName, () => calls.Add(commandName));
        }

        var engine = new KeyBindingEngine(DefaultKeyBindings.CreateMap(), registry);

        // Ctrl+W: SelectCurrentWord in TextEditor, CloseDocument in Document outside TextEditor.
        Assert.Equal("SelectCurrentWord",
            engine.HandleKey(KeyStroke.Parse("Ctrl+W"), [KeyBindingScopes.TextEditor, KeyBindingScopes.Document, KeyBindingScopes.Global]).Command);
        Assert.Equal("CloseDocument",
            engine.HandleKey(KeyStroke.Parse("Ctrl+W"), [KeyBindingScopes.Document, KeyBindingScopes.Global]).Command);

        // F5: ExecuteQuery in QueryEditor, Refresh in ObjectExplorer.
        Assert.Equal("ExecuteQuery",
            engine.HandleKey(KeyStroke.Parse("F5"), [KeyBindingScopes.TextEditor, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global]).Command);
        Assert.Equal("Refresh",
            engine.HandleKey(KeyStroke.Parse("F5"), [KeyBindingScopes.ObjectExplorer, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global]).Command);

        // Ctrl+C and Ctrl+A: ResultsGrid vs TextEditor.
        Assert.Equal("Copy",
            engine.HandleKey(KeyStroke.Parse("Ctrl+C"), [KeyBindingScopes.ResultsGrid, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global]).Command);
        Assert.Equal("CopyWithHeaders",
            engine.HandleKey(KeyStroke.Parse("Ctrl+Shift+C"), [KeyBindingScopes.ResultsGrid, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global]).Command);
        Assert.Equal("SelectAll",
            engine.HandleKey(KeyStroke.Parse("Ctrl+A"), [KeyBindingScopes.ResultsGrid, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global]).Command);

        // Ctrl+PageUp / Ctrl+PageDown: PreviousResultTab / NextResultTab in ResultsGrid vs ViewTop / ViewBottom in TextEditor.
        Assert.Equal("NextResultTab",
            engine.HandleKey(KeyStroke.Parse("Ctrl+PageDown"), [KeyBindingScopes.ResultsGrid, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global]).Command);
        Assert.Equal("ViewBottom",
            engine.HandleKey(KeyStroke.Parse("Ctrl+PageDown"), [KeyBindingScopes.TextEditor, KeyBindingScopes.QueryEditor, KeyBindingScopes.Global]).Command);

        // Ctrl+Up / Ctrl+Down: ScrollLineUp / ScrollLineDown in TextEditor vs TreeScrollUp / TreeScrollDown in ObjectExplorer.
        Assert.Equal("ScrollLineUp",
            engine.HandleKey(KeyStroke.Parse("Ctrl+Up"), [KeyBindingScopes.TextEditor, KeyBindingScopes.Global]).Command);
        Assert.Equal("TreeScrollUp",
            engine.HandleKey(KeyStroke.Parse("Ctrl+Up"), [KeyBindingScopes.ObjectExplorer, KeyBindingScopes.Global]).Command);

        // Enter and Delete: NewLine / DeleteCharRight in TextEditor vs DefaultAction / Delete in ObjectExplorer.
        Assert.Equal("NewLine",
            engine.HandleKey(KeyStroke.Parse("Enter"), [KeyBindingScopes.TextEditor, KeyBindingScopes.Global]).Command);
        Assert.Equal("DefaultAction",
            engine.HandleKey(KeyStroke.Parse("Enter"), [KeyBindingScopes.ObjectExplorer, KeyBindingScopes.Global]).Command);
        Assert.Equal("DeleteCharRight",
            engine.HandleKey(KeyStroke.Parse("Del"), [KeyBindingScopes.TextEditor, KeyBindingScopes.Global]).Command);
        Assert.Equal("Delete",
            engine.HandleKey(KeyStroke.Parse("Del"), [KeyBindingScopes.ObjectExplorer, KeyBindingScopes.Global]).Command);
    }

    [Fact]
    public void S23_DefaultsBindCtrlF1QueryShortcutInQueryEditorScopeAndKeepViewHelpGlobal()
    {
        var bindings = DefaultKeyBindings.CreateMap().GetBindingsForChord(KeyChord.Parse("Ctrl+F1"));
        Assert.Contains(bindings, entry =>
            entry.Command == "QueryShortcutCtrlF1" && entry.Scope == KeyBindingScopes.QueryEditor);
        Assert.Contains(bindings, entry => entry.Command == "ViewHelp" && entry.Scope == KeyBindingScopes.Global);
        Assert.Equal("Ctrl+F1", DefaultKeyBindings.CreateMap().GetDisplayShortcut("ViewHelp"));
    }

    [Fact]
    public void S23_ConfiguredCtrlF1InQueryEditorRunsQueryShortcutAndStaysDisabledWhileBusy()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        registry.Global.Register("ViewHelp", () => calls.Add("ViewHelp"));
        var busy = false;
        var editor = new CommandScope();
        editor.Register("QueryShortcutCtrlF1", () => calls.Add("QueryShortcutCtrlF1"), () => !busy);
        registry.SetContext(editor, editor);
        var engine = new KeyBindingEngine(DefaultKeyBindings.CreateMap(), registry);
        IReadOnlyList<string> inEditor = [KeyBindingScopes.TextEditor, KeyBindingScopes.QueryEditor,
            KeyBindingScopes.Document, KeyBindingScopes.Global];

        var result = engine.HandleKey(KeyStroke.Parse("Ctrl+F1"), inEditor);
        Assert.Equal(KeyBindingOutcome.Executed, result.Outcome);
        Assert.Equal("QueryShortcutCtrlF1", result.Command);

        // A configured shortcut that cannot run right now does not fall through to help.
        busy = true;
        result = engine.HandleKey(KeyStroke.Parse("Ctrl+F1"), inEditor);
        Assert.Equal(KeyBindingOutcome.Disabled, result.Outcome);
        Assert.Equal(["QueryShortcutCtrlF1"], calls);

        // Outside a query editor Ctrl+F1 still opens help.
        result = engine.HandleKey(KeyStroke.Parse("Ctrl+F1"), [KeyBindingScopes.ObjectExplorer, KeyBindingScopes.Global]);
        Assert.Equal("ViewHelp", result.Command);
        Assert.Equal(["QueryShortcutCtrlF1", "ViewHelp"], calls);
    }

    [Fact]
    public void S23_UnconfiguredQueryShortcutYieldsItsKeyToOuterScopesOrSwallowsItWhenUnbound()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        registry.Global.Register("ViewHelp", () => calls.Add("ViewHelp"));
        // An editor whose snapshot leaves every editable slot empty registers no handler for them.
        var editor = new CommandScope();
        registry.SetContext(editor, editor);
        var engine = new KeyBindingEngine(DefaultKeyBindings.CreateMap(), registry);
        IReadOnlyList<string> inEditor = [KeyBindingScopes.TextEditor, KeyBindingScopes.QueryEditor,
            KeyBindingScopes.Document, KeyBindingScopes.Global];

        var help = engine.HandleKey(KeyStroke.Parse("Ctrl+F1"), inEditor);
        Assert.Equal(KeyBindingOutcome.Executed, help.Outcome);
        Assert.Equal("ViewHelp", help.Command);
        Assert.Equal(["ViewHelp"], calls);

        // Empty Ctrl+3…Ctrl+0 have no outer binding and keep consuming the key without running anything.
        var empty = engine.HandleKey(KeyStroke.Parse("Ctrl+3"), inEditor);
        Assert.Equal(KeyBindingOutcome.Disabled, empty.Outcome);
        Assert.Equal("QueryShortcut3", empty.Command);

        // A user binding in an outer scope also wins over an empty slot.
        var map = DefaultKeyBindings.CreateMap();
        registry.Global.Register("NewQuery", () => calls.Add("NewQuery"));
        Assert.True(map.Assign("NewQuery", KeyChord.Parse("Ctrl+3")));
        var rebound = new KeyBindingEngine(map, registry).HandleKey(KeyStroke.Parse("Ctrl+3"), inEditor);
        Assert.Equal("NewQuery", rebound.Command);
        Assert.Equal(["ViewHelp", "NewQuery"], calls);
    }

    [Fact]
    public void SH007_8_IncrementalSearchDefaultBindingsResolveInTextEditorScope()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        registry.Global.Register("IncrementalSearch", () => calls.Add("forward"));
        registry.Global.Register("ReverseIncrementalSearch", () => calls.Add("reverse"));

        var map = DefaultKeyBindings.CreateMap();
        var engine = new KeyBindingEngine(map, registry);
        string[] editorScopes = [KeyBindingScopes.TextEditor, KeyBindingScopes.QueryEditor, KeyBindingScopes.Document, KeyBindingScopes.Global];

        var forward = engine.HandleKey(KeyStroke.Parse("Ctrl+I"), editorScopes);
        Assert.Equal(KeyBindingOutcome.Executed, forward.Outcome);
        Assert.Equal("IncrementalSearch", forward.Command);

        var reverse = engine.HandleKey(KeyStroke.Parse("Ctrl+Shift+I"), editorScopes);
        Assert.Equal(KeyBindingOutcome.Executed, reverse.Outcome);
        Assert.Equal("ReverseIncrementalSearch", reverse.Command);

        Assert.Equal(["forward", "reverse"], calls);
    }

    [Fact]
    public void OE008_8_ObjectExplorerDetailsDefaultBindingsResolveInDetailsScopeAndOverrideGlobal()
    {
        var registry = new CommandRegistry();
        var calls = new List<string>();
        foreach (var commandName in new[]
                 {
                     "ObjectExplorerDetailsBack",
                     "ObjectExplorerDetailsForward",
                     "ObjectExplorerDetailsUp",
                     "ObjectExplorerDetailsSynchronize",
                     "Refresh",
                     "DefaultAction",
                     "Copy",
                     "CopyWithNames",
                     "NextPane",
                     "NewQuery"
                 })
        {
            registry.Global.Register(commandName, () => calls.Add(commandName));
        }

        var map = DefaultKeyBindings.CreateMap();
        map.Add("NewQuery", "Alt+Left", KeyBindingScopes.Global);
        var engine = new KeyBindingEngine(map, registry);
        string[] detailsScopes = [KeyBindingScopes.ObjectExplorerDetails, KeyBindingScopes.Document, KeyBindingScopes.Global];

        Assert.Equal("ObjectExplorerDetailsBack", engine.HandleKey(KeyStroke.Parse("Alt+Left"), detailsScopes).Command);
        Assert.Equal("ObjectExplorerDetailsForward", engine.HandleKey(KeyStroke.Parse("Alt+Right"), detailsScopes).Command);
        Assert.Equal("ObjectExplorerDetailsUp", engine.HandleKey(KeyStroke.Parse("Alt+Up"), detailsScopes).Command);
        Assert.Equal("ObjectExplorerDetailsSynchronize", engine.HandleKey(KeyStroke.Parse("Alt+Down"), detailsScopes).Command);
        Assert.Equal("Refresh", engine.HandleKey(KeyStroke.Parse("F5"), detailsScopes).Command);
        Assert.Equal("DefaultAction", engine.HandleKey(KeyStroke.Parse("Enter"), detailsScopes).Command);
        Assert.Equal("Copy", engine.HandleKey(KeyStroke.Parse("Ctrl+C"), detailsScopes).Command);
        Assert.Equal("CopyWithNames", engine.HandleKey(KeyStroke.Parse("Ctrl+Shift+C"), detailsScopes).Command);
        Assert.Equal("NextPane", engine.HandleKey(KeyStroke.Parse("F6"), detailsScopes).Command);
        Assert.Contains(KeyboardOptions.ScopeChoices, choice => choice.ScopeId == KeyBindingScopes.ObjectExplorerDetails);
    }
}
