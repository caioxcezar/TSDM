using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class CommandRegistryTests
{
    [Fact]
    public void F07_SharedNameRoutesThroughFocusThenDocumentThenGlobal()
    {
        var registry = new CommandRegistry();
        var copy = registry["Edit.Copy"];
        var grid = new CommandScope();
        var document = new CommandScope();
        var calls = new List<string>();
        Assert.Same(copy, registry["Edit.Copy"]);
        Assert.False(copy.CanExecute(null));
        registry.Global.Register("Edit.Copy", () => calls.Add("global"));
        document.Register("Edit.Copy", () => calls.Add("document"));
        grid.Register("Edit.Copy", () => calls.Add("grid"));

        registry.SetContext(grid, document);
        copy.Execute(null);
        registry.SetContext(new CommandScope(), document);
        copy.Execute(null);
        registry.SetContext(null, null);
        copy.Execute(null);
        Assert.Equal(["grid", "document", "global"], calls);
    }

    [Fact]
    public void F07_DisabledFocusedHandlerSuppressesExecutionAndFallback()
    {
        var registry = new CommandRegistry();
        var editor = new CommandScope();
        var copy = registry["Edit.Copy"];
        int calls = 0;
        bool selected = true;
        registry.Global.Register("Edit.Copy", () => calls++);
        registry.SetContext(editor, null);
        editor.Register("Edit.Copy", () => calls++, () => selected);
        Assert.True(copy.CanExecute(null));
        selected = false;
        copy.Execute(null);
        Assert.False(copy.CanExecute(null));
        Assert.Equal(0, calls);
    }
}
