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
}
