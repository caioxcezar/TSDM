using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public class NativeWaylandKeyRepeatTests
{
    [Fact]
    public void F27_AvaloniaWaylandInternals_StillExposeStopKeyRepeat()
    {
        // Fails when an Avalonia upgrade renames the members the workaround reaches by reflection.
        // Recheck spikes/f27 then: if the upstream fix shipped, delete the workaround instead.
        Assert.NotNull(NativeWaylandKeyRepeat.WindowBaseImplType);
        Assert.NotNull(NativeWaylandKeyRepeat.CurrentSinkProperty);
        Assert.NotNull(NativeWaylandKeyRepeat.StopKeyRepeatMethod);
    }

    [AvaloniaFact]
    public async Task F27_OpeningOwnedDialog_StopsOwnerKeyRepeatOnly()
    {
        var stopped = new List<Window>();
        using var installed = NativeWaylandKeyRepeat.Install(stopped.Add);
        var owner = new Window();
        var dialog = new Window();

        owner.Show();
        try
        {
            Assert.Empty(stopped);
            var shown = dialog.ShowDialog(owner);
            Assert.Equal([owner], stopped);
            dialog.Close();
            await shown;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public void F27_HeadlessWindow_IsNotTouched()
    {
        var window = new Window();
        window.Show();
        try
        {
            Assert.False(NativeWaylandKeyRepeat.Stop(window));
        }
        finally
        {
            window.Close();
        }
    }
}
