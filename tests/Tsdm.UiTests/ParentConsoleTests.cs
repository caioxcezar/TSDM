using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>F-28: attaching to the parent console is Windows-only and leaves Linux untouched.</summary>
public class ParentConsoleTests
{
    [Fact]
    public void F28_AttachDoesNothingOutsideWindows()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows attaches to the parent console.");

        Assert.False(ParentConsole.Attach());
    }
}
