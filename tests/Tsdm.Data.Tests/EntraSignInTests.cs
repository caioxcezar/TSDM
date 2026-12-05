using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class EntraSignInTests
{
    [Fact]
    public async Task QE003_SuppressedInteraction_FailsInsteadOfShowingDeviceCode()
    {
        var deviceCodeShown = false;
        using (EntraSignIn.SuppressInteraction())
        {
            var error = await Assert.ThrowsAsync<EntraSignInException>(() => new EntraSignIn().AcquireAsync("",
                _ =>
                {
                    deviceCodeShown = true;
                    return Task.CompletedTask;
                }, TestContext.Current.CancellationToken));
            Assert.Equal(EntraSignInFailure.Authentication, error.Failure);
        }
        Assert.False(deviceCodeShown);
    }

    [Fact]
    public async Task QE003_SuppressInteraction_AppliesToItsAsyncFlowUntilDisposed()
    {
        Assert.False(EntraSignIn.IsInteractionSuppressed);
        using (EntraSignIn.SuppressInteraction())
        {
            await Task.Yield();
            Assert.True(await Task.Run(() => EntraSignIn.IsInteractionSuppressed, TestContext.Current.CancellationToken));
        }
        Assert.False(EntraSignIn.IsInteractionSuppressed);
    }
}
